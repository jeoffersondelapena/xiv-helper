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
}

/// <summary>One reading of a statistics page. FF Logs serves its pages to browsers only, so the reading is made
/// outside the game and this file carries it in.</summary>
public sealed record RanksFile
{
    [JsonRequired]
    public int Version { get; init; } = JobRanks.FormatVersion;
    public string Source { get; init; } = "";
    public string Title { get; init; } = "";
    public string View { get; init; } = "";
    public DateTime Read { get; init; }
    public List<JobScore> Jobs { get; init; } = new();
}

/// <summary>A job's place among all jobs and among those of its role. A job the game does not list has no role
/// and no place in one.</summary>
public sealed record RankRow(int Rank, string Name, string Abbreviation, JobRole? Role, int RoleRank, double Score, double? Max);

public static class JobRanks
{
    public const int FormatVersion = 1;
    public const string FileName = "job-ranks.json";
    public const string BarTitle = "XIV Helper job ranks";
    public const int BarJobs = 2;
    // the page's own window is two weeks: older than that, none of what was read is still on it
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
        return (file with { Source = file.Source?.Trim() ?? "", Title = file.Title?.Trim() ?? "", View = file.View?.Trim() ?? "" }, null);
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
            if (!double.IsFinite(job.Score) || job.Max is { } max && !double.IsFinite(max)) return $"a number of {job.Job.Trim()} is no number";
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
            rows.Add(new RankRow(rows.Count + 1, known?.Name ?? job.Job.Trim(), known?.Abbreviation ?? "", known?.Role, place, job.Score, job.Max));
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
    public static int Days(DateTime read, DateTime now) => Math.Max(0, (now.ToLocalTime().Date - read.ToLocalTime().Date).Days);

    public static bool Stale(DateTime read, DateTime now) => Days(read, now) >= StaleDays;

    public static string Age(DateTime read, DateTime now) => Days(read, now) switch
    {
        0 => "today",
        1 => "yesterday",
        var days => $"{days} days ago",
    };

    // the log's form, with the time of day: the page is worked out anew about daily, so two readings of one day can differ
    public static string When(DateTime read) => read.ToLocalTime().ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture);

    /// <summary>The reading's moment as one would say it: "today at 9:05 PM", "yesterday at 11:40 PM",
    /// "Nov 28 at 9:15 PM", and with the year once it is another one.</summary>
    public static string Spoken(DateTime read, DateTime now)
    {
        var local = read.ToLocalTime();
        var day = Days(read, now) switch
        {
            0 => "today",
            1 => "yesterday",
            _ => local.ToString(local.Year == now.ToLocalTime().Year ? "MMM d" : "MMM d, yyyy", CultureInfo.InvariantCulture),
        };
        return $"{day} at {local.ToString("h:mm tt", CultureInfo.InvariantCulture)}";
    }

    public static string Number(double value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    public static string Tooltip(RanksFile file, DateTime now)
    {
        var what = file.Title.Length > 0 ? $"The two best jobs of each role in {file.Title}." : "The two best jobs of each role.";
        var old = Stale(file.Read, now) ? " The numbers are old." : "";
        // "today" and "yesterday" are their own age
        var when = Days(file.Read, now) < 2 ? Spoken(file.Read, now) : $"on {Spoken(file.Read, now)} ({Age(file.Read, now)})";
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
        return $"ranks: {rows.Count} job{(rows.Count == 1 ? "" : "s")} read on {When(file.Read)} ({why}); bar {(bar.Length > 0 ? bar : "empty")}"
               + (unknown > 0 ? $"; {unknown} of them no job of this game" : "");
    }
}
