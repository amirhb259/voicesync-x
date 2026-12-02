using System;
using System.Globalization;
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
using VoiceSyncX.Update;
using WinForms = System.Windows.Forms;

namespace VoiceSyncX.App;

public partial class App : Application
{
    // VOICESYNCX_INSTANCE gives a separate instance (used by automated UI tests next to a real install).
    private static readonly string InstanceSuffix =
        Environment.GetEnvironmentVariable("VOICESYNCX_INSTANCE") is { Length: > 0 } s && s.All(char.IsLetterOrDigit) ? "." + s : "";
    private static readonly string InstanceMutexName = @"Local\VoiceSyncX.SingleInstance" + InstanceSuffix;
    private static readonly string ActivateEventName = @"Local\VoiceSyncX.Activate" + InstanceSuffix;

    private Mutex? _instanceMutex;
    private bool _ownsMutex;
    private EventWaitHandle? _activateEvent;
    private SettingsStore? _store;
    private AppSettings? _settings;
    private TranslationPipeline? _pipeline;
    private UpdateService? _updates;
    private MainViewModel? _vm;
    private MainWindow? _main;
    private OverlayWindow? _overlay;
    private UpdateWindow? _updateWindow;
    private HotkeyManager? _hotkey;
    private WinForms.NotifyIcon? _tray;
    private readonly SubtitleBoard _board = new();
    private DispatcherTimer? _boardTimer;
    private DispatcherTimer? _fullscreenTimer;
    private FullscreenKind _lastFullscreen;
    private bool _exiting;
    private bool _trayHintShown;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var german = CultureInfo.GetCultureInfo("de-DE");
        CultureInfo.DefaultThreadCurrentUICulture = german;
        Thread.CurrentThread.CurrentUICulture = german;

        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error("Unhandled UI exception", args.Exception);
            args.Handled = true;
            if (_vm is not null) _vm.ShowBanner($"Unerwarteter Fehler: {UserMessages.Describe(args.Exception)}", warning: true);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log.Error("Fatal exception", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error("Unobserved task exception", args.Exception);
            args.SetObserved();
        };

