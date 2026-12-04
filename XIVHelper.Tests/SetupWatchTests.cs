using System.Text.Json;
using XIVHelper.Setup;
using Xunit;

namespace XIVHelper.Tests;

public class SetupWatchTests
{
    private static readonly DateTime SavedAt = new(2026, 12, 1, 2, 40, 0);
    // two days after the setup was saved
    private static readonly DateTime Today = new(2026, 12, 3, 9, 0, 0);
    private static readonly IReadOnlyList<string> Nothing = Array.Empty<string>();

    private static SetupSnapshot Saved() => new()
    {
        SavedAt = SavedAt,
        PenumbraLoaded = true,
        PenumbraOn = true,
        CollectionId = "c1",
        Collection = "Main look",
        Mods =
        {
            ["skin"] = SetupWatch.Mod("Skin", 0, null),
            ["walk"] = SetupWatch.Mod("Walk and stance", 0, new Dictionary<string, List<string>> { ["Use:"] = new() { "Walk" } }),
        },
        CustomizeLoaded = true,
        CustomizeOn = true,
        RootEditing = false,
        Profile = "p1",
        Bones = { ["j_mune_l scale"] = "1.08 1.2 1.184", ["j_sebo_a scale"] = "1 0.95 0.9" },
    };

    private static SetupSnapshot Now(Action<SetupSnapshot>? change = null)
    {
        var copy = SetupWatch.FromJson(SetupWatch.ToJson(Saved())).Snapshot!;
        change?.Invoke(copy);
        return copy;
    }

    private static SetupReading Reading(SetupSnapshot now, SetupPart known = SetupPart.All, params string[] problems) => new(now, known, problems);

    [Fact]
    public void A_setup_read_back_from_its_file_is_unchanged()
    {
        var (snapshot, error) = SetupWatch.FromJson(SetupWatch.ToJson(Saved()));
        Assert.Null(error);
        Assert.Equal(SavedAt, snapshot!.SavedAt);
        Assert.Equal(new[] { "Walk" }, snapshot.Mods["walk"].Options["Use:"]);
        Assert.Empty(SetupWatch.Differences(Saved(), snapshot));
    }

    [Fact]
    public void A_file_that_cannot_be_used_says_why()
    {
        Assert.NotNull(SetupWatch.FromJson("{ not json").Error);
        Assert.Null(SetupWatch.FromJson("{ not json").Snapshot);
        Assert.Equal("the file is empty", SetupWatch.FromJson("null").Error);
        var later = SetupWatch.ToJson(Saved()).Replace($"\"Version\": {SetupWatch.FormatVersion}", "\"Version\": 99");
        Assert.Equal("it is format 99, this build reads 2", SetupWatch.FromJson(later).Error);
    }

    [Fact]
    public void A_file_with_a_part_cut_out_is_refused_rather_than_compared()
    {
        foreach (var broken in new[]
                 {
                     "{\"Version\":1,\"Mods\":null}",
                     "{\"Version\":1,\"Bones\":null}",
                     "{\"Version\":1,\"Collection\":null}",
                     "{\"Version\":1,\"Mods\":{\"skin\":null}}",
                     "{\"Version\":1,\"Mods\":{\"skin\":{\"Name\":\"Skin\",\"Options\":null}}}",
                     "{\"Version\":1,\"Mods\":{\"skin\":{\"Name\":\"Skin\",\"Options\":{\"Tone\":null}}}}",
                     "{\"Version\":1,\"Bones\":{\"j_kosi scale\":null}}",
                 })
        {
            var (snapshot, error) = SetupWatch.FromJson(broken);
            Assert.Null(snapshot);
            Assert.Equal("a part of it is missing", error);
        }
        Assert.NotNull(SetupWatch.FromJson("{\"Version\":1,\"Mods\":[]}").Error);
        Assert.Null(SetupWatch.FromJson("{\"Version\":1}").Error);
    }

    [Fact]
    public void Names_that_differ_only_in_case_or_an_invisible_character_stay_apart()
    {
        var now = Now(n =>
        {
            n.Mods["Skin"] = SetupWatch.Mod("Skin, capital", 0, null);
            n.Mods["sk\u00ADin"] = SetupWatch.Mod("Skin, soft hyphen", 0, null);
        });
        Assert.Equal(4, now.Mods.Count);
        Assert.Equal(new[] { "mod \"Skin, capital\" is on", "mod \"Skin, soft hyphen\" is on" }, SetupWatch.Differences(Saved(), now));
        Assert.Empty(SetupWatch.Differences(now, SetupWatch.FromJson(SetupWatch.ToJson(now)).Snapshot!));
    }

    [Fact]
    public void A_mod_switched_off_or_on_is_named()
    {
        Assert.Equal(new[] { "mod \"Skin\" is off" }, SetupWatch.Differences(Saved(), Now(n => n.Mods.Remove("skin"))));
        Assert.Equal(new[] { "mod \"Tail\" is on" }, SetupWatch.Differences(Saved(), Now(n => n.Mods["tail"] = SetupWatch.Mod("Tail", 0, null))));
    }

