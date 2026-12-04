namespace XIVHelper.Pvp;

/// <summary>What the game holds for its last progress question.</summary>
public readonly record struct ProgressSlot(bool Waiting, bool Loaded, uint Achievement, uint Current, uint Max);

/// <summary>When to ask the game for the achievement's count; the watcher makes the calls.</summary>
public sealed class SealRockAsk
{
    // between two questions, whatever asks for them
    public const double GapSeconds = 5;
    public const double AnswerSeconds = 15;
    // a login's own requests go first
    public const double LoginSeconds = 10;
    public const string NoAnswer = "the game did not answer; Refresh asks again";

    // no count read for this login yet, or a Seal Rock match ended since the last one
    private bool stale = true;
    private bool pressed;
    // the question that is out, or the next one, repeats one the game did not answer
    private bool again;
    private DateTime? asked;
    private bool sawWaiting;
    private DateTime lastAsk = DateTime.MinValue;
    private DateTime quietUntil = DateTime.MinValue;

    public string? Failed { get; private set; }

    /// <summary>The game call failed: nothing is asked again in this session.</summary>
    public bool Unavailable { get; private set; }

    public bool Out => asked is not null;

    /// <summary>As the open page sees it: a question is out, or one goes out as soon as it may.</summary>
    public bool Busy => !Unavailable && (asked is not null || pressed || stale);

    /// <summary>A login or a logout: the count is the character's own.</summary>
    public void Reset(DateTime now)
    {
        (stale, pressed, again, asked, sawWaiting) = (true, false, false, null, false);
        quietUntil = now.AddSeconds(LoginSeconds);
        if (!Unavailable) Failed = null;
    }

    public void MatchEnded() => (stale, again) = (true, false);

    /// <summary>A press on Refresh; false when a question is out or waiting to go, or none can be asked.</summary>
    public bool Press()
    {
        if (Unavailable || asked is not null || pressed) return false;
        (pressed, again) = (true, false);
        return true;
    }

    /// <summary>True when a question goes out now. Only a press asks with the page off screen.</summary>
    public bool Start(DateTime now, bool watched, bool ready)
    {
        if (Unavailable || asked is not null || !ready || now < quietUntil || (now - lastAsk).TotalSeconds < GapSeconds || !(pressed || (watched && stale)))
            return false;
        (asked, lastAsk, stale, pressed, sawWaiting, Failed) = (now, now, false, false, false, null);
        return true;
    }

    public void Broke(string why)
    {
        (Unavailable, asked, pressed, again) = (true, null, false, false);
        Failed = $"the count cannot be read in this build of the game ({why.TrimEnd('.')})";
    }

    /// <summary>The count once this question is answered; one left unanswered is asked a second time.</summary>
    public (int Count, int Of)? Answer(DateTime now, ProgressSlot slot)
    {
        if (asked is not { } at) return null;
        if (slot.Waiting) sawWaiting = true;
        // what the slot held before the game was seen waiting is an older answer
        if (sawWaiting && slot.Loaded && slot.Achievement == SealRock.Achievement)
        {
            (asked, again) = (null, false);
            return ((int)slot.Current, slot.Max > 0 ? (int)slot.Max : SealRock.WinsNeeded);
        }
        if ((now - at).TotalSeconds < AnswerSeconds) return null;
        asked = null;
        // the Achievements window shares the slot and can take the answer's place
        if (again) (again, Failed) = (false, NoAnswer);
        else (again, stale) = (true, true);
        return null;
    }
}
