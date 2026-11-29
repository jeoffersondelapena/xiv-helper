namespace XIVHelper.Field;

/// <summary>The stance watch's reach into the game, RSR and the files; faked in tests.</summary>
public interface IStancePort
{
    /// <summary>RSR's /rotation handler: a new object after RSR reloads, null while it is not loaded.</summary>
    object? RsrHandler { get; }

    /// <summary>True when a handler took it; Dalamud hides a handler that threw.</summary>
    bool Send(string command);

    /// <summary>Read from RSR's list of the current rotation's actions.</summary>
    StanceSwitch Switch(uint action);

    /// <summary>RSR's per-action "allow to be intercepted"; Unknown also when RSR's actions no longer have it.</summary>
    StanceSwitch Queued(uint action);

    /// <summary>Switches that off or on in RSR; there is no command for it.</summary>
    void SetQueued(uint action, bool on);

    /// <summary>The game's name for the action, which RSR's command goes by.</summary>
    string? ActionName(uint action);

    /// <summary>Whole or not at all; throws IOException or UnauthorizedAccessException.</summary>
    void WriteMarker(string name, string line);

    void DeleteMarker(string name);

    /// <summary>First line of every marker file that can be read right now.</summary>
    IReadOnlyList<(string Name, string? Line)> Markers();

    /// <summary>UTC ticks; null when no process has that id.</summary>
    long? StartOf(int pid);

    void Chat(string line);
    void Trace(string line);
    void Note(string? note);
}

public readonly record struct StanceFacts(bool LoggedIn, bool HasPlayer, bool Between, bool Pvp, uint ZoneUse, byte OwnRole, uint OwnJob, uint Territory,
                                          IReadOnlyList<StanceWatch.Seen> Tanks, bool Blind = false)
{
    /// <summary>For a look that failed: no raid, no job.</summary>
    public static StanceFacts Unknown(bool loggedIn, uint territory)
        => new(loggedIn, loggedIn, false, false, 0, 0, 0, territory, Array.Empty<StanceWatch.Seen>(), Blind: true);
}

/// <summary>RSR's switch for the stance action, off and on again; a hold that outlives its session is undone from its marker.</summary>
public sealed class StanceMachine
{
    private readonly IStancePort port;
    private readonly StanceWatch.Marker self;
    private readonly Func<DateTime> localNow;
    private object? handler;
    // after RSR loads, a login or a job change: the switch may be off from a hold that outlived its session
    private bool lookDue = true;
    private bool legacyDue = true;
    private bool unqueueDue = true;
    private bool wasLoggedIn;
    private bool wasInScope;
    private bool sendRefused;
    private uint lastJob;
    private uint heldJob;
    private uint heldAction;
    private int deaf;
    private bool enabled;
    private List<string> owed = new();
    private readonly HashSet<uint> unqueueFailed = new();
    private string? markerNote;
    private string? deafNote;
    private string? blindNote;
    private string? queueNote;
    private string? brokenNote;
    // unknown at load: a note left before a reload is cleared by the first healthy look
    private string? shownNote = "?";
    private DateTime lastRefusal = DateTime.MinValue;

    public StanceMachine(IStancePort port, StanceWatch.Marker self, bool enabled, Func<DateTime> localNow)
    {
        this.port = port;
        this.self = self;
        this.localNow = localNow;
        this.enabled = enabled;
    }

    public bool Enabled
    {
        get => enabled;
        set
        {
            // switched on in mid-session: the look a load would have taken is still owed
            if (value && !enabled) Look();
            enabled = value;
        }
    }

    public bool Holding { get; private set; }

    public static string MarkerName(int pid, uint job) => $"{StanceWatch.MarkerPrefix}{pid}-{job}.txt";

