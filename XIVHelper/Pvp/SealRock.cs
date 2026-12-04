using System.Globalization;

namespace XIVHelper.Pvp;

/// <summary>A Frontline map the player entered, and when (UTC).</summary>
public sealed record FrontlineSeen(DateTime At, uint Territory);

/// <summary>The achievement's count as the game last gave it; read at a UTC moment.</summary>
public sealed record SealRockWins(int Count, int Of, DateTime Read);

/// <summary>The Frontline record of the PvP profile, every map together.</summary>
public sealed record FrontlineRecord(int Matches, int First);

/// <summary>Which Frontline map a day has, when Seal Rock is on, and the page's words for both. Moments are UTC; a
/// zone turns them into the player's clock for the words.</summary>
public static class SealRock
{
    public const uint Territory = 431;
    /// <summary>"Between a Rock and a Hard Place V": 100 Seal Rock wins, rewarded with the coat.</summary>
    public const uint Achievement = 1370;
    public const string Reward = "Field Commander's Coat";
    public const int WinsNeeded = 100;
    public const string Name = "Seal Rock";
    public const string SeenFile = "frontline-seen.txt";
    // around the daily change a match may belong to either day: one begun before it is still entered after it
    // (a rejoin, a place in a running match; a match lasts twenty minutes)
    public const double UnsureBeforeMinutes = 5;
    public const double UnsureAfterMinutes = 30;
    // fewer matches say little about a win rate
    public const int RecordMatches = 30;

    private const string OddMark = "odd ";
    private const string Stamp = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    // The game's own schedule (its tables ContentCloseCycle and ContentFinderCondition, read 2026-12-04): one-day
    // slots counted from this moment, eight to a round, and the map open in each.
    public static readonly DateTime Epoch = DateTime.UnixEpoch.AddSeconds(1517065200);

    public static readonly IReadOnlyList<(uint Territory, string Name)> Cycle = new (uint, string)[]
    {
        (Territory, Name),
        (554, "The Fields of Glory"),
        (888, "Onsal Hakair"),
        (1313, "Worqor Chirteh"),
        (Territory, Name),
        (1273, "The Borderland Ruins"),
        (888, "Onsal Hakair"),
        (1313, "Worqor Chirteh"),
    };

    /// <summary>Whole days of the schedule since its epoch.</summary>
    public static long Day(DateTime utc) => (long)Math.Floor((utc - Epoch).TotalDays);

    public static DateTime DayStart(long day) => Epoch.AddDays(day);

    public static (uint Territory, string Name) MapOn(long day)
        => Cycle[(int)((day % Cycle.Count + Cycle.Count) % Cycle.Count)];

    public static (uint Territory, string Name) MapAt(DateTime utc) => MapOn(Day(utc));

    public static bool IsOn(DateTime utc) => MapAt(utc).Territory == Territory;

    /// <summary>The Seal Rock day that is running, or else the next one: its first moment and the moment it ends.</summary>
    public static (DateTime Start, DateTime End) Turn(DateTime utc)
    {
        var day = Day(utc);
        while (MapOn(day).Territory != Territory) day++;
        return (DayStart(day), DayStart(day + 1));
    }

    /// <summary>The name of a Frontline map by its zone; null for any other zone.</summary>
    public static string? MapName(uint territory)
    {
        foreach (var map in Cycle)
            if (map.Territory == territory) return map.Name;
        return null;
    }

    public static bool IsFrontline(uint territory) => MapName(territory) is not null;

    /// <summary>"2 days 5 hours", "5 hours 12 minutes", "12 minutes", and "less than a minute".</summary>
    public static string Long(TimeSpan left)
    {
        if (left < TimeSpan.FromMinutes(1)) return "less than a minute";
        var (days, hours, minutes) = ((int)left.TotalDays, left.Hours, left.Minutes);
        if (days > 0) return hours > 0 ? $"{Unit(days, "day")} {Unit(hours, "hour")}" : Unit(days, "day");
        if (hours > 0) return minutes > 0 ? $"{Unit(hours, "hour")} {Unit(minutes, "minute")}" : Unit(hours, "hour");
        return Unit(minutes, "minute");
    }

    private static string Unit(int count, string unit) => count == 1 ? $"1 {unit}" : $"{count} {unit}s";

