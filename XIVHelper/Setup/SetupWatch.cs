using System.Globalization;
using System.Text.Json;

namespace XIVHelper.Setup;

public enum SetupVerdict
{
    Hidden,     // no setup saved for this character
    Checking,   // just logged in or loaded: nothing is called a change yet
    Ok,
    Changed,
    Unknown,    // part of the state could not be read
}

[Flags]
public enum SetupPart
{
    None = 0,
    Penumbra = 1,    // loaded, switched on, which collection
    Mods = 2,        // the collection's mods, priorities and options
    Customize = 4,   // loaded, active profile and its bones
    Settings = 8,    // Customize+'s own switches
    All = Penumbra | Mods | Customize | Settings,
}

public enum SetupCommand
{
    Show,
    InWindow,   // save and forget: asked for by command, done only in the window
    Invalid,
}

/// <summary>One mod that is on in the character's collection.</summary>
public sealed class SetupMod
{
    public string Name { get; set; } = "";
    public int Priority { get; set; }
    public Dictionary<string, List<string>> Options { get; set; } = new();
}

/// <summary>What decides how one character looks beyond the game's own data: the Penumbra collection with its mods and
/// their options, and the Customize+ profile with its bone edits.</summary>
public sealed class SetupSnapshot
{
    public int Version { get; set; } = SetupWatch.FormatVersion;
    public DateTime SavedAt { get; set; }
    public bool PenumbraLoaded { get; set; }
    public bool PenumbraOn { get; set; }
    public string CollectionId { get; set; } = "";
    public string Collection { get; set; } = "";
    public Dictionary<string, SetupMod> Mods { get; set; } = new();
    public bool CustomizeLoaded { get; set; }
    public bool CustomizeOn { get; set; } = true;
    public bool CustomizeHooksFailed { get; set; }
    public bool RootEditing { get; set; }
    public string? Profile { get; set; }
    public Dictionary<string, string> Bones { get; set; } = new();
    // with a leg gear rule: Bones is the body under other leg gear, BonesListed the one under the rule's leg gear
    public LegRule? Rule { get; set; }
    public Dictionary<string, string>? BonesListed { get; set; }
}

/// <summary>One line of the saved setup in the window: a label, its value, and what the value counts when it is a count.</summary>
public sealed record SetupFact(string Label, string Value, IReadOnlyList<string>? Items = null);

/// <summary>One look at the live state. Parts missing from <paramref name="Known"/> could not be read and are not compared.
/// <paramref name="Transient"/>: the character is not there to ask about (a loading screen), so the last verdict stands.</summary>
public sealed record SetupReading(SetupSnapshot Snapshot, SetupPart Known, IReadOnlyList<string> Problems, bool Transient = false)
{
    public static readonly SetupReading NotReady = new(new SetupSnapshot(), SetupPart.None, Array.Empty<string>(), true);

    /// <summary>Set when a row of the leg gear rule is not ticked the way the leg gear drawn calls for.</summary>
    public string? RuleFault { get; init; }
}

/// <summary>Tells whether a character's mods and Customize+ edits still are what was saved for it, and says what differs.</summary>
public static class SetupWatch
{
    // 2 added the leg gear rule; a file of format 1 is one without a rule
    public const int FormatVersion = 2;
    public const int OldestVersion = 1;
    public const double PollSeconds = 2;
    // plugins load one after another at login, each with its own data still to read; nothing is called a change before this has passed
    public const double SettleSeconds = 20;
    public const int TooltipLines = 6;
    public const double StatsSeconds = 300;
    // a question left standing is answered against a state nobody is looking at any more
    public const double QuestionSeconds = 120;
    public const int NameLength = 28;
    public const string BarTitle = "XIV Helper setup";
    // UIColor rows: orange and amber on every theme (game tables, 2026-12-01)
    public const ushort ChangedColour = 500;
    public const ushort UnknownColour = 540;
    public const string KeepHint = "/helper, then Save";
    public const string NameFile = "setup-name.txt";