    public void Tick(DateTime now, StanceFacts facts)
    {
        var current = port.RsrHandler;
        if (!ReferenceEquals(current, handler))
        {
            handler = current;
            if (current != null)
            {
                Look();
                unqueueFailed.Clear();
                port.Trace("stance: RSR loaded");
            }
        }
        if (facts.LoggedIn && !wasLoggedIn) Look();
        wasLoggedIn = facts.LoggedIn;
        if (!facts.LoggedIn)
        {
            // RSR drops its rotation at logout, so nothing can be switched now
            if (Holding)
            {
                Holding = false;
                port.Trace("stance: logged out in mid-hold; the marker carries it to the next login");
            }
            return;
        }
        // zone loading: the other players are not there to be seen, so the last decision stands
        if (!facts.HasPlayer || facts.Between) return;
        if (facts.OwnJob != lastJob)
        {
            lastJob = facts.OwnJob;
            Look();
        }

        var action = StanceWatch.StanceAction(facts.OwnJob);
        var inScope = action != null && StanceWatch.InScope(Enabled, facts.Pvp, facts.ZoneUse, facts.OwnRole);
        if (inScope != wasInScope)
        {
            wasInScope = inScope;
            port.Trace(inScope
                ? $"stance: watching, territory {facts.Territory}, own job {facts.OwnJob}"
                : $"stance: not watching (on {Enabled}, zone use {facts.ZoneUse}, own job {facts.OwnJob})");
        }
        var wanted = inScope && StanceWatch.AnotherTankHolds(facts.Tanks);
        if (!wanted) markerNote = null;

        if (legacyDue) Legacy(now);
        if (Holding && action != heldAction)
        {
            // only a failed look gets here: the job is unknown, the hold is not
            ReleaseHeld(now, facts.Territory, StanceRelease.NotTank);
        }
        else if (action is { } stance && !facts.Pvp && handler != null)
        {
            // the files are read only when something may be owed, never on every look of a hold
            if (lookDue || (owed.Count > 0 && !Holding)) owed = Owed(facts.OwnJob);
            var unqueue = unqueueDue && Enabled;
            if (inScope || Holding || lookDue || unqueue || owed.Count > 0)
            {
                var state = port.Switch(stance);
                if (unqueue) Unqueue(stance, state);
                Reconcile(now, facts, stance, wanted, state);
            }
        }
        else if (action == null)
        {
            lookDue = false;
        }
        if (!facts.Blind) brokenNote = null;
        ShowNote();
    }

    /// <summary>After a look that threw; the caller keeps ticking with <see cref="StanceFacts.Unknown"/>.</summary>
    public void Fail(DateTime now, uint territory, string problem)
    {
        brokenNote = StanceWatch.BrokenNote(problem, localNow());
        ShowNote();
        if (!Holding) return;
        try
        {
            lastRefusal = DateTime.MinValue;
            ReleaseHeld(now, territory, StanceRelease.NotTank);
        }
        catch (Exception)
        {
            // the marker stays, and the next look at this job undoes the hold
        }
    }

    /// <summary>The marker goes only when RSR shows the switch back on.</summary>
    public void Unload(DateTime now, uint territory)
    {
        if (!Holding) return;
        try
        {
            lastRefusal = DateTime.MinValue;
            ReleaseHeld(now, territory, StanceRelease.Unloaded);
        }
        catch (Exception)
        {
            // same outcome as RSR being gone
        }
        if (Holding) port.Trace("stance: unloaded in mid-hold without RSR; the marker carries it to the next look");
    }

    private void Look()
    {
        lookDue = true;
        legacyDue = true;
        unqueueDue = true;
    }

    // RSR repeats a queued press that landed on no target, which undoes a stance toggle
    private void Unqueue(uint stance, StanceSwitch list)
    {
        // no list, or no rotation in it yet: tried again at the next look that has one
        if (list is StanceSwitch.Unknown or StanceSwitch.Absent) return;
        unqueueDue = false;
        var failed = false;
        foreach (var action in new[] { stance, StanceWatch.ReleaseActions.GetValueOrDefault(stance) })
        {
            if (action == 0) continue;
            var state = port.Queued(action);
            if (state is StanceSwitch.Off or StanceSwitch.Absent) continue;
            if (state == StanceSwitch.On) port.SetQueued(action, false);
            var done = port.Queued(action) == StanceSwitch.Off;
            failed |= !done;
            if (done || unqueueFailed.Add(action)) port.Trace(StanceWatch.UnqueuedTrace(action, done));
        }
        if (failed) queueNote ??= StanceWatch.QueueNote(stance, localNow());
        else queueNote = null;
    }

    private void Reconcile(DateTime now, StanceFacts facts, uint action, bool wanted, StanceSwitch state)
    {
        if (state != StanceSwitch.Unknown) blindNote = null;
        switch (state)
        {
            case StanceSwitch.On when wanted:
                SwitchOff(now, facts, action);
                break;
            case StanceSwitch.On:
                // on without this plugin's doing (RSR reloaded, or its Actions tab): nothing is owed any more
                if (Holding) port.Trace(StanceWatch.ReleaseTrace(Why(facts), facts.Territory, action) + " (it already was)");
                Settle(action);
                break;
            case StanceSwitch.Off when wanted:
                Adopt(now, facts, action);
                break;
            case StanceSwitch.Off:
                if (Enabled || Holding || owed.Count > 0) SwitchOn(now, facts, action);
                else lookDue = false;   // watch off and no hold of this plugin's: the player's own choice in RSR
                break;
            case StanceSwitch.Absent:
                break;   // RSR has not loaded this job's rotation yet
            default:
                Unchecked(now, facts, action, wanted);
                break;
        }
    }

