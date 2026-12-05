using System.Text.Json;
using System.Text.Json.Nodes;
using XIVHelper.Ranks;
using Xunit;

namespace XIVHelper.Tests;

public class RanksExplainTests
{
    private static readonly FflogsJob[] Three = { new("Viper", "Viper"), new("Black Mage", "BlackMage"), new("Sage", "Sage") };
    private static readonly FflogsTier Tier = new(73, "Test Tier (Savage)", 101, 7, "Standard Comps (7.5)", new[] { new FflogsBoss(101, "Vamp Fatale"), new FflogsBoss(102, "Second") });
    private static readonly DateTime Read = new(2026, 12, 5, 8, 0, 0, DateTimeKind.Utc);

    private static FflogsBossRanks Ranks(FflogsBoss boss, params (string Slug, double[] Amounts)[] lists)
        => new(boss, lists.ToDictionary(list => list.Slug, list => (IReadOnlyList<double>)list.Amounts), new Dictionary<string, string>(), new Dictionary<string, int>(), null, lists.Length);

    private static RanksFile Reading(IReadOnlyList<FflogsJob> jobs, IReadOnlyList<FflogsBossRanks> bosses)
        => Fflogs.Reading(Tier, Fflogs.Combine(jobs, bosses), Fflogs.Counted(bosses), Read, Fflogs.Detail(jobs, bosses));

    // middles 70, 90 and 20 against 90, then 50, 50 and 45 against 50
    private static RanksFile Paper() => Reading(Three, new[]
    {
        Ranks(Tier.Bosses[0], ("Viper", new[] { 100.0, 80, 60, 40 }), ("BlackMage", new[] { 90.0 }), ("Sage", new[] { 10.0, 20, 30 })),
        Ranks(Tier.Bosses[1], ("Viper", new[] { 50.0 }), ("BlackMage", new[] { 25.0, 75 }), ("Sage", new[] { 40.0, 45, 100 })),
    });

    [Fact]
    public void A_reading_keeps_what_each_score_was_made_of_boss_by_boss()
    {
        var file = Paper();
        Assert.Equal(new[] { "Vamp Fatale", "Second" }, file.Bosses!.Select(boss => boss.Boss));
        var viper = file.Bosses![0].Jobs.Single(job => job.Job == "Viper");
        Assert.Equal((4, 100.0, 80.0, 60.0, 70.0, 40.0), (viper.Parses, viper.Best, viper.Upper, viper.Lower, viper.Middle, viper.Last));
        var sage = file.Bosses[0].Jobs.Single(job => job.Job == "Sage");
        Assert.Equal((3, 30.0, 20.0, 20.0, 20.0, 10.0), (sage.Parses, sage.Best, sage.Upper, sage.Lower, sage.Middle, sage.Last));
        var mage = file.Bosses[0].Jobs.Single(job => job.Job == "Black Mage");
        Assert.Equal((1, 90.0, 90.0, 90.0, 90.0, 90.0), (mage.Parses, mage.Best, mage.Upper, mage.Lower, mage.Middle, mage.Last));
        // a boss nobody is listed on is no part of the reading
        var third = Reading(Three, new[] { Ranks(Tier.Bosses[0], ("Viper", new[] { 10.0 })), Ranks(new FflogsBoss(103, "Nobody yet"), ("Viper", Array.Empty<double>())) });
        Assert.Equal(new[] { "Vamp Fatale" }, third.Bosses!.Select(boss => boss.Boss));
        // and a reading without any list has no such part at all
        Assert.Null(Fflogs.Reading(Tier, new List<JobScore>(), 0, Read, new List<BossParses>()).Bosses);
        Assert.Null(Fflogs.Reading(Tier, new List<JobScore>(), 0, Read).Bosses);
    }

    [Fact]
    public void A_job_is_explained_with_the_numbers_its_score_was_made_of()
    {
        var file = Paper();
        var viper = RanksExplain.For(file, "Viper")!;
        Assert.Equal(("Viper", 88.89, 60.0), (viper.Job, viper.ShownScore, viper.Dps));
        Assert.True(viper.AddsUp);
        Assert.Equal(new[] { ("Vamp Fatale", "Black Mage", 90.0, 77.78), ("Second", "Viper", 50.0, 100.0) },
            viper.Bosses.Select(boss => (boss.Boss, boss.BestJob, boss.BestMiddle, Math.Round(boss.Percent!.Value, 2))));
        Assert.Equal("(77.78 + 100.00) ÷ 2 = 88.89", RanksExplain.ScoreSum(viper));
        Assert.Equal("(70.0 + 50.0) ÷ 2 = 60.0", RanksExplain.DpsSum(viper));
        Assert.Equal("That is the 88.89 under Score in the list above.", RanksExplain.ScoreCheck(viper));
        Assert.Equal("Rounded, that is the 60 under aDPS in the list above.", RanksExplain.DpsCheck(viper));
        Assert.Equal("Vamp Fatale: 70.0 ÷ 90.0 (Black Mage) × 100 = 77.78.", RanksExplain.PercentSum("Viper", viper.Bosses[0]));
        Assert.Equal("Second: Viper has the highest middle number here, 50.0, so it counts 100.", RanksExplain.PercentSum("Viper", viper.Bosses[1]));
        // the job's name as either side writes it
        Assert.Equal(100.0, RanksExplain.For(file, "blackmage")!.Score, 6);
        Assert.Equal("Black Mage", RanksExplain.For(file, "BlackMage")!.Job);
        Assert.Null(RanksExplain.For(file, "Paladin"));
    }

