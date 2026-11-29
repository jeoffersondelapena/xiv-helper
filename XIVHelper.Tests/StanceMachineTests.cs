using XIVHelper.Field;
using Xunit;

namespace XIVHelper.Tests;

public class StanceMachineTests
{
    private const uint Paladin = 19;
    private const uint IronWill = 28;
    private const string Off = "/rotation ToggleActions Iron Will false";
    private const string On = "/rotation ToggleActions Iron Will true";
    private const string Own = "stance-hold-492-19.txt";
    private static readonly StanceWatch.Marker Self = new(492, 1000);
    private static readonly StanceWatch.Seen WithStance = new(StanceWatch.TankRole, 90000, true);
    private static readonly StanceWatch.Seen NoStance = new(StanceWatch.TankRole, 90000, false);
    private static readonly StanceWatch.Seen DeadWithStance = new(StanceWatch.TankRole, 0, true);
    private static readonly DateTime Clock = new(2026, 11, 29, 20, 0, 0);

    /// <summary>RSR as the machine meets it: a command handler and one switch per action of the loaded rotation.</summary>
    private sealed class FakeRsr : IStancePort
    {
        private static readonly Dictionary<string, uint> Ids = new() { ["Iron Will"] = 28, ["Defiance"] = 48, ["Grit"] = 3629, ["Royal Guard"] = 16142 };

        public object? Handler = new();
        public bool Refuse;             // no handler takes the command
        public bool Deaf;               // the command is taken and changes nothing
        public bool Readable = true;    // false: RSR's list cannot be read
        public bool MarkerWriteFails;
        public bool Nameless;
        public bool Stubborn;           // the intercept switch cannot be set
        public readonly Dictionary<uint, bool> Switches = new() { [28] = true };
        public readonly Dictionary<uint, bool> Queue = new() { [28] = true, [32065] = true };
        public readonly Dictionary<string, string?> Files = new();
        public readonly Dictionary<int, long> Running = new();
        public readonly List<string> Events = new();
        public readonly List<string> Chats = new();
        public readonly List<string> Traces = new();
        public readonly List<string?> Notes = new();
        public int Reads;
        public int Listings;

        /// <summary>Everything done except the one-time queue switches.</summary>
        public string[] Acts => Events.Where(e => !e.StartsWith("queue ")).ToArray();

        public object? RsrHandler => Handler;

        public bool Send(string command)
        {
            if (Handler == null || Refuse) return false;
            Events.Add(command);
            var parts = command.Split(' ');
            if (parts[1] == "ToggleActions" && !Deaf)
            {
                // RSR compares the name without regard to case
                var name = string.Join(' ', parts[2..^1]);
                var id = Ids.FirstOrDefault(n => n.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;
                if (id != 0 && Switches.ContainsKey(id)) Switches[id] = bool.Parse(parts[^1]);
            }
            return true;
        }

        public StanceSwitch Switch(uint action)
        {
            Reads++;
            // an unloaded RSR has no list to read
            if (!Readable || Handler == null) return StanceSwitch.Unknown;
            return Switches.TryGetValue(action, out var on) ? on ? StanceSwitch.On : StanceSwitch.Off : StanceSwitch.Absent;
        }

        public bool NoQueueSwitch;      // RSR's actions no longer have the property

        public StanceSwitch Queued(uint action)
        {
            if (!Readable || Handler == null || NoQueueSwitch) return StanceSwitch.Unknown;
            return Queue.TryGetValue(action, out var on) ? on ? StanceSwitch.On : StanceSwitch.Off : StanceSwitch.Absent;
        }

        public void SetQueued(uint action, bool on)
        {
            if (Stubborn || !Queue.ContainsKey(action)) return;
            Queue[action] = on;
            Events.Add($"queue {action} {(on ? "on" : "off")}");
        }

        public string? ActionName(uint action) => Nameless ? null : Ids.FirstOrDefault(n => n.Value == action).Key;

        public void WriteMarker(string name, string line)
        {
            if (MarkerWriteFails) throw new IOException("disk full");
            Files[name] = line;
            Events.Add("marker " + name);
        }

        public void DeleteMarker(string name)
        {
            if (Files.Remove(name)) Events.Add("deleted " + name);
        }

        public IReadOnlyList<(string Name, string? Line)> Markers()
        {
            Listings++;
            return Files.Select(f => (f.Key, f.Value)).ToList();
        }

        public long? StartOf(int pid) => Running.TryGetValue(pid, out var start) ? start : null;
        public void Chat(string line) => Chats.Add(line);
        public void Trace(string line) => Traces.Add(line);
        public void Note(string? note) => Notes.Add(note);
    }

