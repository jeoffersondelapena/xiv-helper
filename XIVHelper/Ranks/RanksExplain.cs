using System.Globalization;

namespace XIVHelper.Ranks;

/// <summary>One boss in a job's worked example. Own is null where FF Logs lists no parse of the job.</summary>
public sealed record ExplainedBoss(string Boss, JobOnBoss? Own, string BestJob, double BestMiddle, double? Percent);

/// <summary>A job's score taken apart boss by boss, with the numbers the list shows for it.</summary>
public sealed record Explained(string Job, IReadOnlyList<ExplainedBoss> Bosses, double Score, double Dps, double Listed, double? ListedDps)
{
    public IEnumerable<ExplainedBoss> Counted => Bosses.Where(boss => boss.Own is not null);

    // rounded as the reading rounds them for the list
    public double ShownScore => Math.Round(Score, 2);

    public double ShownDps => Math.Round(Dps, 1);

    /// <summary>Whether the numbers by boss give the score the list shows.</summary>
    public bool AddsUp => RanksExplain.Number(ShownScore) == RanksExplain.Number(Listed);

    /// <summary>The same for the damage; true where the list shows none.</summary>
    public bool DpsAddsUp => ListedDps is not { } listed || RanksExplain.Amount(ShownDps) == RanksExplain.Amount(listed);
}

/// <summary>The page's explanation of the score: the steps in words and one job's numbers as the example.</summary>
public static class RanksExplain
{
    public const string Title = "How the score is worked out";
    public const string PickLabel = "Job in the examples";
    public const string PickUnder = "Every step below is shown with this job's numbers.";
    /// <summary>Over a made-up example: why, and where real numbers come from, with a key and without one.</summary>
    public static string MadeUpNote(bool key) => "This reading has no numbers by boss for the jobs of its list, so the examples are made up. "
                                                 + (key ? "Refresh reads the real ones from FF Logs." : "Only a reading the plugin makes itself, with a key, holds them.");

    public const string StepLists = "1. What FF Logs lists";
    public const string StepMiddle = "2. The middle of a job's list";
    public const string StepPercent = "3. Against the best job on the boss";
    public const string StepScore = "4. The average over the bosses";
    public const string StepDps = "5. The aDPS column";
    public const string StepPlaces = "6. Places and the info bar";
    public const string Words = "What the words mean";
    public const string Notes = "Good to know";

    public const string MiddleBody =
        "The numbers of a list are put in order and the one in the middle is taken. A list of 100 has two in the middle, the 50th and the 51st, so the plugin takes "
        + "halfway between those two. The middle is used instead of the highest one, so that one outstanding run does not speak for a whole job.";

    public const string PercentBody =
        "On each boss the job with the highest middle number counts as 100. Every other job gets its own middle number as a percent of that one: its number ÷ the best "
        + "job's number × 100. That way every boss counts the same, whether its numbers run high or low.";

    public const string ScoreBody =
        "The job's percents, one for each boss it has parses on, are added up and divided by how many there are. The result is the Score, the number the list is "
        + "sorted by.";

    public const string DpsBody =
        "The aDPS column is made of the same middle numbers without the percent step: they are added up and divided by how many there are. It shows the damage itself "
        + "and takes no part in the order.";

    public const string PlacesBody =
        "The list is sorted by Score, highest first, which gives the # column. The Role column is the place among the jobs of the same role, and the info bar names "
        + "the two best of each role.";

    public static readonly IReadOnlyList<(string Word, string Meaning)> Glossary = new[]
    {
        ("Parse", "One player's recorded kill of a boss, as FF Logs lists it."),
        ("aDPS", "Damage a second, less what the player gained from a few single-target buffs: Devilment and Standard Finish, Astrologian cards and Left Eye. "
                 + "Gains from raid-wide buffs stay in."),
        ("rDPS, nDPS, cDPS", "Other measures FF Logs offers. rDPS takes out what others' buffs gave the player and adds what the player's buffs gave others. nDPS only "
                             + "takes out. cDPS is aDPS plus what the player's buffs gave others. This list uses aDPS."),
        ("Middle", "The median: as many numbers above it as below."),
    };

    public static readonly IReadOnlyList<string> GoodToKnow = new[]
    {
        "A job with fewer than 100 parses on a boss is taken with the parses it has.",
        "A boss without a parse of a job is left out of that job's average. The aDPS column is then left empty for every job, since the averages would not be over the same bosses.",
        "The numbers here are rounded for reading. The plugin works with the unrounded ones, so a sum done by hand can differ in the last digit.",
        "Only amounts are kept from FF Logs' lists, never a player's name.",
    };

    /// <summary>A reading with made-up numbers, for a file that holds none by boss.</summary>
    public static RanksFile Sample { get; } = new()
    {
        Title = "an example tier",
        Read = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        Jobs = new List<JobScore>
        {
            new() { Job = "Samurai", Score = 97.5, Dps = 44000 },
            new() { Job = "Viper", Score = 95, Dps = 42500 },
            new() { Job = "Paladin", Score = 62.5, Dps = 28000 },
        },
        Bosses = new List<BossParses>
        {
            new() { Boss = "First boss", Jobs = new List<JobOnBoss> { Made("Samurai", 50000), Made("Viper", 45000), Made("Paladin", 30000) } },
            new() { Boss = "Second boss", Jobs = new List<JobOnBoss> { Made("Samurai", 38000), Made("Viper", 40000), Made("Paladin", 26000) } },
        },
    };

