using XIVHelper.Setup;
using Xunit;

namespace XIVHelper.Tests;

public partial class LegRuleTests
{
    private const string Profile = "11111111-1111-1111-1111-111111111111";
    private const string Base = "22222222-2222-2222-2222-222222222222";
    private const string Hips = "33333333-3333-3333-3333-333333333333";
    private static readonly double[] Zero = { 0, 0, 0 };
    private static readonly double[] One = { 1, 1, 1 };

    // "Tall with hips" is ticked, except under the listed leg gear
    private static LegRule Rule(params int[] models) => new() { Profile = Profile, Template = Hips, Models = models.ToList() };

    // and under the listed leg gear "Tall" is ticked in its place
    private static LegRule Pair(params int[] models) => Rule(models) with { Listed = Base };

    private static SetupBone Scaled(string name, double x, double y, double z) => new(name, Zero, Zero, new[] { x, y, z }, One, false, false, false, false);

    private static SetupBone Moved(string name, double x, double y, double z, double sy) => new(name, new[] { x, y, z }, Zero, new[] { 1, sy, 1 }, One, false, false, false, false);

    // the second row repeats the first and adds the pelvis, as a template built on top of another does
    private static List<SetupTemplate> Rows(bool baseOn = true, bool hipsOn = true) => new()
    {
        new SetupTemplate(Base, "Tall", baseOn, new[] { Scaled("j_sebo_a", 1, 0.9, 0.8), Scaled("j_mune_l", 1.1, 1.3, 1.2) }),
        new SetupTemplate(Hips, "Tall with hips", hipsOn, new[] { Scaled("j_sebo_a", 1, 0.9, 0.8), Scaled("j_mune_l", 1.1, 1.3, 1.2), Moved("j_kosi", 0, 0.02, 0, 1.1) }),
    };

    private static SetupSnapshot Snapshot(LegRule? rule, List<SetupTemplate>? rows = null)
    {
        rows ??= Rows();
        var snapshot = new SetupSnapshot
        {
            SavedAt = new DateTime(2026, 12, 1, 7, 0, 0),
            PenumbraLoaded = true,
            PenumbraOn = true,
            CollectionId = "c1",
            Collection = "Main look",
            CustomizeLoaded = true,
            Profile = Profile,
            Rule = rule,
        };
        if (rule is null) snapshot.Bones = SetupWatch.Bones(rows);
        else
        {
            snapshot.Bones = SetupWatch.Bones(rows, LegRules.Ticks(rule, false));
            snapshot.BonesListed = SetupWatch.Bones(rows, LegRules.Ticks(rule, true));
        }
        return snapshot;
    }

    [Fact]
    public void A_rule_read_back_from_its_file_is_the_same_rule()
    {
        var (rule, error) = LegRules.FromJson(LegRules.ToJson(Pair(700, 12)));
        Assert.Null(error);
        Assert.True(LegRules.Same(Pair(12, 700), rule));
        Assert.Equal(new[] { 700, 12 }, rule!.Models);
        Assert.Equal(Base, rule.Listed);
        Assert.True(rule.On);
        Assert.Equal("", LegRules.FromJson(LegRules.ToJson(Rule(700))).Rule!.Listed);
    }

    [Fact]
    public void A_rule_is_kept_in_one_spelling()
    {
        var loose = new LegRule { Profile = Profile.ToUpperInvariant(), Template = "{" + Hips + "}", Listed = Base.ToUpperInvariant(), Models = new List<int> { 700, 12, 700 } };
        var (rule, error) = LegRules.FromJson(LegRules.ToJson(loose));
        Assert.Null(error);
        Assert.Equal(Profile, rule!.Profile);
        Assert.Equal(Hips, rule.Template);
        Assert.Equal(Base, rule.Listed);
        Assert.Equal(new[] { 700, 12 }, rule.Models);
        Assert.True(LegRules.Same(loose, Pair(12, 700)));
        Assert.False(LegRules.Same(Pair(700), Rule(700)));
    }

    [Fact]
    public void A_rule_file_that_cannot_be_used_says_why()
    {
        Assert.NotNull(LegRules.FromJson("{ not json").Error);
        Assert.Equal("the file is empty", LegRules.FromJson("null").Error);
        Assert.Equal("it is format 9, this build reads 1", LegRules.FromJson(LegRules.ToJson(Rule(700)).Replace("\"Version\": 1", "\"Version\": 9")).Error);
        Assert.Equal("it names no profile", LegRules.FromJson("{\"Version\":1,\"Template\":\"" + Hips + "\",\"Models\":[1]}").Error);
        Assert.Equal("it names no template", LegRules.FromJson("{\"Version\":1,\"Profile\":\"" + Profile + "\",\"Template\":\"hips\"}").Error);
        Assert.Equal("it names no template", LegRules.FromJson(LegRules.ToJson(Rule(700) with { Template = Guid.Empty.ToString() })).Error);
        Assert.Equal("its list of leg models is missing", LegRules.FromJson("{\"Version\":1,\"Profile\":\"" + Profile + "\",\"Template\":\"" + Hips + "\",\"Models\":null}").Error);
        Assert.Equal("its template for 2B-shaped leg gear is missing", LegRules.FromJson("{\"Version\":1,\"Profile\":\"" + Profile + "\",\"Template\":\"" + Hips + "\",\"Listed\":null}").Error);
        Assert.Equal("its template for 2B-shaped leg gear is no template", LegRules.FromJson(LegRules.ToJson(Rule(700) with { Listed = "tall" })).Error);
        Assert.Equal("a leg model in it is out of range", LegRules.FromJson(LegRules.ToJson(Rule(70000))).Error);
        Assert.Equal("a leg model in it is out of range", LegRules.FromJson(LegRules.ToJson(Rule(-1))).Error);
        Assert.Null(LegRules.FromJson(LegRules.ToJson(Rule())).Error);
    }

    [Fact]
    public void The_rows_are_ticked_by_whether_the_leg_gear_drawn_is_listed()
    {
        Assert.True(LegRules.IsListed(Rule(700, 12), 700));
        Assert.False(LegRules.IsListed(Rule(700, 12), 0));
        Assert.False(LegRules.IsListed(Rule(), 700));
        Assert.Equal(new Dictionary<string, bool> { [Hips] = true }, LegRules.Ticks(Rule(700), listed: false));
        Assert.Equal(new Dictionary<string, bool> { [Hips] = false }, LegRules.Ticks(Rule(700), listed: true));
        Assert.Equal(new Dictionary<string, bool> { [Hips] = true, [Base] = false }, LegRules.Ticks(Pair(700), listed: false));
        Assert.Equal(new Dictionary<string, bool> { [Hips] = false, [Base] = true }, LegRules.Ticks(Pair(700), listed: true));
    }

    private static LegRule Both(params int[] models) => Rule(models) with { Listed = Hips };

    [Fact]
    public void A_rule_that_names_one_template_for_both_keeps_it_ticked_whatever_the_leg_gear()
    {
        Assert.True(LegRules.OneTemplate(Both(700)));
        Assert.True(LegRules.OneTemplate(Rule(700) with { Listed = "{" + Hips.ToUpperInvariant() + "}" }));
        Assert.False(LegRules.OneTemplate(Pair(700)));
        Assert.False(LegRules.OneTemplate(Rule(700)));
        var (read, error) = LegRules.FromJson(LegRules.ToJson(Rule(700) with { Listed = Hips.ToUpperInvariant() }));
        Assert.Null(error);
        Assert.Equal((Hips, Hips), (read!.Template, read.Listed));
        foreach (var listed in new[] { false, true })
        {
            Assert.Equal(new Dictionary<string, bool> { [Hips] = true }, LegRules.Ticks(read, listed));
            Assert.Equal((Hips, (string?)null), LegRules.Calls(read, listed));
        }
        Assert.False(LegRules.Same(Both(700), Rule(700)));
        Assert.Equal(new[] { Base }, LegRules.Dropped(Pair(700), Both(700)));
        Assert.Empty(LegRules.Dropped(Both(700), Pair(700)));
        Assert.Empty(LegRules.Dropped(Rule(700), Both(700)));
    }

    [Fact]
    public void Rows_set_for_one_kind_of_leg_gear_are_right_for_the_other_only_under_a_rule_with_one_template()
    {
        foreach (var rule in new[] { Rule(700), Pair(700) })
        {
            Assert.True(LegRules.Settled(rule, false, false));
            Assert.True(LegRules.Settled(rule, true, true));
            Assert.False(LegRules.Settled(rule, false, true));
            Assert.False(LegRules.Settled(rule, true, false));
            Assert.False(LegRules.Settled(rule, null, false));
        }
        Assert.True(LegRules.Settled(Both(700), false, true));
        Assert.True(LegRules.Settled(Both(700), true, false));
        Assert.False(LegRules.Settled(Both(700), null, true));
        Assert.False(LegRules.Settled(Both(700), null, false));
    }

    [Fact]
    public void A_pick_in_the_first_dropdown_leaves_the_second_slot_of_a_rule_with_one_template_as_it_is()
    {
        var picked = LegRules.Picked(Both(700), Profile, Base);
        Assert.Equal((Base, Hips), (picked.Template, picked.Listed));
        var same = LegRules.Picked(Both(700), Profile, Hips);
        Assert.Equal((Hips, Hips), (same.Template, same.Listed));
    }

    [Fact]
    public void The_row_to_tick_and_the_row_to_untick_are_the_ones_the_ticks_ask_for()
    {
        Assert.Equal((Hips, (string?)null), LegRules.Calls(Rule(700), listed: false));
        Assert.Equal(((string?)null, Hips), LegRules.Calls(Rule(700), listed: true));
        Assert.Equal((Hips, Base), LegRules.Calls(Pair(700), listed: false));
        Assert.Equal((Base, Hips), LegRules.Calls(Pair(700), listed: true));
        foreach (var rule in new[] { Rule(700), Pair(700), Both(700) })
            foreach (var listed in new[] { false, true })
            {
                var (tick, untick) = LegRules.Calls(rule, listed);
                var asked = new Dictionary<string, bool>();
                if (tick is not null) asked[tick] = true;
                if (untick is not null) asked[untick] = false;
                Assert.Equal(LegRules.Ticks(rule, listed), asked);
            }
    }

    [Fact]
    public void Leg_models_are_added_and_removed_without_doubles()
    {
        Assert.Equal(new[] { 700, 12 }, LegRules.With(Rule(700), 12).Models);
        Assert.Equal(new[] { 700 }, LegRules.With(Rule(700), 700).Models);
        Assert.Equal(new[] { 12 }, LegRules.Without(Rule(700, 12), 700).Models);
        Assert.Equal(new[] { 700 }, LegRules.Without(Rule(700), 5).Models);
        var rule = Rule(700);
        LegRules.With(rule, 12);
        Assert.Equal(new[] { 700 }, rule.Models);
        Assert.Equal(Base, LegRules.With(Pair(700), 12).Listed);
    }

    [Fact]
    public void A_leg_model_is_named_by_its_gear_when_that_is_known()
    {
        Assert.Equal("model 700", LegRules.ModelLabel(700));
        Assert.Equal("model 700", LegRules.ModelLabel(700, " "));
        Assert.Equal("no leg gear (model 0)", LegRules.ModelLabel(0));
        Assert.Equal("Example Tights (model 700)", LegRules.ModelLabel(700, "Example Tights"));
        Assert.Equal("Example Tights and 2 more (model 700)", LegRules.ModelLabel(700, "Example Tights", 2));
    }

    [Fact]
    public void A_changed_rule_is_said_part_by_part()
    {
        Assert.Empty(LegRules.Changes(null, null));
        Assert.Empty(LegRules.Changes(Rule(700, 12), Rule(12, 700)));
        Assert.Equal(new[] { "a leg gear rule is on (leg models: 700), none was" }, LegRules.Changes(null, Rule(700)));
        Assert.Equal(new[] { "the leg gear rule is off or gone, it was on" }, LegRules.Changes(Rule(700), null));
        Assert.Equal(new[] { "the leg gear rule lists leg models 12, 700, was 700" }, LegRules.Changes(Rule(700), Rule(700, 12)));
        Assert.Equal(new[] { "the leg gear rule lists leg models none, was 700" }, LegRules.Changes(Rule(700), Rule()));
        Assert.Equal(new[] { "the leg gear rule ticks another template under other leg gear" }, LegRules.Changes(Rule(700), Rule(700) with { Template = Base }));
        Assert.Equal(new[] { "the leg gear rule ticks another template under 2B-shaped leg gear" }, LegRules.Changes(Rule(700), Pair(700)));
        Assert.Equal(new[] { "the leg gear rule ticks another template under 2B-shaped leg gear" }, LegRules.Changes(Pair(700), Rule(700)));
        Assert.Equal(new[] { "the leg gear rule is off, was on" }, LegRules.Changes(Rule(700), Rule(700) with { On = false }));
        Assert.Equal(new[] { "the leg gear rule is for another Customize+ profile", "the leg gear rule ticks another template under other leg gear" },
            LegRules.Changes(Rule(700), Rule(700) with { Profile = Base, Template = Base }));
    }

