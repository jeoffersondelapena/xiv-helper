using XIVHelper.Pvp;
using Xunit;

namespace XIVHelper.Tests;

public class SealRockTests
{
    private static readonly TimeZoneInfo Ph = TimeZoneInfo.CreateCustomTimeZone("PH", TimeSpan.FromHours(8), "PH", "PH");
    private static readonly TimeZoneInfo East = TimeZoneInfo.CreateCustomTimeZone("East", TimeSpan.FromHours(-5), "East", "East");

    // a moment on a clock in the Philippines, as the UTC moment the plugin works with
    private static DateTime At(int month, int day, int hour, int minute, int second = 0, int year = 2026)
        => new DateTime(year, month, day, hour, minute, second, DateTimeKind.Utc).AddHours(-8);

    // the map of each day a Frontline match was entered on, from the plugin's diagnostic logs; a day begins at 11 PM
    [Theory]
    [InlineData(11, 26, 554u)]
    [InlineData(11, 27, 888u)]
    [InlineData(11, 28, 1313u)]
    [InlineData(11, 29, 431u)]
    [InlineData(12, 1, 888u)]
    [InlineData(12, 2, 1313u)]
    [InlineData(12, 3, 431u)]
    public void The_schedule_has_the_map_of_every_day_the_logs_hold(int month, int day, uint territory)
    {
        foreach (var hours in new[] { 1, 12, 23 })
        {
            var seen = new FrontlineSeen(At(month, day, 23, 0).AddHours(hours), territory);
            Assert.Equal(territory, SealRock.MapAt(seen.At).Territory);
            Assert.True(SealRock.Agrees(seen));
            Assert.True(SealRock.Countable(seen.At));
        }
    }

    [Fact]
    public void The_maps_have_their_names_and_no_other_zone_is_a_frontline_map()
    {
        Assert.Equal("Seal Rock", SealRock.MapName(431));
        Assert.Equal("The Fields of Glory", SealRock.MapName(554));
        Assert.Equal("Onsal Hakair", SealRock.MapName(888));
        Assert.Equal("Worqor Chirteh", SealRock.MapName(1313));
        Assert.Equal("The Borderland Ruins", SealRock.MapName(1273));
        Assert.Null(SealRock.MapName(132));
        Assert.True(SealRock.IsFrontline(1273));
        Assert.False(SealRock.IsFrontline(0));
    }

    [Fact]
    public void The_map_changes_at_eleven_at_night_in_the_philippines()
    {
        Assert.Equal("Worqor Chirteh", SealRock.MapAt(At(12, 3, 22, 59, 59)).Name);
        Assert.Equal("Seal Rock", SealRock.MapAt(At(12, 3, 23, 0)).Name);
        Assert.Equal("Seal Rock", SealRock.MapAt(At(12, 4, 22, 59, 59)).Name);
        Assert.Equal("The Fields of Glory", SealRock.MapAt(At(12, 4, 23, 0)).Name);
        Assert.Equal("Onsal Hakair", SealRock.MapAt(At(12, 5, 23, 0)).Name);
        Assert.Equal("Worqor Chirteh", SealRock.MapAt(At(12, 6, 23, 0)).Name);
        Assert.Equal("Seal Rock", SealRock.MapAt(At(12, 7, 23, 0)).Name);
        // the second half of the round has the Borderland Ruins where the first has the Fields of Glory
        Assert.Equal("The Borderland Ruins", SealRock.MapAt(At(12, 8, 23, 0)).Name);
        Assert.Equal("Onsal Hakair", SealRock.MapAt(At(12, 9, 23, 0)).Name);
        Assert.Equal("Worqor Chirteh", SealRock.MapAt(At(12, 10, 23, 0)).Name);
        Assert.Equal("Seal Rock", SealRock.MapAt(At(12, 11, 23, 0)).Name);
        Assert.Equal("The Fields of Glory", SealRock.MapAt(At(12, 12, 23, 0)).Name);
        Assert.Equal("The Borderland Ruins", SealRock.MapAt(At(11, 30, 23, 0)).Name);
        Assert.True(SealRock.Agrees(new FrontlineSeen(At(12, 9, 12, 0), 1273)));
        Assert.True(SealRock.IsOn(At(12, 4, 12, 0)));
        Assert.False(SealRock.IsOn(At(12, 5, 12, 0)));
    }

