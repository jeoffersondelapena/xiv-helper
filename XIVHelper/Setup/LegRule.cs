using System.Text.Json;

namespace XIVHelper.Setup;

/// <summary>One character's rule for the Customize+ templates that the leg gear decides: <see cref="Template"/> is ticked
/// in its profile, except while one of the listed leg models is drawn; then <see cref="Listed"/> is ticked in its place,
/// or nothing when that is empty, and a rule that names one template for both leaves it ticked.</summary>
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
    /// <summary>The two templates the sets are named after, in the arrangement every set puts back; empty when none.</summary>
    public string FamilyTemplate { get; init; } = "";
    public string FamilyListed { get; init; } = "";
    /// <summary>The names of those two without their endings: any set of these names stands in once the two are deleted.</summary>
    public string FamilyName { get; init; } = "";
    public string FamilyListedName { get; init; } = "";
    /// <summary>The labels of the sets the window's arrows keep to; empty for every set.</summary>
    public List<string> Marked { get; init; } = new();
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
    // the window's word for the leg gear of the rule's list, after the gear the rule was made for
    public const string Shape = "2B-shaped";
    public const string Shaped = Shape + " leg gear";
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
        if (rule.Listed is null) return $"its template for {Shaped} is missing";
        if (rule.Listed.Length > 0 && !IsId(rule.Listed)) return $"its template for {Shaped} is no template";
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
        FamilyName = (rule.FamilyName ?? "").Trim(),
        FamilyListedName = (rule.FamilyListedName ?? "").Trim(),
        Marked = Labels(rule.Marked),
    };

    // each label once, whatever its case
    private static List<string> Labels(IEnumerable<string?>? labels) =>
        (labels ?? Array.Empty<string?>()).Select(label => (label ?? "").Trim()).Where(label => label.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    // the second of a remembered pair counts only beside a first that is a template
    private static string Hint(string? id, string? first) =>
        IsId(id) && (first is null || IsId(first)) ? Spelled(id!) : "";

    // the order of the list is for the eye only
    private static bool SameModels(LegRule a, LegRule b) => a.Models.OrderBy(m => m).SequenceEqual(b.Models.OrderBy(m => m));

    public static LegRule Copy(LegRule rule) => Tidy(rule);

    /// <summary>Whether this leg model is one of the rule's.</summary>
    public static bool IsListed(LegRule rule, int legs) => rule.Models.Contains(legs);

    /// <summary>Whether the rule names one template for both kinds of leg gear, which then stays ticked.</summary>
    public static bool OneTemplate(LegRule rule) => rule.Listed.Length > 0 && Spelled(rule.Listed) == Spelled(rule.Template);

    /// <summary>How the rule's rows are to be ticked under listed leg gear, or under any other.</summary>
    public static Dictionary<string, bool> Ticks(LegRule rule, bool listed)
    {
        if (OneTemplate(rule)) return new Dictionary<string, bool> { [rule.Template] = true };
        var ticks = new Dictionary<string, bool> { [rule.Template] = !listed };
        if (rule.Listed.Length > 0) ticks[rule.Listed] = listed;
        return ticks;
    }

    /// <summary>Whether rows last set for one kind of leg gear (null when not known) are right for the kind drawn now.</summary>
    public static bool Settled(LegRule rule, bool? setFor, bool listed) => setFor == listed || (setFor is not null && OneTemplate(rule));

    /// <summary>The row to tick and the row to untick for the leg gear drawn, either of which can be none.</summary>
    public static (string? Tick, string? Untick) Calls(LegRule rule, bool listed)
    {
        if (OneTemplate(rule)) return (rule.Template, null);
        var second = rule.Listed.Length > 0 ? rule.Listed : null;
        return listed ? (second, rule.Template) : (rule.Template, second);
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
    /// looks; its leg models are kept, and so is its template for listed leg gear.</summary>
    public static LegRule Picked(LegRule? rule, string profile, string template)
    {
        var fits = Fitting(rule, profile);
        return Tidy(new LegRule
        {
            On = fits?.On ?? false,
            Profile = profile,
            Template = template,
            Listed = fits?.Listed ?? "",
            Models = rule?.Models.ToList() ?? new List<int>(),
            // marks are labels: where no set has one, it is passed over
            Marked = rule?.Marked?.ToList() ?? new List<string>(),
        });
    }

    /// <summary>Templates the rule names and its replacement in the same profile does not, whether or not it is on.</summary>
    public static List<string> Dropped(LegRule? before, LegRule? after)
    {
        if (before is null || after is null) return new List<string>();
        var (was, now) = (Tidy(before), Tidy(after));
        if (was.Profile != now.Profile) return new List<string>();
        var kept = Ticks(now, false);
        return Ticks(was, false).Keys.Where(id => !kept.ContainsKey(id)).ToList();
    }

    /// <summary>The rows still to untick once a change of the rule is stored: those waiting already and those the change
    /// lets go of, without the ones the rule names now. They are unticked only while the rule is on, so a change made
    /// while it is off is put right when it is switched on. A rule removed or moved to another profile lets go of none.</summary>
    public static List<string> ToLetGo(IEnumerable<string> waiting, LegRule? before, LegRule? after)
    {
        if (before is null || after is null || Spelled(before.Profile) != Spelled(after.Profile)) return new List<string>();
        var named = Ticks(Tidy(after), false).Keys.ToHashSet();
        return waiting.Select(Spelled).Concat(Dropped(before, after)).Where(id => !named.Contains(id)).Distinct().ToList();
    }

    /// <summary>What a dropdown offers, as template ids in the profile's order, and the place of the one in use (-1 when
    /// none of them is). The one for listed leg gear starts with "", for nothing, and holds the rule's own template too.</summary>
    public static (List<string> Ids, int Chosen) Choices(IReadOnlyList<SetupTemplate> rows, LegRule? rule, bool listed)
    {
        var ids = rows.Select(row => Spelled(row.Id)).ToList();
        if (!listed) return (ids, rule is null ? -1 : ids.IndexOf(Spelled(rule.Template)));
        if (rule is null) return (new List<string>(), -1);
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
        if (Named(rows, Tagged(listed.Name).Stem, tag) is not { } second) return null;
        // two names that end at one template are a set only for a rule that names one for both
        if (second == first && !OneTemplate(rule)) return null;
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

    // by id, so that renamed templates still name the sets; by name once the two are gone, so that deleting a set
    // does not hand the sets to whatever the dropdowns hold at that moment
    private static LegRule? Family(IReadOnlyList<SetupTemplate> rows, LegRule tidy)
    {
        if (tidy.FamilyTemplate.Length > 0 && Row(rows, tidy.FamilyTemplate) is not null && (tidy.FamilyListed.Length == 0 || Row(rows, tidy.FamilyListed) is not null))
            return tidy with { Template = tidy.FamilyTemplate, Listed = tidy.FamilyListed };
        if (tidy.FamilyName.Length == 0) return null;
        foreach (var tag in rows.Select(row => Tagged(row.Name).Tag).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(t => t.Length > 0).ThenBy(Order))
        {
            if (Named(rows, tidy.FamilyName, tag) is not { } first) continue;
            if (tidy.FamilyListedName.Length == 0) return tidy with { Template = first, Listed = "" };
            if (Named(rows, tidy.FamilyListedName, tag) is { } second) return tidy with { Template = first, Listed = second };
        }
        return null;
    }

    // only called for templates that are in the rows
    private static (string Template, string Listed) Stems(IReadOnlyList<SetupTemplate> rows, LegRule tidy) =>
        (Tagged(Row(rows, tidy.Template)!.Name).Stem, tidy.Listed.Length == 0 ? "" : Tagged(Row(rows, tidy.Listed)!.Name).Stem);

    private static bool Alike(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    // whether the templates about to be stored become the ones the sets are named after
    private static bool Takes(IReadOnlyList<SetupTemplate> rows, HashSet<string> bare, LegRule? family, LegRule now)
    {
        if (!Tells(rows, bare, now)) return false;
        if (family is null) return true;
        // one of its sets: follow it, so the ids stay on templates in use
        if (Sets(rows, family).Tags.Any(tag => InSet(rows, family, tag) is { } set && SameTemplates(set, now))) return true;
        // the same names in another arrangement stay an experiment; names from elsewhere start sets of their own
        var (mine, theirs) = (Stems(rows, now), Stems(rows, family));
        return !new[] { mine.Template, mine.Listed }.Where(stem => stem.Length > 0).All(stem => Alike(stem, theirs.Template) || Alike(stem, theirs.Listed));
    }

    // whether the names of the rule's own templates lead to its sets, which those of a template without edits never do
    private static bool Tells(IReadOnlyList<SetupTemplate> rows, HashSet<string> bare, LegRule tidy)
    {
        if (bare.Contains(tidy.Template)) return false;
        var (tags, chosen) = Sets(rows, tidy);
        // a set of its own, or endings that differ and still pair up under more than one
        return chosen >= 0 || tags.Count > 1;
    }

    /// <summary>The rule about to be stored, with the templates it replaces kept for the way back and the templates the
    /// sets are named after. <paramref name="named"/>: the user asked for the sets to follow this rule's own templates.</summary>
    public static LegRule Remembering(LegRule? before, LegRule next, IReadOnlyList<SetupTemplate> rows, bool named = false)
    {
        var none = next with { BeforeTemplate = "", BeforeListed = "", FamilyTemplate = "", FamilyListed = "", FamilyName = "", FamilyListedName = "" };
        var bare = Bare(rows);
        var now = Tidy(next);
        LegRule After(LegRule rule, LegRule family)
        {
            var (first, second) = Stems(rows, family);
            return rule with { FamilyTemplate = family.Template, FamilyListed = family.Listed, FamilyName = first, FamilyListedName = second };
        }
        if (before is null || Spelled(before.Profile) != Spelled(next.Profile))
            return Tidy(Row(rows, now.Template) is not null && Tells(rows, bare, now) ? After(none, now) : none);
        var was = Tidy(before);
        // two forms of one body are no change of templates
        var kept = SameTemplates(Level(bare, was), Level(bare, now))
            ? none with { BeforeTemplate = before.BeforeTemplate, BeforeListed = before.BeforeListed }
            : none with { BeforeTemplate = before.Template, BeforeListed = before.Listed };
        var held = kept with
        {
            FamilyTemplate = before.FamilyTemplate, FamilyListed = before.FamilyListed, FamilyName = before.FamilyName, FamilyListedName = before.FamilyListedName,
        };
        // rows without the rule's template judge nothing
        if (Row(rows, now.Template) is null) return Tidy(held);
        // what named the sets until now: the templates remembered, else the old rule's own
        var family = Family(rows, was) is { } stored && Tells(rows, bare, stored) ? stored : Tells(rows, bare, was) ? was : null;
        if (named ? Tells(rows, bare, now) : Takes(rows, bare, family, now)) return Tidy(After(kept, now));
        return Tidy(family is null ? held : After(kept, family));
    }

    private static LegRule? Swapped(IReadOnlyList<SetupTemplate> rows, LegRule tidy, string template, string listed)
    {
        if (template.Length == 0 || Row(rows, template) is null || (listed.Length > 0 && Row(rows, listed) is null)) return null;
        var swapped = tidy with { Template = template, Listed = listed };
        return SameTemplates(swapped, tidy) ? null : swapped;
    }

    // nothing in place of a template without edits is the same body as leaving it ticked
    private static LegRule Level(HashSet<string> bare, LegRule tidy) =>
        tidy.Listed.Length == 0 && bare.Contains(tidy.Template) ? tidy with { Listed = tidy.Template } : tidy;

    /// <summary>The rule with the templates it had before its last change, or null when none are remembered, one of
    /// them has left the profile or they make the body the rule makes now.</summary>
    public static LegRule? Back(IReadOnlyList<SetupTemplate> rows, LegRule rule)
    {
        var tidy = Tidy(rule);
        if (Swapped(rows, tidy, tidy.BeforeTemplate, tidy.BeforeListed) is not { } back) return null;
        var bare = Bare(rows);
        var level = Level(bare, back);
        return SameTemplates(level, Level(bare, tidy)) ? null : level;
    }

    /// <summary>Every choice of templates the window offers with one press, in order, and the place of the one in use
    /// (-1 when the rule's templates are none of them).</summary>
    public static (List<LegSet> Sets, int Chosen) SetList(IReadOnlyList<SetupTemplate> rows, LegRule rule)
    {
        var tidy = Tidy(rule);
        var sets = new List<LegSet>();
        if (Row(rows, tidy.Template) is null || (tidy.Listed.Length > 0 && Row(rows, tidy.Listed) is null)) return (sets, -1);
        var bare = Bare(rows);
        // a set is the same two names whatever the rule holds right now; without a memory the rule's own names serve
        var named = Family(rows, tidy) is { } family && Tells(rows, bare, family) ? family : bare.Contains(tidy.Template) ? null : tidy;
        if (named is not null)
            foreach (var tag in Sets(rows, named).Tags)
                if ((InSet(rows, named, tag) ?? (SameTemplates(named, tidy) ? tidy : null)) is { } traded)
                    sets.Add(new LegSet(tag.Length == 0 ? "Plain" : tag, Level(bare, tidy with { Template = traded.Template, Listed = traded.Listed })));
        // first the templates without edits that are no member of a set, each for both kinds of leg gear
        var members = sets.SelectMany(set => new[] { set.Rule.Template, set.Rule.Listed }).ToHashSet();
        var alone = rows.Where(row => bare.Contains(Spelled(row.Id)) && !members.Contains(Spelled(row.Id)))
            .GroupBy(row => row.Name.Trim(), StringComparer.OrdinalIgnoreCase).Where(same => same.Count() == 1).Select(same => same.First())
            .OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
            .Select(row => new LegSet(row.Name.Trim(), tidy with { Template = Spelled(row.Id), Listed = Spelled(row.Id) }));
        sets.InsertRange(0, alone);
        var mine = Level(bare, tidy);
        return (sets, sets.FindIndex(set => SameTemplates(set.Rule, mine)));
    }

    /// <summary>The two names the sets put under each kind of leg gear (the second empty for nothing), when the rule's
    /// own templates are other names, or the same in another arrangement, that could name the sets instead; else null.</summary>
    public static (string Template, string Listed)? Renamable(IReadOnlyList<SetupTemplate> rows, LegRule rule)
    {
        var tidy = Tidy(rule);
        var bare = Bare(rows);
        if (Row(rows, tidy.Template) is null || !Tells(rows, bare, tidy) || Family(rows, tidy) is not { } family || !Tells(rows, bare, family)) return null;
        var (mine, theirs) = (Stems(rows, tidy), Stems(rows, family));
        return Alike(mine.Template, theirs.Template) && Alike(mine.Listed, theirs.Listed) ? null : theirs;
    }

    /// <summary>The two names of the rule's own templates without their endings, or null while one is not in the rows.</summary>
    public static (string Template, string Listed)? Names(IReadOnlyList<SetupTemplate> rows, LegRule rule)
    {
        var tidy = Tidy(rule);
        return Row(rows, tidy.Template) is null || (tidy.Listed.Length > 0 && Row(rows, tidy.Listed) is null) ? null : Stems(rows, tidy);
    }

    private static string Where((string Template, string Listed) names) =>
        names.Listed.Length == 0 ? $"\"{names.Template}\" under other leg gear and nothing under {Shaped}"
        : Alike(names.Template, names.Listed) ? $"\"{names.Template}\" under both kinds of leg gear"
        : $"\"{names.Template}\" under other leg gear and \"{names.Listed}\" under {Shaped}";

    /// <summary>Under the held button: what every set chip puts where now, and what it would after the hold.</summary>
    public static string SetsLine((string Template, string Listed) now, (string Template, string Listed) then) =>
        $"Every set chip puts {Where(now)}. Hold to make every chip put {Where(then)} instead, as picked below.";

    /// <summary>The label of the choice the rule had before its last change, or null when there is no way back.</summary>
    public static string? BackLabel(IReadOnlyList<SetupTemplate> rows, LegRule rule) =>
        Back(rows, rule) is not { } back ? null
        : SetList(rows, rule).Sets.FirstOrDefault(set => SameTemplates(set.Rule, back))?.Label ?? BackUnnamed;

    public const string BackUnnamed = "the templates before";

    /// <summary>Whether the set of this label is one the arrows keep to.</summary>
    public static bool IsMarked(LegRule rule, string label) =>
        (rule.Marked ?? new List<string>()).Any(marked => marked is not null && Alike(marked.Trim(), label.Trim()));

    /// <summary>The places in the list of the marked sets; empty when none of the list is marked.</summary>
    public static List<int> MarkedPlaces(IReadOnlyList<LegSet> sets, LegRule rule) =>
        Enumerable.Range(0, sets.Count).Where(at => IsMarked(rule, sets[at].Label)).ToList();

    /// <summary>The rule with the mark of one set flipped. A mark whose set is not in the list right now stays: the
    /// list can be short for a moment, and the set may come back.</summary>
    public static LegRule Marking(LegRule rule, string label)
    {
        var others = Labels(rule.Marked).Where(marked => !Alike(marked, label.Trim()));
        return Tidy(rule with { Marked = IsMarked(rule, label) ? others.ToList() : others.Append(label.Trim()).ToList() });
    }

    // round the ends, by the sign of the step; keeps to the marked sets when any is marked
    public static int? StepPlace(IReadOnlyList<LegSet> sets, int chosen, int by, LegRule? marks = null)
    {
        if (chosen < 0 || chosen >= sets.Count || by == 0) return null;
        var places = marks is null ? new List<int>() : MarkedPlaces(sets, marks);
        for (var steps = 1; steps < sets.Count; steps++)
        {
            var to = ((chosen + Math.Sign(by) * steps) % sets.Count + sets.Count) % sets.Count;
            if (places.Count == 0 || places.Contains(to)) return to;
        }
        return null;
    }

    public static LegRule? Step(IReadOnlyList<LegSet> sets, int chosen, int by, LegRule? marks = null) =>
        StepPlace(sets, chosen, by, marks) is { } to ? sets[to].Rule : null;

    // a step that passed an end of the list
    public static bool Rounds(int chosen, int by, int? to) => to is { } place && (by < 0 ? place > chosen : place < chosen);

    // a resting arrow goes nowhere and says nothing
    public static (LegRule? To, string? Tip) Arrow(IReadOnlyList<LegSet> sets, int chosen, int by, LegRule rule) =>
        StepPlace(sets, chosen, by, rule) is not { } to ? (null, null)
        : (sets[to].Rule, StepTip(by, MarkedPlaces(sets, rule).Count, Rounds(chosen, by, to)));

    /// <summary>Under the row of sets: what a press and the arrows do, with this many sets of the list marked.</summary>
    public static string SetsHint(int marked) => marked switch
    {
        0 => "One press puts both templates of a set in place. The arrows step through the sets and go round at either end. Right-click a set to mark it: the arrows then keep to the marked sets.",
        1 => "One press puts both templates of a set in place. The arrows keep to the one marked set, the one with the star, and rest while it is in use. Right-click a set to mark or unmark it.",
        _ => $"One press puts both templates of a set in place. The arrows go round the {marked} marked sets, the ones with a star. Right-click a set to mark or unmark it.",
    };

    public static string StepTip(int by, int marked, bool round = false) => (by < 0, marked, round) switch
    {
        (_, 1, _) => "To the marked set",
        (true, 0, false) => "One choice down the list",
        (false, 0, false) => "One choice up the list",
        (true, 0, true) => "Round to the last choice",
        (false, 0, true) => "Round to the first choice",
        (true, _, false) => "The marked set before this one",
        (false, _, false) => "The marked set after this one",
        (true, _, true) => "Round to the last marked set",
        (false, _, true) => "Round to the first marked set",
    };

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
            if (saved.Listed != now.Listed) lines.Add($"the leg gear rule ticks another template under {Shaped}");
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

    public static string StateLine(LegState state, string template, string? listed, string? why = null, bool one = false) => state switch
    {
        LegState.Unfit => $"Not carried out right now: {(string.IsNullOrWhiteSpace(why) ? "the profile in use has not been looked at yet" : why)}.",
        LegState.OtherGear or LegState.ListedGear when one => $"Now: \"{template}\" is ticked whatever the leg gear, since the rule names it for both.",
        LegState.OtherGear => $"Now: \"{template}\" is ticked, since the leg gear drawn is not {Shape}.",
        LegState.ListedGear when listed is null => $"Now: \"{template}\" is unticked, since {Shaped} is drawn.",
        LegState.ListedGear => $"Now: \"{listed}\" is ticked in place of \"{template}\", since {Shaped} is drawn.",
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
           + $"{(rule.Listed.Length == 0 ? "none" : OneTemplate(rule) ? "the same one" : $"template {rule.Listed}")} while leg model {Models(rule)} is drawn"
           + (Labels(rule.Marked) is { Count: > 0 } marked ? $"; arrows keep to the sets {string.Join(", ", marked)}" : "");

    public static string SwitchTrace(int legs, bool listed, string why, int code)
        => $"legs: model {legs} drawn ({(listed ? "listed" : "not listed")}), rows set for it ({why}; code {code})";
}