        try
        {
            if (e.Args.Contains("--uninstall", StringComparer.OrdinalIgnoreCase))
            {
                RunUninstaller();
                return;
            }
            StartApplication(e.Args);
        }
        catch (Exception ex)
        {
            // Never leave a window-less instance holding the single-instance lock.
            Log.Error("Startup failed", ex);
            MessageBox.Show($"VoiceSync X konnte nicht gestartet werden.\n\n{UserMessages.Describe(ex)}\n\nDetails stehen im Diagnoseprotokoll:\n{AppPaths.LogsDirectory}",
                "VoiceSync X", MessageBoxButton.OK, MessageBoxImage.Error);
            _tray?.Dispose();
            Shutdown(1);
        }
    }

    private void RunUninstaller()
    {
        var layout = InstallLayout.FromAppDirectory(AppContext.BaseDirectory, out var version);
        if (layout is null)
        {
            MessageBox.Show("Diese Ausführung ist nicht installiert und muss nicht deinstalliert werden.", "VoiceSync X", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }
        var w = new UninstallWindow(layout, version);
        MainWindow = w;
        // Exit explicitly when the window closes: the final cleanup waits for this process to end
        // before it can remove the program folder.
        w.Closed += (_, _) =>
        {
            // Safety net first, in case the regular shutdown below fails.
            _ = Task.Run(async () =>
            {
                await Task.Delay(3000).ConfigureAwait(false);
                Environment.Exit(0);
            });
            Shutdown();
        };
        w.Show();
    }

    private void StartApplication(string[] args)
    {
        _instanceMutex = new Mutex(true, InstanceMutexName, out _ownsMutex);
        if (!_ownsMutex)
        {
            // Already running: bring the existing window to the front and exit.
            try { EventWaitHandle.OpenExisting(ActivateEventName).Set(); } catch { /* ignore */ }
            Shutdown();
            return;
        }

        Log.Info($"VoiceSync X {typeof(App).Assembly.GetName().Version} starting on Windows {Environment.OSVersion.Version}");
        _store = SettingsStore.Default();
        _settings = _store.Load();
        _pipeline = new TranslationPipeline();
        _updates = new UpdateService { PrepareShutdownAsync = PrepareShutdownAsync };
        _vm = new MainViewModel(_store, _settings, _pipeline, _updates, Dispatcher);
        _main = new MainWindow(_vm);
        _main.HiddenToTray += OnHiddenToTray;
        _overlay = new OverlayWindow();
        _overlay.ApplySettings(_settings.Overlay);
        ApplyBoardSettings();

        WireEvents();
        CreateTray();
        RegisterHotkey(_settings.Hotkey);

        _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
        new Thread(() =>
        {
            while (_activateEvent.WaitOne())
            {
                if (_exiting) return;
                Dispatcher.BeginInvoke(ShowMain);
            }
        }) { IsBackground = true, Name = "Activation listener" }.Start();

        bool startHidden = _settings.StartMinimized || args.Contains("--minimized");
        if (!startHidden) _main.Show();

        var rollback = _updates.TakeRollbackNotice();
        if (rollback is not null)
            _vm.ShowBanner($"Version {rollback.FromVersion} ließ sich nicht starten. Version {rollback.ToVersion} wurde wiederhergestellt. ({rollback.Reason})", warning: true);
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
        var pipeline = _pipeline!;
        var vm = _vm!;
        var overlay = _overlay!;

        pipeline.SubtitleReady += s => Dispatcher.BeginInvoke(() =>
        {
            _board.Add(s);
            vm.OnSubtitle(s);
        });
        pipeline.UserSpeaking += () => Dispatcher.BeginInvoke(_board.OnUserSpeaking);
        pipeline.StateChanged += (state, _) => Dispatcher.BeginInvoke(() =>
        {
            if (state != PipelineState.Listening) _board.Clear();
            UpdateTray();
        });

        _board.Changed += () =>
        {
            if (!overlay.IsEditMode) overlay.ShowSubtitles(_board.Visible);
        };
        _boardTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => _board.Tick(), Dispatcher);
        _boardTimer.Start();

        vm.OverlaySettingsChanged += () =>
        {
            overlay.ApplySettings(_settings!.Overlay);
            ApplyBoardSettings();
        };
        vm.PreviewRequested += () =>
        {
            overlay.ShowPreview();
            var t = new DispatcherTimer(TimeSpan.FromSeconds(Math.Max(3, _settings!.Overlay.HideAfterSeconds)), DispatcherPriority.Background, (s, _) =>
            {
                ((DispatcherTimer)s!).Stop();
                if (!overlay.IsEditMode) overlay.ShowSubtitles(_board.Visible);
            }, Dispatcher);
            t.Start();
        };
        vm.EditPositionRequested += editing =>
        {
            overlay.SetEditMode(editing);
            if (!editing) overlay.ShowSubtitles(_board.Visible);
        };
        overlay.PositionEdited += (anchor, x, y, monitor) => vm.ApplyDraggedPosition(anchor, x, y, monitor);
        vm.HotkeyChangeRequested += RegisterHotkey;
        vm.UpdateAvailable += manifest =>
        {
            if (_updateWindow is not null) return; // only one update overlay at a time
            _updateWindow = new UpdateWindow(_updates!, manifest);
            _updateWindow.Skipped += v => vm.SkipVersion(v);
            _updateWindow.Closed += (_, _) => _updateWindow = null;
            _updateWindow.Show();
        };

        _fullscreenTimer = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) => CheckFullscreen(), Dispatcher);
        _fullscreenTimer.Start();
    }

    private void ApplyBoardSettings()
    {
        _board.MaxLines = _settings!.Overlay.MaxLines;
        _board.HideAfter = TimeSpan.FromSeconds(_settings.Overlay.HideAfterSeconds);
        _board.HideOnUserSpeech = _settings.HideOnMicSpeech;
    }

    private void CheckFullscreen()
    {
        if (_vm is null || !_vm.IsActive) return;
        var kind = FullscreenDetector.Detect();
        if (kind == _lastFullscreen) return;
        _lastFullscreen = kind;
        if (kind == FullscreenKind.Exclusive)
        {
            Log.Info("Exclusive fullscreen detected");
            _vm.ShowBanner("Ein Spiel läuft im exklusiven Vollbildmodus – darüber können keine Untertitel erscheinen. Bitte im Spiel „Randloses Fenster“ oder „Fenster-Vollbild“ wählen.", warning: true);
            _tray?.ShowBalloonTip(5000, "VoiceSync X", "Exklusiver Vollbildmodus erkannt. Für Untertitel im Spiel den randlosen Vollbildmodus wählen.", WinForms.ToolTipIcon.Warning);
        }
    }

    private void RegisterHotkey(string text)
    {
        _hotkey ??= new HotkeyManager();
        _hotkey.Pressed -= OnHotkey;
        _hotkey.Pressed += OnHotkey;
        if (!HotkeyGesture.TryParse(text, out var g))
        {
            _vm!.HotkeyStatus = "Ungültiges Tastenkürzel.";
            return;
        }
        _vm!.HotkeyStatus = _hotkey.Register(g)
            ? $"Drücken Sie {g.ToGermanString()} – auch im Spiel –, um die Übersetzung zu starten oder zu beenden."
            : $"{g.ToGermanString()} wird bereits von einem anderen Programm verwendet. Bitte eine andere Kombination wählen.";
    }

    private async void OnHotkey()
    {
        try { await _vm!.ToggleAsync(); }
        catch (Exception ex) { Log.Error("Hotkey toggle failed", ex); }
    }

    private void CreateTray()
    {
        _tray = new WinForms.NotifyIcon
        {
            Text = "VoiceSync X",
            Icon = LoadTrayIcon(),
            Visible = true,
        };
        var menu = new WinForms.ContextMenuStrip { ShowImageMargin = false };
        menu.Items.Add("VoiceSync X öffnen", null, (_, _) => Dispatcher.BeginInvoke(ShowMain));
        var toggle = new WinForms.ToolStripMenuItem("Übersetzung starten", null, (_, _) => Dispatcher.BeginInvoke(OnHotkey)) { Name = "toggle" };
        menu.Items.Add(toggle);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Beenden", null, (_, _) => Dispatcher.BeginInvoke(Quit));
        TrayMenuRenderer.Apply(menu);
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
            item.Text = _vm!.IsActive ? "Übersetzung beenden" : "Übersetzung starten";
        if (_tray is not null) _tray.Text = _vm!.IsActive ? "VoiceSync X – übersetzt" : "VoiceSync X";
    }

    private void OnHiddenToTray()
    {
        if (_trayHintShown) return;
        _trayHintShown = true;
        _tray?.ShowBalloonTip(4000, "VoiceSync X läuft weiter", "Über das Symbol im Infobereich öffnen oder beenden.", WinForms.ToolTipIcon.Info);
    }

    private void ShowMain()
    {
        if (_main is null) return;
        if (!_main.IsVisible) _main.Show();
        if (_main.WindowState == WindowState.Minimized) _main.WindowState = WindowState.Normal;
        _main.Activate();
        _main.Topmost = true;
        _main.Topmost = false;
        _main.Focus();
    }

    /// <summary>Saves settings, stops audio, releases GPU memory and the tray icon.</summary>
    private async Task PrepareShutdownAsync()
    {
        _exiting = true;
        _vm?.FlushSave();
        _hotkey?.Dispose();
        _hotkey = null;
        if (_tray is not null)
        {
            _tray.Visible = false;
            _tray.Dispose();
            _tray = null;
        }
        if (_pipeline is not null)
        {
            try { await _pipeline.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(8)); }
            catch (Exception ex) { Log.Warn($"Shutdown: {ex.Message}"); }
        }
    }

    private async void Quit()
    {
        if (_exiting) return;
        await PrepareShutdownAsync();
        if (_main is not null)
        {
            _main.AllowClose = true;
            _main.Close();
        }
        _overlay?.Close();
        _updateWindow?.Close();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _exiting = true;
        try { _activateEvent?.Set(); } catch { /* ignore */ }
        _vm?.FlushSave();
        _tray?.Dispose();
        _updates?.Dispose();
        if (_ownsMutex)
        {
            try { _instanceMutex?.ReleaseMutex(); } catch { /* ignore */ }
        }
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }
}
