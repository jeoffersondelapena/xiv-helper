using System.Text.Json;
using System.Text.Json.Serialization;
using XIVHelper.Ranks;

namespace XIVHelper;

/// <summary>Kept for every character alike.</summary>
public sealed record HelperSettings
{
    public int Version { get; init; } = SettingsFile.FormatVersion;
    /// <summary>Page ids in the sidebar's order; empty for the default.</summary>
    public List<string> Pages { get; init; } = new();
    public bool RanksInBar { get; init; } = true;
    [JsonConverter(typeof(JsonStringEnumConverter<BarStyle>))]
    public BarStyle RanksBar { get; init; } = BarStyle.Letters;
    /// <summary>On, the RSR button leaves the targets to the player in Frontline on tanks, melee and Red Mage; off, as by
    /// default, RSR picks them there on every job.</summary>
    public bool FrontlineByJob { get; init; }
    /// <summary>Off, none of the plugin's entries is on the server info bar, whatever its own switch says.</summary>
    public bool InfoBar { get; init; } = true;
}

/// <summary>The one switch over every entry this plugin puts on the server info bar.</summary>
public static class BarSwitch
{
    public const string Usage = "/helper bar flips XIV Helper's info bar entries; /helper bar on and /helper bar off set them.";

    /// <summary>For a page whose own switch asks for an entry that this one keeps off.</summary>
    public const string OffNote = "All of XIV Helper's info bar entries are switched off. The switch at the foot of the sidebar, or /helper bar, turns them back on.";

    /// <summary>The state "/helper bar" with these words asks for; null for words it does not know.</summary>
    public static bool? Wanted(string words, bool now) => words.Trim().ToLowerInvariant() switch
    {
        "" => !now,
        "on" => true,
        "off" => false,
        _ => null,
    };

    public static string Chip(bool on) => on ? "Bar entries: on" : "Bar entries: off";

    public static string Tooltip(bool on) => on
        ? "XIV Helper's entries on the server info bar are on. A press hides them all, as /helper bar does."
        : "XIV Helper's entries on the server info bar are all hidden. A press shows them again, as /helper bar does.";

    public static string Said(bool on) => on
        ? "info bar entries on: each shows again under its own rule."
        : "info bar entries off: nothing of XIV Helper is on the server info bar until /helper bar, or the switch at the foot of its window's sidebar, turns them back on.";

    public static string Log(bool on) => $"info bar entries {(on ? "on" : "off")}";

    /// <summary>Whether the job rankings' entry may show: its own switch, under the one above all.</summary>
    public static bool Ranks(HelperSettings settings) => settings.InfoBar && settings.RanksInBar;

    /// <summary>"/helper bar" with its words, carried out on the settings; what to say in chat.</summary>
    public static string Run(SettingsStore store, string words)
    {
        // the other game window may have set it within the seconds between two looks at the file
        store.Refresh();
        if (Wanted(words, store.Current.InfoBar) is not { } on) return Usage;
        store.Change(current => current with { InfoBar = on }, Log(on));
        return Said(store.Current.InfoBar) + (store.Error is { } error ? $" But {error}." : "");
    }

    /// <summary>A press on the switch in the window: the opposite of what the window shows.</summary>
    public static void Press(SettingsStore store)
    {
        var on = !store.Current.InfoBar;
        store.Change(current => current with { InfoBar = on }, Log(on));
    }
}

public sealed record PageInfo(string Id, string Label, string Section);

public static class SettingsFile
{
    public const int FormatVersion = 1;
    public const string FileName = "settings.json";
    // RebornMaterial's M3ShellWindow keeps its pages in this private list; the window reorders it
    public const string ShellType = "M3ShellWindow";
    public const string ShellPages = "_pages";

    public const string ButtonPage = "button";
    public const string RanksPage = "ranks";
    public const string SealRockPage = "sealrock";
    public const string SetupPage = "setup";
    public const string LegsPage = "legs";
    public const string SettingsPage = "settings";

    // default order: pages of one section side by side
    public static readonly IReadOnlyList<PageInfo> Pages = new[]
    {
        new PageInfo(ButtonPage, "Rotation button", "Combat"),
        new PageInfo(RanksPage, "Job rankings", "Combat"),
        new PageInfo(SealRockPage, "Seal Rock", "Combat"),
        new PageInfo(SetupPage, "Setup", "Look"),
        new PageInfo(LegsPage, "Body by leg gear", "Look"),
        new PageInfo(SettingsPage, "Settings", "Window"),
    };

    public static readonly IReadOnlyList<string> DefaultOrder = Pages.Select(page => page.Id).ToList();

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string ToJson(HelperSettings settings) => JsonSerializer.Serialize(settings, JsonOptions);

    public static (HelperSettings? Settings, string? Error) FromJson(string text)
    {
        HelperSettings? settings;
        try
        {
            settings = JsonSerializer.Deserialize<HelperSettings>(text);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return (null, ex.Message);
        }
        if (settings is null) return (null, "the file is empty");
        if (settings.Version != FormatVersion) return (null, $"it is format {settings.Version}, this build reads {FormatVersion}");
        if (!Enum.IsDefined(settings.RanksBar)) return (null, "its info bar style is none this build knows");
        return (settings with { Pages = settings.Pages ?? new List<string>() }, null);
    }

