using XIVHelper.Ranks;
using XIVHelper.Setup;
using Xunit;

namespace XIVHelper.Tests;

public sealed class BarSwitchTests : IDisposable
{
    private const ulong First = 0x0040000000001111;
    private const ulong Second = 0x0040000000002222;
    private const ulong Third = 0x0040000000003333;

    private readonly string folder = Path.Combine(Path.GetTempPath(), "xivhelper-bar-" + Guid.NewGuid().ToString("N"));
    private readonly DateTime start = new(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc);
    private readonly List<string> said = new();

    public void Dispose()
    {
        if (Directory.Exists(folder))
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Directory.Delete(folder, true);
        }
    }

    private string FileOf(ulong character) => Path.Combine(folder, CharacterFile.FileName(character));

    // a game window with this character in the game
    private CharacterStore Window(ulong character)
    {
        var store = new CharacterStore(folder, said.Add);
        store.Follow(character, start);
        return store;
    }

    // which of the plugin's two entries are on the bar, for a character with a saved setup and the rankings' own switch as given
    private static (bool Setup, bool Ranks) OnBar(CharacterStore store, bool ranksInBar = true, SetupVerdict verdict = SetupVerdict.Ok)
        => (SetupWatch.OnBar(verdict, store.BarOn), BarSwitch.Ranks(store.BarOn, new HelperSettings { RanksInBar = ranksInBar }));

    [Fact]
    public void The_entries_are_on_for_a_character_until_its_switch_is_set()
    {
        var store = Window(First);
        Assert.True(store.Current.InfoBar);
        Assert.Equal((true, true), OnBar(store));
        Assert.False(File.Exists(FileOf(First)));
        Assert.Null(store.Error);
        // the shared settings no longer hold it: a file from the day they did is read without it
        var (shared, error) = SettingsFile.FromJson("{ \"Version\": 1, \"RanksInBar\": true, \"RanksBar\": \"Colours\", \"InfoBar\": false }");
        Assert.Null(error);
        Assert.True(shared!.RanksInBar);
    }

    [Fact]
    public void Off_takes_every_entry_from_the_bar_for_that_character_alone_and_is_kept()
    {
        var mine = Window(First);
        var other = Window(Second);
        BarSwitch.Press(mine);
        Assert.Equal((false, false), OnBar(mine));
        foreach (var verdict in new[] { SetupVerdict.Ok, SetupVerdict.Changed, SetupVerdict.Unknown, SetupVerdict.Checking, SetupVerdict.Hidden })
            Assert.False(OnBar(mine, verdict: verdict).Setup);
        // the other character, in the other game window, keeps its entries
        other.Follow(Second, start.AddHours(1));
        Assert.Equal((true, true), OnBar(other));
        Assert.False(File.Exists(FileOf(Second)));
        // the rankings' own switch changes nothing while the one above all is off
        Assert.False(OnBar(mine, ranksInBar: false).Ranks);
        Assert.False(OnBar(mine, ranksInBar: true).Ranks);
        // kept: the game started again, the same character logged in
        Assert.Equal((false, false), OnBar(Window(First)));
        Assert.Equal((true, true), OnBar(Window(Second)));
        BarSwitch.Press(mine);
        Assert.Equal((true, true), OnBar(mine));
        Assert.Equal((true, false), OnBar(mine, ranksInBar: false));
        Assert.False(OnBar(mine, verdict: SetupVerdict.Hidden).Setup);
        Assert.Equal((true, true), OnBar(Window(First)));
    }

    [Fact]
    public void A_change_of_character_in_one_window_brings_that_characters_own_switch()
    {
        var store = Window(First);
        var raised = 0;
        store.Changed += () => raised++;
        BarSwitch.Run(store, "off");
        Assert.Equal(1, raised);
        // logged out: nothing of the plugin shows, and there is nothing to switch
        store.Follow(0, start.AddMinutes(1));
        Assert.Equal(2, raised);
        Assert.False(store.BarOn);
        Assert.Equal((false, false), OnBar(store));
        store.Follow(Second, start.AddMinutes(2));
        Assert.Equal((true, true), OnBar(store));
        store.Follow(Second, start.AddMinutes(3));
        Assert.Equal(3, raised);
        store.Follow(First, start.AddMinutes(4));
        Assert.Equal((false, false), OnBar(store));
        Assert.Equal(4, raised);
    }

    [Fact]
    public void With_no_character_in_the_game_the_command_says_so_and_a_press_does_nothing()
    {
        var store = Window(0);
        Assert.Equal(BarSwitch.NoCharacter, BarSwitch.Run(store, ""));
        Assert.Equal(BarSwitch.NoCharacter, BarSwitch.Run(store, "off"));
        BarSwitch.Press(store);
        Assert.False(store.Change(current => current with { InfoBar = false }, "off"));
        Assert.True(store.Current.InfoBar);
        Assert.False(Directory.Exists(folder) && Directory.GetFiles(folder).Length > 0);
        Assert.Contains("Log in on one", BarSwitch.Tooltip(true, character: false));
        // the chip reads out no state it does not have
        Assert.Equal("Bar entries", BarSwitch.Chip(true, character: false));
        Assert.Equal("Bar entries", BarSwitch.Chip(false, character: false));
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
        var settings = new HelperSettings();
        var store = Window(First);
        Assert.NotNull(reader.Entry(BarSwitch.Ranks(store.BarOn, settings), settings.RanksBar, DateTime.Now));
        BarSwitch.Press(store);
        Assert.Null(reader.Entry(BarSwitch.Ranks(store.BarOn, settings), settings.RanksBar, DateTime.Now));
        BarSwitch.Press(store);
        Assert.NotNull(reader.Entry(BarSwitch.Ranks(store.BarOn, settings), settings.RanksBar, DateTime.Now));
        // and none for a window at the character list
        Assert.Null(reader.Entry(BarSwitch.Ranks(Window(0).BarOn, settings), settings.RanksBar, DateTime.Now));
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
        var store = Window(First);
        Assert.Equal(BarSwitch.Usage, BarSwitch.Run(store, words));
        Assert.True(store.Current.InfoBar);
        Assert.False(File.Exists(FileOf(First)));
        Assert.Contains("/helper bar on", BarSwitch.Usage);
    }

    [Fact]
    public void The_command_says_what_it_came_to_and_a_second_one_puts_the_entries_back()
    {
        var store = Window(First);
        Assert.StartsWith("info bar entries off for this character:", BarSwitch.Run(store, ""));
        Assert.Equal((false, false), OnBar(store));
        Assert.Equal("info bar entries on for this character: each shows again under its own rule.", BarSwitch.Run(store, ""));
        Assert.Equal((true, true), OnBar(store));
        Assert.StartsWith("info bar entries on for this character:", BarSwitch.Run(store, "on"));
        Assert.StartsWith("info bar entries off for this character:", BarSwitch.Run(store, "off"));
        Assert.StartsWith("info bar entries off for this character:", BarSwitch.Run(store, "off"));
        Assert.False(store.Current.InfoBar);
        // the words of the switch itself say which way a press goes
        Assert.Equal(("Bar entries: on", "Bar entries: off"), (BarSwitch.Chip(true), BarSwitch.Chip(false)));
        Assert.Contains("A press hides them all", BarSwitch.Tooltip(true));
        Assert.Contains("A press shows them again", BarSwitch.Tooltip(false));
        // every change is in the log, without the character's id
        Assert.Contains("character: info bar entries off", said);
        Assert.DoesNotContain(said, line => line.Contains("1111"));
    }

    [Fact]
    public void Whatever_is_pressed_or_typed_each_character_keeps_its_own_switch_through_logins_and_restarts()
    {
        var random = new Random(20261205);
        var ids = new[] { First, Second, Third };
        // two game windows; a character is in one of them at most
        var stores = new[] { Window(First), Window(Second) };
        var on = ids.ToDictionary(id => id, _ => true);
        var (offs, logins) = (0, 0);
        for (var step = 0; step < 800; step++)
        {
            var at = random.Next(2);
            var store = stores[at];
            var now = start.AddMinutes(step + 1);
            switch (random.Next(8))
            {
                case 0:
                    BarSwitch.Run(store, "");
                    if (store.Character != 0) on[store.Character] = !on[store.Character];
                    break;
                case 1:
                    BarSwitch.Run(store, "on");
                    if (store.Character != 0) on[store.Character] = true;
                    break;
                case 2:
                    BarSwitch.Run(store, "off");
                    if (store.Character != 0) on[store.Character] = false;
                    break;
                case 3:
                    BarSwitch.Press(store);
                    if (store.Character != 0) on[store.Character] = !on[store.Character];
                    break;
                case 4:
                    Assert.Equal(store.Character == 0 ? BarSwitch.NoCharacter : BarSwitch.Usage, BarSwitch.Run(store, "sideways"));
                    break;
                case 5:
                    store.Follow(0, now);
                    break;
                case 6:
                    // another character than the other window's
                    var free = ids.Where(id => id != stores[1 - at].Character).ToArray();
                    store.Follow(free[random.Next(free.Length)], now);
                    logins++;
                    break;
                default:
                    // the game window closed and opened again on the same character
                    stores[at] = store = Window(store.Character);
                    break;
            }
            foreach (var each in stores)
            {
                var wanted = each.Character != 0 && on[each.Character];
                Assert.Equal(wanted, each.BarOn);
                Assert.Equal((wanted, wanted), OnBar(each));
                if (each.Character != 0) Assert.Equal(BarSwitch.Chip(on[each.Character]), BarSwitch.Chip(each.Current.InfoBar));
            }
            offs += on.Values.Count(value => !value);
        }
        foreach (var id in ids) Assert.Equal(on[id], Window(id).BarOn);
        Assert.InRange(offs, 300, 2100);
        Assert.InRange(logins, 50, 200);
    }

    [Fact]
    public void A_file_that_cannot_be_read_at_login_is_said_and_the_next_change_replaces_it()
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(FileOf(First), "{ \"Version\": 1, \"InfoBar\": fal");
        var store = Window(First);
        Assert.StartsWith("this character's settings could not be read (", store.Error);
        Assert.EndsWith("); the defaults are in use, and a change replaces the file", store.Error);
        Assert.True(store.BarOn);
        Assert.StartsWith("info bar entries off for this character:", BarSwitch.Run(store, "off"));
        Assert.Null(store.Error);
        Assert.False(Window(First).BarOn);
        // a file of a format this build does not know is turned down the same way
        File.WriteAllText(FileOf(Second), "{ \"Version\": 2, \"InfoBar\": false }");
        Assert.Contains("it is format 2, this build reads 1", Window(Second).Error);
    }

    [Fact]
    public void A_file_that_cannot_be_opened_at_login_is_tried_again_and_hides_the_entries_once_it_opens()
    {
        var first = Window(First);
        BarSwitch.Run(first, "off");
        File.SetUnixFileMode(FileOf(First), UnixFileMode.None);
        said.Clear();
        var store = new CharacterStore(folder, said.Add);
        var raised = 0;
        store.Changed += () => raised++;
        try
        {
            store.Follow(First, start);
            Assert.StartsWith("this character's settings could not be opened (", store.Error);
            Assert.Contains("the defaults are in use until they can be", store.Error);
            Assert.True(store.BarOn);
            Assert.Equal(1, raised);
            // not before a few seconds have passed
            store.Follow(First, start.AddSeconds(CharacterStore.RetrySeconds - 1));
            store.Follow(First, start.AddSeconds(CharacterStore.RetrySeconds + 1));
            Assert.NotNull(store.Error);
            Assert.Equal(1, raised);
            // a command given meanwhile holds in this window, says that it is not saved, and leaves the file alone
            var reply = BarSwitch.Run(store, "off");
            NoId(new[] { reply, store.Error });
            Assert.StartsWith("info bar entries off for this character:", reply);
            Assert.Contains(" But this character's settings could not be opened (", reply);
            Assert.EndsWith("a change made meanwhile is not saved.", reply);
            Assert.False(store.BarOn);
            Assert.Equal(2, raised);
            BarSwitch.Run(store, "on");
            Assert.True(store.BarOn);
            store.Follow(First, start.AddSeconds(3 * CharacterStore.RetrySeconds));
            Assert.Contains("they stay as they were until they can be", store.Error);
            Assert.True(store.BarOn);
            for (var look = 4; look < 40; look++) store.Follow(First, start.AddSeconds(look * CharacterStore.RetrySeconds));
            // said when it began and when its words changed, not at every try
            Assert.Equal(2, said.Count(line => line.Contains("could not be opened") && !line.Contains("not saved, the file")));
        }
        finally
        {
            File.SetUnixFileMode(FileOf(First), UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        // once it opens, what it held all along is in use: the entries hide
        store.Follow(First, start.AddSeconds(50 * CharacterStore.RetrySeconds));
        Assert.Null(store.Error);
        Assert.False(store.BarOn);
        Assert.Equal((false, false), OnBar(store));
        // and it is not read again without cause
        var before = raised;
        store.Follow(First, start.AddHours(1));
        Assert.Equal(before, raised);
        // neither the log nor what is said in chat names the character or the file
        NoId(said);
    }

    // the file's name holds the character's id
    private static void NoId(IEnumerable<string?> lines)
    {
        foreach (var line in lines)
        {
            Assert.DoesNotContain("1111", line ?? "");
            Assert.DoesNotContain("character-", line ?? "");
            Assert.DoesNotContain("xivhelper-bar-", line ?? "");
        }
    }

    [Fact]
    public void What_the_file_system_says_is_passed_on_without_the_path()
    {
        var file = FileOf(First);
        Assert.Equal("Access to the path 'the character's file' is denied.", CharacterFile.Reason($"Access to the path '{file}.tmp' is denied.", folder, First));
        Assert.Equal("Could not find a part of the path 'the config folder/deeper'.", CharacterFile.Reason($"Could not find a part of the path '{folder}/deeper'.", folder, First));
        // a path spelled another way
        Assert.Equal("The file '/elsewhere/the character's file' is in use.", CharacterFile.Reason($"The file '/elsewhere/{CharacterFile.FileName(First)}' is in use.", folder, First));
        Assert.Equal("id (the character) busy", CharacterFile.Reason("id 0040000000001111 busy", folder, First));
        Assert.Equal("nothing to hide", CharacterFile.Reason("nothing to hide", folder, First));
    }

    [Fact]
    public void A_write_that_fails_half_way_leaves_no_draft_behind()
    {
        var store = Window(First);
        // something in the file's place that a write cannot replace
        Directory.CreateDirectory(FileOf(First));
        var reply = BarSwitch.Run(store, "off");
        Assert.Contains(" But this character's settings could not be written (", reply);
        Assert.False(store.BarOn);
        Assert.Empty(Directory.GetFiles(folder));
        NoId(said.Append(reply));
    }

    [Fact]
    public void A_flip_that_cannot_be_written_holds_and_says_so()
    {
        var store = Window(First);
        BarSwitch.Run(store, "on");
        var open = File.GetUnixFileMode(folder);
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            var reply = BarSwitch.Run(store, "");
            Assert.StartsWith("info bar entries off for this character: nothing of XIV Helper is on the server info bar until", reply);
            Assert.Contains(" But this character's settings could not be written (", reply);
            Assert.EndsWith("the change lasts until the plugin unloads or the character changes.", reply);
            Assert.Equal((false, false), OnBar(store));
            store.Follow(First, start.AddHours(1));
            Assert.Equal((false, false), OnBar(store));
            NoId(said.Append(reply).Append(store.Error));
            Assert.Contains(said, line => line.Contains("could not be written"));
        }
        finally
        {
            File.SetUnixFileMode(folder, open);
        }
        Assert.StartsWith("info bar entries off for this character:", BarSwitch.Run(store, "off"));
        Assert.Null(store.Error);
        Assert.False(Window(First).BarOn);
        // no draft is left beside the file
        Assert.Equal(new[] { FileOf(First) }, Directory.GetFiles(folder));
    }
}