    // ContentCloseCycle: slots of 86400 s from 1517065200, eight to a round, and the slots each duty is open in
    [Fact]
    public void Every_map_is_open_in_the_slots_the_games_table_gives_it()
    {
        var slots = new Dictionary<uint, int[]> { [431] = [0, 4], [554] = [1], [888] = [2, 6], [1313] = [3, 7], [1273] = [5] };
        var epoch = DateTimeOffset.FromUnixTimeSeconds(1517065200).UtcDateTime;
        Assert.Equal(epoch, SealRock.Epoch);
        Assert.Equal(new DateTime(2018, 1, 27, 15, 0, 0, DateTimeKind.Utc), epoch);
        for (var day = 0; day < 4000; day++)
        {
            var open = SealRock.MapAt(epoch.AddDays(day).AddHours(7)).Territory;
            Assert.Contains(day % 8, slots[open]);
            Assert.Equal(open, SealRock.MapOn(day).Territory);
        }
    }

    [Fact]
    public void The_Fields_of_Glory_and_the_Borderland_Ruins_take_turns_after_Seal_Rock()
    {
        var after = new List<string>();
        for (var days = 0; days < 80; days += 4) after.Add(SealRock.MapAt(At(12, 5, 12, 0).AddDays(days)).Name);
        Assert.Equal(Enumerable.Range(0, 20).Select(turn => turn % 2 == 0 ? "The Fields of Glory" : "The Borderland Ruins"), after);
    }

    [Fact]
    public void Seal_Rock_comes_every_fourth_day_before_and_after_the_day_it_was_seen()
    {
        for (var days = -400; days <= 400; days++)
            Assert.Equal(days % 4 == 0, SealRock.IsOn(At(12, 4, 12, 0).AddDays(days)));
    }

    [Fact]
    public void The_turn_is_the_running_seal_rock_day_or_else_the_next_one()
    {
        Assert.Equal((At(12, 3, 23, 0), At(12, 4, 23, 0)), SealRock.Turn(At(12, 3, 23, 0)));
        Assert.Equal((At(12, 3, 23, 0), At(12, 4, 23, 0)), SealRock.Turn(At(12, 4, 22, 59, 59)));
        Assert.Equal((At(12, 7, 23, 0), At(12, 8, 23, 0)), SealRock.Turn(At(12, 4, 23, 0)));
        Assert.Equal((At(12, 7, 23, 0), At(12, 8, 23, 0)), SealRock.Turn(At(12, 7, 22, 59)));
        Assert.Equal((At(11, 29, 23, 0), At(11, 30, 23, 0)), SealRock.Turn(At(11, 28, 9, 0)));
    }

    [Theory]
    [InlineData(2, 5, 40, 0, "2 days 5 hours")]
    [InlineData(2, 0, 40, 0, "2 days")]
    [InlineData(1, 1, 0, 0, "1 day 1 hour")]
    [InlineData(1, 0, 0, 0, "1 day")]
    [InlineData(0, 5, 12, 59, "5 hours 12 minutes")]
    [InlineData(0, 1, 1, 0, "1 hour 1 minute")]
    [InlineData(0, 2, 0, 30, "2 hours")]
    [InlineData(0, 0, 12, 0, "12 minutes")]
    [InlineData(0, 0, 1, 0, "1 minute")]
    [InlineData(0, 0, 0, 59, "less than a minute")]
    [InlineData(0, 0, 0, 0, "less than a minute")]
    public void A_span_is_said_in_its_two_largest_units(int days, int hours, int minutes, int seconds, string said)
        => Assert.Equal(said, SealRock.Long(new TimeSpan(days, hours, minutes, seconds)));

    [Fact]
    public void On_a_seal_rock_day_the_page_says_so_and_until_when()
    {
        var now = At(12, 4, 14, 0);
        Assert.Equal("On now", SealRock.State(now));
        Assert.Equal("Until today at 11:00 PM, 9 hours left.", SealRock.StateUnder(now, Ph));
        Assert.Equal("Dec 7 at 11:00 PM", SealRock.Again(now, Ph));
        // its first hour belongs to the evening before
        Assert.Equal("On now", SealRock.State(At(12, 3, 23, 30)));
        Assert.Equal("Until tomorrow at 11:00 PM, 23 hours 30 minutes left.", SealRock.StateUnder(At(12, 3, 23, 30), Ph));
        Assert.Equal("Until today at 11:00 PM, less than a minute left.", SealRock.StateUnder(At(12, 4, 22, 59, 30), Ph));
    }