    private DateTime now = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);

    private static StanceFacts Raid(params StanceWatch.Seen[] tanks)
        => new(true, true, false, false, StanceWatch.AllianceRaidUse, StanceWatch.TankRole, Paladin, 966, tanks);

    private static StanceFacts Dungeon(uint job = Paladin, byte role = StanceWatch.TankRole)
        => new(true, true, false, false, 3, role, job, 1036, Array.Empty<StanceWatch.Seen>());

    private static StanceFacts LoggedOut() => new(false, false, false, false, 0, 0, 0, 0, Array.Empty<StanceWatch.Seen>());

    private static StanceMachine Machine(FakeRsr rsr, bool enabled = true) => new(rsr, Self, enabled, () => Clock);

    private void Step(StanceMachine machine, StanceFacts facts, double seconds = 0.5)
    {
        now = now.AddSeconds(seconds);
        machine.Tick(now, facts);
    }

    // past the first look after load, with the stale-note clearing out of the way
    private StanceMachine Settled(FakeRsr rsr, bool enabled = true)
    {
        var machine = Machine(rsr, enabled);
        Step(machine, Dungeon());
        rsr.Events.Clear();
        rsr.Notes.Clear();
        rsr.Chats.Clear();
        rsr.Reads = 0;
        rsr.Listings = 0;
        return machine;
    }

    [Fact]
    public void A_hold_writes_its_marker_before_the_command_and_says_so_once()
    {
        var rsr = new FakeRsr();
        var machine = Settled(rsr);
        Step(machine, Raid(NoStance));
        Assert.Empty(rsr.Events);
        Step(machine, Raid(NoStance, WithStance));
        Assert.Equal(new[] { "marker " + Own, Off }, rsr.Events);
        Assert.True(machine.Holding);
        Assert.False(rsr.Switches[IronWill]);
        Assert.Equal("492 1000 2026-11-29 12:00:01 19 28", rsr.Files[Own]);
        Assert.Equal(new[] { StanceWatch.HoldLine }, rsr.Chats);
        for (var i = 0; i < 200; i++) Step(machine, Raid(NoStance, WithStance));
        Assert.Equal(2, rsr.Events.Count);
        Assert.Single(rsr.Chats);
        Assert.Equal(0, rsr.Listings);
    }

    [Fact]
    public void The_hold_ends_when_no_living_tank_has_a_stance_any_more()
    {
        var rsr = new FakeRsr();
        var machine = Settled(rsr);
        Step(machine, Raid(WithStance));
        Step(machine, Raid(DeadWithStance, NoStance));
        Assert.Equal(new[] { "marker " + Own, Off, On, "deleted " + Own }, rsr.Events);
        Assert.False(machine.Holding);
        Assert.True(rsr.Switches[IronWill]);
        Assert.Equal(new[] { StanceWatch.HoldLine, StanceWatch.NoTankLine }, rsr.Chats);
        Assert.Contains("stance: release (NoTank), territory 966, action 28 on in RSR", rsr.Traces);
    }

    [Fact]
    public void Leaving_the_raid_and_the_switch_release_without_a_chat_line()
    {
        foreach (var (leave, why) in new (Action<StanceMachine>, string)[]
                 {
                     (m => Step(m, Dungeon()), "LeftRaid"),
                     (m => { m.Enabled = false; Step(m, Raid(WithStance)); }, "SwitchedOff"),
                 })
        {
            var rsr = new FakeRsr();
            var machine = Settled(rsr);
            Step(machine, Raid(WithStance));
            leave(machine);
            Assert.Equal(new[] { "marker " + Own, Off, On, "deleted " + Own }, rsr.Events);
            Assert.False(machine.Holding);
            Assert.Equal(new[] { StanceWatch.HoldLine }, rsr.Chats);
            Assert.Contains(rsr.Traces, t => t.StartsWith($"stance: release ({why})"));
        }
    }