    [Fact]
    public void The_window_says_the_rule_and_what_it_does_right_now()
    {
        Assert.Equal(LegState.NoRule, LegRules.State(null, 700));
        Assert.Equal(LegState.Off, LegRules.State(Rule(700) with { On = false }, 700));
        Assert.Equal(LegState.Unread, LegRules.State(Rule(700), null));
        Assert.Equal(LegState.ListedGear, LegRules.State(Rule(700), 700));
        Assert.Equal(LegState.OtherGear, LegRules.State(Rule(700), 0));
        Assert.Equal("Now: \"Tall with hips\" is unticked, since 2B-shaped leg gear is drawn.", LegRules.StateLine(LegState.ListedGear, "Tall with hips", null));
        Assert.Equal("Now: \"Tall\" is ticked in place of \"Tall with hips\", since 2B-shaped leg gear is drawn.", LegRules.StateLine(LegState.ListedGear, "Tall with hips", "Tall"));
        Assert.Equal("Now: \"Tall with hips\" is ticked, since the leg gear drawn is not 2B-shaped.", LegRules.StateLine(LegState.OtherGear, "Tall with hips", "Tall"));
        foreach (var state in new[] { LegState.OtherGear, LegState.ListedGear })
            Assert.Equal("Now: \"Tall with hips\" is ticked whatever the leg gear, since the rule names it for both.",
                LegRules.StateLine(state, "Tall with hips", "Tall with hips", one: true));
        Assert.Contains("switched off", LegRules.StateLine(LegState.Off, "Tall with hips", "Tall with hips", one: true));
        Assert.StartsWith("Not carried out", LegRules.StateLine(LegState.Unfit, "Tall with hips", "Tall with hips", LegRules.OtherProfile, one: true));
        Assert.Contains("nothing is switched", LegRules.StateLine(LegState.Unread, "Tall with hips", null));
        Assert.Contains("switched off", LegRules.StateLine(LegState.Off, "Tall with hips", null));
        Assert.StartsWith("No rule", LegRules.StateLine(LegState.NoRule, "", null));
        Assert.Equal(LegState.Unfit, LegRules.State(Rule(700), 700, fits: false));
        Assert.Equal(LegState.Off, LegRules.State(Rule(700) with { On = false }, 700, fits: false));
        Assert.Equal("Not carried out right now: it is for another Customize+ profile than the one in use.", LegRules.StateLine(LegState.Unfit, "Tall with hips", "Tall", LegRules.OtherProfile));
        Assert.Equal("Not carried out right now: the profile in use has not been looked at yet.", LegRules.StateLine(LegState.Unfit, "Tall with hips", null));
        Assert.Contains("Setup changed", LegRules.Hint(watched: true));
        Assert.Contains("does not report", LegRules.Hint(watched: false));
    }

    [Fact]
    public void A_switch_that_did_not_take_is_said_with_the_rows_the_gear_and_the_reason()
    {
        Assert.Equal("the leg gear rule did not take with leg model 700 drawn: \"Tall with hips\" is ticked (Customize+ answered code 3)",
            LegRules.NotApplied(new[] { ("Tall with hips", true) }, 700, "Customize+ answered code 3"));
        Assert.Equal("the leg gear rule did not take with leg model 7 drawn: \"Tall with hips\" is unticked and \"Tall\" is ticked",
            LegRules.NotApplied(new[] { ("Tall with hips", false), ("Tall", true) }, 7, null));
        Assert.Equal("the leg gear rule's rows are ticked as for neither kind of leg gear: \"Tall with hips\" is ticked and \"Tall\" is ticked",
            LegRules.Neither(new[] { ("Tall with hips", true), ("Tall", true) }));
    }

    [Fact]
    public void A_bone_goes_to_the_last_ticked_template_that_holds_it()
    {
        var both = SetupWatch.Bones(Rows());
        Assert.Equal("1 1.1 1", both["j_kosi scale"]);
        Assert.Equal("0 0.02 0", both["j_kosi position"]);
        Assert.Equal("1 0.9 0.8", both["j_sebo_a scale"]);
        Assert.Equal(4, both.Count);
        var onlyBase = SetupWatch.Bones(Rows(hipsOn: false));
        Assert.Equal(new[] { "j_mune_l scale", "j_sebo_a scale" }, onlyBase.Keys.OrderBy(k => k, StringComparer.Ordinal));
        Assert.Empty(SetupWatch.Bones(Rows(false, false)));

        var rows = Rows();
        rows[1] = rows[1] with { Bones = new[] { Scaled("j_sebo_a", 1, 1, 0.7) } };
        Assert.Equal("1 1 0.7", SetupWatch.Bones(rows)["j_sebo_a scale"]);
        Assert.Equal("1.1 1.3 1.2", SetupWatch.Bones(rows)["j_mune_l scale"]);
    }

    [Fact]
    public void Rows_can_be_taken_as_ticked_or_unticked_whatever_they_are_right_now()
    {
        foreach (var rows in new[] { Rows(), Rows(hipsOn: false), Rows(baseOn: false), Rows(false, false) })
        {
            Assert.Equal(4, SetupWatch.Bones(rows, LegRules.Ticks(Pair(700), listed: false)).Count);
            Assert.Equal(2, SetupWatch.Bones(rows, LegRules.Ticks(Pair(700), listed: true)).Count);
        }
        // a row the rule does not name keeps its own tick
        Assert.Equal(2, SetupWatch.Bones(Rows(), LegRules.Ticks(Rule(700), listed: true)).Count);
        Assert.Empty(SetupWatch.Bones(Rows(baseOn: false), LegRules.Ticks(Rule(700), listed: true)));
    }

    [Fact]
    public void A_later_template_that_holds_a_bone_untouched_hides_an_earlier_edit_of_it()
    {
        var rows = Rows();
        rows[1] = rows[1] with { Bones = new[] { Scaled("j_sebo_a", 1, 1, 1) } };
        Assert.Equal(new[] { "j_mune_l scale" }, SetupWatch.Bones(rows).Keys);
    }

    [Fact]
    public void Bones_read_from_templates_and_from_the_handed_out_profile_agree()
    {
        var handedOut = "{\"Bones\":{\"j_sebo_a\":{\"Scaling\":{\"X\":1.0,\"Y\":0.9,\"Z\":0.8}},\"j_mune_l\":{\"Scaling\":{\"X\":1.1,\"Y\":1.3,\"Z\":1.2}},"
                        + "\"j_kosi\":{\"Translation\":{\"Y\":0.02},\"Scaling\":{\"X\":1.0,\"Y\":1.1,\"Z\":1.0},\"ChildScaling\":{\"X\":1.0,\"Y\":1.0,\"Z\":1.0}}}}";
        Assert.Equal(SetupWatch.Bones(handedOut), SetupWatch.Bones(Rows()));

        // what a float holds for 1.1 and 0.02 reads as the number typed
        var floats = new List<SetupTemplate> { new(Hips, "Tall with hips", true, new[] { Moved("j_kosi", 0, (double)0.02f, 0, (double)1.1f) }) };
        Assert.Equal(new Dictionary<string, string> { ["j_kosi position"] = "0 0.02 0", ["j_kosi scale"] = "1 1.1 1" }, SetupWatch.Bones(floats));

        var switches = new List<SetupTemplate>
        {
            new(Base, "Tall", true, new[] { new SetupBone("j_kosi", Zero, new[] { 0.5, 0, 0 }, One, new[] { 0.9, 1, 1 }, false, true, false, true) }),
        };
        var asText = "{\"Bones\":{\"j_kosi\":{\"Rotation\":{\"X\":0.5},\"Scaling\":{\"X\":1.0,\"Y\":1.0,\"Z\":1.0},\"ChildScaling\":{\"X\":0.9,\"Y\":1.0,\"Z\":1.0},"
                     + "\"PropagateRotation\":true,\"ChildScaleIndependent\":true}}}";
        Assert.Equal(SetupWatch.Bones(asText), SetupWatch.Bones(switches));
        Assert.Equal(4, SetupWatch.Bones(switches).Count);
    }

    [Fact]
    public void The_bar_names_the_ticked_rows()
    {
        Assert.Equal("Tall with hips", SetupWatch.Label(Rows(baseOn: false)));
        Assert.Equal("Tall", SetupWatch.Label(Rows(hipsOn: false)));
        Assert.Equal("Tall + Tall with hips", SetupWatch.Label(Rows()));
        Assert.Null(SetupWatch.Label(Rows(false, false)));
    }

    [Fact]
    public void A_setup_with_a_rule_reads_back_whole_and_one_of_the_first_format_has_none()
    {
        var (snapshot, error) = SetupWatch.FromJson(SetupWatch.ToJson(Snapshot(Pair(700))));
        Assert.Null(error);
        Assert.True(LegRules.Same(Pair(700), snapshot!.Rule));
        Assert.Equal(2, snapshot.BonesListed!.Count);
        Assert.Empty(SetupWatch.Differences(Snapshot(Pair(700)), snapshot));

        var first = SetupWatch.FromJson("{\"Version\":1,\"Bones\":{\"j_kosi scale\":\"1 1.1 1\"},\"BonesListed\":{}}").Snapshot!;
        Assert.Null(first.Rule);
        Assert.Null(first.BonesListed);
    }

    [Fact]
    public void A_saved_rule_that_is_broken_or_lacks_its_second_body_is_refused()
    {
        var whole = SetupWatch.ToJson(Snapshot(Rule(700)));
        Assert.Equal("a part of it is missing", SetupWatch.FromJson(whole.Replace("\"BonesListed\": {", "\"BonesGone\": {")).Error);
        Assert.Equal("its leg gear rule cannot be used: it names no template", SetupWatch.FromJson(whole.Replace(Hips, "hips")).Error);
        Assert.Equal("it is format 3, this build reads 2", SetupWatch.FromJson(whole.Replace("\"Version\": 2", "\"Version\": 3")).Error);
        Assert.Equal("it is format 0, this build reads 2", SetupWatch.FromJson(whole.Replace("\"Version\": 2", "\"Version\": 0")).Error);
    }

    [Fact]
    public void With_a_rule_on_both_sides_both_bodies_are_compared_and_a_shared_edit_is_said_once()
    {
        var saved = Snapshot(Pair(700));
        // whichever rows are ticked right now, the two bodies are the same
        foreach (var rows in new[] { Rows(hipsOn: false), Rows(baseOn: false), Rows(false, false) })
            Assert.Empty(SetupWatch.Differences(saved, Snapshot(Pair(700), rows)));

        var chest = Rows();
        chest[0] = chest[0] with { Bones = new[] { Scaled("j_sebo_a", 1, 0.9, 0.8), Scaled("j_mune_l", 1.4, 1.3, 1.2) } };
        chest[1] = chest[1] with { Bones = new[] { Scaled("j_sebo_a", 1, 0.9, 0.8), Scaled("j_mune_l", 1.4, 1.3, 1.2), Moved("j_kosi", 0, 0.02, 0, 1.1) } };
        Assert.Equal(new[] { "Customize+ j_mune_l scale is 1.4 1.3 1.2, was 1.1 1.3 1.2" }, SetupWatch.Differences(saved, Snapshot(Pair(700), chest)));

        var hips = Rows();
        hips[1] = hips[1] with { Bones = new[] { Scaled("j_sebo_a", 1, 0.9, 0.8), Scaled("j_mune_l", 1.1, 1.3, 1.2), Moved("j_kosi", 0, 0.02, 0, 1.3) } };
        Assert.Equal(new[] { "Customize+ j_kosi scale is 1 1.3 1, was 1 1.1 1 (under other leg gear)" }, SetupWatch.Differences(saved, Snapshot(Pair(700), hips)));

        var onlyBase = Rows();
        onlyBase[0] = onlyBase[0] with { Bones = new[] { Scaled("j_sebo_a", 1, 0.9, 0.8) } };
        Assert.Equal(new[] { "Customize+ no longer sets j_mune_l scale (was 1.1 1.3 1.2) (under 2B-shaped leg gear)" },
            SetupWatch.Differences(saved, Snapshot(Pair(700), onlyBase)));

        Assert.Equal(new[] { "the leg gear rule lists leg models 12, 700, was 700" }, SetupWatch.Differences(saved, Snapshot(Pair(700, 12))));
    }

    [Fact]
    public void A_rule_without_a_second_template_leaves_the_other_rows_as_they_are_ticked()
    {
        var saved = Snapshot(Rule(700));
        Assert.Equal(4, saved.Bones.Count);
        Assert.Equal(2, saved.BonesListed!.Count);
        Assert.Empty(SetupWatch.Differences(saved, Snapshot(Rule(700), Rows(hipsOn: false))));
        // the first row unticked by hand leaves nothing under the listed leg gear, and that is a change
        Assert.Equal(new[]
            {
                "Customize+ no longer sets j_mune_l scale (was 1.1 1.3 1.2) (under 2B-shaped leg gear)",
                "Customize+ no longer sets j_sebo_a scale (was 1 0.9 0.8) (under 2B-shaped leg gear)",
            },
            SetupWatch.Differences(saved, Snapshot(Rule(700), Rows(baseOn: false))));
    }