    // without a kind, so that Moment takes it as the player's clock and converts nothing more
    private static DateTime Here(DateTime utc, TimeZoneInfo zone)
        => DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone), DateTimeKind.Unspecified);

    /// <summary>False from <see cref="UnsureBeforeMinutes"/> before a daily change to <see cref="UnsureAfterMinutes"/> after it.</summary>
    public static bool Countable(DateTime utc)
    {
        var into = utc - DayStart(Day(utc));
        return into.TotalMinutes >= UnsureAfterMinutes && (TimeSpan.FromDays(1) - into).TotalMinutes >= UnsureBeforeMinutes;
    }

    /// <summary>Whether the map entered was the rotation's map for that day.</summary>
    public static bool Agrees(FrontlineSeen seen) => MapAt(seen.At).Territory == seen.Territory;

    /// <summary>What is kept once a match is entered: it is the last one, and the odd one too when the rotation does
    /// not have it. An odd one stays whatever comes after: one such match shows the rotation to be wrong.</summary>
    public static (FrontlineSeen? Seen, FrontlineSeen? Odd) Keep(FrontlineSeen entered, FrontlineSeen? seen, FrontlineSeen? odd)
        => !Countable(entered.At) ? (seen, odd) : (entered, Agrees(entered) ? odd : entered);

    /// <summary>The later of two matches; either may be missing.</summary>
    public static FrontlineSeen? Later(FrontlineSeen? one, FrontlineSeen? other)
        => one is null ? other : other is null || one.At >= other.At ? one : other;

    /// <summary>The file's lines: the last match entered, then the last one that was not the rotation's map.</summary>
    public static List<string> SeenLines(FrontlineSeen? seen, FrontlineSeen? odd)
    {
        var lines = new List<string>();
        if (seen is not null) lines.Add(Line(seen));
        if (odd is not null) lines.Add(OddMark + Line(odd));
        return lines;
    }

    private static string Line(FrontlineSeen seen)
        => $"{DateTime.SpecifyKind(seen.At, DateTimeKind.Utc).ToString(Stamp, CultureInfo.InvariantCulture)} {seen.Territory}";

    /// <summary>What <see cref="SeenLines"/> wrote. A line of any other shape is passed over, and so is an odd match
    /// this build's rotation has: the rotation was put right since.</summary>
    public static (FrontlineSeen? Seen, FrontlineSeen? Odd) ParseSeen(IEnumerable<string>? lines)
    {
        FrontlineSeen? seen = null, odd = null;
        foreach (var line in lines ?? Array.Empty<string>())
        {
            var text = (line ?? "").Trim();
            if (text.StartsWith(OddMark, StringComparison.Ordinal)) odd ??= ParseLine(text[OddMark.Length..]);
            else seen ??= ParseLine(text);
        }
        if (odd is not null && Agrees(odd)) odd = null;
        if (odd is null && seen is not null && !Agrees(seen)) odd = seen;
        return (seen, odd);
    }

    private static FrontlineSeen? ParseLine(string text)
    {
        var parts = text.Split(' ');
        if (parts.Length != 2
            || !DateTime.TryParseExact(parts[0], Stamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at)
            || !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var territory)
            || !IsFrontline(territory))
            return null;
        return new FrontlineSeen(at, territory);
    }

    /// <summary>Why the times are not to be trusted: a match entered that was not the schedule's map. Null without one.</summary>
    public static string? Doubt(FrontlineSeen? odd, DateTime utc, TimeZoneInfo zone)
        => odd is null || Agrees(odd)
            ? null
            : $"The game ran {MapName(odd.Territory)} {Moment.On(Here(odd.At, zone), Here(utc, zone))} where this schedule has {MapAt(odd.At).Name}, "
              + "so the times here are not to be trusted until the plugin is updated.";

    /// <summary>The schedule's check: the last match held against it, and under it whether its map was the schedule's.</summary>
    public static (string Value, string Under) Entered(FrontlineSeen? seen, DateTime utc, TimeZoneInfo zone)
    {
        if (seen is null) return ("No match yet", "The map of each Frontline match you enter is compared with this schedule, except one entered around the daily change.");
        return ($"{MapName(seen.Territory)}, {Moment.Said(Here(seen.At, zone), Here(utc, zone))}",
            Agrees(seen)
                ? "The last match checked. Its map is the one this schedule has for that day."
                : $"The last match checked. This schedule has {MapAt(seen.At).Name} for that day.");
    }

    /// <summary>"On now" or "In 2 days 5 hours".</summary>
    public static string State(DateTime utc) => IsOn(utc) ? "On now" : $"In {Long(Turn(utc).Start - utc)}";

    public static string StateUnder(DateTime utc, TimeZoneInfo zone)
    {
        var (start, end) = Turn(utc);
        var now = Here(utc, zone);
        return IsOn(utc)
            ? $"Until {Moment.Ahead(Here(end, zone), now)}, {Long(end - utc)} left."
            : $"Starts {Moment.AheadOn(Here(start, zone), now)}.";
    }

    /// <summary>The start of the Seal Rock day after the one that is running or next.</summary>
    public static string Again(DateTime utc, TimeZoneInfo zone)
        => Moment.AheadAlone(Here(Turn(Turn(utc).End).Start, zone), Here(utc, zone));

    /// <summary>Today's map, then each change of map with the map it brings: ("Now", "Onsal Hakair"),
    /// ("Today at 11:00 PM", "Worqor Chirteh").</summary>
    public static List<(string When, string Map)> Coming(DateTime utc, TimeZoneInfo zone, int changes)
    {
        var (now, today) = (Here(utc, zone), Day(utc));
        var rows = new List<(string, string)> { ("Now", MapOn(today).Name) };
        for (var ahead = 1; ahead <= changes; ahead++)
            rows.Add((Moment.AheadAlone(Here(DayStart(today + ahead), zone), now), MapOn(today + ahead).Name));
        return rows;
    }

    /// <summary>The hour of the next daily change on the player's clock: "11:00 PM". A zone with summer time has two.</summary>
    public static string ChangeTime(DateTime utc, TimeZoneInfo zone) => Moment.Time(Here(DayStart(Day(utc) + 1), zone));

    /// <summary>An achievement the game holds as done has every win, whatever its progress answer says.</summary>
    public static SealRockWins Counted(int count, int of, bool done, DateTime read)
        => new(done ? Math.Max(count, of) : count, of, read);

    public static string WinsValue(SealRockWins wins) => $"{wins.Count} of {wins.Of}";

    public static string WinsUnder(SealRockWins wins, DateTime utc, TimeZoneInfo zone)
    {
        var left = wins.Of - wins.Count;
        var read = $"Read {Moment.Said(Here(wins.Read, zone), Here(utc, zone))}.";
        return left > 0 ? $"{left} to go. {read}" : $"The achievement is done. {read}";
    }

    /// <summary>The count's row: its value and the line under it. Without a count it says why there is none.</summary>
    public static (string Value, string Under) Count(SealRockWins? wins, bool inGame, bool asking, string? failed, DateTime utc, TimeZoneInfo zone)
    {
        if (wins is not null)
            return (WinsValue(wins), WinsUnder(wins, utc, zone) + (asking ? " Reading it again." : failed is null ? "" : $" A later read failed: {failed.TrimEnd('.')}."));
        if (!inGame) return ("Not read", "The count is a character's own: log in to read it.");
        if (asking) return ("Reading", "The game is being asked for the achievement's progress.");
        return ("Not read", string.IsNullOrEmpty(failed) ? "Refresh asks the game for it." : $"{char.ToUpperInvariant(failed[0])}{failed[1..].TrimEnd('.')}.");
    }

    /// <summary>Matches still to play at the record's share of first places; null with too short a record, no first
    /// place in it, or nothing left to win.</summary>
    public static (string Value, string Under)? Estimate(SealRockWins? wins, FrontlineRecord? record)
    {
        if (wins is null || record is null || wins.Count >= wins.Of || record.Matches < RecordMatches || record.First <= 0 || record.First > record.Matches)
            return null;
        var matches = (int)Math.Ceiling((wins.Of - wins.Count) * (double)record.Matches / record.First);
        var share = (int)Math.Round(100.0 * record.First / record.Matches);
        return ($"About {matches} more matches", $"First in {record.First} of {record.Matches} Frontline matches on every map ({share}%).");
    }
}
