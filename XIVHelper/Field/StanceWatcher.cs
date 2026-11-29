using System.Reflection;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace XIVHelper.Field;

/// <summary>Game, RSR and file side of <see cref="StanceMachine"/>. Frame thread only.</summary>
internal sealed class StanceWatcher : IStancePort, IDisposable
{
    private const string Source = "StanceWatch";
    // names as of RSR 7.5.8.14; a miss reads as Unknown and the machine says so
    private const string RsrActionsType = "RotationSolver.Updaters.RotationUpdater";
    private const string RsrActionsProperty = "CurrentRotationActions";
    private const string RsrActionInterface = "IBaseAction";
    private const double BindSeconds = 5;

    private readonly IClientState clientState;
    private readonly IObjectTable objects;
    private readonly ICommandManager commands;
    private readonly ICondition condition;
    private readonly IDataManager data;
    private readonly IChatGui chat;
    private readonly IPluginLog log;
    private readonly Action<string>? diag;
    private readonly Action<string, string?> attention;
    private readonly Func<uint> zoneUse;
    private readonly string folder;
    private readonly string togglePath;
    private readonly StanceMachine machine;
    private readonly HashSet<uint> newTankJobs = new();
    private readonly Dictionary<Type, (PropertyInfo? Id, PropertyInfo? Enabled, PropertyInfo? Queued)> members = new();
    private static readonly IReadOnlyList<StanceWatch.Seen> NoTanks = Array.Empty<StanceWatch.Seen>();
    private PropertyInfo? rsrActions;
    private object? boundFor;
    private DateTime lastBind = DateTime.MinValue;
    private string? lastError;
    private DateTime lastPoll = DateTime.MinValue;
    private DateTime lastToggleRead = DateTime.MinValue;

    public StanceWatcher(IDalamudPluginInterface pluginInterface, IClientState clientState, IObjectTable objects, ICommandManager commands, ICondition condition,
                         IDataManager data, IChatGui chat, IPluginLog log, Action<string>? diag, Action<string, string?> attention, Func<uint> zoneUse)
    {
        this.clientState = clientState;
        this.objects = objects;
        this.commands = commands;
        this.condition = condition;
        this.data = data;
        this.chat = chat;
        this.log = log;
        this.diag = diag;
        this.attention = attention;
        this.zoneUse = zoneUse;
        folder = pluginInterface.ConfigDirectory.FullName;
        togglePath = Path.Combine(folder, "stance.txt");
        machine = new StanceMachine(this, new StanceWatch.Marker(Environment.ProcessId, OwnStart()), ReadToggle(), () => DateTime.Now);
        diag?.Invoke($"stance: watch {(machine.Enabled ? "on" : "off")}");
    }

    /// <summary>/helper stance [on|off]: shows or sets the switch; the setting survives reloads.</summary>
    public string Command(string argument)
    {
        var arg = argument.Trim().ToLowerInvariant();
        if (arg is "on" or "off")
        {
            machine.Enabled = arg == "on";
            WriteToggle();
            diag?.Invoke($"stance: switched {arg}");
        }
        return StanceWatch.ToggleLine(machine.Enabled, machine.Holding);
    }

    public void Tick(DateTime now)
    {
        if ((now - lastPoll).TotalSeconds < StanceWatch.PollSeconds) return;
        lastPoll = now;
        FollowToggle(now);
        StanceFacts facts;
        try
        {
            facts = Facts();
        }
        catch (Exception ex)
        {
            // a failed look must not stop the rest: an RSR load and a release still have to be handled
            Report(now, ex);
            facts = StanceFacts.Unknown(clientState.IsLoggedIn, clientState.TerritoryType);
        }
        try
        {
            machine.Tick(now, facts);
            if (!facts.Blind) lastError = null;
        }
        catch (Exception ex)
        {
            Report(now, ex);
        }
    }

    public void Dispose() => machine.Unload(DateTime.UtcNow, clientState.TerritoryType);

    private void Report(DateTime now, Exception ex)
    {
        if (lastError == ex.Message) return;
        lastError = ex.Message;
        log.Error(ex, "stance watch failed");
        diag?.Invoke($"stance: FAILED: {ex.GetType().Name}: {ex.Message}");
        machine.Fail(now, clientState.TerritoryType, ex.Message);
    }

