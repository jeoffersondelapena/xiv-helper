using System.Collections;
using System.Diagnostics;
using System.Reflection;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Gui.Dtr;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;

namespace XIVHelper.Setup;

/// <summary>Game, plugin and file side of <see cref="SetupWatch"/>: reads Penumbra and Customize+, keeps one saved setup
/// per character and shows the verdict in the server info bar. Frame thread only.</summary>
internal sealed class SetupWatcher : IDisposable
{
    private const string Penumbra = "Penumbra";
    private const string CustomizePlus = "CustomizePlus";
    // Customize+'s ErrorCode, as of 2.2.1.3
    private const int CustomizeInvalidCharacter = 1;
    private const int CustomizeNoProfile = 3;
    private const double OptionSeconds = 5;

    /// <summary>What the window shows of the watch.</summary>
    public sealed record View(ulong Character, SetupVerdict Verdict, IReadOnlyList<string> Lines, SetupSnapshot? Saved, string? SavedError,
                              string? Template, string? Profile, bool ShowName);

    /// <summary>The state a press on Save would record, read when the question is asked, so that what is confirmed is what is written.</summary>
    public sealed record Pending(ulong Character, DateTime AskedAt, SetupSnapshot? Snapshot, string Head, IReadOnlyList<string> Lines);

    private readonly IDalamudPluginInterface pluginInterface;
    private readonly IClientState clientState;
    private readonly IPlayerState playerState;
    private readonly IObjectTable objects;
    private readonly ICondition condition;
    private readonly IChatGui chat;
    private readonly IPluginLog log;
    private readonly Action<string>? diag;
    private readonly string folder;
    private readonly string namePath;
    private readonly IDtrBarEntry entry;
    private readonly CustomizeObjects customize = new();
    // call names and shapes as of Penumbra 1.7.2.1 and Customize+ 2.2.1.3
    private readonly ICallGateSubscriber<int, (bool, bool, (Guid, string))> collectionForObject;
    private readonly ICallGateSubscriber<Guid, bool, bool, int, (int, Dictionary<string, (bool, int, Dictionary<string, List<string>>, bool, bool)>?)> allModSettings;
    private readonly ICallGateSubscriber<bool> penumbraOn;
    private readonly ICallGateSubscriber<Dictionary<string, string>> modList;
    private readonly ICallGateSubscriber<ushort, (int, Guid?)> activeProfile;
    private readonly ICallGateSubscriber<Guid, (int, string?)> profileById;

    private Dictionary<string, string> modNames = new();
    private ulong character;
    private SetupSnapshot? saved;
    private string? savedError;
    private DateTime settleFrom = DateTime.MinValue;
    private DateTime lastPoll = DateTime.MinValue;
    private DateTime lastOptionRead = DateTime.MinValue;
    private DateTime statsFrom = DateTime.MinValue;
    private (bool Penumbra, bool Customize) lastLoaded;
    private SetupVerdict verdict = SetupVerdict.Hidden;
    private IReadOnlyList<string> lines = Array.Empty<string>();
    private string? template;
    private string? profileName;
    private bool showName = true;
    private string shownText = "";
    private string shownTooltip = "";
    private string? lastTrace;
    private string? lastError;
    private string? namesError;
    private bool readLogged;
    private bool looked;
    private int looks;
    private double lookMs;
    private double penumbraMs;
    private double customizeMs;
    private double longestMs;
    private DateTime longestAt;

    /// <summary>Opens the plugin's window; a click on the entry goes there.</summary>
    public Action? OpenWindow { get; set; }

