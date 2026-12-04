using System.Globalization;

namespace XIVHelper;

/// <summary>How the plugin says a moment to the player: one wording for the window, the info bar, chat and notes.</summary>
public static class Moment
{
    // a time that names no zone is this computer's own
    private static DateTime Here(DateTime at) => at.Kind == DateTimeKind.Utc ? at.ToLocalTime() : at;

    private static string Clock(DateTime here) => here.ToString("h:mm tt", CultureInfo.InvariantCulture);

    /// <summary>Whole days from one to the other by the calendar here; none when the first is the later one.</summary>
    public static int Days(DateTime at, DateTime now) => Math.Max(0, (Here(now).Date - Here(at).Date).Days);

    /// <summary>"today at 9:05 PM", "yesterday at 11:40 PM", "Nov 28 at 9:15 PM", with the year once it is another.</summary>
    public static string Said(DateTime at, DateTime now)
    {
        var here = Here(at);
        var day = Days(at, now) switch
        {
            0 => "today",
            1 => "yesterday",
            _ => here.ToString(here.Year == Here(now).Year ? "MMM d" : "MMM d, yyyy", CultureInfo.InvariantCulture),
        };
        return $"{day} at {Clock(here)}";
    }

    /// <summary><see cref="Said"/> where it stands alone, as a value in the window: "Today at 9:05 PM".</summary>
    public static string Alone(DateTime at, DateTime now)
    {
        var said = Said(at, now);
        return char.ToUpperInvariant(said[0]) + said[1..];
    }

    /// <summary><see cref="Said"/> after a verb: a date takes "on", and "today" and "yesterday" stand as they are.</summary>
    public static string On(DateTime at, DateTime now) => Days(at, now) < 2 ? Said(at, now) : "on " + Said(at, now);

    /// <summary>A moment still to come: "today at 11:00 PM", "tomorrow at 11:00 PM", "Dec 7 at 11:00 PM". Unlike
    /// <see cref="Said"/> it takes a later day as that day.</summary>
    public static string Ahead(DateTime at, DateTime now)
    {
        var here = Here(at);
        var day = (here.Date - Here(now).Date).Days switch
        {
            0 => "today",
            1 => "tomorrow",
            -1 => "yesterday",
            _ => here.ToString(here.Year == Here(now).Year ? "MMM d" : "MMM d, yyyy", CultureInfo.InvariantCulture),
        };
        return $"{day} at {Clock(here)}";
    }

    /// <summary><see cref="Ahead"/> where it stands alone: "Tomorrow at 11:00 PM".</summary>
    public static string AheadAlone(DateTime at, DateTime now)
    {
        var ahead = Ahead(at, now);
        return char.ToUpperInvariant(ahead[0]) + ahead[1..];
    }

    /// <summary><see cref="Ahead"/> after a verb: a date takes "on", a named day stands as it is.</summary>
    public static string AheadOn(DateTime at, DateTime now)
        => Math.Abs((Here(at).Date - Here(now).Date).Days) < 2 ? Ahead(at, now) : "on " + Ahead(at, now);

    /// <summary>The time alone, for a sentence that names its day already: "9:05 PM".</summary>
    public static string Time(DateTime at) => Clock(Here(at));

    /// <summary>For words that are kept and read on a later day, as a note is: the date always, "Dec 3 at 2:05 PM".</summary>
    public static string Kept(DateTime at)
    {
        var here = Here(at);
        return $"{here.ToString("MMM d", CultureInfo.InvariantCulture)} at {Clock(here)}";
    }

    /// <summary>The exact form, for the diagnostic log only.</summary>
    public static string Logged(DateTime at) => Here(at).ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture);
}