    [Fact]
    public void An_area_change_inside_the_raid_leaves_the_hold_alone()
    {
        var rsr = new FakeRsr();
        var machine = Settled(rsr);
        Step(machine, Raid(WithStance));
        // the object table is empty for a few seconds while the player stays
        var between = Raid() with { Between = true };
        for (var i = 0; i < 12; i++) Step(machine, between);
        var loading = new StanceFacts(true, false, false, false, 0, 0, 0, 966, Array.Empty<StanceWatch.Seen>());
        for (var i = 0; i < 12; i++) Step(machine, loading);
        Assert.True(machine.Holding);
        Assert.Equal(new[] { "marker " + Own, Off }, rsr.Events);
        Assert.Single(rsr.Chats);
        Step(machine, Raid(WithStance));
        Assert.Equal(2, rsr.Events.Count);
    }

    [Fact]
    public void Logging_out_in_mid_hold_leaves_the_marker_and_the_next_login_on_that_job_switches_it_back_on()
    {
        var rsr = new FakeRsr();
        var machine = Settled(rsr);
        Step(machine, Raid(WithStance));
        Step(machine, LoggedOut());
        Assert.False(machine.Holding);
        Assert.Equal(new[] { "marker " + Own, Off }, rsr.Events);

        // another job first: its rotation does not hold Iron Will
        rsr.Switches.Remove(IronWill);
        rsr.Switches[48] = true;
        for (var i = 0; i < 6; i++) Step(machine, Dungeon(21));
        Assert.Equal(2, rsr.Events.Count);
        Assert.True(rsr.Files.ContainsKey(Own));

        rsr.Switches.Remove(48);
        rsr.Switches[IronWill] = false;
        Step(machine, Dungeon());
        Assert.Equal(new[] { "marker " + Own, Off, On, "deleted " + Own }, rsr.Events);
        Assert.Equal(StanceWatch.RecoveredLine, rsr.Chats[^1]);
    }

    [Fact]
    public void While_RSR_is_not_loaded_nothing_is_held_and_no_marker_stays_behind()
    {
        var rsr = new FakeRsr { Handler = null };
        var machine = Machine(rsr);
        for (var i = 0; i < 40; i++) Step(machine, Raid(WithStance));
        Assert.DoesNotContain(rsr.Events, e => e.StartsWith('/'));
        Assert.Empty(rsr.Files);
        Assert.False(machine.Holding);

        rsr.Handler = new object();
        for (var i = 0; i < 12; i++) Step(machine, Raid(WithStance));
        Assert.Equal(new[] { "marker " + Own, Off }, rsr.Events.TakeLast(2));
        Assert.True(machine.Holding);
    }

    [Fact]
    public void A_hold_RSR_refuses_takes_its_marker_back_and_waits_before_the_next_try()
    {
        var rsr = new FakeRsr();
        var machine = Settled(rsr);
        rsr.Refuse = true;
        Step(machine, Raid(WithStance));
        Assert.Equal(new[] { "marker " + Own, "deleted " + Own }, rsr.Events);
        Assert.False(machine.Holding);
        for (var i = 0; i < 8; i++) Step(machine, Raid(WithStance));
        Assert.Equal(2, rsr.Events.Count);
        rsr.Refuse = false;
        Step(machine, Raid(WithStance), 2);
        Assert.Equal(new[] { "marker " + Own, "deleted " + Own, "marker " + Own, Off }, rsr.Events);
        Assert.True(machine.Holding);
    }

    [Fact]
    public void A_hold_RSR_takes_and_does_not_follow_is_tried_three_times_and_then_noted()
    {
        var rsr = new FakeRsr { Deaf = true };
        var machine = Settled(rsr);
        for (var i = 0; i < 60; i++) Step(machine, Raid(WithStance));
        Assert.False(machine.Holding);
        Assert.Empty(rsr.Files);
        Assert.Empty(rsr.Chats);
        Assert.True(rsr.Events.Count(e => e == Off) >= 3);
        Assert.Equal(StanceWatch.DeafNote(false, IronWill, Clock), Assert.Single(rsr.Notes));

        rsr.Deaf = false;
        for (var i = 0; i < 12; i++) Step(machine, Raid(WithStance));
        Assert.True(machine.Holding);
        Assert.Null(rsr.Notes[^1]);
    }

