namespace XIVHelper.Field;

public enum StanceRelease
{
    NoTank,
    LeftRaid,
    NotTank,
    SwitchedOff,
    Unloaded,
}

/// <summary>RSR's own switch for one action of its current rotation.</summary>
public enum StanceSwitch
{
    Unknown,   // RSR's action list cannot be read
    Absent,    // RSR has no rotation loaded that holds the action
    On,
    Off,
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
    // job to its stance action: Iron Will, Defiance, Grit, Royal Guard
    public static readonly IReadOnlyDictionary<uint, uint> StanceActions = new Dictionary<uint, uint>
    {
        [1] = 28, [19] = 28, [3] = 48, [21] = 48, [32] = 3629, [37] = 16142,
    };

    // what each stance action turns into while its stance is on: the four Release actions
    public static readonly IReadOnlyDictionary<uint, uint> ReleaseActions = new Dictionary<uint, uint>
    {
        [28] = 32065, [48] = 32066, [3629] = 32067, [16142] = 32068,
    };

    public const double PollSeconds = 0.5;
    public const double RetrySeconds = 5;
    public const int ConfirmTries = 3;
    public const string RsrCommand = "/rotation";
    public const string MarkerPrefix = "stance-hold-";
    public const long StartSlackTicks = 2 * TimeSpan.TicksPerSecond;
    // what the first build held instead; a marker without a job is one of its holds
    public const string LegacyReleaseCommand = "/rotation Settings AutoTankStance true";

    public readonly record struct Seen(byte Role, uint Hp, bool Stance);

    /// <summary>Who has RSR's stance action switched off: a game process, told apart from a later one with the same id
    /// by its start time, and the job whose action it is. Job 0 is a marker of the first build.</summary>
    public readonly record struct Marker(int Pid, long StartTicks, uint Job = 0, uint Action = 0);

    public static bool HasStance(IEnumerable<uint> statuses) => statuses.Any(StanceStatuses.Contains);

    /// <summary>RSR's own test without the party limit: a living tank other than the player with a stance.</summary>
    public static bool AnotherTankHolds(IEnumerable<Seen> others) => others.Any(o => o.Role == TankRole && o.Hp > 0 && o.Stance);

    public static bool InScope(bool enabled, bool pvp, uint zoneUse, byte ownRole)
        => enabled && !pvp && zoneUse == AllianceRaidUse && ownRole == TankRole;

    public static uint? StanceAction(uint job) => StanceActions.TryGetValue(job, out var action) ? action : null;

    /// <summary>RSR's per-action switch, the one its Actions tab shows. Off, no rule of RSR's can press the action, and a
    /// press of the player's own still goes through. The change stays in RSR's memory until RSR next saves.</summary>
    public static string SwitchCommand(string actionName, bool on) => $"{RsrCommand} ToggleActions {actionName} {(on ? "true" : "false")}";

    /// <summary>Why a hold ends, for the log; the first cause that applies.</summary>
    public static StanceRelease WhyReleased(bool enabled, bool pvp, uint zoneUse, byte ownRole)
        => !enabled ? StanceRelease.SwitchedOff
            : pvp || zoneUse != AllianceRaidUse ? StanceRelease.LeftRaid
            : ownRole != TankRole ? StanceRelease.NotTank
            : StanceRelease.NoTank;

    public static string MarkerName(int pid) => $"{MarkerPrefix}{pid}.txt";

    public static string MarkerLine(Marker marker, DateTime at)
        => $"{marker.Pid} {marker.StartTicks} {at:yyyy-MM-dd HH:mm:ss} {marker.Job} {marker.Action}";

    public static Marker? ParseMarker(string? line)
    {
        var parts = (line ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || !int.TryParse(parts[0], out var pid) || !long.TryParse(parts[1], out var start)) return null;
        return parts.Length >= 6 && uint.TryParse(parts[4], out var job) && uint.TryParse(parts[5], out var action)
            ? new Marker(pid, start, job, action)
            : new Marker(pid, start);
    }

    /// <summary>True when no session stands behind a marker any more: its process is gone, its id went to a later launch,
    /// or it is this process's own from before a plugin reload. Never asked about the marker of a hold in progress.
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
        : "alliance stance watch off; RSR's switch for your stance action is left alone.";

    public const string HoldLine = "another tank has stance on; RSR will not raise yours.";
    public const string NoTankLine = "no other tank has stance on now; RSR may raise yours.";
    public const string RecoveredLine = "RSR had your stance action switched off; the stance watch switched it back on.";

    public static string HoldTrace(int tanks, int withStance, uint territory, uint action)
        => $"stance: hold, {withStance} of {tanks} other tank(s) with stance, territory {territory}, action {action} off in RSR";

    public static string ReleaseTrace(StanceRelease why, uint territory, uint action)
        => $"stance: release ({why}), territory {territory}, action {action} on in RSR";

    public static string UnqueuedTrace(uint action, bool done)
        => done ? $"stance: RSR no longer queues presses of action {action}" : $"stance: RSR still queues presses of action {action}; a press with no target may be repeated by RSR";

    public static string NewTankJobTrace(uint job) => $"stance: tank job {job} is new to this build; its stance is not watched or held";

    public static string BrokenNote(string problem, DateTime at)
        => $"the alliance stance watch stopped working on {Moment.Kept(at)} ({problem}); RSR raises the tank stance in alliance raids as before";

    public static string MarkerNote(string problem, DateTime at)
        => $"the alliance stance watch could not write its marker on {Moment.Kept(at)} ({problem}); it holds nothing until that works";

    public static string DeafNote(bool on, uint action, DateTime at)
        // the moment in brackets: after "switch action N on" a second "on" would read as part of it
        => $"RSR did not switch action {action} {(on ? "on" : "off")} for the alliance stance watch ({Moment.Kept(at)}, {ConfirmTries} tries); "
           + (on ? "RSR will not raise the tank stance on this job until its Actions tab has it ticked again" : "RSR raises the tank stance as before");

    public static string QueueNote(uint action, DateTime at)
        => $"RSR still queues presses of the stance button (action {action}) on {Moment.Kept(at)}; a stance dropped with nothing targeted may come back";

    public static string BlindNote(DateTime at)
        => $"the alliance stance watch could not read RSR's action switches on {Moment.Kept(at)}; it sends its changes unchecked";
}
