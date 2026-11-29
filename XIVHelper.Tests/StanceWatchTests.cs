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
    public void A_step_is_taken_only_when_the_hold_has_to_change()
    {
        Assert.Equal(StanceStep.Hold, StanceWatch.Next(holding: false, shouldHold: true));
        Assert.Equal(StanceStep.Release, StanceWatch.Next(holding: true, shouldHold: false));
        Assert.Equal(StanceStep.None, StanceWatch.Next(holding: true, shouldHold: true));
        Assert.Equal(StanceStep.None, StanceWatch.Next(holding: false, shouldHold: false));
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
    public void The_commands_are_the_ones_RSR_parses()
    {
        // RSR 7.5.8.13: "/rotation <OtherCommandType> <setting> <value>", the value through Convert.ChangeType to bool
        Assert.Equal("/rotation Settings AutoTankStance false", StanceWatch.HoldCommand);
        Assert.Equal("/rotation Settings AutoTankStance true", StanceWatch.ReleaseCommand);
        Assert.StartsWith(StanceWatch.RsrCommand + " ", StanceWatch.HoldCommand);
        Assert.False((bool)Convert.ChangeType(StanceWatch.HoldCommand.Split(' ')[^1], typeof(bool)));
        Assert.True((bool)Convert.ChangeType(StanceWatch.ReleaseCommand.Split(' ')[^1], typeof(bool)));
    }

    [Fact]
    public void A_marker_survives_the_round_trip_and_a_broken_one_reads_as_nothing()
    {
        var marker = new StanceWatch.Marker(492, 639000000000000000);
        var line = StanceWatch.MarkerLine(marker, new DateTime(2026, 11, 29, 21, 5, 9));
        Assert.Equal("492 639000000000000000 2026-11-29 21:05:09", line);
        Assert.Equal(marker, StanceWatch.ParseMarker(line));
        Assert.Equal(marker, StanceWatch.ParseMarker(line + "\n"));
        Assert.Null(StanceWatch.ParseMarker(null));
        Assert.Null(StanceWatch.ParseMarker(""));
        Assert.Null(StanceWatch.ParseMarker("492"));
        Assert.Null(StanceWatch.ParseMarker("pid start"));
        Assert.Equal("stance-hold-492.txt", StanceWatch.MarkerName(492));
        Assert.StartsWith(StanceWatch.MarkerPrefix, StanceWatch.MarkerName(492));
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
        Assert.Equal("stance: hold, 1 of 2 other tank(s) with stance, territory 1054", StanceWatch.HoldTrace(2, 1, 1054));
        Assert.Equal("stance: release (NoTank), territory 1054", StanceWatch.ReleaseTrace(StanceRelease.NoTank, 1054));
        Assert.Contains("42", StanceWatch.NewTankJobTrace(42));
        Assert.Contains("21:05", StanceWatch.BrokenNote("boom", new DateTime(2026, 11, 29, 21, 5, 0)));
        Assert.Contains("boom", StanceWatch.MarkerNote("boom", new DateTime(2026, 11, 29, 21, 5, 0)));
    }
}