    private static JobOnBoss Made(string job, double middle)
        => new() { Job = job, Parses = Fflogs.ListSize, Best = middle + 2400, Upper = middle + 100, Lower = middle - 100, Middle = middle, Last = middle - 1900 };

    /// <summary>The reading the examples are taken from: the file's own when its numbers by boss explain a job of its list.</summary>
    public static RanksFile Source(RanksFile file) => Jobs(file).Count > 0 ? file : Sample;

    /// <summary>The jobs the examples can be shown for, best first.</summary>
    public static List<string> Jobs(RanksFile file)
    {
        var bosses = file.Bosses ?? new List<BossParses>();
        return file.Jobs.OrderByDescending(job => job.Score).Select(job => job.Job.Trim())
            .Where(job => bosses.Any(boss => boss.Jobs.Any(listed => Same(listed.Job, job)))).ToList();
    }

    /// <summary>A job's score taken apart, or null when the reading has no numbers by boss for it.</summary>
    public static Explained? For(RanksFile file, string job)
    {
        if (file.Bosses is not { Count: > 0 } bosses) return null;
        if (file.Jobs.FirstOrDefault(listed => Same(listed.Job, job)) is not { } row) return null;
        var parts = new List<ExplainedBoss>();
        foreach (var boss in bosses)
        {
            if (boss.Jobs.Count == 0) continue;
            var own = boss.Jobs.FirstOrDefault(listed => Same(listed.Job, job));
            var best = boss.Jobs.MaxBy(listed => listed.Middle)!;
            // level with the best one, the job is named as the best itself
            if (own is not null && own.Middle >= best.Middle) best = own;
            parts.Add(new ExplainedBoss(boss.Boss.Trim(), own, best.Job.Trim(), best.Middle, own is null ? null : 100 * own.Middle / best.Middle));
        }
        var counted = parts.Where(part => part.Own is not null).ToList();
        if (counted.Count == 0) return null;
        return new Explained(row.Job.Trim(), parts, counted.Average(part => part.Percent!.Value), counted.Average(part => part.Own!.Middle), row.Score, row.Dps);
    }

    public static string ListsBody(RanksFile file)
    {
        var counts = (file.Bosses ?? new List<BossParses>()).SelectMany(boss => boss.Jobs).Select(job => job.Parses).ToList();
        var tier = file.Title.Length > 0 ? file.Title : "the tier";
        return "FF Logs keeps a leaderboard for every boss and every job. A parse is one player's recorded kill of a boss, and its number is that player's damage a second, "
               + $"measured as aDPS. For every boss of {tier} the plugin asks for each job's {Whole(Fflogs.ListSize)} best parses."
               + (counts.Any(count => count < Fflogs.ListSize) ? " FF Logs had fewer for some jobs." : "");
    }

    public static string BossNames(RanksFile file) => string.Join(", ", (file.Bosses ?? new List<BossParses>()).Select(boss => boss.Boss.Trim()));

    /// <summary>The two parses around the middle as the table shows them.</summary>
    public static string Around(JobOnBoss own) => own.Parses % 2 == 1 ? Amount(own.Middle) : $"{Amount(own.Upper)} and {Amount(own.Lower)}";

    /// <summary>How one list's middle is found, in a sentence.</summary>
    public static string MiddleSum(string boss, JobOnBoss own)
    {
        if (own.Parses == 1) return $"{boss}: the one parse listed, {Amount(own.Middle)}, is the middle.";
        if (own.Parses % 2 == 1) return $"{boss}: of {Whole(own.Parses)} parses the {Place((own.Parses + 1) / 2)} highest is the middle one, {Amount(own.Middle)}.";
        if (own.Parses == 2)
            return $"{boss}: the higher of its two parses is {Amount(own.Upper)} and the lower {Amount(own.Lower)}. "
                   + $"Halfway between them: ({Amount(own.Upper)} + {Amount(own.Lower)}) ÷ 2 = {Amount(own.Middle)}.";
        return $"{boss}: the {Place(own.Parses / 2)} highest is {Amount(own.Upper)} and the {Place(own.Parses / 2 + 1)} is {Amount(own.Lower)}. "
               + $"Halfway between them: ({Amount(own.Upper)} + {Amount(own.Lower)}) ÷ 2 = {Amount(own.Middle)}.";
    }

    /// <summary>How one boss's percent is found, in a sentence.</summary>
    public static string PercentSum(string job, ExplainedBoss boss)
    {
        if (boss.Own is not { } own) return $"{boss.Boss}: FF Logs lists no parse of {job} here, so this boss is left out of its average.";
        // a job level with the best one counts 100 as well
        if (own.Middle >= boss.BestMiddle) return $"{boss.Boss}: {job} has the highest middle number here, {Amount(own.Middle)}, so it counts 100.";
        return $"{boss.Boss}: {Amount(own.Middle)} ÷ {Amount(boss.BestMiddle)} ({boss.BestJob}) × 100 = {Number(boss.Percent!.Value)}.";
    }