    public SetupWatcher(IDalamudPluginInterface pluginInterface, IDtrBar dtrBar, IClientState clientState, IPlayerState playerState, IObjectTable objects,
                        ICondition condition, IChatGui chat, IPluginLog log, Action<string>? diag)
    {
        this.pluginInterface = pluginInterface;
        this.clientState = clientState;
        this.playerState = playerState;
        this.objects = objects;
        this.condition = condition;
        this.chat = chat;
        this.log = log;
        this.diag = diag;
        folder = pluginInterface.ConfigDirectory.FullName;
        namePath = Path.Combine(folder, SetupWatch.NameFile);
        showName = ReadNameSwitch();
        collectionForObject = pluginInterface.GetIpcSubscriber<int, (bool, bool, (Guid, string))>("Penumbra.GetCollectionForObject.V5");
        allModSettings = pluginInterface.GetIpcSubscriber<Guid, bool, bool, int, (int, Dictionary<string, (bool, int, Dictionary<string, List<string>>, bool, bool)>?)>("Penumbra.GetAllModSettings");
        penumbraOn = pluginInterface.GetIpcSubscriber<bool>("Penumbra.GetEnabledState");
        modList = pluginInterface.GetIpcSubscriber<Dictionary<string, string>>("Penumbra.GetModList");
        activeProfile = pluginInterface.GetIpcSubscriber<ushort, (int, Guid?)>("CustomizePlus.Profile.GetActiveProfileIdOnCharacter");
        profileById = pluginInterface.GetIpcSubscriber<Guid, (int, string?)>("CustomizePlus.Profile.GetByUniqueId");
        entry = dtrBar.Get(SetupWatch.BarTitle);
        entry.Shown = false;
        entry.OnClick = _ => Clicked();
    }

    public void Dispose() => entry.Remove();

    /// <summary>/helper setup: how the setup is. Saving and forgetting are the window's, which asks first.</summary>
    public IReadOnlyList<string> Command(string argument)
    {
        var command = SetupWatch.ParseCommand(argument);
        diag?.Invoke($"setup: command {command}");
        try
        {
            return command switch
            {
                SetupCommand.Show => Describe(),
                SetupCommand.InWindow => new[] { SetupWatch.InWindowLine },
                _ => new[] { SetupWatch.UsageLine },
            };
        }
        catch (Exception ex)
        {
            Fail(ex);
            return new[] { $"setup: that failed ({ex.Message}); see the Dalamud log." };
        }
    }

    public View Look() => new(character, verdict, lines, saved, savedError, template, profileName, showName);

    /// <summary>Reads the state a save would record and words the question; without a snapshot there is nothing to confirm.</summary>
    public Pending Prepare()
    {
        try
        {
            var now = DateTime.UtcNow;
            Follow(now);
            if (character == 0) return new Pending(0, now, null, SetupWatch.NotLoggedInLine, Array.Empty<string>());
            var reading = Read(settling: false, Loaded());
            if (reading.Transient) return new Pending(character, now, null, SetupWatch.NotReadyLine, Array.Empty<string>());
            if (reading.Problems.Count > 0 || reading.Known != SetupPart.All)
            {
                var why = reading.Problems.Count > 0 ? reading.Problems : new[] { "a part of it gave no answer" };
                diag?.Invoke("setup: nothing to save: " + string.Join(" | ", why));
                return new Pending(character, now, null, SetupWatch.NotSavedLine(why), Array.Empty<string>());
            }
            var (head, changes, anything) = SetupWatch.SaveQuestion(saved, reading.Snapshot);
            var shown = changes.ToList();
            if (anything && SetupWatch.SavedWithout(reading.Snapshot) is { } caution) shown.Add(caution);
            return new Pending(character, now, anything ? reading.Snapshot : null, head, shown);
        }
        catch (Exception ex)
        {
            Fail(ex);
            return new Pending(character, DateTime.UtcNow, null, $"setup: that failed ({ex.Message}); see the Dalamud log.", Array.Empty<string>());
        }
    }

    /// <summary>Writes the state the question showed as this character's setup.</summary>
    public IReadOnlyList<string> Confirm(Pending pending)
    {
        try
        {
            var now = DateTime.UtcNow;
            Follow(now);
            if (pending.Snapshot is not { } snapshot) return new[] { "setup not saved: there was nothing to save." };
            if (SetupWatch.Refusal(pending.Character, character, pending.AskedAt, now) is { } refusal)
            {
                diag?.Invoke("setup: not saved: " + refusal);
                return new[] { $"setup not saved: {refusal}." };
            }
            snapshot.SavedAt = DateTime.Now;
            var path = SavedPath(character);
            // whole or not at all: a half-written file would read as a broken setup at the next login
            var draft = path + ".tmp";
            File.WriteAllText(draft, SetupWatch.ToJson(snapshot));
            File.Move(draft, path, overwrite: true);
            saved = snapshot;
            savedError = null;
            diag?.Invoke("setup: saved: " + SetupWatch.Summary(snapshot));
            Show(SetupVerdict.Ok, Array.Empty<string>());
            var said = new List<string> { SetupWatch.SavedLine(snapshot) };
            if (SetupWatch.SavedWithout(snapshot) is { } caution) said.Add(caution);
            return Said(said);
        }
        catch (Exception ex)
        {
            Fail(ex);
            return Said(new[] { $"setup not saved ({ex.Message}); see the Dalamud log." });
        }
    }