    [Fact]
    public void On_another_day_the_page_says_how_long_until_it_starts()
    {
        var now = At(12, 5, 10, 0);
        Assert.Equal("In 2 days 13 hours", SealRock.State(now));
        Assert.Equal("Starts on Dec 7 at 11:00 PM.", SealRock.StateUnder(now, Ph));
        Assert.Equal("Dec 11 at 11:00 PM", SealRock.Again(now, Ph));
        Assert.Equal("In 23 hours 30 minutes", SealRock.State(At(12, 6, 23, 30)));
        Assert.Equal("Starts tomorrow at 11:00 PM.", SealRock.StateUnder(At(12, 6, 23, 30), Ph));
        Assert.Equal("In 13 hours", SealRock.State(At(12, 7, 10, 0)));
        Assert.Equal("Starts today at 11:00 PM.", SealRock.StateUnder(At(12, 7, 10, 0), Ph));
        Assert.Equal("In less than a minute", SealRock.State(At(12, 7, 22, 59, 30)));
    }

    [Fact]
    public void A_day_in_another_year_is_said_with_its_year()
    {
        // on from Dec 31 at 11 PM
        var now = At(12, 31, 23, 30);
        Assert.Equal("On now", SealRock.State(now));
        Assert.Equal("Until tomorrow at 11:00 PM, 23 hours 30 minutes left.", SealRock.StateUnder(now, Ph));
        Assert.Equal("Jan 4, 2027 at 11:00 PM", SealRock.Again(now, Ph));
        // a year on it ends on Dec 31 at 11 PM
        var after = At(12, 31, 23, 30, year: 2027);
        Assert.Equal("In 2 days 23 hours", SealRock.State(after));
        Assert.Equal("Starts on Jan 3, 2028 at 11:00 PM.", SealRock.StateUnder(after, Ph));
    }

    [Fact]
    public void The_coming_days_list_today_and_each_change_with_its_map()
    {
        Assert.Equal(new[]
        {
            ("Now", "The Fields of Glory"),
            ("Today at 11:00 PM", "Onsal Hakair"),
            ("Tomorrow at 11:00 PM", "Worqor Chirteh"),
            ("Dec 7 at 11:00 PM", "Seal Rock"),
            ("Dec 8 at 11:00 PM", "The Borderland Ruins"),
            ("Dec 9 at 11:00 PM", "Onsal Hakair"),
            ("Dec 10 at 11:00 PM", "Worqor Chirteh"),
            ("Dec 11 at 11:00 PM", "Seal Rock"),
            ("Dec 12 at 11:00 PM", "The Fields of Glory"),
        }, SealRock.Coming(At(12, 5, 10, 0), Ph, SealRock.Cycle.Count));
        // half an hour after a change, the next one is tomorrow's
        Assert.Equal(new[] { ("Now", "The Fields of Glory"), ("Tomorrow at 11:00 PM", "Onsal Hakair") }, SealRock.Coming(At(12, 4, 23, 30), Ph, 1));
        Assert.Equal(new[] { ("Now", "Seal Rock") }, SealRock.Coming(At(12, 4, 12, 0), Ph, 0));
    }

    [Fact]
    public void The_hour_of_the_change_is_said_on_the_players_clock()
    {
        var now = At(12, 5, 10, 0);
        Assert.Equal("11:00 PM", SealRock.ChangeTime(now, Ph));
        Assert.Equal("3:00 PM", SealRock.ChangeTime(now, TimeZoneInfo.Utc));
        Assert.Equal("10:00 AM", SealRock.ChangeTime(now, East));
    }