    private void SwitchOff(DateTime now, StanceFacts facts, uint action)
    {
        if (Waiting(now)) return;
        var name = port.ActionName(action);
        if (name == null)
        {
            Deaf(now, false, action, "the game has no name for it");
            return;
        }
        // marker first: a session that dies between the two must leave a trace, not a switch silently off
        var marker = MarkerName(self.Pid, facts.OwnJob);
        if (!WriteMarker(now, marker, facts.OwnJob, action)) return;
        if (!Send(StanceWatch.SwitchCommand(name, false), now))
        {
            if (!Holding) port.DeleteMarker(marker);
            return;
        }
        if (port.Switch(action) == StanceSwitch.On)
        {
            if (!Holding) port.DeleteMarker(marker);
            Deaf(now, false, action, "RSR still has it on");
            return;
        }
        Heard();
        if (Holding)
        {
            port.Trace($"stance: hold sent again, action {action} was back on in RSR");
            return;
        }
        Hold(facts, action, "");
    }

    // the switch is off already: from this plugin before a reload, or from a hold RSR saved
    private void Adopt(DateTime now, StanceFacts facts, uint action)
    {
        if (Holding) return;
        WriteMarker(now, MarkerName(self.Pid, facts.OwnJob), facts.OwnJob, action);
        Hold(facts, action, " (it already was)");
    }

    private void Hold(StanceFacts facts, uint action, string how)
    {
        Holding = true;
        heldJob = facts.OwnJob;
        heldAction = action;
        lookDue = false;
        port.Chat(StanceWatch.HoldLine);
        port.Trace(StanceWatch.HoldTrace(facts.Tanks.Count, facts.Tanks.Count(t => t.Hp > 0 && t.Stance), facts.Territory, action) + how);
    }

    private void SwitchOn(DateTime now, StanceFacts facts, uint action)
    {
        if (Waiting(now)) return;
        var name = port.ActionName(action);
        if (name == null)
        {
            Deaf(now, true, action, "the game has no name for it");
            return;
        }
        if (!Send(StanceWatch.SwitchCommand(name, true), now)) return;
        if (port.Switch(action) == StanceSwitch.Off)
        {
            Deaf(now, true, action, "RSR still has it off");
            return;
        }
        Heard();
        Released(facts, action, "");
    }

    private void Released(StanceFacts facts, uint action, string how)
    {
        if (Holding)
        {
            var why = Why(facts);
            if (why == StanceRelease.NoTank) port.Chat(StanceWatch.NoTankLine);
            port.Trace(StanceWatch.ReleaseTrace(why, facts.Territory, action) + how);
        }
        else
        {
            port.Chat(StanceWatch.RecoveredLine);
            port.Trace($"stance: action {action} was off in RSR with no hold in progress ({owed.Count} marker(s)); switched on{how}");
        }
        Settle(action);
    }

    private void Settle(uint action)
    {
        if (Holding && heldAction == action)
        {
            Holding = false;
            port.DeleteMarker(MarkerName(self.Pid, heldJob));
        }
        foreach (var name in owed) port.DeleteMarker(name);
        owed = new List<string>();
        lookDue = false;
    }

    // RSR's list cannot be read: the commands go out on the plugin's own bookkeeping
    private void Unchecked(DateTime now, StanceFacts facts, uint action, bool wanted)
    {
        blindNote ??= StanceWatch.BlindNote(localNow());
        if (Waiting(now)) return;
        var name = port.ActionName(action);
        if (name == null)
        {
            lookDue = false;
            return;
        }
        if (wanted && (!Holding || lookDue))
        {
            var marker = MarkerName(self.Pid, facts.OwnJob);
            if (!WriteMarker(now, marker, facts.OwnJob, action)) return;
            if (!Send(StanceWatch.SwitchCommand(name, false), now))
            {
                if (!Holding) port.DeleteMarker(marker);
                return;
            }
            if (!Holding) Hold(facts, action, " (unchecked)");
            lookDue = false;
        }
        else if (!wanted && (Holding || (lookDue && (Enabled || owed.Count > 0))))
        {
            if (!Send(StanceWatch.SwitchCommand(name, true), now)) return;
            if (Holding)
            {
                var why = Why(facts);
                if (why == StanceRelease.NoTank) port.Chat(StanceWatch.NoTankLine);
                port.Trace(StanceWatch.ReleaseTrace(why, facts.Territory, action) + " (unchecked)");
            }
            Settle(action);
        }
        else
        {
            lookDue = false;
        }
    }