    [Fact]
    public void A_rule_added_or_switched_off_names_itself_and_only_bones_that_fit_neither_body()
    {
        var plain = Snapshot(null, Rows(hipsOn: false));
        var added = new[] { "a leg gear rule is on (leg models: 700), none was", "the rule's two bodies: 3 bone(s) edited under other leg gear, 2 under 2B-shaped leg gear" };
        Assert.Equal(added, SetupWatch.Differences(plain, Snapshot(Pair(700))));
        Assert.Equal(added, SetupWatch.Differences(Snapshot(null), Snapshot(Pair(700))));

        var saved = Snapshot(Pair(700));
        Assert.Equal(new[] { "the leg gear rule is off or gone, it was on" }, SetupWatch.Differences(saved, Snapshot(null)));
        Assert.Equal(new[] { "the leg gear rule is off or gone, it was on" }, SetupWatch.Differences(saved, Snapshot(null, Rows(hipsOn: false))));

        var edited = Rows(hipsOn: false);
        edited[0] = edited[0] with { Bones = new[] { Scaled("j_sebo_a", 1, 0.9, 0.8), Scaled("j_mune_l", 1.5, 1.3, 1.2) } };
        Assert.Equal(new[] { "the leg gear rule is off or gone, it was on", "Customize+ j_mune_l scale is 1.5 1.3 1.2, was 1.1 1.3 1.2" },
            SetupWatch.Differences(saved, Snapshot(null, edited)));
    }

    [Fact]
    public void A_rule_that_did_not_take_reads_as_changed_and_is_waited_out_after_a_login()
    {
        var saved = Snapshot(Pair(700));
        var fault = LegRules.NotApplied(new[] { ("Tall with hips", true) }, 700, null);
        var reading = new SetupReading(Snapshot(Pair(700)), SetupPart.All, Array.Empty<string>()) { RuleFault = fault };
        var (verdict, lines) = SetupWatch.Judge(saved, reading, settling: false);
        Assert.Equal(SetupVerdict.Changed, verdict);
        Assert.Equal(new[] { fault }, lines);
        Assert.Equal(SetupVerdict.Checking, SetupWatch.Judge(saved, reading, settling: true).Verdict);
        Assert.Equal(SetupVerdict.Ok, SetupWatch.Judge(saved, reading with { RuleFault = null }, settling: false).Verdict);
    }

    [Fact]
    public void A_rule_kept_but_not_carried_out_is_not_called_gone()
    {
        // the look could not fit the rule to the profile in use: the rule stands, its second body is not known
        var now = Snapshot(null);
        now.Rule = Pair(700);
        var why = LegRules.NotCarriedOut(LegRules.OtherProfile);
        Assert.Equal("the leg gear rule is not carried out: it is for another Customize+ profile than the one in use", why);
        var reading = new SetupReading(now, SetupPart.All, new[] { why });
        var (verdict, lines) = SetupWatch.Judge(Snapshot(Pair(700)), reading, settling: false);
        Assert.Equal(SetupVerdict.Unknown, verdict);
        Assert.Equal(new[] { why }, lines);
        // right after a login the same reason is waited out, and never passed as fine
        var early = new SetupReading(now, SetupPart.All, Array.Empty<string>()) { RuleFault = why };
        Assert.Equal(SetupVerdict.Checking, SetupWatch.Judge(Snapshot(Pair(700)), early, settling: true).Verdict);
    }

    [Fact]
    public void The_summary_of_a_setup_names_its_rule_and_both_bodies()
    {
        var summary = SetupWatch.Summary(Snapshot(Pair(700, 12)));
        Assert.EndsWith("leg gear rule on (leg models: 12, 700)", summary);
        Assert.Contains("Customize+ profile on with 3 bone(s) edited, 2 under 2B-shaped leg gear", summary);
        Assert.DoesNotContain("leg gear", SetupWatch.Summary(Snapshot(null)));
    }

    [Fact]
    public void The_file_and_the_log_lines_carry_no_name()
    {
        Assert.Equal("legs-0040000000ABCDEF.json", LegRules.FileName(0x0040000000ABCDEF));
        Assert.Equal($"legs: rule on: in profile {Profile} template {Hips} is ticked, and template {Base} while leg model 12, 700 is drawn", LegRules.LoadedTrace(Pair(700, 12)));
        Assert.Equal($"legs: rule off: in profile {Profile} template {Hips} is ticked, and none while leg model 700 is drawn", LegRules.LoadedTrace(Rule(700) with { On = false }));
        Assert.Equal($"legs: rule on: in profile {Profile} template {Hips} is ticked, and the same one while leg model 700 is drawn", LegRules.LoadedTrace(Both(700)));
        Assert.Equal("legs: model 700 drawn (listed), rows set for it (leg gear changed; code 0)", LegRules.SwitchTrace(700, true, "leg gear changed", 0));
    }

    [Fact]
    public void A_template_picked_with_no_rule_makes_one_that_is_switched_off()
    {
        var made = LegRules.Picked(null, Profile, Hips);
        Assert.False(made.On);
        Assert.Equal((Profile, Hips, ""), (made.Profile, made.Template, made.Listed));
        Assert.Empty(made.Models);
        Assert.Null(LegRules.Fault(made));
    }

    [Fact]
    public void A_template_picked_on_a_live_rule_keeps_it_on_with_its_leg_gear()
    {
        var third = "44444444-4444-4444-4444-444444444444";
        var picked = LegRules.Picked(Pair(700), Profile, third);
        Assert.True(picked.On);
        Assert.Equal((third, Base), (picked.Template, picked.Listed));
        Assert.Equal(new[] { 700 }, picked.Models);
    }

    [Fact]
    public void A_pick_in_the_first_dropdown_changes_that_slot_only_also_when_it_picks_the_template_of_the_second()
    {
        var picked = LegRules.Picked(Pair(700), Profile, Base);
        Assert.Equal((Base, Base), (picked.Template, picked.Listed));
        Assert.Null(LegRules.Fault(picked));
        Assert.True(LegRules.OneTemplate(picked));
        Assert.Equal(new[] { Hips }, LegRules.Dropped(Pair(700), picked));
        // ids are told apart by value, not by spelling
        var upper = LegRules.Picked(Pair(700), Profile.ToUpperInvariant(), Base.ToUpperInvariant());
        Assert.Equal((Base, Base), (upper.Template, upper.Listed));
        var other = LegRules.Picked(Pair(700), Profile, Strong);
        Assert.Equal((Strong, Base), (other.Template, other.Listed));
        Assert.Equal((Strong, ""), (LegRules.Picked(Rule(700), Profile, Strong).Template, LegRules.Picked(Rule(700), Profile, Strong).Listed));
    }

    [Fact]
    public void A_rule_moved_to_another_profile_starts_switched_off_and_keeps_its_leg_gear()
    {
        var other = "55555555-5555-5555-5555-555555555555";
        Assert.Null(LegRules.Fitting(Pair(700), other));
        Assert.NotNull(LegRules.Fitting(Pair(700), Profile.ToUpperInvariant()));
        Assert.Null(LegRules.Fitting(null, Profile));
        Assert.Null(LegRules.Fitting(Pair(700), null));
        var moved = LegRules.Picked(Pair(700), other, Hips);
        Assert.False(moved.On);
        Assert.Equal((other, Hips, ""), (moved.Profile, moved.Template, moved.Listed));
        Assert.Equal(new[] { 700 }, moved.Models);
    }

    [Fact]
    public void A_template_the_rule_is_moved_off_is_let_go_of()
    {
        var third = "44444444-4444-4444-4444-444444444444";
        Assert.Equal(new[] { Hips }, LegRules.Dropped(Pair(700), LegRules.Picked(Pair(700), Profile, third)));
        Assert.Equal(new[] { Base }, LegRules.Dropped(Pair(700), Pair(700) with { Listed = third }));
        Assert.Equal(new[] { Base }, LegRules.Dropped(Pair(700), Rule(700)));
        Assert.Equal(new[] { Hips, Base }, LegRules.Dropped(Pair(700), Rule(700) with { Template = third }));
        Assert.Equal(new[] { Hips }, LegRules.Dropped(Pair(700) with { Template = Hips.ToUpperInvariant() }, Pair(700) with { Template = third.ToUpperInvariant() }));
    }

    [Fact]
    public void A_rule_that_keeps_its_templates_lets_go_of_none()
    {
        Assert.Empty(LegRules.Dropped(Pair(700), Pair(700)));
        Assert.Empty(LegRules.Dropped(Pair(700), LegRules.With(Pair(700), 12)));
        Assert.Empty(LegRules.Dropped(Rule(700), Pair(700)));
        Assert.Empty(LegRules.Dropped(Pair(700) with { Profile = Profile.ToUpperInvariant() }, Pair(700)));
    }

    [Fact]
    public void A_rule_that_is_new_removed_or_moved_to_another_profile_lets_go_of_nothing_and_one_that_is_off_still_does()
    {
        var third = "44444444-4444-4444-4444-444444444444";
        var other = "55555555-5555-5555-5555-555555555555";
        Assert.Empty(LegRules.Dropped(Pair(700), null));
        Assert.Empty(LegRules.Dropped(null, Pair(700)));
        Assert.Empty(LegRules.Dropped(Pair(700), LegRules.Picked(Pair(700), other, third)));
        Assert.Empty(LegRules.Dropped(Pair(700), Pair(700) with { Profile = other, Template = third }));
        // off: unticking waits for the switch, but what was let go of is known
        Assert.Equal(new[] { Hips, Base }, LegRules.Dropped(Pair(700), Rule(700) with { Template = third, On = false }));
        Assert.Equal(new[] { Hips, Base }, LegRules.Dropped(Pair(700) with { On = false }, Rule(700) with { Template = third }));
        Assert.Empty(LegRules.Dropped(Pair(700), Pair(700) with { On = false }));
    }

    [Fact]
    public void A_row_that_could_not_be_let_go_of_is_named_with_the_reason()
    {
        Assert.Equal("the leg gear rule no longer names \"Tall with hips\", but could not untick it (Customize+ answered code 2); untick it in Customize+",
            LegRules.NotLetGo(new[] { ("Tall with hips", "Customize+ answered code 2") }));
        Assert.Equal("the leg gear rule no longer names \"Tall with hips\" and \"Tall\", but could not untick them (Customize+ answered code 2); untick them in Customize+",
            LegRules.NotLetGo(new[] { ("Tall with hips", "Customize+ answered code 2"), ("Tall", "Customize+ answered code 2") }));
        Assert.Equal($"legs: template {Hips} unticked, the rule no longer names it (code 0)", LegRules.LetGoTrace(Hips, null, 0));
        Assert.Equal($"legs: template {Hips} is still ticked though the rule no longer names it (Customize+ answered code 2; code 2)",
            LegRules.LetGoTrace(Hips, "Customize+ answered code 2", 2));
    }

    private static SetupTemplate Row(string id, string name) => new(id, name, false, new[] { Scaled("j_sebo_a", 1, 0.9, 0.8) });

    private static SetupTemplate Empty(string id, string name) => new(id, name, false, Array.Empty<SetupBone>());

    // the plain pair, the same pair at two strengths, a strength with only one of the two, and a template of another family
    private static List<SetupTemplate> Family() => new()
    {
        Row(Base, "Tall"),
        Row(Hips, "Tall with hips"),
        Row("44444444-4444-4444-4444-444444444444", "Tall with hips (x1.5)"),
        Row("55555555-5555-5555-5555-555555555555", "Tall (x1.5)"),
        Row("66666666-6666-6666-6666-666666666666", "Tall with hips (x10)"),
        Row("77777777-7777-7777-7777-777777777777", "Tall (x10)"),
        Row("88888888-8888-8888-8888-888888888888", "Tall with hips (x2)"),
        Row("99999999-9999-9999-9999-999999999999", "Short (x1.5)"),
    };

    [Fact]
    public void A_template_name_splits_into_its_stem_and_its_ending_in_brackets()
    {
        Assert.Equal(("Tall", "x1.5"), LegRules.Tagged("Tall (x1.5)"));
        Assert.Equal(("Tall with hips", "x1.5"), LegRules.Tagged(" Tall with hips(x1.5) "));
        Assert.Equal(("Tall", ""), LegRules.Tagged("Tall"));
        Assert.Equal(("[old] Tall (a)", "b"), LegRules.Tagged("[old] Tall (a) (b)"));
        Assert.Equal(("(x1.5)", ""), LegRules.Tagged("(x1.5)"));
        Assert.Equal(("Tall (x1.5", ""), LegRules.Tagged("Tall (x1.5"));
        Assert.Equal(("Tall ()", ""), LegRules.Tagged("Tall ()"));
        Assert.Equal(("Tall", "a (b)"), LegRules.Tagged("Tall (a (b))"));
        Assert.Equal(("Tall (x1.5))", ""), LegRules.Tagged("Tall (x1.5))"));
    }