    [Fact]
    public void Where_clocks_go_forward_in_summer_the_change_is_an_hour_later_then()
    {
        // an hour ahead of UTC from the last Sunday of March to the last Sunday of October
        var summer = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(new DateTime(2000, 1, 1), new DateTime(2100, 1, 1), TimeSpan.FromHours(1),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 1, 0, 0), 3, 5, DayOfWeek.Sunday),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 10, 5, DayOfWeek.Sunday));
        var zone = TimeZoneInfo.CreateCustomTimeZone("West", TimeSpan.Zero, "West", "West", "West summer", new[] { summer });
        var winter = new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);
        var july = new DateTime(2027, 7, 5, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal("3:00 PM", SealRock.ChangeTime(winter, zone));
        Assert.Equal("4:00 PM", SealRock.ChangeTime(july, zone));
        // as the rows of the coming days have it
        Assert.Equal("Today at 3:00 PM", SealRock.Coming(winter, zone, 1)[1].When);
        Assert.Equal("Today at 4:00 PM", SealRock.Coming(july, zone, 1)[1].When);
    }

    [Fact]
    public void The_words_follow_the_zone_handed_in_and_not_the_computers()
    {
        // 2:00 PM in UTC, 9:00 AM five hours behind it
        var now = At(12, 5, 22, 0);
        Assert.Equal("Starts on Dec 7 at 3:00 PM.", SealRock.StateUnder(now, TimeZoneInfo.Utc));
        Assert.Equal("Starts on Dec 7 at 10:00 AM.", SealRock.StateUnder(now, East));
        Assert.Equal("Dec 11 at 10:00 AM", SealRock.Again(now, East));
        Assert.Equal(("Seal Rock, Dec 3 at 6:30 PM", "The last match checked. Its map is the one this schedule has for that day."),
            SealRock.Entered(new FrontlineSeen(At(12, 4, 2, 30), 431), now, TimeZoneInfo.Utc));
        Assert.Equal("63 to go. Read today at 8:05 AM.", SealRock.WinsUnder(new SealRockWins(37, 100, At(12, 5, 21, 5)), now, East));
        Assert.Equal(new[] { ("Now", "The Fields of Glory"), ("Today at 10:00 AM", "Onsal Hakair"), ("Tomorrow at 10:00 AM", "Worqor Chirteh") },
            SealRock.Coming(now, East, 2));
        Assert.Equal("The game ran The Borderland Ruins today at 8:30 AM where this schedule has The Fields of Glory, so the times here are not to be trusted until the plugin is updated.",
            SealRock.Doubt(new FrontlineSeen(At(12, 5, 21, 30), 1273), now, East));
    }

    [Fact]
    public void The_count_is_said_with_what_is_left_and_when_it_was_read()
    {
        var now = At(12, 4, 21, 30);
        var wins = new SealRockWins(37, 100, At(12, 4, 21, 5));
        Assert.Equal("37 of 100", SealRock.WinsValue(wins));
        Assert.Equal("63 to go. Read today at 9:05 PM.", SealRock.WinsUnder(wins, now, Ph));
        Assert.Equal("1 to go. Read yesterday at 11:40 PM.", SealRock.WinsUnder(new SealRockWins(99, 100, At(12, 3, 23, 40)), now, Ph));
        Assert.Equal("The achievement is done. Read today at 9:05 PM.", SealRock.WinsUnder(new SealRockWins(100, 100, At(12, 4, 21, 5)), now, Ph));
    }

    [Fact]
    public void The_counts_row_says_the_count_or_why_there_is_none()
    {
        var now = At(12, 4, 21, 30);
        var wins = new SealRockWins(37, 100, At(12, 4, 21, 5));
        Assert.Equal(("37 of 100", "63 to go. Read today at 9:05 PM."), SealRock.Count(wins, true, false, null, now, Ph));
        Assert.Equal(("37 of 100", "63 to go. Read today at 9:05 PM. Reading it again."), SealRock.Count(wins, true, true, null, now, Ph));
        Assert.Equal(("37 of 100", "63 to go. Read today at 9:05 PM. A later read failed: the game did not answer; Refresh asks again."),
            SealRock.Count(wins, true, false, SealRockAsk.NoAnswer, now, Ph));
        Assert.Equal(("Reading", "The game is being asked for the achievement's progress."), SealRock.Count(null, true, true, null, now, Ph));
        Assert.Equal(("Not read", "The game did not answer; Refresh asks again."), SealRock.Count(null, true, false, SealRockAsk.NoAnswer, now, Ph));
        Assert.Equal(("Not read", "Refresh asks the game for it."), SealRock.Count(null, true, false, null, now, Ph));
        Assert.Equal(("Not read", "The count is a character's own: log in to read it."), SealRock.Count(null, false, false, null, now, Ph));
        // a reason that ends in a full stop is not given a second one
        Assert.Equal(("Not read", "It broke."), SealRock.Count(null, true, false, "it broke.", now, Ph));
    }

    [Fact]
    public void The_estimate_takes_the_records_share_of_first_places()
    {
        var wins = new SealRockWins(37, 100, At(12, 4, 21, 5));
        Assert.Equal(("About 189 more matches", "First in 40 of 120 Frontline matches on every map (33%)."), SealRock.Estimate(wins, new FrontlineRecord(120, 40))!.Value);
        // a part of a match is a match
        Assert.Equal("About 3 more matches", SealRock.Estimate(new SealRockWins(99, 100, default), new FrontlineRecord(30, 11))!.Value.Value);
        // too short a record, no first place, a record that cannot be, nothing left to win, nothing read
        Assert.Null(SealRock.Estimate(wins, new FrontlineRecord(29, 10)));
        Assert.Null(SealRock.Estimate(wins, new FrontlineRecord(120, 0)));
        Assert.Null(SealRock.Estimate(wins, new FrontlineRecord(30, 31)));
        Assert.Null(SealRock.Estimate(new SealRockWins(100, 100, default), new FrontlineRecord(120, 40)));
        Assert.Null(SealRock.Estimate(null, new FrontlineRecord(120, 40)));
        Assert.Null(SealRock.Estimate(wins, null));
    }

    [Fact]
    public void A_match_entered_around_the_daily_change_is_not_held_against_the_rotation()
    {
        // from five minutes before it
        Assert.True(SealRock.Countable(At(12, 4, 22, 55)));
        Assert.False(SealRock.Countable(At(12, 4, 22, 55, 1)));
        Assert.False(SealRock.Countable(At(12, 4, 22, 59, 59)));
        // to thirty minutes after it
        Assert.False(SealRock.Countable(At(12, 3, 23, 0)));
        Assert.False(SealRock.Countable(At(12, 3, 23, 29, 59)));
        Assert.True(SealRock.Countable(At(12, 3, 23, 30)));
        Assert.True(SealRock.Countable(At(12, 4, 12, 0)));
    }

    [Fact]
    public void A_match_begun_before_the_change_and_entered_after_it_raises_no_doubt()
    {
        var right = new FrontlineSeen(At(12, 4, 2, 30), 431);
        // Seal Rock's day ended at 11 PM; a match still running on it is entered again ten minutes later
        var late = new FrontlineSeen(At(12, 4, 23, 10), 431);
        Assert.False(SealRock.Agrees(late));
        Assert.Equal((right, (FrontlineSeen?)null), SealRock.Keep(late, right, null));
        Assert.Equal(((FrontlineSeen?)null, (FrontlineSeen?)null), SealRock.Keep(late, null, null));
        Assert.Null(SealRock.Doubt(SealRock.Keep(late, right, null).Odd, At(12, 4, 23, 20), Ph));
        // the same zone an hour later is no such match: Seal Rock is then held against the day's own map
        var wrong = new FrontlineSeen(At(12, 5, 0, 10), 431);
        Assert.Equal((wrong, wrong), SealRock.Keep(wrong, right, null));
    }

    [Fact]
    public void An_achievement_the_game_holds_as_done_has_every_win()
    {
        var read = At(12, 4, 21, 5);
        Assert.Equal(new SealRockWins(37, 100, read), SealRock.Counted(37, 100, false, read));
        Assert.Equal(new SealRockWins(100, 100, read), SealRock.Counted(0, 100, true, read));
        Assert.Equal(new SealRockWins(100, 100, read), SealRock.Counted(100, 100, true, read));
        Assert.Equal("The achievement is done. Read today at 9:05 PM.", SealRock.WinsUnder(SealRock.Counted(0, 100, true, read), At(12, 4, 21, 30), Ph));
    }

    [Fact]
    public void A_match_that_is_not_the_rotations_map_is_kept_whatever_is_entered_after_it()
    {
        var right = new FrontlineSeen(At(12, 4, 2, 30), 431);
        var wrong = new FrontlineSeen(At(12, 5, 21, 30), 1273);
        var later = new FrontlineSeen(At(12, 6, 21, 30), 888);
        Assert.True(SealRock.Agrees(right));
        Assert.False(SealRock.Agrees(wrong));
        // a map of the cycle on a day the rotation gives to another
        Assert.False(SealRock.Agrees(new FrontlineSeen(At(12, 5, 21, 30), 431)));
        Assert.Equal((right, (FrontlineSeen?)null), SealRock.Keep(right, null, null));
        Assert.Equal((wrong, wrong), SealRock.Keep(wrong, right, null));
        Assert.Equal((later, wrong), SealRock.Keep(later, wrong, wrong));
        // a newer one takes its place
        var again = new FrontlineSeen(At(12, 7, 21, 30), 1273);
        Assert.Equal((again, again), SealRock.Keep(again, later, wrong));
    }

    [Fact]
    public void Of_two_matches_the_later_one_is_kept_whichever_game_window_entered_it()
    {
        var first = new FrontlineSeen(At(12, 5, 21, 30), 554);
        var second = new FrontlineSeen(At(12, 6, 21, 30), 888);
        Assert.Equal(second, SealRock.Later(first, second));
        Assert.Equal(second, SealRock.Later(second, first));
        Assert.Equal(first, SealRock.Later(first, null));
        Assert.Equal(first, SealRock.Later(null, first));
        Assert.Null(SealRock.Later(null, null));
    }

    [Fact]
    public void The_file_holds_the_last_match_and_the_odd_one_and_reads_back_as_written()
    {
        var seen = new FrontlineSeen(At(12, 6, 21, 30), 888);
        var odd = new FrontlineSeen(At(12, 5, 21, 30), 1273);
        Assert.Equal(new[] { "2026-12-06T13:30:00Z 888", "odd 2026-12-05T13:30:00Z 1273" }, SealRock.SeenLines(seen, odd));
        Assert.Equal((seen, odd), SealRock.ParseSeen(SealRock.SeenLines(seen, odd)));
        Assert.Equal(new[] { "2026-12-06T13:30:00Z 888" }, SealRock.SeenLines(seen, null));
        Assert.Equal((seen, (FrontlineSeen?)null), SealRock.ParseSeen(SealRock.SeenLines(seen, null)));
        Assert.Empty(SealRock.SeenLines(null, null));
        Assert.Equal(((FrontlineSeen?)null, (FrontlineSeen?)null), SealRock.ParseSeen(null));
        Assert.Equal(((FrontlineSeen?)null, (FrontlineSeen?)null), SealRock.ParseSeen(Array.Empty<string>()));
    }

    [Fact]
    public void A_line_of_another_shape_is_passed_over()
    {
        var read = SealRock.ParseSeen(new[]
        {
            "", "nonsense", "2026-12-06 13:30 888", "2026-12-06T13:30:00Z 132", "2026-12-06T13:30:00Z -1", "odd nothing",
            "  2026-12-06T13:30:00Z 888  ", "2026-12-07T13:30:00Z 1313",
        });
        // of the lines that read, the first is the one taken
        Assert.Equal((new FrontlineSeen(At(12, 6, 21, 30), 888), (FrontlineSeen?)null), read);
    }

    [Fact]
    public void An_odd_match_the_rotation_now_has_is_dropped_and_a_last_match_it_lacks_is_the_odd_one()
    {
        // written by a build whose rotation did not have Seal Rock on Dec 4; this one has
        var read = SealRock.ParseSeen(new[] { "2026-12-06T13:30:00Z 888", "odd 2026-12-03T18:30:00Z 431" });
        Assert.Equal((new FrontlineSeen(At(12, 6, 21, 30), 888), (FrontlineSeen?)null), read);
        // written without its odd line
        var wrong = new FrontlineSeen(At(12, 5, 21, 30), 1273);
        Assert.Equal((wrong, wrong), SealRock.ParseSeen(new[] { "2026-12-05T13:30:00Z 1273" }));
    }

    [Fact]
    public void A_match_the_rotation_did_not_have_puts_the_times_in_doubt()
    {
        var now = At(12, 5, 22, 0);
        Assert.Null(SealRock.Doubt(null, now, Ph));
        Assert.Null(SealRock.Doubt(new FrontlineSeen(At(12, 4, 2, 30), 431), now, Ph));
        Assert.Equal("The game ran The Borderland Ruins today at 9:30 PM where this schedule has The Fields of Glory, so the times here are not to be trusted until the plugin is updated.",
            SealRock.Doubt(new FrontlineSeen(At(12, 5, 21, 30), 1273), now, Ph));
        Assert.Equal("The game ran Seal Rock on Dec 1 at 9:30 PM where this schedule has The Borderland Ruins, so the times here are not to be trusted until the plugin is updated.",
            SealRock.Doubt(new FrontlineSeen(At(12, 1, 21, 30), 431), now, Ph));
    }

    [Fact]
    public void The_last_match_entered_is_said_with_whether_the_rotation_had_it()
    {
        var now = At(12, 5, 22, 0);
        Assert.Equal(("No match yet", "The map of each Frontline match you enter is compared with this schedule, except one entered around the daily change."),
            SealRock.Entered(null, now, Ph));
        Assert.Equal(("Seal Rock, yesterday at 2:30 AM", "The last match checked. Its map is the one this schedule has for that day."),
            SealRock.Entered(new FrontlineSeen(At(12, 4, 2, 30), 431), now, Ph));
        Assert.Equal(("The Borderland Ruins, today at 9:30 PM", "The last match checked. This schedule has The Fields of Glory for that day."),
            SealRock.Entered(new FrontlineSeen(At(12, 5, 21, 30), 1273), now, Ph));
    }
}
