using XIVHelper.Setup;
using Xunit;

namespace XIVHelper.Tests;

// the rule's ticks against the dropdowns, on a profile in memory: no watcher, no window
public partial class LegRuleTests
{
    private static readonly string[] Endings = { "x1.0", "x1.2", "x1.5", "x2.0" };

    private static string Wide(int at) => $"aaaaaaaa-0000-0000-0000-00000000000{at}";

    private static string Slim(int at) => $"bbbbbbbb-0000-0000-0000-00000000000{at}";

    private static string ShortWide(int at) => $"cccccccc-0000-0000-0000-00000000000{at}";

    private static string ShortSlim(int at) => $"dddddddd-0000-0000-0000-00000000000{at}";

    // one template without edits and four sets of two
    private static List<SetupTemplate> Kept()
    {
        var rows = new List<SetupTemplate> { Empty(Lone, "Unchanged") };
        for (var at = 0; at < Endings.Length; at++)
        {
            rows.Add(Row(Wide(at), $"Tall with hips ({Endings[at]})"));
            rows.Add(Row(Slim(at), $"Tall ({Endings[at]})"));
        }
        return rows;
    }

    // plus two sets of other names
    private static List<SetupTemplate> KeptWithOthers()
    {
        var rows = Kept();
        for (var at = 0; at < 2; at++)
        {
            rows.Add(Row(ShortWide(at), $"Short with hips ({Endings[at]})"));
            rows.Add(Row(ShortSlim(at), $"Short ({Endings[at]})"));
        }
        return rows;
    }

    private static LegRule Set(int at) => Pair(700) with { Template = Wide(at), Listed = Slim(at) };

    private sealed class Game
    {
        private readonly List<SetupTemplate> templates;
        private readonly HashSet<string> ticked = new();
        private List<string> waiting = new();
        private bool? setFor;
        // false from a stored rule until the next look, as in the watcher
        private bool fits;

        public LegRule Rule { get; private set; }

        public bool Shaped { get; private set; }

        // fromFile: as read at a login, with no change to remember
        public Game(List<SetupTemplate> templates, LegRule rule, bool fromFile = false)
        {
            this.templates = templates;
            Rule = fromFile ? LegRules.Copy(rule) : LegRules.Remembering(null, rule, templates);
            Look();
        }

        public List<SetupTemplate> Rows() => templates.ConvertAll(row => row with { On = ticked.Contains(row.Id) });

        public string Name(string id) => id.Length == 0 ? "" : templates.First(row => row.Id == id).Name;

        public List<string> Ticked() => ticked.OrderBy(id => id).ToList();

        // look false: the look after the press did not come, so the rows wait for a later one
        public void Press(LegRule next, bool named = false, bool look = true)
        {
            var before = Rule;
            Rule = LegRules.Remembering(before, next, Rows(), named);
            Assert.Null(LegRules.Fault(Rule));
            waiting = LegRules.ToLetGo(waiting, before, Rule);
            setFor = null;
            fits = false;
            if (look) Look();
        }

        public void Wear(bool shaped)
        {
            Shaped = shaped;
            if (!Rule.On || !fits) return;
            if (LegRules.Settled(Rule, setFor, Shaped)) setFor = Shaped;
            else Switch();
        }

        public void Delete(params string[] ids)
        {
            templates.RemoveAll(row => ids.Contains(row.Id));
            ticked.ExceptWith(ids);
        }

        private void Switch()
        {
            var (tick, untick) = LegRules.Calls(Rule, Shaped);
            if (tick is not null) ticked.Add(tick);
            if (untick is not null) ticked.Remove(untick);
            setFor = Shaped;
        }

        public void Look()
        {
            if (!Rule.On) return;
            fits = true;
            if (LegRules.Ticks(Rule, Shaped).Any(want => ticked.Contains(want.Key) != want.Value)) Switch();
            else setFor = Shaped;
            ticked.ExceptWith(waiting);
            waiting.Clear();
        }