    [Fact]
    public void The_middle_is_said_as_it_was_found_for_one_parse_an_odd_count_and_an_even_one()
    {
        var file = Paper();
        var bosses = file.Bosses!;
        JobOnBoss Of(int boss, string job) => bosses[boss].Jobs.Single(listed => listed.Job == job);
        Assert.Equal("Vamp Fatale: the 2nd highest is 80.0 and the 3rd is 60.0. Halfway between them: (80.0 + 60.0) ÷ 2 = 70.0.", RanksExplain.MiddleSum("Vamp Fatale", Of(0, "Viper")));
        Assert.Equal("Vamp Fatale: of 3 parses the 2nd highest is the middle one, 20.0.", RanksExplain.MiddleSum("Vamp Fatale", Of(0, "Sage")));
        Assert.Equal("Vamp Fatale: the one parse listed, 90.0, is the middle.", RanksExplain.MiddleSum("Vamp Fatale", Of(0, "Black Mage")));
        Assert.Equal("Second: the higher of its two parses is 75.0 and the lower 25.0. Halfway between them: (75.0 + 25.0) ÷ 2 = 50.0.", RanksExplain.MiddleSum("Second", Of(1, "Black Mage")));
        Assert.Equal(("80.0 and 60.0", "20.0", "90.0"), (RanksExplain.Around(Of(0, "Viper")), RanksExplain.Around(Of(0, "Sage")), RanksExplain.Around(Of(0, "Black Mage"))));
        var hundred = Reading(Three, new[] { Ranks(Tier.Bosses[0], ("Viper", Enumerable.Range(1, 100).Select(n => 1000.0 * n).ToArray())) });
        Assert.Equal("Vamp Fatale: the 50th highest is 51,000.0 and the 51st is 50,000.0. Halfway between them: (51,000.0 + 50,000.0) ÷ 2 = 50,500.0.",
            RanksExplain.MiddleSum("Vamp Fatale", hundred.Bosses![0].Jobs[0]));
    }

    [Fact]
    public void Places_are_counted_in_words()
    {
        Assert.Equal(new[] { "1st", "2nd", "3rd", "4th", "11th", "12th", "13th", "21st", "22nd", "23rd", "50th", "51st", "100th", "101st", "111th", "112th", "113th" },
            new[] { 1, 2, 3, 4, 11, 12, 13, 21, 22, 23, 50, 51, 100, 101, 111, 112, 113 }.Select(RanksExplain.Place));
    }

    [Fact]
    public void A_boss_without_a_parse_of_the_job_is_shown_and_left_out_of_its_average()
    {
        var file = Reading(Three, new[]
        {
            Ranks(Tier.Bosses[0], ("Viper", new[] { 40.0 }), ("BlackMage", new[] { 50.0 }), ("Sage", new[] { 20.0 })),
            Ranks(Tier.Bosses[1], ("Viper", new[] { 30.0 }), ("BlackMage", new[] { 60.0 }), ("Sage", Array.Empty<double>())),
        });
        var sage = RanksExplain.For(file, "Sage")!;
        Assert.Equal(2, sage.Bosses.Count);
        Assert.Null(sage.Bosses[1].Own);
        // no percent at all: the table leaves the cell empty
        Assert.Null(sage.Bosses[1].Percent);
        Assert.Equal(("Black Mage", 60.0), (sage.Bosses[1].BestJob, sage.Bosses[1].BestMiddle));
        Assert.Single(sage.Counted);
        Assert.Equal(40.0, sage.Score, 6);
        Assert.True(sage.AddsUp);
        Assert.Equal("Second: FF Logs lists no parse of Sage here, so this boss is left out of its average.", RanksExplain.PercentSum("Sage", sage.Bosses[1]));
        Assert.Equal("With one boss counted the score is that boss's percent: 40.00.", RanksExplain.ScoreSum(sage));
        Assert.Equal("With one boss counted the aDPS is that boss's middle number: 20.0.", RanksExplain.DpsSum(sage));
        // the list leaves the damage out once the averages are over different bosses
        Assert.Null(sage.ListedDps);
        Assert.Equal("The list above leaves aDPS empty: not every job has parses on every boss.", RanksExplain.DpsCheck(sage));
        Assert.True(sage.DpsAddsUp);
        Assert.Equal(new[] { "Black Mage", "Viper", "Sage" }, RanksExplain.Jobs(file));
    }

