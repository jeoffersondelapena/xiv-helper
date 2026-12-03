using XIVHelper.Ranks;
using Xunit;

namespace XIVHelper.Tests;

public sealed class RanksReaderTests : IDisposable
{
    private static readonly JobInfo[] Game =
    {
        new("Paladin", "PLD", JobRole.Tank), new("Warrior", "WAR", JobRole.Tank), new("Dark Knight", "DRK", JobRole.Tank),
        new("White Mage", "WHM", JobRole.Healer), new("Scholar", "SCH", JobRole.Healer), new("Sage", "SGE", JobRole.Healer),
        new("Monk", "MNK", JobRole.Dps), new("Samurai", "SAM", JobRole.Dps), new("Viper", "VPR", JobRole.Dps), new("Black Mage", "BLM", JobRole.Dps),
    };

    private static readonly Dictionary<string, JobInfo> Jobs = JobRanks.Table(Game);

    private readonly string folder = Path.Combine(Path.GetTempPath(), "xivhelper-ranks-" + Guid.NewGuid().ToString("N"));
    private readonly DateTime read = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Local);
    private readonly List<string> said = new();
    private DateTime now = new(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
    private int writes;

    public RanksReaderTests() => Directory.CreateDirectory(folder);

    private string FilePath => Path.Combine(folder, JobRanks.FileName);

    public void Dispose() => Directory.Delete(folder, true);

    // every write gets a time of its own, whatever the disk makes of two quick ones
    private void Write(string text)
    {
        File.WriteAllText(FilePath, text);
        File.SetLastWriteTimeUtc(FilePath, new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc).AddSeconds(++writes));
    }

    private void Write(params (string Job, double Score)[] jobs) => Write(JobRanks.ToJson(new RanksFile
    {
        Title = "A raid",
        Read = read,
        Jobs = jobs.Select(job => new JobScore { Job = job.Job, Score = job.Score }).ToList(),
    }));

    private RanksReader Reader() => new(FilePath, Jobs, said.Add);

    // the plugin's look a few seconds on
    private void Later(RanksReader reader) => Assert.True(reader.Follow(now = now.AddSeconds(RanksReader.FollowSeconds), false));

    private static string? Bar(RanksReader reader, bool inBar = true, BarStyle style = BarStyle.Letters)
        => reader.Entry(inBar, style, DateTime.Now) is { } entry ? JobRanks.BarText(entry.Parts) : null;

    [Fact]
    public void Without_the_file_there_is_no_entry_and_no_complaint()
    {
        var reader = Reader();
        Assert.Null(Bar(reader));
        Assert.Null(reader.Error);
        Assert.Null(reader.Reading);
        Assert.Empty(reader.Rows);
        Assert.Equal(new[] { "ranks: no file (at load)" }, said);
    }

    [Fact]
    public void A_file_that_is_there_at_load_is_shown_at_once()
    {
        Write(("Viper", 94), ("Black Mage", 91), ("Monk", 90), ("Dark Knight", 65), ("Paladin", 60), ("Warrior", 59), ("Sage", 53), ("White Mage", 52));
        var reader = Reader();
        Assert.Equal("D:VPR|BLM, T:DRK|PLD, H:SGE|WHM", Bar(reader));
        Assert.Equal("VPR|BLM DRK|PLD SGE|WHM", Bar(reader, style: BarStyle.Colours));
        Assert.Equal(8, reader.Rows.Count);
        Assert.Equal("A raid", reader.Reading!.Title);
    }

    [Fact]
    public void A_file_that_turns_up_or_changes_is_followed_a_few_seconds_later()
    {
        var reader = Reader();
        Later(reader);
        Write(("Viper", 94), ("Monk", 90), ("Paladin", 60));
        // asked again too soon: the file is not looked at
        Assert.False(reader.Follow(now.AddSeconds(RanksReader.FollowSeconds - 1), false));
        Assert.Null(Bar(reader));
        Later(reader);
        Assert.Equal("D:VPR|MNK, T:PLD", Bar(reader));
        // the same jobs with the scores the other way round
        Write(("Viper", 80), ("Monk", 90), ("Paladin", 60), ("Warrior", 70), ("Sage", 5));
        Later(reader);
        Assert.Equal("D:MNK|VPR, T:WAR|PLD, H:SGE", Bar(reader));
        File.Delete(FilePath);
        Later(reader);
        Assert.Null(Bar(reader));
        Assert.Null(reader.Error);
    }

    [Fact]
    public void A_login_reads_the_file_at_once()
    {
        var reader = Reader();
        Later(reader);
        Write(("Samurai", 3), ("Scholar", 2));
        Assert.True(reader.Follow(now.AddSeconds(1), true));
        Assert.Equal("D:SAM, H:SCH", Bar(reader));
        Assert.Equal("ranks: 2 jobs read on 2 Dec 2026, 10:00 (login); bar D:SAM, H:SCH", said[^1]);
    }

    [Fact]
    public void The_switch_takes_the_entry_away_and_the_style_changes_how_it_reads()
    {
        Write(("Viper", 94), ("Paladin", 60), ("Sage", 53));
        var reader = Reader();
        Assert.Null(Bar(reader, inBar: false));
        Assert.Null(Bar(reader, inBar: false, style: BarStyle.Colours));
        var entry = reader.Entry(true, BarStyle.Colours, read)!.Value;
        Assert.Equal(new[] { ("VPR", JobRanks.DpsColour), (" ", (ushort)0), ("PLD", JobRanks.TankColour), (" ", (ushort)0), ("SGE", JobRanks.HealerColour) }, entry.Parts);
        Assert.Equal(new[] { ("D:VPR, T:PLD, H:SGE", (ushort)0) }, reader.Entry(true, BarStyle.Letters, read)!.Value.Parts);
    }

    [Fact]
    public void The_tooltip_tells_the_readings_age_as_the_days_pass()
    {
        Write(("Viper", 94));
        var reader = Reader();
        Assert.Contains("on 2 Dec 2026, 10:00 (today).\n", reader.Entry(true, BarStyle.Letters, read)!.Value.Tooltip);
        Assert.Contains("(3 days ago).\n", reader.Entry(true, BarStyle.Letters, read.AddDays(3))!.Value.Tooltip);
        Assert.Contains("(15 days ago). The numbers are old.\n", reader.Entry(true, BarStyle.Letters, read.AddDays(15))!.Value.Tooltip);
    }

    [Fact]
    public void A_broken_file_gives_no_entry_says_why_once_and_is_read_again_until_it_is_whole()
    {
        Write(("Viper", 94), ("Paladin", 60));
        var reader = Reader();
        Write("{ \"Version\": 1, \"Jobs\": [");
        var caught = File.GetLastWriteTimeUtc(FilePath);
        Later(reader);
        Assert.Null(Bar(reader));
        Assert.StartsWith("the job rankings could not be read (", reader.Error);
        Assert.Empty(reader.Rows);
        Later(reader);
        Later(reader);
        Assert.Equal(1, said.Count(line => line.Contains("could not be read")));
        // finished by its writer without the file's time moving on
        File.WriteAllText(FilePath, JobRanks.ToJson(new RanksFile { Read = read, Jobs = new List<JobScore> { new() { Job = "Monk", Score = 1 } } }));
        File.SetLastWriteTimeUtc(FilePath, caught);
        Later(reader);
        Assert.Null(reader.Error);
        Assert.Equal("D:MNK", Bar(reader));
        Assert.Equal("ranks: 1 job read on 2 Dec 2026, 10:00 (read again after a failure); bar D:MNK", said[^1]);
    }

    [Fact]
    public void A_list_of_strangers_is_read_and_gives_no_entry()
    {
        Write(("Geomancer", 9), ("Beastmaster", 8));
        var reader = Reader();
        Assert.Null(reader.Error);
        Assert.Equal(2, reader.Rows.Count);
        Assert.Null(Bar(reader));
        Assert.Null(Bar(reader, style: BarStyle.Colours));
    }

    [Fact]
    public void Whatever_lies_in_the_folder_the_entry_is_the_one_its_scores_give()
    {
        var random = new Random(20261202);
        var reader = Reader();
        var (whole, broken, missing) = (0, 0, 0);
        for (var step = 0; step < 300; step++)
        {
            string? expected = null;
            switch (random.Next(6))
            {
                case 0:
                    if (File.Exists(FilePath)) File.Delete(FilePath);
                    missing++;
                    break;
                case 1:
                    Write("{ \"Version\": 1, \"Read\": \"2026-12-02T02:00:00Z\", \"Jobs\": [ { \"Job\": \"Viper\" } ] }");
                    broken++;
                    break;
                default:
                    var picked = Game.OrderBy(_ => random.Next()).Take(random.Next(1, Game.Length + 1)).ToList();
                    var scores = Enumerable.Range(1, picked.Count).Select(n => n * 2.5).OrderBy(_ => random.Next()).ToList();
                    Write(picked.Select((job, at) => (job.Name, scores[at])).ToArray());
                    // worked out here from the scores alone
                    var best = new[] { (JobRole.Dps, 'D'), (JobRole.Tank, 'T'), (JobRole.Healer, 'H') }
                        .Select(role => (role.Item2, Jobs: picked.Select((job, at) => (job, Score: scores[at])).Where(job => job.job.Role == role.Item1)
                            .OrderByDescending(job => job.Score).Take(2).Select(job => job.job.Abbreviation).ToList()))
                        .Where(role => role.Jobs.Count > 0);
                    expected = string.Join(", ", best.Select(role => $"{role.Item1}:{string.Join('|', role.Jobs)}"));
                    whole++;
                    break;
            }
            if (random.Next(5) == 0) Assert.True(reader.Follow(now = now.AddSeconds(1), true));
            else Later(reader);
            var inBar = random.Next(4) != 0;
            Assert.Equal(inBar ? expected : null, Bar(reader, inBar));
            Assert.Equal(expected is null && File.Exists(FilePath), reader.Error is not null);
        }
        Assert.True(whole > 100 && broken > 20 && missing > 20, $"{whole} whole, {broken} broken, {missing} missing");
    }
}
