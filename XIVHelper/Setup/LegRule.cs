using System.Text.Json;

namespace XIVHelper.Setup;

/// <summary>One character's rule for the Customize+ templates that the leg gear decides: <see cref="Template"/> is ticked
/// in its profile, except while one of the listed leg models is drawn; then <see cref="Listed"/> is ticked in its place,
/// or nothing when that is empty.</summary>
public sealed record LegRule
{
    public int Version { get; init; } = LegRules.FormatVersion;
    public bool On { get; init; } = true;
    public string Profile { get; init; } = "";
    public string Template { get; init; } = "";
    public string Listed { get; init; } = "";
    public List<int> Models { get; init; } = new();
    /// <summary>The two templates in use before the last change of templates, for the way back; empty when none.</summary>
    public string BeforeTemplate { get; init; } = "";
    public string BeforeListed { get; init; } = "";
    /// <summary>While a template without edits is in use: the templates before it whose names tell the sets apart.</summary>
    public string FamilyTemplate { get; init; } = "";
    public string FamilyListed { get; init; } = "";
}

/// <summary>A choice of templates for the rule, as the window offers it: its label and the rule it makes.</summary>
public sealed record LegSet(string Label, LegRule Rule);

/// <summary>One bone of a template, as Customize+ lists it.</summary>
public sealed record SetupBone(string Name, double[] Translation, double[] Rotation, double[] Scaling, double[] ChildScaling,
                               bool PropagateTranslation, bool PropagateRotation, bool PropagateScale, bool ChildScaleIndependent);

/// <summary>One row of a profile: a template, and whether it is ticked there.</summary>
public sealed record SetupTemplate(string Id, string Name, bool On, IReadOnlyList<SetupBone> Bones);

/// <summary>What the rule does right now, for the window.</summary>
public enum LegState
{
    NoRule,
    Off,          // the rule is switched off
    Unread,       // no leg gear could be read: nothing is switched
    Unfit,        // the rule cannot be carried out on what is in use
    OtherGear,
    ListedGear,
}

public static class LegRules
{
    public const int FormatVersion = 1;
    // the game's model numbers are 16 bits wide
    public const int LastModel = ushort.MaxValue;
    // reasons a rule is not carried out, for NotCarriedOut and the window
    public const string OtherProfile = "it is for another Customize+ profile than the one in use";
    public const string TemplateGone = "one of its templates is not in the profile in use";
    // that profile is put on every player without one of their own, so a tick there changes strangers on this screen
    public const string DefaultProfile = "the profile in use is Customize+'s default profile, where no rule is carried out";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string FileName(ulong contentId) => $"legs-{contentId:X16}.json";

    public static string ToJson(LegRule rule) => JsonSerializer.Serialize(Tidy(rule), JsonOptions);

    /// <summary>The rule a file holds, or why it cannot be used. A rule that is half there would switch the wrong
    /// template or none, so nothing of it is guessed.</summary>
    public static (LegRule? Rule, string? Error) FromJson(string text)
    {
        LegRule? rule;
        try
        {
            rule = JsonSerializer.Deserialize<LegRule>(text);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return (null, ex.Message);
        }
        if (rule is null) return (null, "the file is empty");
        if (rule.Version != FormatVersion) return (null, $"it is format {rule.Version}, this build reads {FormatVersion}");
        return Fault(rule) is { } fault ? (null, fault) : (Tidy(rule), null);
    }

    /// <summary>Why a rule cannot be used, or null.</summary>
    public static string? Fault(LegRule rule)
    {
        if (rule.Models is null) return "its list of leg models is missing";
        if (!IsId(rule.Profile)) return "it names no profile";
        if (!IsId(rule.Template)) return "it names no template";
        if (rule.Listed is null) return "its template for listed leg gear is missing";
        if (rule.Listed.Length > 0 && !IsId(rule.Listed)) return "its template for listed leg gear is no template";
        if (rule.Listed.Length > 0 && Guid.Parse(rule.Listed) == Guid.Parse(rule.Template)) return "it names one template for both cases";
        return rule.Models.Any(m => m is < 0 or > LastModel) ? "a leg model in it is out of range" : null;
    }