        // the window fills its two dropdowns from Choices
        public (string Other, string Shaped) Shown()
        {
            var (ids, chosen) = LegRules.Choices(Rows(), Rule, listed: false);
            var (others, other) = LegRules.Choices(Rows(), Rule, listed: true);
            return (ids[chosen], others[other]);
        }

        public bool Looked => !Rule.On || fits;

        // a rule that is off leaves the rows alone
        public void Exact()
        {
            if (!Rule.On) return;
            var due = Shaped ? Shown().Shaped : Shown().Other;
            Assert.Equal(due.Length == 0 ? new List<string>() : new List<string> { due }, Ticked());
        }

        public void Follows()
        {
            Look();
            Exact();
        }

        // null without a set chip
        public (string Other, string Shaped)? Arrangement()
        {
            var sets = LegRules.SetList(Rows(), Rule).Sets.Where(set => set.Rule.Template != Lone).ToList();
            var names = sets.ConvertAll(set => (LegRules.Tagged(Name(set.Rule.Template)).Stem, LegRules.Tagged(Name(set.Rule.Listed)).Stem));
            Assert.True(names.Distinct().Count() <= 1, string.Join(" | ", names.Distinct()));
            return names.Count == 0 ? null : names[0];
        }

        public (string Other, string Shaped) Names() => (LegRules.Tagged(Name(Rule.Template)).Stem, LegRules.Tagged(Name(Rule.Listed)).Stem);
    }

    [Fact]
    public void The_rows_to_let_go_are_those_waiting_and_those_dropped_without_the_ones_the_rule_names()
    {
        Assert.Equal(new[] { Hips, Base }, LegRules.ToLetGo(new List<string>(), Pair(700), StrongPair));
        Assert.Equal(new[] { Lone, Hips, Base }, LegRules.ToLetGo(new[] { Lone.ToUpperInvariant() }, Pair(700), StrongPair));
        Assert.Equal(new[] { Hips }, LegRules.ToLetGo(new[] { Hips, Strong }, Pair(700), StrongPair with { Listed = Base }));
        Assert.Empty(LegRules.ToLetGo(new[] { Lone }, Pair(700), null));
        Assert.Empty(LegRules.ToLetGo(new[] { Lone }, null, Pair(700)));
        Assert.Empty(LegRules.ToLetGo(new[] { Lone }, Pair(700), StrongPair with { Profile = "99999999-0000-0000-0000-999999999999" }));
        // off: the rows wait for the switch back on
        Assert.Equal(new[] { Lone, Hips, Base }, LegRules.ToLetGo(new[] { Lone }, Pair(700), StrongPair with { On = false }));
        Assert.Equal(new[] { Lone, Hips, Base }, LegRules.ToLetGo(new[] { Lone }, Pair(700) with { On = false }, StrongPair with { On = false }));
        Assert.Equal(new[] { Lone }, LegRules.ToLetGo(new[] { Lone, Lone }, Pair(700) with { On = false }, Pair(700)));
        Assert.Equal(new[] { Lone }, LegRules.ToLetGo(new[] { Lone }, Pair(700), Pair(700) with { On = false }));
    }

    [Fact]
    public void What_is_ticked_is_what_the_dropdown_for_the_leg_gear_drawn_shows()
    {
        var rules = new[]
        {
            Set(0),
            Set(0) with { Listed = "" },
            Set(0) with { Listed = Wide(0) },
            Set(0) with { Template = Slim(2), Listed = Wide(2) },
            Set(0) with { Template = Lone, Listed = Lone },
            Set(0) with { Template = Lone, Listed = "" },
        };
        foreach (var rule in rules)
        {
            var game = new Game(Kept(), rule);
            game.Exact();
            foreach (var shaped in new[] { false, true, true, false, true })
            {
                // before any look
                game.Wear(shaped);
                game.Exact();
                game.Follows();
            }
        }
    }

