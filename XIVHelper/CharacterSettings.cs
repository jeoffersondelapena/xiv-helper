using System.Text.Json;

namespace XIVHelper;

/// <summary>Kept for one character alone.</summary>
public sealed record CharacterSettings
{
    public int Version { get; init; } = CharacterFile.FormatVersion;
    /// <summary>Off, none of the plugin's entries is on the server info bar for this character, whatever its own switch says.</summary>
    public bool InfoBar { get; init; } = true;
}

public static class CharacterFile
{
    public const int FormatVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string FileName(ulong contentId) => $"character-{contentId:X16}.json";

    public static string ToJson(CharacterSettings settings) => JsonSerializer.Serialize(settings, JsonOptions);

    public static (CharacterSettings? Settings, string? Error) FromJson(string text)
    {
        CharacterSettings? settings;
        try
        {
            settings = JsonSerializer.Deserialize<CharacterSettings>(text);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return (null, ex.Message);
        }
        if (settings is null) return (null, "the file is empty");
        return settings.Version == FormatVersion ? (settings, null) : (null, $"it is format {settings.Version}, this build reads {FormatVersion}");
    }

    // each a clause that a sentence can end on
    /// <param name="kept">Settings other than the defaults are in use, read or set before, and stay.</param>
    public static string Broken(string why, bool kept = false)
        => $"this character's settings could not be read ({why.TrimEnd('.')}); {InUse(kept)}, and a change replaces the file";

    public static string Unseen(string why, bool kept)
        => $"this character's settings could not be opened ({why.TrimEnd('.')}); {InUse(kept)} until they can be, and a change made meanwhile is not saved";

    private static string InUse(bool kept) => kept ? "they stay as they were" : "the defaults are in use";

    /// <summary>What the file system said went wrong, without the path: the file's name holds the character's id, which
    /// goes neither to the log nor to chat.</summary>
    public static string Reason(string message, string folder, ulong contentId)
    {
        var file = Path.Combine(folder, FileName(contentId));
        foreach (var (path, word) in new[] { (file + ".tmp", "the character's file"), (file, "the character's file"), (folder, "the config folder") })
            message = message.Replace(path, word, StringComparison.OrdinalIgnoreCase);
        // a path spelled another way still names the file
        return message.Replace(FileName(contentId), "the character's file", StringComparison.OrdinalIgnoreCase)
            .Replace($"{contentId:X16}", "(the character)", StringComparison.OrdinalIgnoreCase);
    }

    public static string Unwritten(string why) => $"this character's settings could not be written ({why.TrimEnd('.')}); the change lasts until the plugin unloads or the character changes";
}

/// <summary>The settings of the character in the game, read when that character changes. No other game window has
/// the same character, so the file is this window's alone.</summary>
public sealed class CharacterStore
{
    public const double RetrySeconds = 5;

    private readonly string folder;
    private readonly Action<string>? diag;
    private DateTime lastTry = DateTime.MinValue;
    private bool unseen;
    private string? saidError;
    // what is in use came from the file or from a change made here, not from the defaults alone
    private bool kept;

    /// <summary>The character's content id; 0 while none is in the game.</summary>
    public ulong Character { get; private set; }

    public CharacterSettings Current { get; private set; } = new();

    /// <summary>Whether the plugin's info bar entries may show: for a character in the game whose switch is on.</summary>
    public bool BarOn => Character != 0 && Current.InfoBar;

    public string? Error { get; private set; }

    public event Action? Changed;

    public CharacterStore(string folder, Action<string>? diag = null)
    {
        this.folder = folder;
        this.diag = diag;
    }

    private string FilePath => Path.Combine(folder, CharacterFile.FileName(Character));

    /// <summary>Told which character is in the game (0 for none) at every look: another one's file is read at once, and
    /// a file that could not be opened is tried again every few seconds.</summary>
    public void Follow(ulong character, DateTime now)
    {
        if (character != Character)
        {
            Character = character;
            (Current, kept) = (new CharacterSettings(), false);
            lastTry = now;
            Load("the character changed");
            Changed?.Invoke();
            return;
        }
        if (!unseen || (now - lastTry).TotalSeconds < RetrySeconds) return;
        lastTry = now;
        var before = (Current, Error);
        Load("tried again");
        if (before != (Current, Error)) Changed?.Invoke();
    }