    [Fact]
    public void The_sets_offered_are_the_endings_both_of_the_rules_templates_have()
    {
        var (tags, chosen) = LegRules.Sets(Family(), Pair(700));
        Assert.Equal(new[] { "", "x1.5", "x10" }, tags);
        Assert.Equal(0, chosen);
        var strong = LegRules.InSet(Family(), Pair(700), "x1.5")!;
        Assert.Equal(("44444444-4444-4444-4444-444444444444", "55555555-5555-5555-5555-555555555555"), (strong.Template, strong.Listed));
        Assert.True(strong.On);
        Assert.Equal(new[] { 700 }, strong.Models);
        Assert.Equal(1, LegRules.Sets(Family(), strong).Chosen);
        Assert.Equal(new[] { Hips, Base }, LegRules.Dropped(Pair(700), strong));
        Assert.True(LegRules.Same(Pair(700), LegRules.InSet(Family(), strong, "")));
        Assert.Null(LegRules.InSet(Family(), Pair(700), "x2"));
        Assert.Null(LegRules.InSet(Family(), Pair(700), "x3"));
    }

    [Fact]
    public void A_rule_with_one_template_is_offered_every_ending_that_template_has()
    {
        var (tags, chosen) = LegRules.Sets(Family(), Rule(700));
        Assert.Equal(new[] { "", "x1.5", "x2", "x10" }, tags);
        Assert.Equal(0, chosen);
        Assert.Equal("88888888-8888-8888-8888-888888888888", LegRules.InSet(Family(), Rule(700), "X2")!.Template);
    }

    [Fact]
    public void No_set_is_in_use_when_the_two_templates_differ_in_their_endings_or_one_is_gone()
    {
        var mixed = Pair(700) with { Template = "44444444-4444-4444-4444-444444444444" };
        Assert.Equal(-1, LegRules.Sets(Family(), mixed).Chosen);
        Assert.Equal(new[] { "", "x1.5", "x10" }, LegRules.Sets(Family(), mixed).Tags);
        Assert.Empty(LegRules.Sets(Family(), Pair(700) with { Listed = "12121212-1212-1212-1212-121212121212" }).Tags);
        Assert.Empty(LegRules.Sets(Rows(), Rule(700) with { Template = "12121212-1212-1212-1212-121212121212" }).Tags);
        // two templates of one name: that ending is not offered
        var twice = Family();
        twice.Add(Row("abababab-abab-abab-abab-abababababab", "Tall (x1.5)"));
        Assert.Equal(new[] { "", "x10" }, LegRules.Sets(twice, Pair(700)).Tags);
    }

    [Fact]
    public void The_set_in_use_is_shown_even_when_a_namesake_keeps_it_from_being_picked()
    {
        var doubled = Family();
        doubled.Add(Row("abababab-abab-abab-abab-abababababab", "Tall with hips"));
        var (tags, chosen) = LegRules.Sets(doubled, Pair(700));
        Assert.Equal(new[] { "", "x1.5", "x10" }, tags);
        Assert.Equal(0, chosen);
        Assert.Null(LegRules.InSet(doubled, Pair(700), ""));
        var strong = LegRules.InSet(doubled, Pair(700), "x1.5")!;
        Assert.Equal(new[] { "x1.5", "x10" }, LegRules.Sets(doubled, strong).Tags);
    }

    [Fact]
    public void A_set_of_two_templates_never_names_one_for_both_cases()
    {
        var rows = new List<SetupTemplate> { Row(Base, "Tall (a)"), Row(Hips, "Tall (b)") };
        var rule = Pair(700);
        Assert.Null(LegRules.InSet(rows, rule, "a"));
        Assert.Null(LegRules.InSet(rows, rule, "b"));
        Assert.Empty(LegRules.Sets(rows, rule).Tags);
    }

    [Fact]
    public void A_rule_that_names_one_template_for_both_is_offered_that_templates_endings_and_stays_one()
    {
        var (tags, chosen) = LegRules.Sets(Family(), Both(700));
        Assert.Equal(new[] { "", "x1.5", "x2", "x10" }, tags);
        Assert.Equal(0, chosen);
        var strong = LegRules.InSet(Family(), Both(700), "x1.5")!;
        Assert.Equal((Strong, Strong), (strong.Template, strong.Listed));
        Assert.Null(LegRules.Fault(strong));
        Assert.Equal(1, LegRules.Sets(Family(), strong).Chosen);
        Assert.Equal(new[] { "Unchanged", "Plain", "x1.5", "x2", "x10" }, Labels(WithLone(), Both(700)));
        Assert.Equal(1, LegRules.SetList(WithLone(), Both(700)).Chosen);
    }

    [Fact]
    public void Leg_gear_stays_in_the_order_it_was_added_and_can_be_moved()
    {
        var rule = LegRules.With(LegRules.With(Rule(700), 12), 300);
        Assert.Equal(new[] { 700, 12, 300 }, rule.Models);
        Assert.Equal(new[] { 12, 700, 300 }, LegRules.Moved(rule, 12, -1).Models);
        Assert.Equal(new[] { 700, 300, 12 }, LegRules.Moved(rule, 12, 1).Models);
        Assert.Equal(new[] { 700, 12, 300 }, LegRules.Moved(rule, 700, -1).Models);
        Assert.Equal(new[] { 700, 12, 300 }, LegRules.Moved(rule, 300, 1).Models);
        Assert.Equal(new[] { 700, 12, 300 }, LegRules.Moved(rule, 55, 1).Models);
        var (back, error) = LegRules.FromJson(LegRules.ToJson(rule));
        Assert.Null(error);
        Assert.Equal(new[] { 700, 12, 300 }, back!.Models);
    }

    [Fact]
    public void The_order_of_the_leg_gear_is_no_change_to_the_rule()
    {
        var rule = LegRules.With(Rule(700), 12);
        var moved = LegRules.Moved(rule, 12, -1);
        Assert.True(LegRules.Same(rule, moved));
        Assert.Empty(LegRules.Changes(rule, moved));
        Assert.Equal("12, 700", LegRules.Models(moved));
        Assert.Single(LegRules.Changes(rule, LegRules.With(rule, 300)));
        // a rule saved by a build that sorted the list
        Assert.Empty(LegRules.Changes(rule with { Models = new List<int> { 12, 700 } }, rule));
    }

    [Fact]
    public void The_dropdowns_offer_the_profiles_templates_in_order()
    {
        var (ids, chosen) = LegRules.Choices(Rows(), Pair(700), listed: false);
        Assert.Equal(new[] { Base, Hips }, ids);
        Assert.Equal(1, chosen);
        Assert.Equal(-1, LegRules.Choices(Rows(), null, listed: false).Chosen);

        // for listed leg gear: nothing first, and the rule's own template among the others
        var (others, other) = LegRules.Choices(Rows(), Pair(700), listed: true);
        Assert.Equal(new[] { "", Base, Hips }, others);
        Assert.Equal(1, other);
        Assert.Equal(0, LegRules.Choices(Rows(), Rule(700), listed: true).Chosen);
        Assert.Equal(2, LegRules.Choices(Rows(), Both(700), listed: true).Chosen);
        Assert.Empty(LegRules.Choices(Rows(), null, listed: true).Ids);
    }

    [Fact]
    public void A_template_that_left_the_profile_is_no_choice_in_use()
    {
        var gone = "66666666-6666-6666-6666-666666666666";
        Assert.Equal(-1, LegRules.Choices(Rows(), Rule(700) with { Template = gone }, listed: false).Chosen);
        Assert.Equal(-1, LegRules.Choices(Rows(), Rule(700) with { Listed = gone }, listed: true).Chosen);
    }

    private const string Lone = "abababab-abab-abab-abab-abababababab";
    private const string Lone2 = "cdcdcdcd-cdcd-cdcd-cdcd-cdcdcdcdcdcd";
    private const string Strong = "44444444-4444-4444-4444-444444444444";
    private const string StrongListed = "55555555-5555-5555-5555-555555555555";
    private const string Gone = "12121212-1212-1212-1212-121212121212";

    // the family, a template without edits, and a template with edits that belongs to no set
    private static List<SetupTemplate> WithLone() =>
        Family().Append(Empty(Lone, "Unchanged")).Append(Row("efefefef-efef-efef-efef-efefefefefef", "Face")).ToList();

    private static List<string> Labels(IReadOnlyList<SetupTemplate> rows, LegRule rule) => LegRules.SetList(rows, rule).Sets.ConvertAll(set => set.Label);

    private static LegRule StrongPair => Pair(700) with { Template = Strong, Listed = StrongListed };

    [Fact]
    public void A_template_changes_nothing_when_no_bone_of_it_is_past_what_customize_applies()
    {
        Assert.True(LegRules.Unedited(Empty(Lone, "Unchanged")));
        Assert.True(LegRules.Unedited(new SetupTemplate(Lone, "Unchanged", false, new[] { Scaled("j_kosi", 1, 1, 1.000001) })));
        Assert.False(LegRules.Unedited(new SetupTemplate(Lone, "Unchanged", false, new[] { Scaled("j_kosi", 1, 1, 1.001) })));
        Assert.False(LegRules.Unedited(new SetupTemplate(Lone, "Unchanged", false, new[] { Moved("j_kosi", 0, 0.001, 0, 1) })));
        Assert.False(LegRules.Unedited(Row(Hips, "Tall with hips")));
        SetupTemplate Turned(double degrees) => new(Lone, "Unchanged", false, new[] { new SetupBone("j_kosi", Zero, new[] { 0, 0, degrees }, One, One, false, false, false, false) });
        Assert.True(LegRules.Unedited(Turned(0.05)));
        Assert.False(LegRules.Unedited(Turned(0.2)));
        Assert.False(LegRules.Unedited(Turned(double.NaN)));
        SetupTemplate Child(bool own) => new(Lone, "Unchanged", false, new[] { new SetupBone("j_kosi", Zero, Zero, One, new[] { 1, 1.2, 1 }, false, false, false, own) });
        Assert.True(LegRules.Unedited(Child(false)));
        Assert.False(LegRules.Unedited(Child(true)));
    }

    [Fact]
    public void A_profile_in_which_no_template_has_an_edit_offers_none_as_the_one_without()
    {
        var rows = new List<SetupTemplate> { Empty(Base, "Tall"), Empty(Hips, "Tall with hips"), Empty(Lone, "Unchanged") };
        Assert.Equal(new[] { "Plain" }, Labels(rows, Pair(700)));
    }

    [Fact]
    public void A_template_without_edits_that_is_a_member_of_a_set_stays_one()
    {
        var rows = WithLone().Select(row => row.Id == StrongListed ? Empty(StrongListed, row.Name) : row).ToList();
        Assert.Equal(new[] { "Unchanged", "Plain", "x1.5", "x10" }, Labels(rows, Pair(700)));
    }

    [Fact]
    public void Every_choice_is_one_entry_the_template_without_edits_first_then_the_sets_in_order()
    {
        var (sets, chosen) = LegRules.SetList(WithLone(), Pair(700, 701) with { On = false });
        Assert.Equal(new[] { "Unchanged", "Plain", "x1.5", "x10" }, sets.ConvertAll(set => set.Label));
        Assert.Equal(1, chosen);
        Assert.Equal((Lone, Lone), (sets[0].Rule.Template, sets[0].Rule.Listed));
        Assert.Null(LegRules.Fault(sets[0].Rule));
        Assert.Equal((Strong, StrongListed), (sets[2].Rule.Template, sets[2].Rule.Listed));
        Assert.All(sets, set =>
        {
            Assert.Equal((false, Profile), (set.Rule.On, set.Rule.Profile));
            Assert.Equal(new[] { 700, 701 }, set.Rule.Models);
        });
        Assert.Equal(2, LegRules.SetList(WithLone(), StrongPair).Chosen);
    }

    [Fact]
    public void A_template_with_edits_that_belongs_to_no_set_is_no_choice()
    {
        Assert.DoesNotContain("Face", Labels(WithLone(), Pair(700)));
        Assert.DoesNotContain("Short (x1.5)", Labels(WithLone(), Pair(700)));
    }

    [Fact]
    public void A_rule_with_one_template_keeps_its_sets_whether_its_name_has_an_ending_or_not()
    {
        var expected = new[] { "Unchanged", "Plain", "x1.5", "x2", "x10" };
        Assert.Equal(expected, Labels(WithLone(), Rule(700)));
        Assert.Equal(1, LegRules.SetList(WithLone(), Rule(700)).Chosen);
        Assert.Equal(expected, Labels(WithLone(), Rule(700) with { Template = Strong }));
        Assert.Equal(2, LegRules.SetList(WithLone(), Rule(700) with { Template = Strong }).Chosen);
    }