    [Fact]
    public void A_changed_option_and_a_changed_priority_are_named()
    {
        Assert.Equal(new[] { "mod \"Walk and stance\": \"Use:\" is Walk + Stance, was Walk" },
            SetupWatch.Differences(Saved(), Now(n => n.Mods["walk"].Options["Use:"].Add("Stance"))));
        Assert.Equal(new[] { "mod \"Walk and stance\": \"Use:\" is nothing, was Walk" },
            SetupWatch.Differences(Saved(), Now(n => n.Mods["walk"].Options["Use:"].Clear())));
        Assert.Equal(new[] { "mod \"Skin\": \"Tone\" is Pale, was nothing" },
            SetupWatch.Differences(Saved(), Now(n => n.Mods["skin"].Options["Tone"] = new List<string> { "Pale" })));
        Assert.Equal(new[] { "mod \"Skin\": priority 3, was 0" }, SetupWatch.Differences(Saved(), Now(n => n.Mods["skin"].Priority = 3)));
    }

    [Fact]
    public void Another_collection_is_named_by_both_names_and_a_rename_alone_is_no_change()
    {
        Assert.Equal(new[] { "the collection is \"Other\", was \"Main look\"" },
            SetupWatch.Differences(Saved(), Now(n => { n.CollectionId = "c2"; n.Collection = "Other"; })));
        Assert.Empty(SetupWatch.Differences(Saved(), Now(n => n.Collection = "Renamed")));
    }

    [Fact]
    public void Penumbra_gone_is_one_line_not_one_per_mod()
    {
        Assert.Equal(new[] { "Penumbra is not loaded" }, SetupWatch.Differences(Saved(), Now(n => { n.PenumbraLoaded = false; n.Mods.Clear(); n.CollectionId = ""; })));
        var without = Now(n => { n.PenumbraLoaded = false; n.Mods.Clear(); });
        Assert.Equal(new[] { "Penumbra is loaded, was not" }, SetupWatch.Differences(without, Saved()));
    }

    [Fact]
    public void Penumbra_switched_off_is_said_beside_whatever_else_changed()
    {
        Assert.Equal(new[] { "Penumbra is switched off" }, SetupWatch.Differences(Saved(), Now(n => n.PenumbraOn = false)));
        Assert.Equal(new[] { "Penumbra is switched off", "mod \"Skin\" is off" }, SetupWatch.Differences(Saved(), Now(n => { n.PenumbraOn = false; n.Mods.Remove("skin"); })));
        Assert.Equal(new[] { "Penumbra is switched on, was off" }, SetupWatch.Differences(Now(n => n.PenumbraOn = false), Saved()));
    }

    [Fact]
    public void A_profile_switched_off_is_one_line_and_its_bones_are_not_listed()
    {
        Assert.Equal(new[] { "no Customize+ profile is on for this character" },
            SetupWatch.Differences(Saved(), Now(n => { n.Profile = null; n.Bones.Clear(); })));
        Assert.Equal(new[] { "Customize+ is not loaded" },
            SetupWatch.Differences(Saved(), Now(n => { n.CustomizeLoaded = false; n.Profile = null; n.Bones.Clear(); n.RootEditing = true; })));
    }

    [Fact]
    public void Another_profile_is_said_with_whatever_its_bones_change()
    {
        Assert.Equal(new[] { "a different Customize+ profile is on" }, SetupWatch.Differences(Saved(), Now(n => n.Profile = "p2")));
        var none = Now(n => { n.Profile = null; n.Bones.Clear(); });
        Assert.Equal(new[]
        {
            "a Customize+ profile is on for this character, none was",
            "Customize+ now sets j_mune_l scale to 1.08 1.2 1.184",
            "Customize+ now sets j_sebo_a scale to 1 0.95 0.9",
        }, SetupWatch.Differences(none, Saved()));
    }

    [Fact]
    public void A_bone_edit_changed_added_or_dropped_is_named_with_both_values()
    {
        Assert.Equal(new[] { "Customize+ j_sebo_a scale is 1 1 0.9, was 1 0.95 0.9" },
            SetupWatch.Differences(Saved(), Now(n => n.Bones["j_sebo_a scale"] = "1 1 0.9")));
        Assert.Equal(new[] { "Customize+ now sets n_root scale to 1.143 1.143 1.143" },
            SetupWatch.Differences(Saved(), Now(n => n.Bones["n_root scale"] = "1.143 1.143 1.143")));
        Assert.Equal(new[] { "Customize+ no longer sets j_mune_l scale (was 1.08 1.2 1.184)" },
            SetupWatch.Differences(Saved(), Now(n => n.Bones.Remove("j_mune_l scale"))));
    }

    [Fact]
    public void The_two_Customize_switches_are_compared_only_while_it_is_loaded()
    {
        Assert.Equal(new[] { "Customize+ \"Root editing\" is on, was off" }, SetupWatch.Differences(Saved(), Now(n => n.RootEditing = true)));
        Assert.Equal(new[] { "Customize+ \"Enable Customize+\" is off, was on" }, SetupWatch.Differences(Saved(), Now(n => n.CustomizeOn = false)));
        var off = Now(n => n.CustomizeOn = false);
        Assert.Equal(new[] { "Customize+ \"Enable Customize+\" is on, was off" }, SetupWatch.Differences(off, Saved()));
        var gone = Now(n => { n.CustomizeLoaded = false; n.CustomizeOn = false; n.RootEditing = true; n.CustomizeHooksFailed = true; n.Profile = null; n.Bones.Clear(); });
        Assert.Equal(new[] { "Customize+ is not loaded" }, SetupWatch.Differences(Saved(), gone));
    }

    [Fact]
    public void Customize_switching_itself_off_after_a_failed_game_hook_is_a_change()
    {
        var failed = Now(n => n.CustomizeHooksFailed = true);
        Assert.Equal(new[] { "Customize+ has disabled itself: a game hook failed" }, SetupWatch.Differences(Saved(), failed));
        Assert.Equal(new[] { "Customize+'s game hooks work, they had failed" }, SetupWatch.Differences(failed, Saved()));
        Assert.EndsWith("Customize+ profile on with 2 bone(s) edited, its game hooks failed; \"Root editing\" off", SetupWatch.Summary(failed));
        Assert.Empty(SetupWatch.Differences(Saved(), failed, SetupPart.Penumbra | SetupPart.Mods | SetupPart.Customize));
    }

