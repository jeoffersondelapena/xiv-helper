using System.Collections;
using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Gui.Dtr;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
// Customize+'s IPCTemplateStatusTuple, as of 2.2.1.3 (IPC 6.2)
using TemplateRow = (System.Guid Id, string Name, System.Collections.Generic.List<(string Name, System.Numerics.Vector3 Translation, System.Numerics.Vector3 Rotation, System.Numerics.Vector3 Scale, bool PropagateTranslation, bool PropagateRotation, bool PropagateScale, System.Numerics.Vector3 ChildScale, bool ChildScaleIndependent)> Bones, bool On);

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

    /// <summary>What the window shows of the leg gear rule. <paramref name="Rows"/> are the templates of the profile in use.</summary>
    public sealed record LegsView(ulong Character, LegRule? Rule, string? RuleError, int? Legs, string LegsLabel, string? Profile,
                                  IReadOnlyList<SetupTemplate> Rows, string? TemplateName, string? ListedName, LegState State, string? Unfit, string? Fault, bool Watched);

    /// <summary>The state a press on Save would record, read when the question is asked, so that what is confirmed is what is written.</summary>
    public sealed record Pending(ulong Character, DateTime AskedAt, SetupSnapshot? Snapshot, string Head, IReadOnlyList<string> Lines);

    public enum Ending
    {
        Done,
        NothingToDo,
        Failed,
    }

    /// <summary>What a save or a forget came to, for the window, and what else there is to say.</summary>
    public sealed record Outcome(Ending Ending, string Head, IReadOnlyList<string> Lines);

    private readonly IDalamudPluginInterface pluginInterface;
    private readonly IClientState clientState;
    private readonly IPlayerState playerState;
    private readonly IObjectTable objects;
    private readonly ICondition condition;
    private readonly IDataManager data;
    private readonly IChatGui chat;
    private readonly IPluginLog log;
    private readonly Action<string>? diag;
    private readonly string folder;
    private readonly string namePath;
    private readonly IDtrBarEntry entry;
    private readonly Dictionary<int, string> legLabels = new();
    private readonly Dictionary<int, DateTime> legLabelRetry = new();
    private readonly CustomizeObjects customize = new();
    // call names and shapes as of Penumbra 1.7.2.1 and Customize+ 2.2.1.3
    private readonly ICallGateSubscriber<int, (bool, bool, (Guid, string))> collectionForObject;
    private readonly ICallGateSubscriber<Guid, bool, bool, int, (int, Dictionary<string, (bool, int, Dictionary<string, List<string>>, bool, bool)>?)> allModSettings;
    private readonly ICallGateSubscriber<bool> penumbraOn;
    private readonly ICallGateSubscriber<Dictionary<string, string>> modList;
    private readonly ICallGateSubscriber<ushort, (int, Guid?)> activeProfile;
    private readonly ICallGateSubscriber<Guid, (int, string?)> profileById;
    private readonly ICallGateSubscriber<Guid, (int, List<TemplateRow>?)> templatesOf;
    private readonly ICallGateSubscriber<Guid, Guid, int> tickTemplate;
    private readonly ICallGateSubscriber<Guid, Guid, int> untickTemplate;

    private Dictionary<string, string> modNames = new();
    private ulong character;
    // the leg gear rule of the character logged in, switched on or off
    private LegRule? rule;
    private string? ruleError;
    private Guid ruleProfile;
    private Guid ruleTemplate;
    private Guid? ruleListed;
    // the last look found the rule's profile in use with its templates in it; no row is touched before that is known
    private bool ruleFits;
    private string? ruleUnfit;
    private DateTime ruleFileTime;
    private DateTime lastRuleCheck = DateTime.MinValue;
    private int? legsSwitchedFor;
    private bool? switchedFor;
    private string? switchError;
    private string? lastSwitchTrace;
    // templates a change of the rule let go of, still to be unticked
    private readonly List<Guid> ruleDropped = new();
    private string? lastLetGoTrace;
    private string? ruleFault;
    private string? ruleTemplateName;
    private string? ruleListedName;
    private string? rowsError;
    private Guid? rowsProfile;
    private IReadOnlyList<SetupTemplate> rows = Array.Empty<SetupTemplate>();
    private DateTime rowsReadAt = DateTime.MinValue;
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
    private readonly SetupWatch.BarShown shownBar = new();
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
                        ICondition condition, IDataManager data, IChatGui chat, IPluginLog log, Action<string>? diag)
    {
        this.data = data;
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
        templatesOf = pluginInterface.GetIpcSubscriber<Guid, (int, List<TemplateRow>?)>("CustomizePlus.Profile.GetTemplates");
        tickTemplate = pluginInterface.GetIpcSubscriber<Guid, Guid, int>("CustomizePlus.Profile.EnableTemplateByUniqueId");
        untickTemplate = pluginInterface.GetIpcSubscriber<Guid, Guid, int>("CustomizePlus.Profile.DisableTemplateByUniqueId");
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
    public Outcome Confirm(Pending pending)
    {
        try
        {
            var now = DateTime.UtcNow;
            Follow(now);
            if (pending.Snapshot is not { } snapshot) return new Outcome(Ending.NothingToDo, "setup not saved: there was nothing to save.", Array.Empty<string>());
            if (SetupWatch.Refusal(pending.Character, character, pending.AskedAt, now) is { } refusal)
            {
                diag?.Invoke("setup: not saved: " + refusal);
                return Undone($"setup not saved: {refusal}.");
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
            var cautions = SetupWatch.SavedWithout(snapshot) is { } caution ? new[] { caution } : Array.Empty<string>();
            Said(cautions.Prepend(SetupWatch.SavedLine(snapshot)));
            return new Outcome(Ending.Done, SetupWatch.SavedHead, cautions);
        }
        catch (Exception ex)
        {
            Fail(ex);
            return Undone(Said($"setup not saved ({ex.Message}); see the Dalamud log."));
        }
    }

    /// <summary>Deletes the saved setup of the character the question was asked about, while that one is still logged in.</summary>
    public Outcome Forget(ulong askedFor, DateTime askedAt)
    {
        try
        {
            var now = DateTime.UtcNow;
            Follow(now);
            if (SetupWatch.Refusal(askedFor, character, askedAt, now) is { } refusal)
            {
                diag?.Invoke("setup: not forgotten: " + refusal);
                return Undone($"setup not forgotten: {refusal}.");
            }
            var path = SavedPath(character);
            if (!File.Exists(path) && saved is null && savedError is null) return new Outcome(Ending.NothingToDo, SetupWatch.NothingToForgetLine, Array.Empty<string>());
            File.Delete(path);
            saved = null;
            savedError = null;
            diag?.Invoke("setup: forgotten for this character");
            Show(SetupVerdict.Hidden, Array.Empty<string>());
            return new Outcome(Ending.Done, Said(SetupWatch.ForgottenLine), Array.Empty<string>());
        }
        catch (Exception ex)
        {
            Fail(ex);
            return Undone(Said($"setup not forgotten ({ex.Message}); see the Dalamud log."));
        }
    }

    /// <summary>The plugin's switch over all its info bar entries; set by the plugin, on while it is not.</summary>
    public Func<bool>? BarOn { get; set; }

    /// <summary>Called when that switch may have changed: the entry goes or comes back at once.</summary>
    public void BarSwitched()
    {
        var was = entry.Shown;
        Show(verdict, lines);
        if (entry.Shown != was) diag?.Invoke($"setup: info bar entry {(entry.Shown ? "shown" : "hidden")} by the switch over all entries");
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
        FollowLegs();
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
        FollowRuleFile(now);
        WriteStats(now);
        var loaded = Loaded();
        var settling = Settling(now, loaded);
        if (character == 0 || saved is null && savedError is null)
        {
            Show(SetupVerdict.Hidden, Array.Empty<string>());
            // nothing to compare, but a rule is kept all the same, and the log gets its one line on what can be read
            if (character != 0 && (rule is { On: true } || !readLogged && !settling)) Read(settling, loaded);
            return;
        }
        if (savedError is not null)
        {
            Show(SetupVerdict.Unknown, new[] { savedError });
            // the rule is kept all the same: it does not depend on a saved setup
            if (rule is { On: true }) Read(settling, loaded);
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
        Keep(null, Array.Empty<SetupTemplate>());
        rowsReadAt = DateTime.MinValue;
        LoadRule(id);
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
        diag?.Invoke(saved is not null ? $"setup: saved setup of {Moment.Logged(saved.SavedAt)}: {SetupWatch.Summary(saved)}" : $"setup: {savedError}");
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
        // until this look is through, nothing is known to fit: a look that ends early must not leave an old yes standing
        ruleFits = false;
        ruleUnfit = "the character is not there to look at";
        ruleFault = null;
        // with a rule on, only a look keeps the rows the window offers: none are left over from a profile that may be gone
        if (rule is { On: true }) Keep(null, Array.Empty<SetupTemplate>());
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
        string? fault = null;
        var fits = false;
        string? unfit = null;
        var unfitSaid = false;
        // a rule that is not running must not pass for one that is
        if (ruleError is not null) problems.Add(ruleError);
        if (!loaded.Contains(CustomizePlus))
        {
            known |= SetupPart.Customize | SetupPart.Settings;
            customize.Release();
            unfit = "Customize+ is not loaded";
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
                // the default profile is put on every player without one of their own, however this character came by it
                var shared = active is { } inUse && own is { DefaultProfile: { } everyones } && everyones == inUse;
                if (active is null) unfit = "no Customize+ profile is on for this character";
                if (active is { } profile)
                {
                    string? label = null;
                    if (rule is { On: true } live)
                    {
                        // kept even when it cannot be carried out: a line below says why, and "gone" would be wrong
                        now.Rule = LegRules.Copy(live);
                        var (rowsCode, list) = templatesOf.InvokeFunc(profile);
                        if (rowsCode != 0 || list is null) unfit = $"Customize+ did not list the templates of the active profile (code {rowsCode})";
                        else
                        {
                            var read = Rows(list);
                            // the default profile's rows are not offered to a rule
                            if (shared) Keep(null, Array.Empty<SetupTemplate>());
                            else Keep(profile, read);
                            if (shared) unfit = LegRules.DefaultProfile;
                            else if (profile != ruleProfile) unfit = LegRules.OtherProfile;
                            else if (LegRules.Ticks(live, false).Keys.Any(id => read.All(r => r.Id != id))) unfit = LegRules.TemplateGone;
                            else
                            {
                                fits = true;
                                (read, fault) = Enforce(read, live, profile);
                                now.Bones = SetupWatch.Bones(read, LegRules.Ticks(live, false));
                                now.BonesListed = SetupWatch.Bones(read, LegRules.Ticks(live, true));
                                now.Profile = profile.ToString();
                                known |= SetupPart.Customize;
                                label = SetupWatch.Label(read);
                            }
                        }
                    }
                    if (now.BonesListed is null)
                    {
                        var (profileCode, json) = profileById.InvokeFunc(profile);
                        if (profileCode != 0 || json is null) problems.Add($"Customize+ did not hand out the active profile (code {profileCode})");
                        else
                        {
                            now.Profile = profile.ToString();
                            now.Bones = SetupWatch.Bones(json);
                            known |= SetupPart.Customize;
                        }
                    }
                    // a profile that is not applied has no template in use: Customize+ off, or its hooks gone
                    if (own is { On: true, HooksFailed: false })
                    {
                        (profileNow, templateNow) = Names(profile);
                        if (label is not null) templateNow = label;
                    }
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
                now.BonesListed = null;
                now.Rule = null;
                fault = null;
                fits = false;
                unfit = "Customize+ is still starting";
                known |= SetupPart.Customize | SetupPart.Settings;
            }
            catch (Exception ex)
            {
                problems.Add($"Customize+ could not be read ({Cause(ex)})");
                fits = false;
                unfit = "Customize+ could not be read";
                unfitSaid = true;
            }
        }
        // a rule that is on and not carried out is said, whatever stopped it. Right after a login Customize+ may still be
        // putting the profile together: that is waited out, but not passed as fine
        if (rule is { On: true } && !fits && unfit is not null && !unfitSaid)
        {
            if (settling) fault ??= LegRules.NotCarriedOut(unfit);
            else problems.Add(LegRules.NotCarriedOut(unfit));
        }

        template = templateNow;
        profileName = profileNow;
        ruleFault = fault;
        ruleFits = fits;
        ruleUnfit = fits ? null : unfit;
        var reading = new SetupReading(now, known, problems) { RuleFault = fault };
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

    /// <summary>The window's view of the leg gear rule; the templates to pick from are read at most once a second.</summary>
    public LegsView LookLegs()
    {
        var now = DateTime.UtcNow;
        try
        {
            Follow(now);
            if (character == 0) return new LegsView(0, null, null, null, "", null, Array.Empty<SetupTemplate>(), null, null, LegState.NoRule, null, null, false);
            var legs = DrawnLegs();
            // with a rule on, the looks keep the rows; without one nothing else reads them
            if (rule is not { On: true } && (now - rowsReadAt).TotalSeconds >= 1) ReadRows(now);
            string? Named(string id, string? last) => id.Length == 0 ? null : rows.FirstOrDefault(r => r.Id == id)?.Name ?? last ?? "a template that is not in the profile in use";
            return new LegsView(character, rule, ruleError, legs, legs is { } model ? LegLabel(model) : "none that can be read", rowsProfile?.ToString(), rows,
                                rule is null ? null : Named(rule.Template, ruleTemplateName), rule is null ? null : Named(rule.Listed, ruleListedName),
                                LegRules.State(rule, legs, ruleFits), ruleUnfit, rule is { On: true } ? ruleFault : null, saved is not null || savedError is not null);
        }
        catch (Exception ex)
        {
            Fail(ex);
            return new LegsView(character, rule, $"the rule could not be shown ({ex.Message})", null, "none that can be read", null, Array.Empty<SetupTemplate>(), null, null,
                                LegState.NoRule, null, null, saved is not null || savedError is not null);
        }
    }

    /// <summary>Writes this character's rule, or deletes it with null, and carries it out from the next frame on.
    /// <paramref name="nameSets"/>: the sets are to be named after this rule's own templates from now on.</summary>
    public void SetRule(LegRule? next, bool nameSets = false)
    {
        try
        {
            Follow(DateTime.UtcNow);
            if (character == 0) return;
            if (next is not null) next = LegRules.Remembering(rule, next, rows, nameSets);
            var (before, waiting) = (rule, ruleDropped.ConvertAll(id => id.ToString()));
            var path = RulePath(character);
            if (next is null) File.Delete(path);
            else
            {
                if (LegRules.Fault(next) is { } broken) throw new InvalidOperationException($"the rule cannot be used: {broken}");
                var draft = path + ".tmp";
                File.WriteAllText(draft, LegRules.ToJson(next));
                File.Move(draft, path, overwrite: true);
            }
            diag?.Invoke(next is null ? "legs: rule removed in the window" : "legs: rule set in the window; " + LegRules.LoadedTrace(next));
            LoadRule(character);
            ruleDropped.AddRange(LegRules.ToLetGo(waiting, before, rule).Select(Guid.Parse));
            // looked at again at once, so the bar follows the click
            lastPoll = DateTime.MinValue;
        }
        catch (Exception ex)
        {
            Fail(ex);
            chat.Print($"XIV Helper: the leg gear rule was not changed ({ex.Message}); see the Dalamud log.");
        }
    }

    /// <summary>A leg model with the gear that uses it, for the window.</summary>
    public string LegLabel(int model)
    {
        if (legLabels.TryGetValue(model, out var known)) return known;
        if (legLabelRetry.TryGetValue(model, out var retry) && DateTime.UtcNow < retry) return LegRules.ModelLabel(model);
        string? first = null;
        var count = 0;
        try
        {
            foreach (var item in data.GetExcelSheet<Lumina.Excel.Sheets.Item>())
            {
                if ((int)(item.ModelMain & 0xFFFF) != model || item.EquipSlotCategory.ValueNullable is not { Legs: > 0 }) continue;
                var name = item.Name.ExtractText();
                if (name.Length == 0) continue;
                first ??= name;
                count++;
            }
        }
        catch (Exception ex)
        {
            // the number alone says which gear is meant; asked again in a minute, not at every frame the window is drawn
            log.Warning(ex, "legs: the gear of a leg model could not be looked up");
            legLabelRetry[model] = DateTime.UtcNow.AddMinutes(1);
            return LegRules.ModelLabel(model);
        }
        return legLabels[model] = LegRules.ModelLabel(model, first, Math.Max(0, count - 1));
    }

    private string RulePath(ulong id) => Path.Combine(folder, LegRules.FileName(id));

    private void LoadRule(ulong id)
    {
        rule = null;
        ruleError = null;
        ruleFault = null;
        ruleTemplateName = ruleListedName = null;
        ruleListed = null;
        ruleFits = false;
        ruleFileTime = default;
        ruleUnfit = null;
        legsSwitchedFor = null;
        switchedFor = null;
        switchError = null;
        ruleDropped.Clear();
        lastLetGoTrace = null;
        if (id == 0) return;
        var path = RulePath(id);
        try
        {
            if (!File.Exists(path)) return;
            ruleFileTime = File.GetLastWriteTimeUtc(path);
            var (read, error) = LegRules.FromJson(File.ReadAllText(path));
            if (read is null) ruleError = LegRules.Unreadable(error ?? "no reason given");
            else
            {
                rule = read;
                ruleProfile = Guid.Parse(read.Profile);
                ruleTemplate = Guid.Parse(read.Template);
                ruleListed = read.Listed.Length > 0 ? Guid.Parse(read.Listed) : null;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ruleError = LegRules.Unreadable(ex.Message);
        }
        diag?.Invoke(rule is not null ? LegRules.LoadedTrace(rule) : $"legs: {ruleError}");
    }

    // the file can change under a running game: written by hand, or put back from a backup
    private void FollowRuleFile(DateTime now)
    {
        if (character == 0 || (now - lastRuleCheck).TotalSeconds < OptionSeconds) return;
        lastRuleCheck = now;
        DateTime onDisk;
        try
        {
            var path = RulePath(character);
            onDisk = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : default;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }
        if (onDisk == ruleFileTime) return;
        diag?.Invoke("legs: the rule file changed on disk");
        LoadRule(character);
    }

    /// <summary>The model of the leg gear drawn on the player right now, whatever put it there: the item worn, a glamour
    /// or another plugin. Null while no human body is drawn.</summary>
    private unsafe int? DrawnLegs()
    {
        var player = objects.LocalPlayer;
        if (player is null) return null;
        var draw = ((GameObject*)player.Address)->DrawObject;
        if (draw == null || draw->Object.GetObjectType() != FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType.CharacterBase) return null;
        var body = (CharacterBase*)draw;
        return body->GetModelType() == CharacterBase.ModelType.Human ? ((Human*)body)->Legs.Id : null;
    }

    // every frame: under new leg gear the wrong body would show for as long as this waited
    private void FollowLegs()
    {
        if (rule is not { On: true } || !ruleFits) return;
        try
        {
            if (!clientState.IsLoggedIn || playerState.ContentId != character) return;
            if (DrawnLegs() is { } legs && legs != legsSwitchedFor) Switch(legs, "leg gear changed");
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    /// <summary>Sets the rule's rows for the leg gear drawn. Customize+ does nothing for a row that is that way already.</summary>
    private void Switch(int legs, string why)
    {
        if (rule is not { } live) return;
        var listed = LegRules.IsListed(live, legs);
        // noted first: a call that fails is tried again by the next look, not by every frame
        var again = legs != legsSwitchedFor;
        legsSwitchedFor = legs;
        if (again && switchError is null && LegRules.Settled(live, switchedFor, listed))
        {
            switchedFor = listed;
            return;
        }
        var code = 0;
        try
        {
            // the row to tick comes first, so that between the two calls a body is on, never none
            var (tick, untick) = LegRules.Calls(live, listed);
            if (tick is not null) code = tickTemplate.InvokeFunc(ruleProfile, Guid.Parse(tick));
            if (code == 0 && untick is not null) code = untickTemplate.InvokeFunc(ruleProfile, Guid.Parse(untick));
            switchError = code == 0 ? null : $"Customize+ answered code {code}";
            switchedFor = code == 0 ? listed : null;
        }
        catch (Exception ex)
        {
            code = -1;
            switchError = Cause(ex);
            switchedFor = null;
        }
        var trace = LegRules.SwitchTrace(legs, listed, switchError is null ? why : $"{why}; {switchError}", code);
        if (trace == lastSwitchTrace) return;
        lastSwitchTrace = trace;
        diag?.Invoke(trace);
    }

    /// <summary>Carries the rule out at a look as well, not only when the leg gear changes: a row ticked by hand, or a
    /// switch that failed, is put right here. Returns the rows as they are afterwards and what is still wrong.</summary>
    private (IReadOnlyList<SetupTemplate> Rows, string? Fault) Enforce(IReadOnlyList<SetupTemplate> read, LegRule live, Guid profile)
    {
        ruleTemplateName = read.FirstOrDefault(r => r.Id == live.Template)?.Name ?? ruleTemplateName;
        ruleListedName = live.Listed.Length == 0 ? null : read.FirstOrDefault(r => r.Id == live.Listed)?.Name ?? ruleListedName;
        static List<(string Name, bool On)> Off(IReadOnlyList<SetupTemplate> seen, Dictionary<string, bool> ticks)
            => ticks.Select(want => (Row: seen.FirstOrDefault(r => r.Id == want.Key), want.Value)).Where(pair => pair.Row is null || pair.Row.On != pair.Value)
                .Select(pair => (pair.Row?.Name ?? "a template that is gone", pair.Row?.On ?? false)).ToList();
        if (DrawnLegs() is not { } model)
        {
            // nothing says which body is due, but the rows must still be one of the two
            if (Off(read, LegRules.Ticks(live, false)).Count == 0 || Off(read, LegRules.Ticks(live, true)).Count == 0) return (read, null);
            return (read, LegRules.Neither(LegRules.Ticks(live, false).Keys.Select(id => read.First(r => r.Id == id)).Select(r => (r.Name, r.On))));
        }
        var listed = LegRules.IsListed(live, model);
        var wanted = LegRules.Ticks(live, listed);
        List<(string Name, bool On)> Wrong(IReadOnlyList<SetupTemplate> seen) => Off(seen, wanted);
        if (Wrong(read).Count == 0)
        {
            switchedFor = listed;
            switchError = null;
            return LetGo(read, profile);
        }
        switchedFor = null;
        Switch(model, "a row was not as the rule wants it");
        (read, _) = Reread(read, profile);
        var wrong = Wrong(read);
        return wrong.Count == 0 ? LetGo(read, profile) : (read, LegRules.NotApplied(wrong, model, switchError));
    }

    private (IReadOnlyList<SetupTemplate> Rows, bool Fresh) Reread(IReadOnlyList<SetupTemplate> read, Guid profile)
    {
        var (code, list) = templatesOf.InvokeFunc(profile);
        if (code != 0 || list is null) return (read, false);
        var fresh = Rows(list);
        Keep(profile, fresh);
        return (fresh, true);
    }

    // called once the rule's own rows are right, so a body is on throughout
    private (IReadOnlyList<SetupTemplate> Rows, string? Fault) LetGo(IReadOnlyList<SetupTemplate> read, Guid profile)
    {
        static bool Ticked(IReadOnlyList<SetupTemplate> seen, Guid id) => seen.Any(r => r.On && r.Id == id.ToString());
        // gone from the profile, or unticked by hand since
        ruleDropped.RemoveAll(id => !Ticked(read, id));
        if (ruleDropped.Count == 0) return (read, null);
        var answers = new Dictionary<Guid, (int Code, string? Why)>();
        foreach (var id in ruleDropped)
        {
            try
            {
                var code = untickTemplate.InvokeFunc(profile, id);
                answers[id] = (code, code == 0 ? null : $"Customize+ answered code {code}");
            }
            catch (Exception ex)
            {
                answers[id] = (-1, Cause(ex));
            }
        }
        var names = ruleDropped.ToDictionary(id => id, id => read.First(r => r.Id == id.ToString()).Name);
        (read, var fresh) = Reread(read, profile);
        var stuck = new List<(string Name, string Why)>();
        var traces = new List<string>();
        foreach (var id in ruleDropped.ToList())
        {
            var (code, why) = answers[id];
            // judged by the rows read back; without them by the answer, and the row stays pending for the next look
            if (fresh) why = Ticked(read, id) ? why ?? "Customize+ still lists it as ticked" : null;
            if (fresh && why is null) ruleDropped.Remove(id);
            if (why is not null) stuck.Add((names[id], why));
            traces.Add(LegRules.LetGoTrace(id.ToString(), why, code));
        }
        var trace = string.Join(" | ", traces);
        if (trace != lastLetGoTrace)
        {
            lastLetGoTrace = trace;
            foreach (var line in traces) diag?.Invoke(line);
        }
        return (read, stuck.Count == 0 ? null : LegRules.NotLetGo(stuck));
    }

    private void Keep(Guid? profile, IReadOnlyList<SetupTemplate> read)
    {
        rowsProfile = profile;
        rows = read;
        rowsReadAt = DateTime.UtcNow;
    }

    // for the window while no rule is on: the templates there are to pick from
    private void ReadRows(DateTime now)
    {
        rowsReadAt = now;
        try
        {
            if (!Loaded().Contains(CustomizePlus) || objects.LocalPlayer is null)
            {
                Keep(null, Array.Empty<SetupTemplate>());
                return;
            }
            // no rule is carried out on the default profile, so its rows are not offered; it is told apart when Customize+'s inside can be read
            var (code, id) = activeProfile.InvokeFunc(0);
            Guid? everyones = null;
            try
            {
                if (PluginControl.Instance(pluginInterface, CustomizePlus) is { } plugin) everyones = customize.Read(plugin).DefaultProfile;
            }
            catch (Exception)
            {
                everyones = null;
            }
            if (code != 0 || id is not { } profile || profile == Guid.Empty || profile == everyones)
            {
                Keep(null, Array.Empty<SetupTemplate>());
                return;
            }
            var (rowsCode, list) = templatesOf.InvokeFunc(profile);
            if (rowsCode == 0 && list is not null) Keep(profile, Rows(list));
            else Keep(null, Array.Empty<SetupTemplate>());
            rowsError = null;
        }
        // nothing to pick from is all this costs
        catch (Exception ex)
        {
            Keep(null, Array.Empty<SetupTemplate>());
            var why = Cause(ex);
            if (rowsError != why) diag?.Invoke($"legs: templates unreadable: {why}");
            rowsError = why;
        }
    }

    private static IReadOnlyList<SetupTemplate> Rows(List<TemplateRow> list)
    {
        static double[] Triple(Vector3 v) => new double[] { v.X, v.Y, v.Z };
        return list.Select(t => new SetupTemplate(t.Id.ToString(), t.Name ?? "", t.On,
            (t.Bones ?? new()).Select(b => new SetupBone(b.Name, Triple(b.Translation), Triple(b.Rotation), Triple(b.Scale), Triple(b.ChildScale),
                b.PropagateTranslation, b.PropagateRotation, b.PropagateScale, b.ChildScaleIndependent)).ToList())).ToList();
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
        if (!SetupWatch.OnBar(newVerdict, BarOn?.Invoke() ?? true))
        {
            if (entry.Shown) entry.Shown = false;
            shownBar.Clear();
            shownTooltip = "";
        }
        else
        {
            var tooltip = SetupWatch.Tooltip(newVerdict, newLines, saved?.SavedAt ?? default, template);
            if (shownBar.Due(newVerdict, showName ? template : null) is { } bar)
            {
                entry.Text = bar.Colour == 0 ? (SeString)bar.Text : new SeStringBuilder().AddUiForeground(bar.Text, bar.Colour).Build();
                shownBar.Wrote(bar);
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
    private static Outcome Undone(string why) => new(Ending.Failed, why, Array.Empty<string>());

    private void Said(IEnumerable<string> said)
    {
        foreach (var line in said)
            chat.Print("XIV Helper: " + line);
    }

    private string Said(string line)
    {
        chat.Print("XIV Helper: " + line);
        return line;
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
