using XIVHelper.Ranks;
using Xunit;

namespace XIVHelper.Tests;

public class JobRanksTests
{
    private static readonly JobInfo[] Game =
    {
        new("Paladin", "PLD", JobRole.Tank), new("Warrior", "WAR", JobRole.Tank), new("Dark Knight", "DRK", JobRole.Tank), new("Gunbreaker", "GNB", JobRole.Tank),
        new("White Mage", "WHM", JobRole.Healer), new("Scholar", "SCH", JobRole.Healer), new("Astrologian", "AST", JobRole.Healer), new("Sage", "SGE", JobRole.Healer),
        new("Monk", "MNK", JobRole.Dps), new("Dragoon", "DRG", JobRole.Dps), new("Ninja", "NIN", JobRole.Dps), new("Samurai", "SAM", JobRole.Dps),
        new("Reaper", "RPR", JobRole.Dps), new("Viper", "VPR", JobRole.Dps), new("Bard", "BRD", JobRole.Dps), new("Machinist", "MCH", JobRole.Dps),
        new("Dancer", "DNC", JobRole.Dps), new("Black Mage", "BLM", JobRole.Dps), new("Summoner", "SMN", JobRole.Dps), new("Red Mage", "RDM", JobRole.Dps),
        new("Pictomancer", "PCT", JobRole.Dps),
    };

    private static readonly Dictionary<string, JobInfo> Jobs = JobRanks.Table(Game);