    [Fact]
    public void The_sums_divide_by_the_bosses_the_job_is_listed_on()
    {
        var third = new FflogsBoss(103, "Third");
        var file = Reading(Three, new[]
        {
            Ranks(Tier.Bosses[0], ("Viper", new[] { 40.0 }), ("BlackMage", new[] { 50.0 }), ("Sage", new[] { 20.0 })),
            Ranks(Tier.Bosses[1], ("Viper", new[] { 30.0 }), ("BlackMage", new[] { 60.0 }), ("Sage", Array.Empty<double>())),
            Ranks(third, ("Viper", new[] { 45.0 }), ("BlackMage", new[] { 50.0 }), ("Sage", new[] { 30.0 })),
        });
        var sage = RanksExplain.For(file, "Sage")!;
        Assert.Equal(new[] { "Vamp Fatale", "Second", "Third" }, sage.Bosses.Select(boss => boss.Boss));
        Assert.Equal(new[] { "Vamp Fatale", "Third" }, sage.Counted.Select(boss => boss.Boss));
        Assert.Equal("(40.00 + 60.00) ÷ 2 = 50.00", RanksExplain.ScoreSum(sage));
        Assert.Equal("(20.0 + 30.0) ÷ 2 = 25.0", RanksExplain.DpsSum(sage));
        Assert.True(sage.AddsUp);
        Assert.Equal("That is the 50.00 under Score in the list above.", RanksExplain.ScoreCheck(sage));
    }

    [Fact]
    public void Whatever_the_lists_hold_every_job_adds_up_to_the_score_and_the_damage_the_list_shows()
    {
        var random = new Random(20261205);
        var (explained, uneven, notes) = (0, 0, 0);
        for (var round = 0; round < 300; round++)
        {
            var jobs = Enumerable.Range(0, random.Next(1, 9)).Select(at => new FflogsJob($"Job {at}", $"Job{at}")).ToArray();
            var bosses = Enumerable.Range(0, random.Next(1, 6)).Select(at => Ranks(new FflogsBoss(at, $"Boss {at}"), jobs.Select(job => (job.Slug,
                Enumerable.Range(0, random.Next(0, 8)).Select(_ => Math.Round(20000 + random.NextDouble() * 30000, 1)).ToArray())).ToArray())).ToList();
            var scores = Fflogs.Combine(jobs, bosses);
            if (scores.Count == 0) continue;
            var file = Reading(jobs, bosses);
            // through the file, as the page gets it
            var (read, fault) = JobRanks.FromJson(JobRanks.ToJson(file));
            Assert.Null(fault);
            Assert.Equal(scores.Select(score => score.Job), RanksExplain.Jobs(read!));
            foreach (var score in scores)
            {
                var job = RanksExplain.For(read!, score.Job)!;
                Assert.True(job.AddsUp && job.DpsAddsUp, $"{score.Job} in round {round}: {job.Score} against {score.Score}");
                Assert.Equal(score.Score, job.Score, 0.0051);
                // the sums end in the very numbers the list shows
                Assert.EndsWith(JobRanks.Number(score.Score) + (job.Counted.Count() == 1 ? "." : ""), RanksExplain.ScoreSum(job));
                Assert.Equal($"That is the {JobRanks.Number(score.Score)} under Score in the list above.", RanksExplain.ScoreCheck(job));
                if (score.Dps is { } dps)
                {
                    Assert.Equal(dps, job.ShownDps);
                    Assert.EndsWith(RanksExplain.Amount(dps) + (job.Counted.Count() == 1 ? "." : ""), RanksExplain.DpsSum(job));
                    Assert.Equal($"Rounded, that is the {JobRanks.Damage(dps)} under aDPS in the list above.", RanksExplain.DpsCheck(job));
                }
                else uneven++;
                Assert.Equal(ByHandDiffers(RanksExplain.ScoreSum(job), 2), RanksExplain.ScoreByHand(job) is not null);
                Assert.Equal(ByHandDiffers(RanksExplain.DpsSum(job), 1), RanksExplain.DpsByHand(job) is not null);
                notes += RanksExplain.ScoreByHand(job) is null ? 0 : 1;
                foreach (var part in job.Bosses)
                {
                    var boss = bosses.Single(listed => listed.Boss.Name == part.Boss);
                    var middles = jobs.Where(listed => boss.Amounts[listed.Slug].Count > 0).ToDictionary(listed => listed.Name, listed => Fflogs.Middle(boss.Amounts[listed.Slug]));
                    Assert.Equal(middles.Values.Max(), part.BestMiddle, 6);
                    Assert.Equal(middles[part.BestJob], part.BestMiddle, 6);
                    if (!middles.TryGetValue(score.Job, out var middle))
                    {
                        Assert.Null(part.Own);
                        continue;
                    }
                    var sorted = boss.Amounts[jobs.Single(listed => listed.Name == score.Job).Slug].OrderByDescending(amount => amount).ToList();
                    var own = part.Own!;
                    Assert.Equal((sorted.Count, sorted[0], sorted[^1], middle), (own.Parses, own.Best, own.Last, own.Middle));
                    // the two around the middle, counted from the best
                    Assert.Equal(sorted[(sorted.Count - 1) / 2], own.Upper);
                    Assert.Equal(sorted[sorted.Count / 2], own.Lower);
                    Assert.Equal(100 * middle / part.BestMiddle, part.Percent!.Value, 6);
                }
                explained++;
            }
        }
        // coverage of the run itself
        Assert.True(explained > 800 && uneven > 100 && notes > 10, $"{explained} jobs explained, {uneven} of them without the damage, {notes} with a line about the sum by hand");
    }

