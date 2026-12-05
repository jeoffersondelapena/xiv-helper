using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace XIVHelper.Ranks;

public enum JobRole
{
    Dps,
    Tank,
    Healer,
}

/// <summary>How the info bar entry tells the roles apart.</summary>
public enum BarStyle
{
    Letters,
    Colours,
}

/// <summary>A job as the game lists it.</summary>
public sealed record JobInfo(string Name, string Abbreviation, JobRole Role);

/// <summary>One job's numbers in the file.</summary>
public sealed record JobScore
{
    public string Job { get; init; } = "";
    // left out, it would read as 0 and put the job last
    [JsonRequired]
    public double Score { get; init; }
    public double? Max { get; init; }
    public double? Dps { get; init; }
}

/// <summary>One job's listed parses on one boss, as amounts only. The two around the middle are one amount when
/// the count is odd.</summary>
public sealed record JobOnBoss
{
    public string Job { get; init; } = "";
    public int Parses { get; init; }
    public double Best { get; init; }
    public double Last { get; init; }
    public double Upper { get; init; }
    public double Lower { get; init; }
    public double Middle { get; init; }
}

public sealed record BossParses
{
    public string Boss { get; init; } = "";
    public List<JobOnBoss> Jobs { get; init; } = new();
}

/// <summary>One reading of FF Logs: made by the plugin through the API, or by hand from a statistics page.</summary>
public sealed record RanksFile
{
    [JsonRequired]
    public int Version { get; init; } = JobRanks.FormatVersion;
    public string Source { get; init; } = "";
    public string Title { get; init; } = "";
    public string View { get; init; } = "";
    public DateTime Read { get; init; }
    public List<JobScore> Jobs { get; init; } = new();
    // what the scores were made of, for the page's explanation; a reading by hand has none
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(LenientBosses))]
    public List<BossParses>? Bosses { get; init; }
}

// a part that cannot be read costs the explanation, not the list
internal sealed class LenientBosses : JsonConverter<List<BossParses>?>
{
    public override List<BossParses>? Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        using var part = JsonDocument.ParseValue(ref reader);
        try
        {
            return part.RootElement.Deserialize<List<BossParses>>();
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }

    public override void Write(Utf8JsonWriter writer, List<BossParses>? value, JsonSerializerOptions options) => JsonSerializer.Serialize(writer, value, options);
}

/// <summary>A job's place among all jobs and among those of its role. A job the game does not list has no role
/// and no place in one.</summary>
public sealed record RankRow(int Rank, string Name, string Abbreviation, JobRole? Role, int RoleRank, double Score, double? Max, double? Dps = null);

public static class JobRanks
{
    public const int FormatVersion = 1;
    public const string FileName = "job-ranks.json";
    public const string BarTitle = "XIV Helper job ranks";
    public const int BarJobs = 2;
    // the statistics page's own window, and long enough for a patch to move the jobs
    public const int StaleDays = 14;
    // UIColor rows: one blue, one green and one red on every theme (game tables, 2026-12-02)
    public const ushort TankColour = 526;
    public const ushort HealerColour = 570;
    public const ushort DpsColour = 539;

    public static readonly IReadOnlyList<JobRole> BarOrder = new[] { JobRole.Dps, JobRole.Tank, JobRole.Healer };

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string ToJson(RanksFile file) => JsonSerializer.Serialize(file, JsonOptions);

    /// <summary>The reading a file holds, or why it cannot be used. Half a list would rank the wrong jobs first, so
    /// nothing of it is guessed.</summary>
    public static (RanksFile? File, string? Error) FromJson(string text)
    {
        RanksFile? file;
        try
        {
            file = JsonSerializer.Deserialize<RanksFile>(text);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return (null, ex.Message);
        }
        if (file is null) return (null, "the file is empty");
        if (file.Version != FormatVersion) return (null, $"it is format {file.Version}, this build reads {FormatVersion}");
        if (Fault(file) is { } fault) return (null, fault);
        return (file with { Source = file.Source?.Trim() ?? "", Title = file.Title?.Trim() ?? "", View = file.View?.Trim() ?? "", Bosses = Sound(file.Bosses) }, null);
    }

