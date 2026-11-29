using XIVHelper.Field;
using Xunit;

namespace XIVHelper.Tests;

public class StanceMachineTests
{
    private const string Hold = StanceWatch.HoldCommand;
    private const string Release = StanceWatch.ReleaseCommand;
    private const string Own = "stance-hold-492.txt";
    private static readonly StanceWatch.Marker Self = new(492, 1000);
    private static readonly StanceWatch.Seen WithStance = new(StanceWatch.TankRole, 90000, true);
    private static readonly StanceWatch.Seen NoStance = new(StanceWatch.TankRole, 90000, false);
    private static readonly StanceWatch.Seen DeadWithStance = new(StanceWatch.TankRole, 0, true);

    private sealed class FakePort : IStancePort
    {
        public object? Handler = new();
        public bool Refuse;
        public bool SaveFails;
        public bool MarkerWriteFails;
        public bool? File = true;
        public readonly Dictionary<string, string?> Files = new();
        public readonly Dictionary<int, long> Running = new();
        public readonly List<string> Events = new();
        public readonly List<string> Chats = new();
        public readonly List<string> Traces = new();
        public readonly List<string?> Notes = new();

        public IEnumerable<string> Sent => Events.Where(e => e.StartsWith('/'));
        public object? RsrHandler => Handler;

        public bool Send(string command)
        {
            if (Handler == null || Refuse) return false;
            Events.Add(command);
            if (!SaveFails) File = command == Release;
            return true;
        }

        public bool? Saved() => File;

        public void WriteMarker(string line)
        {
            if (MarkerWriteFails) throw new IOException("disk full");
            Files[Own] = line;
            Events.Add("marker written");
        }

        public void DeleteMarker(string name)
        {
            if (Files.Remove(name)) Events.Add("deleted " + name);
        }

        public IReadOnlyList<(string Name, string? Line)> Markers() => Files.Select(f => (f.Key, f.Value)).ToList();
        public long? StartOf(int pid) => Running.TryGetValue(pid, out var start) ? start : null;
        public void Chat(string line) => Chats.Add(line);
        public void Trace(string line) => Traces.Add(line);
        public void Note(string? note) => Notes.Add(note);
    }