    [Fact]
    public void A_release_RSR_does_not_follow_keeps_the_marker_and_says_the_stance_stays_off()
    {
        var rsr = new FakeRsr();
        var machine = Settled(rsr);
        Step(machine, Raid(WithStance));
        rsr.Deaf = true;
        for (var i = 0; i < 60; i++) Step(machine, Raid(NoStance));
        Assert.True(machine.Holding);
        Assert.True(rsr.Files.ContainsKey(Own));
        Assert.Equal(StanceWatch.DeafNote(true, IronWill, Clock), Assert.Single(rsr.Notes));

        rsr.Deaf = false;
        for (var i = 0; i < 12; i++) Step(machine, Raid(NoStance));
        Assert.False(machine.Holding);
        Assert.True(rsr.Switches[IronWill]);
        Assert.False(rsr.Files.ContainsKey(Own));
        Assert.Null(rsr.Notes[^1]);
    }

    [Fact]
    public void RSR_reloading_in_mid_hold_gets_the_hold_again_without_a_second_chat_line()
    {
        var rsr = new FakeRsr();
        var machine = Settled(rsr);
        Step(machine, Raid(WithStance));
        // the new RSR read its settings file, where the switch is on
        rsr.Handler = new object();
        rsr.Switches[IronWill] = true;
        Step(machine, Raid(WithStance));
        Assert.Equal(new[] { "marker " + Own, Off, "marker " + Own, Off }, rsr.Events);
        Assert.True(machine.Holding);
        Assert.False(rsr.Switches[IronWill]);
        Assert.Single(rsr.Chats);
    }

    [Fact]
    public void A_switch_turned_on_behind_the_hold_is_turned_off_again()
    {
        var rsr = new FakeRsr();
        var machine = Settled(rsr);
        Step(machine, Raid(WithStance));
        rsr.Switches[IronWill] = true;
        Step(machine, Raid(WithStance));
        Assert.False(rsr.Switches[IronWill]);
        Assert.True(machine.Holding);
    }

    [Fact]
    public void A_switch_already_off_when_a_hold_is_due_is_taken_over_with_its_marker()
    {
        var rsr = new FakeRsr();
        rsr.Switches[IronWill] = false;
        var machine = Machine(rsr);
        Step(machine, Raid(WithStance));
        Assert.Equal(new[] { "marker " + Own }, rsr.Acts);
        Assert.True(machine.Holding);
        Assert.Equal(new[] { StanceWatch.HoldLine }, rsr.Chats);
        Step(machine, Raid(NoStance));
        Assert.Equal(new[] { "marker " + Own, On, "deleted " + Own }, rsr.Acts);
    }

    [Fact]
    public void A_switch_found_off_outside_a_hold_goes_back_on_with_the_watch_on_and_stays_with_it_off()
    {
        var rsr = new FakeRsr();
        rsr.Switches[IronWill] = false;
        var machine = Machine(rsr);
        Step(machine, Dungeon());
        Assert.Equal(new[] { On }, rsr.Acts);
        Assert.Equal(new[] { StanceWatch.RecoveredLine }, rsr.Chats);

        var own = new FakeRsr();
        own.Switches[IronWill] = false;
        machine = Machine(own, enabled: false);
        for (var i = 0; i < 20; i++) Step(machine, Raid(WithStance));
        Assert.Empty(own.Events);
        Assert.False(own.Switches[IronWill]);
        Assert.Empty(own.Chats);
    }

    [Fact]
    public void A_dead_sessions_marker_is_undone_on_its_job_also_with_the_watch_off()
    {
        var rsr = new FakeRsr();
        rsr.Switches[IronWill] = false;
        rsr.Files["stance-hold-772-19.txt"] = "772 300 2026-11-28 23:10:00 19 28";
        rsr.Files["stance-hold-772-21.txt"] = "772 300 2026-11-28 23:20:00 21 48";
        var machine = Machine(rsr, enabled: false);
        Step(machine, Dungeon());
        Assert.Equal(new[] { On, "deleted stance-hold-772-19.txt" }, rsr.Events);
        Assert.True(rsr.Switches[IronWill]);
        // the other job's marker waits for that job
        Assert.True(rsr.Files.ContainsKey("stance-hold-772-21.txt"));

        rsr.Switches.Remove(IronWill);
        rsr.Switches[48] = false;
        Step(machine, Dungeon(21));
        Assert.Equal("/rotation ToggleActions Defiance true", rsr.Events[^2]);
        Assert.Empty(rsr.Files);
    }