    [Fact]
    public void While_the_template_without_edits_is_in_use_the_sets_are_those_of_the_templates_before_it()
    {
        var bare = Rule(700) with { Template = Lone, FamilyTemplate = Strong, FamilyListed = StrongListed };
        var (sets, chosen) = LegRules.SetList(WithLone(), bare);
        Assert.Equal(new[] { "Unchanged", "Plain", "x1.5", "x10" }, sets.ConvertAll(set => set.Label));
        Assert.Equal(0, chosen);
        Assert.Equal((Hips, Base), (sets[1].Rule.Template, sets[1].Rule.Listed));
        Assert.Equal((Strong, StrongListed), (sets[2].Rule.Template, sets[2].Rule.Listed));
        Assert.Equal(new[] { "Unchanged" }, Labels(WithLone(), Rule(700) with { Template = Lone }));
        Assert.Equal(new[] { "Unchanged" }, Labels(WithLone(), bare with { FamilyTemplate = Gone }));
    }

    [Fact]
    public void The_template_without_edits_is_one_choice_whether_the_rule_names_it_for_both_or_nothing_beside_it()
    {
        var rows = WithLone();
        var both = LegRules.Remembering(StrongPair, LegRules.SetList(rows, StrongPair).Sets[0].Rule, rows);
        Assert.Equal((Lone, Lone, Strong, StrongListed), (both.Template, both.Listed, both.FamilyTemplate, both.FamilyListed));
        var nothing = both with { Listed = "" };
        foreach (var rule in new[] { both, nothing })
        {
            var (sets, chosen) = LegRules.SetList(rows, rule);
            Assert.Equal(new[] { "Unchanged", "Plain", "x1.5", "x10" }, sets.ConvertAll(set => set.Label));
            Assert.Equal(0, chosen);
            Assert.Equal(Hips, LegRules.Step(sets, chosen, 1)!.Template);
            Assert.Equal("x1.5", LegRules.BackLabel(rows, rule));
        }
    }

    [Fact]
    public void A_set_whose_template_has_no_edits_and_has_nothing_beside_it_is_named_for_both_and_shows_as_in_use()
    {
        var rows = Family().Select(row => row.Id == Hips ? Empty(Hips, row.Name) : row).ToList();
        var strong = Rule(700) with { Template = Strong };
        var labels = new[] { "Plain", "x1.5", "x2", "x10" };
        var (sets, chosen) = LegRules.SetList(rows, strong);
        Assert.Equal(labels, sets.ConvertAll(set => set.Label));
        Assert.Equal(1, chosen);
        Assert.Equal((Hips, Hips), (sets[0].Rule.Template, sets[0].Rule.Listed));
        Assert.Equal((Strong, ""), (sets[1].Rule.Template, sets[1].Rule.Listed));
        var plain = LegRules.Remembering(strong, sets[0].Rule, rows);
        Assert.Equal((Strong, ""), (plain.FamilyTemplate, plain.FamilyListed));
        foreach (var form in new[] { plain, plain with { Listed = "" } })
        {
            var (again, at) = LegRules.SetList(rows, form);
            Assert.Equal(labels, again.ConvertAll(set => set.Label));
            Assert.Equal(0, at);
            Assert.Equal(Strong, LegRules.Step(again, at, 1)!.Template);
            Assert.Equal("x1.5", LegRules.BackLabel(rows, form));
        }
        Assert.Equal("Plain", LegRules.BackLabel(rows, LegRules.Remembering(plain, LegRules.Back(rows, plain)!, rows)));
    }

    [Fact]
    public void A_move_between_two_forms_of_one_body_keeps_the_way_back_and_the_sets()
    {
        var rows = WithLone();
        var old = LegRules.Remembering(StrongPair, StrongPair with { Template = Lone, Listed = "" }, rows);
        var both = LegRules.Remembering(old, old with { Listed = Lone }, rows);
        Assert.Equal((Strong, StrongListed, Strong, StrongListed), (both.BeforeTemplate, both.BeforeListed, both.FamilyTemplate, both.FamilyListed));
        Assert.Equal("x1.5", LegRules.BackLabel(rows, both));
        var nothing = LegRules.Remembering(both, both with { Listed = "" }, rows);
        Assert.Equal((Strong, StrongListed, Strong, StrongListed), (nothing.BeforeTemplate, nothing.BeforeListed, nothing.FamilyTemplate, nothing.FamilyListed));
        // with edits the two are different bodies, so the move is a change of templates
        var edited = LegRules.Remembering(Rule(700), Both(700), rows);
        Assert.Equal((Hips, ""), (edited.BeforeTemplate, edited.BeforeListed));
        var back = LegRules.Back(rows, edited)!;
        Assert.Equal((Hips, ""), (back.Template, back.Listed));
    }

    [Fact]
    public void The_two_forms_of_a_template_without_edits_are_two_rules_to_a_saved_setup()
    {
        var nothing = Rule(700) with { Template = Lone };
        var both = nothing with { Listed = Lone };
        Assert.False(LegRules.Same(nothing, both));
        Assert.Equal(new[] { "the leg gear rule ticks another template under 2B-shaped leg gear" }, LegRules.Changes(nothing, both));
        var (sets, chosen) = LegRules.SetList(WithLone(), nothing);
        Assert.Equal(0, chosen);
        Assert.False(LegRules.Same(sets[chosen].Rule, nothing));
        Assert.True(LegRules.Same(sets[chosen].Rule, both));
    }

    [Fact]
    public void The_way_back_to_a_template_without_edits_names_it_for_both_and_is_none_when_that_is_the_body_in_use()
    {
        var rows = WithLone();
        var old = StrongPair with { BeforeTemplate = Lone, BeforeListed = "" };
        var back = LegRules.Back(rows, old)!;
        Assert.Equal((Lone, Lone), (back.Template, back.Listed));
        Assert.Equal("Unchanged", LegRules.BackLabel(rows, old));
        Assert.Null(LegRules.Back(rows, Rule(700) with { Template = Lone, Listed = Lone, BeforeTemplate = Lone, BeforeListed = "" }));
        Assert.Null(LegRules.Back(rows, Rule(700) with { Template = Lone, Listed = "", BeforeTemplate = Lone, BeforeListed = Lone }));
        // with edits, nothing beside the template is another body than the template for both
        var edited = LegRules.Back(rows, Rule(700) with { Template = Strong, Listed = Strong, BeforeTemplate = Strong, BeforeListed = "" })!;
        Assert.Equal((Strong, ""), (edited.Template, edited.Listed));
    }

    [Fact]
    public void Templates_whose_names_lead_to_no_set_keep_the_sets_of_the_last_ones_whose_names_did()
    {
        var rows = WithLone();
        var labels = new[] { "Unchanged", "Plain", "x1.5", "x10" };
        // both slots hold a template of one name, so no ending gives two different ones
        var same = LegRules.Remembering(StrongPair, StrongPair with { Listed = Hips }, rows);
        Assert.Equal((Strong, StrongListed), (same.FamilyTemplate, same.FamilyListed));
        var (sets, chosen) = LegRules.SetList(rows, same);
        Assert.Equal(labels, sets.ConvertAll(set => set.Label));
        Assert.Equal(-1, chosen);
        Assert.Equal((Strong, StrongListed), (sets[2].Rule.Template, sets[2].Rule.Listed));
        // from one such choice to another, and to the template without edits, the memory stays
        var other = LegRules.Remembering(same, same with { Template = Hips, Listed = Strong }, rows);
        Assert.Equal((Strong, StrongListed), (other.FamilyTemplate, other.FamilyListed));
        Assert.Equal(labels, Labels(rows, other));
        var bare = LegRules.Remembering(other, sets[0].Rule, rows);
        Assert.Equal((Lone, Lone, Strong, StrongListed), (bare.Template, bare.Listed, bare.FamilyTemplate, bare.FamilyListed));
        Assert.Equal(labels, Labels(rows, bare));
        // a press on a set moves the memory to that set's two templates
        var pair = LegRules.Remembering(bare, LegRules.SetList(rows, bare).Sets[3].Rule, rows);
        Assert.Equal(("66666666-6666-6666-6666-666666666666", "77777777-7777-7777-7777-777777777777"), (pair.Template, pair.Listed));
        Assert.Equal((pair.Template, pair.Listed), (pair.FamilyTemplate, pair.FamilyListed));
        Assert.Equal(3, LegRules.SetList(rows, pair).Chosen);
        pair = LegRules.Remembering(pair, LegRules.SetList(rows, pair).Sets[2].Rule, rows);
        Assert.Equal((Strong, StrongListed, Strong, StrongListed), (pair.Template, pair.Listed, pair.FamilyTemplate, pair.FamilyListed));
        Assert.Equal(2, LegRules.SetList(rows, pair).Chosen);
    }

    [Fact]
    public void A_template_of_another_name_in_the_second_slot_keeps_the_sets_too_and_a_set_press_puts_the_pair_back()
    {
        var rows = WithLone();
        var odd = LegRules.Remembering(StrongPair, StrongPair with { Listed = Lone }, rows);
        Assert.Equal((Strong, StrongListed), (odd.FamilyTemplate, odd.FamilyListed));
        var (sets, chosen) = LegRules.SetList(rows, odd);
        Assert.Equal(new[] { "Unchanged", "Plain", "x1.5", "x10" }, sets.ConvertAll(set => set.Label));
        Assert.Equal(-1, chosen);
        var plain = LegRules.Remembering(odd, sets[1].Rule, rows);
        Assert.Equal((Hips, Base), (plain.Template, plain.Listed));
        Assert.Equal(1, LegRules.SetList(rows, plain).Chosen);
    }

    [Fact]
    public void Without_a_memory_that_still_leads_to_sets_such_templates_offer_only_the_template_without_edits()
    {
        var same = StrongPair with { Listed = Hips };
        Assert.Equal(new[] { "Unchanged" }, Labels(WithLone(), same));
        Assert.Equal(new[] { "Unchanged" }, Labels(WithLone(), same with { FamilyTemplate = Gone, FamilyListed = StrongListed }));
        // the remembered templates are still there, but renamed so that their names lead nowhere
        var renamed = WithLone().Select(row => row.Id == StrongListed ? Row(StrongListed, "Tall with hips (x3)") : row).ToList();
        Assert.Equal(new[] { "Unchanged" }, Labels(renamed, same with { FamilyTemplate = Strong, FamilyListed = StrongListed }));
        // such a memory does not hide what the rule's own names still give
        var odd = StrongPair with { Listed = Lone, FamilyTemplate = Strong, FamilyListed = StrongListed };
        Assert.Equal(new[] { "Plain" }, Labels(renamed, odd));
    }

    [Fact]
    public void The_sets_are_the_remembered_names_whatever_the_rule_holds_and_a_press_puts_a_set_back_the_right_way_round()
    {
        var rows = WithLone();
        var labels = new[] { "Unchanged", "Plain", "x1.5", "x10" };
        var states = new[]
        {
            Pair(700) with { Template = Base, Listed = Hips },
            StrongPair with { Template = StrongListed, Listed = Strong },
            Rule(700) with { Template = Strong },
            Rule(700) with { Template = StrongListed, Listed = StrongListed },
            Pair(700) with { Template = Strong },
        };
        foreach (var state in states)
        {
            var off = LegRules.Remembering(Pair(700), state, rows);
            Assert.Equal((Hips, Base), (off.FamilyTemplate, off.FamilyListed));
            var (sets, chosen) = LegRules.SetList(rows, off);
            Assert.Equal(labels, sets.ConvertAll(set => set.Label));
            Assert.Equal(-1, chosen);
            Assert.Equal((Hips, Base), (sets[1].Rule.Template, sets[1].Rule.Listed));
            Assert.Equal((Strong, StrongListed), (sets[2].Rule.Template, sets[2].Rule.Listed));
            var put = LegRules.Remembering(off, sets[2].Rule, rows);
            Assert.Equal((Strong, StrongListed, Strong, StrongListed), (put.Template, put.Listed, put.FamilyTemplate, put.FamilyListed));
            Assert.Equal(2, LegRules.SetList(rows, put).Chosen);
        }
    }

    [Fact]
    public void The_remembered_names_stay_through_every_change_that_is_no_set_and_no_other_family()
    {
        var rows = WithLone();
        var swapped = LegRules.Remembering(StrongPair, StrongPair with { Template = StrongListed, Listed = Strong }, rows);
        Assert.Equal((Strong, StrongListed), (swapped.FamilyTemplate, swapped.FamilyListed));
        var off = LegRules.Remembering(swapped, swapped with { On = false }, rows);
        var more = LegRules.Remembering(off, LegRules.With(off, 701), rows);
        var other = LegRules.Remembering(more, more with { Template = Base, Listed = Hips }, rows);
        Assert.Equal((Strong, StrongListed), (other.FamilyTemplate, other.FamilyListed));
        Assert.Equal((Strong, StrongListed), (LegRules.SetList(rows, other).Sets[2].Rule.Template, LegRules.SetList(rows, other).Sets[2].Rule.Listed));
    }

