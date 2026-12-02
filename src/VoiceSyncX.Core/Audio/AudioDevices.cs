using System.Diagnostics;
using NAudio.CoreAudioApi;

namespace VoiceSyncX.Core.Audio;

public sealed record AudioDeviceInfo(string Id, string Name, bool IsDefault)
{
    public override string ToString() => IsDefault ? $"{Name} (default)" : Name;
}

public sealed record AudioAppInfo(uint ProcessId, string ProcessName, string Title, bool IsActive)
{
    public override string ToString() => string.IsNullOrWhiteSpace(Title) ? ProcessName : $"{ProcessName} — {Title}";
}

public static class AudioDevices
{
    /// <summary>Well-known voice / browser / game launcher processes shown even if not currently playing.</summary>
    public static readonly string[] SuggestedApps =
    {
        "Discord", "chrome", "msedge", "firefox", "opera", "brave", "vivaldi", "steam", "TeamSpeak", "ts3client_win64", "Skype", "Teams", "ms-teams", "Zoom",
    };

    public static IReadOnlyList<AudioDeviceInfo> GetDevices(DataFlow flow)
    {
        using var enumerator = new MMDeviceEnumerator();
        string? defaultId = null;
        try
        {
            defaultId = enumerator.GetDefaultAudioEndpoint(flow, flow == DataFlow.Capture ? Role.Communications : Role.Multimedia).ID;
        }
        catch { /* no default device */ }

        var list = new List<AudioDeviceInfo>();
        foreach (var d in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
        {
            list.Add(new AudioDeviceInfo(d.ID, d.FriendlyName, d.ID == defaultId));
        }
        return list;
    }

    /// <summary>Processes that currently own an audio session on any active playback device.</summary>
    public static IReadOnlyList<AudioAppInfo> GetAudioApps()
    {
        var result = new Dictionary<uint, AudioAppInfo>();
        using var enumerator = new MMDeviceEnumerator();
        foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            try
            {
                var sessions = device.AudioSessionManager.Sessions;
                for (int i = 0; i < sessions.Count; i++)
                {
                    var s = sessions[i];
                    uint pid = s.GetProcessID;
                    if (pid == 0 || pid == (uint)Environment.ProcessId || result.ContainsKey(pid)) continue;
                    try
                    {
                        using var p = Process.GetProcessById((int)pid);
                        result[pid] = new AudioAppInfo(pid, p.ProcessName, SafeTitle(p), s.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive);
                    }
                    catch { /* process exited */ }
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"Session enumeration failed on {device.FriendlyName}: {ex.Message}");
            }
        }
        return result.Values.OrderByDescending(a => a.IsActive).ThenBy(a => a.ProcessName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// Finds the processes to capture for an application name. Prefers processes that own an audio
    /// session (e.g. Discord's voice child process); falls back to the root processes of that name,
    /// whose process tree is then included by process loopback.
    /// </summary>
    public static (IReadOnlyList<uint> Pids, bool FromSessions) ResolveCaptureTargets(string processName, IReadOnlyList<AudioAppInfo> audioApps)
    {
        var withSession = audioApps
            .Where(a => a.ProcessName.Equals(processName, StringComparison.OrdinalIgnoreCase))
            .Select(a => a.ProcessId)
            .ToList();
        if (withSession.Count > 0) return (withSession, true);

        var procs = Process.GetProcessesByName(processName);
        try
        {
            var ids = procs.Select(p => (uint)p.Id).ToHashSet();
            var roots = new List<uint>();
            foreach (var p in procs)
            {
                uint parent = ProcessTree.GetParentProcessId((uint)p.Id);
                if (!ids.Contains(parent)) roots.Add((uint)p.Id);
            }
            return (roots, false);
        }
        finally
        {
            foreach (var p in procs) p.Dispose();
        }
    }

    private static string SafeTitle(Process p)
    {
        try { return p.MainWindowTitle; } catch { return ""; }
    }
}