    [Fact]
    public void A_part_that_could_not_be_read_is_not_compared()
    {
        var now = Now(n => { n.Mods.Clear(); n.Bones.Clear(); n.RootEditing = true; });
        Assert.Equal(new[] { "mod \"Skin\" is off", "mod \"Walk and stance\" is off" }, SetupWatch.Differences(Saved(), now, SetupPart.Mods));
        // the collection is still vouched for when only the mod list failed
        Assert.Empty(SetupWatch.Differences(Saved(), now, SetupPart.Penumbra));
        Assert.Equal(new[] { "the collection is \"Other\", was \"Main look\"" },
            SetupWatch.Differences(Saved(), Now(n => { n.CollectionId = "c2"; n.Collection = "Other"; n.Mods.Clear(); }), SetupPart.Penumbra));
        Assert.Equal(new[] { "Customize+ \"Root editing\" is on, was off" }, SetupWatch.Differences(Saved(), now, SetupPart.Settings));
        Assert.Equal(new[] { "Customize+ no longer sets j_mune_l scale (was 1.08 1.2 1.184)", "Customize+ no longer sets j_sebo_a scale (was 1 0.95 0.9)" },
            SetupWatch.Differences(Saved(), now, SetupPart.Customize));
        Assert.Empty(SetupWatch.Differences(Saved(), now, SetupPart.None));
        Assert.Equal(5, SetupWatch.Differences(Saved(), now).Count);
    }

    [Fact]
    public void Bone_edits_are_read_from_the_profile_text_Customize_hands_out()
    {
        // shaped like Customize+ 2.2.1.3's GetByUniqueId: default values are left out of the text
        const string profile = """
            {"Bones":{
              "j_mune_l":{"Scaling":{"X":1.08,"Y":1.2,"Z":1.184},"ChildScaling":{"X":1.0,"Y":1.0,"Z":1.0}},
              "j_sebo_a":{"Scaling":{"X":1.0,"Y":0.95,"Z":0.9}},
              "j_kosi":{"Translation":{"Y":0.01},"Rotation":{"X":-5.0,"Z":0.00001},"Scaling":{"X":1.0,"Y":1.0,"Z":1.0},"PropagateScale":true,"ChildScaleIndependent":false},
              "n_hara":{"Scaling":{"X":1.0,"Y":1.0,"Z":1.0}},
              "j_asi_a_l":{"Translation":{"X":1.0,"Y":1.0,"Z":1.0},"Scaling":{"X":1.14300001,"Y":1.14299999,"Z":1.143}}
            }}
            """;
        var bones = SetupWatch.Bones(profile);
        Assert.Equal(new Dictionary<string, string>
        {
            ["j_asi_a_l position"] = "1 1 1",
            ["j_asi_a_l scale"] = "1.143 1.143 1.143",
            ["j_kosi PropagateScale"] = "on",
            ["j_kosi position"] = "0 0.01 0",
            ["j_kosi rotation"] = "-5 0 0",
            ["j_mune_l scale"] = "1.08 1.2 1.184",
            ["j_sebo_a scale"] = "1 0.95 0.9",
        }, bones);
    }

    [Fact]
    public void A_bone_scaled_to_nothing_is_an_edit_though_Customize_leaves_the_zero_out()
    {
        // Customize+ writes no "Scaling" at all for 0 0 0, and no axis that is 0
        Assert.Equal(new Dictionary<string, string> { ["j_te_l scale"] = "0 0 0" }, SetupWatch.Bones("{\"Bones\":{\"j_te_l\":{\"ChildScaling\":{\"X\":1.0,\"Y\":1.0,\"Z\":1.0}}}}"));
        Assert.Equal(new Dictionary<string, string> { ["j_te_l scale"] = "1 0 1" }, SetupWatch.Bones("{\"Bones\":{\"j_te_l\":{\"Scaling\":{\"X\":1.0,\"Z\":1.0}}}}"));
        var saved = Saved();
        Assert.Equal(new[] { "Customize+ now sets j_te_l scale to 0 0 0" }, SetupWatch.Differences(saved, Now(n => n.Bones["j_te_l scale"] = "0 0 0")));
    }