    [Fact]
    public void The_dropdowns_are_filled_from_the_rule_so_what_they_show_is_its_two_templates_or_nothing()
    {
        var game = new Game(Kept(), Set(1));
        Assert.Equal((Wide(1), Slim(1)), game.Shown());
        game.Press(game.Rule with { Listed = "" });
        Assert.Equal((Wide(1), ""), game.Shown());
        game.Press(game.Rule with { Listed = Wide(1) });
        Assert.Equal((Wide(1), Wide(1)), game.Shown());
        game.Press(LegRules.Picked(game.Rule, Profile, Lone));
        Assert.Equal((Lone, Wide(1)), game.Shown());
    }

    [Fact]
    public void A_pick_in_either_dropdown_is_ticked_and_what_it_replaced_is_let_go()
    {
        foreach (var shaped in new[] { false, true })
        {
            var game = new Game(Kept(), Set(0));
            game.Wear(shaped);
            foreach (var id in Kept().ConvertAll(row => row.Id))
            {
                game.Press(LegRules.Picked(game.Rule, Profile, id));
                game.Exact();
                game.Press(game.Rule with { Listed = id });
                game.Exact();
                Assert.Equal(new[] { id }, game.Ticked());
                game.Press(game.Rule with { Listed = "" });
                game.Exact();
                Assert.Equal(shaped ? Array.Empty<string>() : new[] { id }, game.Ticked());
            }
        }
    }

    [Fact]
    public void A_chip_puts_its_two_templates_in_the_dropdowns_and_on_the_body_from_any_arrangement()
    {
        var starts = new[]
        {
            Set(1),
            Set(1) with { Template = Slim(1), Listed = Wide(1) },
            Set(1) with { Template = Slim(3), Listed = Slim(3) },
            Set(1) with { Template = Wide(2), Listed = "" },
            Set(1) with { Template = Wide(3), Listed = Slim(0) },
            Set(1) with { Template = Lone, Listed = Lone },
        };
        foreach (var start in starts)
            foreach (var shaped in new[] { false, true })
                for (var chip = 0; chip <= Endings.Length; chip++)
                {
                    var game = new Game(Kept(), Set(1));
                    game.Wear(shaped);
                    game.Press(start);
                    game.Exact();
                    var sets = LegRules.SetList(game.Rows(), game.Rule).Sets;
                    Assert.Equal(new[] { "Unchanged" }.Concat(Endings), sets.ConvertAll(set => set.Label));
                    game.Press(sets[chip].Rule);
                    Assert.Equal(chip == 0 ? (Lone, Lone) : (Wide(chip - 1), Slim(chip - 1)), game.Shown());
                    Assert.Equal(chip, LegRules.SetList(game.Rows(), game.Rule).Chosen);
                    game.Exact();
                    Assert.Equal(new[] { chip == 0 ? Lone : shaped ? Slim(chip - 1) : Wide(chip - 1) }, game.Ticked());
                    game.Wear(!shaped);
                    game.Exact();
                }
    }

    [Fact]
    public void Switching_the_rule_on_puts_right_what_was_changed_while_it_was_off()
    {
        foreach (var shaped in new[] { false, true })
        {
            var game = new Game(Kept(), Set(0));
            game.Wear(shaped);
            game.Press(game.Rule with { On = false });
            game.Wear(!shaped);
            game.Press(Set(2) with { On = false });
            game.Press(LegRules.Picked(game.Rule, Profile, Slim(3)));
            game.Press(Set(1) with { On = false });
            game.Press(game.Rule with { On = true });
            game.Exact();
            Assert.Equal(new[] { shaped ? Wide(1) : Slim(1) }, game.Ticked());
            // let go of before the switch off, unticked after the switch on
            game.Press(Set(3), look: false);
            game.Press(game.Rule with { On = false });
            game.Press(game.Rule with { On = true });
            game.Exact();
            Assert.Equal(new[] { shaped ? Wide(3) : Slim(3) }, game.Ticked());
        }
    }

    [Fact]
    public void Several_presses_before_the_next_look_leave_only_the_last_choice_ticked()
    {
        var game = new Game(Kept(), Set(0));
        game.Press(Set(1), look: false);
        game.Press(Set(2) with { Template = Slim(2), Listed = Wide(2) }, look: false);
        game.Press(Set(0), look: false);
        game.Press(LegRules.SetList(game.Rows(), game.Rule).Sets[0].Rule, look: false);
        game.Press(Set(3), look: false);
        Assert.False(game.Looked);
        game.Follows();
        Assert.Equal(new[] { Wide(3) }, game.Ticked());
    }

