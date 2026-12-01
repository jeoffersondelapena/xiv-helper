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
}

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
        Models = rule.Models.Distinct().OrderBy(m => m).ToList(),
    };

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
        return x.On == y.On && x.Profile == y.Profile && x.Template == y.Template && x.Listed == y.Listed && x.Models.SequenceEqual(y.Models);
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

    public static LegRule With(LegRule rule, int model) => Tidy(rule with { Models = rule.Models.Append(model).ToList() });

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
            if (!saved.Models.SequenceEqual(now.Models)) lines.Add($"the leg gear rule lists leg models {Models(now)}, was {Models(saved)}");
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
