using XIVHelper;
using Xunit;

public class DoctorTests
{
    private static readonly Report Fine = new(true, true, "fine");
    private static readonly Report Unwell = new(true, false, "stalled");
    private static readonly Report Missing = Report.Absent("not loaded");

    [Fact]
    public void One_press_restarts_both_layers_parser_first()
    {
        Assert.Equal(new[] { Step.RestartParser, Step.RestartRenderer }, Doctor.Plan(Fine, Fine));
        Assert.Equal(new[] { Step.RestartParser, Step.RestartRenderer }, Doctor.Plan(Unwell, Fine));
        Assert.Equal(new[] { Step.RestartParser, Step.RestartRenderer }, Doctor.Plan(Fine, Unwell));
    }

    [Fact]
    public void A_missing_plugin_is_loaded_instead_of_restarted()
    {
        Assert.Equal(new[] { Step.LoadIinact, Step.RestartRenderer }, Doctor.Plan(Missing, Fine));
        Assert.Equal(new[] { Step.RestartParser, Step.LoadBrowsingway }, Doctor.Plan(Fine, Missing));
        Assert.Equal(new[] { Step.LoadIinact, Step.LoadBrowsingway }, Doctor.Plan(Missing, Missing));
    }

    [Theory]
    [InlineData("overlays fix", true)]
    [InlineData("  overlays   fix ", true)]
    [InlineData("overlays", false)]    // the name until 2026-11-18
    [InlineData("fix", false)]
    [InlineData("", false)]
    [InlineData("overlays fix now", false)]
    public void Only_the_two_words_repair(string args, bool repairs) =>
        Assert.Equal(repairs, Doctor.IsRepair(args));

    [Fact]
    public void The_summary_names_both_layers()
    {
        Assert.Equal("IINACT: stalled | Browsingway: fine", Doctor.Summary(Unwell, Fine));
    }

    private static readonly Report Waits = Report.Absent(Doctor.WaitsLine("2026.11.03.0000.0000", "2026.11.25.0000.0000"), waits: true);

    /// <summary>What a session's looks say, one per minute: each look is (loaded, waits).</summary>
    private static List<bool> Said(params (bool Loaded, bool? Waits)[] looks)
    {
        var (waited, said) = (false, new List<bool>());
        foreach (var (loaded, waits) in looks)
        {
            (waited, var arrived) = Doctor.Arrival(loaded, waits, waited);
            said.Add(arrived);
        }
        return said;
    }

    [Fact]
    public void An_update_is_announced_once_when_a_refused_build_was_replaced_and_the_plugin_is_still_not_loaded() =>
        Assert.Equal(new[] { false, false, true, false, false }, Said((false, true), (false, true), (false, false), (false, false), (true, false)));

    [Fact]
    public void A_look_that_cannot_tell_neither_announces_nor_forgets_the_wait()
    {
        Assert.Equal(new[] { false, false, false, true, false }, Said((false, true), (false, null), (false, true), (false, false), (false, false)));
        Assert.Equal(new[] { false, false, true }, Said((false, true), (false, null), (false, false)));
        Assert.Equal(new[] { false, false }, Said((false, null), (false, false)));
    }

    [Fact]
    public void Nothing_is_announced_for_a_plugin_that_never_waited_or_that_loaded_meanwhile()
    {
        Assert.Equal(new[] { false, false }, Said((false, false), (false, false)));
        Assert.Equal(new[] { false, false, false }, Said((false, true), (true, false), (false, false)));
        Assert.Equal(new[] { false, false }, Said((true, null), (false, false)));
    }

    [Fact]
    public void A_plugin_that_waits_is_left_out_of_the_plan_and_the_renderer_is_not_restarted_without_its_parser()
    {
        Assert.Empty(Doctor.Plan(Waits, Fine));
        Assert.Empty(Doctor.Plan(Waits, Unwell));
        Assert.Equal(new[] { Step.LoadBrowsingway }, Doctor.Plan(Waits, Missing));
        Assert.Equal(new[] { Step.RestartParser }, Doctor.Plan(Fine, Waits));
        Assert.Equal(new[] { Step.LoadIinact }, Doctor.Plan(Missing, Waits));
        Assert.Empty(Doctor.Plan(Waits, Waits));
    }

    [Fact]
    public void The_waiting_line_names_both_game_versions()
    {
        var line = Doctor.WaitsLine("2026.11.03.0000.0000", "2026.11.25.0000.0000");
        Assert.Contains("its build is for game 2026.11.03.0000.0000, this is 2026.11.25.0000.0000", line);
    }

    [Fact]
    public void Every_step_has_words()
    {
        foreach (var step in Enum.GetValues<Step>())
            Assert.DoesNotContain(step.ToString(), Doctor.Describe(step));
    }
}