    // the explanation's numbers are an extra: a broken one costs the explanation, not the list
    private static List<BossParses>? Sound(List<BossParses>? bosses)
    {
        if (bosses is null || bosses.Count == 0) return null;
        foreach (var boss in bosses)
        {
            if (boss is null || string.IsNullOrWhiteSpace(boss.Boss) || boss.Jobs is null || boss.Jobs.Count == 0) return null;
            foreach (var job in boss.Jobs)
            {
                if (job is null || string.IsNullOrWhiteSpace(job.Job) || job.Parses < 1) return null;
                var amounts = new[] { job.Best, job.Last, job.Upper, job.Lower, job.Middle };
                if (amounts.Any(amount => !double.IsFinite(amount) || amount <= 0)) return null;
                if (job.Best < job.Upper || job.Upper < job.Lower || job.Lower < job.Last || job.Middle > job.Upper || job.Middle < job.Lower) return null;
                // the sentences do sums with these: the middle is halfway between the two around it
                if (Math.Abs(job.Middle - (job.Upper + job.Lower) / 2) > 1e-9 * job.Middle) return null;
                if (job.Parses % 2 == 1 && job.Upper != job.Lower || job.Parses == 1 && (job.Best != job.Middle || job.Last != job.Middle)) return null;
            }
            if (boss.Jobs.Select(job => Key(job.Job)).Distinct().Count() != boss.Jobs.Count) return null;
        }
        return bosses;
    }

    /// <summary>Why a reading cannot be used, or null.</summary>
    public static string? Fault(RanksFile file)
    {
        if (file.Jobs is null || file.Jobs.Count == 0) return "it lists no jobs";
        if (file.Read == default) return "it does not say when it was read";
        var seen = new HashSet<string>();
        foreach (var job in file.Jobs)
        {
            if (job is null || string.IsNullOrWhiteSpace(job.Job) || Key(job.Job).Length == 0) return "a job in it has no name";
            if (!double.IsFinite(job.Score) || job.Max is { } max && !double.IsFinite(max) || job.Dps is { } dps && !double.IsFinite(dps))
                return $"a number of {job.Job.Trim()} is no number";
            if (!seen.Add(Key(job.Job))) return $"it lists {job.Job.Trim()} twice";
        }
        return null;
    }

    public static string Unreadable(string why) => $"the job rankings could not be read ({why.TrimEnd('.')})";

