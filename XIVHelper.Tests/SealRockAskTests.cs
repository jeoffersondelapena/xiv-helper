using XIVHelper.Pvp;
using Xunit;

namespace XIVHelper.Tests;

public class SealRockAskTests
{
    private static readonly DateTime Start = new(2026, 12, 4, 6, 0, 0, DateTimeKind.Utc);
    private static readonly ProgressSlot Waiting = new(true, false, 0, 0, 0);

    private static DateTime T(double seconds) => Start.AddSeconds(seconds);

    private static ProgressSlot Loaded(uint count, uint achievement = SealRock.Achievement, uint max = 100) => new(false, true, achievement, count, max);

    private static void Taken(int count, int of, (int Count, int Of)? answer) => Assert.Equal<(int, int)?>((count, of), answer);

    [Fact]
    public void Nothing_is_asked_until_the_page_is_on_screen_and_then_once()
    {
        var ask = new SealRockAsk();
        for (var second = 0; second < 60; second++) Assert.False(ask.Start(T(second), watched: false, ready: true));
        Assert.False(ask.Out);
        Assert.True(ask.Start(T(60), watched: true, ready: true));
        Assert.True(ask.Out);
        // the question is out: no second one
        Assert.False(ask.Start(T(70), true, true));
        Assert.Null(ask.Answer(T(60), Waiting));
        Taken(37, 100, ask.Answer(T(60.4), Loaded(37)));
        Assert.False(ask.Out);
        Assert.False(ask.Busy);
        Assert.Null(ask.Failed);
        // answered: the page staying open asks nothing more
        for (var later = 61; later < 4000; later += 7) Assert.False(ask.Start(T(later), true, true));
    }

    [Fact]
    public void What_the_game_held_from_an_earlier_question_is_not_taken_for_the_answer()
    {
        var ask = new SealRockAsk();
        Assert.True(ask.Start(T(0), true, true));
        // still the count of a question asked before this one
        Assert.Null(ask.Answer(T(0), Loaded(36)));
        Assert.Null(ask.Answer(T(0.1), Loaded(36)));
        Assert.True(ask.Out);
        Assert.Null(ask.Answer(T(0.2), Waiting));
        Taken(37, 100, ask.Answer(T(0.5), Loaded(37)));
    }

    [Fact]
    public void An_answer_about_another_achievement_is_not_the_count_and_the_question_is_asked_once_more()
    {
        var ask = new SealRockAsk();
        ask.Start(T(0), true, true);
        Assert.Null(ask.Answer(T(0), Waiting));
        // the Achievements window asked about another one meanwhile
        Assert.Null(ask.Answer(T(1), Loaded(12, achievement: 1369)));
        Assert.Null(ask.Answer(T(14.9), Loaded(12, achievement: 1369)));
        Assert.True(ask.Out);
        Assert.Null(ask.Answer(T(15), Loaded(12, achievement: 1369)));
        Assert.False(ask.Out);
        // not said yet: the page still reads as busy, and with it on screen the second question goes out
        Assert.Null(ask.Failed);
        Assert.True(ask.Busy);
        Assert.False(ask.Start(T(15), watched: false, ready: true));
        Assert.True(ask.Start(T(15), true, true));
        Assert.Null(ask.Answer(T(15), Waiting));
        Taken(37, 100, ask.Answer(T(15.5), Loaded(37)));
        Assert.False(ask.Busy);
        Assert.Null(ask.Failed);
    }

    [Fact]
    public void A_game_that_does_not_answer_twice_is_said_and_asked_again_only_by_a_press()
    {
        var ask = new SealRockAsk();
        ask.Start(T(0), true, true);
        for (var second = 0; second <= 15; second++) Assert.Null(ask.Answer(T(second), Waiting));
        Assert.Null(ask.Failed);
        Assert.True(ask.Start(T(16), true, true));
        for (var second = 16; second < 31; second++) Assert.Null(ask.Answer(T(second), Waiting));
        Assert.True(ask.Out);
        Assert.Null(ask.Answer(T(31), Waiting));
        Assert.False(ask.Out);
        Assert.False(ask.Busy);
        Assert.Equal("the game did not answer; Refresh asks again", ask.Failed);
        // one that comes after all is not taken: no question is out
        Assert.Null(ask.Answer(T(32), Loaded(37)));
        // the page staying open asks nothing more
        for (var later = 33; later < 600; later += 7) Assert.False(ask.Start(T(later), true, true));
        // a press starts over, with a second try of its own
        Assert.True(ask.Press());
        Assert.True(ask.Start(T(600), true, true));
        Assert.Null(ask.Failed);
        Assert.Null(ask.Answer(T(600), Waiting));
        Assert.Null(ask.Answer(T(615), Waiting));
        Assert.Null(ask.Failed);
        Assert.True(ask.Start(T(616), true, true));
        Assert.Null(ask.Answer(T(616), Waiting));
        Assert.Null(ask.Answer(T(631), Waiting));
        Assert.Equal(SealRockAsk.NoAnswer, ask.Failed);
    }

    [Fact]
    public void A_question_that_went_unanswered_before_a_match_does_not_cost_the_next_one_its_second_try()
    {
        var ask = new SealRockAsk();
        ask.Start(T(0), true, true);
        ask.Answer(T(0), Waiting);
        // unanswered, and the page is closed before the second question goes out
        Assert.Null(ask.Answer(T(15), Waiting));
        ask.MatchEnded();
        Assert.True(ask.Start(T(900), true, true));
        ask.Answer(T(900), Waiting);
        Assert.Null(ask.Answer(T(915), Waiting));
        Assert.Null(ask.Failed);
        Assert.True(ask.Start(T(916), true, true));
    }