    private static bool IsId(string? text) => Guid.TryParse(text, out var id) && id != Guid.Empty;

    private static string Spelled(string id) => Guid.TryParse(id, out var parsed) ? parsed.ToString() : id;

    // one spelling per rule, so two rules that mean the same compare and print the same
    private static LegRule Tidy(LegRule rule) => rule with
    {
        Profile = Spelled(rule.Profile),
        Template = Spelled(rule.Template),
        Listed = Spelled(rule.Listed),
        Models = rule.Models.Distinct().ToList(),
        // hints only: what is no pair of templates there is dropped without a word
        BeforeTemplate = Hint(rule.BeforeTemplate, null),
        BeforeListed = Hint(rule.BeforeListed, rule.BeforeTemplate),
        FamilyTemplate = Hint(rule.FamilyTemplate, null),
        FamilyListed = Hint(rule.FamilyListed, rule.FamilyTemplate),
    };

    // the second of a remembered pair counts only beside a first that is a template, and unlike it
    private static string Hint(string? id, string? first) =>
        IsId(id) && (first is null || (IsId(first) && Guid.Parse(first) != Guid.Parse(id!))) ? Spelled(id!) : "";

    // the order of the list is for the eye only
    private static bool SameModels(LegRule a, LegRule b) => a.Models.OrderBy(m => m).SequenceEqual(b.Models.OrderBy(m => m));

    public static LegRule Copy(LegRule rule) => Tidy(rule);

    /// <summary>Whether this leg model is one of the rule's.</summary>
    public static bool IsListed(LegRule rule, int legs) => rule.Models.Contains(legs);

    /// <summary>How the rule's rows are to be ticked under listed leg gear, or under any other.</summary>
    public static Dictionary<string, bool> Ticks(LegRule rule, bool listed)
    {
        var ticks = new Dictionary<string, bool> { [rule.Template] = !listed };
        if (rule.Listed.Length > 0) ticks[rule.Listed] = listed;
        return ticks;
    }

    public static bool Same(LegRule? a, LegRule? b)
    {
        if (a is null || b is null) return a is null && b is null;
        var (x, y) = (Tidy(a), Tidy(b));
        return x.On == y.On && x.Profile == y.Profile && x.Template == y.Template && x.Listed == y.Listed && SameModels(x, y);
    }

    /// <summary>The rule when it is for this profile, else null.</summary>
    public static LegRule? Fitting(LegRule? rule, string? profile)
        => rule is not null && profile is not null && Spelled(rule.Profile) == Spelled(profile) ? rule : null;

    /// <summary>The rule after a template of <paramref name="profile"/> is picked for other leg gear. A rule made this
    /// way, or moved here from another profile, starts switched off, so that one click cannot change how the character
    /// looks; its leg models are kept. Picking the template for listed leg gear trades the two.</summary>
    public static LegRule Picked(LegRule? rule, string profile, string template)
    {
        var fits = Fitting(rule, profile);
        return Tidy(new LegRule
        {
            On = fits?.On ?? false,
            Profile = profile,
            Template = template,
            Listed = fits is null ? "" : Spelled(fits.Listed) == Spelled(template) ? fits.Template : fits.Listed,
            Models = rule?.Models.ToList() ?? new List<int>(),
        });
    }

    /// <summary>Templates the rule in force names and its replacement in the same profile does not.</summary>
    public static List<string> Dropped(LegRule? before, LegRule? after)
    {
        // off or removed: the rows stay as they are ticked
        if (before is not { On: true } || after is not { On: true }) return new List<string>();
        var (was, now) = (Tidy(before), Tidy(after));
        if (was.Profile != now.Profile) return new List<string>();
        var kept = Ticks(now, false);
        return Ticks(was, false).Keys.Where(id => !kept.ContainsKey(id)).ToList();
    }

    /// <summary>What a dropdown offers, as template ids in the profile's order, and the place of the one in use (-1 when
    /// none of them is). The one for listed leg gear leaves out the rule's own template and starts with "", for nothing.</summary>
    public static (List<string> Ids, int Chosen) Choices(IReadOnlyList<SetupTemplate> rows, LegRule? rule, bool listed)
    {
        var ids = rows.Select(row => Spelled(row.Id)).ToList();
        if (!listed) return (ids, rule is null ? -1 : ids.IndexOf(Spelled(rule.Template)));
        if (rule is null) return (new List<string>(), -1);
        ids.RemoveAll(id => id == Spelled(rule.Template));
        ids.Insert(0, "");
        return (ids, ids.IndexOf(Spelled(rule.Listed)));
    }