    [Fact]
    public void Another_windows_live_marker_is_left_alone()
    {
        var rsr = new FakeRsr();
        rsr.Files["stance-hold-2468-19.txt"] = "2468 5000 2026-11-29 11:59:00 19 28";
        rsr.Running[2468] = 5000;
        var machine = Machine(rsr);
        for (var i = 0; i < 20; i++) Step(machine, Dungeon());
        Assert.Empty(rsr.Acts);
        Assert.True(rsr.Files.ContainsKey("stance-hold-2468-19.txt"));

        // its process id on a later launch is not that window any more
        rsr.Running[2468] = 5000 + 10 * StanceWatch.StartSlackTicks;
        rsr.Switches[IronWill] = false;
        Step(machine, LoggedOut());
        Step(machine, Dungeon());
        Assert.Equal(new[] { On, "deleted stance-hold-2468-19.txt" }, rsr.Acts);
    }

    [Fact]
    public void A_marker_of_the_first_build_gets_its_own_setting_put_back()
    {
        var rsr = new FakeRsr();
        rsr.Files["stance-hold-772.txt"] = "772 300 2026-11-29 13:40:00";
        var machine = Machine(rsr);
        Step(machine, Dungeon(24, 4));
        Assert.Equal(new[] { StanceWatch.LegacyReleaseCommand, "deleted stance-hold-772.txt" }, rsr.Events);
        for (var i = 0; i < 20; i++) Step(machine, Dungeon(24, 4));
        Assert.Equal(2, rsr.Events.Count);
    }

    [Fact]
    public void Outside_a_raid_RSR_and_the_files_are_looked_at_once_per_load_login_or_job_change()
    {
        var rsr = new FakeRsr();
        var machine = Settled(rsr);
        for (var i = 0; i < 100; i++) Step(machine, Dungeon());
        Assert.Equal(0, rsr.Reads);
        Assert.Equal(0, rsr.Listings);

        Step(machine, Dungeon(24, 4));
        Step(machine, Dungeon());
        Assert.Equal(1, rsr.Reads);
        rsr.Handler = new object();
        Step(machine, Dungeon());
        Assert.Equal(2, rsr.Reads);
        Step(machine, LoggedOut());
        Step(machine, Dungeon());
        Assert.Equal(3, rsr.Reads);
        Assert.Empty(rsr.Events);
    }

    [Fact]
    public void A_job_whose_rotation_RSR_has_not_loaded_yet_is_looked_at_again()
    {
        var rsr = new FakeRsr();
        rsr.Switches.Clear();
        var machine = Machine(rsr);
        for (var i = 0; i < 5; i++) Step(machine, Dungeon());
        Assert.Empty(rsr.Acts);
        rsr.Switches[IronWill] = false;
        Step(machine, Dungeon());
        Assert.Equal(new[] { On }, rsr.Acts);
    }

    [Fact]
    public void When_RSRs_list_cannot_be_read_the_hold_runs_on_bookkeeping_and_a_note_says_so()
    {
        var rsr = new FakeRsr { Readable = false };
        var machine = Machine(rsr);
        Step(machine, Dungeon());
        // an unseen leftover is switched on once
        Assert.Equal(new[] { On }, rsr.Events);
        Assert.Equal(StanceWatch.BlindNote(Clock), rsr.Notes[^1]);
        rsr.Events.Clear();

        Step(machine, Raid(WithStance));
        Assert.Equal(new[] { "marker " + Own, Off }, rsr.Events);
        Assert.True(machine.Holding);
        for (var i = 0; i < 20; i++) Step(machine, Raid(WithStance));
        Assert.Equal(2, rsr.Events.Count);

        rsr.Handler = new object();
        Step(machine, Raid(WithStance));
        Assert.Equal(new[] { "marker " + Own, Off, "marker " + Own, Off }, rsr.Events);

        Step(machine, Raid(NoStance));
        Assert.Equal(new[] { On, "deleted " + Own }, rsr.Events.TakeLast(2));
        Assert.False(machine.Holding);
        Assert.Equal(new[] { StanceWatch.HoldLine, StanceWatch.NoTankLine }, rsr.Chats);

        // readable again: the note goes, and the queue switches that could not be seen are dealt with
        rsr.Readable = true;
        Step(machine, Raid(NoStance));
        Assert.Null(rsr.Notes[^1]);
        Assert.False(rsr.Queue[32065]);
    }