    /// <summary>Deletes the saved setup of the character the question was asked about, while that one is still logged in.</summary>
    public IReadOnlyList<string> Forget(ulong askedFor, DateTime askedAt)
    {
        try
        {
            var now = DateTime.UtcNow;
            Follow(now);
            if (SetupWatch.Refusal(askedFor, character, askedAt, now) is { } refusal)
            {
                diag?.Invoke("setup: not forgotten: " + refusal);
                return new[] { $"setup not forgotten: {refusal}." };
            }
            var path = SavedPath(character);
            if (!File.Exists(path) && saved is null && savedError is null) return new[] { SetupWatch.NothingToForgetLine };
            File.Delete(path);
            saved = null;
            savedError = null;
            diag?.Invoke("setup: forgotten for this character");
            Show(SetupVerdict.Hidden, Array.Empty<string>());
            return Said(new[] { SetupWatch.ForgottenLine });
        }
        catch (Exception ex)
        {
            Fail(ex);
            return Said(new[] { $"setup not forgotten ({ex.Message}); see the Dalamud log." });
        }
    }

    /// <summary>Whether the bar names the Customize+ template in use; kept in a file, so every game window follows.</summary>
    public void SetShowName(bool on)
    {
        showName = on;
        try { File.WriteAllText(namePath, on ? "on" : "off"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log.Warning(ex, "setup: the name switch was not written"); }
        diag?.Invoke($"setup: template name in the bar {(on ? "on" : "off")}");
        Show(verdict, lines);
    }

    public void Tick(DateTime now)
    {
        if ((now - lastPoll).TotalSeconds < SetupWatch.PollSeconds) return;
        lastPoll = now;
        try
        {
            Poll(now);
            lastError = null;
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    private void Poll(DateTime now)
    {
        Follow(now);
        FollowNameSwitch(now);
        WriteStats(now);
        var loaded = Loaded();
        var settling = Settling(now, loaded);
        if (character == 0 || saved is null && savedError is null)
        {
            Show(SetupVerdict.Hidden, Array.Empty<string>());
            // nothing to compare, but the log still gets its one line on what can be read
            if (character != 0 && !readLogged && !settling) Read(settling, loaded);
            return;
        }
        if (savedError is not null)
        {
            Show(SetupVerdict.Unknown, new[] { savedError });
            return;
        }
        var reading = Read(settling, loaded);
        if (reading.Transient) return;
        var (newVerdict, newLines) = SetupWatch.Judge(saved, reading, settling);
        Show(newVerdict, newLines);
    }

    // a login, a logout or another character: the saved setup is per character
    private void Follow(DateTime now)
    {
        var id = clientState.IsLoggedIn ? playerState.ContentId : 0;
        if (id == character) return;
        character = id;
        settleFrom = now;
        saved = null;
        savedError = null;
        template = null;
        profileName = null;
        readLogged = false;
        // the entry on screen belongs to the character before
        Show(SetupVerdict.Hidden, Array.Empty<string>());
        if (id == 0) return;
        var path = SavedPath(id);
        if (!File.Exists(path))
        {
            diag?.Invoke("setup: no setup saved for this character");
            return;
        }
        try
        {
            var (snapshot, error) = SetupWatch.FromJson(File.ReadAllText(path));
            saved = snapshot;
            savedError = error is null ? null : SavedUnreadable(error);
        }
        // whatever went wrong, the entry has to say so: this character is not asked about again until the next login
        catch (Exception ex)
        {
            saved = null;
            savedError = SavedUnreadable(ex.Message);
        }
        diag?.Invoke(saved is not null ? $"setup: saved setup of {SetupWatch.When(saved.SavedAt)}: {SetupWatch.Summary(saved)}" : $"setup: {savedError}");
        // on screen from the login on; the first look that works replaces it
        if (saved is not null) Show(SetupVerdict.Checking, Array.Empty<string>());
    }

    // the other game window may have flipped it
    private void FollowNameSwitch(DateTime now)
    {
        if ((now - lastOptionRead).TotalSeconds < OptionSeconds) return;
        lastOptionRead = now;
        var on = ReadNameSwitch();
        if (on == showName) return;
        showName = on;
        Show(verdict, lines);
    }

    private bool ReadNameSwitch()
    {
        try
        {
            var exists = File.Exists(namePath);
            return SetupWatch.ReadNameSwitch(exists, exists ? File.ReadLines(namePath).FirstOrDefault() : null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return showName;
        }
    }

    private void WriteStats(DateTime now)
    {
        if (statsFrom == DateTime.MinValue) statsFrom = now;
        if ((now - statsFrom).TotalSeconds < SetupWatch.StatsSeconds) return;
        if (looks > 0) diag?.Invoke(SetupWatch.StatsTrace(looks, lookMs, penumbraMs, customizeMs, longestMs, longestAt));
        statsFrom = now;
        looks = 0;
        lookMs = penumbraMs = customizeMs = longestMs = 0;
    }

    // a reload of either plugin starts the wait again: unloaded, loaded and its own data read are seconds apart
    private bool Settling(DateTime now, HashSet<string> loaded)
    {
        var both = (loaded.Contains(Penumbra), loaded.Contains(CustomizePlus));
        if (both != lastLoaded)
        {
            lastLoaded = both;
            settleFrom = now;
        }
        return (now - settleFrom).TotalSeconds < SetupWatch.SettleSeconds;
    }

    private HashSet<string> Loaded() => pluginInterface.InstalledPlugins.Where(p => p.IsLoaded).Select(p => p.InternalName).ToHashSet();

    private static string SavedUnreadable(string why) => $"the saved setup could not be read ({why}); record it again: {SetupWatch.KeepHint}";

    private string SavedPath(ulong id) => Path.Combine(folder, SetupWatch.FileName(id));

    private SetupReading Read(bool settling, HashSet<string> loaded)
    {
        if (objects.LocalPlayer is null || condition[ConditionFlag.BetweenAreas] || condition[ConditionFlag.BetweenAreas51])
            return SetupReading.NotReady;
        var clock = Stopwatch.StartNew();
        var now = new SetupSnapshot();
        var known = SetupPart.None;
        var problems = new List<string>();
        string? templateNow = null, profileNow = null;

        if (!loaded.Contains(Penumbra)) known |= SetupPart.Penumbra | SetupPart.Mods;
        else
        {
            try
            {
                var (valid, _, collection) = collectionForObject.InvokeFunc(0);
                if (!valid) return SetupReading.NotReady;
                now.PenumbraLoaded = true;
                now.PenumbraOn = penumbraOn.InvokeFunc();
                now.CollectionId = collection.Item1.ToString();
                now.Collection = collection.Item2;
                known |= SetupPart.Penumbra;
                var (code, all) = allModSettings.InvokeFunc(collection.Item1, false, false, 0);
                if (code != 0 || all is null) problems.Add($"Penumbra did not list the mods of \"{now.Collection}\" (code {code})");
                else
                {
                    var namesRead = false;
                    foreach (var (directory, state) in all)
                        if (state.Item1) now.Mods[directory] = SetupWatch.Mod(ModName(directory, ref namesRead), state.Item2, state.Item3);
                    known |= SetupPart.Mods;
                }
            }
            // loaded but not answering: early in its start that is "not there yet", later it is a fault
            catch (Exception) when (settling)
            {
                now.PenumbraLoaded = false;
                now.Mods.Clear();
                known |= SetupPart.Penumbra | SetupPart.Mods;
            }
            catch (Exception ex) { problems.Add($"Penumbra could not be read ({ex.Message})"); }
        }

        var afterPenumbra = clock.Elapsed.TotalMilliseconds;
        if (!loaded.Contains(CustomizePlus))
        {
            known |= SetupPart.Customize | SetupPart.Settings;
            customize.Release();
        }
        else
        {
            try
            {
                var (code, id) = activeProfile.InvokeFunc(0);
                if (code == CustomizeInvalidCharacter) return SetupReading.NotReady;
                now.CustomizeLoaded = true;
                (bool On, bool RootEditing, bool HooksFailed, Guid? DefaultProfile)? own = null;
                try
                {
                    own = customize.Read(PluginControl.Instance(pluginInterface, CustomizePlus) ?? throw new InvalidOperationException("its plugin object is not there"));
                }
                // its calls still answer, so the profile is compared all the same
                catch (Exception ex) when (!settling)
                {
                    problems.Add($"Customize+'s switches could not be read ({Cause(ex)})");
                }
                if (own is { } switches)
                {
                    now.CustomizeOn = switches.On;
                    now.CustomizeHooksFailed = switches.HooksFailed;
                    now.RootEditing = switches.RootEditing;
                    known |= SetupPart.Settings;
                }
                Guid? active = code == 0 && id is { } named && named != Guid.Empty ? named : null;
                var none = active is null && code is 0 or CustomizeNoProfile;
                // a player without a profile of its own gets Customize+'s "Default profile", which its call does not report
                if (none && own is { DefaultProfile: { } fallback }) active = fallback;
                if (active is { } profile)
                {
                    var (profileCode, json) = profileById.InvokeFunc(profile);
                    if (profileCode != 0 || json is null) problems.Add($"Customize+ did not hand out the active profile (code {profileCode})");
                    else
                    {
                        now.Profile = profile.ToString();
                        now.Bones = SetupWatch.Bones(json);
                        known |= SetupPart.Customize;
                    }
                    // a profile that is not applied has no template in use: Customize+ off, or its hooks gone
                    if (own is { On: true, HooksFailed: false }) (profileNow, templateNow) = Names(profile);
                }
                // "none" stands only when the default profile could be asked about
                else if (none && own is not null) known |= SetupPart.Customize;
                else if (!none) problems.Add($"Customize+ did not name the active profile (code {code})");
            }
            catch (Exception) when (settling)
            {
                now.CustomizeLoaded = false;
                now.Profile = null;
                now.Bones.Clear();
                known |= SetupPart.Customize | SetupPart.Settings;
            }
            catch (Exception ex) { problems.Add($"Customize+ could not be read ({Cause(ex)})"); }
        }

        template = templateNow;
        profileName = profileNow;
        var reading = new SetupReading(now, known, problems);
        var took = clock.Elapsed.TotalMilliseconds;
        // the first look of a session pays for everything it touches being compiled; it is logged apart so the rest can be judged
        if (!looked)
        {
            looked = true;
            diag?.Invoke(SetupWatch.FirstLookTrace(took));
        }
        else
        {
            looks++;
            lookMs += took;
            penumbraMs += afterPenumbra;
            customizeMs += took - afterPenumbra;
            if (took > longestMs)
            {
                longestMs = took;
                longestAt = DateTime.Now;
            }
        }
        // once per character: what this build can see, for whoever reads the log after a plugin update
        if (!readLogged && !settling)
        {
            readLogged = true;
            diag?.Invoke(SetupWatch.ReadTrace(reading, took));
        }
        return reading;
    }

    // shown only, never compared: a name that cannot be read costs the name, not the verdict
    private (string? Profile, string? Template) Names(Guid profile)
    {
        try
        {
            var names = customize.Names(profile);
            namesError = null;
            return names;
        }
        catch (Exception ex)
        {
            var why = Cause(ex);
            if (namesError != why) diag?.Invoke($"setup: template name unreadable: {why}");
            namesError = why;
            return (null, null);
        }
    }

    private static string Cause(Exception ex) => (ex is TargetInvocationException { InnerException: { } inner } ? inner : ex).Message;

    // Penumbra keys its settings by mod folder; the name is what its window shows
    private string ModName(string directory, ref bool namesRead)
    {
        if (!modNames.ContainsKey(directory) && !namesRead)
        {
            namesRead = true;
            modNames = modList.InvokeFunc();
        }
        return modNames.TryGetValue(directory, out var name) && name.Length > 0 ? name : directory;
    }

    private void Show(SetupVerdict newVerdict, IReadOnlyList<string> newLines)
    {
        verdict = newVerdict;
        lines = newLines;
        if (newVerdict == SetupVerdict.Hidden)
        {
            if (entry.Shown) entry.Shown = false;
            shownText = shownTooltip = "";
        }
        else
        {
            var (text, colour) = SetupWatch.Bar(newVerdict, showName ? template : null);
            var tooltip = SetupWatch.Tooltip(newVerdict, newLines, saved?.SavedAt ?? default, template);
            if (text != shownText)
            {
                entry.Text = colour == 0 ? (SeString)text : new SeStringBuilder().AddUiForeground(text, colour).Build();
                shownText = text;
            }
            if (tooltip != shownTooltip)
            {
                entry.Tooltip = tooltip;
                shownTooltip = tooltip;
            }
            if (!entry.Shown) entry.Shown = true;
        }
        var trace = SetupWatch.VerdictTrace(newVerdict, newLines);
        if (trace == lastTrace) return;
        lastTrace = trace;
        diag?.Invoke(trace);
    }

    private IReadOnlyList<string> Describe()
    {
        var now = DateTime.UtcNow;
        Follow(now);
        if (character == 0) return new[] { SetupWatch.NotLoggedInLine };
        if (savedError is not null) return SetupWatch.Report(SetupVerdict.Unknown, new[] { savedError }, null);
        if (saved is null) return SetupWatch.Report(SetupVerdict.Hidden, Array.Empty<string>(), null);
        var loaded = Loaded();
        var settling = Settling(now, loaded);
        var reading = Read(settling, loaded);
        if (reading.Transient) return new[] { SetupWatch.NotReadyLine };
        var (newVerdict, newLines) = SetupWatch.Judge(saved, reading, settling);
        Show(newVerdict, newLines);
        return SetupWatch.Report(verdict, lines, saved);
    }

    private void Clicked()
    {
        diag?.Invoke("setup: entry clicked");
        if (OpenWindow is { } open) open();
        else foreach (var line in Command("")) chat.Print("XIV Helper: " + line);
    }

    // what the window did is said in chat too: the window may be closed before it is read
    private IReadOnlyList<string> Said(IReadOnlyList<string> said)
    {
        foreach (var line in said)
            chat.Print("XIV Helper: " + line);
        return said;
    }

    // a watch that broke must not read as "nothing changed"
    private void Fail(Exception ex)
    {
        if (lastError == ex.Message) return;
        lastError = ex.Message;
        log.Error(ex, "setup watch failed");
        diag?.Invoke($"setup: FAILED: {ex.GetType().Name}: {ex.Message}");
        if (saved is null && savedError is null) return;
        try { Show(SetupVerdict.Unknown, new[] { $"the setup watch failed ({ex.Message})" }); }
        catch (Exception inner) { log.Error(inner, "setup entry not updated"); }
    }

    /// <summary>Customize+'s own objects in this game window (names as of 2.2.1.3). It has no call for its two switches,
    /// for its "Default profile" or for the name of a template, and its settings file is shared by every game window
    /// and written late, so the file would say what another window last saved.</summary>
    private sealed class CustomizeObjects
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        private object? boundTo;
        private object? settings;
        private object? profiles;
        private object? hooks;
        private PropertyInfo? renderFailed;
        private PropertyInfo? movementFailed;
        private PropertyInfo? enabled;
        private PropertyInfo? editor;
        private PropertyInfo? rootEditing;
        private PropertyInfo? defaultProfile;
        private FieldInfo? profileList;

        /// <summary>"Enable Customize+", "Root editing", whether one of its two game hooks failed (it then applies nothing
        /// and says "Customize+ disabled" in its window), and the default profile's id while it exists and is switched on.</summary>
        public (bool On, bool RootEditing, bool HooksFailed, Guid? DefaultProfile) Read(object plugin)
        {
            if (!ReferenceEquals(plugin, boundTo)) Bind(plugin);
            var on = (bool)enabled!.GetValue(settings)!;
            var root = (bool)rootEditing!.GetValue(editor!.GetValue(settings) ?? throw Missing("EditorConfiguration is empty"))!;
            var failed = (bool)renderFailed!.GetValue(hooks)! || (bool)movementFailed!.GetValue(hooks)!;
            Guid? fallback = null;
            if (defaultProfile!.GetValue(profiles) is { } profile && Get<bool>(profile, "Enabled")) fallback = Get<Guid>(profile, "UniqueId");
            return (on, root, failed, fallback);
        }

        /// <summary>The name of a profile and of the templates it applies, as its window shows them. After <see cref="Read"/> only.</summary>
        public (string? Profile, string? Template) Names(Guid id)
        {
            if (boundTo is null) throw Missing("its objects are not bound");
            var list = profileList!.GetValue(profiles) as IEnumerable ?? throw Missing("ProfileManager.Profiles is not a list");
            foreach (var profile in list)
            {
                if (profile is null || Get<Guid>(profile, "UniqueId") != id) continue;
                var off = Property(profile.GetType(), "DisabledTemplates").GetValue(profile) as IEnumerable<Guid> ?? Array.Empty<Guid>();
                var templates = Property(profile.GetType(), "Templates").GetValue(profile) as IEnumerable ?? throw Missing("Profile.Templates is not a list");
                var names = new List<string>();
                foreach (var one in templates)
                    if (one is not null && !off.Contains(Get<Guid>(one, "UniqueId"))) names.Add(Get<string>(one, "Name"));
                return (Get<string>(profile, "Name"), SetupWatch.TemplateName(names));
            }
            return (null, null);
        }

        /// <summary>Lets go of an unloaded Customize+, which could not be freed while its objects are held here.</summary>
        public void Release() => boundTo = settings = profiles = hooks = null;

        private void Bind(object plugin)
        {
            boundTo = null;
            var container = Field(plugin.GetType(), "_services").GetValue(plugin) ?? throw Missing("its services are not up");
            var provider = Property(container.GetType(), "Provider").GetValue(container) as IServiceProvider ?? throw Missing("its service provider is not up");
            var assembly = plugin.GetType().Assembly;
            var settingsType = assembly.GetType("CustomizePlus.Configuration.Data.PluginConfiguration") ?? throw Missing("type PluginConfiguration");
            var profilesType = assembly.GetType("CustomizePlus.Profiles.ProfileManager") ?? throw Missing("type ProfileManager");
            var hooksType = assembly.GetType("CustomizePlus.Core.Services.HookingService") ?? throw Missing("type HookingService");
            settings = provider.GetService(settingsType) ?? throw Missing("PluginConfiguration is not in its container");
            profiles = provider.GetService(profilesType) ?? throw Missing("ProfileManager is not in its container");
            hooks = provider.GetService(hooksType) ?? throw Missing("HookingService is not in its container");
            renderFailed = Property(hooksType, "RenderHookFailed");
            movementFailed = Property(hooksType, "MovementHookFailed");
            enabled = Property(settingsType, "PluginEnabled");
            editor = Property(settingsType, "EditorConfiguration");
            rootEditing = Property(editor.PropertyType, "RootPositionEditingEnabled");
            defaultProfile = Property(profilesType, "DefaultProfile");
            profileList = Field(profilesType, "Profiles");
            if (new[] { enabled, rootEditing, renderFailed, movementFailed }.Any(p => p.PropertyType != typeof(bool))) throw Missing("its switches are no longer yes or no");
            boundTo = plugin;
        }

        private static T Get<T>(object owner, string name)
            => Property(owner.GetType(), name).GetValue(owner) is T value ? value : throw Missing($"{owner.GetType().Name}.{name} is not a {typeof(T).Name}");

        private static PropertyInfo Property(Type type, string name) => type.GetProperty(name, Any) ?? throw Missing($"{type.Name}.{name}");

        private static FieldInfo Field(Type type, string name) => type.GetField(name, Any) ?? throw Missing($"{type.Name}.{name}");

        private static InvalidOperationException Missing(string what) => new($"Customize+ changed inside: {what}");
    }
}
