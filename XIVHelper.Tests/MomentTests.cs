using Xunit;

namespace XIVHelper.Tests;

public class MomentTests
{
    private static DateTime At(int month, int day, int hour, int minute, int year = 2026) => new(year, month, day, hour, minute, 0, DateTimeKind.Local);

    private static readonly DateTime Now = At(12, 3, 21, 30);

    [Fact]
    public void A_moment_is_said_by_its_day_and_a_twelve_hour_clock()
    {
        Assert.Equal("today at 12:00 AM", Moment.Said(At(12, 3, 0, 0), Now));
        Assert.Equal("today at 12:05 PM", Moment.Said(At(12, 3, 12, 5), Now));
        Assert.Equal("today at 9:05 PM", Moment.Said(At(12, 3, 21, 5), Now));
        Assert.Equal("yesterday at 11:40 PM", Moment.Said(At(12, 2, 23, 40), Now));
        Assert.Equal("Dec 1 at 9:15 AM", Moment.Said(At(12, 1, 9, 15), Now));
        Assert.Equal("Nov 28 at 9:15 PM", Moment.Said(At(11, 28, 21, 15), Now));
        Assert.Equal("Dec 30, 2025 at 9:15 PM", Moment.Said(At(12, 30, 21, 15, 2025), Now));
    }

    [Fact]
    public void The_day_goes_by_the_calendar_and_a_later_moment_is_today()
    {
        // twenty minutes past midnight, last night is yesterday
        Assert.Equal("yesterday at 11:40 PM", Moment.Said(At(12, 2, 23, 40), At(12, 3, 0, 20)));
        Assert.Equal(1, Moment.Days(At(12, 2, 23, 40), At(12, 3, 0, 20)));
        Assert.Equal(0, Moment.Days(At(12, 3, 0, 1), At(12, 3, 23, 59)));
        Assert.Equal(5, Moment.Days(At(11, 28, 21, 15), Now));
        // stamped later than the clock here: never a day that has not come
        Assert.Equal(0, Moment.Days(At(12, 5, 8, 0), Now));
        Assert.Equal("today at 8:00 AM", Moment.Said(At(12, 5, 8, 0), Now));
    }

    [Fact]
    public void After_a_verb_a_date_takes_on_and_a_named_day_does_not()
    {
        Assert.Equal("today at 9:05 PM", Moment.On(At(12, 3, 21, 5), Now));
        Assert.Equal("yesterday at 11:40 PM", Moment.On(At(12, 2, 23, 40), Now));
        Assert.Equal("on Dec 1 at 9:15 AM", Moment.On(At(12, 1, 9, 15), Now));
        Assert.Equal("on Dec 30, 2025 at 9:15 PM", Moment.On(At(12, 30, 21, 15, 2025), Now));
    }

    [Fact]
    public void Alone_it_starts_with_a_capital()
    {
        Assert.Equal("Today at 9:05 PM", Moment.Alone(At(12, 3, 21, 5), Now));
        Assert.Equal("Yesterday at 11:40 PM", Moment.Alone(At(12, 2, 23, 40), Now));
        Assert.Equal("Dec 1 at 9:15 AM", Moment.Alone(At(12, 1, 9, 15), Now));
    }

    [Fact]
    public void A_moment_to_come_is_said_by_its_own_day()
    {
        Assert.Equal("today at 11:00 PM", Moment.Ahead(At(12, 3, 23, 0), Now));
        Assert.Equal("tomorrow at 11:00 PM", Moment.Ahead(At(12, 4, 23, 0), Now));
        Assert.Equal("Dec 5 at 11:00 PM", Moment.Ahead(At(12, 5, 23, 0), Now));
        Assert.Equal("Jan 2, 2027 at 11:00 PM", Moment.Ahead(At(1, 2, 23, 0, 2027), Now));
        // by the calendar: half an hour ahead, across midnight, is tomorrow
        Assert.Equal("tomorrow at 12:10 AM", Moment.Ahead(At(12, 4, 0, 10), At(12, 3, 23, 40)));
        // one that has passed reads as it does elsewhere
        Assert.Equal("today at 9:05 PM", Moment.Ahead(At(12, 3, 21, 5), Now));
        Assert.Equal("yesterday at 11:40 PM", Moment.Ahead(At(12, 2, 23, 40), Now));
        Assert.Equal("Dec 1 at 9:15 AM", Moment.Ahead(At(12, 1, 9, 15), Now));
    }

