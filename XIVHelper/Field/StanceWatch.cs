namespace XIVHelper.Field;

public enum StanceStep
{
    None,
    Hold,
    Release,
}

public enum StanceRelease
{
    NoTank,
    LeftRaid,
    NotTank,
    SwitchedOff,
    LoggedOut,
    Unloaded,
}

/// <summary>In an alliance raid, keeps Rotation Solver Reborn from raising the tank stance while another tank has one.
/// RSR counts only the tanks of the player's own party, and an alliance raid party has a single tank.</summary>
public static class StanceWatch
{
    // TerritoryIntendedUse of all 18 alliance raids and of no other duty (game tables, 2026-11-29)
    public const uint AllianceRaidUse = 8;
    public const byte TankRole = 1;   // ClassJob.Role
    // Iron Will, Defiance, Grit, Royal Guard and the second Defiance row: the five RSR counts
    public static readonly IReadOnlySet<uint> StanceStatuses = new HashSet<uint> { 79, 91, 743, 1833, 3124 };
    // a tank job outside these has a stance this list may not hold yet
    public static readonly IReadOnlySet<uint> KnownTankJobs = new HashSet<uint> { 1, 3, 19, 21, 32, 37 };

    public const double PollSeconds = 0.5;
    public const double RetrySeconds = 5;
    public const int ConfirmTries = 3;
    public const string RsrCommand = "/rotation";
    public const string Setting = "AutoTankStance";   // RSR's "Use tank stance"
    // RSR writes its settings file at every change made this way
    public const string HoldCommand = RsrCommand + " Settings " + Setting + " false";
    public const string ReleaseCommand = RsrCommand + " Settings " + Setting + " true";
    public const string MarkerPrefix = "stance-hold-";
    public const long StartSlackTicks = 2 * TimeSpan.TicksPerSecond;

    public readonly record struct Seen(byte Role, uint Hp, bool Stance);

    /// <summary>Who holds RSR's switch off: a game process, told apart from a later one with the same id by its start time.</summary>
    public readonly record struct Marker(int Pid, long StartTicks);

    public static bool HasStance(IEnumerable<uint> statuses) => statuses.Any(StanceStatuses.Contains);

    /// <summary>RSR's own test without the party limit: a living tank other than the player with a stance.</summary>
    public static bool AnotherTankHolds(IEnumerable<Seen> others) => others.Any(o => o.Role == TankRole && o.Hp > 0 && o.Stance);

    public static bool InScope(bool enabled, bool pvp, uint zoneUse, byte ownRole)
        => enabled && !pvp && zoneUse == AllianceRaidUse && ownRole == TankRole;

    public static StanceStep Next(bool holding, bool shouldHold)
        => holding == shouldHold ? StanceStep.None : shouldHold ? StanceStep.Hold : StanceStep.Release;

    /// <summary>Why a hold ends, for the log; the first cause that applies.</summary>
    public static StanceRelease WhyReleased(bool enabled, bool pvp, uint zoneUse, byte ownRole)
        => !enabled ? StanceRelease.SwitchedOff
            : pvp || zoneUse != AllianceRaidUse ? StanceRelease.LeftRaid
            : ownRole != TankRole ? StanceRelease.NotTank
            : StanceRelease.NoTank;

    public static string MarkerName(int pid) => $"{MarkerPrefix}{pid}.txt";

    public static string MarkerLine(Marker marker, DateTime at) => $"{marker.Pid} {marker.StartTicks} {at:yyyy-MM-dd HH:mm:ss}";

    public static Marker? ParseMarker(string? line)
    {
        var parts = (line ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 && int.TryParse(parts[0], out var pid) && long.TryParse(parts[1], out var start) ? new Marker(pid, start) : null;
    }

    /// <summary>True when no session stands behind a marker any more: its process is gone, its id went to a later launch,
    /// or it is this process's own from before a plugin reload. Never asked about the marker a watcher holds itself.
    /// <paramref name="startOf"/> gives a running process's start time, or null when none has that id.</summary>
    public static bool Orphaned(Marker? marker, Marker self, Func<int, long?> startOf)
    {
        if (marker is not { } m || m.Pid == self.Pid) return true;
        return startOf(m.Pid) is not { } start || Math.Abs(start - m.StartTicks) > StartSlackTicks;
    }

    // on unless the file says off
    public static bool ReadSwitch(bool fileExists, string? firstLine)
        => !fileExists || !string.Equals(firstLine?.Trim(), "off", StringComparison.OrdinalIgnoreCase);

    public static string ToggleLine(bool on, bool holding) => on
        ? "alliance stance watch on: in an alliance raid RSR does not raise your tank stance while another tank has one."
          + (holding ? " Holding it off right now." : "")
        : "alliance stance watch off; RSR's \"Use tank stance\" is left alone.";

    public const string HoldLine = "another tank has stance on; RSR will not raise yours.";
    public const string NoTankLine = "no other tank has stance on now; RSR may raise yours.";
    public const string RecoveredLine = "RSR's \"Use tank stance\" was off; the stance watch switched it back on.";

    public static string HoldTrace(int tanks, int withStance, uint territory)
        => $"stance: hold, {withStance} of {tanks} other tank(s) with stance, territory {territory}";

    public static string ReleaseTrace(StanceRelease why, uint territory) => $"stance: release ({why}), territory {territory}";

    public static string NewTankJobTrace(uint job) => $"stance: tank job {job} is new to this build; its stance may not be counted";

    public static string BrokenNote(string problem, DateTime at)
        => $"the alliance stance watch stopped working at {at:HH:mm} ({problem}); RSR raises the tank stance in alliance raids as before";

    public static string UnsavedNote(bool unreadable, DateTime at) => unreadable
        ? $"RSR's settings file had no readable \"Use tank stance\" at {at:HH:mm} ({ConfirmTries} tries); the stance watch cannot confirm what it sets"
        : $"RSR did not save \"Use tank stance\" back on at {at:HH:mm} ({ConfirmTries} tries); it may be off after the next launch until the stance watch sets it";

    public static string MarkerNote(string problem, DateTime at)
        => $"the alliance stance watch could not write its marker at {at:HH:mm} ({problem}); it holds nothing until that works";
}