    public static string ScoreSum(Explained job)
    {
        var parts = job.Counted.Select(boss => Number(boss.Percent!.Value)).ToList();
        if (parts.Count == 1)
            return parts[0] == Number(job.ShownScore)
                ? $"With one boss counted the score is that boss's percent: {Number(job.ShownScore)}."
                : $"With one boss counted the score is that boss's percent, {Exact(job.Score, "0.0####")}, which the list rounds to {Number(job.ShownScore)}.";
        return $"({string.Join(" + ", parts)}) ÷ {Whole(parts.Count)} = {Number(job.ShownScore)}";
    }

    public static string DpsSum(Explained job)
    {
        var parts = job.Counted.Select(boss => Amount(boss.Own!.Middle)).ToList();
        if (parts.Count == 1)
            return parts[0] == Amount(job.ShownDps)
                ? $"With one boss counted the aDPS is that boss's middle number: {Amount(job.ShownDps)}."
                : $"With one boss counted the aDPS is that boss's middle number, {Exact(job.Dps, "#,0.0####")}, which the list rounds to {Amount(job.ShownDps)}.";
        return $"({string.Join(" + ", parts)}) ÷ {Whole(parts.Count)} = {Amount(job.ShownDps)}";
    }

    /// <summary>What the rounded percents of the sum give by hand, when that is not the result shown; else null.</summary>
    public static string? ScoreByHand(Explained job)
    {
        // one number is no sum
        if (job.Counted.Count() < 2) return null;
        var hand = job.Counted.Average(boss => double.Parse(Number(boss.Percent!.Value), CultureInfo.InvariantCulture));
        return Number(hand) == Number(job.ShownScore) ? null
            : $"Added up by hand, the rounded percents give {Exact(hand, "0.0####")}. The plugin adds the unrounded ones, which gives {Number(job.ShownScore)}.";
    }

    /// <summary>The same for the damage.</summary>
    public static string? DpsByHand(Explained job)
    {
        if (job.Counted.Count() < 2) return null;
        var hand = job.Counted.Average(boss => double.Parse(Amount(boss.Own!.Middle), NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture));
        return Amount(hand) == Amount(job.ShownDps) ? null
            : $"Added up by hand, the rounded amounts give {Exact(hand, "#,0.0####")}. The plugin adds the unrounded ones, which gives {Amount(job.ShownDps)}.";
    }

    /// <summary>Under the score's sum: that it is the list's number, or that it is not.</summary>
    public static string ScoreCheck(Explained job) => job.AddsUp
        ? $"That is the {Number(job.Listed)} under Score in the list above."
        : $"The list above says {Number(job.Listed)}: these numbers by boss are not the ones it was made of. Refresh reads both anew.";

    /// <summary>Under the aDPS sum: the list's number, that it is another one, or why the column is empty.</summary>
    public static string DpsCheck(Explained job)
    {
        if (job.ListedDps is not { } listed) return "The list above leaves aDPS empty: not every job has parses on every boss.";
        return job.DpsAddsUp
            ? $"Rounded, that is the {JobRanks.Damage(listed)} under aDPS in the list above."
            : $"The list above says {JobRanks.Damage(listed)}: these numbers by boss are not the ones it was made of. Refresh reads both anew.";
    }

    /// <summary>Where the job stands, in a sentence; a job the game does not list has no place in a role.</summary>
    public static string PlaceLine(string job, IReadOnlyList<RankRow> rows)
    {
        if (rows.FirstOrDefault(row => Same(row.Name, job)) is not { } row) return "";
        var all = $"{row.Name} is {Place(row.Rank)} of {Count(rows.Count, "job", "jobs")}";
        return row.Role is null ? all + "." : $"{all} and the {Place(row.RoleRank)} of the {JobRanks.RolePlural(row.Role.Value)}.";
    }

    // one decimal: with whole numbers a halfway sum done by hand is often half a point off
    public static string Amount(double value) => value.ToString("#,0.0", CultureInfo.InvariantCulture);

    public static string Number(double value) => JobRanks.Number(value);

    public static string Place(int place)
    {
        var ending = (place % 100) is 11 or 12 or 13 ? "th" : (place % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
        return Whole(place) + ending;
    }

    // up to five decimals, and "about" when the number has more
    private static string Exact(double value, string format)
    {
        var text = value.ToString(format, CultureInfo.InvariantCulture);
        var back = double.Parse(text, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture);
        return Math.Abs(back - value) > 1e-8 ? "about " + text : text;
    }

    private static string Count(int count, string one, string many) => $"{Whole(count)} {(count == 1 ? one : many)}";

    private static string Whole(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static bool Same(string one, string other) => JobRanks.Key(one) == JobRanks.Key(other);
}