    /// <summary>A template name without its ending in brackets, and that ending: "Tall (x1.5)" is "Tall" and "x1.5".</summary>
    public static (string Stem, string Tag) Tagged(string name)
    {
        var text = name.Trim();
        if (!text.EndsWith(')')) return (text, "");
        // the bracket that opens the last group, brackets inside it counted
        var (open, depth) = (-1, 0);
        for (var i = text.Length - 1; i >= 0 && open < 0; i--)
        {
            if (text[i] == ')') depth++;
            else if (text[i] == '(' && --depth == 0) open = i;
        }
        if (open <= 0) return (text, "");
        var (stem, tag) = (text[..open].TrimEnd(), text[(open + 1)..^1].Trim());
        return stem.Length == 0 || tag.Length == 0 ? (text, "") : (stem, tag);
    }

    private static string? Named(IReadOnlyList<SetupTemplate> rows, string stem, string tag)
    {
        var hits = rows.Where(row => Tagged(row.Name) is var (s, t) && string.Equals(s, stem, StringComparison.OrdinalIgnoreCase)
                                     && string.Equals(t, tag, StringComparison.OrdinalIgnoreCase)).ToList();
        // two templates of one name leave no way to tell which is meant
        return hits.Count == 1 ? Spelled(hits[0].Id) : null;
    }

    // "x1.5" before "x10": by the text before the first number, then by that number
    private static (string, double, string) Order(string tag)
    {
        var start = tag.IndexOfAny("0123456789".ToCharArray());
        if (start < 0) return (tag, 0, tag);
        var end = start;
        while (end < tag.Length && (char.IsAsciiDigit(tag[end]) || (tag[end] == '.' && end + 1 < tag.Length && char.IsAsciiDigit(tag[end + 1])))) end++;
        return double.TryParse(tag[start..end], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number)
            ? (tag[..start], number, tag) : (tag, 0, tag);
    }