    [Fact]
    public void A_child_scale_counts_only_for_a_bone_that_scales_its_children_itself()
    {
        const string own = "{\"Bones\":{\"j_kosi\":{\"Scaling\":{\"X\":1.0,\"Y\":1.0,\"Z\":1.0},\"ChildScaling\":{\"X\":0.9,\"Y\":1.0,\"Z\":1.0},\"ChildScaleIndependent\":true}}}";
        Assert.Equal(new Dictionary<string, string> { ["j_kosi ChildScaleIndependent"] = "on", ["j_kosi child scale"] = "0.9 1 1" }, SetupWatch.Bones(own));
        const string ownZero = "{\"Bones\":{\"j_kosi\":{\"Scaling\":{\"X\":1.0,\"Y\":1.0,\"Z\":1.0},\"ChildScaleIndependent\":true}}}";
        Assert.Equal(new Dictionary<string, string> { ["j_kosi ChildScaleIndependent"] = "on", ["j_kosi child scale"] = "0 0 0" }, SetupWatch.Bones(ownZero));
        const string ownOne = "{\"Bones\":{\"j_kosi\":{\"Scaling\":{\"X\":1.0,\"Y\":1.0,\"Z\":1.0},\"ChildScaling\":{\"X\":1.0,\"Y\":1.0,\"Z\":1.0},\"ChildScaleIndependent\":true}}}";
        Assert.Empty(SetupWatch.Bones(ownOne));
        // unlinking and linking again leaves the old child scale in Customize+'s memory; its file drops it, so it is gone after a restart
        const string stale = "{\"Bones\":{\"j_kosi\":{\"Scaling\":{\"X\":1.2,\"Y\":1.0,\"Z\":1.0},\"ChildScaling\":{\"X\":1.2,\"Y\":1.2,\"Z\":1.2}}}}";
        Assert.Equal(new Dictionary<string, string> { ["j_kosi scale"] = "1.2 1 1" }, SetupWatch.Bones(stale));
        const string staleOnly = "{\"Bones\":{\"j_kosi\":{\"Scaling\":{\"X\":1.0,\"Y\":1.0,\"Z\":1.0},\"ChildScaling\":{\"X\":1.2,\"Y\":1.2,\"Z\":1.2}}}}";
        Assert.Empty(SetupWatch.Bones(staleOnly));
    }

    [Fact]
    public void A_bone_Customize_itself_counts_as_unedited_is_left_out_whole()
    {
        // BoneTransform.IsEdited: position beyond 0.00001, rotation beyond 0.1, scale away from one; switches alone do not count
        const string switchesOnly = "{\"Bones\":{\"j_kosi\":{\"Scaling\":{\"X\":1.0,\"Y\":1.0,\"Z\":1.0},\"PropagateTranslation\":true,\"PropagateRotation\":true}}}";
        Assert.Empty(SetupWatch.Bones(switchesOnly));
        const string tinyTurn = "{\"Bones\":{\"j_kosi\":{\"Rotation\":{\"X\":0.05},\"Scaling\":{\"X\":1.0,\"Y\":1.0,\"Z\":1.0}}}}";
        Assert.Empty(SetupWatch.Bones(tinyTurn));
        const string turn = "{\"Bones\":{\"j_kosi\":{\"Rotation\":{\"X\":0.5},\"Scaling\":{\"X\":1.0,\"Y\":1.0,\"Z\":1.0},\"PropagateRotation\":true}}}";
        Assert.Equal(new Dictionary<string, string> { ["j_kosi rotation"] = "0.5 0 0", ["j_kosi PropagateRotation"] = "on" }, SetupWatch.Bones(turn));
        // once the bone is edited, every value it carries is applied, the small turn too
        const string scaledWithTinyTurn = "{\"Bones\":{\"j_kosi\":{\"Rotation\":{\"X\":0.05},\"Scaling\":{\"X\":1.1,\"Y\":1.0,\"Z\":1.0}}}}";
        Assert.Equal(new Dictionary<string, string> { ["j_kosi rotation"] = "0.05 0 0", ["j_kosi scale"] = "1.1 1 1" }, SetupWatch.Bones(scaledWithTinyTurn));
        const string nudged = "{\"Bones\":{\"j_kosi\":{\"Translation\":{\"Y\":0.002},\"Scaling\":{\"X\":1.0,\"Y\":1.0,\"Z\":1.0}}}}";
        Assert.Equal(new Dictionary<string, string> { ["j_kosi position"] = "0 0.002 0" }, SetupWatch.Bones(nudged));
    }

    [Fact]
    public void A_profile_text_without_a_bone_list_is_refused()
    {
        Assert.Empty(SetupWatch.Bones("{\"Bones\":{}}"));
        Assert.Throws<FormatException>(() => SetupWatch.Bones("{}"));
        Assert.Throws<FormatException>(() => SetupWatch.Bones("[]"));
        Assert.ThrowsAny<JsonException>(() => SetupWatch.Bones("not json"));
    }

    [Fact]
    public void Without_a_saved_setup_there_is_nothing_to_show()
    {
        Assert.Equal(SetupVerdict.Hidden, SetupWatch.Judge(null, Reading(Now()), settling: false).Verdict);
        Assert.Equal(("", (ushort)0), SetupWatch.Bar(SetupVerdict.Hidden));
        Assert.Equal("", SetupWatch.Tooltip(SetupVerdict.Hidden, Nothing, default));
    }

    [Fact]
    public void A_difference_right_after_login_is_waited_out_then_counts_as_a_change()
    {
        var missing = Now(n => { n.CustomizeLoaded = false; n.Profile = null; n.Bones.Clear(); });
        var (verdict, lines) = SetupWatch.Judge(Saved(), Reading(missing), settling: true);
        Assert.Equal(SetupVerdict.Checking, verdict);
        // kept for the log; the bar and its tooltip do not show them
        Assert.Equal(new[] { "Customize+ is not loaded" }, lines);
        Assert.DoesNotContain("not loaded", SetupWatch.Tooltip(verdict, lines, SavedAt));
        Assert.DoesNotContain("not loaded", string.Join(" ", SetupWatch.Report(verdict, lines, Saved())));
        Assert.Equal("setup: Checking: Customize+ is not loaded", SetupWatch.VerdictTrace(verdict, lines));
        (verdict, lines) = SetupWatch.Judge(Saved(), Reading(missing), settling: false);
        Assert.Equal(SetupVerdict.Changed, verdict);
        Assert.Equal(new[] { "Customize+ is not loaded" }, lines);
        // a plugin that is loaded may still be reading its own data: no profile yet is not "switched off"
        var noProfileYet = Now(n => { n.Profile = null; n.Bones.Clear(); });
        Assert.Equal(SetupVerdict.Checking, SetupWatch.Judge(Saved(), Reading(noProfileYet), settling: true).Verdict);
        Assert.Equal(SetupVerdict.Changed, SetupWatch.Judge(Saved(), Reading(noProfileYet), settling: false).Verdict);
        // a setup that matches is said at once
        Assert.Equal(SetupVerdict.Ok, SetupWatch.Judge(Saved(), Reading(Now()), settling: true).Verdict);
        Assert.Equal(SetupVerdict.Ok, SetupWatch.Judge(missing, Reading(missing), settling: true).Verdict);
    }

