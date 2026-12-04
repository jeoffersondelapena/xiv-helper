using XIVHelper.HotbarButton;
using Xunit;

namespace XIVHelper.Tests;

public class RsrStateTests
{
    [Fact]
    public void The_button_flips_between_off_and_manual()
    {
        Assert.Equal("/rotation off", RsrState.CommandFor(running: true, frontline: false, picksTargets: false));
        Assert.Equal("/rotation manual", RsrState.CommandFor(running: false, frontline: false, picksTargets: false));
        // out of Frontline a ranged job is on Manual as every other
        Assert.Equal("/rotation manual", RsrState.CommandFor(running: false, frontline: false, picksTargets: true));
    }

    [Fact]
    public void The_frontline_command_pair_of_a_ranged_job_is_auto_on_low_hp_and_off()
    {
        Assert.Equal("/rotation auto LowHP", RsrState.CommandFor(running: false, frontline: true, picksTargets: true));
        Assert.Equal("/rotation off", RsrState.CommandFor(running: true, frontline: true, picksTargets: true));
        Assert.Equal("/rotation manual", RsrState.CommandFor(running: false, frontline: true, picksTargets: false));
        Assert.Equal("/rotation off", RsrState.CommandFor(running: true, frontline: true, picksTargets: false));
    }

    // the jobs that can enter Frontline with their roles in the game's ClassJob table (2026-12-04): tank 1, melee 2,
    // ranged 3, healer 4; then two limited jobs and a base class, which cannot enter and only follow their role
    [Theory]
    [InlineData(19u, 1, false)]   // Paladin
    [InlineData(21u, 1, false)]   // Warrior
    [InlineData(32u, 1, false)]   // Dark Knight
    [InlineData(37u, 1, false)]   // Gunbreaker
    [InlineData(20u, 2, false)]   // Monk
    [InlineData(22u, 2, false)]   // Dragoon
    [InlineData(30u, 2, false)]   // Ninja
    [InlineData(34u, 2, false)]   // Samurai
    [InlineData(39u, 2, false)]   // Reaper
    [InlineData(41u, 2, false)]   // Viper
    [InlineData(23u, 3, true)]    // Bard
    [InlineData(31u, 3, true)]    // Machinist
    [InlineData(38u, 3, true)]    // Dancer
    [InlineData(25u, 3, true)]    // Black Mage
    [InlineData(27u, 3, true)]    // Summoner
    [InlineData(42u, 3, true)]    // Pictomancer
    [InlineData(35u, 3, false)]   // Red Mage: ranged by its role, melee by its combo and its dash
    [InlineData(24u, 4, true)]    // White Mage
    [InlineData(28u, 4, true)]    // Scholar
    [InlineData(33u, 4, true)]    // Astrologian
    [InlineData(40u, 4, true)]    // Sage
    [InlineData(36u, 3, true)]    // Blue Mage
    [InlineData(43u, 2, false)]   // Beastmaster
    [InlineData(5u, 3, true)]     // Archer
    [InlineData(8u, 0, false)]    // Carpenter
    [InlineData(0u, 0, false)]    // no character
    public void With_the_switch_on_a_frontline_press_leaves_the_targets_to_rsr_on_ranged_jobs_and_to_the_player_on_the_rest(uint job, int role, bool ranged)
    {
        RsrState.Job = () => (job, (byte)role);
        RsrState.ByJob = () => true;
        try
        {
            Assert.Equal(ranged, RsrState.FromRange(RsrState.JobNow));
            Assert.Equal(ranged, RsrState.PicksTargets(byJob: true, RsrState.JobNow));
            RsrState.ZoneUse = () => RsrState.FrontlineUse;
            Assert.Equal(ranged ? "/rotation auto LowHP" : "/rotation manual", RsrState.PressNow(running: false).Command);
            Assert.Equal("/rotation off", RsrState.PressNow(running: true).Command);
            // the window says what the press will start
            Assert.Equal(ranged ? "Auto: RSR picks the targets, lowest HP first" : "Manual: you pick the targets", RsrState.FrontlineStart(byJob: true, RsrState.JobNow));
            // anywhere else the job changes nothing
            RsrState.ZoneUse = () => 1;
            Assert.Equal("/rotation manual", RsrState.PressNow(running: false).Command);
            Assert.Equal("/rotation off", RsrState.PressNow(running: true).Command);
        }
        finally
        {
            RsrState.ZoneUse = null;
            RsrState.Job = null;
            RsrState.ByJob = null;
        }
    }