    /// <summary>The endings in brackets under which the profile holds a template named like each of the rule's, plain
    /// names first, and the place of the one in use (-1 when the rule's two templates differ in theirs).</summary>
    public static (List<string> Tags, int Chosen) Sets(IReadOnlyList<SetupTemplate> rows, LegRule rule)
    {
        var none = (new List<string>(), -1);
        if (rows.FirstOrDefault(row => Spelled(row.Id) == Spelled(rule.Template)) is not { } template) return none;
        var listed = rule.Listed.Length == 0 ? null : rows.FirstOrDefault(row => Spelled(row.Id) == Spelled(rule.Listed));
        if (rule.Listed.Length > 0 && listed is null) return none;
        var tag = Tagged(template.Name).Tag;
        var whole = listed is null || string.Equals(Tagged(listed.Name).Tag, tag, StringComparison.OrdinalIgnoreCase);
        // the set in use is listed even when a namesake makes it one that could not be picked
        var tags = rows.Select(row => Tagged(row.Name).Tag).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(t => InSet(rows, rule, t) is not null || (whole && string.Equals(t, tag, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(t => t.Length > 0).ThenBy(Order).ToList();
        return (tags, whole ? tags.FindIndex(t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase)) : -1);
    }

    /// <summary>The rule with its templates traded for the ones named alike under another ending; null when the profile
    /// lacks one of them.</summary>
    public static LegRule? InSet(IReadOnlyList<SetupTemplate> rows, LegRule rule, string tag)
    {
        if (rows.FirstOrDefault(row => Spelled(row.Id) == Spelled(rule.Template)) is not { } template) return null;
        if (Named(rows, Tagged(template.Name).Stem, tag) is not { } first) return null;
        if (rule.Listed.Length == 0) return Tidy(rule with { Template = first });
        if (rows.FirstOrDefault(row => Spelled(row.Id) == Spelled(rule.Listed)) is not { } listed) return null;
        if (Named(rows, Tagged(listed.Name).Stem, tag) is not { } second || second == first) return null;
        return Tidy(rule with { Template = first, Listed = second });
    }

    private static bool SameTemplates(LegRule a, LegRule b) =>
        Spelled(a.Profile) == Spelled(b.Profile) && Spelled(a.Template) == Spelled(b.Template) && Spelled(a.Listed) == Spelled(b.Listed);

    private static SetupTemplate? Row(IReadOnlyList<SetupTemplate> rows, string id) => rows.FirstOrDefault(row => Spelled(row.Id) == id);

    /// <summary>Whether a template changes nothing, by Customize+'s own test for a bone it applies (as of 2.2.1.3).</summary>
    public static bool Unedited(SetupTemplate row)
    {
        // a number that is none counts as an edit
        static bool Off(double[] vector, double from, double by) => vector.Any(v => !(Math.Abs(v - from) <= by));
        return !row.Bones.Any(bone => Off(bone.Translation, 0, 0.00001) || Off(bone.Rotation, 0, 0.1) || Off(bone.Scaling, 1, 0.00001)
                                      || (bone.ChildScaleIndependent && Off(bone.ChildScaling, 1, 0.00001)));
    }

    // none when no template has an edit: bones that were not handed out would make every template look like one
    private static HashSet<string> Bare(IReadOnlyList<SetupTemplate> rows) =>
        rows.All(Unedited) ? new HashSet<string>() : rows.Where(Unedited).Select(row => Spelled(row.Id)).ToHashSet();

    /// <summary>The rule about to be stored, with the templates it replaces kept for the way back and for the sets.</summary>
    public static LegRule Remembering(LegRule? before, LegRule next, IReadOnlyList<SetupTemplate> rows)
    {
        var none = next with { BeforeTemplate = "", BeforeListed = "", FamilyTemplate = "", FamilyListed = "" };
        if (before is null || Spelled(before.Profile) != Spelled(next.Profile)) return Tidy(none);
        var kept = SameTemplates(before, next)
            ? none with { BeforeTemplate = before.BeforeTemplate, BeforeListed = before.BeforeListed }
            : none with { BeforeTemplate = before.Template, BeforeListed = before.Listed };
        var held = kept with { FamilyTemplate = before.FamilyTemplate, FamilyListed = before.FamilyListed };
        // rows without the rule's template judge nothing
        if (Row(rows, Spelled(next.Template)) is null) return Tidy(held);
        var bare = Bare(rows);
        if (!bare.Contains(Spelled(next.Template))) return Tidy(kept);
        return Tidy(Row(rows, Spelled(before.Template)) is null || bare.Contains(Spelled(before.Template))
            ? held
            : kept with { FamilyTemplate = before.Template, FamilyListed = before.Listed });
    }

    private static LegRule? Swapped(IReadOnlyList<SetupTemplate> rows, LegRule tidy, string template, string listed)
    {
        if (template.Length == 0 || Row(rows, template) is null || (listed.Length > 0 && Row(rows, listed) is null)) return null;
        var swapped = tidy with { Template = template, Listed = listed };
        return SameTemplates(swapped, tidy) ? null : swapped;
    }

    /// <summary>The rule with the templates it had before its last change, or null when none are remembered or one of
    /// them has left the profile.</summary>
    public static LegRule? Back(IReadOnlyList<SetupTemplate> rows, LegRule rule)
    {
        var tidy = Tidy(rule);
        return Swapped(rows, tidy, tidy.BeforeTemplate, tidy.BeforeListed);
    }

    /// <summary>Every choice of templates the window offers with one press, in order, and the place of the one in use
    /// (-1 when the rule's templates are none of them).</summary>
    public static (List<LegSet> Sets, int Chosen) SetList(IReadOnlyList<SetupTemplate> rows, LegRule rule)
    {
        var tidy = Tidy(rule);
        var sets = new List<LegSet>();
        if (Row(rows, tidy.Template) is null || (tidy.Listed.Length > 0 && Row(rows, tidy.Listed) is null)) return (sets, -1);
        var bare = Bare(rows);
        // a template without edits tells no set by its name: the last templates that did stand in
        var named = bare.Contains(tidy.Template) ? Swapped(rows, tidy, tidy.FamilyTemplate, tidy.FamilyListed) : tidy;
        if (named is not null)
            foreach (var tag in Sets(rows, named).Tags)
                if ((InSet(rows, named, tag) ?? (SameTemplates(named, tidy) ? tidy : null)) is { } traded)
                    sets.Add(new LegSet(tag.Length == 0 ? "Plain" : tag, tidy with { Template = traded.Template, Listed = traded.Listed }));
        // first the templates without edits that are no member of a set, each alone
        var members = sets.SelectMany(set => new[] { set.Rule.Template, set.Rule.Listed }).ToHashSet();
        var alone = rows.Where(row => bare.Contains(Spelled(row.Id)) && !members.Contains(Spelled(row.Id)))
            .GroupBy(row => row.Name.Trim(), StringComparer.OrdinalIgnoreCase).Where(same => same.Count() == 1).Select(same => same.First())
            .OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
            .Select(row => new LegSet(row.Name.Trim(), tidy with { Template = Spelled(row.Id), Listed = "" }));
        sets.InsertRange(0, alone);
        return (sets, sets.FindIndex(set => SameTemplates(set.Rule, tidy)));
    }

    /// <summary>The label of the choice the rule had before its last change, or null when there is no way back.</summary>
    public static string? BackLabel(IReadOnlyList<SetupTemplate> rows, LegRule rule) =>
        Back(rows, rule) is not { } back ? null
        : SetList(rows, rule).Sets.FirstOrDefault(set => SameTemplates(set.Rule, back))?.Label ?? BackUnnamed;

    public const string BackUnnamed = "the templates before";

    /// <summary>The choice one step down or up the list; null at either end and from templates that are none of the choices.</summary>
    public static LegRule? Step(IReadOnlyList<LegSet> sets, int chosen, int by)
    {
        var to = chosen + by;
        return chosen < 0 || chosen >= sets.Count || to < 0 || to >= sets.Count || to == chosen ? null : sets[to].Rule;
    }

    public static LegRule With(LegRule rule, int model) => Tidy(rule with { Models = rule.Models.Append(model).ToList() });

    /// <summary>The rule with a leg model one place up (-1) or down (+1) in its list.</summary>
    public static LegRule Moved(LegRule rule, int model, int by)
    {
        var models = Tidy(rule).Models;
        var (from, to) = (models.IndexOf(model), models.IndexOf(model) + by);
        if (from < 0 || to < 0 || to >= models.Count) return Tidy(rule);
        (models[from], models[to]) = (models[to], models[from]);
        return Tidy(rule with { Models = models });
    }

    public static LegRule Without(LegRule rule, int model) => Tidy(rule with { Models = rule.Models.Where(m => m != model).ToList() });

    /// <summary>A leg model in words: the gear that uses it when that is known, and always its number.</summary>
    public static string ModelLabel(int model, string? item = null, int others = 0)
    {
        // an empty slot is model 0
        if (string.IsNullOrWhiteSpace(item)) return model == 0 ? "no leg gear (model 0)" : $"model {model}";
        return others > 0 ? $"{item.Trim()} and {others} more (model {model})" : $"{item.Trim()} (model {model})";
    }

    public static string Models(LegRule rule) => rule.Models.Count == 0 ? "none" : string.Join(", ", rule.Models.Distinct().OrderBy(m => m));

    /// <summary>How the live rule differs from the one saved with the setup; a rule that is switched off counts as none.</summary>
    public static List<string> Changes(LegRule? saved, LegRule? now)
    {
        var lines = new List<string>();
        if (Same(saved, now)) return lines;
        (saved, now) = (saved is null ? null : Tidy(saved), now is null ? null : Tidy(now));
        if (saved is null) lines.Add($"a leg gear rule is on (leg models: {Models(now!)}), none was");
        else if (now is null) lines.Add("the leg gear rule is off or gone, it was on");
        else
        {
            if (saved.On != now.On) lines.Add($"the leg gear rule is {(now.On ? "on" : "off")}, was {(saved.On ? "on" : "off")}");
            if (saved.Profile != now.Profile) lines.Add("the leg gear rule is for another Customize+ profile");
            if (saved.Template != now.Template) lines.Add("the leg gear rule ticks another template under other leg gear");
            if (saved.Listed != now.Listed) lines.Add("the leg gear rule ticks another template under listed leg gear");
            if (!SameModels(saved, now)) lines.Add($"the leg gear rule lists leg models {Models(now)}, was {Models(saved)}");
        }
        return lines;
    }

    public static LegState State(LegRule? rule, int? legs, bool fits = true)
    {
        if (rule is null) return LegState.NoRule;
        if (!rule.On) return LegState.Off;
        if (!fits) return LegState.Unfit;
        if (legs is not { } model) return LegState.Unread;
        return IsListed(rule, model) ? LegState.ListedGear : LegState.OtherGear;
    }

    public static string StateLine(LegState state, string template, string? listed, string? why = null) => state switch
    {
        LegState.Unfit => $"Not carried out right now: {(string.IsNullOrWhiteSpace(why) ? "the profile in use has not been looked at yet" : why)}.",
        LegState.OtherGear => $"Now: \"{template}\" is ticked, since the leg gear drawn is not in the list.",
        LegState.ListedGear when listed is null => $"Now: \"{template}\" is unticked, since listed leg gear is drawn.",
        LegState.ListedGear => $"Now: \"{listed}\" is ticked in place of \"{template}\", since listed leg gear is drawn.",
        LegState.Unread => "Now: no leg gear can be read, so nothing is switched.",
        LegState.Off => "The rule is switched off: the templates stay as they are ticked in Customize+.",
        _ => "No rule for this character: no Customize+ template follows the leg gear.",
    };

    /// <summary>Said when a row is not as the rule wants it after the switch was asked for.</summary>
    public static string NotApplied(IEnumerable<(string Name, bool On)> wrong, int legs, string? why)
        => $"the leg gear rule did not take with leg model {legs} drawn: "
           + string.Join(" and ", wrong.Select(row => $"\"{row.Name}\" is {(row.On ? "ticked" : "unticked")}"))
           + (string.IsNullOrWhiteSpace(why) ? "" : $" ({why})");

    public static string NotCarriedOut(string why) => $"the leg gear rule is not carried out: {why}";

    public static string NotLetGo(IReadOnlyCollection<(string Name, string Why)> rows)
        => $"the leg gear rule no longer names {string.Join(" and ", rows.Select(row => $"\"{row.Name}\""))}, but could not untick "
           + $"{(rows.Count == 1 ? "it" : "them")} ({string.Join("; ", rows.Select(row => row.Why).Distinct())}); untick {(rows.Count == 1 ? "it" : "them")} in Customize+";

    public static string LetGoTrace(string template, string? why, int code) => why is null
        ? $"legs: template {template} unticked, the rule no longer names it (code {code})"
        : $"legs: template {template} is still ticked though the rule no longer names it ({why}; code {code})";

    /// <summary>Said when no leg gear can be read and the rule's rows are ticked as for neither kind of it.</summary>
    public static string Neither(IEnumerable<(string Name, bool On)> rows)
        => "the leg gear rule's rows are ticked as for neither kind of leg gear: "
           + string.Join(" and ", rows.Select(row => $"\"{row.Name}\" is {(row.On ? "ticked" : "unticked")}"));

    /// <summary>Under the rule's buttons: where a change made there shows.</summary>
    public static string Hint(bool watched) => watched
        ? "A change here reads as \"Setup changed\" until the setup is saved."
        : "No setup is saved for this character, so the info bar does not report a change made here.";

    public static string Unreadable(string why) => $"the leg gear rule could not be read ({why})";

    public static string LoadedTrace(LegRule rule)
        => $"legs: rule {(rule.On ? "on" : "off")}: in profile {rule.Profile} template {rule.Template} is ticked, and "
           + $"{(rule.Listed.Length > 0 ? $"template {rule.Listed}" : "none")} while leg model {Models(rule)} is drawn";

    public static string SwitchTrace(int legs, bool listed, string why, int code)
        => $"legs: model {legs} drawn ({(listed ? "listed" : "not listed")}), rows set for it ({why}; code {code})";
}