    /// <summary>False, and nothing changed, while no character is in the game.</summary>
    public bool Change(Func<CharacterSettings, CharacterSettings> change, string what)
    {
        if (Character == 0) return false;
        Current = change(Current);
        kept = true;
        // a file that could not be opened may hold what the character had set
        if (unseen)
        {
            diag?.Invoke($"character: {what}; not saved, the file could not be opened");
            Changed?.Invoke();
            return true;
        }
        var draft = FilePath + ".tmp";
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(draft, CharacterFile.ToJson(Current));
            File.Move(draft, FilePath, overwrite: true);
            Error = null;
            diag?.Invoke($"character: {what}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error = CharacterFile.Unwritten(CharacterFile.Reason(ex.Message, folder, Character));
            diag?.Invoke($"character: {what}; {Error}");
            try { File.Delete(draft); }
            catch (Exception gone) when (gone is IOException or UnauthorizedAccessException) { }
        }
        saidError = Error;
        Changed?.Invoke();
        return true;
    }

    private void Load(string why)
    {
        (unseen, Error) = (false, null);
        if (Character == 0) return;
        try
        {
            // read without asking first whether it is there: that question answers no for a folder closed to this window too
            var (found, fault) = CharacterFile.FromJson(File.ReadAllText(FilePath));
            if (found is null) Error = CharacterFile.Broken(fault ?? "no reason given", kept);
            else (Current, kept) = (found, true);
        }
        // never written: the defaults
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            (unseen, Error) = (true, CharacterFile.Unseen(CharacterFile.Reason(ex.Message, folder, Character), kept));
        }
        // a file that stays closed is tried every few seconds and said once
        if (Error is null) diag?.Invoke($"character: info bar entries {(Current.InfoBar ? "on" : "off")} ({why})");
        else if (Error != saidError) diag?.Invoke($"character: {Error} ({why})");
        saidError = Error;
    }
}

/// <summary>The one switch over every entry this plugin puts on the server info bar, kept for each character.</summary>
public static class BarSwitch
{
    public const string Usage = "/helper bar flips XIV Helper's info bar entries for this character; /helper bar on and /helper bar off set them.";

    public const string NoCharacter = "log in on a character first: the switch over the info bar entries is kept for each character.";

    /// <summary>For a page whose own switch asks for an entry that this one keeps off.</summary>
    public const string OffNote = "All of XIV Helper's info bar entries are switched off for this character. The switch at the foot of the sidebar, or /helper bar, turns them back on.";

    /// <summary>The state "/helper bar" with these words asks for; null for words it does not know.</summary>
    public static bool? Wanted(string words, bool now) => words.Trim().ToLowerInvariant() switch
    {
        "" => !now,
        "on" => true,
        "off" => false,
        _ => null,
    };

    // without a character in the game there is no switch to read out
    public static string Chip(bool on, bool character = true) => !character ? "Bar entries" : on ? "Bar entries: on" : "Bar entries: off";

    public static string Tooltip(bool on, bool character = true) => !character
        ? "XIV Helper's entries on the server info bar: one switch for each character. Log in on one to use it."
        : on ? "XIV Helper's entries on the server info bar are on for this character. A press hides them all, as /helper bar does."
        : "XIV Helper's entries on the server info bar are all hidden for this character. A press shows them again, as /helper bar does.";

    public static string Said(bool on) => on
        ? "info bar entries on for this character: each shows again under its own rule."
        : "info bar entries off for this character: nothing of XIV Helper is on the server info bar until /helper bar, or the switch at the foot of its window's sidebar, turns them back on.";

    public static string Log(bool on) => $"info bar entries {(on ? "on" : "off")}";

    /// <summary>Whether the job rankings' entry may show: its own switch, under the character's one above all.</summary>
    public static bool Ranks(bool barOn, HelperSettings settings) => barOn && settings.RanksInBar;

    /// <summary>"/helper bar" with its words, carried out for the character in the game; what to say in chat.</summary>
    public static string Run(CharacterStore store, string words)
    {
        if (store.Character == 0) return NoCharacter;
        if (Wanted(words, store.Current.InfoBar) is not { } on) return Usage;
        store.Change(current => current with { InfoBar = on }, Log(on));
        return Said(store.Current.InfoBar) + (store.Error is { } error ? $" But {error}." : "");
    }

    /// <summary>A press on the switch in the window: the opposite of what it shows. Nothing while no character is in the game.</summary>
    public static void Press(CharacterStore store)
    {
        var on = !store.Current.InfoBar;
        store.Change(current => current with { InfoBar = on }, Log(on));
    }
}
