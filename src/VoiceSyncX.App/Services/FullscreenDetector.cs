using System;
using VoiceSyncX.App.Interop;

namespace VoiceSyncX.App.Services;

public enum FullscreenKind
{
    None,
    /// <summary>A window covers the whole monitor but is composed by DWM — the overlay is visible.</summary>
    Borderless,
    /// <summary>Direct3D exclusive fullscreen. No top-level window can draw above it.</summary>
    Exclusive,
}

/// <summary>
/// Detects how the foreground application is presenting. Read-only: uses documented shell/user32
/// queries, never touches the game's process (no injection, no hooks — anti-cheat safe).
/// </summary>
public static class FullscreenDetector
{
    public static FullscreenKind Detect()
    {
        if (NativeMethods.SHQueryUserNotificationState(out var state) == 0 &&
            state == NativeMethods.QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN)
        {
            return FullscreenKind.Exclusive;
        }

        var fg = NativeMethods.GetForegroundWindow();
        if (fg == IntPtr.Zero || !NativeMethods.GetWindowRect(fg, out var r)) return FullscreenKind.None;

        var cls = new System.Text.StringBuilder(64);
        NativeMethods.GetClassName(fg, cls, cls.Capacity);
        var name = cls.ToString();
        if (name is "Progman" or "WorkerW" or "Shell_TrayWnd") return FullscreenKind.None;

        NativeMethods.GetWindowThreadProcessId(fg, out var pid);
        if (pid == (uint)Environment.ProcessId) return FullscreenKind.None;

        var mon = NativeMethods.MonitorFromWindow(fg, NativeMethods.MONITOR_DEFAULTTONEAREST);
        var info = new NativeMethods.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (!NativeMethods.GetMonitorInfo(mon, ref info)) return FullscreenKind.None;

        var m = info.rcMonitor;
        bool covers = r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
        return covers ? FullscreenKind.Borderless : FullscreenKind.None;
    }
}