    private const string Zero = "0 0 0";
    private const string One = "1 1 1";
    private const string ChildOwn = "ChildScaleIndependent";
    private static readonly Dictionary<string, string> BoneFields = new()
    {
        ["Translation"] = "position",
        ["Rotation"] = "rotation",
        ["Scaling"] = "scale",
        ["ChildScaling"] = "child scale",
    };

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string FileName(ulong contentId) => $"setup-{contentId:X16}.json";

    public static SetupCommand ParseCommand(string argument) => argument.Trim().ToLowerInvariant() switch
    {
        "" => SetupCommand.Show,
        "save" or "forget" => SetupCommand.InWindow,
        _ => SetupCommand.Invalid,
    };

    // the name in the bar is on unless the file says off
    public static bool ReadNameSwitch(bool fileExists, string? firstLine)
        => !fileExists || !string.Equals(firstLine?.Trim(), "off", StringComparison.OrdinalIgnoreCase);

    public static string ToJson(SetupSnapshot snapshot) => JsonSerializer.Serialize(snapshot, JsonOptions);

    /// <summary>The saved setup, or the reason it cannot be used. A file of another format version is not guessed at, and
    /// neither is one with a part missing: comparing against it would report changes that never happened.</summary>
    public static (SetupSnapshot? Snapshot, string? Error) FromJson(string text)
    {
        SetupSnapshot? snapshot;
        try
        {
            snapshot = JsonSerializer.Deserialize<SetupSnapshot>(text);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return (null, ex.Message);
        }
        if (snapshot is null) return (null, "the file is empty");
        if (snapshot.Version is < OldestVersion or > FormatVersion) return (null, $"it is format {snapshot.Version}, this build reads {FormatVersion}");
        var whole = snapshot.Mods is not null && snapshot.Bones is not null && snapshot.Collection is not null && snapshot.CollectionId is not null
                    && snapshot.Mods.Values.All(m => m is { Name: not null, Options: not null } && m.Options.Values.All(o => o is not null))
                    && snapshot.Bones.Values.All(b => b is not null);
        if (!whole) return (null, "a part of it is missing");
        if (snapshot.Rule is null)
        {
            snapshot.BonesListed = null;
            return (snapshot, null);
        }
        if (LegRules.Fault(snapshot.Rule) is { } fault) return (null, $"its leg gear rule cannot be used: {fault}");
        if (snapshot.BonesListed is null || snapshot.BonesListed.Values.Any(b => b is null)) return (null, "a part of it is missing");
        snapshot.Rule = LegRules.Copy(snapshot.Rule);
        return (snapshot, null);
    }

    public static SetupMod Mod(string name, int priority, IReadOnlyDictionary<string, List<string>>? options)
    {
        var mod = new SetupMod { Name = name, Priority = priority };
        foreach (var (group, chosen) in options ?? new Dictionary<string, List<string>>())
            mod.Options[group] = chosen.ToList();
        return mod;
    }

