namespace XIVHelper.Field;

/// <summary>What the stance watch does to the world, behind one seam so its decisions run in tests.</summary>
public interface IStancePort
{
    /// <summary>The handler RSR registered for /rotation: another object after RSR reloads, null while RSR is not loaded.</summary>
    object? RsrHandler { get; }

    /// <summary>True when the command reached a handler. Dalamud hides a handler that threw, so true is not "applied".</summary>
    bool Send(string command);

    /// <summary>"Use tank stance" as RSR's settings file has it; null when the file or the key cannot be read.</summary>
    bool? Saved();

    /// <summary>Writes this process's marker; throws IOException or UnauthorizedAccessException.</summary>
    void WriteMarker(string line);

    void DeleteMarker(string name);

    /// <summary>Every marker file with its first line; a file that cannot be read right now is left out.</summary>
    IReadOnlyList<(string Name, string? Line)> Markers();

    /// <summary>A running process's start time in UTC ticks, null when none has that id.</summary>
    long? StartOf(int pid);

    void Chat(string line);
    void Trace(string line);
    void Note(string? note);
}

public readonly record struct StanceFacts(bool LoggedIn, bool HasPlayer, bool Pvp, uint ZoneUse, byte OwnRole, uint OwnJob, uint Territory,
                                          IReadOnlyList<StanceWatch.Seen> Tanks, bool Blind = false)
{
    /// <summary>For a look that failed: in no raid, so a hold ends and the rest of the machine still runs.</summary>
    public static StanceFacts Unknown(bool loggedIn, uint territory)
        => new(loggedIn, loggedIn, false, 0, 0, 0, territory, Array.Empty<StanceWatch.Seen>(), Blind: true);
}

/// <summary>When RSR's "Use tank stance" is switched off and on again, and what is left behind for a session that dies in between.</summary>
public sealed class StanceMachine
{
    private readonly IStancePort port;
    private readonly StanceWatch.Marker self;
    private readonly Func<DateTime> localNow;
    private readonly string ownMarker;
    private object? handler;
    // at load nobody knows what RSR read from its file
    private bool assertDue = true;
    private bool orphansDue = true;
    private bool wasLoggedIn;
    private bool wasInScope;
    private bool sendRefused;
    private bool unreadableTraced;
    private int unsaved;
    private string? markerNote;
    private string? unsavedNote;
    private string? brokenNote;
    // unknown at load: a note left before a reload is cleared by the first healthy look
    private string? shownNote = "?";
    private DateTime lastRefusal = DateTime.MinValue;

    public StanceMachine(IStancePort port, StanceWatch.Marker self, bool enabled, Func<DateTime> localNow)
    {
        this.port = port;
        this.self = self;
        this.localNow = localNow;
        ownMarker = StanceWatch.MarkerName(self.Pid);
        Enabled = enabled;
    }

    public bool Enabled { get; set; }
    public bool Holding { get; private set; }

    public void Tick(DateTime now, StanceFacts facts)
    {
        var current = port.RsrHandler;
        if (!ReferenceEquals(current, handler))
        {
            handler = current;
            if (current != null)
            {
                // RSR read its settings file again, and that file may carry another window's hold or a dead session's
                assertDue = true;
                port.Trace("stance: RSR loaded");
            }
        }
        if (facts.LoggedIn && !wasLoggedIn) orphansDue = true;
        wasLoggedIn = facts.LoggedIn;
        if (!facts.LoggedIn)
        {
            if (Holding) Release(now, StanceRelease.LoggedOut, facts.Territory);
            return;
        }
        if (orphansDue)
        {
            orphansDue = false;
            if (Orphans().Count > 0) assertDue = true;
        }
        if (assertDue) Assert(now);
        if (!facts.HasPlayer) return;   // between zones: the last decision stands

        var inScope = StanceWatch.InScope(Enabled, facts.Pvp, facts.ZoneUse, facts.OwnRole);
        if (inScope != wasInScope)
        {
            wasInScope = inScope;
            port.Trace(inScope
                ? $"stance: watching, territory {facts.Territory}, own job {facts.OwnJob}"
                : $"stance: not watching (on {Enabled}, zone use {facts.ZoneUse}, own job {facts.OwnJob})");
        }
        var wanted = inScope && StanceWatch.AnotherTankHolds(facts.Tanks);
        // nothing left to hold: a marker that could not be written no longer matters
        if (!wanted) markerNote = null;
        switch (StanceWatch.Next(Holding, wanted))
        {
            case StanceStep.Hold:
                Hold(now, facts);
                break;
            case StanceStep.Release:
                Release(now, StanceWatch.WhyReleased(Enabled, facts.Pvp, facts.ZoneUse, facts.OwnRole), facts.Territory);
                break;
        }
        if (!facts.Blind) brokenNote = null;
        ShowNote();
    }

    /// <summary>After a look that threw: says so and gives a hold up. The caller keeps ticking with
    /// <see cref="StanceFacts.Unknown"/>, which retries a release RSR was not there to take.</summary>
    public void Fail(DateTime now, string problem)
    {
        brokenNote = StanceWatch.BrokenNote(problem, localNow());
        ShowNote();
        if (!Holding) return;
        try
        {
            if (SwitchOn(now, Array.Empty<string>()))
            {
                Holding = false;
                port.Trace("stance: released after a failed look");
            }
        }
        catch (Exception)
        {
            // the marker stays, and the next login undoes the hold
        }
    }