    // both game windows share stance.txt: a switch thrown in one reaches the other here
    private void FollowToggle(DateTime now)
    {
        if ((now - lastToggleRead).TotalSeconds < StanceWatch.RetrySeconds) return;
        lastToggleRead = now;
        var on = ReadToggle();
        if (on == machine.Enabled) return;
        machine.Enabled = on;
        diag?.Invoke($"stance: switch file says {(on ? "on" : "off")}");
    }

    private StanceFacts Facts()
    {
        var me = clientState.IsLoggedIn ? objects.LocalPlayer : null;
        if (me is null)
            return new StanceFacts(clientState.IsLoggedIn, false, false, false, 0, 0, 0, clientState.TerritoryType, NoTanks);
        var role = Role(me);
        var job = me.ClassJob.RowId;
        var use = zoneUse();
        var pvp = clientState.IsPvP;
        // an area change inside a duty empties the object table while the player stays
        var between = condition[ConditionFlag.BetweenAreas] || condition[ConditionFlag.BetweenAreas51];
        if (role == StanceWatch.TankRole && StanceWatch.StanceAction(job) == null && newTankJobs.Add(job))
            diag?.Invoke(StanceWatch.NewTankJobTrace(job));
        var tanks = !between && StanceWatch.InScope(machine.Enabled, pvp, use, role) ? Others(me) : NoTanks;
        return new StanceFacts(true, true, between, pvp, use, role, job, clientState.TerritoryType, tanks);
    }

    // alliance raid: every player in the zone is in the alliance
    private List<StanceWatch.Seen> Others(IPlayerCharacter me)
    {
        var seen = new List<StanceWatch.Seen>();
        foreach (var o in objects)
        {
            if (o is not IPlayerCharacter pc || pc.GameObjectId == me.GameObjectId) continue;
            var role = Role(pc);
            if (role != StanceWatch.TankRole) continue;
            seen.Add(new StanceWatch.Seen(role, pc.CurrentHp, StanceWatch.HasStance(pc.StatusList.Select(s => s.StatusId))));
        }
        return seen;
    }

    private static byte Role(IPlayerCharacter pc) => pc.ClassJob.ValueNullable?.Role ?? 0;

    object? IStancePort.RsrHandler
    {
        get
        {
            var handler = commands.Commands.TryGetValue(StanceWatch.RsrCommand, out var info) ? info : null;
            if (!ReferenceEquals(handler, boundFor))
            {
                // a reloaded RSR is a new assembly; the old one's list no longer moves
                boundFor = handler;
                rsrActions = null;
                members.Clear();
                lastBind = DateTime.MinValue;
            }
            return handler;
        }
    }

    bool IStancePort.Send(string command) => commands.ProcessCommand(command);

    StanceSwitch IStancePort.Switch(uint action)
    {
        try
        {
            if (Bound()?.GetValue(null) is not System.Collections.IEnumerable actions) return StanceSwitch.Unknown;
            var (entry, found) = Find(actions, action);
            if (entry is null || found.Enabled is null) return StanceSwitch.Absent;
            return found.Enabled.GetValue(entry) is true ? StanceSwitch.On : StanceSwitch.Off;
        }
        catch (Exception)
        {
            rsrActions = null;
            return StanceSwitch.Unknown;
        }
    }

    StanceSwitch IStancePort.Queued(uint action)
    {
        try
        {
            if (Bound()?.GetValue(null) is not System.Collections.IEnumerable actions) return StanceSwitch.Unknown;
            var (entry, found) = Find(actions, action);
            if (entry is null) return StanceSwitch.Absent;
            // a renamed property must read as a failure, not as nothing to do
            return found.Queued?.GetValue(entry) is bool on ? on ? StanceSwitch.On : StanceSwitch.Off : StanceSwitch.Unknown;
        }
        catch (Exception)
        {
            rsrActions = null;
            return StanceSwitch.Unknown;
        }
    }