    [Theory]
    [InlineData(19u, 1)]   // Paladin
    [InlineData(22u, 2)]   // Dragoon
    [InlineData(35u, 3)]   // Red Mage
    [InlineData(31u, 3)]   // Machinist
    [InlineData(24u, 4)]   // White Mage
    [InlineData(0u, 0)]    // no character
    public void With_the_switch_off_as_it_is_by_default_a_frontline_press_starts_auto_on_every_job(uint job, int role)
    {
        RsrState.Job = () => (job, (byte)role);
        try
        {
            // never set, set to off, or unreadable: all read as off
            foreach (var byJob in new Func<bool>?[] { null, () => false, () => throw new InvalidOperationException("no settings") })
            {
                RsrState.ByJob = byJob;
                Assert.False(RsrState.ByJobNow);
                RsrState.ZoneUse = () => RsrState.FrontlineUse;
                var press = RsrState.PressNow(running: false);
                Assert.Equal(("/rotation auto LowHP", true, false), (press.Command, press.Frontline, press.ByJob));
                Assert.Equal("/rotation off", RsrState.PressNow(running: true).Command);
                RsrState.ZoneUse = () => 1;
                Assert.Equal("/rotation manual", RsrState.PressNow(running: false).Command);
            }
            Assert.True(RsrState.PicksTargets(byJob: false, RsrState.JobNow));
            Assert.Equal("Auto: RSR picks the targets, lowest HP first", RsrState.FrontlineStart(byJob: false, RsrState.JobNow));
        }
        finally
        {
            RsrState.ZoneUse = null;
            RsrState.Job = null;
            RsrState.ByJob = null;
        }
    }

    [Fact]
    public void A_flip_of_the_switch_between_two_presses_is_followed()
    {
        var byJob = false;
        RsrState.ZoneUse = () => RsrState.FrontlineUse;
        RsrState.Job = () => (19u, (byte)1);
        RsrState.ByJob = () => byJob;
        try
        {
            Assert.Equal("/rotation auto LowHP", RsrState.PressNow(running: false).Command);
            byJob = true;
            var press = RsrState.PressNow(running: false);
            Assert.Equal(("/rotation manual", true), (press.Command, press.ByJob));
            byJob = false;
            Assert.Equal("/rotation auto LowHP", RsrState.PressNow(running: false).Command);
        }
        finally
        {
            RsrState.ZoneUse = null;
            RsrState.Job = null;
            RsrState.ByJob = null;
        }
    }

    [Fact]
    public void The_switch_says_in_the_window_what_it_does_as_it_stands()
    {
        Assert.StartsWith("Off: in Frontline the button starts Auto on every job", RsrState.ByJobLine(false));
        Assert.StartsWith("On: in Frontline the button starts Auto only on healers and on ranged jobs other than Red Mage.", RsrState.ByJobLine(true));
        Assert.Contains("On tanks, melee and Red Mage it starts Manual", RsrState.ByJobLine(true));
        Assert.Equal("In Frontline, pick my own targets on tanks, melee and Red Mage", RsrState.ByJobLabel);
    }

    [Fact]
    public void With_the_switch_on_a_job_that_cannot_be_read_keeps_the_targets_with_the_player()
    {
        RsrState.ZoneUse = () => RsrState.FrontlineUse;
        RsrState.ByJob = () => true;
        try
        {
            RsrState.Job = null;
            Assert.Null(RsrState.JobNow);
            Assert.Equal("/rotation manual", RsrState.PressNow(running: false).Command);
            RsrState.Job = () => throw new InvalidOperationException("no player");
            Assert.Null(RsrState.JobNow);
            Assert.Equal("/rotation manual", RsrState.PressNow(running: false).Command);
            Assert.Equal("/rotation off", RsrState.PressNow(running: true).Command);
        }
        finally
        {
            RsrState.ZoneUse = null;
            RsrState.Job = null;
            RsrState.ByJob = null;
        }
    }