    [Fact]
    public void A_failed_look_gives_the_hold_up_and_leaves_a_note()
    {
        var rsr = new FakeRsr();
        var machine = Settled(rsr);
        Step(machine, Raid(WithStance));
        machine.Fail(now, 966, "boom");
        Assert.False(machine.Holding);
        Assert.Equal(new[] { "marker " + Own, Off, On, "deleted " + Own }, rsr.Events);
        Assert.Contains("boom", Assert.Single(rsr.Notes));
        var blind = StanceFacts.Unknown(true, 966);
        for (var i = 0; i < 10; i++) Step(machine, blind);
        Assert.Single(rsr.Notes);
        Step(machine, Dungeon());
        Assert.Null(rsr.Notes[^1]);
    }

    [Fact]
    public void A_failed_look_while_RSR_is_gone_is_released_once_RSR_is_back()
    {
        var rsr = new FakeRsr();
        var machine = Settled(rsr);
        Step(machine, Raid(WithStance));
        rsr.Handler = null;
        machine.Fail(now, 966, "boom");
        Assert.True(machine.Holding);
        var blind = StanceFacts.Unknown(true, 966);
        for (var i = 0; i < 20; i++) Step(machine, blind);
        Assert.True(machine.Holding);
        Assert.True(rsr.Files.ContainsKey(Own));

        rsr.Handler = new object();
        for (var i = 0; i < 12; i++) Step(machine, blind);
        Assert.Equal(new[] { "marker " + Own, Off, On, "deleted " + Own }, rsr.Events);
        Assert.False(machine.Holding);
    }

    [Fact]
    public void Unloading_in_mid_hold_releases_and_keeps_the_marker_unless_RSR_shows_the_switch_on()
    {
        var rsr = new FakeRsr();
        var machine = Settled(rsr);
        Step(machine, Raid(WithStance));
        machine.Unload(now, 966);
        Assert.Equal(new[] { "marker " + Own, Off, On, "deleted " + Own }, rsr.Events);

        rsr = new FakeRsr();
        machine = Settled(rsr);
        Step(machine, Raid(WithStance));
        rsr.Deaf = true;
        machine.Unload(now, 966);
        Assert.Equal(On, rsr.Events[^1]);
        Assert.True(rsr.Files.ContainsKey(Own));

        rsr = new FakeRsr();
        machine = Settled(rsr);
        Step(machine, Raid(WithStance));
        rsr.Handler = null;
        machine.Unload(now, 966);
        Assert.Equal(new[] { "marker " + Own, Off }, rsr.Events);
        Assert.True(rsr.Files.ContainsKey(Own));

        rsr = new FakeRsr();
        machine = Settled(rsr);
        machine.Unload(now, 1036);
        Assert.Empty(rsr.Events);
    }

    [Fact]
    public void The_next_instance_in_the_same_process_undoes_a_hold_the_last_one_left()
    {
        var rsr = new FakeRsr();
        var machine = Settled(rsr);
        Step(machine, Raid(WithStance));
        rsr.Deaf = true;
        machine.Unload(now, 966);
        rsr.Deaf = false;
        rsr.Events.Clear();

        var next = Machine(rsr);
        Step(next, Dungeon());
        Assert.Equal(new[] { On, "deleted " + Own }, rsr.Events);
        Assert.True(rsr.Switches[IronWill]);
    }

    [Fact]
    public void A_marker_that_cannot_be_written_holds_nothing_and_its_note_stands_until_one_can()
    {
        var rsr = new FakeRsr();
        var machine = Settled(rsr);
        rsr.MarkerWriteFails = true;
        for (var i = 0; i < 30; i++) Step(machine, Raid(WithStance));
        Assert.Empty(rsr.Events);
        Assert.False(machine.Holding);
        Assert.Equal(StanceWatch.MarkerNote("disk full", Clock), Assert.Single(rsr.Notes));

        rsr.MarkerWriteFails = false;
        for (var i = 0; i < 12; i++) Step(machine, Raid(WithStance));
        Assert.Equal(new[] { "marker " + Own, Off }, rsr.Events);
        Assert.Equal(2, rsr.Notes.Count);
        Assert.Null(rsr.Notes[^1]);
    }