    // each a clause the settings page ends with a full stop
    /// <param name="kept">Settings other than the defaults are in use, read or set before, and stay.</param>
    public static string Broken(string why, bool kept = false)
        => $"the settings could not be read ({why.TrimEnd('.')}); {InUse(kept)}, and a change here replaces the file";

    public static string Unseen(string why, bool kept = false)
        => $"the settings could not be opened ({why.TrimEnd('.')}); {InUse(kept)} until they can be, and a change made meanwhile is not saved";

    private static string InUse(bool kept) => kept ? "they stay as they were" : "the defaults are in use";

    public static string Unwritten(string why) => $"the settings could not be written ({why.TrimEnd('.')}); the change lasts until the plugin unloads";

    /// <summary>Every known page once: the saved ones as saved, then each of the rest behind the last page of its own
    /// section, or at the end when none of that section is there yet.</summary>
    public static List<string> Order(IEnumerable<string>? saved, IReadOnlyList<string> known)
    {
        var order = new List<string>();
        foreach (var id in saved ?? Array.Empty<string>())
            if (id is not null && known.Contains(id) && !order.Contains(id)) order.Add(id);
        foreach (var id in known)
        {
            if (order.Contains(id)) continue;
            // a page a later build adds joins its section, so the section's name does not show twice
            var section = Section(id);
            var last = section is null ? -1 : order.FindLastIndex(other => Section(other) == section);
            if (last < 0) order.Add(id);
            else order.Insert(last + 1, id);
        }
        return order;
    }

    private static string? Section(string id) => Pages.FirstOrDefault(page => page.Id == id)?.Section;

    /// <summary>One page a step up (-1) or down (1); null when it cannot move that way.</summary>
    public static List<string>? Moved(IReadOnlyList<string> order, string id, int step)
    {
        var at = -1;
        for (var i = 0; i < order.Count; i++)
            if (order[i] == id) at = i;
        var to = at + Math.Sign(step);
        if (at < 0 || step == 0 || to < 0 || to >= order.Count) return null;
        var moved = order.ToList();
        (moved[at], moved[to]) = (moved[to], moved[at]);
        return moved;
    }

    public static bool SameOrder(IReadOnlyList<string> one, IReadOnlyList<string> other) => one.SequenceEqual(other);

    /// <summary>Puts a list in the order of its items' ids; false, with the list untouched, unless the ids are exactly
    /// those of the order.</summary>
    public static bool Sort<T>(List<T> items, Func<T, string> id, IReadOnlyList<string> order)
    {
        var places = new Dictionary<string, int>();
        for (var at = 0; at < order.Count; at++) places.TryAdd(order[at], at);
        if (places.Count != order.Count || items.Count != order.Count || items.Select(id).Distinct().Count() != items.Count || items.Any(item => !places.ContainsKey(id(item))))
            return false;
        var sorted = items.OrderBy(item => places[id(item)]).ToList();
        items.Clear();
        items.AddRange(sorted);
        return true;
    }
}

/// <summary>What a press on Save came to.</summary>
public enum OrderSave
{
    Nothing,
    Saved,
    // another order was saved since the arranging began; that one stands
    Superseded,
}

/// <summary>The order being arranged on the settings page. Nothing of it is in use until it is saved.</summary>
public sealed class OrderDraft
{
    private List<string>? from;
    private List<string>? order;

    public bool Any => order is not null;

    /// <summary>True once another order was saved than the one the arranging started from.</summary>
    public bool Stale(IReadOnlyList<string> saved) => from is not null && !SettingsFile.SameOrder(from, saved);

    public IReadOnlyList<string> Shown(IReadOnlyList<string> saved) => order is null || Stale(saved) ? saved : order;

    public bool Unsaved(IReadOnlyList<string> saved) => !SettingsFile.SameOrder(Shown(saved), saved);

    /// <summary>One page a step up (-1) or down (1) in what is shown; false when it cannot move that way.</summary>
    public bool Move(IReadOnlyList<string> saved, string id, int step)
    {
        if (SettingsFile.Moved(Shown(saved), id, step) is not { } next) return false;
        // arranged back to the saved order, there is nothing left to save
        (from, order) = SettingsFile.SameOrder(next, saved) ? (null, null) : (saved.ToList(), next);
        return true;
    }

    public void Drop() => (from, order) = (null, null);

    /// <summary>Makes what is shown the saved order, unless another order was saved since the arranging began.</summary>
    public OrderSave Save(SettingsStore store)
    {
        var arranging = Any;
        // the other game window may have saved within the seconds between two looks at the file
        store.Refresh();
        var saved = store.PageOrder;
        // the window drops a draft itself when the store says the order changed
        if (arranging && (!Any || Stale(saved)))
        {
            Drop();
            return OrderSave.Superseded;
        }
        if (order is null) return OrderSave.Nothing;
        var arranged = order.ToList();
        Drop();
        store.Change(current => current with { Pages = arranged }, $"pages in the order {string.Join(", ", arranged)}");
        return OrderSave.Saved;
    }
}