    [Fact]
    public void What_could_not_be_read_is_said_and_never_passes_as_unchanged()
    {
        const SetupPart withoutCustomize = SetupPart.Penumbra | SetupPart.Mods | SetupPart.Settings;
        var (verdict, lines) = SetupWatch.Judge(Saved(), Reading(Now(), withoutCustomize, "Customize+ could not be read (boom)"), settling: false);
        Assert.Equal(SetupVerdict.Unknown, verdict);
        Assert.Equal(new[] { "Customize+ could not be read (boom)" }, lines);
        // also right after a login: a part that cannot be read is not something to wait out
        Assert.Equal(SetupVerdict.Unknown, SetupWatch.Judge(Saved(), Reading(Now(), withoutCustomize, "Customize+ could not be read (boom)"), settling: true).Verdict);

        (verdict, lines) = SetupWatch.Judge(Saved(), Reading(Now(n => n.Mods.Remove("skin")), withoutCustomize, "Customize+ could not be read (boom)"), settling: false);
        Assert.Equal(SetupVerdict.Changed, verdict);
        Assert.Equal(new[] { "mod \"Skin\" is off", "not checked: Customize+ could not be read (boom)" }, lines);

        Assert.Equal(SetupVerdict.Ok, SetupWatch.Judge(Saved(), Reading(Now()), settling: false).Verdict);
    }

    [Fact]
    public void The_bar_says_it_in_two_words_and_colours_only_what_needs_a_look()
    {
        Assert.Equal(("Setup OK", (ushort)0), SetupWatch.Bar(SetupVerdict.Ok));
        Assert.Equal(("Setup changed", SetupWatch.ChangedColour), SetupWatch.Bar(SetupVerdict.Changed));
        Assert.Equal(("Setup ?", SetupWatch.UnknownColour), SetupWatch.Bar(SetupVerdict.Unknown));
        Assert.Equal(("Setup ...", (ushort)0), SetupWatch.Bar(SetupVerdict.Checking));
    }

    [Fact]
    public void The_tooltip_lists_the_first_changes_and_counts_the_rest()
    {
        Assert.Equal("Mods and Customize+ edits are as saved on Dec 1 at 2:40 AM.\nClick for the window.", SetupWatch.Tooltip(SetupVerdict.Ok, Nothing, SavedAt, now: Today));
        Assert.Equal("Mods and Customize+ edits are as saved on Dec 1 at 2:40 AM.\nCustomize+ template in use: Tall\nClick for the window.",
            SetupWatch.Tooltip(SetupVerdict.Ok, Nothing, SavedAt, "Tall", Today));
        // the day it was saved and the day after are said by name
        Assert.Equal("Mods and Customize+ edits are as saved today at 2:40 AM.\nClick for the window.", SetupWatch.Tooltip(SetupVerdict.Ok, Nothing, SavedAt, now: SavedAt.AddHours(5)));
        Assert.Equal("Mods and Customize+ edits are as saved yesterday at 2:40 AM.\nClick for the window.", SetupWatch.Tooltip(SetupVerdict.Ok, Nothing, SavedAt, now: SavedAt.AddDays(1)));
        var many = Enumerable.Range(1, SetupWatch.TooltipLines + 3).Select(i => $"change {i}").ToList();
        var tooltip = SetupWatch.Tooltip(SetupVerdict.Changed, many, SavedAt, now: Today).Split('\n');
        Assert.Equal("Changed since the setup was saved on Dec 1 at 2:40 AM:", tooltip[0]);
        Assert.Equal("change 1", tooltip[1]);
        Assert.Equal($"change {SetupWatch.TooltipLines}", tooltip[SetupWatch.TooltipLines]);
        Assert.Equal("and 3 more", tooltip[SetupWatch.TooltipLines + 1]);
        Assert.Equal("Click for the window: it lists everything and can keep this state.", tooltip[^1]);
        Assert.Equal(SetupWatch.TooltipLines + 3, tooltip.Length);
        Assert.Equal("The setup could not be checked completely:\nboom\nClick for the window.", SetupWatch.Tooltip(SetupVerdict.Unknown, new[] { "boom" }, SavedAt));
        Assert.EndsWith("\nCustomize+ template in use: Other", SetupWatch.Tooltip(SetupVerdict.Changed, many, SavedAt, "Other"));
    }

