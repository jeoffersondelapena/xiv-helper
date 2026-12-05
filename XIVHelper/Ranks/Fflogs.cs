using System.Globalization;
using System.Text.Json;

namespace XIVHelper.Ranks;

/// <summary>The id and secret of the player's own FF Logs API client.</summary>
public sealed record FflogsKey(string Id, string Secret);

/// <summary>A job as FF Logs names it; the slug is what its API is asked with.</summary>
public sealed record FflogsJob(string Name, string Slug);

public sealed record FflogsBoss(int Id, string Name);

/// <summary>The raid tier a reading is made of, with the leaderboard partition it is asked for.</summary>
public sealed record FflogsTier(int Zone, string Name, int Difficulty, int? Partition, string PartitionName, IReadOnlyList<FflogsBoss> Bosses);

/// <summary>What the key has spent of its hourly allowance; a leaderboard read costs one database point.</summary>
public sealed record FflogsBudget(double Limit, double Spent, double DatabaseLimit, double DatabaseSpent, int ResetSeconds);

public sealed record FflogsStart(FflogsTier Tier, IReadOnlyList<FflogsJob> Jobs, FflogsBudget Budget);

/// <summary>One boss's leaderboards by job slug: the listed amounts, or why FF Logs gave no list.</summary>
public sealed record FflogsBossRanks(FflogsBoss Boss, IReadOnlyDictionary<string, IReadOnlyList<double>> Amounts, IReadOnlyDictionary<string, string> Refused,
                                     IReadOnlyDictionary<string, int> Regions, FflogsBudget? Budget, int Sent);

/// <summary>What is asked of FF Logs' API and what is made of its answers. No request is sent from here.</summary>
public static class Fflogs
{
    public const string KeyFile = "fflogs-key.txt";
    public const string TokenAddress = "https://www.fflogs.com/oauth/token";
    public const string ApiAddress = "https://www.fflogs.com/api/v2/client";
    public const string ClientsPage = "https://www.fflogs.com/api/clients/";
    public const string Savage = "Savage";
    public const int RaidSize = 8;
    // ids have 36 characters and secrets 40; a shorter word is a label
    public const int KeyLength = 16;
    // application points beyond the reads: the opening question and each request's own charge
    public const int SparePoints = 10;
    // a leaderboard's first page
    public const int ListSize = 100;

    private const string Rate = "rateLimitData { limitPerHour pointsSpentThisHour pointsResetIn databaseLimitPerHour databasePointsSpentThisHour }";

    public const string StartQuery = "{ " + Rate + " gameData { classes { specs { name slug } } }"
                                     + " worldData { expansions { zones { id name difficulties { id name sizes } partitions { id name default } encounters { id name } } } } }";

    private const string Around = ":=,;\"'`()[]<>{}";

    /// <summary>The key a file holds: the id and the secret by the shapes FF Logs gives them, wherever they stand;
    /// failing that the first two lines that hold a value, labels and notes left out.</summary>
    public static (FflogsKey? Key, string? Why) ReadKey(string? text)
    {
        if ((text ?? "").All(letter => char.IsWhiteSpace(letter) || letter == '\uFEFF')) return (null, $"{KeyFile} is empty");
        var lines = text!.Split('\n').Select(Words).ToList();
        // a note or a name can be as long as a value
        var id = lines.SelectMany(words => words).FirstOrDefault(IdShaped);
        var secret = lines.SelectMany(words => words).FirstOrDefault(SecretShaped);
        if (id is not null && secret is not null) return (new FflogsKey(id, secret), null);
        var values = lines.Where(words => words.Count > 0).Select(words => words[^1]).ToList();
        if (values.Count < 2) return (null, $"{KeyFile} needs two lines, the client id and under it the client secret");
        return (new FflogsKey(values[0], values[1]), null);
    }