    private DateTime now = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);

    private static StanceFacts Raid(params StanceWatch.Seen[] tanks) => new(true, true, false, StanceWatch.AllianceRaidUse, StanceWatch.TankRole, 19, 556, tanks);
    private static StanceFacts Dungeon() => new(true, true, false, 3, StanceWatch.TankRole, 19, 1036, Array.Empty<StanceWatch.Seen>());
    private static StanceFacts LoggedOut() => new(false, false, false, 0, 0, 0, 0, Array.Empty<StanceWatch.Seen>());

    private static StanceMachine Machine(FakePort port, bool enabled = true) => new(port, Self, enabled, () => new DateTime(2026, 11, 29, 20, 0, 0));

    private void Step(StanceMachine machine, StanceFacts facts, double seconds = 0.5)
    {
        now = now.AddSeconds(seconds);
        machine.Tick(now, facts);
    }

    // the load-time command and the stale-note clearing are out of the way
    private StanceMachine Settled(FakePort port)
    {
        var machine = Machine(port);
        Step(machine, Dungeon());
        port.Events.Clear();
        port.Notes.Clear();
        port.Chats.Clear();
        return machine;
    }

    [Fact]
    public void A_hold_writes_its_marker_before_the_command_and_says_so_once()
    {
        var port = new FakePort();
        var machine = Settled(port);
        Step(machine, Raid(NoStance));
        Assert.Empty(port.Events);
        Step(machine, Raid(NoStance, WithStance));
        Assert.Equal(new[] { "marker written", Hold }, port.Events);
        Assert.True(machine.Holding);
        Assert.Equal("492 1000 2026-11-29 12:00:01", port.Files[Own]);
        Assert.Equal(new[] { StanceWatch.HoldLine }, port.Chats);
        for (var i = 0; i < 200; i++) Step(machine, Raid(NoStance, WithStance));
        Assert.Equal(2, port.Events.Count);
        Assert.Single(port.Chats);
    }

    [Fact]
    public void The_hold_ends_when_no_living_tank_has_a_stance_any_more()
    {
        var port = new FakePort();
        var machine = Settled(port);
        Step(machine, Raid(WithStance));
        Step(machine, Raid(DeadWithStance, NoStance));
        Assert.Equal(new[] { "marker written", Hold, Release, "deleted " + Own }, port.Events);
        Assert.False(machine.Holding);
        Assert.Equal(new[] { StanceWatch.HoldLine, StanceWatch.NoTankLine }, port.Chats);
        Assert.Contains("stance: release (NoTank), territory 556", port.Traces);
    }

    [Fact]
    public void Leaving_the_raid_logging_out_and_the_switch_release_without_a_chat_line()
    {
        foreach (var (leave, why) in new (Action<StanceMachine>, string)[]
                 {
                     (m => Step(m, Dungeon()), "LeftRaid"),
                     (m => Step(m, LoggedOut()), "LoggedOut"),
                     (m => { m.Enabled = false; Step(m, Raid(WithStance)); }, "SwitchedOff"),
                 })
        {
            var port = new FakePort();
            var machine = Settled(port);
            Step(machine, Raid(WithStance));
            leave(machine);
            Assert.Equal(new[] { "marker written", Hold, Release, "deleted " + Own }, port.Events);
            Assert.False(machine.Holding);
            Assert.Equal(new[] { StanceWatch.HoldLine }, port.Chats);
            Assert.Contains(port.Traces, t => t.StartsWith($"stance: release ({why})"));
        }
    }

    [Fact]
    public void While_RSR_is_not_loaded_nothing_is_held_and_no_marker_stays_behind()
    {
        var port = new FakePort { Handler = null };
        var machine = Machine(port);
        for (var i = 0; i < 40; i++) Step(machine, Raid(WithStance));
        Assert.Empty(port.Events);
        Assert.Empty(port.Files);
        Assert.False(machine.Holding);

        port.Handler = new object();
        for (var i = 0; i < 12; i++) Step(machine, Raid(WithStance));
        // what this window wants first, then the hold
        Assert.Equal(new[] { Release, "marker written", Hold }, port.Events);
        Assert.True(machine.Holding);
    }

    [Fact]
    public void A_hold_RSR_refuses_takes_its_marker_back_and_waits_before_the_next_try()
    {
        var port = new FakePort();
        var machine = Settled(port);
        port.Refuse = true;
        Step(machine, Raid(WithStance));
        Assert.Equal(new[] { "marker written", "deleted " + Own }, port.Events);
        Assert.False(machine.Holding);
        for (var i = 0; i < 8; i++) Step(machine, Raid(WithStance));
        Assert.Equal(2, port.Events.Count);
        port.Refuse = false;
        Step(machine, Raid(WithStance), 2);
        Assert.Equal(new[] { "marker written", "deleted " + Own, "marker written", Hold }, port.Events);
        Assert.True(machine.Holding);
    }

    [Fact]
    public void A_release_RSR_did_not_save_keeps_the_marker_tries_three_times_and_then_says_so()
    {
        var port = new FakePort();
        var machine = Settled(port);
        Step(machine, Raid(WithStance));
        port.SaveFails = true;
        Step(machine, Raid(NoStance));
        Assert.False(machine.Holding);
        Assert.True(port.Files.ContainsKey(Own));
        for (var i = 0; i < 60; i++) Step(machine, Raid(NoStance));
        Assert.Equal(3, port.Sent.Count(c => c == Release));
        Assert.True(port.Files.ContainsKey(Own));
        Assert.Equal(StanceWatch.UnsavedNote(false, new DateTime(2026, 11, 29, 20, 0, 0)), Assert.Single(port.Notes));

        // the next RSR load gets the command again, and this time the file follows
        port.SaveFails = false;
        port.Handler = new object();
        Step(machine, Raid(NoStance));
        Assert.Equal(4, port.Sent.Count(c => c == Release));
        Assert.False(port.Files.ContainsKey(Own));
        Assert.Null(port.Notes[^1]);
    }

    [Fact]
    public void Another_windows_live_hold_explains_a_file_that_still_says_off()
    {
        var port = new FakePort { File = false, SaveFails = true };
        port.Files["stance-hold-2468.txt"] = "2468 5000 2026-11-29 11:59:00";
        port.Running[2468] = 5000;
        var machine = Machine(port);
        for (var i = 0; i < 40; i++) Step(machine, Dungeon());
        Assert.Equal(new[] { Release }, port.Events);
        Assert.True(port.Files.ContainsKey("stance-hold-2468.txt"));
        Assert.DoesNotContain(port.Notes, n => n != null);
    }

    [Fact]
    public void A_failed_look_gives_the_hold_up_and_leaves_a_note()
    {
        var port = new FakePort();
        var machine = Settled(port);
        Step(machine, Raid(WithStance));
        machine.Fail(now, "boom");
        Assert.False(machine.Holding);
        Assert.Equal(new[] { "marker written", Hold, Release, "deleted " + Own }, port.Events);
        Assert.Contains("boom", Assert.Single(port.Notes));
        Step(machine, Dungeon());
        Assert.Null(port.Notes[^1]);
    }

    [Fact]
    public void Every_load_of_RSR_gets_what_this_window_wants()
    {
        var port = new FakePort();
        var machine = Machine(port);
        Step(machine, Dungeon());
        Assert.Equal(new[] { Release }, port.Events);
        Assert.Empty(port.Chats);

        port.Handler = new object();
        Step(machine, Dungeon());
        Assert.Equal(new[] { Release, Release }, port.Events);

        Step(machine, Raid(WithStance));
        port.Handler = new object();
        Step(machine, Raid(WithStance));
        Assert.Equal(new[] { Release, Release, "marker written", Hold, Hold }, port.Events);
        Assert.True(machine.Holding);
    }

    [Fact]
    public void A_second_window_that_loaded_the_held_value_switches_its_own_copy_back_on()
    {
        // window 492 holds; this is window 2468 starting up and reading "off" from the shared file
        var port = new FakePort { File = false };
        port.Files[Own] = "492 1000 2026-11-29 11:59:00";
        port.Running[492] = 1000;
        var machine = new StanceMachine(port, new StanceWatch.Marker(2468, 5000), true, () => DateTime.Now);
        Step(machine, Dungeon());
        Assert.Equal(new[] { Release }, port.Events);
        Assert.True(port.Files.ContainsKey(Own));
        Assert.Equal(new[] { StanceWatch.RecoveredLine }, port.Chats);
    }

    [Fact]
    public void A_dead_sessions_marker_is_undone_at_load_and_at_a_later_login()
    {
        var port = new FakePort { File = false };
        port.Files["stance-hold-772.txt"] = "772 300 2026-11-28 23:10:00";
        port.Files[Own] = "492 77 2026-11-27 21:00:00";
        var machine = Machine(port);
        Step(machine, Dungeon());
        Assert.Equal(Release, port.Events[0]);
        Assert.Empty(port.Files);
        Assert.Equal(new[] { StanceWatch.RecoveredLine }, port.Chats);

        port.Events.Clear();
        port.File = false;
        port.Files["stance-hold-2468.txt"] = "2468 5000 2026-11-29 12:30:00";
        for (var i = 0; i < 20; i++) Step(machine, Dungeon());
        Assert.Empty(port.Events);
        Step(machine, LoggedOut());
        Step(machine, Dungeon());
        Assert.Equal(new[] { Release, "deleted stance-hold-2468.txt" }, port.Events);
    }

    [Fact]
    public void With_the_watch_off_RSR_is_left_alone_unless_an_earlier_hold_is_still_standing()
    {
        var port = new FakePort { File = false };
        var machine = Machine(port, enabled: false);
        for (var i = 0; i < 20; i++) Step(machine, Raid(WithStance));
        Assert.Empty(port.Events);
        Assert.False(port.File);

        var left = new FakePort { File = false };
        left.Files["stance-hold-772.txt"] = "772 300 2026-11-28 23:10:00";
        machine = Machine(left, enabled: false);
        for (var i = 0; i < 20; i++) Step(machine, Raid(WithStance));
        Assert.Equal(new[] { Release, "deleted stance-hold-772.txt" }, left.Events);
        Assert.True(left.File);
    }

    [Fact]
    public void Unloading_in_mid_hold_releases_and_keeps_the_marker_unless_the_file_shows_it()
    {
        var port = new FakePort();
        var machine = Settled(port);
        Step(machine, Raid(WithStance));
        machine.Unload(556);
        Assert.Equal(new[] { "marker written", Hold, Release, "deleted " + Own }, port.Events);

        port = new FakePort();
        machine = Settled(port);
        Step(machine, Raid(WithStance));
        port.SaveFails = true;
        machine.Unload(556);
        Assert.Equal(Release, port.Events[^1]);
        Assert.True(port.Files.ContainsKey(Own));

        port = new FakePort();
        machine = Settled(port);
        Step(machine, Raid(WithStance));
        port.Handler = null;
        machine.Unload(556);
        Assert.Equal(new[] { "marker written", Hold }, port.Events);
        Assert.True(port.Files.ContainsKey(Own));

        port = new FakePort();
        machine = Settled(port);
        machine.Unload(1036);
        Assert.Empty(port.Events);
    }

    [Fact]
    public void A_marker_that_cannot_be_written_holds_nothing_and_its_note_stands_until_one_can()
    {
        var port = new FakePort();
        var machine = Settled(port);
        port.MarkerWriteFails = true;
        for (var i = 0; i < 30; i++) Step(machine, Raid(WithStance));
        Assert.Empty(port.Events);
        Assert.False(machine.Holding);
        Assert.Equal(StanceWatch.MarkerNote("disk full", new DateTime(2026, 11, 29, 20, 0, 0)), Assert.Single(port.Notes));

        port.MarkerWriteFails = false;
        for (var i = 0; i < 12; i++) Step(machine, Raid(WithStance));
        Assert.Equal(new[] { "marker written", Hold }, port.Events);
        Assert.Equal(2, port.Notes.Count);
        Assert.Null(port.Notes[^1]);
    }

    [Fact]
    public void With_the_watch_off_another_windows_live_hold_still_gets_this_windows_copy_switched_on()
    {
        var port = new FakePort { File = false };
        port.Files["stance-hold-2468.txt"] = "2468 5000 2026-11-29 11:59:00";
        port.Running[2468] = 5000;
        var machine = Machine(port, enabled: false);
        for (var i = 0; i < 20; i++) Step(machine, Dungeon());
        Assert.Equal(new[] { Release }, port.Events);
        Assert.True(port.Files.ContainsKey("stance-hold-2468.txt"));

        port.Handler = new object();
        Step(machine, Dungeon());
        Assert.Equal(new[] { Release, Release }, port.Events);
    }

    [Fact]
    public void A_failed_look_while_RSR_is_gone_is_released_once_RSR_is_back()
    {
        var port = new FakePort();
        var machine = Settled(port);
        Step(machine, Raid(WithStance));
        port.Handler = null;
        machine.Fail(now, "boom");
        Assert.True(machine.Holding);
        var blind = StanceFacts.Unknown(true, 556);
        for (var i = 0; i < 20; i++) Step(machine, blind);
        Assert.True(machine.Holding);
        Assert.True(port.Files.ContainsKey(Own));
        // the note of the failed look stands while the looks are blind
        Assert.Contains("boom", Assert.Single(port.Notes));

        port.Handler = new object();
        for (var i = 0; i < 12; i++) Step(machine, blind);
        Assert.Equal(new[] { "marker written", Hold, Hold, Release, "deleted " + Own }, port.Events);
        Assert.False(machine.Holding);
        Step(machine, Dungeon());
        Assert.Null(port.Notes[^1]);
    }

    [Fact]
    public void A_failed_look_whose_release_RSR_did_not_save_is_sent_again()
    {
        var port = new FakePort();
        var machine = Settled(port);
        Step(machine, Raid(WithStance));
        port.SaveFails = true;
        machine.Fail(now, "boom");
        Assert.False(machine.Holding);
        Assert.True(port.Files.ContainsKey(Own));
        port.SaveFails = false;
        for (var i = 0; i < 12; i++) Step(machine, Dungeon());
        Assert.Equal(2, port.Sent.Count(c => c == Release));
        Assert.False(port.Files.ContainsKey(Own));
    }

    [Fact]
    public void A_settings_file_without_a_readable_value_is_not_taken_for_a_confirmation()
    {
        var port = new FakePort();
        var machine = Settled(port);
        Step(machine, Raid(WithStance));
        port.File = null;
        port.SaveFails = true;
        for (var i = 0; i < 60; i++) Step(machine, Raid(NoStance));
        Assert.False(machine.Holding);
        Assert.Equal(3, port.Sent.Count(c => c == Release));
        Assert.True(port.Files.ContainsKey(Own));
        Assert.Equal(StanceWatch.UnsavedNote(true, new DateTime(2026, 11, 29, 20, 0, 0)), Assert.Single(port.Notes));
        Assert.Contains(port.Traces, t => t.Contains("could not be read from RSR's settings file"));
    }

    [Fact]
    public void A_release_that_falls_due_while_RSR_is_gone_goes_out_when_RSR_is_back()
    {
        var port = new FakePort();
        var machine = Settled(port);
        Step(machine, Raid(WithStance));
        port.Handler = null;
        for (var i = 0; i < 20; i++) Step(machine, Dungeon());
        Assert.True(machine.Holding);
        Assert.Equal(new[] { "marker written", Hold }, port.Events);
        port.Handler = new object();
        for (var i = 0; i < 12; i++) Step(machine, Dungeon());
        // RSR read "off" from the file and hears it once more before the release
        Assert.Equal(new[] { "marker written", Hold, Hold, Release, "deleted " + Own }, port.Events);
        Assert.False(machine.Holding);
    }

    [Fact]
    public void A_release_RSR_refuses_while_logged_out_is_tried_again_there()
    {
        var port = new FakePort();
        var machine = Settled(port);
        Step(machine, Raid(WithStance));
        port.Refuse = true;
        for (var i = 0; i < 30; i++) Step(machine, LoggedOut());
        Assert.True(machine.Holding);
        Assert.True(port.Files.ContainsKey(Own));
        port.Refuse = false;
        for (var i = 0; i < 12; i++) Step(machine, LoggedOut());
        Assert.Equal(new[] { "marker written", Hold, Release, "deleted " + Own }, port.Events);
        Assert.False(machine.Holding);
    }

    [Fact]
    public void A_marker_whose_process_id_went_to_a_later_launch_does_not_explain_a_file_that_says_off()
    {
        var port = new FakePort { File = false, SaveFails = true };
        port.Files["stance-hold-2468.txt"] = "2468 5000 2026-11-28 21:00:00";
        port.Running[2468] = 5000 + 10 * StanceWatch.StartSlackTicks;
        var machine = Machine(port);
        for (var i = 0; i < 60; i++) Step(machine, Dungeon());
        Assert.Equal(new[] { Release, Release, Release }, port.Events);
        Assert.True(port.Files.ContainsKey("stance-hold-2468.txt"));
        Assert.Contains(port.Notes, n => n == StanceWatch.UnsavedNote(false, new DateTime(2026, 11, 29, 20, 0, 0)));
    }

    [Fact]
    public void A_hold_refused_while_a_release_is_still_unconfirmed_keeps_the_marker()
    {
        var port = new FakePort();
        var machine = Settled(port);
        Step(machine, Raid(WithStance));
        port.SaveFails = true;
        for (var i = 0; i < 60; i++) Step(machine, Raid(NoStance));
        Assert.True(port.Files.ContainsKey(Own));
        port.Refuse = true;
        for (var i = 0; i < 30; i++) Step(machine, Raid(WithStance));
        Assert.False(machine.Holding);
        Assert.True(port.Files.ContainsKey(Own));

        // holding again settles it: off is what the file should say now
        port.Refuse = false;
        port.SaveFails = false;
        for (var i = 0; i < 12; i++) Step(machine, Raid(WithStance));
        Assert.True(machine.Holding);
        Assert.Null(port.Notes[^1]);
    }

    [Fact]
    public void An_RSR_load_in_mid_hold_also_clears_a_dead_sessions_marker()
    {
        var port = new FakePort();
        var machine = Settled(port);
        Step(machine, Raid(WithStance));
        port.Files["stance-hold-772.txt"] = "772 300 2026-11-28 23:10:00";
        port.Handler = new object();
        Step(machine, Raid(WithStance));
        Assert.Equal(new[] { "marker written", Hold, Hold, "deleted stance-hold-772.txt" }, port.Events);
        Assert.True(machine.Holding);
        Assert.True(port.Files.ContainsKey(Own));
    }

    [Fact]
    public void A_marker_note_goes_when_there_is_nothing_left_to_hold()
    {
        var port = new FakePort();
        var machine = Settled(port);
        port.MarkerWriteFails = true;
        Step(machine, Raid(WithStance));
        Assert.NotNull(Assert.Single(port.Notes));
        Step(machine, Dungeon());
        Assert.Equal(2, port.Notes.Count);
        Assert.Null(port.Notes[^1]);
    }

    [Fact]
    public void A_marker_left_with_the_file_already_on_is_cleared_without_a_chat_line()
    {
        var port = new FakePort { File = true };
        port.Files["stance-hold-772.txt"] = "772 300 2026-11-28 23:10:00";
        var machine = Machine(port);
        Step(machine, Dungeon());
        Assert.Equal(new[] { Release, "deleted stance-hold-772.txt" }, port.Events);
        Assert.Empty(port.Chats);
    }

    [Fact]
    public void Between_zones_the_last_decision_stands()
    {
        var port = new FakePort();
        var machine = Settled(port);
        Step(machine, Raid(WithStance));
        var loading = new StanceFacts(true, false, false, 0, 0, 0, 556, Array.Empty<StanceWatch.Seen>());
        for (var i = 0; i < 20; i++) Step(machine, loading);
        Assert.True(machine.Holding);
        Assert.Equal(new[] { "marker written", Hold }, port.Events);
    }
}
