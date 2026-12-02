namespace VoiceSyncX.Update;

public enum LaunchAction
{
    /// <summary>Start the current version and exit.</summary>
    Launch,
    /// <summary>Start the current (pending) version and watch it until it reports healthy.</summary>
    LaunchAndVerify,
    /// <summary>Roll back to the previous version, then start it.</summary>
    RollbackThenLaunch,
    /// <summary>Nothing runnable is installed.</summary>
    Broken,
}

public sealed record LaunchPlan(LaunchAction Action, string? Version, string? Reason = null);

/// <summary>Pure decision logic of the launcher (unit-tested without processes).</summary>
public static class LaunchPlanner
{
    public const int MaxStartAttempts = 2;

    public static LaunchPlan Plan(InstallState state, Func<string, bool> appExists, Func<string, bool> isHealthy)
    {
        var current = state.Current;
        if (current is null || !appExists(current))
        {
            if (state.Previous is not null && !state.BadVersions.Contains(state.Previous) && appExists(state.Previous))
                return new LaunchPlan(LaunchAction.RollbackThenLaunch, state.Previous, $"Die Programmdateien von Version {current ?? "?"} fehlen.");
            return new LaunchPlan(LaunchAction.Broken, null, "Keine installierte Version gefunden. Bitte VoiceSync X neu installieren.");
        }

        if (state.Pending is { } pending && pending.Version == current)
        {
            if (isHealthy(current))
                return new LaunchPlan(LaunchAction.Launch, current); // healthy but not yet confirmed
            if (pending.Attempts >= MaxStartAttempts && state.Previous is not null && !state.BadVersions.Contains(state.Previous) && appExists(state.Previous))
                return new LaunchPlan(LaunchAction.RollbackThenLaunch, state.Previous,
                    $"Version {current} ließ sich {pending.Attempts}-mal nicht starten.");
            return new LaunchPlan(LaunchAction.LaunchAndVerify, current);
        }

        return new LaunchPlan(LaunchAction.Launch, current);
    }
}
