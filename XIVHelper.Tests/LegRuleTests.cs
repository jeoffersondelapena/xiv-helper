using XIVHelper.Setup;
using Xunit;

namespace XIVHelper.Tests;

public class LegRuleTests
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
        Assert.Equal("its template for listed leg gear is missing", LegRules.FromJson("{\"Version\":1,\"Profile\":\"" + Profile + "\",\"Template\":\"" + Hips + "\",\"Listed\":null}").Error);
        Assert.Equal("its template for listed leg gear is no template", LegRules.FromJson(LegRules.ToJson(Rule(700) with { Listed = "tall" })).Error);
        Assert.Equal("it names one template for both cases", LegRules.FromJson(LegRules.ToJson(Rule(700) with { Listed = Hips.ToUpperInvariant() })).Error);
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
        Assert.Equal(new[] { "the leg gear rule ticks another template under listed leg gear" }, LegRules.Changes(Rule(700), Pair(700)));
        Assert.Equal(new[] { "the leg gear rule ticks another template under listed leg gear" }, LegRules.Changes(Pair(700), Rule(700)));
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
        Assert.Equal("Now: \"Tall with hips\" is unticked, since listed leg gear is drawn.", LegRules.StateLine(LegState.ListedGear, "Tall with hips", null));
        Assert.Equal("Now: \"Tall\" is ticked in place of \"Tall with hips\", since listed leg gear is drawn.", LegRules.StateLine(LegState.ListedGear, "Tall with hips", "Tall"));
        Assert.Equal("Now: \"Tall with hips\" is ticked, since the leg gear drawn is not in the list.", LegRules.StateLine(LegState.OtherGear, "Tall with hips", "Tall"));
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
        Assert.Equal(new[] { "Customize+ no longer sets j_mune_l scale (was 1.1 1.3 1.2) (under listed leg gear)" },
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
                "Customize+ no longer sets j_mune_l scale (was 1.1 1.3 1.2) (under listed leg gear)",
                "Customize+ no longer sets j_sebo_a scale (was 1 0.9 0.8) (under listed leg gear)",
            },
            SetupWatch.Differences(saved, Snapshot(Rule(700), Rows(baseOn: false))));
    }

    [Fact]
    public void A_rule_added_or_switched_off_names_itself_and_only_bones_that_fit_neither_body()
    {
        var plain = Snapshot(null, Rows(hipsOn: false));
        var added = new[] { "a leg gear rule is on (leg models: 700), none was", "the rule's two bodies: 3 bone(s) edited under other leg gear, 2 under listed leg gear" };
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
        Assert.Contains("Customize+ profile on with 3 bone(s) edited, 2 under listed leg gear", summary);
        Assert.DoesNotContain("leg gear", SetupWatch.Summary(Snapshot(null)));
    }

    [Fact]
    public void The_file_and_the_log_lines_carry_no_name()
    {
        Assert.Equal("legs-0040000000ABCDEF.json", LegRules.FileName(0x0040000000ABCDEF));
        Assert.Equal($"legs: rule on: in profile {Profile} template {Hips} is ticked, and template {Base} while leg model 12, 700 is drawn", LegRules.LoadedTrace(Pair(700, 12)));
        Assert.Equal($"legs: rule off: in profile {Profile} template {Hips} is ticked, and none while leg model 700 is drawn", LegRules.LoadedTrace(Rule(700) with { On = false }));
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
    public void Picking_the_template_for_listed_gear_trades_the_two()
    {
        var traded = LegRules.Picked(Pair(700), Profile, Base);
        Assert.Equal((Base, Hips), (traded.Template, traded.Listed));
        Assert.Null(LegRules.Fault(traded));
        // ids are told apart by value, not by spelling
        var upper = LegRules.Picked(Pair(700), Profile.ToUpperInvariant(), Base.ToUpperInvariant());
        Assert.Equal((Base, Hips), (upper.Template, upper.Listed));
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
        Assert.Empty(LegRules.Dropped(Pair(700), LegRules.Picked(Pair(700), Profile, Base)));
        Assert.Empty(LegRules.Dropped(Rule(700), Pair(700)));
        Assert.Empty(LegRules.Dropped(Pair(700) with { Profile = Profile.ToUpperInvariant() }, Pair(700)));
    }

    [Fact]
    public void Rows_stay_as_they_are_when_the_rule_was_off_or_goes_off()
    {
        var third = "44444444-4444-4444-4444-444444444444";
        var other = "55555555-5555-5555-5555-555555555555";
        Assert.Empty(LegRules.Dropped(Pair(700), null));
        Assert.Empty(LegRules.Dropped(null, Pair(700)));
        Assert.Empty(LegRules.Dropped(Pair(700), Rule(700) with { Template = third, On = false }));
        Assert.Empty(LegRules.Dropped(Pair(700) with { On = false }, Rule(700) with { Template = third }));
        Assert.Empty(LegRules.Dropped(Pair(700), LegRules.Picked(Pair(700), other, third)));
        Assert.Empty(LegRules.Dropped(Pair(700), Pair(700) with { Profile = other, Template = third }));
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

    private static SetupTemplate Row(string id, string name) => new(id, name, false, Array.Empty<SetupBone>());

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
    public void A_set_never_names_one_template_for_both_cases()
    {
        var rows = new List<SetupTemplate> { Row(Base, "Tall (a)"), Row(Hips, "Tall (b)") };
        var rule = Pair(700);
        Assert.Null(LegRules.InSet(rows, rule, "a"));
        Assert.Null(LegRules.InSet(rows, rule, "b"));
        Assert.Empty(LegRules.Sets(rows, rule).Tags);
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

        // for listed leg gear: nothing first, and never the rule's own template
        var (others, other) = LegRules.Choices(Rows(), Pair(700), listed: true);
        Assert.Equal(new[] { "", Base }, others);
        Assert.Equal(1, other);
        Assert.Equal(0, LegRules.Choices(Rows(), Rule(700), listed: true).Chosen);
        Assert.Empty(LegRules.Choices(Rows(), null, listed: true).Ids);
    }

    [Fact]
    public void A_template_that_left_the_profile_is_no_choice_in_use()
    {
        var gone = "66666666-6666-6666-6666-666666666666";
        Assert.Equal(-1, LegRules.Choices(Rows(), Rule(700) with { Template = gone }, listed: false).Chosen);
        Assert.Equal(-1, LegRules.Choices(Rows(), Rule(700) with { Listed = gone }, listed: true).Chosen);
    }
}