    // a sum as shown, "(a + b) ÷ n = r": whether its parts, averaged and rounded as at school, give another result
    private static bool ByHandDiffers(string sum, int decimals)
    {
        if (!sum.StartsWith('(')) return false;
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        var parts = sum[1..sum.IndexOf(')')].Split(" + ").Select(part => decimal.Parse(part, System.Globalization.NumberStyles.Number, culture)).ToList();
        var shown = decimal.Parse(sum[(sum.LastIndexOf('=') + 2)..], System.Globalization.NumberStyles.Number, culture);
        return Math.Round(parts.Sum() / parts.Count, decimals, MidpointRounding.AwayFromZero) != shown;
    }

    [Fact]
    public void The_file_holds_the_numbers_by_boss_and_one_without_them_still_reads()
    {
        var file = Paper();
        var json = JobRanks.ToJson(file);
        Assert.Contains("\"Bosses\"", json);
        var (read, fault) = JobRanks.FromJson(json);
        Assert.Null(fault);
        Assert.Equal(file.Bosses!.SelectMany(boss => boss.Jobs), read!.Bosses!.SelectMany(boss => boss.Jobs));
        // a reading made by hand, or by an older build
        var plain = JobRanks.ToJson(file with { Bosses = null });
        Assert.DoesNotContain("Bosses", plain);
        var (old, why) = JobRanks.FromJson(plain);
        Assert.Null(why);
        Assert.Null(old!.Bosses);
        Assert.Same(RanksExplain.Sample, RanksExplain.Source(old));
        Assert.Same(read, RanksExplain.Source(read));
        Assert.Null(RanksExplain.For(old, "Viper"));
        Assert.Empty(RanksExplain.Jobs(old));
    }

    // the first job of the first boss is Viper: 4 parses, 100, 80 and 60 around the middle 70, 40
    private static string Damaged(Action<JsonNode> change)
    {
        var tree = JsonNode.Parse(JobRanks.ToJson(Paper()))!;
        change(tree);
        return tree.ToJsonString();
    }

    private static JsonNode FirstJob(JsonNode tree) => tree["Bosses"]![0]!["Jobs"]![0]!;