    // "Client ID: abc", "ID=\"abc\"," and "**abc**." hold the one word "abc"; a web address holds none
    private static List<string> Words(string line)
        => new string(line.Select(letter => Apart(letter) ? ' ' : letter).ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(Bare).Where(part => part.Length >= KeyLength && part.All(InKey)).ToList();

    // without what is glued to its ends: a full stop, a markdown star, a mark nobody sees
    private static string Bare(string part)
    {
        var (from, to) = (0, part.Length);
        while (from < to && !char.IsAsciiLetterOrDigit(part[from])) from++;
        while (to > from && !char.IsAsciiLetterOrDigit(part[to - 1])) to--;
        return part[from..to];
    }

    // between words: space of any kind, a label's ending, quotes and brackets
    private static bool Apart(char letter) => char.IsWhiteSpace(letter) || char.IsControl(letter) || Around.Contains(letter);

    // a client id is a UUID
    private static bool IdShaped(string word)
        => word.Length == 36 && word.Select((letter, at) => at is 8 or 13 or 18 or 23 ? letter == '-' : char.IsAsciiHexDigit(letter)).All(fits => fits);

    // a client secret is forty letters and digits
    private static bool SecretShaped(string word) => word.Length == 40 && word.All(char.IsAsciiLetterOrDigit);

    private static bool InKey(char letter) => char.IsAsciiLetterOrDigit(letter) || letter is '-' or '_';

    /// <summary>The current savage tier, the jobs and the allowance, from the answer to <see cref="StartQuery"/>.</summary>
    public static (FflogsStart? Start, string? Why) ReadStart(string json)
    {
        if (Open(json, out var why) is not { } document) return (null, why);
        using (document)
        {
            var data = document.RootElement.GetProperty("data");
            var jobs = Jobs(data);
            if (jobs.Count == 0) return (null, "FF Logs named no jobs");
            var (tier, missing) = Tier(data);
            if (tier is null) return (null, missing);
            if (Budget(data) is not { } budget) return (null, "FF Logs did not say what this key may still spend");
            return (new FflogsStart(tier, jobs, budget), null);
        }
    }

    /// <summary>One request for every job's aDPS leaderboard of one boss.</summary>
    public static string RankQuery(FflogsTier tier, FflogsBoss boss, IReadOnlyList<FflogsJob> jobs)
    {
        var how = $"metric: dps, difficulty: {tier.Difficulty.ToString(CultureInfo.InvariantCulture)}"
                  + (tier.Partition is { } partition ? $", partition: {partition.ToString(CultureInfo.InvariantCulture)}" : "");
        var lists = string.Join(" ", jobs.Select((job, at) => $"j{at}: characterRankings(specName: \"{job.Slug}\", {how})"));
        return $"{{ worldData {{ encounter(id: {boss.Id.ToString(CultureInfo.InvariantCulture)}) {{ {lists} }} }} {Rate} }}";
    }

    /// <summary>The amounts in the answer to <see cref="RankQuery"/>; only the amounts and the regions are taken from a parse.</summary>
    public static (FflogsBossRanks? Ranks, string? Why) ReadRanks(string json, FflogsBoss boss, IReadOnlyList<FflogsJob> jobs)
    {
        if (Open(json, out var why) is not { } document) return (null, why);
        using (document)
        {
            var data = document.RootElement.GetProperty("data");
            if (!Has(data, "worldData", JsonValueKind.Object, out var world) || !Has(world, "encounter", JsonValueKind.Object, out var encounter))
                return (null, $"FF Logs does not know the boss {boss.Name}");
            var amounts = new Dictionary<string, IReadOnlyList<double>>();
            var refused = new Dictionary<string, string>();
            var regions = new Dictionary<string, int>();
            var sent = 0;
            for (var at = 0; at < jobs.Count; at++)
            {
                var listed = new List<double>();
                amounts[jobs[at].Slug] = listed;
                if (!Has(encounter, $"j{at}", JsonValueKind.Object, out var list))
                {
                    refused[jobs[at].Slug] = "no list in the answer";
                    continue;
                }
                if (list.TryGetProperty("error", out var error) && error.ValueKind != JsonValueKind.Null)
                {
                    refused[jobs[at].Slug] = error.ValueKind == JsonValueKind.String && Clip(error.GetString()) is { Length: > 0 } said ? said : "no reason given";
                    continue;
                }
                // a list FF Logs sent is a read, whatever it holds
                sent++;
                if (!Has(list, "rankings", JsonValueKind.Array, out var rows))
                {
                    refused[jobs[at].Slug] = "a list without rankings";
                    continue;
                }
                var from = new List<string>();
                foreach (var row in rows.EnumerateArray())
                {
                    // a list that is not what it was is no list: half of it would move the middle
                    if (!Has(row, "amount", JsonValueKind.Number, out var amount) || !amount.TryGetDouble(out var value) || !double.IsFinite(value) || value <= 0)
                    {
                        refused[jobs[at].Slug] = "a row without an amount";
                        break;
                    }
                    listed.Add(value);
                    from.Add(Has(row, "server", JsonValueKind.Object, out var server) && Has(server, "region", JsonValueKind.String, out var named) ? named.GetString() ?? "?" : "?");
                }
                if (refused.ContainsKey(jobs[at].Slug))
                {
                    listed.Clear();
                    continue;
                }
                foreach (var region in from) regions[region] = regions.GetValueOrDefault(region) + 1;
            }
            if (jobs.Count > 0 && refused.Count == jobs.Count) return (null, $"FF Logs gave no leaderboard for {boss.Name} ({refused[jobs[0].Slug]})");
            return (new FflogsBossRanks(boss, amounts, refused, regions, Budget(data), sent), null);
        }
    }

    /// <summary>A job listed on one boss and refused on another, as a reason to stop.</summary>
    public static string? Uneven(IReadOnlyList<FflogsJob> jobs, IReadOnlyList<FflogsBossRanks> bosses)
    {
        foreach (var boss in bosses.Skip(1))
        {
            foreach (var job in jobs)
            {
                var (before, now) = (bosses[0].Refused.TryGetValue(job.Slug, out var then), boss.Refused.TryGetValue(job.Slug, out var why));
                if (before == now) continue;
                return now ? $"FF Logs gave no list for {job.Name} on {boss.Boss.Name} ({why})" : $"FF Logs gave no list for {job.Name} on {bosses[0].Boss.Name} ({then})";
            }
        }
        return null;
    }

    /// <summary>The jobs FF Logs gave no list for on any boss: jobs its leaderboards do not have.</summary>
    public static List<string> LeftOut(IReadOnlyList<FflogsJob> jobs, IReadOnlyList<FflogsBossRanks> bosses)
        => bosses.Count == 0 ? new List<string>() : jobs.Where(job => bosses.All(boss => boss.Refused.ContainsKey(job.Slug))).Select(job => job.Name).ToList();

    /// <summary>The jobs ranked: per boss the middle of a job's listed amounts against the best job's, averaged over
    /// the bosses the job is listed on.</summary>
    public static List<JobScore> Combine(IReadOnlyList<FflogsJob> jobs, IReadOnlyList<FflogsBossRanks> bosses)
    {
        var sums = new Dictionary<string, (double Score, double Dps, int Bosses)>();
        var counted = 0;
        foreach (var boss in bosses)
        {
            var typical = new Dictionary<string, double>();
            foreach (var job in jobs)
                if (boss.Amounts.TryGetValue(job.Slug, out var listed) && listed.Count > 0) typical[job.Slug] = Middle(listed);
            if (typical.Count == 0) continue;
            counted++;
            var best = typical.Values.Max();
            foreach (var (slug, value) in typical)
            {
                var sum = sums.GetValueOrDefault(slug);
                sums[slug] = (sum.Score + 100 * value / best, sum.Dps + value, sum.Bosses + 1);
            }
        }
        // averages over different bosses are no column to compare the jobs by
        var even = sums.Values.All(sum => sum.Bosses == counted);
        // ordered before rounding: two jobs a rounding apart keep their order in the file
        return jobs.Where(job => sums.ContainsKey(job.Slug))
            .Select(job => (Job: job, Sum: sums[job.Slug]))
            .OrderByDescending(job => job.Sum.Score / job.Sum.Bosses)
            .Select(job => new JobScore
            {
                Job = job.Job.Name,
                Score = Math.Round(job.Sum.Score / job.Sum.Bosses, 2),
                Dps = even ? Math.Round(job.Sum.Dps / job.Sum.Bosses, 1) : null,
            })
            .ToList();
    }

    public static double Middle(IReadOnlyList<double> values)
    {
        var sorted = values.OrderBy(value => value).ToList();
        var half = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[half] : (sorted[half - 1] + sorted[half]) / 2;
    }

    /// <summary>What <see cref="Combine"/> made the scores of, boss by boss, for the page's explanation.</summary>
    public static List<BossParses> Detail(IReadOnlyList<FflogsJob> jobs, IReadOnlyList<FflogsBossRanks> bosses)
    {
        var detail = new List<BossParses>();
        foreach (var boss in bosses)
        {
            var listed = new List<JobOnBoss>();
            foreach (var job in jobs)
            {
                if (!boss.Amounts.TryGetValue(job.Slug, out var amounts) || amounts.Count == 0) continue;
                var sorted = amounts.OrderBy(value => value).ToList();
                var half = sorted.Count / 2;
                listed.Add(new JobOnBoss
                {
                    Job = job.Name,
                    Parses = sorted.Count,
                    Best = sorted[^1],
                    Last = sorted[0],
                    Upper = sorted[half],
                    Lower = sorted.Count % 2 == 1 ? sorted[half] : sorted[half - 1],
                    Middle = Middle(sorted),
                });
            }
            if (listed.Count > 0) detail.Add(new BossParses { Boss = boss.Boss.Name, Jobs = listed });
        }
        return detail;
    }

    public static int Counted(IReadOnlyList<FflogsBossRanks> bosses) => bosses.Count(boss => boss.Amounts.Values.Any(listed => listed.Count > 0));

    /// <summary>Why the allowance does not cover so many leaderboard reads, or null when it does.</summary>
    public static string? Short(FflogsBudget budget, int reads, DateTime now)
    {
        var again = Again(budget.ResetSeconds, now);
        var left = Math.Max(0, budget.DatabaseLimit - budget.DatabaseSpent);
        if (left < reads)
            return $"FF Logs allows this key {Whole(budget.DatabaseLimit)} leaderboard reads an hour and {Whole(left)} are left; a refresh takes {reads}. "
                   + $"The allowance is whole again at {again}";
        var points = Math.Max(0, budget.Limit - budget.Spent);
        if (points < reads + SparePoints)
            return $"FF Logs allows this key {Whole(budget.Limit)} points an hour and {Whole(points)} are left; a refresh takes about {reads + SparePoints}. "
                   + $"The allowance is whole again at {again}";
        return null;
    }

    /// <summary>The time of day the allowance is whole again, taken into the minute after.</summary>
    public static string Again(int seconds, DateTime now) => Moment.Time(now.AddSeconds(Math.Max(0, seconds) + 59));

    public static string Minutes(int seconds)
    {
        var minutes = Math.Max(1, (int)Math.Ceiling(seconds / 60.0));
        return minutes == 1 ? "a minute" : $"{minutes} minutes";
    }

    public static string Spent(FflogsBudget budget) => $"{Whole(budget.DatabaseSpent)} of this hour's {Whole(budget.DatabaseLimit)} leaderboard reads are used";

    /// <summary>The allowance once a question's lists are counted: its answer says what was spent before it.</summary>
    public static FflogsBudget After(FflogsBudget said, int lists) => said with { DatabaseSpent = said.DatabaseSpent + lists };

    private static string Whole(double value) => Math.Floor(value).ToString("0", CultureInfo.InvariantCulture);

    /// <summary>The reading as the plugin's file carries it.</summary>
    public static RanksFile Reading(FflogsTier tier, List<JobScore> jobs, int bosses, DateTime read, List<BossParses>? detail = null) => new()
    {
        // the site's own address for "Rank by aDPS"
        Source = $"https://www.fflogs.com/zone/rankings/{tier.Zone.ToString(CultureInfo.InvariantCulture)}?metric=dps&dpstype=pdps",
        Title = tier.Name,
        View = string.Join(", ", new[] { "aDPS", tier.PartitionName, $"each job's {ListSize} best parses on {bosses} boss{(bosses == 1 ? "" : "es")}" }.Where(part => part.Length > 0)),
        Read = read,
        Jobs = jobs,
        Bosses = detail is { Count: > 0 } ? detail : null,
    };

    public static string Clip(string? text)
    {
        // the sentence it is put into closes itself
        var line = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).TrimEnd('.', ' ');
        return line.Length <= 160 ? line : line[..160] + "...";
    }

