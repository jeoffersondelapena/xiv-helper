namespace XIVHelper;

public enum Step
{
    LoadIinact,
    RestartParser,
    LoadBrowsingway,
    RestartRenderer,
}

/// <summary>What one plugin says about itself, or that it could not be asked. Waits: not loaded because its build is
/// for an older game version, which no repair here can change.</summary>
public readonly record struct Report(bool Loaded, bool Healthy, string Status, bool Waits = false)
{
    public static Report Absent(string detail, bool waits = false) => new(false, false, detail, waits);
}

public static class Doctor
{
    public const string RepairWords = "overlays fix";

    // two words: "overlays" alone says nothing of what it does, and leaves room for more
    public static bool IsRepair(string args) =>
        string.Join(' ', args.Split(' ', System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries)) == RepairWords;

    // Always both, parser first; trusting the self-checks cost a second press. A plugin that waits for its update has
    // nothing to load, and without the parser the renderer gains nothing from a restart.
    public static IReadOnlyList<Step> Plan(Report iinact, Report browsingway)
    {
        var steps = new List<Step>();
        if (!iinact.Waits) steps.Add(iinact.Loaded ? Step.RestartParser : Step.LoadIinact);
        if (!browsingway.Waits && (browsingway.Loaded ? !iinact.Waits : true))
            steps.Add(browsingway.Loaded ? Step.RestartRenderer : Step.LoadBrowsingway);
        return steps;
    }

    /// <summary>Follows a plugin that waits for its update: whether it still waits, and whether to say now that the
    /// update is in place (once, when a build the game refused has been replaced and the plugin is not loaded yet).
    /// waits is null while it cannot be told, as during a load or while the manifest is being written: nothing
    /// changes then.</summary>
    public static (bool Waited, bool Arrived) Arrival(bool loaded, bool? waits, bool waited) =>
        loaded ? (false, false) : waits switch { true => (true, false), null => (waited, false), false => (false, waited) };

    public static string WaitsLine(string? built, string? game) =>
        $"cannot load yet: its build is for game {built}, this is {game}; it needs its own update first";

    public const string NothingToFix = "nothing to fix yet: a plugin built for an older game version needs its own update first";

    public static string Summary(Report iinact, Report browsingway) =>
        $"IINACT: {iinact.Status} | Browsingway: {browsingway.Status}";

    public static string Describe(Step step) => step switch
    {
        Step.LoadIinact => "loading IINACT",
        Step.RestartParser => "restarting the parser",
        Step.LoadBrowsingway => "loading Browsingway",
        Step.RestartRenderer => "respawning the renderer",
        _ => step.ToString(),
    };
}