    public static IEnumerable<object[]> Damage() => new (string What, Action<JsonNode> Change)[]
    {
        ("a middle below zero", tree => FirstJob(tree)["Middle"] = -1),
        ("a middle above the two around it", tree => FirstJob(tree)["Middle"] = 81),
        ("the upper of the two under the lower", tree => FirstJob(tree)["Upper"] = 50),
        ("a best under the middle", tree => FirstJob(tree)["Best"] = 79),
        ("a last over the middle", tree => FirstJob(tree)["Last"] = 61),
        ("no parses", tree => FirstJob(tree)["Parses"] = 0),
        ("a boss without a name", tree => tree["Bosses"]![1]!["Boss"] = " "),
        ("a job without a name", tree => FirstJob(tree)["Job"] = ""),
        ("a boss without jobs", tree => tree["Bosses"]![1]!["Jobs"] = new JsonArray()),
        // values of the wrong kind
        ("the part as text", tree => tree["Bosses"] = "x"),
        ("the part as a number", tree => tree["Bosses"] = 7),
        ("the part as an object", tree => tree["Bosses"] = new JsonObject()),
        ("a count with a fraction", tree => FirstJob(tree)["Parses"] = 3.5),
        ("an amount as text", tree => FirstJob(tree)["Best"] = "45000"),
        ("a boss's jobs as a number", tree => tree["Bosses"]![0]!["Jobs"] = 5),
        ("a job as a number", tree => tree["Bosses"]![0]!["Jobs"]![1] = 5),
        ("a boss as text", tree => tree["Bosses"]![0] = "Vamp Fatale"),
        ("a count too large for a whole number", tree => FirstJob(tree)["Parses"] = 1e10),
        ("nothing where a boss should be", tree => tree["Bosses"]![0] = null),
        ("nothing where a job should be", tree => tree["Bosses"]![0]!["Jobs"]![0] = null),
        ("an empty part", tree => tree["Bosses"] = new JsonArray()),
        ("no part", tree => tree["Bosses"] = null),
        // numbers that would make a sentence's sum wrong
        ("a middle under the lower of the two around it", tree => FirstJob(tree)["Middle"] = 59),
        ("a middle that is not halfway between the two", tree => FirstJob(tree)["Middle"] = 75),
        ("two around the middle of an odd count", tree => tree["Bosses"]![0]!["Jobs"]![2]!["Upper"] = 25),
        // halfway between them is still the middle, so only the odd count gives it away
        ("two around the middle of an odd count, the middle between them", tree =>
        {
            tree["Bosses"]![0]!["Jobs"]![2]!["Upper"] = 25;
            tree["Bosses"]![0]!["Jobs"]![2]!["Lower"] = 15;
        }),
        ("one parse with another best than its middle", tree => tree["Bosses"]![0]!["Jobs"]![1]!["Best"] = 95),
        ("one parse with another last than its middle", tree => tree["Bosses"]![0]!["Jobs"]![1]!["Last"] = 85),
        ("the same job twice on a boss", tree => tree["Bosses"]![0]!["Jobs"]![1]!["Job"] = "viper"),
    }.Select(entry => new object[] { entry.What, entry.Change });

    [Theory]
    [MemberData(nameof(Damage))]
    public void A_damaged_part_by_boss_costs_the_explanation_and_never_the_list(string what, Action<JsonNode> change)
    {
        var (read, fault) = JobRanks.FromJson(Damaged(change));
        Assert.True(fault is null, $"{what}: {fault}");
        Assert.Equal(new[] { "Black Mage", "Viper", "Sage" }, read!.Jobs.OrderByDescending(job => job.Score).Select(job => job.Job));
        Assert.Null(read.Bosses);
        Assert.Same(RanksExplain.Sample, RanksExplain.Source(read));
    }

    [Fact]
    public void An_undamaged_part_survives_the_same_trip()
    {
        var (read, fault) = JobRanks.FromJson(Damaged(_ => { }));
        Assert.Null(fault);
        Assert.Equal(2, read!.Bosses!.Count);
        Assert.Same(read, RanksExplain.Source(read));
    }

    // the file's shape before the part by boss
    private sealed record OlderFile
    {
        public int Version { get; init; }
        public string Title { get; init; } = "";
        public DateTime Read { get; init; }
        public List<JobScore> Jobs { get; init; } = new();
    }

    [Fact]
    public void A_build_from_before_the_part_reads_a_file_with_it()
    {
        var older = JsonSerializer.Deserialize<OlderFile>(JobRanks.ToJson(Paper()))!;
        Assert.Equal((JobRanks.FormatVersion, "Test Tier (Savage)", 3), (older.Version, older.Title, older.Jobs.Count));
    }

    [Fact]
    public void A_part_that_names_none_of_the_lists_jobs_gives_the_made_up_example()
    {
        var file = Paper();
        var strangers = file with { Bosses = file.Bosses!.Select(boss => boss with { Jobs = boss.Jobs.Select(job => job with { Job = "Somebody " + job.Job }).ToList() }).ToList() };
        Assert.Empty(RanksExplain.Jobs(strangers));
        Assert.Same(RanksExplain.Sample, RanksExplain.Source(strangers));
    }

    [Fact]
    public void A_job_level_with_the_best_one_is_told_it_counts_100()
    {
        // Viper is listed first and has the same middle as the Sage
        var file = Reading(Three, new[] { Ranks(Tier.Bosses[0], ("Viper", new[] { 50.0 }), ("BlackMage", new[] { 40.0 }), ("Sage", new[] { 50.0 })) });
        var sage = RanksExplain.For(file, "Sage")!;
        Assert.Equal(100.0, sage.Score, 6);
        Assert.Equal("Vamp Fatale: Sage has the highest middle number here, 50.0, so it counts 100.", RanksExplain.PercentSum("Sage", sage.Bosses[0]));
        // the table names the job itself as the best one, not the one it is level with
        Assert.Equal("Sage", sage.Bosses[0].BestJob);
        Assert.Equal("Viper", RanksExplain.For(file, "Viper")!.Bosses[0].BestJob);
        Assert.Equal("Viper", RanksExplain.For(file, "Black Mage")!.Bosses[0].BestJob);
        Assert.Equal("Vamp Fatale: 40.0 ÷ 50.0 (Viper) × 100 = 80.00.", RanksExplain.PercentSum("Black Mage", RanksExplain.For(file, "Black Mage")!.Bosses[0]));
    }