    /// <summary>The bone edits of a Customize+ profile as it hands it out ("Bones": name to transform), one entry per
    /// edited attribute. Customize+ leaves zero and false out of that text, so a vector that is missing is all zero: no
    /// edit for a position or a rotation, a bone scaled to nothing for a scale. A bone Customize+ itself counts as
    /// unedited is left out whole, as it is neither applied nor kept in the template file.</summary>
    public static Dictionary<string, string> Bones(string profileJson)
    {
        var bones = new Dictionary<string, string>();
        using var document = JsonDocument.Parse(profileJson);
        if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("Bones", out var list) || list.ValueKind != JsonValueKind.Object)
            throw new FormatException("the profile has no bone list");
        foreach (var bone in list.EnumerateObject())
        {
            if (bone.Value.ValueKind != JsonValueKind.Object) continue;
            var vectors = new Dictionary<string, double[]>();
            var entries = new Dictionary<string, string>();
            var childOwn = false;
            foreach (var field in bone.Value.EnumerateObject())
            {
                switch (field.Value.ValueKind)
                {
                    case JsonValueKind.Object:
                        vectors[field.Name] = new[] { "X", "Y", "Z" }.Select(axis => field.Value.TryGetProperty(axis, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0).ToArray();
                        break;
                    case JsonValueKind.True:
                        if (field.Name == ChildOwn) childOwn = true;
                        entries[field.Name] = "on";
                        break;
                    case JsonValueKind.Number:
                        entries[field.Name] = Number(field.Value.GetDouble());
                        break;
                }
            }
            double[] Vector(string name) => vectors.TryGetValue(name, out var found) ? found : new double[3];
            // BoneTransform.IsEdited, as of Customize+ 2.2.1.3: its test for a bone it applies and keeps
            var edited = Off(Vector("Translation"), 0, 0.00001) || Off(Vector("Rotation"), 0, 0.1) || Off(Vector("Scaling"), 1, 0.00001)
                         || childOwn && Off(Vector("ChildScaling"), 1, 0.00001);
            if (!edited) continue;
            // a child scale is used only by a bone that scales its children on its own; a linked bone can carry a stale one in memory
            if (!childOwn) vectors.Remove("ChildScaling");
            else if (!vectors.ContainsKey("ChildScaling")) vectors["ChildScaling"] = new double[3];
            if (!vectors.ContainsKey("Scaling")) vectors["Scaling"] = new double[3];
            foreach (var (name, vector) in vectors)
            {
                var text = string.Join(" ", vector.Select(Number));
                if (text != (name.Contains("Scal", StringComparison.Ordinal) ? One : Zero)) entries[name] = text;
            }
            foreach (var (name, value) in entries)
                bones[$"{bone.Name} {(BoneFields.TryGetValue(name, out var label) ? label : name)}"] = value;
        }
        return bones;
    }

    private static bool Off(double[] vector, double neutral, double margin) => vector.Any(v => Math.Abs(v - neutral) > margin);

    /// <summary>The bone edits a profile applies with its templates as they are ticked, or with the rows named in
    /// <paramref name="ticks"/> taken as ticked or unticked. Customize+ gives a bone to the last ticked template that holds it.</summary>
    public static Dictionary<string, string> Bones(IReadOnlyList<SetupTemplate> templates, IReadOnlyDictionary<string, bool>? ticks = null)
    {
        var applied = new Dictionary<string, SetupBone>();
        foreach (var one in templates)
        {
            if (!(ticks is not null && ticks.TryGetValue(one.Id, out var taken) ? taken : one.On)) continue;
            foreach (var bone in one.Bones) applied[bone.Name] = bone;
        }
        // through the text Customize+ would hand out for them, so both ways of reading count an edit alike
        return Bones(ProfileJson(applied.Values));
    }

    private static string ProfileJson(IEnumerable<SetupBone> bones)
    {
        static Dictionary<string, double> Vector(double[] v) => new() { ["X"] = v[0], ["Y"] = v[1], ["Z"] = v[2] };
        var list = bones.ToDictionary(b => b.Name, b => new Dictionary<string, object>
        {
            ["Translation"] = Vector(b.Translation),
            ["Rotation"] = Vector(b.Rotation),
            ["Scaling"] = Vector(b.Scaling),
            ["ChildScaling"] = Vector(b.ChildScaling),
            ["PropagateTranslation"] = b.PropagateTranslation,
            ["PropagateRotation"] = b.PropagateRotation,
            ["PropagateScale"] = b.PropagateScale,
            [ChildOwn] = b.ChildScaleIndependent,
        });
        return JsonSerializer.Serialize(new Dictionary<string, object> { ["Bones"] = list });
    }

    /// <summary>The ticked rows of a profile as one name for the bar.</summary>
    public static string? Label(IReadOnlyList<SetupTemplate> templates) => TemplateName(templates.Where(t => t.On).Select(t => t.Name));