    /// <summary>A job's name as either side may write it: "Dark Knight", "DarkKnight" and "dark knight" are one job.</summary>
    public static string Key(string name) => new(name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    /// <summary>The game's jobs by <see cref="Key"/>.</summary>
    public static Dictionary<string, JobInfo> Table(IEnumerable<JobInfo> jobs)
    {
        var table = new Dictionary<string, JobInfo>();
        foreach (var job in jobs)
        {
            var key = Key(job.Name);
            if (key.Length > 0 && job.Abbreviation.Length > 0) table.TryAdd(key, job);
        }
        return table;
    }

    /// <summary>The jobs from the highest score down; jobs of one score keep the file's order.</summary>
    public static List<RankRow> Rows(RanksFile file, IReadOnlyDictionary<string, JobInfo> jobs)
    {
        var rows = new List<RankRow>();
        var places = new Dictionary<JobRole, int>();
        foreach (var job in file.Jobs.OrderByDescending(j => j.Score))
        {
            jobs.TryGetValue(Key(job.Job), out var known);
            var place = 0;
            if (known is not null) place = places[known.Role] = places.GetValueOrDefault(known.Role) + 1;
            rows.Add(new RankRow(rows.Count + 1, known?.Name ?? job.Job.Trim(), known?.Abbreviation ?? "", known?.Role, place, job.Score, job.Max, job.Dps));
        }
        return rows;
    }

    /// <summary>The first jobs of a role, best first.</summary>
    public static List<RankRow> Top(IReadOnlyList<RankRow> rows, JobRole role, int count = BarJobs)
        => rows.Where(row => row.Role == role && row.RoleRank <= count).OrderBy(row => row.RoleRank).ToList();

    public static int Unknown(IReadOnlyList<RankRow> rows) => rows.Count(row => row.Role is null);

    public static char Letter(JobRole role) => role switch { JobRole.Tank => 'T', JobRole.Healer => 'H', _ => 'D' };

    public static string RoleName(JobRole? role) => role switch { JobRole.Tank => "Tank", JobRole.Healer => "Healer", JobRole.Dps => "DPS", _ => "?" };

    public static string RolePlural(JobRole role) => role switch { JobRole.Tank => "Tanks", JobRole.Healer => "Healers", _ => "DPS" };

    public static ushort Colour(JobRole role) => role switch { JobRole.Tank => TankColour, JobRole.Healer => HealerColour, _ => DpsColour };

    /// <summary>The colours of <see cref="Colour"/> as red, green and blue, for the window's own text.</summary>
    public static (byte R, byte G, byte B) Rgb(JobRole role) => role switch
    {
        JobRole.Tank => (0x47, 0xBA, 0xFF),
        JobRole.Healer => (0x00, 0xCC, 0x22),
        _ => (0xFF, 0x51, 0x51),
    };

    /// <summary>The info bar entry as runs of text, each with its UIColor row or 0 for the bar's own colour. Empty
    /// when no job of the list has a role.</summary>
    public static List<(string Text, ushort Colour)> Bar(IReadOnlyList<RankRow> rows, BarStyle style)
    {
        var roles = new List<(JobRole Role, string Jobs)>();
        foreach (var role in BarOrder)
        {
            var top = Top(rows, role);
            if (top.Count > 0) roles.Add((role, string.Join('|', top.Select(row => row.Abbreviation))));
        }
        var parts = new List<(string, ushort)>();
        if (roles.Count == 0) return parts;
        if (style == BarStyle.Letters)
        {
            parts.Add((string.Join(", ", roles.Select(r => $"{Letter(r.Role)}:{r.Jobs}")), 0));
            return parts;
        }
        foreach (var (role, jobs) in roles)
        {
            if (parts.Count > 0) parts.Add((" ", 0));
            parts.Add((jobs, Colour(role)));
        }
        return parts;
    }

    public static string BarText(IEnumerable<(string Text, ushort Colour)> parts) => string.Concat(parts.Select(part => part.Text));

    /// <summary>A style by name with the entry it gives, for the window's dropdown.</summary>
    public static string StyleLabel(BarStyle style, IReadOnlyList<RankRow> rows)
    {
        var name = style == BarStyle.Colours ? "Role colours" : "Role letters";
        var example = BarText(Bar(rows, style));
        return example.Length == 0 ? name : $"{name}: {example}";
    }

    /// <summary>A role's best jobs by name, for the window: "Viper, then Black Mage".</summary>
    public static string TopLine(IReadOnlyList<RankRow> rows, JobRole role)
    {
        var top = Top(rows, role);
        return top.Count == 0 ? "None in the list" : string.Join(", then ", top.Select(row => row.Name));
    }

    /// <summary>Whole days between the two, by the calendar of this computer.</summary>
    public static int Days(DateTime read, DateTime now) => Moment.Days(read, now);

    public static bool Stale(DateTime read, DateTime now) => Days(read, now) >= StaleDays;

    public static string Age(DateTime read, DateTime now) => Days(read, now) switch
    {
        0 => "today",
        1 => "yesterday",
        var days => $"{days} days ago",
    };

    public static string Number(double value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    public static string Damage(double value) => value.ToString("#,0", CultureInfo.InvariantCulture);

    public static string Tooltip(RanksFile file, DateTime now)
    {
        var what = file.Title.Length > 0 ? $"The two best jobs of each role in {file.Title}." : "The two best jobs of each role.";
        var old = Stale(file.Read, now) ? " The numbers are old." : "";
        // "today" and "yesterday" are their own age
        var when = Days(file.Read, now) < 2 ? Moment.Said(file.Read, now) : $"on {Moment.Said(file.Read, now)} ({Age(file.Read, now)})";
        return $"{what}\nRead from FF Logs {when}.{old}\nClick for the whole list.";
    }

    /// <summary>The page the reading was made from, when it is a web address; nothing else is handed to a browser.</summary>
    public static string? Link(RanksFile file)
        => Uri.TryCreate(file.Source, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) ? uri.AbsoluteUri : null;

    public static string LoadedTrace(RanksFile? file, IReadOnlyList<RankRow> rows, string? error, string why)
    {
        if (error is not null) return $"ranks: {error} ({why})";
        if (file is null) return $"ranks: no file ({why})";
        var unknown = Unknown(rows);
        var bar = BarText(Bar(rows, BarStyle.Letters));
        return $"ranks: {rows.Count} job{(rows.Count == 1 ? "" : "s")} read on {Moment.Logged(file.Read)} ({why}); bar {(bar.Length > 0 ? bar : "empty")}"
               + (unknown > 0 ? $"; {unknown} of them no job of this game" : "");
    }
}