    [Fact]
    public void A_rule_file_without_remembered_names_takes_the_rules_own_at_the_first_change()
    {
        var rows = WithLone();
        var swapped = StrongPair with { Template = StrongListed, Listed = Strong };
        Assert.Equal(2, LegRules.SetList(rows, swapped).Chosen);
        var pressed = LegRules.Remembering(swapped, LegRules.SetList(rows, swapped).Sets[1].Rule, rows);
        Assert.Equal((Base, Hips, Base, Hips), (pressed.Template, pressed.Listed, pressed.FamilyTemplate, pressed.FamilyListed));
    }

    [Fact]
    public void Remembered_names_that_left_the_profile_give_way_to_the_rules_own()
    {
        var rows = WithLone().Where(row => row.Id != Strong && row.Id != StrongListed).ToList();
        var rule = Pair(700) with { Template = Base, Listed = Hips, FamilyTemplate = Strong, FamilyListed = StrongListed };
        var (sets, chosen) = LegRules.SetList(rows, rule);
        Assert.Equal(new[] { "Unchanged", "Plain", "x10" }, sets.ConvertAll(set => set.Label));
        Assert.Equal(1, chosen);
        var next = LegRules.Remembering(rule, sets[2].Rule, rows);
        Assert.Equal((next.Template, next.Listed), (next.FamilyTemplate, next.FamilyListed));
        Assert.Equal("77777777-7777-7777-7777-777777777777", next.Template);
    }

    [Fact]
    public void The_sets_can_be_named_anew_only_from_names_or_an_arrangement_other_than_the_remembered_one()
    {
        var rows = WithLone();
        Assert.Null(LegRules.Renamable(rows, Pair(700)));
        var kept = Pair(700) with { FamilyTemplate = Strong, FamilyListed = StrongListed };
        Assert.Null(LegRules.Renamable(rows, kept));
        Assert.Null(LegRules.Renamable(rows, kept with { Template = Strong }));
        Assert.Null(LegRules.Renamable(rows, kept with { Template = Lone, Listed = Lone }));
        Assert.Null(LegRules.Renamable(rows, kept with { Template = Gone }));
        Assert.Null(LegRules.Renamable(rows, kept with { Template = Base, Listed = Hips, FamilyTemplate = Gone }));
        Assert.Equal(("Tall with hips", "Tall"), LegRules.Renamable(rows, kept with { Template = Base, Listed = Hips }));
        Assert.Equal(("Tall with hips", "Tall"), LegRules.Renamable(rows, kept with { Template = Base, Listed = Base }));
        Assert.Equal(("Tall with hips", "Tall"), LegRules.Renamable(rows, kept with { Listed = "" }));
        Assert.Equal(("Tall with hips", ""), LegRules.Renamable(rows, Pair(700) with { FamilyTemplate = Strong, FamilyListed = "" }));
        Assert.Equal(("Tall", "Tall"), LegRules.Renamable(rows, Pair(700) with { FamilyTemplate = StrongListed, FamilyListed = StrongListed }));
    }

    [Fact]
    public void Naming_the_sets_anew_takes_the_rules_own_templates_and_then_there_is_nothing_left_to_rename()
    {
        var rows = WithLone();
        var swapped = LegRules.Remembering(Pair(700), Pair(700) with { Template = Base, Listed = Hips }, rows);
        Assert.Equal((Hips, Base, Hips, Base), (swapped.BeforeTemplate, swapped.BeforeListed, swapped.FamilyTemplate, swapped.FamilyListed));
        var named = LegRules.Remembering(swapped, swapped, rows, named: true);
        Assert.Equal((Base, Hips, Base, Hips), (named.Template, named.Listed, named.FamilyTemplate, named.FamilyListed));
        Assert.Equal((Hips, Base), (named.BeforeTemplate, named.BeforeListed));
        Assert.Null(LegRules.Renamable(rows, named));
        var (sets, chosen) = LegRules.SetList(rows, named);
        Assert.Equal(1, chosen);
        Assert.Equal((StrongListed, Strong), (sets[2].Rule.Template, sets[2].Rule.Listed));
        // templates whose names lead to no set cannot name any
        var mute = LegRules.Remembering(Pair(700), StrongPair with { Listed = Hips }, rows);
        var asked = LegRules.Remembering(mute, mute, rows, named: true);
        Assert.Equal((Hips, Base), (asked.FamilyTemplate, asked.FamilyListed));
    }

    [Fact]
    public void The_line_under_the_held_button_says_what_every_chip_puts_where_now_and_after_the_hold()
    {
        Assert.Equal("Every set chip puts \"Tall with hips\" under other leg gear and \"Tall\" under 2B-shaped leg gear. "
            + "Hold to make every chip put \"Tall\" under both kinds of leg gear instead, as picked below.",
            LegRules.SetsLine(("Tall with hips", "Tall"), ("Tall", "tall")));
        Assert.Equal("Every set chip puts \"Tall\" under other leg gear and nothing under 2B-shaped leg gear. "
            + "Hold to make every chip put \"Tall\" under other leg gear and \"Tall with hips\" under 2B-shaped leg gear instead, as picked below.",
            LegRules.SetsLine(("Tall", ""), ("Tall", "Tall with hips")));
        Assert.Equal(("Tall with hips", "Tall"), LegRules.Names(WithLone(), Pair(700)));
        Assert.Equal(("Tall with hips", ""), LegRules.Names(WithLone(), Rule(700) with { Template = Strong }));
        Assert.Equal(("Tall", "Tall"), LegRules.Names(WithLone(), Pair(700) with { Template = StrongListed }));
        Assert.Null(LegRules.Names(WithLone(), Pair(700) with { Template = Gone }));
        Assert.Null(LegRules.Names(WithLone(), Pair(700) with { Listed = Gone }));
    }

    // one set only: the plain pair, a template without edits, and a second pair with no other ending either
    private static List<SetupTemplate> OneSet() => new()
    {
        Row(Base, "Tall"), Row(Hips, "Tall with hips"), Empty(Lone, "Unchanged"), Row(Strong, "Short with hips"), Row(StrongListed, "Short"),
    };

    [Fact]
    public void A_profile_with_one_set_keeps_its_chip_beside_the_template_without_edits()
    {
        var rows = OneSet();
        Assert.Equal(new[] { "Unchanged", "Plain" }, Labels(rows, Pair(700)));
        Assert.Equal(1, LegRules.SetList(rows, Pair(700)).Chosen);
        var bare = LegRules.Remembering(Pair(700), LegRules.SetList(rows, Pair(700)).Sets[0].Rule, rows);
        Assert.Equal((Hips, Base), (bare.FamilyTemplate, bare.FamilyListed));
        Assert.Equal(new[] { "Unchanged", "Plain" }, Labels(rows, bare));
        Assert.Equal(0, LegRules.SetList(rows, bare).Chosen);
        Assert.Equal("Plain", LegRules.BackLabel(rows, bare));
    }

    [Fact]
    public void A_pair_that_is_a_set_of_its_own_shows_its_own_chip_and_not_those_of_an_earlier_family()
    {
        var rows = OneSet().Concat(new[] { Row("66666666-6666-6666-6666-666666666666", "Tall with hips (x10)"), Row("77777777-7777-7777-7777-777777777777", "Tall (x10)") }).ToList();
        Assert.Equal(new[] { "Unchanged", "Plain", "x10" }, Labels(rows, Pair(700)));
        // both slots moved to the other pair one after the other, as the two dropdowns do
        var half = LegRules.Remembering(Pair(700), LegRules.Picked(Pair(700), Profile, Strong), rows);
        var whole = LegRules.Remembering(half, half with { Listed = StrongListed }, rows);
        Assert.Equal((Strong, Base), (half.FamilyTemplate, half.FamilyListed));
        Assert.Equal((Strong, StrongListed), (whole.FamilyTemplate, whole.FamilyListed));
        var (sets, chosen) = LegRules.SetList(rows, whole);
        Assert.Equal(new[] { "Unchanged", "Plain" }, sets.ConvertAll(set => set.Label));
        Assert.Equal(1, chosen);
        Assert.Equal((Strong, StrongListed), (sets[1].Rule.Template, sets[1].Rule.Listed));
        // one template with nothing beside it and no other ending is a set of its own too
        var single = LegRules.Remembering(Pair(700), Rule(700) with { Template = Strong }, rows);
        Assert.Equal((Strong, ""), (single.FamilyTemplate, single.FamilyListed));
        Assert.Equal(1, LegRules.SetList(rows, single).Chosen);
    }

    [Fact]
    public void The_two_picks_that_once_left_no_chips_now_keep_them_at_every_step()
    {
        var rows = WithLone();
        var labels = new[] { "Unchanged", "Plain", "x1.5", "x10" };
        // the first dropdown takes the template of the second: one template for both, no trade
        var both = LegRules.Remembering(Pair(700), LegRules.Picked(Pair(700), Profile, Base), rows);
        Assert.Equal((Base, Base), (both.Template, both.Listed));
        Assert.Equal((Hips, Base), (both.FamilyTemplate, both.FamilyListed));
        var (one, at) = LegRules.SetList(rows, both);
        Assert.Equal(labels, one.ConvertAll(set => set.Label));
        Assert.Equal(-1, at);
        Assert.Equal((Hips, Base), (one[1].Rule.Template, one[1].Rule.Listed));
        // then the first dropdown takes the other template under another ending
        var mixed = LegRules.Remembering(both, LegRules.Picked(both, Profile, Strong), rows);
        Assert.Equal((Strong, Base), (mixed.Template, mixed.Listed));
        var (pairs, none) = LegRules.SetList(rows, mixed);
        Assert.Equal(labels, pairs.ConvertAll(set => set.Label));
        Assert.Equal(-1, none);
        Assert.Equal((Strong, StrongListed), (pairs[2].Rule.Template, pairs[2].Rule.Listed));
        // and the second dropdown takes a template named like the first
        var same = LegRules.Remembering(mixed, mixed with { Listed = Hips }, rows);
        Assert.Equal((Hips, Base), (same.FamilyTemplate, same.FamilyListed));
        var (kept, still) = LegRules.SetList(rows, same);
        Assert.Equal(labels, kept.ConvertAll(set => set.Label));
        Assert.Equal(-1, still);
        Assert.Equal((Hips, Base), (kept[1].Rule.Template, kept[1].Rule.Listed));
    }

    [Fact]
    public void The_list_stays_the_same_from_one_template_without_edits_to_another()
    {
        var rows = WithLone().Append(Empty(Lone2, "Unchanged too")).ToList();
        var first = LegRules.Remembering(StrongPair, StrongPair with { Template = Lone, Listed = "" }, rows);
        var second = LegRules.Remembering(first, first with { Template = Lone2 }, rows);
        var expected = new[] { "Unchanged", "Unchanged too", "Plain", "x1.5", "x10" };
        Assert.Equal(expected, Labels(rows, StrongPair));
        Assert.Equal(expected, Labels(rows, first));
        Assert.Equal(expected, Labels(rows, second));
        Assert.Equal((0, 1), (LegRules.SetList(rows, first).Chosen, LegRules.SetList(rows, second).Chosen));
        Assert.Equal("Unchanged", LegRules.BackLabel(rows, second));
    }

    [Fact]
    public void Templates_without_edits_named_alike_are_not_offered_and_a_rule_whose_template_is_gone_offers_nothing()
    {
        var twice = WithLone().Append(Empty(Lone2, "unchanged ")).ToList();
        Assert.Equal(new[] { "Plain", "x1.5", "x10" }, Labels(twice, Pair(700)));
        Assert.Empty(Labels(WithLone(), Pair(700) with { Template = Gone }));
        Assert.Empty(Labels(WithLone(), Pair(700) with { Listed = Gone }));
    }

    [Fact]
    public void No_entry_is_in_use_when_the_rules_templates_are_none_of_the_choices_and_no_arrow_starts_from_there()
    {
        var mixed = Pair(700) with { Listed = StrongListed };
        var (sets, chosen) = LegRules.SetList(WithLone(), mixed);
        Assert.Equal(-1, chosen);
        Assert.Equal(new[] { "Unchanged", "Plain", "x1.5", "x10" }, sets.ConvertAll(set => set.Label));
        Assert.Null(LegRules.Step(sets, chosen, 1));
        Assert.Null(LegRules.Step(sets, chosen, -1));
    }