    [Fact]
    public void A_marker_note_goes_when_there_is_nothing_left_to_hold()
    {
        var rsr = new FakeRsr();
        var machine = Settled(rsr);
        rsr.MarkerWriteFails = true;
        Step(machine, Raid(WithStance));
        Assert.NotNull(Assert.Single(rsr.Notes));
        Step(machine, Dungeon());
        Assert.Equal(2, rsr.Notes.Count);
        Assert.Null(rsr.Notes[^1]);
    }

    [Fact]
    public void An_action_the_game_has_no_name_for_is_not_held_and_is_noted()
    {
        var rsr = new FakeRsr { Nameless = true };
        var machine = Settled(rsr);
        for (var i = 0; i < 60; i++) Step(machine, Raid(WithStance));
        Assert.Empty(rsr.Events);
        Assert.False(machine.Holding);
        Assert.Equal(StanceWatch.DeafNote(false, IronWill, Clock), Assert.Single(rsr.Notes));
    }

    [Fact]
    public void Nothing_is_done_in_PvP_on_another_role_or_on_a_tank_job_without_a_known_stance_action()
    {
        var rsr = new FakeRsr();
        var machine = Machine(rsr);
        var pvp = Raid(WithStance) with { Pvp = true };
        var healer = Raid(WithStance) with { OwnRole = 4, OwnJob = 24 };
        var newTank = Raid(WithStance) with { OwnJob = 99 };
        // RSR's list holds no PvE action in PvP, so it is not read there at all
        for (var i = 0; i < 10; i++) Step(machine, pvp);
        Assert.Equal(0, rsr.Reads);
        foreach (var facts in new[] { healer, newTank })
            for (var i = 0; i < 10; i++) Step(machine, facts);
        Assert.Empty(rsr.Events);
        Assert.False(machine.Holding);
    }

    [Fact]
    public void RSR_is_told_once_not_to_queue_presses_of_the_stance_button()
    {
        var rsr = new FakeRsr();
        var machine = Machine(rsr);
        Step(machine, Dungeon());
        Assert.Equal(new[] { "queue 28 off", "queue 32065 off" }, rsr.Events);
        Assert.Contains("stance: RSR no longer queues presses of action 32065", rsr.Traces);
        for (var i = 0; i < 20; i++) Step(machine, Raid(NoStance));
        Assert.Equal(2, rsr.Events.Count);

        // a reloaded RSR that read "queue it" from its file is told again
        rsr.Queue[32065] = true;
        rsr.Handler = new object();
        Step(machine, Raid(NoStance));
        Assert.Equal("queue 32065 off", rsr.Events[^1]);
        Assert.Equal(3, rsr.Events.Count);
    }

    [Fact]
    public void The_queue_switch_is_left_alone_with_the_watch_off_and_a_failure_is_said_once()
    {
        var off = new FakeRsr();
        var machine = Machine(off, enabled: false);
        for (var i = 0; i < 10; i++) Step(machine, Dungeon());
        Assert.Empty(off.Events);
        Assert.True(off.Queue[32065]);
        Assert.Equal(1, off.Reads);

        var stubborn = new FakeRsr { Stubborn = true };
        machine = Machine(stubborn);
        for (var i = 0; i < 10; i++) Step(machine, Dungeon());
        Assert.Equal(1, stubborn.Traces.Count(t => t.StartsWith("stance: RSR still queues presses of action 32065")));
        // a reloaded RSR is tried and reported afresh
        stubborn.Handler = new object();
        for (var i = 0; i < 10; i++) Step(machine, Dungeon());
        Assert.Equal(2, stubborn.Traces.Count(t => t.StartsWith("stance: RSR still queues presses of action 32065")));
    }

    [Fact]
    public void Switching_the_watch_on_in_mid_session_takes_the_look_a_load_would_have()
    {
        var rsr = new FakeRsr();
        rsr.Switches[IronWill] = false;
        var machine = Machine(rsr, enabled: false);
        for (var i = 0; i < 10; i++) Step(machine, Dungeon());
        Assert.Empty(rsr.Events);

        machine.Enabled = true;
        Step(machine, Dungeon());
        Assert.Equal(new[] { "queue 28 off", "queue 32065 off", On }, rsr.Events);
        machine.Enabled = true;
        for (var i = 0; i < 10; i++) Step(machine, Dungeon());
        Assert.Equal(3, rsr.Events.Count);

        // off and on again later in the session: a switch that went off meanwhile is found
        machine.Enabled = false;
        Step(machine, Dungeon());
        rsr.Switches[IronWill] = false;
        for (var i = 0; i < 10; i++) Step(machine, Dungeon());
        Assert.Equal(3, rsr.Events.Count);
        machine.Enabled = true;
        Step(machine, Dungeon());
        Assert.Equal(On, rsr.Events[^1]);
        Assert.Equal(4, rsr.Events.Count);
    }