    [Fact]
    public void The_chat_report_gives_every_change_and_the_way_to_keep_it()
    {
        Assert.Equal(new[]
        {
            "setup changed since it was saved on Dec 1 at 2:40 AM:",
            "- mod \"Skin\" is off",
            "undo these to go back, or keep them: /helper, then Save.",
        }, SetupWatch.Report(SetupVerdict.Changed, new[] { "mod \"Skin\" is off" }, Saved(), Today));
        Assert.Equal(new[] { "setup could not be checked completely:", "- boom" }, SetupWatch.Report(SetupVerdict.Unknown, new[] { "boom" }, null));
        Assert.Equal(new[] { "no setup is saved for this character; /helper, then Save, records the current one." }, SetupWatch.Report(SetupVerdict.Hidden, Nothing, null));
        Assert.StartsWith("setup is as saved on Dec 1 at 2:40 AM: collection \"Main look\"", Assert.Single(SetupWatch.Report(SetupVerdict.Ok, Nothing, Saved(), Today)));
        Assert.StartsWith("setup is as saved today at 2:40 AM: ", Assert.Single(SetupWatch.Report(SetupVerdict.Ok, Nothing, Saved(), SavedAt.AddHours(1))));
    }

    [Fact]
    public void The_summary_names_the_collection_the_mods_and_the_Customize_state()
    {
        Assert.Equal("collection \"Main look\" with 2 mod(s) on (Skin; Walk and stance); Customize+ profile on with 2 bone(s) edited; \"Root editing\" off",
            SetupWatch.Summary(Saved()));
        Assert.Equal("Penumbra not loaded; Customize+ not loaded", SetupWatch.Summary(new SetupSnapshot()));
        var bare = Now(n => { n.Mods.Clear(); n.Profile = null; n.Bones.Clear(); n.RootEditing = true; n.PenumbraOn = false; n.CustomizeOn = false; });
        Assert.Equal("collection \"Main look\" with no mods on, Penumbra switched off; no Customize+ profile on, \"Enable Customize+\" off; \"Root editing\" on",
            SetupWatch.Summary(bare));
        Assert.Equal("setup saved: " + SetupWatch.Summary(Saved()) + ".", SetupWatch.SavedLine(Saved()));
    }

    [Fact]
    public void A_save_without_a_plugin_says_what_it_lacks()
    {
        Assert.Null(SetupWatch.SavedWithout(Saved()));
        Assert.StartsWith("Customize+ was not loaded", SetupWatch.SavedWithout(Now(n => n.CustomizeLoaded = false)));
        Assert.StartsWith("Penumbra and Customize+ was not loaded", SetupWatch.SavedWithout(new SetupSnapshot()));
    }

    [Fact]
    public void The_command_only_tells_and_sends_a_save_or_a_forget_to_the_window()
    {
        Assert.Equal(SetupCommand.Show, SetupWatch.ParseCommand(""));
        Assert.Equal(SetupCommand.Show, SetupWatch.ParseCommand("  "));
        // a command line recalled from the chat history must not be able to overwrite the saved setup
        Assert.Equal(SetupCommand.InWindow, SetupWatch.ParseCommand(" Save "));
        Assert.Equal(SetupCommand.InWindow, SetupWatch.ParseCommand("forget"));
        Assert.Equal(SetupCommand.Invalid, SetupWatch.ParseCommand("restore"));
        Assert.Contains("/helper", SetupWatch.InWindowLine);
        Assert.DoesNotContain(Enum.GetNames<SetupCommand>(), n => n is "Save" or "Forget");
    }

    [Fact]
    public void The_question_before_a_save_shows_exactly_what_the_save_would_keep()
    {
        var (head, lines, anything) = SetupWatch.SaveQuestion(null, Saved());
        Assert.True(anything);
        Assert.Equal("Record this as the character's setup?", head);
        Assert.Equal(new[] { SetupWatch.Summary(Saved()) }, lines);

        (head, lines, anything) = SetupWatch.SaveQuestion(Saved(), Now(n => n.Mods.Remove("skin")), Today);
        Assert.True(anything);
        Assert.Equal("Keep these changes as the character's setup? They replace what was saved on Dec 1 at 2:40 AM.", head);
        Assert.Equal(new[] { "mod \"Skin\" is off" }, lines);

        (head, lines, anything) = SetupWatch.SaveQuestion(Saved(), Now(), Today);
        Assert.False(anything);
        Assert.Equal("Nothing differs from the setup saved on Dec 1 at 2:40 AM.", head);
        Assert.Equal("Nothing differs from the setup saved yesterday at 2:40 AM.", SetupWatch.SaveQuestion(Saved(), Now(), SavedAt.AddDays(1)).Head);
        Assert.Empty(lines);
    }

    // what a look writes to the entry, as the watcher does it: null when nothing is written
    private static (string Text, ushort Colour)? Look(SetupWatch.BarShown shown, SetupVerdict verdict, string? name)
    {
        var due = shown.Due(verdict, name);
        if (due is { } bar) shown.Wrote(bar);
        return due;
    }

    [Fact]
    public void The_entry_is_written_again_when_only_its_colour_changes()
    {
        var shown = new SetupWatch.BarShown();
        Assert.Equal(("Tall", SetupWatch.ChangedColour), Look(shown, SetupVerdict.Changed, "Tall"));
        Assert.Null(Look(shown, SetupVerdict.Changed, "Tall"));
        // a save makes the same name fine again: the orange has to go
        Assert.Equal(("Tall", (ushort)0), Look(shown, SetupVerdict.Ok, "Tall"));
        Assert.Null(Look(shown, SetupVerdict.Ok, "Tall"));
        Assert.Equal(("Tall", SetupWatch.ChangedColour), Look(shown, SetupVerdict.Changed, "Tall"));
        shown.Clear();
        Assert.Equal(("Tall", SetupWatch.ChangedColour), Look(shown, SetupVerdict.Changed, "Tall"));
    }

