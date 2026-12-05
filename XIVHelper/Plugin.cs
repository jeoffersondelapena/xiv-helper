using Dalamud.Game.Command;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Ipc.Exceptions;
using Dalamud.Game.Chat;
using Dalamud.Plugin.Services;
using XIVHelper.Field;
using XIVHelper.HotbarButton;
using XIVHelper.Pvp;
using XIVHelper.Ranks;
using XIVHelper.Setup;

namespace XIVHelper;

public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/helper";
    private const string Reason = "requested by XIV Helper";

    private readonly IDalamudPluginInterface pluginInterface;
    private readonly ICommandManager commands;
    private readonly IChatGui chat;
    private readonly IPluginLog log;
    private readonly IFramework framework;
    private readonly IClientState clientState;
    private readonly IPlayerState playerState;
    private readonly IObjectTable objects;
    private DateTime? lastMemory;
    private DateTime? loginAt;
    private DateTime? zoneAfterLoginAt;
    private DateTime? lastChatAt;

    private readonly ICallGateSubscriber<bool> iinactHealthy;
    private readonly ICallGateSubscriber<string> iinactStatus;
    private readonly ICallGateSubscriber<string, bool> iinactRestart;
    private readonly ICallGateSubscriber<bool> browsingwayHealthy;
    private readonly ICallGateSubscriber<string> browsingwayStatus;
    private readonly ICallGateSubscriber<string, bool> browsingwayRestart;

    private readonly DiagLog? diag;
    private readonly FrameWatch? frameWatch;
    private readonly RsrButton? rsrButton;
    private readonly ReviveWatcher? revive;
    private readonly HornReentry? horn;
    private readonly StanceWatcher? stance;
    private readonly SetupWatcher? setup;
    private readonly SettingsStore settings;
    private readonly CharacterStore characters;
    private readonly RanksWatcher? ranks;
    private readonly SealRockWatcher? sealRock;
    private readonly HelperWindow? window;
    private int busy;
    private DateTime? reminderShownAt;
    private DateTime lastReminderCheck = DateTime.MinValue;
    private DateTime? lastBeat;
    private int notesSeen = -1;
    private string lastNotes = "";

    public Plugin(IDalamudPluginInterface pluginInterface, ICommandManager commands, IChatGui chat, IPluginLog log, IFramework framework, IClientState clientState, IObjectTable objects,
                  ISigScanner sigScanner, IGameInteropProvider hooks, ITextureProvider textures, ICondition condition, IGameGui gameGui, IDataManager data,
                  IDtrBar dtrBar, IPlayerState playerState)
    {
        this.pluginInterface = pluginInterface;
        this.commands = commands;
        this.chat = chat;
        this.log = log;
        this.framework = framework;
        this.clientState = clientState;
        this.playerState = playerState;
        this.objects = objects;

        iinactHealthy = pluginInterface.GetIpcSubscriber<bool>("IINACT.Healthy");
        iinactStatus = pluginInterface.GetIpcSubscriber<string>("IINACT.Status");
        iinactRestart = pluginInterface.GetIpcSubscriber<string, bool>("IINACT.Restart");
        browsingwayHealthy = pluginInterface.GetIpcSubscriber<bool>("Browsingway.Healthy");
        browsingwayStatus = pluginInterface.GetIpcSubscriber<string>("Browsingway.Status");
        browsingwayRestart = pluginInterface.GetIpcSubscriber<string, bool>("Browsingway.Restart");

        diag = OpenDiagLog();
        frameWatch = diag is null ? null : new FrameWatch(diag.Write);
        LoginReport.Instruction = ReadInstruction();
        diag?.Write($"XIV Helper {typeof(Plugin).Assembly.GetName().Version} loaded, pid {Environment.ProcessId}");
        // read at load, so the log says where the version came from before the day it is needed
        GameVersion();
        Func<uint> zoneUse = () => data.GetExcelSheet<Lumina.Excel.Sheets.TerritoryType>().TryGetRow(clientState.TerritoryType, out var zone) ? zone.TerritoryIntendedUse.RowId : 0;
        RsrState.ZoneUse = zoneUse;
        RsrState.Job = () => (playerState.ClassJob.RowId, playerState.ClassJob.ValueNullable?.Role ?? 0);
        try
        {
            revive = new ReviveWatcher(pluginInterface, clientState, objects, condition, gameGui, chat, log, data, diag is null ? null : diag.Write,
                (source, note) => AttentionFile.Set(AttentionPath, source, note));
            RsrState.BocchiRun = revive.BocchiRun;
            RsrState.ArmHenched = () => revive.ArmHenched();
        }
        catch (Exception ex)
        {
            log.Error(ex, "the revive watch could not be set up");
            diag?.Write($"revive watch unavailable: {ex.GetType().Name}: {ex.Message}");
        }
        try
        {
            horn = new HornReentry(pluginInterface, clientState, objects, condition, gameGui, commands, chat, log, diag is null ? null : diag.Write,
                (source, note) => AttentionFile.Set(AttentionPath, source, note));
        }
        catch (Exception ex)
        {
            log.Error(ex, "the re-entry watch could not be set up");
            diag?.Write($"re-entry watch unavailable: {ex.GetType().Name}: {ex.Message}");
        }
        try
        {
            stance = new StanceWatcher(pluginInterface, clientState, objects, commands, condition, data, chat, log, diag is null ? null : diag.Write,
                (source, note) => AttentionFile.Set(AttentionPath, source, note), zoneUse);
        }
        catch (Exception ex)
        {
            log.Error(ex, "the stance watch could not be set up");
            diag?.Write($"stance watch unavailable: {ex.GetType().Name}: {ex.Message}");
        }
        try
        {
            setup = new SetupWatcher(pluginInterface, dtrBar, clientState, playerState, objects, condition, data, chat, log, diag is null ? null : diag.Write);
            AttentionFile.Set(AttentionPath, "Setup", null);
        }
        catch (Exception ex)
        {
            // an entry that is not there reads as "nothing changed"; the note says it is the watch that is missing
            log.Error(ex, "the setup watch could not be set up");
            diag?.Write($"setup watch unavailable: {ex.GetType().Name}: {ex.Message}");
            AttentionFile.Set(AttentionPath, "Setup", $"the setup indicator could not be set up on {Moment.Kept(DateTime.Now)} ({ex.GetType().Name}: {ex.Message}); changed mods or Customize+ edits are not shown in the info bar");
        }
        settings = new SettingsStore(Path.Combine(pluginInterface.ConfigDirectory.FullName, SettingsFile.FileName), diag is null ? null : diag.Write);
        RsrState.ByJob = () => settings.Current.FrontlineByJob;
        characters = new CharacterStore(pluginInterface.ConfigDirectory.FullName, diag is null ? null : diag.Write);
        characters.Follow(clientState.IsLoggedIn ? playerState.ContentId : 0, DateTime.UtcNow);
        if (setup is not null) setup.BarOn = () => characters.BarOn;
        try
        {
            ranks = new RanksWatcher(pluginInterface, dtrBar, clientState, data, settings, diag is null ? null : diag.Write) { BarOn = () => characters.BarOn };
            // its first look came before it knew of the switch
            ranks.BarSwitched();
        }
        catch (Exception ex)
        {
            // its page says so; nothing else leans on it
            log.Error(ex, "the job rankings could not be set up");
            diag?.Write($"job rankings unavailable: {ex.GetType().Name}: {ex.Message}");
        }
        try
        {
            sealRock = new SealRockWatcher(pluginInterface, clientState, condition, diag is null ? null : diag.Write);
        }
        catch (Exception ex)
        {
            // its page says so; nothing else leans on it
            log.Error(ex, "the Seal Rock page could not be set up");
            diag?.Write($"Seal Rock unavailable: {ex.GetType().Name}: {ex.Message}");
        }

        characters.Changed += OnBarChanged;
        clientState.Login += OnLogin;
        clientState.TerritoryChanged += OnTerritoryChanged;
        chat.ChatMessage += OnChatMessage;
        framework.Update += OnUpdate;

        try
        {
            rsrButton = new RsrButton(pluginInterface, sigScanner, hooks, textures, framework, commands, clientState, objects, log, diag is null ? null : diag.Write);
            AttentionFile.Set(AttentionPath, "RSRButton", null);
        }
        catch (Exception ex)
        {
            // a game patch can move the hooked functions; the rest of the plugin must not go down with the button
            log.Error(ex, "the RSR hotbar button could not be set up");
            diag?.Write($"RSR button unavailable: {ex.GetType().Name}: {ex.Message}");
            AttentionFile.Set(AttentionPath, "RSRButton", $"the RSR hotbar button could not be set up on {Moment.Kept(DateTime.Now)} ({ex.GetType().Name}: {ex.Message})");
        }
        try
        {
            window = MakeWindow();
            if (setup is not null) setup.OpenWindow = window.OpenSetup;
            if (ranks is not null) ranks.OpenWindow = window.OpenRanks;
            pluginInterface.UiBuilder.Draw += window.Draw;
            pluginInterface.UiBuilder.OpenMainUi += window.Open;
            AttentionFile.Set(AttentionPath, "Window", null);
        }
        catch (Exception ex)
        {
            // the window's component library is a file of its own; the watches run without it
            log.Error(ex, "the window could not be set up");
            diag?.Write($"window unavailable: {ex.GetType().Name}: {ex.Message}");
            AttentionFile.Set(AttentionPath, "Window", $"the /helper window could not be set up on {Moment.Kept(DateTime.Now)} ({ex.GetType().Name}: {ex.Message}); a setup cannot be saved or forgotten until it loads");
        }
        // last: the plugin is built off the game's thread, and a command typed meanwhile needs everything above
        commands.AddHandler(Command, new CommandInfo(OnCommand)
        {
            HelpMessage = HelperCommands.Help,
        });
    }

    // not inlined: a missing library file then fails inside the caller's try
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private HelperWindow MakeWindow() => new(pluginInterface, rsrButton, setup, ranks, sealRock, settings, characters, log, diag is null ? null : diag.Write, commands.ProcessCommand);

    public void Dispose()
    {
        clientState.Login -= OnLogin;
        chat.ChatMessage -= OnChatMessage;
        clientState.TerritoryChanged -= OnTerritoryChanged;
        framework.Update -= OnUpdate;
        characters.Changed -= OnBarChanged;
        commands.RemoveHandler(Command);
        if (window is not null)
        {
            pluginInterface.UiBuilder.OpenMainUi -= window.Open;
            pluginInterface.UiBuilder.Draw -= window.Draw;
        }
        // first, and on its own: a hold must be released whatever else fails to unload
        try { stance?.Dispose(); }
        catch (Exception ex) { log.Error(ex, "the stance watch did not unload cleanly"); }
        try { window?.Dispose(); }
        catch (Exception ex) { log.Error(ex, "the window did not unload cleanly"); }
        try { setup?.Dispose(); }
        catch (Exception ex) { log.Error(ex, "the setup watch did not unload cleanly"); }
        try { ranks?.Dispose(); }
        catch (Exception ex) { log.Error(ex, "the job rankings did not unload cleanly"); }
        try { rsrButton?.Dispose(); }
        catch (Exception ex) { log.Error(ex, "the RSR button did not unload cleanly"); }
        (RsrState.ZoneUse, RsrState.Job, RsrState.ByJob, RsrState.BocchiRun, RsrState.ArmHenched) = (null, null, null, null, null);
        frameWatch?.Dispose();
        diag?.Write(DiagLog.UnloadingLine(GameClosing()));
        diag?.Dispose();
    }

    private void WriteMemory()
    {
        if (diag is null) return;
        try
        {
            var players = objects.Count(o => o is Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter);
            var (longest, endedAgo) = frameWatch?.TakeLongest() ?? (0, 0);
            // the Process sizes ask the Wine server for every process and come back 0 on macOS; this one is read inside the process
            diag.Write(DiagLog.MemoryLine(GC.GetTotalMemory(false), GC.GetGCMemoryInfo().TotalCommittedBytes, Environment.WorkingSet, players, clientState.TerritoryType,
                longest, DateTime.Now.AddMilliseconds(-endedAgo)));
        }
        catch (Exception ex) { log.Warning(ex, "memory line not written"); }
    }

    private bool GameClosing()
    {
        try { return framework.IsFrameworkUnloading; }
        catch (Exception) { return false; }
    }

    private void OnLogin()
    {
        loginAt = DateTime.UtcNow;
        lastChatAt = null;
        // The zone usually loads a moment before Dalamud raises Login; count that load as the zone event.
        zoneAfterLoginAt = clientState.TerritoryType != 0 ? DateTime.UtcNow : null;
        Task.Run(LoginCheck);
    }

    // every line counts, whoever printed it: the report waits for the flood to stop, not for a particular plugin
    private void OnChatMessage(IHandleableChatMessage message) => lastChatAt = DateTime.UtcNow;

    private void OnTerritoryChanged(uint territory)
    {
        if (loginAt is not null && zoneAfterLoginAt is null)
            zoneAfterLoginAt = DateTime.UtcNow;
    }

    // One line after the login flood: what the parser and the renderer say, plus any note left for the player.
    private async Task LoginCheck()
    {
        var started = loginAt ?? DateTime.UtcNow;
        (Report iinact, Report browsingway) reports;
        while (true)
        {
            reports = await framework.RunOnFrameworkThread(Probe);
            // a parser that waits for its update will not answer however long the line is held back
            var settled = reports.iinact.Waits
                          || (reports.iinact.Loaded && reports.iinact.Healthy && reports.browsingway.Loaded && reports.browsingway.Healthy);
            var sinceLogin = (DateTime.UtcNow - started).TotalSeconds;
            double? sinceZone = zoneAfterLoginAt is { } z ? (DateTime.UtcNow - z).TotalSeconds : null;
            double? sinceChat = lastChatAt is { } c ? (DateTime.UtcNow - c).TotalSeconds : null;
            if (LoginReport.ReadyToPrint(sinceLogin, sinceZone, sinceChat, settled))
                break;
            await Task.Delay(1000);
        }
        var waitedOut = !reports.iinact.Waits && (DateTime.UtcNow - started).TotalSeconds >= LoginReport.HealthWaitSeconds;
        // the line just said where the parser stands
        iinactWaited = reports.iinact.Waits;
        var attention = ReadAttention();
        var line = LoginReport.Line(reports.iinact, reports.browsingway, attention, waitedOut);
        diag?.Write("login: " + line);
        chat.Print(line);
        reminderShownAt = DateTime.UtcNow;
        notesSeen = attention.Count;
        lastNotes = string.Join("\n", attention);
        loginAt = null;
    }

    // once a minute: a file read per frame would be waste
    private readonly ReloadWatch reloadWatch = new();
    private DateTime lastReloadPoll = DateTime.MinValue;
    private int reloading;

    // dev plugins listed in reload.txt (one internal name per line; none when the file is missing) reload on a rebuild
    private void PollRebuilds(DateTime now)
    {
        if ((now - lastReloadPoll).TotalSeconds < ReloadWatch.PollSeconds || reloading != 0) return;
        lastReloadPoll = now;
        var stamps = new List<(string, DateTime)>();
        foreach (var name in WatchedPlugins())
        {
            try
            {
                var dll = PluginControl.DllPath(pluginInterface, name);
                if (dll != null && File.Exists(dll)) stamps.Add((name, File.GetLastWriteTimeUtc(dll)));
            }
            catch (Exception ex) { log.Warning($"XIV Helper: could not look at {name}: {ex.Message}"); }
        }
        foreach (var name in reloadWatch.Changed(stamps, now))
        {
            chat.Print($"XIV Helper: {name} was rebuilt; reloading it.");
            reloading++;
            var plugin = name;
            Task.Run(async () =>
            {
                try
                {
                    var did = await PluginControl.Load(pluginInterface, plugin, LoadNote);
                    log.Information($"XIV Helper: {plugin} {did}");
                    await framework.RunOnFrameworkThread(() => chat.Print($"XIV Helper: {plugin} {did}."));
                }
                catch (Exception ex) { await framework.RunOnFrameworkThread(() => chat.PrintError($"XIV Helper: {plugin} did not reload ({ex.Message}).")); }
                finally { Interlocked.Decrement(ref reloading); }
            });
        }
    }

    private IEnumerable<string> WatchedPlugins()
    {
        var path = Path.Combine(pluginInterface.ConfigDirectory.FullName, "reload.txt");
        if (!File.Exists(path)) return Array.Empty<string>();
        return File.ReadAllLines(path).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#'));
    }

    private void OnUpdate(IFramework _)
    {
        frameWatch?.Tick();
        var now = DateTime.UtcNow;
        if (DiagLog.HeartbeatDue(lastBeat, now))
        {
            lastBeat = now;
            diag?.Write(DiagLog.HeartbeatLine(clientState.IsLoggedIn, clientState.TerritoryType));
        }
        if (DiagLog.MemoryDue(lastMemory, now))
        {
            lastMemory = now;
            WriteMemory();
        }
        if (clientState.IsLoggedIn) PollRebuilds(now);
        revive?.Tick(now);
        horn?.Tick(now);
        stance?.Tick(now);
        characters.Follow(clientState.IsLoggedIn ? playerState.ContentId : 0, now);
        setup?.Tick(now);
        settings.Follow(now);
        ranks?.Tick(now);
        sealRock?.Tick(now);
        if ((now - lastReminderCheck).TotalSeconds < 60 || loginAt is not null || !clientState.IsLoggedIn)
            return;
        lastReminderCheck = now;
        FollowUpdate();
        var attention = ReadAttention();
        var text = string.Join("\n", attention);
        if (notesSeen > 0 && attention.Count == 0)
            chat.Print("XIV Helper: attention cleared.");
        notesSeen = attention.Count;
        // a new or changed note goes out at once; an unchanged one every half hour
        if (attention.Count > 0 && (text != lastNotes || LoginReport.ReminderDue(reminderShownAt, now, true)))
        {
            chat.Print(LoginReport.Reminder(attention));
            reminderShownAt = now;
        }
        lastNotes = text;
    }

    private string AttentionPath => Path.Combine(pluginInterface.ConfigDirectory.FullName, "attention.txt");

    private string ReadInstruction()
    {
        try
        {
            var path = Path.Combine(pluginInterface.ConfigDirectory.FullName, "instruction.txt");
            var line = File.Exists(path) ? File.ReadLines(path).FirstOrDefault(l => l.Trim().Length > 0)?.Trim() : null;
            return string.IsNullOrEmpty(line) ? LoginReport.DefaultInstruction : line;
        }
        catch (Exception ex)
        {
            log.Warning(ex, "instruction file unreadable");
            return LoginReport.DefaultInstruction;
        }
    }

    private IReadOnlyList<string> ReadAttention()
    {
        try
        {
            var path = AttentionPath;
            return File.Exists(path) ? File.ReadAllLines(path).Where(l => l.Trim().Length > 0).ToList() : new List<string>();
        }
        catch (Exception ex)
        {
            log.Warning(ex, "attention file unreadable");
            return new List<string>();
        }
    }

    private DiagLog? OpenDiagLog()
    {
        try
        {
            DateTime started;
            try { started = System.Diagnostics.Process.GetCurrentProcess().StartTime; }
            catch (Exception) { started = DateTime.Now; }
            return new DiagLog(Path.Combine(pluginInterface.ConfigDirectory.FullName, "diag"), started, Environment.ProcessId);
        }
        catch (Exception ex)
        {
            log.Warning(ex, "diagnostic log unavailable");
            return null;
        }
    }

    private void OnBarChanged()
    {
        setup?.BarSwitched();
        ranks?.BarSwitched();
    }

    private void OnCommand(string command, string args)
    {
        var (what, rest) = HelperCommands.Parse(args);
        switch (what)
        {
            case HelperCommand.Window when window is not null:
                window.Toggle();
                return;
            case HelperCommand.OpenWindow when window is not null:
                window.Open();
                return;
            case HelperCommand.Window or HelperCommand.OpenWindow:
                chat.Print("XIV Helper: the window could not be set up in this session; see the Dalamud log.");
                return;
            case HelperCommand.Horn:
                chat.Print("XIV Helper: " + (horn?.Command(rest) ?? "the re-entry watch could not be set up in this session; see the Dalamud log."));
                return;
            case HelperCommand.Stance:
                chat.Print("XIV Helper: " + (stance?.Command(rest) ?? "the stance watch could not be set up in this session; see the Dalamud log."));
                return;
            case HelperCommand.Setup:
                foreach (var line in setup?.Command(rest) ?? new[] { "the setup watch could not be set up in this session; see the Dalamud log." })
                    chat.Print("XIV Helper: " + line);
                return;
            case HelperCommand.Bar:
                chat.Print("XIV Helper: " + BarSwitch.Run(characters, rest));
                return;
            case HelperCommand.Unknown:
                chat.Print("XIV Helper: " + HelperCommands.UnknownLine(args));
                return;
        }

        var (iinact, browsingway) = Probe();
        chat.Print($"XIV Helper: {Doctor.Summary(iinact, browsingway)}.");
        diag?.Write($"/helper {args.Trim()}: {Doctor.Summary(iinact, browsingway)}");
        if (what != HelperCommand.OverlaysFix) return;

        var plan = Doctor.Plan(iinact, browsingway);
        if (plan.Count == 0)
        {
            chat.Print($"XIV Helper: {Doctor.NothingToFix}.");
            diag?.Write("plan: none, " + Doctor.NothingToFix);
            return;
        }
        chat.Print("XIV Helper: " + string.Join(", ", plan.Select(Doctor.Describe)) + ".");
        diag?.Write("plan: " + string.Join(", ", plan.Select(Doctor.Describe)));
        if (Interlocked.Exchange(ref busy, 1) != 0)
        {
            chat.PrintError("XIV Helper: a fix is already running.");
            return;
        }
        Task.Run(async () =>
        {
            try
            {
                foreach (var step in plan)
                {
                    await Run(step);
                    diag?.Write($"done: {Doctor.Describe(step)}");
                    // Restarts are asynchronous: see the layer go unhealthy first, or a stale "healthy" ends the wait early.
                    var watched = step is Step.RestartParser or Step.LoadIinact ? iinactHealthy : browsingwayHealthy;
                    await WaitUntilUnhealthy(watched, TimeSpan.FromSeconds(5));
                    // The renderer's fresh pages must find a live parser, so the parser settles first.
                    if (step is Step.RestartParser or Step.LoadIinact)
                        await WaitUntil(iinactHealthy, TimeSpan.FromSeconds(45));
                }
                var verdict = await WaitForHealth(plan);
                diag?.Write(verdict);
                chat.Print(verdict);
            }
            catch (Exception ex)
            {
                log.Error(ex, "fix failed");
                diag?.Write($"fix FAILED: {ex.GetType().Name}: {ex.Message}");
                chat.PrintError($"XIV Helper: {ex.Message}. Fall back to /xldisableplugintemp and /xlenableplugintemp for that plugin.");
            }
            finally
            {
                Interlocked.Exchange(ref busy, 0);
            }
        });
    }

    // "done" has to be the last line; the restarts settle asynchronously.
    private async Task<string> WaitForHealth(IReadOnlyList<Step> plan)
    {
        var watchParser = plan.Contains(Step.RestartParser) || plan.Contains(Step.LoadIinact);
        var watchRenderer = plan.Contains(Step.RestartRenderer) || plan.Contains(Step.LoadBrowsingway);
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(45);
        while (DateTime.UtcNow < deadline)
        {
            var parserOk = !watchParser || await framework.RunOnFrameworkThread(() => Healthy(iinactHealthy));
            var rendererOk = !watchRenderer || await framework.RunOnFrameworkThread(() => Healthy(browsingwayHealthy));
            if (parserOk && rendererOk)
                return "XIV Helper: done; everything reports healthy.";
            await Task.Delay(500);
        }
        var stuck = new List<string>();
        if (watchParser && !await framework.RunOnFrameworkThread(() => Healthy(iinactHealthy)))
            stuck.Add("IINACT");
        if (watchRenderer && !await framework.RunOnFrameworkThread(() => Healthy(browsingwayHealthy)))
            stuck.Add("Browsingway");
        return $"XIV Helper: done, but {string.Join(" and ", stuck)} has not reported healthy after 45 s; "
               + "use /xldisableplugintemp then /xlenableplugintemp on it.";
    }

    private async Task WaitUntil(ICallGateSubscriber<bool> healthy, TimeSpan limit)
    {
        var deadline = DateTime.UtcNow + limit;
        while (DateTime.UtcNow < deadline && !await framework.RunOnFrameworkThread(() => Healthy(healthy)))
            await Task.Delay(500);
    }

    private async Task WaitUntilUnhealthy(ICallGateSubscriber<bool> healthy, TimeSpan limit)
    {
        var deadline = DateTime.UtcNow + limit;
        while (DateTime.UtcNow < deadline && await framework.RunOnFrameworkThread(() => Healthy(healthy)))
            await Task.Delay(250);
    }

    private static bool Healthy(ICallGateSubscriber<bool> healthy)
    {
        try { return healthy.InvokeFunc(); }
        catch (Exception) { return false; }
    }

    private async Task Run(Step step)
    {
        switch (step)
        {
            case Step.LoadIinact:
                chat.Print($"XIV Helper: IINACT {await PluginControl.Load(pluginInterface, "IINACT", LoadNote)}.");
                break;
            case Step.RestartParser:
                if (!iinactRestart.InvokeFunc(Reason))
                    chat.PrintError("XIV Helper: IINACT declined the restart (one is already running).");
                break;
            case Step.LoadBrowsingway:
                chat.Print($"XIV Helper: Browsingway {await PluginControl.Load(pluginInterface, "Browsingway", LoadNote)}.");
                break;
            case Step.RestartRenderer:
                if (!browsingwayRestart.InvokeFunc(Reason))
                    chat.PrintError("XIV Helper: Browsingway could not restart its renderer.");
                break;
        }
    }

    private string? gameVersion;
    private bool gameVersionRead;
    private bool iinactWaited;
    private bool followFailed;

    private void LoadNote(string note)
    {
        log.Warning("XIV Helper: " + note);
        diag?.Write(note);
    }

    // read once: a running game does not change version
    private string? GameVersion()
    {
        if (gameVersionRead) return gameVersion;
        gameVersionRead = true;
        var from = "Dalamud";
        (var reached, gameVersion) = PluginControl.GameVersion(pluginInterface);
        if (!reached)
        {
            from = "ffxivgame.ver beside the game";
            try
            {
                var folder = Path.GetDirectoryName(Environment.ProcessPath);
                gameVersion = folder is null ? null : File.ReadAllText(Path.Combine(folder, "ffxivgame.ver")).Trim();
            }
            catch (Exception) { gameVersion = null; }
        }
        diag?.Write(gameVersion is null
            ? "game version: unknown, so a plugin built for an older one is not told apart from one that is merely not loaded"
            : $"game version: {gameVersion} (from {from})");
        return gameVersion;
    }

    /// <summary>Whether the plugin's build on disk is one this game refuses, with the version it names; null while that
    /// cannot be told (no dev plugin, a manifest that is missing or half written, an unknown game version).</summary>
    private (bool? Waits, string? Built) Waiting(string internalName)
    {
        try
        {
            if (GameVersion() is not { } game || PluginControl.DllPath(pluginInterface, internalName) is not { } dll) return (null, null);
            if (!DevPlugin.TryApplicable(File.ReadAllText(Path.ChangeExtension(dll, ".json")), out var built)) return (null, null);
            return (DevPlugin.Refused(built, game), built);
        }
        catch (Exception) { return (null, null); }
    }

    // once a minute: says when the update of a parser that could not load has arrived
    private void FollowUpdate()
    {
        if (followFailed) return;
        try
        {
            var loaded = PluginControl.State(pluginInterface, "IINACT");
            // while it loads or unloads the answer is not in yet
            bool? waits = loaded is "Unloaded" or "LoadError" ? Waiting("IINACT").Waits : null;
            (iinactWaited, var arrived) = Doctor.Arrival(loaded == "Loaded", waits, iinactWaited);
            if (!arrived) return;
            chat.Print($"XIV Helper: IINACT's update for this game version is in place; /helper {Doctor.RepairWords} loads it.");
            diag?.Write("IINACT: its update is in place and it is not loaded yet; said so");
        }
        catch (Exception ex)
        {
            followFailed = true;
            log.Warning(ex, "XIV Helper: the update watch stopped");
            diag?.Write($"update watch stopped: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private (Report iinact, Report browsingway) Probe() =>
        (Ask("IINACT", iinactHealthy, iinactStatus), Ask("Browsingway", browsingwayHealthy, browsingwayStatus));

    private Report Ask(string internalName, ICallGateSubscriber<bool> healthy, ICallGateSubscriber<string> status)
    {
        try
        {
            return new Report(true, healthy.InvokeFunc(), status.InvokeFunc());
        }
        catch (IpcNotReadyError)
        {
            var (waits, built) = Waiting(internalName);
            return waits == true
                ? Report.Absent(Doctor.WaitsLine(built, GameVersion()), waits: true)
                : Report.Absent($"not loaded ({PluginControl.State(pluginInterface, internalName)})");
        }
        catch (Exception ex)
        {
            log.Warning(ex, $"{internalName} status call failed");
            return new Report(true, false, $"error: {ex.Message}");
        }
    }
}
