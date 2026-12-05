using XIVHelper.Ranks;
using Xunit;

namespace XIVHelper.Tests;

public sealed class HelperSettingsTests : IDisposable
{
    private static readonly IReadOnlyList<string> Default = SettingsFile.DefaultOrder;

    private readonly string folder = Path.Combine(Path.GetTempPath(), "xivhelper-settings-" + Guid.NewGuid().ToString("N"));
    private readonly DateTime start = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
    private int writes;

    private string FilePath => Path.Combine(folder, SettingsFile.FileName);

    public void Dispose()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
    }

    // for a write another store must notice: a time of its own, whatever the disk makes of two quick writes
    private void Stamp() => File.SetLastWriteTimeUtc(FilePath, start.AddSeconds(++writes));

    private void Write(string text)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(FilePath, text);
        Stamp();
    }

    // a press on an arrow of the settings page
    private static void Move(SettingsStore store, string id, int step)
    {
        if (SettingsFile.Moved(store.PageOrder, id, step) is { } order) store.Change(current => current with { Pages = order }, "moved");
    }

    [Fact]
    public void Every_page_is_listed_once_and_the_default_order_keeps_sections_together()
    {
        Assert.Equal(new[] { "button", "ranks", "sealrock", "setup", "legs", "settings" }, Default);
        Assert.Equal(Default.Count, Default.Distinct().Count());
        var sections = SettingsFile.Pages.Select(page => page.Section).ToList();
        // a section's name shows wherever the section changes
        Assert.Equal(sections.Distinct().Count(), sections.Where((section, at) => at == 0 || sections[at - 1] != section).Count());
        Assert.All(SettingsFile.Pages, page => Assert.True(page.Label.Length > 0 && page.Section.Length > 0));
    }

    [Fact]
    public void Without_a_file_the_pages_stand_in_the_default_order()
    {
        var store = new SettingsStore(FilePath);
        Assert.Equal(Default, store.PageOrder);
        Assert.Null(store.Error);
        Assert.True(store.Current.RanksInBar);
        Assert.Equal(BarStyle.Letters, store.Current.RanksBar);
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public void A_saved_order_is_kept_and_what_it_does_not_name_joins_its_section()
    {
        Assert.Equal(new[] { "legs", "setup", "button", "ranks", "sealrock", "settings" }, SettingsFile.Order(new[] { "legs" }, Default));
        Assert.Equal(new[] { "settings", "legs", "setup", "ranks", "button", "sealrock" }, SettingsFile.Order(new[] { "settings", "legs", "setup", "ranks", "button" }, Default));
        // a page of another build, a page named twice and a hole in the list
        Assert.Equal(new[] { "setup", "legs", "button", "ranks", "sealrock", "settings" }, SettingsFile.Order(new[] { "gone", "setup", "setup", null!, "button" }, Default));
        Assert.Equal(Default, SettingsFile.Order(null, Default));
        Assert.Equal(Default, SettingsFile.Order(Array.Empty<string>(), Default));
    }

    [Fact]
    public void A_page_moves_one_step_and_stops_at_the_ends()
    {
        Assert.Equal(new[] { "ranks", "button", "sealrock", "setup", "legs", "settings" }, SettingsFile.Moved(Default, "ranks", -1));
        Assert.Equal(new[] { "button", "sealrock", "ranks", "setup", "legs", "settings" }, SettingsFile.Moved(Default, "ranks", 1));
        Assert.Equal(new[] { "button", "ranks", "sealrock", "setup", "settings", "legs" }, SettingsFile.Moved(Default, "settings", -1));
        Assert.Null(SettingsFile.Moved(Default, "button", -1));
        Assert.Null(SettingsFile.Moved(Default, "settings", 1));
        Assert.Null(SettingsFile.Moved(Default, "gone", 1));
        Assert.Null(SettingsFile.Moved(Default, "ranks", 0));
        // the list handed in is left as it was
        Assert.Equal(new[] { "button", "ranks", "sealrock", "setup", "legs", "settings" }, Default);
    }

    [Fact]
    public void A_list_of_pages_is_put_in_an_order_only_when_it_holds_exactly_those_pages()
    {
        var pages = new List<(string Id, int Made)> { ("button", 1), ("ranks", 2), ("sealrock", 3), ("setup", 4), ("legs", 5), ("settings", 6) };
        Assert.True(SettingsFile.Sort(pages, page => page.Id, new[] { "legs", "settings", "button", "sealrock", "setup", "ranks" }));
        Assert.Equal(new[] { ("legs", 5), ("settings", 6), ("button", 1), ("sealrock", 3), ("setup", 4), ("ranks", 2) }, pages);
        Assert.True(SettingsFile.Sort(pages, page => page.Id, Default));
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6 }, pages.Select(page => page.Made));

        // a page short, a page too many, a page twice, an id from elsewhere: the list stays as it is
        var before = pages.ToList();
        Assert.False(SettingsFile.Sort(pages, page => page.Id, new[] { "legs", "settings", "button", "setup", "ranks" }));
        Assert.False(SettingsFile.Sort(pages, page => page.Id, new[] { "legs", "settings", "button", "setup", "ranks", "sealrock", "more" }));
        Assert.False(SettingsFile.Sort(pages, page => page.Id, new[] { "legs", "legs", "button", "setup", "ranks", "sealrock" }));
        Assert.False(SettingsFile.Sort(pages, page => page.Id, new[] { "legs", "settings", "button", "setup", "sealrock", "other" }));
        var twice = new List<(string Id, int Made)> { ("button", 1), ("button", 2) };
        Assert.False(SettingsFile.Sort(twice, page => page.Id, new[] { "button", "ranks" }));
        Assert.Equal(before, pages);
    }

    [Fact]
    public void Whatever_order_is_saved_the_sidebars_list_ends_up_in_it()
    {
        var random = new Random(20261203);
        var sidebar = Default.Select((id, at) => (Id: id, Made: at)).ToList();
        for (var step = 0; step < 300; step++)
        {
            var order = Default.OrderBy(_ => random.Next()).ToList();
            Assert.True(SettingsFile.Sort(sidebar, page => page.Id, order));
            Assert.Equal(order, sidebar.Select(page => page.Id));
            // the pages themselves are the ones that were there
            Assert.Equal(Default.Select((id, at) => (id, at)).OrderBy(page => page.id), sidebar.OrderBy(page => page.Id));
        }
    }

    [Fact]
    public void Arrows_arrange_the_list_and_nothing_is_in_use_until_it_is_saved()
    {
        var store = new SettingsStore(FilePath);
        var raised = 0;
        store.Changed += () => raised++;
        var draft = new OrderDraft();
        Assert.False(draft.Unsaved(store.PageOrder));
        Assert.True(draft.Move(store.PageOrder, "legs", -1));
        Assert.True(draft.Move(store.PageOrder, "legs", -1));
        // the list shows the new order; the sidebar's order and the file do not know of it
        Assert.Equal(new[] { "button", "ranks", "legs", "sealrock", "setup", "settings" }, draft.Shown(store.PageOrder));
        Assert.True(draft.Unsaved(store.PageOrder));
        Assert.Equal(Default, store.PageOrder);
        Assert.Equal(0, raised);
        Assert.False(File.Exists(FilePath));
        Assert.Equal(Default, new SettingsStore(FilePath).PageOrder);

        Assert.Equal(OrderSave.Saved, draft.Save(store));
        Assert.Equal(new[] { "button", "ranks", "legs", "sealrock", "setup", "settings" }, store.PageOrder);
        Assert.Equal(1, raised);
        Assert.False(draft.Any);
        Assert.False(draft.Unsaved(store.PageOrder));
        Assert.Equal(store.PageOrder, draft.Shown(store.PageOrder));
        Assert.Equal(store.PageOrder, new SettingsStore(FilePath).PageOrder);
        // with nothing arranged a press on Save changes nothing
        Assert.Equal(OrderSave.Nothing, draft.Save(store));
        Assert.Equal(1, raised);
    }

    [Fact]
    public void An_arranged_order_that_is_dropped_leaves_the_saved_one_as_it_was()
    {
        var store = new SettingsStore(FilePath);
        Move(store, "settings", -1);
        var saved = store.PageOrder;
        var draft = new OrderDraft();
        draft.Move(saved, "button", 1);
        draft.Move(saved, "button", 1);
        Assert.True(draft.Unsaved(saved));
        // what Discard does; the page and the window call the same when they are left
        draft.Drop();
        Assert.False(draft.Any);
        Assert.Equal(saved, draft.Shown(saved));
        Assert.False(draft.Unsaved(saved));
        Assert.Equal(new[] { "button", "ranks", "sealrock", "setup", "settings", "legs" }, store.PageOrder);
        Assert.Equal(store.PageOrder, new SettingsStore(FilePath).PageOrder);
    }

    [Fact]
    public void An_order_arranged_back_to_the_saved_one_leaves_nothing_to_save()
    {
        var draft = new OrderDraft();
        Assert.True(draft.Move(Default, "ranks", 1));
        Assert.True(draft.Unsaved(Default));
        Assert.True(draft.Move(Default, "ranks", -1));
        Assert.False(draft.Unsaved(Default));
        Assert.False(draft.Any);
        // at an end of the list, or for a page that is not there, nothing moves and nothing is begun
        Assert.False(draft.Move(Default, "button", -1));
        Assert.False(draft.Move(Default, "settings", 1));
        Assert.False(draft.Move(Default, "gone", 1));
        Assert.False(draft.Any);
        Assert.Equal(Default, draft.Shown(Default));
    }

    [Fact]
    public void An_order_arranged_before_another_was_saved_elsewhere_is_not_shown_any_more()
    {
        var first = new SettingsStore(FilePath);
        var second = new SettingsStore(FilePath);
        var draft = new OrderDraft();
        draft.Move(second.PageOrder, "legs", -1);
        Assert.False(draft.Stale(second.PageOrder));
        // the other game window saves an order of its own
        Move(first, "settings", -1);
        Stamp();
        second.Follow(start.AddHours(1));
        var saved = second.PageOrder;
        Assert.True(draft.Stale(saved));
        Assert.Equal(new[] { "button", "ranks", "sealrock", "setup", "settings", "legs" }, draft.Shown(saved));
        Assert.False(draft.Unsaved(saved));
        // a press on Save in that state saves nothing over the other window's order
        Assert.Equal(OrderSave.Superseded, draft.Save(second));
        Assert.False(draft.Any);
        Assert.Equal(new[] { "button", "ranks", "sealrock", "setup", "settings", "legs" }, new SettingsStore(FilePath).PageOrder);
        // a move made now starts from the order that is saved now
        draft.Move(saved, "button", 1);
        Assert.False(draft.Stale(saved));
        Assert.Equal(new[] { "ranks", "button", "sealrock", "setup", "settings", "legs" }, draft.Shown(saved));
    }

    [Fact]
    public void A_save_pressed_before_this_window_saw_the_other_windows_order_does_not_write_over_it()
    {
        var first = new SettingsStore(FilePath);
        var second = new SettingsStore(FilePath);
        var draft = new OrderDraft();
        draft.Move(second.PageOrder, "legs", -1);
        // the other window saves; this one has not looked at the file since
        Move(first, "settings", -1);
        Stamp();
        Assert.Equal(Default, second.PageOrder);
        Assert.True(draft.Unsaved(second.PageOrder));
        var raised = 0;
        second.Changed += () => raised++;
        Assert.Equal(OrderSave.Superseded, draft.Save(second));
        // the list and the sidebar now have the other window's order, and the file still does
        Assert.Equal(1, raised);
        Assert.Equal(new[] { "button", "ranks", "sealrock", "setup", "settings", "legs" }, second.PageOrder);
        Assert.Equal(second.PageOrder, draft.Shown(second.PageOrder));
        Assert.Equal(second.PageOrder, new SettingsStore(FilePath).PageOrder);
    }

    [Fact]
    public void A_save_says_it_was_overtaken_also_when_the_window_dropped_the_draft_first()
    {
        var first = new SettingsStore(FilePath);
        var second = new SettingsStore(FilePath);
        var draft = new OrderDraft();
        // as the window does when the store reports a change
        second.Changed += () =>
        {
            if (draft.Stale(second.PageOrder)) draft.Drop();
        };
        draft.Move(second.PageOrder, "legs", -1);
        Move(first, "settings", -1);
        Stamp();
        Assert.Equal(OrderSave.Superseded, draft.Save(second));
        Assert.False(draft.Any);
        Assert.Equal(new[] { "button", "ranks", "sealrock", "setup", "settings", "legs" }, new SettingsStore(FilePath).PageOrder);
        // nothing arranged and nothing new on disk: a press is nothing
        Assert.Equal(OrderSave.Nothing, draft.Save(second));
    }

    [Fact]
    public void Whatever_is_pressed_only_a_save_changes_the_sidebar_and_it_then_matches_the_list()
    {
        var random = new Random(20261203);
        var store = new SettingsStore(FilePath);
        var draft = new OrderDraft();
        var sidebar = Default.ToList();
        var list = Default.ToList();
        var (saves, drops, moves) = (0, 0, 0);
        for (var step = 0; step < 800; step++)
        {
            var before = store.PageOrder;
            switch (random.Next(10))
            {
                case 0:
                    Assert.Equal(list.SequenceEqual(sidebar) ? OrderSave.Nothing : OrderSave.Saved, draft.Save(store));
                    sidebar = list.ToList();
                    saves++;
                    break;
                case 1:
                    draft.Drop();
                    list = sidebar.ToList();
                    drops++;
                    break;
                default:
                    var id = Default[random.Next(Default.Count)];
                    var direction = random.Next(2) == 0 ? -1 : 1;
                    var (at, to) = (list.IndexOf(id), list.IndexOf(id) + direction);
                    var can = to >= 0 && to < list.Count;
                    if (can) (list[at], list[to]) = (list[to], list[at]);
                    Assert.Equal(can, draft.Move(store.PageOrder, id, direction));
                    // an arrow never reaches the saved order
                    Assert.Equal(before, store.PageOrder);
                    moves++;
                    break;
            }
            Assert.Equal(sidebar, store.PageOrder);
            Assert.Equal(list, draft.Shown(store.PageOrder));
            Assert.Equal(!list.SequenceEqual(sidebar), draft.Unsaved(store.PageOrder));
            if (step % 40 == 0) Assert.Equal(sidebar, new SettingsStore(FilePath).PageOrder);
        }
        Assert.True(saves > 40 && drops > 40 && moves > 500, $"{saves} saves, {drops} drops, {moves} moves");
    }

    [Fact]
    public void A_move_is_written_and_a_window_opened_later_shows_it()
    {
        var store = new SettingsStore(FilePath);
        var raised = 0;
        store.Changed += () => raised++;
        for (var step = 0; step < 4; step++) Move(store, "legs", -1);
        Assert.Equal(new[] { "legs", "button", "ranks", "sealrock", "setup", "settings" }, store.PageOrder);
        Assert.Equal(4, raised);
        Assert.Equal(store.PageOrder, new SettingsStore(FilePath).PageOrder);
        // the draft a write goes through is not left beside the file
        Assert.Equal(new[] { FilePath }, Directory.GetFiles(folder));
    }

    [Fact]
    public void A_store_does_not_read_its_own_writes_back()
    {
        var said = new List<string>();
        var store = new SettingsStore(FilePath, said.Add);
        Move(store, "legs", -1);
        Move(store, "legs", -1);
        store.Change(current => current with { RanksInBar = false }, "off");
        store.Follow(start.AddHours(1));
        store.Follow(start.AddHours(2));
        Assert.Equal(new[] { "settings: moved", "settings: moved", "settings: off" }, said.Skip(1));
        Assert.StartsWith("settings: pages button, ranks, sealrock, setup, legs, settings; ranks in the bar on, Letters; Frontline targets by job off (at load)", said[0]);
        // another writer is read before the next change, and said
        File.WriteAllText(FilePath, SettingsFile.ToJson(new HelperSettings { Pages = new List<string> { "settings" } }));
        Stamp();
        store.Change(current => current with { RanksBar = BarStyle.Colours }, "style");
        Assert.Equal("settings: pages settings, button, ranks, sealrock, setup, legs; ranks in the bar on, Letters; Frontline targets by job off (before a change)", said[^2]);
        Assert.Equal("settings: style", said[^1]);
        Assert.Equal(new[] { "settings", "button", "ranks", "sealrock", "setup", "legs" }, store.PageOrder);
        Assert.Equal(BarStyle.Colours, new SettingsStore(FilePath).Current.RanksBar);
    }

    [Fact]
    public void Whatever_is_pressed_the_sidebar_holds_every_page_once_in_the_order_the_presses_give()
    {
        var random = new Random(20261202);
        var store = new SettingsStore(FilePath);
        var expected = Default.ToList();
        var (moved, stayed, reset) = (0, 0, 0);
        for (var step = 0; step < 600; step++)
        {
            if (random.Next(40) == 0)
            {
                store.Change(current => current with { Pages = SettingsFile.DefaultOrder.ToList() }, "put back");
                expected = Default.ToList();
                reset++;
            }
            else
            {
                var id = Default[random.Next(Default.Count)];
                var direction = random.Next(2) == 0 ? -1 : 1;
                var (at, to) = (expected.IndexOf(id), expected.IndexOf(id) + direction);
                if (to >= 0 && to < expected.Count)
                {
                    (expected[at], expected[to]) = (expected[to], expected[at]);
                    moved++;
                }
                else stayed++;
                Move(store, id, direction);
            }
            Assert.Equal(expected, store.PageOrder);
            Assert.Equal(Default.OrderBy(id => id), store.PageOrder.OrderBy(id => id));
            if (step % 25 == 0) Assert.Equal(expected, new SettingsStore(FilePath).PageOrder);
        }
        Assert.Equal(expected, new SettingsStore(FilePath).PageOrder);
        Assert.True(moved > 300 && stayed > 50 && reset > 5, $"{moved} moves, {stayed} at an end, {reset} put back");
    }

    [Fact]
    public void A_second_game_window_keeps_what_the_first_one_changed()
    {
        var first = new SettingsStore(FilePath);
        var second = new SettingsStore(FilePath);
        Move(first, "legs", -1);
        Stamp();
        // the second window still holds the default order in memory
        second.Change(current => current with { RanksBar = BarStyle.Colours }, "style");
        var fresh = new SettingsStore(FilePath);
        Assert.Equal(new[] { "button", "ranks", "sealrock", "legs", "setup", "settings" }, fresh.PageOrder);
        Assert.Equal(BarStyle.Colours, fresh.Current.RanksBar);
        Assert.Equal(fresh.PageOrder, second.PageOrder);
    }

    [Fact]
    public void A_window_follows_the_file_a_few_seconds_after_it_changes()
    {
        var first = new SettingsStore(FilePath);
        var second = new SettingsStore(FilePath);
        var raised = 0;
        second.Changed += () => raised++;
        var now = start.AddHours(1);
        second.Follow(now);
        Move(first, "settings", -1);
        Stamp();
        // asked again too soon: the file is not looked at
        second.Follow(now.AddSeconds(SettingsStore.FollowSeconds - 1));
        Assert.Equal(0, raised);
        Assert.Equal(Default, second.PageOrder);
        second.Follow(now.AddSeconds(SettingsStore.FollowSeconds));
        Assert.Equal(1, raised);
        Assert.Equal(new[] { "button", "ranks", "sealrock", "setup", "settings", "legs" }, second.PageOrder);
        // unchanged since: nothing to say
        second.Follow(now.AddSeconds(SettingsStore.FollowSeconds * 2));
        Assert.Equal(1, raised);
        // taken away by hand: back to the default
        File.Delete(FilePath);
        second.Follow(now.AddSeconds(SettingsStore.FollowSeconds * 3));
        Assert.Equal(2, raised);
        Assert.Equal(Default, second.PageOrder);
    }

    [Fact]
    public void A_file_that_cannot_be_read_is_said_and_replaced_by_the_next_change()
    {
        Write("{ \"Version\": 1, \"Pages\": [\"legs\"");
        var store = new SettingsStore(FilePath);
        Assert.StartsWith("the settings could not be read (", store.Error);
        Assert.EndsWith("); the defaults are in use, and a change here replaces the file", store.Error);
        Assert.Equal(Default, store.PageOrder);
        Move(store, "legs", -1);
        Assert.Null(store.Error);
        var fresh = new SettingsStore(FilePath);
        Assert.Null(fresh.Error);
        Assert.Equal(new[] { "button", "ranks", "sealrock", "legs", "setup", "settings" }, fresh.PageOrder);
    }

    [Fact]
    public void While_a_file_stays_broken_it_is_read_again_and_nothing_is_said_twice()
    {
        var said = new List<string>();
        Write("{ \"Version\": 1, \"Pages\": [\"legs\"");
        var broken = File.GetLastWriteTimeUtc(FilePath);
        var store = new SettingsStore(FilePath, said.Add);
        var raised = 0;
        store.Changed += () => raised++;
        var now = start.AddHours(1);
        for (var look = 1; look <= 4; look++) store.Follow(now.AddSeconds(SettingsStore.FollowSeconds * look));
        Assert.Equal(0, raised);
        Assert.Single(said);
        // mended by hand without the file's time moving on
        File.WriteAllText(FilePath, SettingsFile.ToJson(new HelperSettings { Pages = new List<string> { "legs" } }));
        File.SetLastWriteTimeUtc(FilePath, broken);
        store.Follow(now.AddSeconds(SettingsStore.FollowSeconds * 5));
        Assert.Equal(1, raised);
        Assert.Null(store.Error);
        Assert.Equal(new[] { "legs", "setup", "button", "ranks", "sealrock", "settings" }, store.PageOrder);
        Assert.EndsWith("(read again after a failure)", said[^1]);
    }

    [Fact]
    public void A_file_that_cannot_be_opened_is_not_written_over()
    {
        Write(SettingsFile.ToJson(new HelperSettings { Pages = new List<string> { "legs", "setup" }, RanksInBar = false }));
        var kept = File.ReadAllText(FilePath);
        File.SetUnixFileMode(FilePath, UnixFileMode.None);
        try
        {
            var store = new SettingsStore(FilePath);
            Assert.StartsWith("the settings could not be opened (", store.Error);
            Assert.EndsWith("a change made meanwhile is not saved", store.Error);
            Assert.Equal(Default, store.PageOrder);
            var raised = 0;
            store.Changed += () => raised++;
            Move(store, "ranks", -1);
            // in use in this window, and said to be unsaved
            Assert.Equal(new[] { "ranks", "button", "sealrock", "setup", "legs", "settings" }, store.PageOrder);
            Assert.StartsWith("the settings could not be opened (", store.Error);
            Assert.Equal(1, raised);
            File.SetUnixFileMode(FilePath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            Assert.Equal(kept, File.ReadAllText(FilePath));
            // once it opens, what it held all along is in use
            store.Follow(start.AddHours(1));
            Assert.Null(store.Error);
            Assert.Equal(new[] { "legs", "setup", "button", "ranks", "sealrock", "settings" }, store.PageOrder);
            Assert.False(store.Current.RanksInBar);
            Assert.Equal(2, raised);
        }
        finally
        {
            File.SetUnixFileMode(FilePath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    [Fact]
    public void A_change_that_cannot_be_written_stays_in_use_and_is_written_with_the_next_one()
    {
        var store = new SettingsStore(FilePath);
        Move(store, "legs", -1);
        var open = File.GetUnixFileMode(folder);
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            Move(store, "legs", -1);
            Assert.StartsWith("the settings could not be written (", store.Error);
            Assert.EndsWith("); the change lasts until the plugin unloads", store.Error);
            Assert.Equal(new[] { "button", "ranks", "legs", "sealrock", "setup", "settings" }, store.PageOrder);
            // the file still holds the first move only, and a look at it does not undo the second
            Assert.Equal(new[] { "button", "ranks", "sealrock", "legs", "setup", "settings" }, new SettingsStore(FilePath).PageOrder);
            var raised = 0;
            store.Changed += () => raised++;
            store.Follow(start.AddHours(1));
            store.Follow(start.AddHours(2));
            Assert.Equal(0, raised);
            Assert.Equal(new[] { "button", "ranks", "legs", "sealrock", "setup", "settings" }, store.PageOrder);
        }
        finally
        {
            File.SetUnixFileMode(folder, open);
        }
        store.Change(current => current with { RanksInBar = false }, "off");
        Assert.Null(store.Error);
        var fresh = new SettingsStore(FilePath);
        Assert.Equal(new[] { "button", "ranks", "legs", "sealrock", "setup", "settings" }, fresh.PageOrder);
        Assert.False(fresh.Current.RanksInBar);
        Assert.Equal(new[] { FilePath }, Directory.GetFiles(folder));
    }

    [Fact]
    public void A_file_that_breaks_after_it_was_read_leaves_what_it_held_in_use_and_the_next_change_mends_it()
    {
        Write(SettingsFile.ToJson(new HelperSettings { Pages = new List<string> { "legs", "setup" }, RanksInBar = false, RanksBar = BarStyle.Colours }));
        var store = new SettingsStore(FilePath);
        var raised = 0;
        store.Changed += () => raised++;
        Write("{ \"Version\": 1, \"Pages\": [\"legs\"");
        store.Follow(start.AddHours(1));
        Assert.EndsWith("); they stay as they were, and a change here replaces the file", store.Error);
        Assert.Equal(new[] { "legs", "setup", "button", "ranks", "sealrock", "settings" }, store.PageOrder);
        Assert.Equal((false, BarStyle.Colours), (store.Current.RanksInBar, store.Current.RanksBar));
        // said once, since the trouble is new, and not again while it lasts
        Assert.Equal(1, raised);
        store.Follow(start.AddHours(2));
        Assert.Equal(1, raised);
        store.Change(current => current with { RanksInBar = true }, "on");
        Assert.Null(store.Error);
        var fresh = new SettingsStore(FilePath);
        Assert.Equal(new[] { "legs", "setup", "button", "ranks", "sealrock", "settings" }, fresh.PageOrder);
        Assert.Equal((true, BarStyle.Colours), (fresh.Current.RanksInBar, fresh.Current.RanksBar));
        // a file that is gone is the defaults: that is how the settings are put back by hand
        File.Delete(FilePath);
        fresh.Follow(start.AddHours(3));
        Assert.Null(fresh.Error);
        Assert.Equal(Default, fresh.PageOrder);
        Assert.True(fresh.Current.RanksInBar);
    }

    [Fact]
    public void A_change_made_before_any_file_was_read_counts_as_settings_to_keep()
    {
        // no file yet: the first change writes it
        var store = new SettingsStore(FilePath);
        store.Change(current => current with { RanksInBar = false }, "off");
        Write("{ \"Version\": 1, \"RanksInBar\": fal");
        store.Follow(start.AddHours(1));
        Assert.EndsWith("); they stay as they were, and a change here replaces the file", store.Error);
        Assert.False(store.Current.RanksInBar);
        store.Change(current => current with { RanksBar = BarStyle.Colours }, "style");
        Assert.Null(store.Error);
        Assert.Equal((false, BarStyle.Colours), (new SettingsStore(FilePath).Current.RanksInBar, new SettingsStore(FilePath).Current.RanksBar));
    }

    [Fact]
    public void A_folder_closed_to_this_window_is_not_taken_for_a_missing_file()
    {
        var store = new SettingsStore(FilePath);
        store.Change(current => current with { RanksInBar = false, FrontlineByJob = true }, "set");
        var open = File.GetUnixFileMode(folder);
        File.SetUnixFileMode(folder, UnixFileMode.None);
        try
        {
            store.Follow(start.AddHours(1));
            Assert.StartsWith("the settings could not be opened (", store.Error);
            Assert.Contains("they stay as they were until they can be", store.Error);
            Assert.Equal((false, true), (store.Current.RanksInBar, store.Current.FrontlineByJob));
            store.Follow(start.AddHours(2));
            Assert.Equal((false, true), (store.Current.RanksInBar, store.Current.FrontlineByJob));
        }
        finally
        {
            File.SetUnixFileMode(folder, open);
        }
        store.Follow(start.AddHours(3));
        Assert.Null(store.Error);
        Assert.Equal((false, true), (store.Current.RanksInBar, store.Current.FrontlineByJob));
        // gone for good is the defaults again
        File.Delete(FilePath);
        store.Follow(start.AddHours(4));
        Assert.Null(store.Error);
        Assert.Equal((true, false), (store.Current.RanksInBar, store.Current.FrontlineByJob));
    }

    [Fact]
    public void Each_trouble_with_the_file_has_its_own_words_without_a_doubled_full_stop()
    {
        Assert.Equal("the settings could not be read (bad json); the defaults are in use, and a change here replaces the file", SettingsFile.Broken("bad json."));
        Assert.Equal("the settings could not be opened (in use); the defaults are in use until they can be, and a change made meanwhile is not saved",
            SettingsFile.Unseen("in use."));
        Assert.Equal("the settings could not be written (denied); the change lasts until the plugin unloads", SettingsFile.Unwritten("denied."));
        // with settings read before, those stay
        Assert.Equal("the settings could not be read (bad json); they stay as they were, and a change here replaces the file", SettingsFile.Broken("bad json.", kept: true));
        Assert.Equal("the settings could not be opened (in use); they stay as they were until they can be, and a change made meanwhile is not saved",
            SettingsFile.Unseen("in use.", kept: true));
    }

    [Fact]
    public void A_file_of_another_format_or_with_an_unknown_style_is_turned_down()
    {
        Assert.Equal("it is format 2, this build reads 1", SettingsFile.FromJson("{ \"Version\": 2 }").Error);
        Assert.Equal("the file is empty", SettingsFile.FromJson("null").Error);
        Assert.NotNull(SettingsFile.FromJson("{ \"Version\": 1, \"RanksBar\": \"Sparkles\" }").Error);
        Assert.Equal("its info bar style is none this build knows", SettingsFile.FromJson("{ \"Version\": 1, \"RanksBar\": 7 }").Error);
        Assert.NotNull(SettingsFile.FromJson("no json").Error);
    }

    [Fact]
    public void The_file_reads_as_written_with_the_style_as_a_word()
    {
        var text = SettingsFile.ToJson(new HelperSettings { Pages = new List<string> { "legs", "setup" }, RanksInBar = false, RanksBar = BarStyle.Colours });
        Assert.Contains("\"RanksBar\": \"Colours\"", text);
        var (read, error) = SettingsFile.FromJson(text);
        Assert.Null(error);
        Assert.Equal((false, BarStyle.Colours), (read!.RanksInBar, read.RanksBar));
        Assert.Equal(new[] { "legs", "setup" }, read.Pages);
        // a file of this shape written by hand, with the list left out
        var (bare, bareError) = SettingsFile.FromJson("{ \"Version\": 1, \"Pages\": null, \"RanksBar\": \"Letters\" }");
        Assert.Null(bareError);
        Assert.Empty(bare!.Pages);
        Assert.True(bare.RanksInBar);
    }

    [Fact]
    public void The_frontline_switch_is_off_until_it_is_set_and_is_kept_with_the_rest()
    {
        Assert.False(new HelperSettings().FrontlineByJob);
        // a file an earlier build wrote
        var (old, error) = SettingsFile.FromJson("{ \"Version\": 1, \"Pages\": [\"legs\"], \"RanksInBar\": false, \"RanksBar\": \"Colours\" }");
        Assert.Null(error);
        Assert.False(old!.FrontlineByJob);
        var store = new SettingsStore(FilePath);
        Assert.False(store.Current.FrontlineByJob);
        store.Change(current => current with { RanksInBar = false, RanksBar = BarStyle.Colours }, "ranks");
        store.Change(current => current with { FrontlineByJob = true }, "on");
        var fresh = new SettingsStore(FilePath);
        Assert.Equal((true, false, BarStyle.Colours), (fresh.Current.FrontlineByJob, fresh.Current.RanksInBar, fresh.Current.RanksBar));
        fresh.Change(current => current with { FrontlineByJob = false }, "off");
        Assert.False(new SettingsStore(FilePath).Current.FrontlineByJob);
        Assert.Equal((false, BarStyle.Colours), (new SettingsStore(FilePath).Current.RanksInBar, new SettingsStore(FilePath).Current.RanksBar));
    }

    [Fact]
    public void A_press_goes_by_the_switch_the_settings_hold_also_after_the_other_window_changed_it()
    {
        var store = new SettingsStore(FilePath);
        // as the plugin ties the two together; a Paladin in Frontline
        HotbarButton.RsrState.ByJob = () => store.Current.FrontlineByJob;
        HotbarButton.RsrState.ZoneUse = () => HotbarButton.RsrState.FrontlineUse;
        HotbarButton.RsrState.Job = () => (19u, (byte)1);
        try
        {
            Assert.Equal("/rotation auto LowHP", HotbarButton.RsrState.PressNow(running: false).Command);
            store.Change(current => current with { FrontlineByJob = true }, "on");
            Assert.Equal("/rotation manual", HotbarButton.RsrState.PressNow(running: false).Command);
            // the other game window switches it off again
            var other = new SettingsStore(FilePath);
            other.Change(current => current with { FrontlineByJob = false }, "off");
            Stamp();
            store.Follow(start.AddHours(1));
            Assert.Equal("/rotation auto LowHP", HotbarButton.RsrState.PressNow(running: false).Command);
            // a file that cannot be read leaves the switch as it was last read: off, and then on
            Write("no json");
            store.Follow(start.AddHours(2));
            Assert.NotNull(store.Error);
            Assert.False(store.Current.FrontlineByJob);
            Assert.Equal("/rotation auto LowHP", HotbarButton.RsrState.PressNow(running: false).Command);
            Write(SettingsFile.ToJson(new HelperSettings { FrontlineByJob = true }));
            store.Follow(start.AddHours(3));
            Write("no json");
            store.Follow(start.AddHours(4));
            Assert.NotNull(store.Error);
            Assert.True(store.Current.FrontlineByJob);
            Assert.Equal("/rotation manual", HotbarButton.RsrState.PressNow(running: false).Command);
        }
        finally
        {
            (HotbarButton.RsrState.ByJob, HotbarButton.RsrState.ZoneUse, HotbarButton.RsrState.Job) = (null, null, null);
        }
    }

    [Fact]
    public void A_build_with_a_new_page_puts_it_behind_the_last_page_of_its_section()
    {
        // saved by a build that had three pages
        Write("{ \"Version\": 1, \"Pages\": [\"legs\", \"setup\", \"button\"] }");
        var store = new SettingsStore(FilePath);
        Assert.Null(store.Error);
        Assert.Equal(new[] { "legs", "setup", "button", "ranks", "sealrock", "settings" }, store.PageOrder);
        // saved by the build before the Seal Rock page, in an order the player arranged
        Assert.Equal(new[] { "ranks", "button", "sealrock", "setup", "legs", "settings" }, SettingsFile.Order(new[] { "ranks", "button", "setup", "legs", "settings" }, Default));
        // a section the player split: behind its last page
        Assert.Equal(new[] { "button", "setup", "ranks", "sealrock", "legs", "settings" }, SettingsFile.Order(new[] { "button", "setup", "ranks", "legs", "settings" }, Default));
        // none of its section saved: at the end, its pages together
        Assert.Equal(new[] { "setup", "legs", "settings", "button", "ranks", "sealrock" }, SettingsFile.Order(new[] { "setup", "legs", "settings" }, Default));
        // a page no section is known for goes to the end
        Assert.Equal(new[] { "setup", "other" }, SettingsFile.Order(new[] { "setup" }, new[] { "setup", "other" }));
    }

    [Fact]
    public void A_page_a_later_build_adds_never_makes_a_section_show_twice()
    {
        // the sidebar names a section wherever it changes; the saved orders here keep each section together
        var random = new Random(20261204);
        var before = SettingsFile.Pages.Where(page => page.Id != SettingsFile.SealRockPage).ToList();
        for (var step = 0; step < 200; step++)
        {
            var saved = before.GroupBy(page => page.Section).OrderBy(_ => random.Next())
                .SelectMany(section => section.OrderBy(_ => random.Next())).Select(page => page.Id).ToList();
            var order = SettingsFile.Order(saved, Default);
            Assert.Equal(saved, order.Where(id => id != SettingsFile.SealRockPage));
            var sections = order.Select(id => SettingsFile.Pages.First(page => page.Id == id).Section).ToList();
            Assert.Equal(sections.Distinct().Count(), sections.Where((section, at) => at == 0 || sections[at - 1] != section).Count());
        }
    }

    [Fact]
    public void The_switch_and_the_style_are_kept_apart_from_the_order()
    {
        var store = new SettingsStore(FilePath);
        Move(store, "ranks", -1);
        store.Change(current => current with { RanksInBar = false }, "off");
        store.Change(current => current with { RanksBar = BarStyle.Colours }, "colours");
        var fresh = new SettingsStore(FilePath);
        Assert.Equal((false, BarStyle.Colours), (fresh.Current.RanksInBar, fresh.Current.RanksBar));
        Assert.Equal(new[] { "ranks", "button", "sealrock", "setup", "legs", "settings" }, fresh.PageOrder);
    }
}