    [Fact]
    public void The_entry_follows_the_name_switch_and_a_write_that_failed_stays_due()
    {
        var shown = new SetupWatch.BarShown();
        Assert.Equal(("Setup OK", (ushort)0), Look(shown, SetupVerdict.Ok, null));
        Assert.Equal(("Tall", (ushort)0), Look(shown, SetupVerdict.Ok, "Tall"));
        Assert.Equal(("Setup OK", (ushort)0), Look(shown, SetupVerdict.Ok, null));
        // asked for and never written
        Assert.Equal(("Tall", SetupWatch.ChangedColour), shown.Due(SetupVerdict.Changed, "Tall"));
        Assert.Equal(("Tall", SetupWatch.ChangedColour), shown.Due(SetupVerdict.Changed, "Tall"));
        Assert.Equal(("Tall", SetupWatch.ChangedColour), Look(shown, SetupVerdict.Changed, "Tall"));
        Assert.Null(shown.Due(SetupVerdict.Changed, "Tall"));
    }

    [Fact]
    public void The_entry_always_holds_what_the_verdict_and_the_name_give()
    {
        var verdicts = new[] { SetupVerdict.Ok, SetupVerdict.Changed, SetupVerdict.Unknown, SetupVerdict.Checking };
        var names = new[] { null, "Tall", "Other body", "  " };
        var random = new Random(7);
        var shown = new SetupWatch.BarShown();
        (string Text, ushort Colour)? entry = null;
        var (writes, looks) = (0, 0);
        for (var step = 0; step < 2000; step++)
        {
            // the entry was hidden in between
            if (random.Next(20) == 0)
            {
                shown.Clear();
                entry = null;
            }
            var (verdict, name) = (verdicts[random.Next(verdicts.Length)], names[random.Next(names.Length)]);
            var before = entry;
            if (Look(shown, verdict, name) is { } written)
            {
                // never a write of what is there already
                Assert.NotEqual(before, written);
                entry = written;
                writes++;
            }
            looks++;
            Assert.Equal(SetupWatch.Bar(verdict, name), entry);
            Assert.Null(Look(shown, verdict, name));
        }
        Assert.InRange(writes, 1, looks - 1);
    }

    [Fact]
    public void The_bar_can_name_the_template_in_use_and_cuts_a_long_name()
    {
        // the name alone, told apart by its colour
        Assert.Equal(("Tall", (ushort)0), SetupWatch.Bar(SetupVerdict.Ok, "Tall"));
        Assert.Equal(("Other body", SetupWatch.ChangedColour), SetupWatch.Bar(SetupVerdict.Changed, " Other body "));
        Assert.Equal(("Tall", SetupWatch.ChangedColour), SetupWatch.Bar(SetupVerdict.Changed, "Tall"));
        Assert.NotEqual(SetupWatch.Bar(SetupVerdict.Ok, "Tall").Colour, SetupWatch.Bar(SetupVerdict.Changed, "Tall").Colour);
        // without a name the words stay: nothing else would say which it is
        Assert.Equal(("Setup OK", (ushort)0), SetupWatch.Bar(SetupVerdict.Ok, null));
        Assert.Equal(("Setup OK", (ushort)0), SetupWatch.Bar(SetupVerdict.Ok, "  "));
        Assert.Equal(("", (ushort)0), SetupWatch.Bar(SetupVerdict.Hidden, "Tall"));
        // while waiting, or with a part unread, the name is as unsure as the rest and stays out
        Assert.Equal(("Setup ...", (ushort)0), SetupWatch.Bar(SetupVerdict.Checking, "Tall"));
        Assert.Equal(("Setup ?", SetupWatch.UnknownColour), SetupWatch.Bar(SetupVerdict.Unknown, "Tall"));
        var longName = new string('a', SetupWatch.NameLength + 10);
        var shown = SetupWatch.Bar(SetupVerdict.Ok, longName).Text;
        Assert.Equal(new string('a', SetupWatch.NameLength - 3) + "...", shown);
        Assert.Equal(new string('b', SetupWatch.NameLength), SetupWatch.Short(new string('b', SetupWatch.NameLength)));
        // a character made of two units is not cut in half
        var paired = new string('c', SetupWatch.NameLength - 4) + "\U0001F407" + new string('c', 10);
        Assert.Equal(new string('c', SetupWatch.NameLength - 4) + "...", SetupWatch.Short(paired));
    }

    [Fact]
    public void An_answer_counts_only_for_the_character_and_the_moment_it_was_asked_for()
    {
        var asked = new DateTime(2026, 12, 1, 3, 0, 0, DateTimeKind.Utc);
        Assert.Null(SetupWatch.Refusal(7, 7, asked, asked.AddSeconds(5)));
        Assert.Null(SetupWatch.Refusal(7, 7, asked, asked.AddSeconds(SetupWatch.QuestionSeconds)));
        Assert.Equal("another character is logged in than the one the question was about", SetupWatch.Refusal(7, 8, asked, asked.AddSeconds(5)));
        Assert.Equal("no character is logged in", SetupWatch.Refusal(7, 0, asked, asked.AddSeconds(5)));
        Assert.Equal("no character is logged in", SetupWatch.Refusal(0, 0, asked, asked.AddSeconds(5)));
        Assert.Equal("the question was asked too long ago; ask again", SetupWatch.Refusal(7, 7, asked, asked.AddSeconds(SetupWatch.QuestionSeconds + 1)));
    }

    [Fact]
    public void A_profile_with_several_templates_is_named_by_all_of_them()
    {
        Assert.Equal("Tall", SetupWatch.TemplateName(new[] { "Tall" }));
        Assert.Equal("Tall + Wide", SetupWatch.TemplateName(new[] { " Tall ", "", "Wide" }));
        Assert.Null(SetupWatch.TemplateName(Array.Empty<string>()));
        Assert.Null(SetupWatch.TemplateName(new[] { " " }));
    }