    private void ReleaseHeld(DateTime now, uint territory, StanceRelease why)
    {
        if (Waiting(now)) return;
        var name = port.ActionName(heldAction);
        if (name == null || !Send(StanceWatch.SwitchCommand(name, true), now)) return;
        var state = port.Switch(heldAction);
        var done = state is StanceSwitch.On or StanceSwitch.Unknown;
        Holding = false;
        port.Trace(StanceWatch.ReleaseTrace(why, territory, heldAction) + (done ? "" : $"; RSR shows {state}, the marker stays"));
        if (done) port.DeleteMarker(MarkerName(self.Pid, heldJob));
        else Look();
    }

    // a marker without a job is a hold of the first build, which switched RSR's "Use tank stance" off instead
    private void Legacy(DateTime now)
    {
        if (Waiting(now)) return;
        var old = new List<string>();
        foreach (var (name, line) in port.Markers())
        {
            var marker = StanceWatch.ParseMarker(line);
            if (marker is { Job: not 0 }) continue;
            if (StanceWatch.Orphaned(marker, self, port.StartOf)) old.Add(name);
        }
        if (old.Count == 0)
        {
            legacyDue = false;
            return;
        }
        if (!Send(StanceWatch.LegacyReleaseCommand, now)) return;
        legacyDue = false;
        foreach (var name in old) port.DeleteMarker(name);
        port.Trace($"stance: {old.Count} marker(s) of the first build cleared, \"Use tank stance\" set on");
    }

    // markers that say this job's action may still be off: this process's own outside a hold, and dead sessions'
    private List<string> Owed(uint job)
    {
        var found = new List<string>();
        foreach (var (name, line) in port.Markers())
        {
            if (StanceWatch.ParseMarker(line) is not { } marker || marker.Job != job) continue;
            if (Holding && name == MarkerName(self.Pid, heldJob)) continue;
            if (StanceWatch.Orphaned(marker, self, port.StartOf)) found.Add(name);
        }
        return found;
    }

    private StanceRelease Why(StanceFacts facts) => StanceWatch.WhyReleased(Enabled, facts.Pvp, facts.ZoneUse, facts.OwnRole);

    private bool WriteMarker(DateTime now, string name, uint job, uint action)
    {
        try
        {
            port.WriteMarker(name, StanceWatch.MarkerLine(self with { Job = job, Action = action }, now));
            markerNote = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            lastRefusal = now;
            if (markerNote == null)
            {
                markerNote = StanceWatch.MarkerNote(ex.Message, localNow());
                port.Trace($"stance: marker not written ({ex.Message}); not holding");
            }
            return false;
        }
    }

    private void Heard()
    {
        deaf = 0;
        deafNote = null;
    }

    // the command went out and RSR's switch did not follow
    private void Deaf(DateTime now, bool on, uint action, string what)
    {
        deaf++;
        lastRefusal = now;
        port.Trace($"stance: action {action} not switched {(on ? "on" : "off")} ({what}), try {deaf}");
        if (deaf >= StanceWatch.ConfirmTries) deafNote ??= StanceWatch.DeafNote(on, action, localNow());
    }

    // one note line for five causes: the most recent failure first, then what still stands
    private void ShowNote()
    {
        var note = brokenNote ?? deafNote ?? markerNote ?? blindNote ?? queueNote;
        if (note == shownNote) return;
        shownNote = note;
        port.Note(note);
    }

    private bool Waiting(DateTime now) => (now - lastRefusal).TotalSeconds < StanceWatch.RetrySeconds;

    private bool Send(string command, DateTime now)
    {
        if (handler != null && port.Send(command))
        {
            sendRefused = false;
            return true;
        }
        lastRefusal = now;
        if (!sendRefused)
        {
            sendRefused = true;
            port.Trace($"stance: RSR did not take \"{command}\"; trying again every {StanceWatch.RetrySeconds:0} s");
        }
        return false;
    }
}