    [Fact]
    public void The_sets_stay_while_the_template_without_edits_is_joined_by_another_and_after_the_way_back()
    {
        var rows = WithLone();
        var bare = LegRules.Remembering(StrongPair, StrongPair with { Template = Lone, Listed = "" }, rows);
        var joined = LegRules.Remembering(bare, bare with { Listed = Base }, rows);
        Assert.Equal((Strong, StrongListed), (joined.FamilyTemplate, joined.FamilyListed));
        Assert.Equal(new[] { "Unchanged", "Plain", "x1.5", "x10" }, Labels(rows, joined));
        Assert.Equal(-1, LegRules.SetList(rows, joined).Chosen);
        var back = LegRules.Remembering(joined, LegRules.Back(rows, joined)!, rows);
        Assert.Equal((Lone, Lone, Strong, StrongListed), (back.Template, back.Listed, back.FamilyTemplate, back.FamilyListed));
        Assert.Equal(new[] { "Unchanged", "Plain", "x1.5", "x10" }, Labels(rows, back));
    }

    [Fact]
    public void A_press_made_while_the_templates_cannot_be_read_keeps_what_was_remembered()
    {
        var bare = LegRules.Remembering(StrongPair, StrongPair with { Template = Lone, Listed = "" }, WithLone());
        foreach (var unread in new[] { new List<SetupTemplate>(), new List<SetupTemplate> { Row(Gone, "Another profile's") } })
        {
            var off = LegRules.Remembering(bare, bare with { On = false, Models = new List<int> { 700, 702 } }, unread);
            Assert.Equal((Strong, StrongListed, Strong, StrongListed), (off.BeforeTemplate, off.BeforeListed, off.FamilyTemplate, off.FamilyListed));
            Assert.Equal(("Tall with hips", "Tall"), (bare.FamilyName, bare.FamilyListedName));
            Assert.Equal(("Tall with hips", "Tall"), (off.FamilyName, off.FamilyListedName));
        }
    }

    // the four choices of WithLone: "Unchanged", "Plain", "x1.5", "x10"
    private static LegRule At(IReadOnlyList<SetupTemplate> rows, LegRule rule, string label)
        => LegRules.Remembering(rule, LegRules.SetList(rows, rule).Sets.Single(set => set.Label == label).Rule, rows);

    private static string? Arrow(IReadOnlyList<SetupTemplate> rows, LegRule rule, int by)
    {
        var (sets, chosen) = LegRules.SetList(rows, rule);
        return LegRules.Step(sets, chosen, by, rule) is { } next ? sets.Single(set => LegRules.Same(set.Rule, next)).Label : null;
    }

    [Fact]
    public void With_sets_marked_one_arrow_goes_round_them_all_and_only_them()
    {
        var rows = WithLone();
        var rule = LegRules.Marking(LegRules.Marking(Pair(700), "Plain"), "x10");
        Assert.Equal(new[] { 1, 3 }, LegRules.MarkedPlaces(LegRules.SetList(rows, rule).Sets, rule));
        // from a marked set: to the other one, and round again with the same arrow
        Assert.Equal("x10", Arrow(rows, rule, 1));
        Assert.Equal("x10", Arrow(rows, rule, -1));
        var far = At(rows, rule, "x10");
        Assert.Equal("Plain", Arrow(rows, far, 1));
        Assert.Equal("Plain", Arrow(rows, far, -1));
        // from a set without a mark: to the nearest marked one that way, round the ends
        var between = At(rows, rule, "x1.5");
        Assert.Equal(("x10", "Plain"), (Arrow(rows, between, 1), Arrow(rows, between, -1)));
        var first = At(rows, rule, "Unchanged");
        Assert.Equal(("Plain", "x10"), (Arrow(rows, first, 1), Arrow(rows, first, -1)));
        // three marked: one arrow passes through all three and never through the fourth
        var three = LegRules.Marking(rule, "Unchanged");
        var seen = new List<string>();
        for (var press = 0; press < 7; press++)
        {
            var label = Arrow(rows, three, 1)!;
            seen.Add(label);
            three = At(rows, three, label);
        }
        Assert.Equal(new[] { "x10", "Unchanged", "Plain", "x10", "Unchanged", "Plain", "x10" }, seen);
        var back = new List<string>();
        for (var press = 0; press < 4; press++)
        {
            var label = Arrow(rows, three, -1)!;
            back.Add(label);
            three = At(rows, three, label);
        }
        Assert.Equal(new[] { "Plain", "Unchanged", "x10", "Plain" }, back);
    }

    [Fact]
    public void One_marked_set_takes_both_arrows_and_leaves_none_once_it_is_in_use()
    {
        var rows = WithLone();
        var rule = LegRules.Marking(Pair(700), "x1.5");
        Assert.Equal(("x1.5", "x1.5"), (Arrow(rows, rule, 1), Arrow(rows, rule, -1)));
        var there = At(rows, rule, "x1.5");
        Assert.Equal((null, null), (Arrow(rows, there, 1), Arrow(rows, there, -1)));
        // with the mark taken off again: one step, and round at the ends
        var plain = LegRules.Marking(there, "x1.5");
        Assert.Empty(plain.Marked);
        Assert.Equal(("x10", "Plain"), (Arrow(rows, plain, 1), Arrow(rows, plain, -1)));
        Assert.Equal("Unchanged", Arrow(rows, At(rows, plain, "x10"), 1));
        Assert.Equal("x10", Arrow(rows, At(rows, plain, "Unchanged"), -1));
        // templates that are none of the choices have nowhere to step from, marked sets or not
        var (sets, _) = LegRules.SetList(rows, rule);
        Assert.Null(LegRules.Step(sets, -1, 1, rule));
        Assert.Null(LegRules.Step(new List<LegSet>(), -1, 1, rule));
    }

    [Fact]
    public void A_mark_goes_by_the_sets_label_whatever_its_case_and_is_kept_in_the_file()
    {
        var rule = LegRules.Marking(Pair(700), "x1.5");
        Assert.Equal(new[] { "x1.5" }, rule.Marked);
        Assert.True(LegRules.IsMarked(rule, " X1.5 "));
        Assert.False(LegRules.IsMarked(rule, "x10"));
        // a second press on the same set takes the mark off, however the label is spelled
        Assert.Empty(LegRules.Marking(rule, "X1.5").Marked);
        var two = LegRules.Marking(rule, "Plain");
        Assert.Equal(new[] { "x1.5", "Plain" }, two.Marked);
        var (read, error) = LegRules.FromJson(LegRules.ToJson(two));
        Assert.Null(error);
        Assert.Equal(new[] { "x1.5", "Plain" }, read!.Marked);
        // a file from before the marks, and one a hand has been at
        Assert.Empty(LegRules.FromJson(LegRules.ToJson(Pair(700)).Replace("\"Marked\": [],", "")).Rule!.Marked);
        var odd = LegRules.ToJson(Pair(700)).Replace("\"Marked\": []", "\"Marked\": [\" x10 \", \"X10\", \"\", null, \"Plain\"]");
        Assert.Equal(new[] { "x10", "Plain" }, LegRules.FromJson(odd).Rule!.Marked);
        Assert.Empty(LegRules.FromJson(LegRules.ToJson(Pair(700)).Replace("\"Marked\": []", "\"Marked\": null")).Rule!.Marked);
        Assert.Contains("; arrows keep to the sets x1.5, Plain", LegRules.LoadedTrace(two));
        Assert.DoesNotContain("arrows keep", LegRules.LoadedTrace(Pair(700)));
    }

    [Fact]
    public void A_mark_changes_nothing_but_the_arrows_and_stays_through_every_other_press()
    {
        var rows = WithLone();
        var plain = LegRules.Remembering(null, Pair(700), rows);
        var rule = LegRules.Remembering(plain, LegRules.Marking(plain, "x10"), rows);
        // the same rule to the profile and to a saved setup
        Assert.True(LegRules.Same(plain, rule));
        Assert.Empty(LegRules.Changes(plain, rule));
        Assert.Equal((plain.Template, plain.Listed, plain.FamilyTemplate, plain.FamilyListed), (rule.Template, rule.Listed, rule.FamilyTemplate, rule.FamilyListed));
        Assert.Equal(Labels(rows, plain), Labels(rows, rule));
        // a set press, the way back, the switch, the gear list and a pick in the dropdowns all keep it
        var moved = At(rows, rule, "x1.5");
        Assert.Equal(new[] { "x10" }, moved.Marked);
        Assert.Equal(new[] { "x10" }, LegRules.Remembering(moved, LegRules.Back(rows, moved)!, rows).Marked);
        Assert.Equal(new[] { "x10" }, LegRules.Remembering(moved, moved with { On = false }, rows).Marked);
        Assert.Equal(new[] { "x10" }, LegRules.With(moved, 702).Marked);
        Assert.Equal(new[] { "x10" }, LegRules.Without(LegRules.Moved(LegRules.With(moved, 702), 702, -1), 700).Marked);
        Assert.Equal(new[] { "x10" }, LegRules.Remembering(moved, LegRules.Picked(moved, Profile, Strong), rows).Marked);
        Assert.Equal(new[] { "x10" }, LegRules.Remembering(moved, moved with { Listed = "" }, rows).Marked);
        Assert.Equal(new[] { "x10" }, LegRules.Remembering(moved, moved, rows, named: true).Marked);
        // also in a rule moved to another profile and back: there the labels just meet no set
        var away = LegRules.Picked(moved, "12345678-1234-1234-1234-123456789abc", Strong);
        Assert.Equal(new[] { "x10" }, away.Marked);
        Assert.Equal(new[] { "x10" }, LegRules.Picked(away, Profile, Strong).Marked);
        Assert.Empty(LegRules.Picked(null, Profile, Strong).Marked);
    }

    [Fact]
    public void A_mark_whose_set_is_gone_is_passed_over_and_counts_again_when_the_set_is_back()
    {
        var rows = WithLone();
        var rule = LegRules.Marking(LegRules.Marking(Pair(700), "x10"), "x77");
        var (sets, chosen) = LegRules.SetList(rows, rule);
        Assert.Equal(new[] { 3 }, LegRules.MarkedPlaces(sets, rule));
        Assert.Equal("x10", Arrow(rows, rule, 1));
        // the x10 templates leave the profile: no marked set is left, so the arrows step through all again
        var without = rows.Where(row => !row.Name.EndsWith("(x10)")).ToList();
        Assert.Equal(new[] { "Unchanged", "Plain", "x1.5" }, Labels(without, rule));
        Assert.Empty(LegRules.MarkedPlaces(LegRules.SetList(without, rule).Sets, rule));
        Assert.Equal(("x1.5", "Unchanged"), (Arrow(without, rule, 1), Arrow(without, rule, -1)));
        // a mark made meanwhile leaves the others in the file
        var more = LegRules.Marking(rule, "Plain");
        Assert.Equal(new[] { "x10", "x77", "Plain" }, more.Marked);
        Assert.Equal("x10", Arrow(rows, At(rows, more, "Plain"), 1));
    }

    [Fact]
    public void The_window_says_what_a_press_a_right_click_and_the_arrows_do()
    {
        Assert.Contains("The arrows step through the sets and go round at either end. Right-click a set to mark it", LegRules.SetsHint(0));
        Assert.Contains("The arrows keep to the one marked set, the one with the star, and rest while it is in use.", LegRules.SetsHint(1));
        Assert.Contains("The arrows go round the 3 marked sets", LegRules.SetsHint(3));
        foreach (var marked in new[] { 0, 1, 3 }) Assert.StartsWith("One press puts both templates of a set in place.", LegRules.SetsHint(marked));
        Assert.Equal(("One choice down the list", "One choice up the list"), (LegRules.StepTip(-1, 0), LegRules.StepTip(1, 0)));
        Assert.Equal(("To the marked set", "To the marked set"), (LegRules.StepTip(-1, 1), LegRules.StepTip(1, 1)));
        Assert.Equal(("The marked set before this one", "The marked set after this one"), (LegRules.StepTip(-1, 2), LegRules.StepTip(1, 2)));
        // a step that passes an end of the list says where it comes out
        Assert.Equal(("Round to the last choice", "Round to the first choice"), (LegRules.StepTip(-1, 0, true), LegRules.StepTip(1, 0, true)));
        Assert.Equal(("Round to the last marked set", "Round to the first marked set"), (LegRules.StepTip(-1, 2, true), LegRules.StepTip(1, 2, true)));
        Assert.Equal(("To the marked set", "To the marked set"), (LegRules.StepTip(-1, 1, true), LegRules.StepTip(1, 1, true)));
    }

    // an arrow as the window draws it: the label of the choice a press goes to, and the tooltip
    private static (string? To, string? Tip) Drawn(IReadOnlyList<SetupTemplate> rows, LegRule rule, int by)
    {
        var (sets, chosen) = LegRules.SetList(rows, rule);
        var (to, tip) = LegRules.Arrow(sets, chosen, by, rule);
        return (to is null ? null : sets.Single(set => LegRules.Same(set.Rule, to)).Label, tip);
    }

