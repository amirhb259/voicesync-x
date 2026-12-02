using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using VoiceSyncX.App.Services;
using VoiceSyncX.App.ViewModels;

namespace VoiceSyncX.App.Views;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        Vm = vm;
    }

    public MainViewModel Vm { get; }

    /// <summary>When false, closing the window only hides it to the tray.</summary>
    public bool AllowClose { get; set; }

    public event Action? HiddenToTray;

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!AllowClose)
        {
            e.Cancel = true;
            Hide();
            HiddenToTray?.Invoke();
        }
        base.OnClosing(e);
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void OnGoToModels(object sender, RoutedEventArgs e) => Vm.SelectedTab = 3;

    /// <summary>Short fade + 6 px rise when switching pages.</summary>
    private void OnTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, Tabs) || !IsLoaded) return;
        if (Tabs.Template.FindName("PART_SelectedContentHost", Tabs) is not ContentPresenter host) return;
        var duration = TimeSpan.FromMilliseconds(170);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        host.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = ease });
        // Template-defined transforms are frozen; animate a fresh one.
        var t = new TranslateTransform();
        host.RenderTransform = t;
        t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(6, 0, duration) { EasingFunction = ease });
    }

    private void OnOpenNotices(object sender, RoutedEventArgs e)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "THIRD_PARTY_NOTICES.md");
        if (File.Exists(path))
        {
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "notepad.exe")) { UseShellExecute = false };
            psi.ArgumentList.Add(path);
            Process.Start(psi)?.Dispose();
        }
    }

    private void OnHotkeyKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.Tab)
            return;
        if (key == Key.Escape)
        {
            Keyboard.ClearFocus();
            return;
        }
        var gesture = new HotkeyGesture(Keyboard.Modifiers, key);
        if (!HotkeyGesture.TryParse(gesture.ToString(), out _))
        {
            Vm.HotkeyStatus = "Bitte mindestens eine Zusatztaste (Strg, Alt, Umschalt oder Win) verwenden – oder eine F-Taste.";
            return;
        }
        Vm.Hotkey = gesture.ToString();
        Keyboard.ClearFocus();
    }
}