    [Fact]
    public void A_moment_to_come_takes_a_capital_alone_and_on_before_a_date()
    {
        Assert.Equal("Today at 11:00 PM", Moment.AheadAlone(At(12, 3, 23, 0), Now));
        Assert.Equal("Tomorrow at 11:00 PM", Moment.AheadAlone(At(12, 4, 23, 0), Now));
        Assert.Equal("Dec 5 at 11:00 PM", Moment.AheadAlone(At(12, 5, 23, 0), Now));
        Assert.Equal("today at 11:00 PM", Moment.AheadOn(At(12, 3, 23, 0), Now));
        Assert.Equal("tomorrow at 11:00 PM", Moment.AheadOn(At(12, 4, 23, 0), Now));
        Assert.Equal("yesterday at 11:40 PM", Moment.AheadOn(At(12, 2, 23, 40), Now));
        Assert.Equal("on Dec 5 at 11:00 PM", Moment.AheadOn(At(12, 5, 23, 0), Now));
        Assert.Equal("on Dec 1 at 9:15 AM", Moment.AheadOn(At(12, 1, 9, 15), Now));
    }

    [Fact]
    public void The_time_alone_is_for_a_sentence_that_names_its_day()
    {
        Assert.Equal("9:05 PM", Moment.Time(At(12, 3, 21, 5)));
        Assert.Equal("12:00 AM", Moment.Time(At(1, 1, 0, 0)));
        Assert.Equal("9:05 PM", Moment.Time(At(12, 3, 21, 5).ToUniversalTime()));
    }

    [Fact]
    public void Kept_words_carry_the_date_and_never_today()
    {
        Assert.Equal("Dec 3 at 2:05 PM", Moment.Kept(At(12, 3, 14, 5)));
        Assert.Equal("Nov 13 at 5:40 PM", Moment.Kept(At(11, 13, 17, 40)));
        Assert.Equal("Jan 1 at 12:00 AM", Moment.Kept(At(1, 1, 0, 0)));
    }

    [Fact]
    public void A_time_stamped_in_UTC_is_told_in_this_computers_time_and_one_without_a_zone_as_it_is()
    {
        var stamped = new DateTime(2026, 12, 3, 4, 30, 0, DateTimeKind.Utc);
        var here = stamped.ToLocalTime();
        Assert.Equal("today at " + here.ToString("h:mm tt", System.Globalization.CultureInfo.InvariantCulture), Moment.Said(stamped, stamped.AddMinutes(1)));
        Assert.Equal(here.ToString("MMM d", System.Globalization.CultureInfo.InvariantCulture) + " at " + here.ToString("h:mm tt", System.Globalization.CultureInfo.InvariantCulture), Moment.Kept(stamped));
        Assert.Equal(here.ToString("d MMM yyyy, HH:mm", System.Globalization.CultureInfo.InvariantCulture), Moment.Logged(stamped));
        // a saved setup's time names no zone: it is not shifted
        var plain = new DateTime(2026, 12, 1, 2, 40, 0);
        Assert.Equal("Dec 1 at 2:40 AM", Moment.Kept(plain));
        Assert.Equal("on Dec 1 at 2:40 AM", Moment.On(plain, new DateTime(2026, 12, 3, 9, 0, 0)));
        Assert.Equal("1 Dec 2026, 02:40", Moment.Logged(plain));
    }

    [Fact]
    public void The_logs_form_is_exact()
    {
        Assert.Equal("2 Dec 2026, 23:05", Moment.Logged(At(12, 2, 23, 5)));
        Assert.Equal("30 Dec 2025, 09:15", Moment.Logged(At(12, 30, 9, 15, 2025)));
    }
}