    [Fact]
    public void Holding_the_row_names_the_sets_after_the_dropdowns_and_every_chip_follows_from_then_on()
    {
        var game = new Game(Kept(), Set(1));
        Assert.Equal(("Tall with hips", "Tall"), game.Arrangement());
        game.Press(Set(1) with { Template = Slim(1), Listed = Wide(1) });
        Assert.Equal(("Tall with hips", "Tall"), game.Arrangement());
        Assert.Equal(("Tall with hips", "Tall"), LegRules.Renamable(game.Rows(), game.Rule));
        game.Press(game.Rule, named: true);
        Assert.Equal(("Tall", "Tall with hips"), game.Arrangement());
        Assert.Null(LegRules.Renamable(game.Rows(), game.Rule));
        Assert.Equal((Slim(1), Wide(1)), game.Shown());
        game.Exact();
        game.Press(LegRules.SetList(game.Rows(), game.Rule).Sets[3].Rule);
        Assert.Equal((Slim(2), Wide(2)), game.Shown());
        game.Exact();
        // and back the same way
        game.Press(LegRules.Picked(game.Rule, Profile, Wide(2)));
        game.Press(game.Rule with { Listed = Slim(2) });
        Assert.Equal(("Tall", "Tall with hips"), game.Arrangement());
        game.Press(game.Rule, named: true);
        Assert.Equal(("Tall with hips", "Tall"), game.Arrangement());
        game.Exact();
    }

    [Fact]
    public void Templates_of_other_names_picked_in_the_dropdowns_start_sets_of_their_own()
    {
        var game = new Game(KeptWithOthers(), Set(1));
        game.Press(LegRules.Picked(game.Rule, Profile, ShortWide(0)));
        game.Press(game.Rule with { Listed = ShortSlim(0) });
        Assert.Equal(("Short with hips", "Short"), game.Arrangement());
        Assert.Equal(new[] { "Unchanged", "x1.0", "x1.2" }, LegRules.SetList(game.Rows(), game.Rule).Sets.ConvertAll(set => set.Label));
        game.Press(LegRules.SetList(game.Rows(), game.Rule).Sets[2].Rule);
        Assert.Equal((ShortWide(1), ShortSlim(1)), game.Shown());
        game.Exact();
        // the other way round is an experiment here too
        game.Press(game.Rule with { Template = ShortSlim(1), Listed = ShortWide(1) });
        Assert.Equal(("Short with hips", "Short"), game.Arrangement());
    }

    [Fact]
    public void Deleting_the_remembered_set_leaves_the_sets_to_its_namesakes_and_not_to_what_the_dropdowns_hold()
    {
        var game = new Game(Kept(), Set(2));
        game.Press(Set(0) with { Template = Slim(0), Listed = Wide(0) });
        game.Delete(Wide(2), Slim(2));
        Assert.Equal(("Tall with hips", "Tall"), game.Arrangement());
        Assert.Equal(new[] { "Unchanged", "x1.0", "x1.2", "x2.0" }, LegRules.SetList(game.Rows(), game.Rule).Sets.ConvertAll(set => set.Label));
        Assert.Equal(-1, LegRules.SetList(game.Rows(), game.Rule).Chosen);
        Assert.Equal(("Tall with hips", "Tall"), LegRules.Renamable(game.Rows(), game.Rule));
        game.Press(LegRules.SetList(game.Rows(), game.Rule).Sets[3].Rule);
        Assert.Equal((Wide(3), Slim(3)), game.Shown());
        Assert.Equal((Wide(3), Slim(3)), (game.Rule.FamilyTemplate, game.Rule.FamilyListed));
        game.Exact();
        // one of the two gone is enough; with no namesake left the rule's own names serve
        game.Delete(Slim(3));
        game.Press(Set(0) with { Template = Slim(0), Listed = Wide(0) });
        Assert.Equal(("Tall with hips", "Tall"), game.Arrangement());
        var none = new Game(new List<SetupTemplate> { Row(Base, "Tall"), Row(Hips, "Tall with hips") },
            Pair(700) with { Template = Base, Listed = Hips, FamilyTemplate = Gone, FamilyListed = Lone2, FamilyName = "Wide", FamilyListedName = "Slim" }, fromFile: true);
        Assert.Equal(("Tall", "Tall with hips"), none.Arrangement());
    }

