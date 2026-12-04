using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.UI;

namespace XIVHelper.Pvp;

/// <summary>Game side of <see cref="SealRock"/>: the achievement's count, the PvP profile's record and the Frontline
/// maps entered. Frame thread only.</summary>
internal sealed class SealRockWatcher
{
    public sealed record View(DateTime Now, bool InGame, SealRockWins? Wins, bool Asking, bool Unavailable, string? Failed, FrontlineRecord? Record,
                              FrontlineSeen? Seen, FrontlineSeen? Odd);

    // the page counts as on screen this long after its last frame
    private const double WatchedSeconds = 1;
    private const double RecordSeconds = 10;

    private readonly IClientState clientState;
    private readonly ICondition condition;
    private readonly Action<string>? diag;
    private readonly string seenPath;
    private readonly SealRockAsk ask = new();
    private bool loggedIn;
    private uint territory;
    private SealRockWins? wins;
    private FrontlineRecord? record;
    private FrontlineSeen? seen;
    private FrontlineSeen? odd;
    private DateTime lastLook = DateTime.MinValue;
    private DateTime lastRecord = DateTime.MinValue;
    private DateTime recordFrom = DateTime.MinValue;
    private bool wasWatched;
    private bool saidUnread;

    public SealRockWatcher(IDalamudPluginInterface pluginInterface, IClientState clientState, ICondition condition, Action<string>? diag)
    {
        this.clientState = clientState;
        this.condition = condition;
        this.diag = diag;
        seenPath = Path.Combine(pluginInterface.ConfigDirectory.FullName, SealRock.SeenFile);
        (seen, odd) = ReadSeen();
        loggedIn = clientState.IsLoggedIn;
        territory = clientState.TerritoryType;
        var now = DateTime.UtcNow;
        diag?.Invoke($"sealrock: today's map by the rotation is {SealRock.MapAt(now).Name}; Seal Rock from {Moment.Logged(SealRock.Turn(now).Start)}; "
                     + (seen is null ? "no Frontline map entered yet to check it against" : $"last entered {SealRock.MapName(seen.Territory)} on {Moment.Logged(seen.At)}")
                     + (odd is null ? "" : $"; {SealRock.MapName(odd.Territory)} on {Moment.Logged(odd.At)} was not the rotation's map, so its times are in doubt"));
    }

    /// <summary>What the page shows. A call marks the page as on screen: the count is asked for only while it is.</summary>
    public View Look()
    {
        lastLook = DateTime.UtcNow;
        return new View(lastLook, loggedIn, wins, loggedIn && ask.Busy, ask.Unavailable, ask.Failed, record, seen, odd);
    }

    /// <summary>A press on Refresh.</summary>
    public void Refresh()
    {
        var taken = loggedIn && ask.Press();
        diag?.Invoke($"sealrock: Refresh pressed{(taken ? "" : " and not taken (a question is out or waiting to go, or the count cannot be read here)")}");
    }

    public void Tick(DateTime now)
    {
        var inGame = clientState.IsLoggedIn;
        if (inGame != loggedIn)
        {
            // another character may be the next to log in: the count and the record are the character's own
            (wins, record, lastRecord) = (null, null, DateTime.MinValue);
            // until then the profile may still be the last character's
            recordFrom = now.AddSeconds(SealRockAsk.LoginSeconds);
            ask.Reset(now);
            diag?.Invoke(inGame ? "sealrock: logged in; the count is read once the page is open" : "sealrock: logged out; the count is dropped");
            loggedIn = inGame;
        }

        var zone = clientState.TerritoryType;
        if (zone != territory)
        {
            var left = territory;
            territory = zone;
            if (inGame) Zone(left, zone, now);
        }

        var watched = (now - lastLook).TotalSeconds < WatchedSeconds;
        if (watched && !wasWatched)
        {
            Follow();
            diag?.Invoke("sealrock: page on screen");
        }
        wasWatched = watched;
        if (!inGame) return;
        if (ask.Out) Answer(now);
        if (ask.Start(now, watched, !Loading())) Ask(now);
        if (watched && now >= recordFrom && (now - lastRecord).TotalSeconds >= RecordSeconds)
        {
            lastRecord = now;
            ReadRecord();
        }
    }

    private bool Loading() => condition[ConditionFlag.BetweenAreas] || condition[ConditionFlag.BetweenAreas51];

    private void Zone(uint left, uint entered, DateTime now)
    {
        if (left == SealRock.Territory)
        {
            ask.MatchEnded();
            diag?.Invoke("sealrock: a Seal Rock match was left; the count is read again once the page is open");
        }
        if (SealRock.MapName(entered) is not { } map) return;
        if (!SealRock.Countable(now))
        {
            diag?.Invoke($"frontline: entered {map} ({entered}) between {SealRock.UnsureBeforeMinutes:0} minutes before the daily change and "
                         + $"{SealRock.UnsureAfterMinutes:0} after it; not held against the rotation");
            return;
        }
        Follow();
        var match = new FrontlineSeen(now, entered);
        (seen, odd) = SealRock.Keep(match, seen, odd);
        WriteSeen();
        diag?.Invoke(SealRock.Agrees(match)
            ? $"frontline: entered {map} ({entered}), the rotation's map for this day"
            : $"frontline: entered {map} ({entered}) where the rotation has {SealRock.MapAt(now).Name}; the Seal Rock times are in doubt");
    }