    [Fact]
    public void A_sum_that_comes_out_otherwise_by_hand_says_so_and_one_that_does_not_stays_quiet()
    {
        var third = new FflogsBoss(103, "Third");
        // percents 66.666..., 66.666... and 100: shown as 66.67 + 66.67 + 100.00, which by hand is 77.78 as well
        var quiet = RanksExplain.For(Reading(Three, new[]
        {
            Ranks(Tier.Bosses[0], ("Viper", new[] { 20.0 }), ("BlackMage", new[] { 30.0 })),
            Ranks(Tier.Bosses[1], ("Viper", new[] { 20.0 }), ("BlackMage", new[] { 30.0 })),
            Ranks(third, ("Viper", new[] { 30.0 }), ("BlackMage", new[] { 30.0 })),
        }), "Viper")!;
        Assert.Equal("(66.67 + 66.67 + 100.00) ÷ 3 = 77.78", RanksExplain.ScoreSum(quiet));
        Assert.Null(RanksExplain.ScoreByHand(quiet));
        Assert.Equal("(20.0 + 20.0 + 30.0) ÷ 3 = 23.3", RanksExplain.DpsSum(quiet));
        Assert.Null(RanksExplain.DpsByHand(quiet));
        // amounts 10.06, 10.06 and 10.03 are shown as 10.1 + 10.1 + 10.0: by hand 10.0666..., in truth 10.05, which the list has as 10.0
        var small = RanksExplain.For(Reading(Three, new[] { Ranks(Tier.Bosses[0], ("Viper", new[] { 10.06 })), Ranks(Tier.Bosses[1], ("Viper", new[] { 10.06 })), Ranks(third, ("Viper", new[] { 10.03 })) }), "Viper")!;
        Assert.Equal("(10.1 + 10.1 + 10.0) ÷ 3 = 10.0", RanksExplain.DpsSum(small));
        Assert.Equal("Added up by hand, the rounded amounts give about 10.06667. The plugin adds the unrounded ones, which gives 10.0.", RanksExplain.DpsByHand(small));
        Assert.Equal("Rounded, that is the 10 under aDPS in the list above.", RanksExplain.DpsCheck(small));
        Assert.Null(RanksExplain.ScoreByHand(small));
        // thousands keep their comma on the way
        var large = RanksExplain.For(Reading(Three, new[] { Ranks(Tier.Bosses[0], ("Viper", new[] { 45000.06 })), Ranks(Tier.Bosses[1], ("Viper", new[] { 46000.06 })), Ranks(third, ("Viper", new[] { 47000.03 })) }), "Viper")!;
        Assert.Equal("(45,000.1 + 46,000.1 + 47,000.0) ÷ 3 = 46,000.0", RanksExplain.DpsSum(large));
        Assert.Equal("Added up by hand, the rounded amounts give about 46,000.06667. The plugin adds the unrounded ones, which gives 46,000.0.", RanksExplain.DpsByHand(large));
        // a hand result that ends within five decimals is given as it is
        var halves = RanksExplain.For(Reading(Three, new[] { Ranks(Tier.Bosses[0], ("Viper", new[] { 10.06 })), Ranks(Tier.Bosses[1], ("Viper", new[] { 10.03 })) }), "Viper")!;
        Assert.Equal("(10.1 + 10.0) ÷ 2 = 10.0", RanksExplain.DpsSum(halves));
        Assert.Equal("Added up by hand, the rounded amounts give 10.05. The plugin adds the unrounded ones, which gives 10.0.", RanksExplain.DpsByHand(halves));
    }

