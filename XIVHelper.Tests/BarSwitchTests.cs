using XIVHelper.Ranks;
using XIVHelper.Setup;
using Xunit;

namespace XIVHelper.Tests;

public sealed class BarSwitchTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "xivhelper-bar-" + Guid.NewGuid().ToString("N"));
    private readonly DateTime start = new(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc);
    private int writes;

    private string FilePath => Path.Combine(folder, SettingsFile.FileName);

    public void Dispose()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
    }

    // a time of its own for each write, whatever the disk makes of two quick ones
    private void Stamp() => File.SetLastWriteTimeUtc(FilePath, start.AddSeconds(++writes));

    // "/helper bar" with its words, by the plugin's own call; what it says in chat
    private string Command(SettingsStore store, string words)
    {
        var said = BarSwitch.Run(store, words);
        if (File.Exists(FilePath)) Stamp();
        return said;
    }

    // a press on the switch at the foot of the sidebar, by the window's own call
    private void Press(SettingsStore store)
    {
        BarSwitch.Press(store);
        if (File.Exists(FilePath)) Stamp();
    }

    // which of the plugin's two entries are on the bar, for a character with a saved setup
    private static (bool Setup, bool Ranks) OnBar(SettingsStore store, SetupVerdict verdict = SetupVerdict.Ok)
        => (SetupWatch.OnBar(verdict, store.Current.InfoBar), BarSwitch.Ranks(store.Current));

    [Fact]
    public void The_entries_are_on_until_the_switch_is_set_and_an_older_file_keeps_them_on()
    {
        Assert.True(new HelperSettings().InfoBar);
        var (old, error) = SettingsFile.FromJson("{ \"Version\": 1, \"Pages\": [\"legs\"], \"RanksInBar\": true, \"RanksBar\": \"Colours\", \"FrontlineByJob\": true }");
        Assert.Null(error);
        Assert.True(old!.InfoBar);
        var store = new SettingsStore(FilePath);
        Assert.Equal((true, true), OnBar(store));
        // a file that cannot be read is the default too
        Directory.CreateDirectory(folder);
        File.WriteAllText(FilePath, "no json");
        Assert.True(new SettingsStore(FilePath).Current.InfoBar);
    }

    [Fact]
    public void Off_takes_every_entry_from_the_bar_whatever_its_own_switch_says_and_on_brings_them_back()
    {
        var store = new SettingsStore(FilePath);
        Assert.Equal((true, true), OnBar(store));
        Press(store);
        Assert.Equal((false, false), OnBar(store));
        foreach (var verdict in new[] { SetupVerdict.Ok, SetupVerdict.Changed, SetupVerdict.Unknown, SetupVerdict.Checking, SetupVerdict.Hidden })
            Assert.False(OnBar(store, verdict).Setup);
        // the job rankings' own switch changes nothing while the one above all is off
        store.Change(current => current with { RanksInBar = false }, "ranks off");
        Assert.False(OnBar(store).Ranks);
        store.Change(current => current with { RanksInBar = true }, "ranks on");
        Assert.False(OnBar(store).Ranks);
        Press(store);
        Assert.Equal((true, true), OnBar(store));
        // on again, each entry is back under its own rule
        store.Change(current => current with { RanksInBar = false }, "ranks off");
        Assert.Equal((true, false), OnBar(store));
        Assert.False(OnBar(store, SetupVerdict.Hidden).Setup);
        // and it is kept: a window opened later starts with it
        Press(store);
        Assert.False(new SettingsStore(FilePath).Current.InfoBar);
        Assert.False(new SettingsStore(FilePath).Current.RanksInBar);
    }

    [Fact]
    public void With_the_switch_off_the_job_rankings_have_no_entry_even_with_numbers_to_show()
    {
        Directory.CreateDirectory(folder);
        var ranks = Path.Combine(folder, JobRanks.FileName);
        File.WriteAllText(ranks, JobRanks.ToJson(new RanksFile
        {
            Read = DateTime.Now, Title = "A raid",
            Jobs = new List<JobScore> { new() { Job = "Viper", Score = 94 }, new() { Job = "Paladin", Score = 60 }, new() { Job = "Sage", Score = 53 } },
        }));
        var jobs = JobRanks.Table(new[] { new JobInfo("Viper", "VPR", JobRole.Dps), new JobInfo("Paladin", "PLD", JobRole.Tank), new JobInfo("Sage", "SGE", JobRole.Healer) });
        var reader = new RanksReader(ranks, jobs, null);
        var store = new SettingsStore(FilePath);
        Assert.NotNull(reader.Entry(BarSwitch.Ranks(store.Current), store.Current.RanksBar, DateTime.Now));
        Press(store);
        Assert.Null(reader.Entry(BarSwitch.Ranks(store.Current), store.Current.RanksBar, DateTime.Now));
        Press(store);
        Assert.NotNull(reader.Entry(BarSwitch.Ranks(store.Current), store.Current.RanksBar, DateTime.Now));
    }

    [Theory]
    [InlineData("", true, false)]
    [InlineData("", false, true)]
    [InlineData("   ", true, false)]
    [InlineData("on", false, true)]
    [InlineData("on", true, true)]
    [InlineData("off", true, false)]
    [InlineData("off", false, false)]
    [InlineData(" OFF ", true, false)]
    [InlineData("On", false, true)]
    public void The_command_flips_without_a_word_and_sets_with_on_or_off(string words, bool now, bool wanted)
        => Assert.Equal(wanted, BarSwitch.Wanted(words, now));

    [Theory]
    [InlineData("toggle")]
    [InlineData("on off")]
    [InlineData("1")]
    public void A_word_the_command_does_not_know_changes_nothing_and_says_how_it_is_used(string words)
    {
        Assert.Null(BarSwitch.Wanted(words, true));
        Assert.Null(BarSwitch.Wanted(words, false));
        var store = new SettingsStore(FilePath);
        Assert.Equal(BarSwitch.Usage, Command(store, words));
        Assert.True(store.Current.InfoBar);
        Assert.Contains("/helper bar on", BarSwitch.Usage);
    }

    [Fact]
    public void The_command_says_what_it_came_to_and_a_second_one_puts_the_entries_back()
    {
        var store = new SettingsStore(FilePath);
        Assert.StartsWith("info bar entries off:", Command(store, ""));
        Assert.Equal((false, false), OnBar(store));
        Assert.StartsWith("info bar entries on:", Command(store, ""));
        Assert.Equal((true, true), OnBar(store));
        Assert.StartsWith("info bar entries on:", Command(store, "on"));
        Assert.StartsWith("info bar entries off:", Command(store, "off"));
        Assert.StartsWith("info bar entries off:", Command(store, "off"));
        Assert.False(store.Current.InfoBar);
        // the words of the switch itself say which way a press goes
        Assert.Equal(("Bar entries: on", "Bar entries: off"), (BarSwitch.Chip(true), BarSwitch.Chip(false)));
        Assert.Equal("info bar entries on: each shows again under its own rule.", BarSwitch.Said(true));
        Assert.Contains("A press hides them all", BarSwitch.Tooltip(true));
        Assert.Contains("A press shows them again", BarSwitch.Tooltip(false));
    }

    [Fact]
    public void A_flip_in_one_game_window_counts_from_what_the_other_one_last_set()
    {
        var first = new SettingsStore(FilePath);
        var second = new SettingsStore(FilePath);
        Assert.StartsWith("info bar entries off:", Command(first, ""));
        // the second window has not looked at the file since: its flip still turns them on, not off again
        Assert.True(second.Current.InfoBar);
        Assert.StartsWith("info bar entries on:", Command(second, ""));
        first.Follow(start.AddHours(1));
        Assert.Equal((true, true), (first.Current.InfoBar, second.Current.InfoBar));
        Assert.Equal((true, true), OnBar(first));
    }

    [Fact]
    public void Whatever_is_pressed_or_typed_in_either_window_both_end_up_showing_what_the_last_one_asked_for()
    {
        var random = new Random(20261205);
        var stores = new[] { new SettingsStore(FilePath), new SettingsStore(FilePath) };
        var (on, ranks, offs, behind) = (true, true, 0, 0);
        for (var step = 0; step < 600; step++)
        {
            var store = stores[random.Next(2)];
            if (store.Current.InfoBar != on) behind++;
            switch (random.Next(6))
            {
                case 0:
                    // the command looks at the file first, so it flips what was last set in either window
                    Command(store, "");
                    on = !on;
                    break;
                case 1:
                    Command(store, "on");
                    on = true;
                    break;
                case 2:
                    Command(store, "off");
                    on = false;
                    break;
                case 3:
                    // a press goes by what this window shows, which may be behind the other one
                    on = !store.Current.InfoBar;
                    Press(store);
                    break;
                case 4:
                    ranks = !ranks;
                    var wanted = ranks;
                    store.Change(current => current with { RanksInBar = wanted }, "ranks");
                    Stamp();
                    break;
                default:
                    Assert.Equal(BarSwitch.Usage, Command(store, "sideways"));
                    break;
            }
            if (!on) offs++;
            // the window that acted shows it at once; the other one once it has looked at the file
            Assert.Equal((on, on && ranks), OnBar(store));
            Assert.Equal(BarSwitch.Chip(on), BarSwitch.Chip(store.Current.InfoBar));
            foreach (var each in stores)
            {
                if (random.Next(3) > 0) continue;
                each.Follow(start.AddHours(step + 1));
                Assert.Equal((on, on && ranks), OnBar(each));
            }
        }
        foreach (var each in stores)
        {
            each.Follow(start.AddHours(1000));
            Assert.Equal((on, on && ranks), OnBar(each));
        }
        Assert.InRange(offs, 100, 500);
        // the run did meet windows that had not caught up
        Assert.InRange(behind, 20, 600);
    }

    [Fact]
    public void A_settings_file_that_breaks_or_cannot_be_opened_does_not_bring_hidden_entries_back()
    {
        var store = new SettingsStore(FilePath);
        var other = new SettingsStore(FilePath);
        Command(store, "off");
        other.Follow(start.AddHours(1));
        Assert.Equal((false, false), (store.Current.InfoBar, other.Current.InfoBar));
        var raised = 0;
        other.Changed += () => raised++;
        // half written, as a look in the middle of the other window's write would find it
        File.WriteAllText(FilePath, "{ \"Version\": 1, \"InfoBar\": fal");
        Stamp();
        other.Follow(start.AddHours(2));
        Assert.StartsWith("the settings could not be read (", other.Error);
        Assert.EndsWith("); they stay as they were, and a change here replaces the file", other.Error);
        Assert.Equal((false, false), OnBar(other));
        File.SetUnixFileMode(FilePath, UnixFileMode.None);
        try
        {
            Stamp();
            other.Follow(start.AddHours(3));
            Assert.StartsWith("the settings could not be opened (", other.Error);
            Assert.Contains("they stay as they were until they can be", other.Error);
            Assert.Equal((false, false), OnBar(other));
            // a command given meanwhile holds in this window and says that it is not saved
            var said = BarSwitch.Run(other, "on");
            Assert.StartsWith("info bar entries on: each shows again under its own rule. But the settings could not be opened (", said);
            Assert.EndsWith("a change made meanwhile is not saved.", said);
            Assert.True(other.Current.InfoBar);
            other.Follow(start.AddHours(4));
            Assert.True(other.Current.InfoBar);
        }
        finally
        {
            File.SetUnixFileMode(FilePath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        // mended: what the file holds is in use again
        File.WriteAllText(FilePath, SettingsFile.ToJson(new HelperSettings { InfoBar = false, RanksInBar = true }));
        Stamp();
        other.Follow(start.AddHours(5));
        Assert.Null(other.Error);
        Assert.Equal((false, false), OnBar(other));
        // broken, closed, the command, mended: one change each, and none for the looks in between
        Assert.Equal(4, raised);
    }

    [Fact]
    public void Entries_hidden_in_a_window_that_never_read_a_file_stay_hidden_when_the_file_breaks_and_the_words_say_so()
    {
        // no file yet: the first command writes it
        var store = new SettingsStore(FilePath);
        Assert.StartsWith("info bar entries off:", Command(store, ""));
        File.WriteAllText(FilePath, "{ \"Version\": 1, \"InfoBar\": fal");
        Stamp();
        store.Follow(start.AddHours(1));
        Assert.EndsWith("); they stay as they were, and a change here replaces the file", store.Error);
        Assert.Equal((false, false), OnBar(store));
        // the next command mends the file with what was in use plus what it asks for
        Assert.Equal("info bar entries on: each shows again under its own rule.", Command(store, ""));
        Assert.True(new SettingsStore(FilePath).Current.InfoBar);
    }

    [Fact]
    public void A_folder_closed_to_this_window_is_not_taken_for_a_missing_file()
    {
        var store = new SettingsStore(FilePath);
        Command(store, "off");
        store.Change(current => current with { RanksInBar = false }, "ranks off");
        var open = File.GetUnixFileMode(folder);
        File.SetUnixFileMode(folder, UnixFileMode.None);
        try
        {
            store.Follow(start.AddHours(1));
            Assert.StartsWith("the settings could not be opened (", store.Error);
            Assert.Contains("they stay as they were until they can be", store.Error);
            Assert.Equal((false, false), (store.Current.InfoBar, store.Current.RanksInBar));
            store.Follow(start.AddHours(2));
            Assert.False(store.Current.InfoBar);
        }
        finally
        {
            File.SetUnixFileMode(folder, open);
        }
        store.Follow(start.AddHours(3));
        Assert.Null(store.Error);
        Assert.Equal((false, false), (store.Current.InfoBar, store.Current.RanksInBar));
        // gone for good is the defaults again
        File.Delete(FilePath);
        store.Follow(start.AddHours(4));
        Assert.Null(store.Error);
        Assert.True(store.Current.InfoBar);
    }

    [Fact]
    public void A_flip_that_cannot_be_written_holds_and_says_so()
    {
        var store = new SettingsStore(FilePath);
        Command(store, "on");
        var open = File.GetUnixFileMode(folder);
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            var said = BarSwitch.Run(store, "");
            Assert.StartsWith("info bar entries off: nothing of XIV Helper is on the server info bar until", said);
            Assert.Contains(" But the settings could not be written (", said);
            Assert.EndsWith("the change lasts until the plugin unloads.", said);
            Assert.Equal((false, false), OnBar(store));
            store.Follow(start.AddHours(1));
            Assert.Equal((false, false), OnBar(store));
        }
        finally
        {
            File.SetUnixFileMode(folder, open);
        }
        Assert.StartsWith("info bar entries off:", BarSwitch.Run(store, "off"));
        Assert.False(new SettingsStore(FilePath).Current.InfoBar);
    }
}
