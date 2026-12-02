using System;
using Microsoft.Win32;
using VoiceSyncX.Core;
using VoiceSyncX.Update;

namespace VoiceSyncX.App.Services;

/// <summary>"Mit Windows starten": a per-user Run entry pointing at the installed launcher.</summary>
public sealed class AutostartService
{
    private readonly InstallLayout? _layout;

    public AutostartService(InstallLayout? layout) => _layout = layout;

    /// <summary>Only an installed copy can register itself (a portable copy may move).</summary>
    public bool IsAvailable => _layout is not null;

    private string Command => $"\"{_layout!.LauncherPath}\" --minimized";

    public bool IsEnabled
    {
        get
        {
            if (!IsAvailable) return false;
            using var key = Registry.CurrentUser.OpenSubKey(Uninstall.RunKey);
            return string.Equals(key?.GetValue(Uninstall.RunValue) as string, Command, StringComparison.OrdinalIgnoreCase);
        }
    }

    public bool TrySet(bool enabled)
    {
        if (!IsAvailable) return false;
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(Uninstall.RunKey);
            if (enabled) key.SetValue(Uninstall.RunValue, Command);
            else key.DeleteValue(Uninstall.RunValue, throwOnMissingValue: false);
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"Autostart change failed: {ex.Message}");
            return false;
        }
    }
}