    [Fact]
    public void A_score_on_a_half_is_shown_as_the_list_rounds_it()
    {
        // 777 of 800 is 97.125 exactly; the reading rounds that to 97.12 and a percent shown alone reads 97.13
        var once = RanksExplain.For(Reading(Three, new[] { Ranks(Tier.Bosses[0], ("Viper", new[] { 777.0 }), ("BlackMage", new[] { 800.0 })) }), "Viper")!;
        Assert.Equal(97.12, once.Listed);
        Assert.True(once.AddsUp);
        Assert.Equal("Vamp Fatale: 777.0 ÷ 800.0 (Black Mage) × 100 = 97.13.", RanksExplain.PercentSum("Viper", once.Bosses[0]));
        Assert.Equal("With one boss counted the score is that boss's percent, 97.125, which the list rounds to 97.12.", RanksExplain.ScoreSum(once));
        Assert.Equal("That is the 97.12 under Score in the list above.", RanksExplain.ScoreCheck(once));
        // one number is no sum to check by hand
        Assert.Null(RanksExplain.ScoreByHand(once));
        Assert.Null(RanksExplain.DpsByHand(once));
        Assert.Equal("With one boss counted the aDPS is that boss's middle number: 777.0.", RanksExplain.DpsSum(once));
        // the same on two bosses: the sum ends in the list's number, and a line says why the parts look like more
        var twice = RanksExplain.For(Reading(Three, new[]
        {
            Ranks(Tier.Bosses[0], ("Viper", new[] { 777.0 }), ("BlackMage", new[] { 800.0 })),
            Ranks(Tier.Bosses[1], ("Viper", new[] { 777.0 }), ("BlackMage", new[] { 800.0 })),
        }), "Viper")!;
        Assert.Equal(97.12, twice.Listed);
        Assert.Equal("(97.13 + 97.13) ÷ 2 = 97.12", RanksExplain.ScoreSum(twice));
        Assert.Equal("Added up by hand, the rounded percents give 97.13. The plugin adds the unrounded ones, which gives 97.12.", RanksExplain.ScoreByHand(twice));
        // and for the damage of one boss: 10.25 reads 10.3 alone, the list has it as 10.2
        var amount = RanksExplain.For(Reading(Three, new[] { Ranks(Tier.Bosses[0], ("Viper", new[] { 10.25 })) }), "Viper")!;
        Assert.Equal(10.2, amount.ListedDps);
        Assert.Equal("With one boss counted the aDPS is that boss's middle number, 10.25, which the list rounds to 10.2.", RanksExplain.DpsSum(amount));
        Assert.True(amount.DpsAddsUp);
    }

