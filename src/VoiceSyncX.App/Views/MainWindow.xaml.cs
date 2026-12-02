using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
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

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!AllowClose)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void OnGoToModels(object sender, RoutedEventArgs e) => Vm.SelectedTab = 3;

    private void OnOpenNotices(object sender, RoutedEventArgs e)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "THIRD_PARTY_NOTICES.md");
        if (File.Exists(path)) Process.Start(new ProcessStartInfo("notepad.exe", $"\"{path}\"") { UseShellExecute = false });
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
            Vm.HotkeyStatus = "Use at least one modifier (Ctrl, Alt, Shift or Win), or an F-key.";
            return;
        }
        Vm.Hotkey = gesture.ToString();
        Keyboard.ClearFocus();
    }
}