    private unsafe void Ask(DateTime now)
    {
        try
        {
            var achievement = Achievement.Instance();
            if (achievement is null) throw new InvalidOperationException("the game's achievement data is not there");
            achievement->RequestAchievementProgress(SealRock.Achievement);
            diag?.Invoke($"sealrock: asked the game for achievement {SealRock.Achievement}'s progress");
        }
        catch (Exception ex)
        {
            // a game patch can move the call; said once, and the rest of the page stands
            ask.Broke($"{ex.GetType().Name}: {ex.Message}");
            diag?.Invoke($"sealrock: {ask.Failed}");
            return;
        }
        // the game marks the question as waiting within the call; seen now, before an answer can take its place
        Answer(now);
    }

    private unsafe void Answer(DateTime now)
    {
        ProgressSlot slot;
        try
        {
            var achievement = Achievement.Instance();
            if (achievement is null) throw new InvalidOperationException("the game's achievement data is not there");
            var state = achievement->ProgressRequestState;
            slot = new ProgressSlot(state == Achievement.AchievementState.Requested, state == Achievement.AchievementState.Loaded,
                achievement->ProgressAchievementId, achievement->ProgressCurrent, achievement->ProgressMax);
        }
        catch (Exception ex)
        {
            ask.Broke($"{ex.GetType().Name}: {ex.Message}");
            diag?.Invoke($"sealrock: {ask.Failed}");
            return;
        }
        if (ask.Answer(now, slot) is { } count)
        {
            var done = Done();
            wins = SealRock.Counted(count.Count, count.Of, done, now);
            diag?.Invoke($"sealrock: {wins.Count} of {wins.Of} wins (the game's answer: {slot.Current} of {slot.Max}{(done ? "; it holds the achievement as done" : "")})");
        }
        else if (!ask.Out)
            diag?.Invoke($"sealrock: no answer for achievement {SealRock.Achievement} within {SealRockAsk.AnswerSeconds:0} s; "
                         + (ask.Failed is null ? "it is asked once more" : "the page says so"));
    }

    // the list of finished achievements is there only once the game has loaded it, as for its own window
    private unsafe bool Done()
    {
        try
        {
            var achievement = Achievement.Instance();
            return achievement is not null && achievement->IsLoaded() && achievement->IsComplete((int)SealRock.Achievement);
        }
        catch (Exception ex)
        {
            diag?.Invoke($"sealrock: whether the achievement is done could not be read ({ex.GetType().Name}: {ex.Message})");
            return false;
        }
    }

    private unsafe void ReadRecord()
    {
        try
        {
            var profile = PvPProfile.Instance();
            var read = profile is not null && profile->IsLoaded
                ? new FrontlineRecord((int)profile->FrontlineTotalMatches, (int)profile->FrontlineTotalFirstPlace)
                : null;
            if (read != record) diag?.Invoke(read is null ? "sealrock: the PvP profile is not loaded" : $"sealrock: PvP profile, first in {read.First} of {read.Matches} Frontline matches");
            record = read;
        }
        catch (Exception ex)
        {
            if (record is not null) diag?.Invoke($"sealrock: the PvP profile could not be read ({ex.GetType().Name}: {ex.Message})");
            record = null;
        }
    }

    // the other game window writes the same file: what it holds that is newer is taken before a look or a write
    private void Follow()
    {
        var (seenThere, oddThere) = ReadSeen();
        (seen, odd) = (SealRock.Later(seen, seenThere), SealRock.Later(odd, oddThere));
    }

    private (FrontlineSeen? Seen, FrontlineSeen? Odd) ReadSeen()
    {
        try
        {
            var read = File.Exists(seenPath) ? SealRock.ParseSeen(File.ReadAllLines(seenPath)) : (null, null);
            saidUnread = false;
            return read;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // said once while it lasts: the page looks at the file each time it is opened
            if (!saidUnread) diag?.Invoke($"frontline: {SealRock.SeenFile} could not be read ({ex.Message})");
            saidUnread = true;
            return (null, null);
        }
    }

    private void WriteSeen()
    {
        try
        {
            File.WriteAllText(seenPath, string.Join("\n", SealRock.SeenLines(seen, odd)) + "\n");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            diag?.Invoke($"frontline: {SealRock.SeenFile} could not be written ({ex.Message}); the check lasts until the plugin unloads");
        }
    }
}
