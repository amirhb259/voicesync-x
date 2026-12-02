using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using VoiceSyncX.App.Services;
using VoiceSyncX.App.ViewModels;
using VoiceSyncX.App.Views;
using VoiceSyncX.Core;
using VoiceSyncX.Core.Pipeline;
using VoiceSyncX.Core.Settings;
using WinForms = System.Windows.Forms;

namespace VoiceSyncX.App;

public partial class App : Application
{
    private const string InstanceMutexName = @"Local\VoiceSyncX.SingleInstance";
    private const string ActivateEventName = @"Local\VoiceSyncX.Activate";

    private Mutex? _instanceMutex;
    private EventWaitHandle? _activateEvent;
    private SettingsStore _store = null!;
    private AppSettings _settings = null!;
    private TranslationPipeline _pipeline = null!;
    private UpdateService _updates = null!;
    private MainViewModel _vm = null!;
    private MainWindow _main = null!;
    private OverlayWindow _overlay = null!;
    private HotkeyManager? _hotkey;
    private WinForms.NotifyIcon? _tray;
    private readonly SubtitleBoard _board = new();
    private DispatcherTimer? _boardTimer;
    private DispatcherTimer? _fullscreenTimer;
    private FullscreenKind _lastFullscreen;
    private bool _exiting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _instanceMutex = new Mutex(true, InstanceMutexName, out bool first);
        if (!first)
        {
            // Already running: bring the existing window to front and exit.
            try { EventWaitHandle.OpenExisting(ActivateEventName).Set(); } catch { /* ignore */ }
            Shutdown();
            return;
        }
        _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
        new Thread(() =>
        {
            while (_activateEvent.WaitOne())
            {
                if (_exiting) return;
                Dispatcher.BeginInvoke(ShowMain);
            }
        }) { IsBackground = true, Name = "Activation listener" }.Start();

        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error("Unhandled UI exception", args.Exception);
            args.Handled = true;
            _vm?.ShowBanner($"Unexpected error: {args.Exception.Message}", warning: true);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log.Error("Fatal exception", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error("Unobserved task exception", args.Exception);
            args.SetObserved();
        };

        Log.Info($"VoiceSync X {typeof(App).Assembly.GetName().Version} starting on Windows {Environment.OSVersion.Version}");
        _store = SettingsStore.Default();
        _settings = _store.Load();
        _pipeline = new TranslationPipeline();
        _updates = new UpdateService();
        _vm = new MainViewModel(_store, _settings, _pipeline, _updates, Dispatcher);
        _main = new MainWindow(_vm);
        _overlay = new OverlayWindow();
        _overlay.ApplySettings(_settings.Overlay);
        ApplyBoardSettings();

        WireEvents();
        CreateTray();
        RegisterHotkey(_settings.Hotkey);

        bool startHidden = _settings.StartMinimized || e.Args.Contains("--minimized");
        if (!startHidden) _main.Show();

        var rollback = _updates.TakeRollbackNotice();
        if (rollback is not null)
            _vm.ShowBanner($"Version {rollback.FromVersion} could not start and was rolled back to {rollback.ToVersion}. ({rollback.Reason})", warning: true);
        if (!_vm.ModelsReady) _vm.SelectedTab = 3;

        // Tell the launcher this version works once the UI has been up for a few seconds.
        var health = new DispatcherTimer(TimeSpan.FromSeconds(6), DispatcherPriority.ApplicationIdle, (s, _) =>
        {
            ((DispatcherTimer)s!).Stop();
            Task.Run(_updates.ReportHealthy);
        }, Dispatcher);
        health.Start();

