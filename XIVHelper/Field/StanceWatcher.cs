using System.Text.Json;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace XIVHelper.Field;

/// <summary>Game, RSR and file side of <see cref="StanceMachine"/>. Frame thread only.</summary>
internal sealed class StanceWatcher : IStancePort, IDisposable
{
    private const string Source = "StanceWatch";

    private readonly IClientState clientState;
    private readonly IObjectTable objects;
    private readonly ICommandManager commands;
    private readonly IChatGui chat;
    private readonly IPluginLog log;
    private readonly Action<string>? diag;
    private readonly Action<string, string?> attention;
    private readonly Func<uint> zoneUse;
    private readonly string folder;
    private readonly string togglePath;
    private readonly string rsrSettings;
    private readonly string ownMarker;
    private readonly StanceMachine machine;
    private readonly HashSet<uint> newTankJobs = new();
    private static readonly IReadOnlyList<StanceWatch.Seen> NoTanks = Array.Empty<StanceWatch.Seen>();
    private string? lastError;
    private DateTime lastPoll = DateTime.MinValue;
    private DateTime lastToggleRead = DateTime.MinValue;

    public StanceWatcher(IDalamudPluginInterface pluginInterface, IClientState clientState, IObjectTable objects, ICommandManager commands, IChatGui chat,
                         IPluginLog log, Action<string>? diag, Action<string, string?> attention, Func<uint> zoneUse)
    {
        this.clientState = clientState;
        this.objects = objects;
        this.commands = commands;
        this.chat = chat;
        this.log = log;
        this.diag = diag;
        this.attention = attention;
        this.zoneUse = zoneUse;
        folder = pluginInterface.ConfigDirectory.FullName;
        togglePath = Path.Combine(folder, "stance.txt");
        rsrSettings = Path.Combine(Path.GetDirectoryName(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) ?? folder, "RotationSolver.json");
        var self = new StanceWatch.Marker(Environment.ProcessId, OwnStart());
        ownMarker = StanceWatch.MarkerName(self.Pid);
        machine = new StanceMachine(this, self, ReadToggle(), () => DateTime.Now);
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
            // a failed look must not stop the rest: an RSR load, an orphan and a release still have to be handled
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

    public void Dispose() => machine.Unload(clientState.TerritoryType);

    private void Report(DateTime now, Exception ex)
    {
        if (lastError == ex.Message) return;
        lastError = ex.Message;
        log.Error(ex, "stance watch failed");
        diag?.Invoke($"stance: FAILED: {ex.GetType().Name}: {ex.Message}");
        machine.Fail(now, ex.Message);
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
            return new StanceFacts(clientState.IsLoggedIn, false, false, 0, 0, 0, clientState.TerritoryType, NoTanks);
        var role = Role(me);
        var use = zoneUse();
        var pvp = clientState.IsPvP;
        var tanks = StanceWatch.InScope(machine.Enabled, pvp, use, role) ? Others(me) : NoTanks;
        return new StanceFacts(true, true, pvp, use, role, me.ClassJob.RowId, clientState.TerritoryType, tanks);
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
            var job = pc.ClassJob.RowId;
            if (!StanceWatch.KnownTankJobs.Contains(job) && newTankJobs.Add(job))
                diag?.Invoke(StanceWatch.NewTankJobTrace(job));
            seen.Add(new StanceWatch.Seen(role, pc.CurrentHp, StanceWatch.HasStance(pc.StatusList.Select(s => s.StatusId))));
        }
        return seen;
    }

    private static byte Role(IPlayerCharacter pc) => pc.ClassJob.ValueNullable?.Role ?? 0;

    object? IStancePort.RsrHandler => commands.Commands.TryGetValue(StanceWatch.RsrCommand, out var info) ? info : null;

    bool IStancePort.Send(string command) => commands.ProcessCommand(command);

    bool? IStancePort.Saved()
    {
        try
        {
            using var settings = JsonDocument.Parse(File.ReadAllBytes(rsrSettings));
            if (settings.RootElement.TryGetProperty(StanceWatch.Setting, out var node) && node.ValueKind == JsonValueKind.Object
                && node.TryGetProperty("Value", out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                return value.GetBoolean();
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    void IStancePort.WriteMarker(string line)
    {
        // whole or not at all: the other window reads this file, and an empty one would look orphaned
        var staged = Path.Combine(folder, $"stance-new-{Environment.ProcessId}.tmp");
        File.WriteAllText(staged, line + "\n");
        File.Move(staged, Path.Combine(folder, ownMarker), true);
    }

    void IStancePort.DeleteMarker(string name)
    {
        try { File.Delete(Path.Combine(folder, name)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // reads as an orphan at the next login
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