    void IStancePort.SetQueued(uint action, bool on)
    {
        try
        {
            if (Bound()?.GetValue(null) is not System.Collections.IEnumerable actions) return;
            var (entry, found) = Find(actions, action);
            // the tick in RSR's Actions tab, "Allow action to be intercepted by the intercept system"
            if (entry is not null && found.Queued is { CanWrite: true } queued) queued.SetValue(entry, on);
        }
        catch (Exception ex)
        {
            log.Warning(ex, "RSR's intercept switch not set");
        }
    }

    private (object? Entry, (PropertyInfo? Id, PropertyInfo? Enabled, PropertyInfo? Queued) Members) Find(System.Collections.IEnumerable actions, uint action)
    {
        foreach (var entry in actions)
        {
            if (entry is null) continue;
            var found = Members(entry.GetType());
            if (found.Id?.GetValue(entry) is uint id && id == action) return (entry, found);
        }
        return (null, default);
    }

    // through the live handler: after a reload the old RSR assembly may still be in the process
    private PropertyInfo? Bound()
    {
        if (rsrActions != null || (DateTime.UtcNow - lastBind).TotalSeconds < BindSeconds) return rsrActions;
        lastBind = DateTime.UtcNow;
        var assembly = (boundFor as Dalamud.Game.Command.IReadOnlyCommandInfo)?.Handler.Method.DeclaringType?.Assembly;
        rsrActions = assembly?.GetType(RsrActionsType)?.GetProperty(RsrActionsProperty, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        return rsrActions;
    }

    // items sit in the same list and have ids of their own
    private (PropertyInfo? Id, PropertyInfo? Enabled, PropertyInfo? Queued) Members(Type type)
    {
        if (members.TryGetValue(type, out var found)) return found;
        found = type.GetInterfaces().Any(i => i.Name == RsrActionInterface)
            ? (type.GetProperty("ID"), type.GetProperty("IsEnabled"), type.GetProperty("IsIntercepted"))
            : (null, null, null);
        members[type] = found;
        return found;
    }

    string? IStancePort.ActionName(uint action)
    {
        var name = data.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(action, out var row) ? row.Name.ExtractText() : null;
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }

    void IStancePort.WriteMarker(string name, string line)
    {
        // the other window reads these files, and a half-written one would look orphaned
        var staged = Path.Combine(folder, $"stance-new-{Environment.ProcessId}.tmp");
        File.WriteAllText(staged, line + "\n");
        File.Move(staged, Path.Combine(folder, name), true);
    }

    void IStancePort.DeleteMarker(string name)
    {
        try { File.Delete(Path.Combine(folder, name)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // reads as an orphan at the next look
            log.Warning(ex, "stance marker not deleted");
        }
    }

    IReadOnlyList<(string Name, string? Line)> IStancePort.Markers()
    {
        var found = new List<(string, string?)>();
        string[] paths;
        try { paths = Directory.Exists(folder) ? Directory.GetFiles(folder, StanceWatch.MarkerPrefix + "*.txt") : Array.Empty<string>(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return found; }
        foreach (var path in paths)
        {
            try { found.Add((Path.GetFileName(path), File.ReadLines(path).FirstOrDefault())); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // mid-write: its owner is alive
            }
        }
        return found;
    }

    long? IStancePort.StartOf(int pid)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(pid);
            return process.HasExited ? null : process.StartTime.ToUniversalTime().Ticks;
        }
        catch (Exception) { return null; }   // gone, or cannot be asked
    }

    void IStancePort.Chat(string line) => chat.Print("XIV Helper: " + line);

    void IStancePort.Trace(string line) => diag?.Invoke(line);

    void IStancePort.Note(string? note) => attention(Source, note);

    private static long OwnStart()
    {
        try { return System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks; }
        catch (Exception) { return DateTime.UtcNow.Ticks; }
    }

    private bool ReadToggle()
    {
        try { return StanceWatch.ReadSwitch(File.Exists(togglePath), File.Exists(togglePath) ? File.ReadLines(togglePath).FirstOrDefault() : null); }
        catch (Exception ex) { log.Warning(ex, "stance switch unreadable; treating it as on"); return true; }
    }

    private void WriteToggle()
    {
        try { File.WriteAllText(togglePath, machine.Enabled ? "on\n" : "off\n"); }
        catch (Exception ex) { log.Warning(ex, "stance switch not saved; it resets on the next load"); }
    }
}