    [Fact]
    public void A_queue_switch_that_cannot_be_set_or_no_longer_exists_leaves_a_note_until_it_can()
    {
        foreach (var broken in new Action<FakeRsr, bool>[] { (r, on) => r.Stubborn = on, (r, on) => r.NoQueueSwitch = on })
        {
            var rsr = new FakeRsr();
            broken(rsr, true);
            var machine = Machine(rsr);
            Step(machine, Dungeon());
            Assert.Equal(StanceWatch.QueueNote(IronWill, Clock), rsr.Notes[^1]);
            for (var i = 0; i < 10; i++) Step(machine, Dungeon());
            Assert.Equal(1, rsr.Notes.Count(n => n != null));

            broken(rsr, false);
            rsr.Handler = new object();
            Step(machine, Dungeon());
            Assert.Null(rsr.Notes[^1]);
            Assert.False(rsr.Queue[32065]);
        }
    }

    [Fact]
    public void Without_RSR_nothing_is_read_listed_or_noted()
    {
        var rsr = new FakeRsr { Handler = null };
        var machine = Machine(rsr);
        for (var i = 0; i < 40; i++) Step(machine, Dungeon());
        Assert.Equal(0, rsr.Reads);
        Assert.True(rsr.Listings <= 1);
        Assert.DoesNotContain(rsr.Notes, n => n != null);
        Assert.Empty(rsr.Events);
    }

    [Fact]
    public void A_dead_sessions_marker_for_the_same_job_is_not_read_again_on_every_look_of_a_hold()
    {
        var rsr = new FakeRsr();
        rsr.Files["stance-hold-772-19.txt"] = "772 300 2026-11-28 23:10:00 19 28";
        var machine = Machine(rsr);
        Step(machine, Raid(WithStance));
        Assert.True(machine.Holding);
        var listings = rsr.Listings;
        for (var i = 0; i < 100; i++) Step(machine, Raid(WithStance));
        Assert.Equal(listings, rsr.Listings);
        Step(machine, Raid(NoStance));
        Assert.Empty(rsr.Files);
    }

    [Fact]
    public void A_gladiators_marker_waits_for_gladiator_though_paladin_shares_the_action()
    {
        var rsr = new FakeRsr();
        rsr.Files["stance-hold-772-1.txt"] = "772 300 2026-11-28 23:10:00 1 28";
        var machine = Machine(rsr, enabled: false);
        for (var i = 0; i < 10; i++) Step(machine, Dungeon());
        Assert.Empty(rsr.Events);
        rsr.Switches[IronWill] = false;
        Step(machine, Dungeon(1));
        Assert.Equal(new[] { On, "deleted stance-hold-772-1.txt" }, rsr.Events);
    }

    [Fact]
    public void A_first_build_marker_of_a_window_that_still_runs_is_left_alone()
    {
        var rsr = new FakeRsr();
        rsr.Files["stance-hold-2468.txt"] = "2468 5000 2026-11-29 13:40:00";
        rsr.Running[2468] = 5000;
        var machine = Machine(rsr, enabled: false);
        for (var i = 0; i < 20; i++) Step(machine, Dungeon());
        Assert.Empty(rsr.Events);
        Assert.True(rsr.Files.ContainsKey("stance-hold-2468.txt"));
    }

    [Fact]
    public void A_switch_that_is_on_again_when_the_hold_ends_needs_no_command()
    {
        var rsr = new FakeRsr();
        var machine = Settled(rsr);
        Step(machine, Raid(WithStance));
        rsr.Switches[IronWill] = true;
        Step(machine, Raid(NoStance));
        Assert.Equal(new[] { "marker " + Own, Off, "deleted " + Own }, rsr.Events);
        Assert.False(machine.Holding);
    }
}