    /// <summary>At unload. A closing game takes RSR down in no fixed order: the release is tried, and the marker goes
    /// only when RSR's file shows it took.</summary>
    public void Unload(uint territory)
    {
        if (!Holding) return;
        try
        {
            if (port.RsrHandler != null && port.Send(StanceWatch.ReleaseCommand))
            {
                Holding = false;
                var saved = port.Saved();
                if (saved == true) port.DeleteMarker(ownMarker);
                port.Trace(StanceWatch.ReleaseTrace(StanceRelease.Unloaded, territory) + (saved == true ? "" : "; RSR's file does not say on, the marker stays"));
                return;
            }
        }
        catch (Exception)
        {
            // same outcome as RSR being gone
        }
        port.Trace("stance: unloaded in mid-hold without RSR; the marker stays for the next login");
    }

    // sends what this window wants once RSR has (re)loaded; with the watch off only another hold's "off" is undone
    private void Assert(DateTime now)
    {
        var orphans = Orphans();
        if (!Enabled && !Holding && orphans.Count == 0 && unsaved == 0 && !ForeignHold())
        {
            assertDue = false;
            return;
        }
        if (Waiting(now)) return;
        if (Holding)
        {
            if (!Send(StanceWatch.HoldCommand, now)) return;
            assertDue = false;
            foreach (var name in orphans) port.DeleteMarker(name);
            port.Trace("stance: hold sent again after RSR loaded");
            return;
        }
        var before = port.Saved();
        if (!SwitchOn(now, orphans)) return;
        if (before == false && unsaved == 0) port.Chat(StanceWatch.RecoveredLine);
        port.Trace(before == false || orphans.Count > 0
            ? $"stance: switch back on ({orphans.Count} marker(s) of an earlier session, file said {(before is { } b ? b ? "on" : "off" : "nothing")})"
            : "stance: switch set on after RSR loaded");
    }

    private void Hold(DateTime now, StanceFacts facts)
    {
        if (Waiting(now)) return;
        // marker first: a crash between the two must leave a trace, not a switch silently off
        try
        {
            port.WriteMarker(StanceWatch.MarkerLine(self, now));
            markerNote = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            lastRefusal = now;
            if (markerNote == null)
            {
                markerNote = StanceWatch.MarkerNote(ex.Message, localNow());
                port.Trace($"stance: marker not written ({ex.Message}); not holding");
            }
            return;
        }
        if (!Send(StanceWatch.HoldCommand, now))
        {
            // while a release is still unconfirmed the file is its only evidence
            if (unsaved == 0) port.DeleteMarker(ownMarker);
            return;
        }
        Holding = true;
        // holding again makes an unconfirmed release moot: off is what the file should say
        unsaved = 0;
        unsavedNote = null;
        port.Chat(StanceWatch.HoldLine);
        port.Trace(StanceWatch.HoldTrace(facts.Tanks.Count, facts.Tanks.Count(t => t.Hp > 0 && t.Stance), facts.Territory)
                   + (port.Saved() == true ? "; RSR's file still says on" : ""));
    }

    private void Release(DateTime now, StanceRelease why, uint territory)
    {
        if (Waiting(now) || !SwitchOn(now, Array.Empty<string>())) return;
        Holding = false;
        if (why == StanceRelease.NoTank) port.Chat(StanceWatch.NoTankLine);
        port.Trace(StanceWatch.ReleaseTrace(why, territory));
    }

    /// <summary>Sends the release and reads RSR's file back. The markers go only when the file shows it, because Dalamud
    /// reports a handler that threw as sent; another window's live hold explains a file that says off.</summary>
    private bool SwitchOn(DateTime now, IReadOnlyList<string> orphans)
    {
        if (!Send(StanceWatch.ReleaseCommand, now)) return false;
        assertDue = false;
        var saved = port.Saved();
        if (saved == true || (saved == false && ForeignHold()))
        {
            unsaved = 0;
            unsavedNote = null;
            port.DeleteMarker(ownMarker);
            foreach (var name in orphans) port.DeleteMarker(name);
            return true;
        }
        unsaved++;
        port.Trace($"stance: RSR's file {(saved == false ? "still says off" : "has no readable value")} after the release (try {unsaved} of {StanceWatch.ConfirmTries})");
        if (saved == null && !unreadableTraced)
        {
            unreadableTraced = true;
            port.Trace($"stance: \"{StanceWatch.Setting}\" could not be read from RSR's settings file; its name or shape may have changed");
        }
        if (unsaved < StanceWatch.ConfirmTries)
        {
            assertDue = true;
            lastRefusal = now;
        }
        else
        {
            unsavedNote ??= StanceWatch.UnsavedNote(saved == null, localNow());
        }
        return true;
    }

    // one note line for three causes: the most recent failure first, then what still stands
    private void ShowNote()
    {
        var note = brokenNote ?? unsavedNote ?? markerNote;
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

    private List<string> Orphans()
    {
        var found = new List<string>();
        foreach (var (name, line) in port.Markers())
        {
            if (name == ownMarker && (Holding || unsaved > 0)) continue;
            if (StanceWatch.Orphaned(StanceWatch.ParseMarker(line), self, port.StartOf)) found.Add(name);
        }
        return found;
    }

    private bool ForeignHold()
    {
        foreach (var (name, line) in port.Markers())
            if (name != ownMarker && !StanceWatch.Orphaned(StanceWatch.ParseMarker(line), self, port.StartOf)) return true;
        return false;
    }
}