    [Fact]
    public void Damage_that_is_not_the_lists_own_is_called_out_too()
    {
        var file = Paper();
        var other = file with { Jobs = file.Jobs.Select(job => job.Job == "Viper" ? job with { Dps = 61.5 } : job).ToList() };
        var viper = RanksExplain.For(other, "Viper")!;
        Assert.True(viper.AddsUp);
        Assert.False(viper.DpsAddsUp);
        Assert.Equal("The list above says 62: these numbers by boss are not the ones it was made of. Refresh reads both anew.", RanksExplain.DpsCheck(viper));
        Assert.True(RanksExplain.For(other, "Sage")!.DpsAddsUp);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void An_amount_that_is_none_costs_the_explanation_even_when_the_amounts_agree_with_each_other(double amount)
    {
        var file = Paper();
        // one parse: best, last and middle are the same amount, so only the amount itself is wrong
        var bosses = file.Bosses!.Select(boss => boss with
        {
            Jobs = boss.Jobs.Select(job => job.Parses == 1 ? job with { Best = amount, Upper = amount, Lower = amount, Middle = amount, Last = amount } : job).ToList(),
        }).ToList();
        var (read, fault) = JobRanks.FromJson(JobRanks.ToJson(file with { Bosses = bosses }));
        Assert.Null(fault);
        Assert.Equal(3, read!.Jobs.Count);
        Assert.Null(read.Bosses);
    }

    [Fact]
    public void Numbers_by_boss_that_are_not_the_lists_own_are_called_out()
    {
        var file = Paper();
        var other = file with { Jobs = file.Jobs.Select(job => job.Job == "Viper" ? job with { Score = 91.5 } : job).ToList() };
        var viper = RanksExplain.For(other, "Viper")!;
        Assert.False(viper.AddsUp);
        Assert.Equal("The list above says 91.50: these numbers by boss are not the ones it was made of. Refresh reads both anew.", RanksExplain.ScoreCheck(viper));
        Assert.True(RanksExplain.For(other, "Sage")!.AddsUp);
    }

    [Fact]
    public void The_made_up_example_adds_up_too()
    {
        var sample = RanksExplain.Sample;
        Assert.Equal(new[] { "Samurai", "Viper", "Paladin" }, RanksExplain.Jobs(sample));
        foreach (var name in RanksExplain.Jobs(sample))
        {
            var job = RanksExplain.For(sample, name)!;
            Assert.True(job.AddsUp, name);
            Assert.Equal(job.ListedDps!.Value, job.Dps, 6);
        }
        var samurai = RanksExplain.For(sample, "Samurai")!;
        Assert.Equal("(100.00 + 95.00) ÷ 2 = 97.50", RanksExplain.ScoreSum(samurai));
        Assert.Equal("(50,000.0 + 38,000.0) ÷ 2 = 44,000.0", RanksExplain.DpsSum(samurai));
        Assert.Equal("First boss: the 50th highest is 50,100.0 and the 51st is 49,900.0. Halfway between them: (50,100.0 + 49,900.0) ÷ 2 = 50,000.0.",
            RanksExplain.MiddleSum("First boss", samurai.Bosses[0].Own!));
        Assert.Equal("Second boss: 38,000.0 ÷ 40,000.0 (Viper) × 100 = 95.00.", RanksExplain.PercentSum("Samurai", samurai.Bosses[1]));
        // it passes the file's own checks, so it can never be dropped as broken
        var (read, fault) = JobRanks.FromJson(JobRanks.ToJson(sample));
        Assert.Null(fault);
        Assert.NotNull(read!.Bosses);
    }

    [Fact]
    public void The_first_step_says_what_was_asked_of_ff_logs()
    {
        var hundred = Enumerable.Range(1, 100).Select(n => 1000.0 * n).ToArray();
        var full = Reading(Three, new[] { Ranks(Tier.Bosses[0], ("Viper", hundred), ("Sage", hundred)), Ranks(Tier.Bosses[1], ("Viper", hundred), ("Sage", hundred)) });
        Assert.EndsWith("For every boss of Test Tier (Savage) the plugin asks for each job's 100 best parses.", RanksExplain.ListsBody(full));
        Assert.Equal("Vamp Fatale, Second", RanksExplain.BossNames(full));
        var mixed = Reading(Three, new[] { Ranks(Tier.Bosses[0], ("Viper", hundred), ("Sage", new[] { 5.0 })) });
        Assert.EndsWith("For every boss of Test Tier (Savage) the plugin asks for each job's 100 best parses. FF Logs had fewer for some jobs.", RanksExplain.ListsBody(mixed));
        Assert.EndsWith("For every boss of an example tier the plugin asks for each job's 100 best parses.", RanksExplain.ListsBody(RanksExplain.Sample));
        Assert.StartsWith("FF Logs keeps a leaderboard for every boss and every job. A parse is one player's recorded kill of a boss", RanksExplain.ListsBody(full));
    }

    [Fact]
    public void A_jobs_place_is_said_among_all_jobs_and_within_its_role()
    {
        var file = Paper();
        var table = JobRanks.Table(new[] { new JobInfo("Viper", "VPR", JobRole.Dps), new JobInfo("Black Mage", "BLM", JobRole.Dps), new JobInfo("Sage", "SGE", JobRole.Healer) });
        var rows = JobRanks.Rows(file, table);
        Assert.Equal("Black Mage is 1st of 3 jobs and the 1st of the DPS.", RanksExplain.PlaceLine("Black Mage", rows));
        Assert.Equal("Viper is 2nd of 3 jobs and the 2nd of the DPS.", RanksExplain.PlaceLine("Viper", rows));
        Assert.Equal("Sage is 3rd of 3 jobs and the 1st of the Healers.", RanksExplain.PlaceLine("Sage", rows));
        // a job the game does not list has no role
        var bare = JobRanks.Rows(file, JobRanks.Table(Array.Empty<JobInfo>()));
        Assert.Equal("Viper is 2nd of 3 jobs.", RanksExplain.PlaceLine("Viper", bare));
        Assert.Equal("", RanksExplain.PlaceLine("Paladin", rows));
    }

    [Fact]
    public void The_words_and_notes_say_what_the_plugin_does()
    {
        Assert.Equal("This reading has no numbers by boss for the jobs of its list, so the examples are made up. Refresh reads the real ones from FF Logs.", RanksExplain.MadeUpNote(key: true));
        Assert.Equal("This reading has no numbers by boss for the jobs of its list, so the examples are made up. Only a reading the plugin makes itself, with a key, holds them.",
            RanksExplain.MadeUpNote(key: false));
        Assert.Equal(new[] { "Parse", "aDPS", "rDPS, nDPS, cDPS", "Middle" }, RanksExplain.Glossary.Select(entry => entry.Word));
        Assert.Contains("Devilment and Standard Finish, Astrologian cards and Left Eye", RanksExplain.Glossary[1].Meaning);
        Assert.Contains("This list uses aDPS.", RanksExplain.Glossary[2].Meaning);
        Assert.Equal(4, RanksExplain.GoodToKnow.Count);
        Assert.Contains("halfway between those two", RanksExplain.MiddleBody);
        Assert.Contains("its number ÷ the best job's number × 100", RanksExplain.PercentBody);
        Assert.Contains("one for each boss it has parses on", RanksExplain.ScoreBody);
        Assert.Contains("the number the list is sorted by", RanksExplain.ScoreBody);
        Assert.Contains("takes no part in the order", RanksExplain.DpsBody);
    }
}