    // an answer with a "data" object and no errors, or why it is none
    private static JsonDocument? Open(string json, out string? why)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            why = $"FF Logs' answer could not be read ({Clip(ex.Message)})";
            return null;
        }
        var root = document.RootElement;
        why = null;
        if (Has(root, "errors", JsonValueKind.Array, out var errors) && errors.GetArrayLength() > 0)
        {
            var said = Has(errors[0], "message", JsonValueKind.String, out var message) ? message.GetString() : null;
            why = $"FF Logs refused the question ({(Clip(said) is { Length: > 0 } words ? words : "no reason given")})";
        }
        else if (!Has(root, "data", JsonValueKind.Object, out _)) why = "FF Logs' answer holds no data";
        if (why is null) return document;
        document.Dispose();
        return null;
    }

    private static bool Has(JsonElement element, string name, JsonValueKind kind, out JsonElement value)
    {
        value = default;
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out value) && value.ValueKind == kind;
    }

    private static IEnumerable<JsonElement> Items(JsonElement element, string name)
        => Has(element, name, JsonValueKind.Array, out var list) ? list.EnumerateArray() : Enumerable.Empty<JsonElement>();

    private static string Text(JsonElement element, string name) => Has(element, name, JsonValueKind.String, out var text) ? (text.GetString() ?? "").Trim() : "";

    private static int? Whole(JsonElement element, string name)
        => Has(element, name, JsonValueKind.Number, out var number) && number.TryGetInt32(out var value) ? value : null;

    private static double? Number(JsonElement element, string name)
        => Has(element, name, JsonValueKind.Number, out var number) && number.TryGetDouble(out var value) && double.IsFinite(value) ? value : null;

    private static List<FflogsJob> Jobs(JsonElement data)
    {
        var jobs = new List<FflogsJob>();
        if (!Has(data, "gameData", JsonValueKind.Object, out var game)) return jobs;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in Items(game, "classes"))
        {
            foreach (var spec in Items(group, "specs"))
            {
                var (name, slug) = (Text(spec, "name"), Text(spec, "slug"));
                // the slug goes into the question as it is
                if (name.Length > 0 && slug.Length > 0 && slug.All(char.IsAsciiLetterOrDigit) && seen.Add(slug)) jobs.Add(new FflogsJob(name, slug));
            }
        }
        return jobs;
    }

    // the newest zone with a savage difficulty for eight: field operations and criterion dungeons have one for other sizes
    private static (FflogsTier? Tier, string? Why) Tier(JsonElement data)
    {
        (int Id, int Difficulty, JsonElement Zone)? newest = null;
        if (Has(data, "worldData", JsonValueKind.Object, out var world))
        {
            foreach (var expansion in Items(world, "expansions"))
            {
                foreach (var zone in Items(expansion, "zones"))
                {
                    if (Whole(zone, "id") is not { } id || newest is { } held && held.Id >= id) continue;
                    foreach (var difficulty in Items(zone, "difficulties"))
                    {
                        if (!string.Equals(Text(difficulty, "name"), Savage, StringComparison.OrdinalIgnoreCase) || Whole(difficulty, "id") is not { } level) continue;
                        if (Items(difficulty, "sizes").Any(size => size.ValueKind == JsonValueKind.Number && size.TryGetInt32(out var players) && players == RaidSize))
                            newest = (id, level, zone);
                    }
                }
            }
        }
        if (newest is not { } tier) return (null, "FF Logs lists no savage raid for eight players");
        var name = Text(tier.Zone, "name");
        var bosses = new List<FflogsBoss>();
        foreach (var encounter in Items(tier.Zone, "encounters"))
            if (Whole(encounter, "id") is { } id && Text(encounter, "name") is { Length: > 0 } boss) bosses.Add(new FflogsBoss(id, boss));
        if (bosses.Count == 0) return (null, $"FF Logs lists no bosses for {(name.Length > 0 ? name : $"zone {tier.Id}")}");
        (int Id, string Name)? partition = null;
        foreach (var part in Items(tier.Zone, "partitions"))
        {
            // of the default ones the first is the one the API itself answers with
            if (Has(part, "default", JsonValueKind.True, out _) && Whole(part, "id") is { } id && (partition is not { } first || id < first.Id))
                partition = (id, Text(part, "name"));
        }
        return (new FflogsTier(tier.Id, $"{(name.Length > 0 ? name : $"Zone {tier.Id}")} ({Savage})", tier.Difficulty, partition?.Id, partition?.Name ?? "", bosses), null);
    }

    private static FflogsBudget? Budget(JsonElement data)
    {
        if (!Has(data, "rateLimitData", JsonValueKind.Object, out var rate)) return null;
        if (Number(rate, "limitPerHour") is not { } limit || Number(rate, "pointsSpentThisHour") is not { } spent || Whole(rate, "pointsResetIn") is not { } reset) return null;
        // a key without the separate count spends its reads from the one allowance
        return new FflogsBudget(limit, spent, Number(rate, "databaseLimitPerHour") ?? limit, Number(rate, "databasePointsSpentThisHour") ?? spent, reset);
    }
}