    [Fact]
    public void A_press_asks_again_once_five_seconds_have_passed_since_the_last_question()
    {
        var ask = new SealRockAsk();
        ask.Start(T(0), true, true);
        // while a question is out a press is not taken
        Assert.False(ask.Press());
        ask.Answer(T(0), Waiting);
        Taken(37, 100, ask.Answer(T(1), Loaded(37)));
        Assert.True(ask.Press());
        Assert.True(ask.Busy);
        // pressed already
        Assert.False(ask.Press());
        Assert.False(ask.Start(T(4.9), true, true));
        Assert.True(ask.Start(T(5), true, true));
        ask.Answer(T(5), Waiting);
        Taken(38, 100, ask.Answer(T(5.3), Loaded(38)));
        Assert.False(ask.Busy);
        // pressed as the page is left: the question goes out all the same
        Assert.True(ask.Press());
        Assert.True(ask.Start(T(20), watched: false, ready: true));
    }

    [Fact]
    public void A_press_made_while_a_second_try_is_due_starts_over()
    {
        var ask = new SealRockAsk();
        ask.Start(T(0), true, true);
        ask.Answer(T(0), Waiting);
        Assert.Null(ask.Answer(T(15), Waiting));
        // the page was left before the second try went out; Refresh is pressed on the way back
        Assert.True(ask.Press());
        Assert.True(ask.Start(T(20), watched: false, ready: true));
        ask.Answer(T(20), Waiting);
        Assert.Null(ask.Answer(T(35), Waiting));
        Assert.Null(ask.Failed);
        Assert.True(ask.Start(T(41), true, true));
    }

    [Fact]
    public void After_a_seal_rock_match_the_count_is_asked_again_once_the_page_is_on_screen()
    {
        var ask = new SealRockAsk();
        ask.Start(T(0), true, true);
        ask.Answer(T(0), Waiting);
        Taken(37, 100, ask.Answer(T(1), Loaded(37)));
        ask.MatchEnded();
        Assert.True(ask.Busy);
        Assert.False(ask.Start(T(600), watched: false, ready: true));
        // the zone after the match is still loading
        Assert.False(ask.Start(T(601), watched: true, ready: false));
        Assert.True(ask.Start(T(602), watched: true, ready: true));
        ask.Answer(T(602), Waiting);
        Taken(38, 100, ask.Answer(T(603), Loaded(38)));
        Assert.False(ask.Start(T(700), true, true));
    }

    [Fact]
    public void A_login_drops_the_question_that_is_out_and_asks_anew_ten_seconds_on()
    {
        var ask = new SealRockAsk();
        ask.Start(T(0), true, true);
        ask.Answer(T(0), Waiting);
        ask.Reset(T(100));
        Assert.False(ask.Out);
        // the answer to the character before is not this one's count
        Assert.Null(ask.Answer(T(101), Loaded(37)));
        Assert.True(ask.Busy);
        // the login's own requests go first
        Assert.False(ask.Start(T(109.9), true, true));
        Assert.True(ask.Start(T(110), true, true));
        Assert.Null(ask.Answer(T(110), Loaded(37)));
        Assert.Null(ask.Answer(T(110.1), Waiting));
        Taken(4, 100, ask.Answer(T(110.5), Loaded(4)));
    }

    [Fact]
    public void A_press_in_the_seconds_after_a_login_waits_for_them_too()
    {
        var ask = new SealRockAsk();
        ask.Reset(T(100));
        Assert.True(ask.Press());
        Assert.True(ask.Busy);
        Assert.False(ask.Start(T(105), true, true));
        Assert.True(ask.Start(T(110), true, true));
    }

    [Fact]
    public void A_game_call_that_fails_ends_the_asking_for_the_session()
    {
        var ask = new SealRockAsk();
        ask.Start(T(0), true, true);
        ask.Broke("EntryPointNotFoundException: no such call.");
        Assert.True(ask.Unavailable);
        Assert.False(ask.Out);
        Assert.False(ask.Busy);
        Assert.Equal("the count cannot be read in this build of the game (EntryPointNotFoundException: no such call)", ask.Failed);
        Assert.False(ask.Press());
        Assert.False(ask.Start(T(100), true, true));
        // a login does not bring it back, and the reason stays
        ask.Reset(T(150));
        ask.MatchEnded();
        Assert.False(ask.Start(T(200), true, true));
        Assert.False(ask.Busy);
        Assert.StartsWith("the count cannot be read", ask.Failed);
    }

    [Fact]
    public void An_answer_without_a_goal_takes_the_achievements_hundred()
    {
        var ask = new SealRockAsk();
        ask.Start(T(0), true, true);
        ask.Answer(T(0), Waiting);
        Taken(37, 100, ask.Answer(T(1), Loaded(37, max: 0)));
    }

    [Fact]
    public void The_page_reads_as_busy_from_its_first_look_until_the_answer()
    {
        var ask = new SealRockAsk();
        // nothing read yet: a question is due
        Assert.True(ask.Busy);
        ask.Start(T(0), true, true);
        Assert.True(ask.Busy);
        ask.Answer(T(0), Waiting);
        Assert.True(ask.Busy);
        ask.Answer(T(1), Loaded(37));
        Assert.False(ask.Busy);
    }
}