    // four decimals: Customize+ shows three, and a float's own noise sits far below
    private static string Number(double value)
    {
        var text = Math.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture);
        return text == "-0" ? "0" : text;
    }

    /// <summary>Every way the live state differs from the saved one, in plain words; only the parts that could be read.</summary>
    public static List<string> Differences(SetupSnapshot saved, SetupSnapshot now, SetupPart known = SetupPart.All)
    {
        var lines = new List<string>();
        if (known.HasFlag(SetupPart.Penumbra)) Penumbra(saved, now, lines);
        if (known.HasFlag(SetupPart.Mods) && saved.PenumbraLoaded && now.PenumbraLoaded) Mods(saved, now, lines);
        if (known.HasFlag(SetupPart.Customize)) Customize(saved, now, lines);
        // the switches of a plugin that is not loaded apply to nothing
        if (known.HasFlag(SetupPart.Settings) && saved.CustomizeLoaded && now.CustomizeLoaded)
        {
            if (saved.CustomizeOn != now.CustomizeOn)
                lines.Add($"Customize+ \"Enable Customize+\" is {OnOff(now.CustomizeOn)}, was {OnOff(saved.CustomizeOn)}");
            if (saved.CustomizeHooksFailed != now.CustomizeHooksFailed)
                lines.Add(now.CustomizeHooksFailed ? "Customize+ has disabled itself: a game hook failed" : "Customize+'s game hooks work, they had failed");
            if (saved.RootEditing != now.RootEditing)
                lines.Add($"Customize+ \"Root editing\" is {OnOff(now.RootEditing)}, was {OnOff(saved.RootEditing)}");
        }
        return lines;
    }

    private static void Penumbra(SetupSnapshot saved, SetupSnapshot now, List<string> lines)
    {
        if (saved.PenumbraLoaded != now.PenumbraLoaded)
        {
            lines.Add(now.PenumbraLoaded ? "Penumbra is loaded, was not" : "Penumbra is not loaded");
            return;
        }
        if (!now.PenumbraLoaded) return;
        if (saved.PenumbraOn != now.PenumbraOn)
            lines.Add(now.PenumbraOn ? "Penumbra is switched on, was off" : "Penumbra is switched off");
        if (saved.CollectionId != now.CollectionId)
            lines.Add($"the collection is \"{now.Collection}\", was \"{saved.Collection}\"");
    }

    private static void Mods(SetupSnapshot saved, SetupSnapshot now, List<string> lines)
    {
        foreach (var key in saved.Mods.Keys.Union(now.Mods.Keys).OrderBy(k => k, StringComparer.Ordinal))
        {
            var had = saved.Mods.TryGetValue(key, out var before);
            var has = now.Mods.TryGetValue(key, out var after);
            if (had && !has) lines.Add($"mod \"{before!.Name}\" is off");
            else if (!had && has) lines.Add($"mod \"{after!.Name}\" is on");
            else if (before is not null && after is not null)
            {
                if (before.Priority != after.Priority)
                    lines.Add($"mod \"{after.Name}\": priority {after.Priority}, was {before.Priority}");
                foreach (var group in before.Options.Keys.Union(after.Options.Keys).OrderBy(g => g, StringComparer.Ordinal))
                {
                    var was = Chosen(before.Options, group);
                    var isNow = Chosen(after.Options, group);
                    if (was != isNow) lines.Add($"mod \"{after.Name}\": \"{group}\" is {isNow}, was {was}");
                }
            }
        }
    }

    private static void Customize(SetupSnapshot saved, SetupSnapshot now, List<string> lines)
    {
        if (saved.CustomizeLoaded != now.CustomizeLoaded)
        {
            lines.Add(now.CustomizeLoaded ? "Customize+ is loaded, was not" : "Customize+ is not loaded");
            return;
        }
        if (!now.CustomizeLoaded) return;
        if (saved.Profile is not null && now.Profile is null)
        {
            lines.Add("no Customize+ profile is on for this character");
            return;
        }
        if (saved.Profile is null && now.Profile is not null)
            lines.Add("a Customize+ profile is on for this character, none was");
        else if (saved.Profile != now.Profile)
            lines.Add("a different Customize+ profile is on");
        lines.AddRange(LegRules.Changes(saved.Rule, now.Rule));
        if (saved is { Rule: not null, BonesListed: not null } && now is { Rule: not null, BonesListed: not null })
        {
            var other = BoneLines(saved.Bones, now.Bones);
            var listed = BoneLines(saved.BonesListed, now.BonesListed);
            // an edit of a bone both bodies share is said once
            lines.AddRange(other.Select(line => listed.Contains(line) ? line : $"{line} (under other leg gear)"));
            lines.AddRange(listed.Where(line => !other.Contains(line)).Select(line => $"{line} (under {LegRules.Shaped})"));
            return;
        }
        // a rule on one side only: that side has two bodies, and the nearer one is the one to hold against the other side
        lines.AddRange(Bodies(saved).SelectMany(before => Bodies(now).Select(after => BoneLines(before, after))).OrderBy(found => found.Count).First());
        // a new rule brings a second body nothing above speaks of; its size shows a rule set on the wrong rows
        if (saved.Rule is null && now is { Rule: not null, BonesListed: { } second })
            lines.Add($"the rule's two bodies: {Edited(now.Bones)} bone(s) edited under other leg gear, {Edited(second)} under {LegRules.Shaped}");
    }

    private static int Edited(Dictionary<string, string> bones) => bones.Keys.Select(k => k.Split(' ')[0]).Distinct().Count();

    private static IEnumerable<Dictionary<string, string>> Bodies(SetupSnapshot snapshot)
    {
        yield return snapshot.Bones;
        if (snapshot is { Rule: not null, BonesListed: { } other }) yield return other;
    }

    private static List<string> BoneLines(Dictionary<string, string> saved, Dictionary<string, string> now)
    {
        var lines = new List<string>();
        foreach (var key in saved.Keys.Union(now.Keys).OrderBy(k => k, StringComparer.Ordinal))
        {
            var had = saved.TryGetValue(key, out var before);
            var has = now.TryGetValue(key, out var after);
            if (had && !has) lines.Add($"Customize+ no longer sets {key} (was {before})");
            else if (!had && has) lines.Add($"Customize+ now sets {key} to {after}");
            else if (before != after) lines.Add($"Customize+ {key} is {after}, was {before}");
        }
        return lines;
    }

    private static string Chosen(Dictionary<string, List<string>> options, string group)
        => options.TryGetValue(group, out var chosen) && chosen.Count > 0 ? string.Join(" + ", chosen) : "nothing";

    private static string OnOff(bool on) => on ? "on" : "off";

    /// <summary>The verdict and the lines behind it. Shortly after a login or a load a difference is waited out, since
    /// the watched plugins may still be starting; what could not be read is said, never passed as unchanged.</summary>
    public static (SetupVerdict Verdict, IReadOnlyList<string> Lines) Judge(SetupSnapshot? saved, SetupReading reading, bool settling)
    {
        if (saved is null) return (SetupVerdict.Hidden, Array.Empty<string>());
        var lines = Differences(saved, reading.Snapshot, reading.Known);
        if (reading.RuleFault is { } fault) lines.Add(fault);
        if (lines.Count > 0)
        {
            // the lines go to the log either way, so a difference that came and went at a login can be traced
            if (settling) return (SetupVerdict.Checking, lines);
            lines.AddRange(reading.Problems.Select(p => "not checked: " + p));
            return (SetupVerdict.Changed, lines);
        }
        return reading.Problems.Count > 0 ? (SetupVerdict.Unknown, reading.Problems) : (SetupVerdict.Ok, Array.Empty<string>());
    }

    /// <summary>The info bar text and its UIColor row (0: the bar's own colour). With <paramref name="template"/> the
    /// Customize+ template in use right now stands for the verdict, cut to a length the bar can carry.</summary>
    public static (string Text, ushort Colour) Bar(SetupVerdict verdict, string? template = null)
    {
        var (text, colour) = verdict switch
        {
            SetupVerdict.Ok => ("Setup OK", (ushort)0),
            SetupVerdict.Changed => ("Setup changed", ChangedColour),
            SetupVerdict.Unknown => ("Setup ?", UnknownColour),
            SetupVerdict.Checking => ("Setup ...", (ushort)0),
            _ => ("", (ushort)0),
        };
        // named only beside a verdict that was reached: while waiting or half blind the name may be as unsure as the rest
        var named = verdict is SetupVerdict.Ok or SetupVerdict.Changed && !string.IsNullOrWhiteSpace(template);
        // the name alone: its colour already tells the two verdicts apart, and the tooltip spells them out
        return named ? (Short(template!.Trim()), colour) : (text, colour);
    }

    public static string Short(string name)
    {
        if (name.Length <= NameLength) return name;
        var cut = NameLength - 3;
        // not between the two halves of one character
        if (char.IsHighSurrogate(name[cut - 1])) cut--;
        return name[..cut].TrimEnd() + "...";
    }

    /// <summary>Whether the entry is on the info bar: a verdict to show, and the plugin's switch over its entries on.</summary>
    public static bool OnBar(SetupVerdict verdict, bool barOn) => barOn && verdict != SetupVerdict.Hidden;

    /// <summary>What the info bar entry was last given, so that it is written again only when its text or its colour
    /// changes: with a template named, the colour is all that tells the verdicts apart.</summary>
    public sealed class BarShown
    {
        private (string Text, ushort Colour)? shown;

        public void Clear() => shown = null;

        /// <summary>The text and colour to write, or null while the entry holds them already.</summary>
        public (string Text, ushort Colour)? Due(SetupVerdict verdict, string? template)
        {
            var now = Bar(verdict, template);
            return shown == now ? null : now;
        }

        // told only after the write went through, so a write that failed stays due
        public void Wrote((string Text, ushort Colour) bar) => shown = bar;
    }

    /// <summary>Why an answer to a Save or Forget question must not be acted on, or null when it may: the question
    /// belongs to the character and the moment it was asked for.</summary>
    public static string? Refusal(ulong askedFor, ulong current, DateTime askedAt, DateTime now)
    {
        if (askedFor == 0 || current == 0) return "no character is logged in";
        if (askedFor != current) return "another character is logged in than the one the question was about";
        return (now - askedAt).TotalSeconds > QuestionSeconds ? "the question was asked too long ago; ask again" : null;
    }

    /// <summary>The templates of the profile in use, as one name; null when there is none to name.</summary>
    public static string? TemplateName(IEnumerable<string> templates)
    {
        var names = templates.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()).ToList();
        return names.Count == 0 ? null : string.Join(" + ", names);
    }

    /// <param name="now">The moment the words are for; this one when left out.</param>
    public static string Tooltip(SetupVerdict verdict, IReadOnlyList<string> lines, DateTime savedAt, string? template = null, DateTime? now = null)
    {
        var saved = Moment.On(savedAt, now ?? DateTime.Now);
        var uses = string.IsNullOrWhiteSpace(template) ? "" : $"\nCustomize+ template in use: {template}";
        switch (verdict)
        {
            case SetupVerdict.Ok:
                return $"Mods and Customize+ edits are as saved {saved}.{uses}\nClick for the window.";
            case SetupVerdict.Checking:
                return "Just logged in or loaded: a difference seen now may only be a plugin still starting.";
            case SetupVerdict.Changed:
            case SetupVerdict.Unknown:
                var shown = lines.Take(TooltipLines).ToList();
                if (lines.Count > shown.Count) shown.Add($"and {lines.Count - shown.Count} more");
                var head = verdict == SetupVerdict.Changed ? $"Changed since the setup was saved {saved}:" : "The setup could not be checked completely:";
                var foot = verdict == SetupVerdict.Changed ? "Click for the window: it lists everything and can keep this state." : "Click for the window.";
                return string.Join("\n", shown.Prepend(head).Append(foot)) + uses;
            default:
                return "";
        }
    }

    /// <summary>The chat lines for a click on the entry and for the command.</summary>
    public static List<string> Report(SetupVerdict verdict, IReadOnlyList<string> lines, SetupSnapshot? saved, DateTime? now = null)
    {
        var when = saved is null ? "" : Moment.On(saved.SavedAt, now ?? DateTime.Now);
        switch (verdict)
        {
            case SetupVerdict.Ok:
                return new List<string> { $"setup is as saved {when}: {Summary(saved!)}." };
            case SetupVerdict.Checking:
                return new List<string> { "setup: just logged in or loaded, and a difference seen now may only be a plugin still starting; ask again in a few seconds." };
            case SetupVerdict.Changed:
                return lines.Select(l => "- " + l).Prepend($"setup changed since it was saved {when}:")
                    .Append($"undo these to go back, or keep them: {KeepHint}.").ToList();
            case SetupVerdict.Unknown:
                return lines.Select(l => "- " + l).Prepend("setup could not be checked completely:").ToList();
            default:
                return new List<string> { $"no setup is saved for this character; {KeepHint}, records the current one." };
        }
    }

    public static string Summary(SetupSnapshot snapshot)
    {
        var parts = new List<string>();
        if (!snapshot.PenumbraLoaded) parts.Add("Penumbra not loaded");
        else
        {
            var names = ModNames(snapshot);
            var mods = names.Count == 0 ? "no mods on" : $"{names.Count} mod(s) on ({string.Join("; ", names)})";
            parts.Add($"collection \"{snapshot.Collection}\" with {mods}" + (snapshot.PenumbraOn ? "" : ", Penumbra switched off"));
        }
        if (!snapshot.CustomizeLoaded) parts.Add("Customize+ not loaded");
        else
        {
            var bones = $"{Edited(snapshot.Bones)} bone(s) edited" + (snapshot is { Rule: not null, BonesListed: { } listed } ? $", {Edited(listed)} under {LegRules.Shaped}" : "");
            parts.Add((snapshot.Profile is null ? "no Customize+ profile on" : $"Customize+ profile on with {bones}")
                      + (snapshot.CustomizeOn ? "" : ", \"Enable Customize+\" off") + (snapshot.CustomizeHooksFailed ? ", its game hooks failed" : ""));
            parts.Add($"\"Root editing\" {OnOff(snapshot.RootEditing)}");
            if (snapshot.Rule is { } rule) parts.Add($"leg gear rule on (leg models: {LegRules.Models(rule)})");
        }
        return string.Join("; ", parts);
    }

    public static List<string> ModNames(SetupSnapshot snapshot) => snapshot.Mods.Values.Select(m => m.Name).OrderBy(n => n, StringComparer.Ordinal).ToList();

    /// <summary>The saved setup as labelled values, for the window; <see cref="Summary"/> says the same in one line.</summary>
    public static List<SetupFact> Facts(SetupSnapshot snapshot, DateTime? now = null)
    {
        var facts = new List<SetupFact> { new("Saved", Moment.Alone(snapshot.SavedAt, now ?? DateTime.Now)) };
        if (!snapshot.PenumbraLoaded) facts.Add(new("Penumbra", "not loaded"));
        else
        {
            if (!snapshot.PenumbraOn) facts.Add(new("Penumbra", "switched off"));
            facts.Add(new("Penumbra collection", snapshot.Collection));
            var names = ModNames(snapshot);
            facts.Add(new("Mods on", names.Count.ToString(CultureInfo.InvariantCulture), names));
        }
        if (!snapshot.CustomizeLoaded)
        {
            facts.Add(new("Customize+", "not loaded"));
            return facts;
        }
        if (!snapshot.CustomizeOn) facts.Add(new("Customize+", "\"Enable Customize+\" off"));
        if (snapshot.CustomizeHooksFailed) facts.Add(new("Customize+ game hooks", "failed"));
        if (snapshot.Profile is null) facts.Add(new("Customize+ profile", "none on"));
        else if (snapshot is { Rule: not null, BonesListed: { } listed })
        {
            facts.Add(new("Bones edited under other leg gear", Edited(snapshot.Bones).ToString(CultureInfo.InvariantCulture)));
            facts.Add(new($"Bones edited under {LegRules.Shaped}", Edited(listed).ToString(CultureInfo.InvariantCulture)));
        }
        else facts.Add(new("Bones edited", Edited(snapshot.Bones).ToString(CultureInfo.InvariantCulture)));
        facts.Add(new("Root editing", OnOff(snapshot.RootEditing)));
        facts.Add(new("Leg gear rule", snapshot.Rule is { } rule ? $"on (leg models: {LegRules.Models(rule)})" : "none"));
        return facts;
    }

    // the window's own word for a save: the saved setup is listed right above it
    public const string SavedHead = "Setup saved.";

    public static string SavedLine(SetupSnapshot snapshot) => $"setup saved: {Summary(snapshot)}.";

    /// <summary>Said with a save that has nothing of a plugin in it, since a later load of that plugin then reads as a change.</summary>
    public static string? SavedWithout(SetupSnapshot snapshot)
    {
        var missing = new List<string>();
        if (!snapshot.PenumbraLoaded) missing.Add("Penumbra");
        if (!snapshot.CustomizeLoaded) missing.Add("Customize+");
        return missing.Count == 0 ? null : $"{string.Join(" and ", missing)} was not loaded, so the saved setup holds nothing of it; load it and save again if that is not meant.";
    }

    public const string ForgottenLine = "setup forgotten for this character; its info bar entry is gone.";
    public const string NothingToForgetLine = "no setup is saved for this character.";
    public const string NotLoggedInLine = "setup: log in on a character first.";
    public const string NotReadyLine = "setup: the character is still loading; try again in a moment.";
    public const string UsageLine = "setup takes no word: it says how the setup is. Saving and forgetting are in the window (/helper).";
    // a command line recalled from the chat history with one key would otherwise overwrite the saved setup unasked
    public const string InWindowLine = "setup is saved and forgotten in the window (/helper), which asks first; no command does it.";

    public static string NotSavedLine(IReadOnlyList<string> problems) => "setup not saved, it could not be read completely: " + string.Join("; ", problems) + ".";

    /// <summary>What a press on Save would do, for the question the window asks first: the changes it would keep, or
    /// the state it would record when nothing is saved yet. <c>Anything</c> is false when a save would change nothing.</summary>
    public static (string Head, IReadOnlyList<string> Lines, bool Anything) SaveQuestion(SetupSnapshot? saved, SetupSnapshot current, DateTime? now = null)
    {
        if (saved is null) return ("Record this as the character's setup?", new[] { Summary(current) }, true);
        var lines = Differences(saved, current);
        var when = Moment.On(saved.SavedAt, now ?? DateTime.Now);
        return lines.Count == 0
            ? ($"Nothing differs from the setup saved {when}.", Array.Empty<string>(), false)
            : ($"Keep these changes as the character's setup? They replace what was saved {when}.", lines, true);
    }

    public const string ForgetQuestion = "Forget this character's setup? Its info bar entry goes away and nothing is watched until a new one is saved.";

    public static string VerdictTrace(SetupVerdict verdict, IReadOnlyList<string> lines)
        => lines.Count == 0 ? $"setup: {verdict}" : $"setup: {verdict}: {string.Join(" | ", lines)}";

    public static string ReadTrace(SetupReading reading, double milliseconds)
        => (reading.Problems.Count == 0 && reading.Known == SetupPart.All ? $"setup: reads: {Summary(reading.Snapshot)}" : $"setup: reads only {reading.Known}: {string.Join(" | ", reading.Problems)}")
           + $" ({Ms(milliseconds)} ms)";

    /// <summary>The cost of the last stretch's looks; the time of the longest is there to hold against that minute's frames.</summary>
    public static string StatsTrace(int looks, double totalMs, double penumbraMs, double customizeMs, double longestMs, DateTime longestAt)
    {
        if (looks == 0) return "setup: 0 look(s)";
        return $"setup: {looks} look(s), mean {Ms(totalMs / looks)} ms (Penumbra {Ms(penumbraMs / looks)}, Customize+ {Ms(customizeMs / looks)}), "
               + $"longest {Ms(longestMs)} ms at {longestAt.ToString("HH:mm:ss", CultureInfo.InvariantCulture)}";
    }

    public static string FirstLookTrace(double milliseconds) => $"setup: first look took {Ms(milliseconds)} ms";

    private static string Ms(double milliseconds) => milliseconds.ToString("0.##", CultureInfo.InvariantCulture);
}