    [Fact]
    public void The_name_in_the_bar_is_on_unless_the_file_says_off()
    {
        Assert.True(SetupWatch.ReadNameSwitch(false, null));
        Assert.True(SetupWatch.ReadNameSwitch(true, "on"));
        Assert.True(SetupWatch.ReadNameSwitch(true, null));
        Assert.False(SetupWatch.ReadNameSwitch(true, " OFF "));
    }

    [Fact]
    public void Each_character_has_its_own_file()
    {
        Assert.Equal("setup-00000000000000FF.json", SetupWatch.FileName(255));
        Assert.NotEqual(SetupWatch.FileName(1), SetupWatch.FileName(2));
    }

    [Fact]
    public void The_log_line_carries_the_verdict_and_its_reasons()
    {
        Assert.Equal("setup: Ok", SetupWatch.VerdictTrace(SetupVerdict.Ok, Nothing));
        Assert.Equal("setup: Changed: a | b", SetupWatch.VerdictTrace(SetupVerdict.Changed, new[] { "a", "b" }));
    }

    [Fact]
    public void The_once_a_login_log_line_says_what_was_read_and_how_long_it_took()
    {
        Assert.Equal("setup: reads: " + SetupWatch.Summary(Saved()) + " (0.42 ms)", SetupWatch.ReadTrace(Reading(Saved()), 0.42));
        Assert.Equal("setup: reads only Penumbra, Mods: Customize+ could not be read (boom) (12 ms)",
            SetupWatch.ReadTrace(Reading(Saved(), SetupPart.Penumbra | SetupPart.Mods, "Customize+ could not be read (boom)"), 12.0));
    }

    [Fact]
    public void The_five_minute_log_line_gives_the_mean_its_two_parts_and_the_longest_look_with_its_time()
    {
        Assert.Equal("setup: 150 look(s), mean 0.5 ms (Penumbra 0.3, Customize+ 0.2), longest 2.25 ms at 03:33:05",
            SetupWatch.StatsTrace(150, 75, 45, 30, 2.25, new DateTime(2026, 12, 1, 3, 33, 5)));
        Assert.Equal("setup: 0 look(s)", SetupWatch.StatsTrace(0, 0, 0, 0, 0, default));
        Assert.Equal("setup: first look took 130.6 ms", SetupWatch.FirstLookTrace(130.6));
    }

    [Fact]
    public void The_saved_setup_reads_as_labelled_values()
    {
        var facts = SetupWatch.Facts(Saved(), Today);
        Assert.Equal("Today at 2:40 AM", SetupWatch.Facts(Saved(), SavedAt.AddHours(3))[0].Value);
        Assert.Equal(new[] { "Saved", "Penumbra collection", "Mods on", "Bones edited", "Root editing", "Leg gear rule" }, facts.Select(f => f.Label));
        Assert.Equal("Dec 1 at 2:40 AM", facts[0].Value);
        Assert.Equal("Main look", facts[1].Value);
        Assert.Equal("2", facts[2].Value);
        Assert.Equal(new[] { "Skin", "Walk and stance" }, facts[2].Items);
        Assert.Equal(("2", "off", "none"), (facts[3].Value, facts[4].Value, facts[5].Value));
        Assert.All(facts.Where(f => f.Label != "Mods on"), f => Assert.Null(f.Items));
    }

    [Fact]
    public void The_saved_setup_says_what_was_off_or_not_loaded()
    {
        var bare = SetupWatch.Facts(Now(s => { s.PenumbraLoaded = false; s.CustomizeLoaded = false; }));
        Assert.Equal(new[] { ("Penumbra", "not loaded"), ("Customize+", "not loaded") }, bare.Skip(1).Select(f => (f.Label, f.Value)));

        var off = SetupWatch.Facts(Now(s => { s.PenumbraOn = false; s.CustomizeOn = false; s.CustomizeHooksFailed = true; s.Profile = null; s.RootEditing = true; }));
        Assert.Contains(off, f => f is { Label: "Penumbra", Value: "switched off" });
        Assert.Contains(off, f => f is { Label: "Customize+", Value: "\"Enable Customize+\" off" });
        Assert.Contains(off, f => f is { Label: "Customize+ game hooks", Value: "failed" });
        Assert.Contains(off, f => f is { Label: "Customize+ profile", Value: "none on" });
        Assert.Contains(off, f => f is { Label: "Root editing", Value: "on" });
        Assert.DoesNotContain(off, f => f.Label.StartsWith("Bones edited", StringComparison.Ordinal));
    }

    [Fact]
    public void A_saved_leg_gear_rule_shows_both_bodies()
    {
        var rule = new LegRule { Profile = "11111111-1111-1111-1111-111111111111", Template = "22222222-2222-2222-2222-222222222222", Models = new List<int> { 700 } };
        var facts = SetupWatch.Facts(Now(s =>
        {
            s.Rule = rule;
            s.BonesListed = new Dictionary<string, string> { ["j_sebo_a scale"] = "1 0.95 0.9" };
        }));
        Assert.Contains(facts, f => f is { Label: "Bones edited under other leg gear", Value: "2" });
        Assert.Contains(facts, f => f is { Label: "Bones edited under 2B-shaped leg gear", Value: "1" });
        Assert.Contains(facts, f => f is { Label: "Leg gear rule", Value: "on (leg models: 700)" });
    }
}