/// <summary>Each game window keeps its own copy; a change is made on what the file holds then.</summary>
public sealed class SettingsStore
{
    public const double FollowSeconds = 5;
    public const int MoveTries = 3;
    // on the frame thread
    public const int MovePauseMs = 2;

    private enum Trouble
    {
        None,
        Broken,
        Unseen,
        Unwritten,
    }

    private readonly string path;
    private readonly Action<string>? diag;
    private DateTime fileTime;
    private DateTime lastCheck = DateTime.MinValue;
    private Trouble trouble;
    private string? saidError;
    // what is in use came from a file or from a change made here, not from the defaults alone
    private bool kept;

    public HelperSettings Current { get; private set; } = new();

    public string? Error { get; private set; }

    public event Action? Changed;

    public SettingsStore(string path, Action<string>? diag = null)
    {
        this.path = path;
        this.diag = diag;
        Load("at load");
    }

    public List<string> PageOrder => SettingsFile.Order(Current.Pages, SettingsFile.DefaultOrder);

    // a file that is not written yet keeps its change in memory, so that is not read over
    private bool Stale => OnDisk() != fileTime || trouble is Trouble.Broken or Trouble.Unseen;

    public void Change(Func<HelperSettings, HelperSettings> change, string what)
    {
        if (Stale) Load("before a change");
        Current = change(Current);
        kept = true;
        // a file that could not be opened may hold an order worth keeping
        if (trouble == Trouble.Unseen)
        {
            diag?.Invoke($"settings: {what}; not saved, the file could not be opened");
            Changed?.Invoke();
            return;
        }
        try
        {
            Write();
            fileTime = OnDisk();
            (trouble, Error) = (Trouble.None, null);
            diag?.Invoke($"settings: {what}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            (trouble, Error) = (Trouble.Unwritten, SettingsFile.Unwritten(ex.Message));
            diag?.Invoke($"settings: {what}; {Error}");
        }
        saidError = Error;
        Changed?.Invoke();
    }

    // another game window wrote it, or it was put back by hand
    public void Follow(DateTime now)
    {
        if ((now - lastCheck).TotalSeconds < FollowSeconds) return;
        lastCheck = now;
        Refresh();
    }

    /// <summary>Reads the file again now if it changed or could not be read.</summary>
    public void Refresh()
    {
        if (!Stale) return;
        var before = (SettingsFile.ToJson(Current), Error);
        Load(OnDisk() != fileTime ? "the file changed on disk" : "read again after a failure");
        if (before != (SettingsFile.ToJson(Current), Error)) Changed?.Invoke();
    }

    private DateTime OnDisk()
    {
        try { return File.Exists(path) ? File.GetLastWriteTimeUtc(path) : default; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return fileTime; }
    }

    // whole or not at all: the other game window may read at any moment
    private void Write()
    {
        var folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
        // a draft per game window: two of them write into one folder
        var draft = $"{path}.{Environment.ProcessId}.tmp";
        try
        {
            File.WriteAllText(draft, SettingsFile.ToJson(Current));
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    File.Move(draft, path, overwrite: true);
                    return;
                }
                // a window reading the file: refused as in use or as no access
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < MoveTries)
                {
                    Thread.Sleep(MovePauseMs);
                }
            }
        }
        catch
        {
            try { File.Delete(draft); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    // a file that cannot be read or opened leaves what is in use as it is: a switch set to off must not come back on
    // because the other game window was writing at that moment
    private void Load(string why)
    {
        (trouble, Error) = (Trouble.None, null);
        fileTime = default;
        try
        {
            // read without asking first whether it is there: that question answers no for a folder closed to this window too
            var text = File.ReadAllText(path);
            fileTime = File.GetLastWriteTimeUtc(path);
            var (found, fault) = SettingsFile.FromJson(text);
            if (found is null) (trouble, Error) = (Trouble.Broken, SettingsFile.Broken(fault ?? "no reason given", kept));
            else (Current, kept) = (found, true);
        }
        // gone, or never written: the defaults, which is how the settings are put back by hand
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            (Current, kept) = (new HelperSettings(), false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            (trouble, Error) = (Trouble.Unseen, SettingsFile.Unseen(ex.Message, kept));
        }
        // a file that stays unreadable is read every few seconds and said once
        if (Error is null)
            diag?.Invoke($"settings: pages {string.Join(", ", PageOrder)}; ranks in the bar {(Current.RanksInBar ? "on" : "off")}, {Current.RanksBar}; "
                         + $"Frontline targets by job {(Current.FrontlineByJob ? "on" : "off")}; info bar entries {(Current.InfoBar ? "on" : "off")} ({why})");
        else if (Error != saidError) diag?.Invoke($"settings: {Error} ({why})");
        saidError = Error;
    }
}