    private static readonly DateTime Read = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Local);

    private static RanksFile Reading(params (string Job, double Score)[] jobs) => new()
    {
        Source = "https://example.com/statistics",
        Title = "A raid",
        View = "a view",
        Read = Read,
        Jobs = jobs.Select(job => new JobScore { Job = job.Job, Score = job.Score, Max = job.Score + 1 }).ToList(),
    };

    // every job of the game, none of them in the order of its score
    private static RanksFile Whole() => Reading(
        ("Summoner", 85), ("Pictomancer", 88), ("Viper", 94), ("Sage", 53), ("Reaper", 89), ("Gunbreaker", 56), ("Dancer", 72), ("Samurai", 90),
        ("Red Mage", 84), ("White Mage", 52), ("Warrior", 59), ("Astrologian", 36), ("Scholar", 44), ("Paladin", 60), ("Ninja", 89.5), ("Monk", 90.5),
        ("Machinist", 85.5), ("Dragoon", 84.5), ("Dark Knight", 65), ("Black Mage", 91), ("Bard", 69));

    private static List<RankRow> Rows(RanksFile file) => JobRanks.Rows(file, Jobs);

    private static string Letters(RanksFile file) => JobRanks.BarText(JobRanks.Bar(Rows(file), BarStyle.Letters));

    [Fact]
    public void The_bar_names_the_two_best_of_each_role_with_a_letter_for_the_role()
    {
        Assert.Equal("D:VPR|BLM, T:DRK|PLD, H:SGE|WHM", Letters(Whole()));
        Assert.Equal(new[] { ("D:VPR|BLM, T:DRK|PLD, H:SGE|WHM", (ushort)0) }, JobRanks.Bar(Rows(Whole()), BarStyle.Letters));
    }

    [Fact]
    public void In_role_colours_the_letters_go_and_each_role_has_its_colour()
    {
        var parts = JobRanks.Bar(Rows(Whole()), BarStyle.Colours);
        Assert.Equal(new[]
        {
            ("VPR|BLM", JobRanks.DpsColour), (" ", (ushort)0), ("DRK|PLD", JobRanks.TankColour), (" ", (ushort)0), ("SGE|WHM", JobRanks.HealerColour),
        }, parts);
        Assert.Equal("VPR|BLM DRK|PLD SGE|WHM", JobRanks.BarText(parts));
    }

    [Fact]
    public void The_dropdown_shows_each_style_with_the_entry_it_gives()
    {
        Assert.Equal("Role letters: D:VPR|BLM, T:DRK|PLD, H:SGE|WHM", JobRanks.StyleLabel(BarStyle.Letters, Rows(Whole())));
        Assert.Equal("Role colours: VPR|BLM DRK|PLD SGE|WHM", JobRanks.StyleLabel(BarStyle.Colours, Rows(Whole())));
        Assert.Equal("Role letters", JobRanks.StyleLabel(BarStyle.Letters, Rows(Reading(("Geomancer", 1)))));
        Assert.Equal("Role colours", JobRanks.StyleLabel(BarStyle.Colours, Array.Empty<RankRow>()));
    }

    [Fact]
    public void A_role_with_one_job_names_one_and_a_role_with_none_is_left_out()
    {
        Assert.Equal("D:VPR|BLM, H:SGE", Letters(Reading(("Sage", 50), ("Viper", 94), ("Black Mage", 91), ("Monk", 90))));
        Assert.Equal("T:WAR", Letters(Reading(("Warrior", 1))));
        Assert.Equal("VPR SGE", JobRanks.BarText(JobRanks.Bar(Rows(Reading(("Sage", 50), ("Viper", 94))), BarStyle.Colours)));
    }

    [Fact]
    public void A_list_without_a_job_of_this_game_gives_no_entry()
    {
        var rows = Rows(Reading(("Beastmaster", 70), ("Geomancer", 60)));
        Assert.Empty(JobRanks.Bar(rows, BarStyle.Letters));
        Assert.Empty(JobRanks.Bar(rows, BarStyle.Colours));
        Assert.Equal(2, JobRanks.Unknown(rows));
        Assert.All(rows, row => Assert.True(row.Role is null && row.RoleRank == 0 && row.Abbreviation.Length == 0));
    }

    [Fact]
    public void The_rows_run_from_the_highest_score_down_with_a_place_in_the_role()
    {
        var rows = Rows(Whole());
        Assert.Equal(Enumerable.Range(1, 21), rows.Select(row => row.Rank));
        Assert.Equal(rows.OrderByDescending(row => row.Score).Select(row => row.Name), rows.Select(row => row.Name));
        Assert.Equal(("Viper", "VPR", JobRole.Dps, 1), (rows[0].Name, rows[0].Abbreviation, rows[0].Role!.Value, rows[0].RoleRank));
        var knight = rows.Single(row => row.Abbreviation == "DRK");
        Assert.Equal((14, 1, 65d, 66d), (knight.Rank, knight.RoleRank, knight.Score, knight.Max!.Value));
        Assert.Equal(new[] { "SGE", "WHM", "SCH", "AST" }, rows.Where(row => row.Role == JobRole.Healer).Select(row => row.Abbreviation));
        Assert.Equal(new[] { 1, 2, 3, 4 }, rows.Where(row => row.Role == JobRole.Healer).Select(row => row.RoleRank));
    }

    [Fact]
    public void The_window_names_the_best_by_their_whole_names()
    {
        var rows = Rows(Whole());
        Assert.Equal("Viper, then Black Mage", JobRanks.TopLine(rows, JobRole.Dps));
        Assert.Equal("Dark Knight, then Paladin", JobRanks.TopLine(rows, JobRole.Tank));
        Assert.Equal("Sage, then White Mage", JobRanks.TopLine(rows, JobRole.Healer));
        Assert.Equal("None in the list", JobRanks.TopLine(Rows(Reading(("Viper", 1))), JobRole.Tank));
    }

    [Fact]
    public void Jobs_of_one_score_keep_the_files_order()
    {
        Assert.Equal("T:WAR|PLD", Letters(Reading(("Warrior", 60), ("Paladin", 60), ("Gunbreaker", 60))));
        Assert.Equal("T:GNB|PLD", Letters(Reading(("Gunbreaker", 60), ("Paladin", 60), ("Warrior", 60))));
    }

    [Theory]
    [InlineData("Dark Knight")]
    [InlineData("DarkKnight")]
    [InlineData(" dark knight ")]
    [InlineData("DARK-KNIGHT")]
    public void A_job_is_found_however_its_name_is_spaced(string name)
    {
        var row = Assert.Single(Rows(Reading((name, 5))));
        Assert.Equal(("Dark Knight", "DRK", JobRole.Tank), (row.Name, row.Abbreviation, row.Role!.Value));
    }

    [Fact]
    public void Whatever_the_scores_the_bar_and_the_window_name_the_highest_of_each_role()
    {
        var random = new Random(20261202);
        var (oneJobRoles, emptyRoles, strangers) = (0, 0, 0);
        for (var run = 0; run < 400; run++)
        {
            // a list of some jobs, in any order, each with a score of its own
            var picked = Game.OrderBy(_ => random.Next()).Take(random.Next(0, Game.Length + 1)).Select(job => (job.Name, Known: (JobInfo?)job)).ToList();
            if (random.Next(4) == 0) picked.Add(("Geomancer", null));
            if (random.Next(6) == 0) picked.Add(("Beastmaster", null));
            picked = picked.OrderBy(_ => random.Next()).ToList();
            var scores = Enumerable.Range(1, picked.Count).Select(n => n * 1.25).OrderBy(_ => random.Next()).ToList();
            var listed = picked.Select((job, at) => (job.Name, job.Known, Score: scores[at])).ToList();
            if (listed.Count == 0) continue;
            var rows = Rows(Reading(listed.Select(job => (job.Name, job.Score)).ToArray()));

            // worked out here from the scores alone
            var best = new Dictionary<JobRole, List<JobInfo>>();
            foreach (var role in new[] { JobRole.Dps, JobRole.Tank, JobRole.Healer })
                best[role] = listed.Where(job => job.Known?.Role == role).OrderByDescending(job => job.Score).Take(2).Select(job => job.Known!).ToList();
            var named = new[] { (JobRole.Dps, 'D'), (JobRole.Tank, 'T'), (JobRole.Healer, 'H') }.Where(role => best[role.Item1].Count > 0).ToList();
            var letters = string.Join(", ", named.Select(role => $"{role.Item2}:{string.Join('|', best[role.Item1].Select(job => job.Abbreviation))}"));
            var colours = string.Join(" ", named.Select(role => string.Join('|', best[role.Item1].Select(job => job.Abbreviation))));

            Assert.Equal(letters, JobRanks.BarText(JobRanks.Bar(rows, BarStyle.Letters)));
            var parts = JobRanks.Bar(rows, BarStyle.Colours);
            Assert.Equal(colours, JobRanks.BarText(parts));
            Assert.Equal(named.Select(role => JobRanks.Colour(role.Item1)), parts.Where(part => part.Colour != 0).Select(part => part.Colour));
            foreach (var (role, _) in named)
                Assert.Equal(string.Join(", then ", best[role].Select(job => job.Name)), JobRanks.TopLine(rows, role));

            // the table: every job once, highest first, each with the place its score gives it
            Assert.Equal(listed.OrderByDescending(job => job.Score).Select(job => job.Known?.Name ?? job.Name), rows.Select(row => row.Name));
            foreach (var row in rows)
            {
                var above = rows.Count(other => other.Score > row.Score);
                Assert.Equal(above + 1, row.Rank);
                Assert.Equal(row.Role is null ? 0 : rows.Count(other => other.Role == row.Role && other.Score > row.Score) + 1, row.RoleRank);
            }
            oneJobRoles += best.Values.Count(jobs => jobs.Count == 1);
            emptyRoles += best.Values.Count(jobs => jobs.Count == 0);
            strangers += JobRanks.Unknown(rows);
        }
        // the run met the thin lists too
        Assert.True(oneJobRoles > 10 && emptyRoles > 10 && strangers > 10, $"{oneJobRoles} roles of one job, {emptyRoles} empty, {strangers} strangers");
    }

    [Fact]
    public void A_file_written_by_hand_in_the_documented_shape_is_read()
    {
        const string text = """
            {
              "Version": 1,
              "Source": "https://example.com/statistics",
              "Title": "A raid (Savage)",
              "View": "aDPS, all bosses",
              "Read": "2026-12-02T15:30:00Z",
              "Jobs": [
                { "Job": "Viper", "Score": 94.04, "Max": 98.51 },
                { "Job": "Paladin", "Score": 59.48 }
              ]
            }
            """;
        var (file, error) = JobRanks.FromJson(text);
        Assert.Null(error);
        Assert.Equal(("A raid (Savage)", "aDPS, all bosses", 2), (file!.Title, file.View, file.Jobs.Count));
        Assert.Equal(new DateTime(2026, 12, 2, 15, 30, 0, DateTimeKind.Utc), file.Read.ToUniversalTime());
        Assert.Equal("D:VPR, T:PLD", Letters(file));
        Assert.Equal(98.51, file.Jobs[0].Max);
        Assert.Null(file.Jobs[1].Max);
    }

    [Fact]
    public void What_is_written_is_read_back_the_same()
    {
        var (file, error) = JobRanks.FromJson(JobRanks.ToJson(Whole()));
        Assert.Null(error);
        Assert.Equal(Whole().Jobs, file!.Jobs);
        Assert.Equal((Whole().Source, Whole().Title, Whole().View, Read), (file.Source, file.Title, file.View, file.Read.ToLocalTime()));
    }

    [Fact]
    public void A_file_that_cannot_be_trusted_is_turned_down_with_the_reason()
    {
        string Why(RanksFile file) => JobRanks.FromJson(JobRanks.ToJson(file)).Error ?? "read";
        Assert.Equal("it lists no jobs", Why(Reading()));
        Assert.Equal("it does not say when it was read", Why(Whole() with { Read = default }));
        Assert.Equal("it lists DarkKnight twice", Why(Reading(("Dark Knight", 5), ("DarkKnight", 4))));
        Assert.Equal("a job in it has no name", Why(Reading(("  ", 5))));
        Assert.Equal("a job in it has no name", Why(Reading(("--", 5))));
        Assert.Equal("it is format 2, this build reads 1", Why(Whole() with { Version = 2 }));
        // left out, a score would read as 0 and a version as this build's own
        Assert.Contains("Score", JobRanks.FromJson("{ \"Version\": 1, \"Read\": \"2026-12-02T15:30:00Z\", \"Jobs\": [ { \"Job\": \"Viper\" } ] }").Error);
        Assert.Contains("Version", JobRanks.FromJson("{ \"Read\": \"2026-12-02T15:30:00Z\", \"Jobs\": [ { \"Job\": \"Viper\", \"Score\": 1 } ] }").Error);
        Assert.Contains("$.Jobs[0].Score", JobRanks.FromJson("{ \"Version\": 1, \"Read\": \"2026-12-02T15:30:00Z\", \"Jobs\": [ { \"Job\": \"Viper\", \"Score\": null } ] }").Error);
        Assert.Equal("the job rankings could not be read (it lists no jobs)", JobRanks.Unreadable("it lists no jobs."));
        Assert.Equal("the file is empty", JobRanks.FromJson("null").Error);
        Assert.Contains("$.Jobs[0].Score", JobRanks.FromJson("{ \"Version\": 1, \"Read\": \"2026-12-02T15:30:00Z\", \"Jobs\": [ { \"Job\": \"Viper\", \"Score\": \"high\" } ] }").Error);
        Assert.NotNull(JobRanks.FromJson("not json").Error);
        Assert.Equal("it lists no jobs", JobRanks.FromJson("{ \"Version\": 1, \"Read\": \"2026-12-02T15:30:00Z\", \"Jobs\": null }").Error);
        Assert.Equal("a job in it has no name", JobRanks.FromJson("{ \"Version\": 1, \"Read\": \"2026-12-02T15:30:00Z\", \"Jobs\": [ null ] }").Error);
    }

    [Fact]
    public void A_reading_without_its_words_is_still_read()
    {
        var (file, error) = JobRanks.FromJson("{ \"Version\": 1, \"Read\": \"2026-12-02T15:30:00Z\", \"Source\": null, \"Title\": null, \"Jobs\": [ { \"Job\": \"Viper\", \"Score\": 1 } ] }");
        Assert.Null(error);
        Assert.Equal(("", "", ""), (file!.Source, file.Title, file.View));
        Assert.Null(JobRanks.Link(file));
        Assert.StartsWith("The two best jobs of each role.\n", JobRanks.Tooltip(file, Read));
    }

    [Fact]
    public void The_age_goes_by_the_calendar_and_two_weeks_is_old()
    {
        var late = new DateTime(2026, 12, 2, 23, 50, 0, DateTimeKind.Local);
        Assert.Equal("today", JobRanks.Age(Read, late));
        Assert.Equal("yesterday", JobRanks.Age(late, late.AddMinutes(20)));
        Assert.Equal("5 days ago", JobRanks.Age(Read, Read.AddDays(5)));
        Assert.Equal("today", JobRanks.Age(Read, Read.AddDays(-3)));
        Assert.False(JobRanks.Stale(Read, Read.AddDays(13)));
        Assert.True(JobRanks.Stale(Read, Read.AddDays(14)));
        Assert.Equal("2 Dec 2026, 10:00", Moment.Logged(Read));
        Assert.Equal("2 Dec 2026, 23:05", Moment.Logged(new DateTime(2026, 12, 2, 23, 5, 0, DateTimeKind.Local)));
        // a reading stamped in UTC, as the file has it, is told in this computer's time
        var stamped = new DateTime(2026, 12, 2, 16, 0, 55, DateTimeKind.Utc);
        Assert.Equal(stamped.ToLocalTime().ToString("d MMM yyyy, HH:mm", System.Globalization.CultureInfo.InvariantCulture), Moment.Logged(stamped));
    }

    [Fact]
    public void The_moment_of_the_reading_is_said_as_one_would_say_it()
    {
        DateTime At(int month, int day, int hour, int minute, int year = 2026) => new(year, month, day, hour, minute, 0, DateTimeKind.Local);
        var now = At(12, 3, 21, 30);
        Assert.Equal("today at 12:00 AM", Moment.Said(At(12, 3, 0, 0), now));
        Assert.Equal("today at 9:05 PM", Moment.Said(At(12, 3, 21, 5), now));
        Assert.Equal("today at 12:05 PM", Moment.Said(At(12, 3, 12, 5), now));
        Assert.Equal("yesterday at 11:40 PM", Moment.Said(At(12, 2, 23, 40), now));
        // by the calendar, not by hours gone: late last night is yesterday an hour later
        Assert.Equal("yesterday at 11:40 PM", Moment.Said(At(12, 2, 23, 40), At(12, 3, 0, 20)));
        Assert.Equal("Dec 1 at 9:15 AM", Moment.Said(At(12, 1, 9, 15), now));
        Assert.Equal("Nov 28 at 9:15 PM", Moment.Said(At(11, 28, 21, 15), now));
        Assert.Equal("Dec 30, 2025 at 9:15 PM", Moment.Said(At(12, 30, 21, 15, 2025), now));
        // a reading stamped later than the clock here reads as today, not as a day that has not come
        Assert.Equal("today at 11:00 PM", Moment.Said(At(12, 3, 23, 0), now));
        // stamped in UTC, as the file has it
        var stamped = new DateTime(2026, 12, 3, 4, 30, 0, DateTimeKind.Utc);
        Assert.Equal("today at " + stamped.ToLocalTime().ToString("h:mm tt", System.Globalization.CultureInfo.InvariantCulture), Moment.Said(stamped, stamped.AddMinutes(1)));
        Assert.Equal("The two best jobs of each role in A raid.\nRead from FF Logs yesterday at 10:00 AM.\nClick for the whole list.", JobRanks.Tooltip(Whole(), Read.AddDays(1)));
        Assert.Equal("The two best jobs of each role in A raid.\nRead from FF Logs on Dec 2 at 10:00 AM (2 days ago).\nClick for the whole list.", JobRanks.Tooltip(Whole(), Read.AddDays(2)));
    }

    [Fact]
    public void A_reading_time_that_names_no_zone_is_this_computers_own()
    {
        var (file, error) = JobRanks.FromJson("{ \"Version\": 1, \"Read\": \"2026-12-02T20:00:00\", \"Title\": \"A raid\", \"Jobs\": [ { \"Job\": \"Viper\", \"Score\": 1 } ] }");
        Assert.Null(error);
        var now = new DateTime(2026, 12, 4, 9, 0, 0, DateTimeKind.Local);
        Assert.Equal("The two best jobs of each role in A raid.\nRead from FF Logs on Dec 2 at 8:00 PM (2 days ago).\nClick for the whole list.", JobRanks.Tooltip(file!, now));
        Assert.Equal(2, JobRanks.Days(file!.Read, now));
        // the same moment written with its zone, as the page's script writes it, says the same wherever this runs
        var stamped = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal(Moment.Said(stamped.ToLocalTime(), stamped.AddDays(5)), Moment.Said(stamped, stamped.AddDays(5)));
    }

    [Fact]
    public void The_tooltip_says_what_when_and_how_old()
    {
        Assert.Equal("The two best jobs of each role in A raid.\nRead from FF Logs today at 10:00 AM.\nClick for the whole list.", JobRanks.Tooltip(Whole(), Read));
        Assert.Equal("The two best jobs of each role in A raid.\nRead from FF Logs on Dec 2 at 10:00 AM (20 days ago). The numbers are old.\nClick for the whole list.",
            JobRanks.Tooltip(Whole(), Read.AddDays(20)));
    }

    [Theory]
    [InlineData("https://example.com/statistics", "https://example.com/statistics")]
    [InlineData("http://example.com/a", "http://example.com/a")]
    [InlineData("file:///etc/passwd", null)]
    [InlineData("C:\\Windows\\notepad.exe", null)]
    [InlineData("example.com", null)]
    [InlineData("", null)]
    public void Only_a_web_address_is_handed_to_the_browser(string source, string? link)
        => Assert.Equal(link, JobRanks.Link(Whole() with { Source = source }));

    [Fact]
    public void The_log_says_what_was_loaded()
    {
        Assert.Equal("ranks: 21 jobs read on 2 Dec 2026, 10:00 (login); bar D:VPR|BLM, T:DRK|PLD, H:SGE|WHM", JobRanks.LoadedTrace(Whole(), Rows(Whole()), null, "login"));
        var odd = Reading(("Viper", 2), ("Geomancer", 1));
        Assert.Equal("ranks: 2 jobs read on 2 Dec 2026, 10:00 (at load); bar D:VPR; 1 of them no job of this game", JobRanks.LoadedTrace(odd, Rows(odd), null, "at load"));
        var strange = Reading(("Geomancer", 1));
        Assert.Equal("ranks: 1 job read on 2 Dec 2026, 10:00 (at load); bar empty; 1 of them no job of this game", JobRanks.LoadedTrace(strange, Rows(strange), null, "at load"));
        Assert.Equal("ranks: no file (at load)", JobRanks.LoadedTrace(null, Array.Empty<RankRow>(), null, "at load"));
        Assert.Equal("ranks: the job rankings could not be read (x) (login)", JobRanks.LoadedTrace(null, Array.Empty<RankRow>(), JobRanks.Unreadable("x"), "login"));
    }

    [Fact]
    public void The_games_jobs_are_kept_by_name_and_a_nameless_one_is_dropped()
    {
        var table = JobRanks.Table(new[] { new JobInfo("Red Mage", "RDM", JobRole.Dps), new JobInfo("", "XXX", JobRole.Dps), new JobInfo("Odd", "", JobRole.Tank) });
        Assert.Equal(new[] { "redmage" }, table.Keys);
    }
}