    [Fact]
    public void With_the_switch_on_a_change_of_job_between_two_presses_is_followed()
    {
        var job = (Job: 31u, Role: (byte)3);
        RsrState.ZoneUse = () => RsrState.FrontlineUse;
        RsrState.Job = () => job;
        RsrState.ByJob = () => true;
        try
        {
            Assert.Equal("/rotation auto LowHP", RsrState.PressNow(running: false).Command);
            // the log line gets the zone and the job the command went by
            Assert.Equal((true, (31u, (byte)3)), (RsrState.PressNow(running: false).Frontline, RsrState.PressNow(running: false).Job!.Value));
            job = (19u, 1);
            Assert.Equal("/rotation manual", RsrState.PressNow(running: false).Command);
            job = (24u, 4);
            Assert.Equal("/rotation auto LowHP", RsrState.PressNow(running: false).Command);
        }
        finally
        {
            RsrState.ZoneUse = null;
            RsrState.Job = null;
            RsrState.ByJob = null;
        }
    }

    [Theory]
    [InlineData(18u, true)]    // Frontline: the Borderland Ruins, Seal Rock, the Fields of Glory, Onsal Hakair, Worqor Chirteh
    [InlineData(28u, false)]   // Crystalline Conflict
    [InlineData(37u, false)]   // Crystalline Conflict, custom match
    [InlineData(39u, false)]   // Rival Wings
    [InlineData(1u, false)]    // Wolves' Den Pier
    [InlineData(0u, false)]    // a zone the tables do not know
    public void Only_zone_use_18_reads_as_frontline(uint use, bool frontline)
    {
        RsrState.ZoneUse = () => use;
        try
        {
            Assert.Equal(frontline, RsrState.InFrontline);
        }
        finally
        {
            RsrState.ZoneUse = null;
        }
    }

    [Fact]
    public void Without_zone_data_or_with_a_failing_lookup_nothing_reads_as_frontline()
    {
        RsrState.ZoneUse = null;
        Assert.False(RsrState.InFrontline);
        RsrState.ZoneUse = () => throw new InvalidOperationException("sheet unavailable");
        try
        {
            Assert.False(RsrState.InFrontline);
        }
        finally
        {
            RsrState.ZoneUse = null;
        }
    }

    [Theory]
    [InlineData(false, false, "/rotation manual")]
    [InlineData(true, false, "/rotation off")]
    [InlineData(false, true, "/rotation auto LowHP")]
    [InlineData(true, true, "/rotation off")]
    public void A_press_starts_rsr_when_it_is_off_and_stops_it_when_it_runs(bool running, bool frontline, string command)
    {
        Assert.Equal(command, RsrState.PressCommand(running, frontline, picksTargets: true));
    }

    [Fact]
    public void In_a_bocchi_run_a_press_arms_henched_when_rsr_is_off_and_sends_off_when_it_runs()
    {
        RsrState.BocchiRun = () => true;
        RsrState.ArmHenched = () => { };
        try
        {
            Assert.Null(RsrState.PressCommand(running: false, frontline: false, picksTargets: false));
            Assert.Null(RsrState.PressCommand(running: false, frontline: true, picksTargets: true));
            Assert.Null(RsrState.PressCommand(running: false, frontline: true, picksTargets: false));
            Assert.Equal("/rotation off", RsrState.PressCommand(running: true, frontline: false, picksTargets: false));
            Assert.Equal("/rotation off", RsrState.PressCommand(running: true, frontline: true, picksTargets: true));
        }
        finally
        {
            RsrState.BocchiRun = null;
            RsrState.ArmHenched = null;
        }
    }

    [Fact]
    public void Henched_is_wanted_only_when_turning_on_during_a_bocchi_run()
    {
        RsrState.BocchiRun = () => true;
        RsrState.ArmHenched = () => { };
        Assert.True(RsrState.WantsHenched(turningOn: true));
        Assert.False(RsrState.WantsHenched(turningOn: false));
        RsrState.BocchiRun = () => false;
        Assert.False(RsrState.WantsHenched(turningOn: true));
        RsrState.BocchiRun = null;
        RsrState.ArmHenched = null;
        Assert.False(RsrState.WantsHenched(turningOn: true));
    }

    [Fact]
    public void Nothing_is_read_while_rsr_is_not_loaded()
    {
        Assert.Null(RsrState.Running);
        Assert.Null(RsrState.Manual);
    }
}
