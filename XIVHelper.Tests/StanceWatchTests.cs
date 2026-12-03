using XIVHelper.Field;
using Xunit;

namespace XIVHelper.Tests;

public class StanceWatchTests
{
    private const byte Tank = StanceWatch.TankRole;
    private const byte Healer = 4;
    private const uint Raid = StanceWatch.AllianceRaidUse;

    private static StanceWatch.Seen Seen(byte role, uint hp, bool stance) => new(role, hp, stance);

    [Fact]
    public void Each_of_the_five_stance_statuses_counts_and_nothing_else_does()
    {
        foreach (var id in new uint[] { 79, 91, 743, 1833, 3124 })
            Assert.True(StanceWatch.HasStance(new uint[] { 48, id, 1203 }));
        Assert.False(StanceWatch.HasStance(new uint[] { 48, 1203, 80, 92 }));
        Assert.False(StanceWatch.HasStance(Array.Empty<uint>()));
    }

    [Fact]
    public void Only_a_living_tank_with_a_stance_holds_it()
    {
        Assert.True(StanceWatch.AnotherTankHolds(new[] { Seen(Tank, 90000, true) }));
        Assert.True(StanceWatch.AnotherTankHolds(new[] { Seen(Tank, 90000, false), Seen(Tank, 1, true) }));
        Assert.False(StanceWatch.AnotherTankHolds(new[] { Seen(Tank, 0, true) }));
        Assert.False(StanceWatch.AnotherTankHolds(new[] { Seen(Tank, 90000, false), Seen(Tank, 0, true) }));
        Assert.False(StanceWatch.AnotherTankHolds(new[] { Seen(Healer, 90000, true) }));
        Assert.False(StanceWatch.AnotherTankHolds(Array.Empty<StanceWatch.Seen>()));
    }

    [Fact]
    public void The_watch_covers_a_tank_in_an_alliance_raid_and_nothing_else()
    {
        Assert.True(StanceWatch.InScope(enabled: true, pvp: false, Raid, Tank));
        Assert.False(StanceWatch.InScope(enabled: false, pvp: false, Raid, Tank));
        Assert.False(StanceWatch.InScope(enabled: true, pvp: true, Raid, Tank));
        Assert.False(StanceWatch.InScope(enabled: true, pvp: false, Raid, Healer));
        // 18 Frontline, 36 Chaotic, 52 and 53 Delubrum Reginae
        foreach (var use in new uint[] { 0, 1, 3, 7, 9, 17, 18, 36, 52, 53 })
            Assert.False(StanceWatch.InScope(enabled: true, pvp: false, use, Tank));
    }

    [Fact]
    public void A_release_names_its_first_cause()
    {
        Assert.Equal(StanceRelease.SwitchedOff, StanceWatch.WhyReleased(enabled: false, pvp: false, 0, Healer));
        Assert.Equal(StanceRelease.LeftRaid, StanceWatch.WhyReleased(enabled: true, pvp: false, 3, Tank));
        Assert.Equal(StanceRelease.LeftRaid, StanceWatch.WhyReleased(enabled: true, pvp: true, Raid, Tank));
        Assert.Equal(StanceRelease.NotTank, StanceWatch.WhyReleased(enabled: true, pvp: false, Raid, Healer));
        Assert.Equal(StanceRelease.NoTank, StanceWatch.WhyReleased(enabled: true, pvp: false, Raid, Tank));
    }

    [Fact]
    public void The_command_is_the_one_RSR_parses()
    {
        // RSR 7.5.8.14: "/rotation ToggleActions <action name> <bool>", the bool through bool.TryParse
        Assert.Equal("/rotation ToggleActions Iron Will false", StanceWatch.SwitchCommand("Iron Will", false));
        Assert.Equal("/rotation ToggleActions Royal Guard true", StanceWatch.SwitchCommand("Royal Guard", true));
        Assert.True(bool.TryParse(StanceWatch.SwitchCommand("Grit", false).Split(' ')[^1], out var off) && !off);
        Assert.True(bool.TryParse(StanceWatch.SwitchCommand("Grit", true).Split(' ')[^1], out var on) && on);
        Assert.Equal("/rotation Settings AutoTankStance true", StanceWatch.LegacyReleaseCommand);
    }

    [Fact]
    public void Each_tank_job_has_its_stance_action_and_no_other_job_has_one()
    {
        Assert.Equal(28u, StanceWatch.StanceAction(19));
        Assert.Equal(28u, StanceWatch.StanceAction(1));
        Assert.Equal(48u, StanceWatch.StanceAction(21));
        Assert.Equal(48u, StanceWatch.StanceAction(3));
        Assert.Equal(3629u, StanceWatch.StanceAction(32));
        Assert.Equal(16142u, StanceWatch.StanceAction(37));
        Assert.Null(StanceWatch.StanceAction(24));
        Assert.Null(StanceWatch.StanceAction(0));
    }