        if (_settings.CheckForUpdates && (_settings.LastUpdateCheck is null || DateTimeOffset.Now - _settings.LastUpdateCheck > TimeSpan.FromHours(6)))
        {
            var t = new DispatcherTimer(TimeSpan.FromSeconds(12), DispatcherPriority.Background, async (s, _) =>
            {
                ((DispatcherTimer)s!).Stop();
                await _vm.CheckForUpdatesCoreAsync(userInitiated: false);
            }, Dispatcher);
            t.Start();
        }
    }

    private void WireEvents()
    {
        _pipeline.SubtitleReady += s => Dispatcher.BeginInvoke(() =>
        {
            _board.Add(s);
            _vm.OnSubtitle(s);
        });
        _pipeline.UserSpeaking += () => Dispatcher.BeginInvoke(_board.OnUserSpeaking);
        _pipeline.StateChanged += (state, _) => Dispatcher.BeginInvoke(() =>
        {
            if (state != PipelineState.Listening) _board.Clear();
            UpdateTray();
        });

        _board.Changed += () =>
        {
            if (!_overlay.IsEditMode) _overlay.ShowSubtitles(_board.Visible);
        };
        _boardTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => _board.Tick(), Dispatcher);
        _boardTimer.Start();

        _vm.OverlaySettingsChanged += () =>
        {
            _overlay.ApplySettings(_settings.Overlay);
            ApplyBoardSettings();
        };
        _vm.PreviewRequested += () =>
        {
            _overlay.ShowPreview();
            var t = new DispatcherTimer(TimeSpan.FromSeconds(Math.Max(3, _settings.Overlay.HideAfterSeconds)), DispatcherPriority.Background, (s, _) =>
            {
                ((DispatcherTimer)s!).Stop();
                if (!_overlay.IsEditMode) _overlay.ShowSubtitles(_board.Visible);
            }, Dispatcher);
            t.Start();
        };
        _vm.EditPositionRequested += editing =>
        {
            _overlay.SetEditMode(editing);
            if (!editing) _overlay.ShowSubtitles(_board.Visible);
        };
        _overlay.PositionEdited += (anchor, x, y, monitor) => _vm.ApplyDraggedPosition(anchor, x, y, monitor);
        _vm.HotkeyChangeRequested += RegisterHotkey;
        _vm.UpdateAvailable += manifest =>
        {
            var w = new UpdateWindow(_updates, manifest);
            w.Skipped += v => _vm.SkipVersion(v);
            w.Show();
        };

        _fullscreenTimer = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) => CheckFullscreen(), Dispatcher);
        _fullscreenTimer.Start();
    }

    private void ApplyBoardSettings()
    {
        _board.MaxLines = _settings.Overlay.MaxLines;
        _board.HideAfter = TimeSpan.FromSeconds(_settings.Overlay.HideAfterSeconds);
        _board.HideOnUserSpeech = _settings.HideOnMicSpeech;
    }

    private void CheckFullscreen()
    {
        if (!_vm.IsActive) return;
        var kind = FullscreenDetector.Detect();
        if (kind == _lastFullscreen) return;
        _lastFullscreen = kind;
        if (kind == FullscreenKind.Exclusive)
        {
            Log.Info("Exclusive fullscreen detected");
            _vm.ShowBanner("A game is running in exclusive fullscreen — subtitles cannot appear over it. Switch the game to borderless/windowed fullscreen.", warning: true);
            _tray?.ShowBalloonTip(4000, "VoiceSync X", "Exclusive fullscreen detected. Switch the game to borderless fullscreen to see subtitles.", WinForms.ToolTipIcon.Warning);
        }
    }

    private void RegisterHotkey(string text)
    {
        _hotkey ??= new HotkeyManager();
        _hotkey.Pressed -= OnHotkey;
        _hotkey.Pressed += OnHotkey;
        if (!HotkeyGesture.TryParse(text, out var g))
        {
            _vm.HotkeyStatus = "Invalid hotkey.";
            return;
        }
        _vm.HotkeyStatus = _hotkey.Register(g)
            ? $"Press {g} anywhere — even in a game — to start or stop."
            : $"{g} is already used by another application. Choose a different combination.";
    }

    private async void OnHotkey() => await _vm.ToggleAsync();

    private void CreateTray()
    {
        _tray = new WinForms.NotifyIcon
        {
            Text = "VoiceSync X",
            Icon = LoadTrayIcon(),
            Visible = true,
        };
        var menu = new WinForms.ContextMenuStrip { ShowImageMargin = false };
        menu.Items.Add("Open VoiceSync X", null, (_, _) => ShowMain());
        var toggle = new WinForms.ToolStripMenuItem("Start translating", null, async (_, _) => await _vm.ToggleAsync()) { Name = "toggle" };
        menu.Items.Add(toggle);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Quit", null, (_, _) => Quit());
        _tray.ContextMenuStrip = menu;
        _tray.MouseClick += (_, args) =>
        {
            if (args.Button == WinForms.MouseButtons.Left) Dispatcher.BeginInvoke(ShowMain);
        };
    }

    private static System.Drawing.Icon LoadTrayIcon()
    {
        var info = GetResourceStream(new Uri("pack://application:,,,/Assets/voicesyncx.ico"));
        return info is null ? System.Drawing.SystemIcons.Application : new System.Drawing.Icon(info.Stream, WinForms.SystemInformation.SmallIconSize);
    }

    private void UpdateTray()
    {
        if (_tray?.ContextMenuStrip?.Items["toggle"] is WinForms.ToolStripMenuItem item)
            item.Text = _vm.IsActive ? "Stop translating" : "Start translating";
        if (_tray is not null) _tray.Text = _vm.IsActive ? "VoiceSync X — translating" : "VoiceSync X";
    }

    private void ShowMain()
    {
        if (!_main.IsVisible) _main.Show();
        if (_main.WindowState == WindowState.Minimized) _main.WindowState = WindowState.Normal;
        _main.Activate();
        _main.Topmost = true;
        _main.Topmost = false;
        _main.Focus();
    }

    private async void Quit()
    {
        if (_exiting) return;
        _exiting = true;
        _vm.FlushSave();
        _hotkey?.Dispose();
        if (_tray is not null)
        {
            _tray.Visible = false;
            _tray.Dispose();
        }
        try { await _pipeline.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(8)); }
        catch (Exception ex) { Log.Warn($"Shutdown: {ex.Message}"); }
        _main.AllowClose = true;
        _main.Close();
        _overlay.Close();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _exiting = true;
        _activateEvent?.Set();
        _tray?.Dispose();
        _updates?.Dispose();
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }
}