    [Fact]
    public void The_remembered_names_are_read_from_a_file_as_written_and_follow_the_templates_when_those_are_renamed()
    {
        var kept = LegRules.Remembering(null, Set(1), Kept());
        Assert.Equal(("Tall with hips", "Tall"), (kept.FamilyName, kept.FamilyListedName));
        var (read, error) = LegRules.FromJson(LegRules.ToJson(kept));
        Assert.Null(error);
        Assert.Equal((Wide(1), Slim(1), "Tall with hips", "Tall"), (read!.FamilyTemplate, read.FamilyListed, read.FamilyName, read.FamilyListedName));
        var (spaced, _) = LegRules.FromJson(LegRules.ToJson(kept).Replace("\"Tall with hips\"", "\"  Tall with hips \"").Replace("\"FamilyListedName\": \"Tall\"", "\"FamilyListedName\": null"));
        Assert.Equal(("Tall with hips", ""), (spaced!.FamilyName, spaced.FamilyListedName));
        Assert.True(LegRules.Same(Set(1), kept));
        // renamed in Customize+
        var renamed = Kept().ConvertAll(row => row with { Name = row.Name.Replace("Tall with hips", "Wide").Replace("Tall (", "Slim (") });
        var game = new Game(renamed, kept, fromFile: true);
        Assert.Equal(("Wide", "Slim"), game.Arrangement());
        game.Press(LegRules.SetList(game.Rows(), game.Rule).Sets[1].Rule);
        Assert.Equal(("Wide", "Slim"), (game.Rule.FamilyName, game.Rule.FamilyListedName));
        var single = LegRules.Remembering(null, Set(1) with { Listed = "" }, Kept());
        Assert.Equal(("Tall with hips", ""), (single.FamilyName, single.FamilyListedName));
        var both = LegRules.Remembering(null, Set(1) with { Listed = Wide(1) }, Kept());
        Assert.Equal(("Tall with hips", "Tall with hips"), (both.FamilyName, both.FamilyListedName));
    }

    [Fact]
    public void A_rule_from_an_earlier_build_that_holds_the_pair_the_other_way_round_is_put_right_by_two_picks_and_a_hold()
    {
        var game = new Game(Kept(), Set(1) with { Template = Slim(1), Listed = Wide(1) }, fromFile: true);
        // nothing says which way round is meant
        Assert.Equal(("Tall", "Tall with hips"), game.Arrangement());
        Assert.Null(LegRules.Renamable(game.Rows(), game.Rule));
        game.Press(LegRules.SetList(game.Rows(), game.Rule).Sets[1].Rule);
        Assert.Equal(("Tall", "Tall with hips"), game.Arrangement());
        game.Press(LegRules.Picked(game.Rule, Profile, Wide(0)));
        game.Press(game.Rule with { Listed = Slim(0) });
        Assert.Equal(("Tall", "Tall with hips"), LegRules.Renamable(game.Rows(), game.Rule));
        game.Press(game.Rule, named: true);
        Assert.Equal(("Tall with hips", "Tall"), game.Arrangement());
        game.Exact();
        // the right way round in the file is kept from the first change on
        var right = new Game(Kept(), Set(1), fromFile: true);
        right.Press(LegRules.With(right.Rule, 701));
        right.Press(Set(1) with { Template = Slim(1), Listed = Wide(1) });
        Assert.Equal(("Tall with hips", "Tall"), right.Arrangement());
    }