    [Fact]
    public void Without_a_mark_one_arrow_passes_through_every_choice_and_round_again()
    {
        var rows = WithLone();
        var rule = At(rows, Pair(700), "Unchanged");
        var seen = new List<string>();
        for (var press = 0; press < 9; press++)
        {
            var label = Arrow(rows, rule, 1)!;
            seen.Add(label);
            rule = At(rows, rule, label);
        }
        Assert.Equal(new[] { "Plain", "x1.5", "x10", "Unchanged", "Plain", "x1.5", "x10", "Unchanged", "Plain" }, seen);
        var back = new List<string>();
        for (var press = 0; press < 6; press++)
        {
            var label = Arrow(rows, rule, -1)!;
            back.Add(label);
            rule = At(rows, rule, label);
        }
        Assert.Equal(new[] { "Unchanged", "x10", "x1.5", "Plain", "Unchanged", "x10" }, back);
        Assert.Empty(rule.Marked);
    }

    [Fact]
    public void Each_arrow_says_where_its_press_goes_also_round_an_end_of_the_list()
    {
        var rows = WithLone();
        var plain = Pair(700);
        // in the middle of the list
        Assert.Equal((("Unchanged", "One choice down the list"), ("x1.5", "One choice up the list")), (Drawn(rows, plain, -1), Drawn(rows, plain, 1)));
        // at the first and at the last choice one arrow goes round
        var first = At(rows, plain, "Unchanged");
        Assert.Equal((("x10", "Round to the last choice"), ("Plain", "One choice up the list")), (Drawn(rows, first, -1), Drawn(rows, first, 1)));
        var last = At(rows, plain, "x10");
        Assert.Equal((("x1.5", "One choice down the list"), ("Unchanged", "Round to the first choice")), (Drawn(rows, last, -1), Drawn(rows, last, 1)));
        // two marked sets, from the later one and from a choice before both
        var two = LegRules.Marking(LegRules.Marking(last, "Plain"), "x10");
        Assert.Equal((("Plain", "The marked set before this one"), ("Plain", "Round to the first marked set")), (Drawn(rows, two, -1), Drawn(rows, two, 1)));
        var before = At(rows, two, "Unchanged");
        Assert.Equal((("x10", "Round to the last marked set"), ("Plain", "The marked set after this one")), (Drawn(rows, before, -1), Drawn(rows, before, 1)));
        // one marked set: both arrows go to it, and rest once it is in use
        var one = LegRules.Marking(first, "x1.5");
        Assert.Equal((("x1.5", "To the marked set"), ("x1.5", "To the marked set")), (Drawn(rows, one, -1), Drawn(rows, one, 1)));
        // a resting arrow has no press and no tooltip
        var there = At(rows, one, "x1.5");
        Assert.Equal((((string?)null, (string?)null), ((string?)null, (string?)null)), (Drawn(rows, there, -1), Drawn(rows, there, 1)));
        // templates that are none of the choices: both arrows rest
        var mixed = plain with { Listed = StrongListed };
        Assert.Equal((((string?)null, (string?)null), ((string?)null, (string?)null)), (Drawn(rows, mixed, -1), Drawn(rows, mixed, 1)));
        // and so do both with one choice in the list
        var lone = LegRules.SetList(rows, plain).Sets.Take(1).ToList();
        Assert.Equal((((LegRule?)null, (string?)null), ((LegRule?)null, (string?)null)), (LegRules.Arrow(lone, 0, -1, plain), LegRules.Arrow(lone, 0, 1, plain)));
    }

    [Fact]
    public void With_two_choices_both_arrows_go_to_the_other_one_and_with_one_choice_both_rest()
    {
        var (sets, _) = LegRules.SetList(WithLone(), Pair(700));
        var two = sets.Take(2).ToList();
        Assert.Equal((two[1].Rule, two[1].Rule), (LegRules.Step(two, 0, -1), LegRules.Step(two, 0, 1)));
        Assert.Equal((two[0].Rule, two[0].Rule), (LegRules.Step(two, 1, -1), LegRules.Step(two, 1, 1)));
        Assert.Equal((true, false), (LegRules.Rounds(0, -1, LegRules.StepPlace(two, 0, -1)), LegRules.Rounds(0, 1, LegRules.StepPlace(two, 0, 1))));
        var one = sets.Take(1).ToList();
        Assert.Equal(((LegRule?)null, (LegRule?)null), (LegRules.Step(one, 0, -1), LegRules.Step(one, 0, 1)));
        Assert.False(LegRules.Rounds(0, 1, LegRules.StepPlace(one, 0, 1)));
    }

    [Fact]
    public void The_arrows_step_one_choice_and_go_round_at_either_end()
    {
        var (sets, chosen) = LegRules.SetList(WithLone(), Pair(700));
        Assert.Equal(1, chosen);
        Assert.Equal(Lone, LegRules.Step(sets, chosen, -1)!.Template);
        Assert.Equal(Strong, LegRules.Step(sets, chosen, 1)!.Template);
        Assert.Equal(sets[^1].Rule, LegRules.Step(sets, 0, -1));
        Assert.Equal(sets[0].Rule, LegRules.Step(sets, sets.Count - 1, 1));
        Assert.Equal((sets.Count - 1, 0), (LegRules.StepPlace(sets, 0, -1), LegRules.StepPlace(sets, sets.Count - 1, 1)));
        Assert.Null(LegRules.Step(new List<LegSet>(), -1, 1));
    }

    [Fact]
    public void The_templates_replaced_are_remembered_and_a_change_that_leaves_them_alone_keeps_the_memory()
    {
        var rows = WithLone();
        var first = LegRules.Remembering(Pair(700), StrongPair, rows);
        Assert.Equal((Hips, Base, Strong, StrongListed), (first.BeforeTemplate, first.BeforeListed, first.FamilyTemplate, first.FamilyListed));
        var off = LegRules.Remembering(first, first with { On = false, Models = new List<int> { 700, 701 }, BeforeTemplate = "", BeforeListed = "" }, rows);
        Assert.Equal((Hips, Base), (off.BeforeTemplate, off.BeforeListed));
        var bare = LegRules.Remembering(off, off with { Template = Lone, Listed = "" }, rows);
        Assert.Equal((Strong, StrongListed, Strong, StrongListed), (bare.BeforeTemplate, bare.BeforeListed, bare.FamilyTemplate, bare.FamilyListed));
        var again = LegRules.Remembering(bare, bare with { On = true }, rows);
        Assert.Equal((Strong, StrongListed, Strong, StrongListed), (again.BeforeTemplate, again.BeforeListed, again.FamilyTemplate, again.FamilyListed));
        var set = LegRules.Remembering(again, again with { Template = Hips, Listed = Base }, rows);
        Assert.Equal((Lone, "", Hips, Base), (set.BeforeTemplate, set.BeforeListed, set.FamilyTemplate, set.FamilyListed));
        // a new rule starts without a way back, and names the sets after its own templates when their names lead to any
        var fresh = LegRules.Remembering(null, StrongPair with { BeforeTemplate = Hips, FamilyTemplate = Hips }, rows);
        Assert.Equal(("", "", Strong, StrongListed), (fresh.BeforeTemplate, fresh.BeforeListed, fresh.FamilyTemplate, fresh.FamilyListed));
        var plain = LegRules.Remembering(null, Rule(700) with { Template = Lone, FamilyTemplate = Hips, FamilyListed = Base }, rows);
        Assert.Equal(("", ""), (plain.FamilyTemplate, plain.FamilyListed));
        var unread = LegRules.Remembering(null, StrongPair with { FamilyTemplate = Hips }, new List<SetupTemplate>());
        Assert.Equal(("", ""), (unread.FamilyTemplate, unread.FamilyListed));
        var moved = LegRules.Remembering(first, first with { Profile = "99999999-0000-0000-0000-999999999999" }, rows);
        Assert.Equal(("", ""), (moved.BeforeTemplate, moved.BeforeListed));
    }

    [Fact]
    public void The_way_back_trades_the_templates_for_the_ones_before_and_back_again()
    {
        var rows = WithLone();
        var strong = LegRules.Remembering(Pair(700), StrongPair, rows);
        var back = LegRules.Back(rows, strong)!;
        Assert.Equal((Hips, Base), (back.Template, back.Listed));
        Assert.Equal("Plain", LegRules.BackLabel(rows, strong));
        var stored = LegRules.Remembering(strong, back, rows);
        Assert.Equal((Strong, StrongListed), (stored.BeforeTemplate, stored.BeforeListed));
        Assert.Equal("x1.5", LegRules.BackLabel(rows, stored));
        var bare = LegRules.Remembering(stored, stored with { Template = Lone, Listed = "" }, rows);
        Assert.Equal("Plain", LegRules.BackLabel(rows, bare));
        Assert.Equal("Unchanged", LegRules.BackLabel(rows, LegRules.Remembering(bare, LegRules.Back(rows, bare)!, rows)));
    }

    [Fact]
    public void There_is_no_way_back_without_a_memory_or_to_a_template_that_left_the_profile()
    {
        var rows = WithLone();
        Assert.Null(LegRules.Back(rows, Pair(700)));
        Assert.Null(LegRules.BackLabel(rows, Pair(700)));
        Assert.Null(LegRules.Back(rows, Pair(700) with { BeforeTemplate = Gone }));
        Assert.Null(LegRules.Back(rows, Pair(700) with { BeforeTemplate = Strong, BeforeListed = Gone }));
        Assert.Null(LegRules.Back(rows, Pair(700) with { BeforeTemplate = Hips, BeforeListed = Base }));
        Assert.Equal(LegRules.BackUnnamed, LegRules.BackLabel(rows, Pair(700) with { BeforeTemplate = Strong, BeforeListed = Base }));
    }

    [Fact]
    public void Going_to_the_template_without_edits_lets_go_of_the_pair_and_coming_back_lets_go_of_it()
    {
        foreach (var bare in new[] { Pair(700) with { Template = Lone, Listed = "" }, Pair(700) with { Template = Lone, Listed = Lone } })
        {
            Assert.Equal(new[] { Hips, Base }.OrderBy(id => id), LegRules.Dropped(Pair(700), bare).OrderBy(id => id));
            Assert.Equal(new[] { Lone }, LegRules.Dropped(bare, Pair(700)));
        }
    }

    [Fact]
    public void What_is_remembered_is_no_part_of_the_rule_that_a_saved_setup_watches()
    {
        var remembered = Pair(700) with { BeforeTemplate = Strong, BeforeListed = StrongListed, FamilyTemplate = Strong, FamilyListed = StrongListed };
        Assert.True(LegRules.Same(Pair(700), remembered));
        Assert.Empty(LegRules.Changes(Pair(700), remembered));
    }

    private static string Written(string more) =>
        $"{{\"Version\":1,\"On\":true,\"Profile\":\"{Profile}\",\"Template\":\"{Hips}\",\"Listed\":\"{Base}\",\"Models\":[700]{more}}}";

    [Fact]
    public void A_rule_file_keeps_what_is_remembered_and_one_written_without_it_reads_too()
    {
        var kept = Pair(700) with { BeforeTemplate = Strong, BeforeListed = StrongListed, FamilyTemplate = Strong, FamilyListed = StrongListed };
        var (read, error) = LegRules.FromJson(LegRules.ToJson(kept));
        Assert.Null(error);
        Assert.Equal((Strong, StrongListed, Strong, StrongListed), (read!.BeforeTemplate, read.BeforeListed, read.FamilyTemplate, read.FamilyListed));
        var (old, oldError) = LegRules.FromJson(Written(""));
        Assert.Null(oldError);
        Assert.Equal(("", "", "", ""), (old!.BeforeTemplate, old.BeforeListed, old.FamilyTemplate, old.FamilyListed));
    }

    [Fact]
    public void What_a_hand_wrote_into_the_memory_is_spelled_alike_or_dropped_and_never_makes_a_rule_that_cannot_be_used()
    {
        var (spelled, _) = LegRules.FromJson(Written($",\"BeforeTemplate\":\"{Strong.ToUpperInvariant()}\",\"BeforeListed\":\"{{{StrongListed}}}\""));
        Assert.Equal((Strong, StrongListed), (spelled!.BeforeTemplate, spelled.BeforeListed));
        var (junk, junkError) = LegRules.FromJson(Written($",\"BeforeTemplate\":\"none\",\"BeforeListed\":\"{StrongListed}\",\"FamilyTemplate\":\"\",\"FamilyListed\":\"{Strong}\""));
        Assert.Null(junkError);
        Assert.Equal(("", "", "", ""), (junk!.BeforeTemplate, junk.BeforeListed, junk.FamilyTemplate, junk.FamilyListed));
        var (twice, twiceError) = LegRules.FromJson(Written($",\"BeforeTemplate\":\"{Strong}\",\"BeforeListed\":\"{Strong}\""));
        Assert.Null(twiceError);
        Assert.Equal((Strong, Strong), (twice!.BeforeTemplate, twice.BeforeListed));
        Assert.Null(LegRules.Fault(LegRules.Back(WithLone(), twice)!));
    }
}