    [Fact]
    public void A_marker_survives_the_round_trip_and_a_broken_one_reads_as_nothing()
    {
        var marker = new StanceWatch.Marker(492, 639000000000000000, 19, 28);
        var line = StanceWatch.MarkerLine(marker, new DateTime(2026, 11, 29, 21, 5, 9));
        Assert.Equal("492 639000000000000000 2026-11-29 21:05:09 19 28", line);
        Assert.Equal(marker, StanceWatch.ParseMarker(line));
        Assert.Equal(marker, StanceWatch.ParseMarker(line + "\n"));
        // the first build's markers name no job
        Assert.Equal(new StanceWatch.Marker(492, 639000000000000000), StanceWatch.ParseMarker("492 639000000000000000 2026-11-29 21:05:09"));
        Assert.Equal(0u, StanceWatch.ParseMarker("492 1000")!.Value.Job);
        Assert.Null(StanceWatch.ParseMarker(null));
        Assert.Null(StanceWatch.ParseMarker(""));
        Assert.Null(StanceWatch.ParseMarker("492"));
        Assert.Null(StanceWatch.ParseMarker("pid start"));
        Assert.Equal("stance-hold-492.txt", StanceWatch.MarkerName(492));
        Assert.Equal("stance-hold-492-19.txt", StanceMachine.MarkerName(492, 19));
        Assert.StartsWith(StanceWatch.MarkerPrefix, StanceMachine.MarkerName(492, 19));
    }

    [Fact]
    public void A_marker_is_orphaned_unless_its_own_process_still_runs()
    {
        var self = new StanceWatch.Marker(492, 1000);
        var other = new StanceWatch.Marker(2468, 5000);
        long? Running(int pid) => pid == 2468 ? 5000 : null;

        Assert.False(StanceWatch.Orphaned(other, self, Running));
        // the clock read from another process may be off by a moment
        Assert.False(StanceWatch.Orphaned(other with { StartTicks = 5000 + StanceWatch.StartSlackTicks }, self, Running));
        // the id went to a later launch
        Assert.True(StanceWatch.Orphaned(other with { StartTicks = 5001 + StanceWatch.StartSlackTicks }, self, Running));
        Assert.True(StanceWatch.Orphaned(new StanceWatch.Marker(772, 5000), self, Running));
        // this process's own, from before a plugin reload, and an earlier launch that had the same id
        Assert.True(StanceWatch.Orphaned(self, self, _ => 1000));
        Assert.True(StanceWatch.Orphaned(self with { StartTicks = 1 }, self, _ => 1000));
        Assert.True(StanceWatch.Orphaned(null, self, Running));
    }

    [Fact]
    public void The_switch_is_on_unless_its_file_says_off()
    {
        Assert.True(StanceWatch.ReadSwitch(fileExists: false, null));
        Assert.True(StanceWatch.ReadSwitch(fileExists: true, "on"));
        Assert.True(StanceWatch.ReadSwitch(fileExists: true, ""));
        Assert.False(StanceWatch.ReadSwitch(fileExists: true, "off"));
        Assert.False(StanceWatch.ReadSwitch(fileExists: true, " OFF "));
        Assert.Contains("Holding it off right now", StanceWatch.ToggleLine(on: true, holding: true));
        Assert.DoesNotContain("Holding", StanceWatch.ToggleLine(on: true, holding: false));
        Assert.Contains("off", StanceWatch.ToggleLine(on: false, holding: false));
    }

    [Fact]
    public void The_log_lines_carry_what_a_later_reading_needs()
    {
        Assert.Equal("stance: hold, 1 of 2 other tank(s) with stance, territory 1054, action 28 off in RSR", StanceWatch.HoldTrace(2, 1, 1054, 28));
        Assert.Equal("stance: release (NoTank), territory 1054, action 28 on in RSR", StanceWatch.ReleaseTrace(StanceRelease.NoTank, 1054, 28));
        Assert.Contains("42", StanceWatch.NewTankJobTrace(42));
        var at = new DateTime(2026, 11, 29, 21, 5, 0);
        Assert.Equal("the alliance stance watch stopped working on Nov 29 at 9:05 PM (boom); RSR raises the tank stance in alliance raids as before", StanceWatch.BrokenNote("boom", at));
        Assert.Contains(" on Nov 29 at 9:05 PM (boom)", StanceWatch.MarkerNote("boom", at));
        Assert.Contains(" on Nov 29 at 9:05 PM", StanceWatch.BlindNote(at));
        // no second "on" after "switch action 28 on"
        Assert.StartsWith($"RSR did not switch action 28 on for the alliance stance watch (Nov 29 at 9:05 PM, {StanceWatch.ConfirmTries} tries); RSR will not raise the tank stance", StanceWatch.DeafNote(on: true, 28, at));
        Assert.StartsWith($"RSR did not switch action 28 off for the alliance stance watch (Nov 29 at 9:05 PM, {StanceWatch.ConfirmTries} tries); RSR raises the tank stance as before", StanceWatch.DeafNote(on: false, 28, at));
        Assert.Equal("RSR still queues presses of the stance button (action 28) on Nov 29 at 9:05 PM; a stance dropped with nothing targeted may come back", StanceWatch.QueueNote(28, at));
        Assert.Contains("unchecked", StanceWatch.BlindNote(at));
    }
}