    [Fact]
    public void Through_a_long_run_of_presses_and_leg_gear_the_profile_follows_and_the_sets_keep_their_arrangement()
    {
        var random = new Random(20261202);
        var game = new Game(KeptWithOthers(), Set(0));
        var ids = KeptWithOthers().ConvertAll(row => row.Id);
        var seen = new HashSet<string>();
        var (held, renamed, late) = (0, 0, 0);
        for (var step = 0; step < 6000; step++)
        {
            var (sets, chosen) = LegRules.SetList(game.Rows(), game.Rule);
            var before = game.Arrangement();
            var look = random.Next(4) != 0;
            var kind = random.Next(10);
            // what the step may do to the sets' arrangement
            var may = "keep";
            switch (kind)
            {
                case 0:
                    var chip = sets[random.Next(sets.Count)];
                    game.Press(chip.Rule, look: look);
                    Assert.True(chip.Rule.Template == Lone || game.Names() == before, $"{game.Names()} at step {step}");
                    if (game.Rule.Listed.Length > 0) Assert.Equal(LegRules.Tagged(game.Name(game.Rule.Template)).Tag, LegRules.Tagged(game.Name(game.Rule.Listed)).Tag);
                    Assert.True(LegRules.SetList(game.Rows(), game.Rule).Chosen >= 0);
                    break;
                case 1:
                    if (LegRules.Step(sets, chosen, random.Next(2) == 0 ? -1 : 1) is { } stepped) game.Press(stepped, look: look);
                    break;
                case 2:
                    if (LegRules.Back(game.Rows(), game.Rule) is { } back) game.Press(back, look: look);
                    may = "names";
                    break;
                case 3:
                    game.Press(LegRules.Picked(game.Rule, Profile, ids[random.Next(ids.Count)]), look: look);
                    may = "names";
                    break;
                case 4:
                    game.Press(game.Rule with { Listed = random.Next(4) == 0 ? "" : ids[random.Next(ids.Count)] }, look: look);
                    may = "names";
                    break;
                case 5:
                    game.Press(LegRules.With(game.Rule, 700 + random.Next(3)), look: look);
                    break;
                case 6:
                    game.Wear(!game.Shaped);
                    break;
                case 7:
                    game.Press(game.Rule with { On = !game.Rule.On }, look: look);
                    break;
                case 8:
                    if (LegRules.Renamable(game.Rows(), game.Rule) is null) break;
                    game.Press(game.Rule, named: true, look: look);
                    may = "own";
                    held++;
                    break;
                default:
                    game.Look();
                    break;
            }
            if (game.Looked) game.Exact();
            else late++;
            Assert.Equal((game.Rule.Template, game.Rule.Listed), game.Shown());
            var after = game.Arrangement();
            if (may == "own") Assert.Equal(game.Names(), after);
            else if (after != before)
            {
                // only a name from outside the sets moves them
                Assert.True(may == "names", $"{before} became {after} at step {step}, kind {kind}");
                var old = before is { } was ? new[] { was.Other, was.Shaped } : Array.Empty<string>();
                Assert.Contains(new[] { game.Names().Other, game.Names().Shaped }, name => name.Length > 0 && !old.Contains(name));
                renamed++;
            }
            seen.Add($"{game.Names()}|{after}|{game.Shaped}|{game.Rule.On}");
        }
        game.Press(game.Rule with { On = true });
        game.Exact();
        // coverage of the run itself
        Assert.Contains(seen, state => state.StartsWith("(Tall, Tall with hips)|(Tall with hips, Tall)"));
        Assert.Contains(seen, state => state.StartsWith("(Unchanged, Unchanged)|"));
        Assert.Contains(seen, state => state.Contains("|(Short with hips, Short)|"));
        Assert.True(held > 20 && renamed > 20 && late > 200 && seen.Count > 200, $"{held} holds, {renamed} renames, {late} late looks, {seen.Count} states");
    }

    [Fact]
    public void Through_a_long_run_of_marks_arrows_and_presses_the_arrows_land_on_marked_sets_and_the_marks_stay_as_set()
    {
        var random = new Random(20261205);
        var game = new Game(KeptWithOthers(), Set(0));
        var ids = KeptWithOthers().ConvertAll(row => row.Id);
        // the marks as the player set them, by label
        var marks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var (onMarked, plainSteps, roundsDown, roundsUp, flips, noWay, still) = (0, 0, 0, 0, 0, 0, 0);
        for (var step = 0; step < 4000; step++)
        {
            var (sets, chosen) = LegRules.SetList(game.Rows(), game.Rule);
            var look = random.Next(4) != 0;
            switch (random.Next(9))
            {
                case 0:
                case 1:
                    // a right-click on a chip
                    var label = sets[random.Next(sets.Count)].Label;
                    var shown = game.Shown();
                    // rows still waiting for a look from an earlier press are not this press's doing
                    var settled = game.Looked;
                    var ticked = game.Ticked();
                    game.Press(LegRules.Marking(game.Rule, label), look: look);
                    if (!marks.Remove(label)) marks.Add(label);
                    flips++;
                    // a mark moves no template
                    Assert.Equal(shown, game.Shown());
                    if (settled)
                    {
                        Assert.Equal(ticked, game.Ticked());
                        still++;
                    }
                    break;
                case 2:
                case 3:
                case 4:
                    var by = random.Next(2) == 0 ? -1 : 1;
                    var places = Enumerable.Range(0, sets.Count).Where(at => marks.Contains(sets[at].Label)).ToList();
                    Assert.Equal(places, LegRules.MarkedPlaces(sets, game.Rule));
                    if (LegRules.Step(sets, chosen, by, game.Rule) is not { } stepped)
                    {
                        // nowhere to go: no place in the list, no other choice, or the only marked set is the one in use
                        Assert.True(chosen < 0 || (places.Count == 0 ? sets.Count == 1 : places.SequenceEqual(new[] { chosen })),
                            $"no step from {chosen} by {by} with marks at {string.Join(",", places)} at step {step}");
                        noWay++;
                        break;
                    }
                    game.Press(stepped, look: look);
                    var landed = LegRules.SetList(game.Rows(), game.Rule).Chosen;
                    if (places.Count == 0)
                    {
                        // one choice on, round the ends
                        Assert.Equal(((chosen + by) % sets.Count + sets.Count) % sets.Count, landed);
                        plainSteps++;
                        if (landed > chosen && by < 0) roundsDown++;
                        if (landed < chosen && by > 0) roundsUp++;
                    }
                    else
                    {
                        // the nearest marked set that way, round the ends
                        var expected = Enumerable.Range(1, sets.Count - 1).Select(n => ((chosen + by * n) % sets.Count + sets.Count) % sets.Count).First(places.Contains);
                        Assert.Equal(expected, landed);
                        onMarked++;
                    }
                    break;
                case 5:
                    game.Press(sets[random.Next(sets.Count)].Rule, look: look);
                    break;
                case 6:
                    if (LegRules.Back(game.Rows(), game.Rule) is { } back) game.Press(back, look: look);
                    break;
                case 7:
                    if (random.Next(3) == 0) game.Press(LegRules.Picked(game.Rule, Profile, ids[random.Next(ids.Count)]), look: look);
                    else game.Wear(!game.Shaped);
                    break;
                default:
                    game.Press(game.Rule with { On = !game.Rule.On }, look: look);
                    break;
            }
            // whatever was pressed, the marks are the ones the player set
            Assert.True(marks.SetEquals(game.Rule.Marked), $"marks {string.Join(",", game.Rule.Marked)} at step {step}, set {string.Join(",", marks)}");
            if (game.Looked) game.Exact();
            Assert.Equal((game.Rule.Template, game.Rule.Listed), game.Shown());
        }
        // coverage of the run itself
        Assert.True(onMarked > 300 && plainSteps > 20 && roundsDown > 2 && roundsUp > 2 && flips > 500 && noWay > 20 && still > 300,
            $"{onMarked} steps on marks, {plainSteps} plain, {roundsDown} and {roundsUp} of them round an end, {flips} flips, {noWay} dead ends, {still} marks on a settled profile");
    }
}
