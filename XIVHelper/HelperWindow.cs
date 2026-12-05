using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using RebornMaterial;
using XIVHelper.HotbarButton;
using XIVHelper.Pvp;
using XIVHelper.Ranks;
using XIVHelper.Setup;

namespace XIVHelper;

/// <summary>The plugin's window and its save/forget question, drawn with Reborn Material.</summary>
internal sealed class HelperWindow : IDisposable
{
    private const string Product = "XIV Helper";

    private enum Question
    {
        None,
        Save,
        Forget,
    }

    private readonly WindowSystem windows = new("XIVHelper");
    private readonly Main main;
    private readonly Asking asking;
    private readonly RsrButton? rsrButton;
    private readonly SettingsStore settings;
    private readonly IPluginLog log;
    private readonly Action<string>? diag;
    private bool orderChanged;
    private string? stuckSaid;
    private bool frameFailed;

    /// <param name="run">Sends a chat command; false when no plugin took it.</param>
    public HelperWindow(IDalamudPluginInterface pluginInterface, RsrButton? rsrButton, SetupWatcher? setup, RanksWatcher? ranks, SealRockWatcher? sealRock,
                        SettingsStore settings, CharacterStore characters, IPluginLog log, Action<string>? diag, Func<string, bool>? run = null)
    {
        this.rsrButton = rsrButton;
        this.settings = settings;
        this.log = log;
        this.diag = diag;
        try
        {
            // the size GatherBuddy Reborn draws the library's components at
            M3.ElementBaseline = 0.75f;
            M3.Initialize(pluginInterface);
            M3Brand.Name = Product;
            M3Brand.FallbackIcon = FontAwesomeIcon.LifeRing;
            asking = new Asking(setup, log, diag);
            main = new Main(rsrButton, setup, ranks, sealRock, settings, characters, asking, settings.PageOrder, diag, command =>
            {
                var taken = run?.Invoke(command) ?? false;
                diag?.Invoke($"window: {command} sent ({(taken ? "taken" : "no plugin took it")})");
                return taken;
            });
            asking.Answered = main.Say;
            // folded or on another page, the card the question belongs to is out of sight
            asking.MainOpen = () => main.IsOpen && !main.IsMinimized && main.OnSetup;
            windows.AddWindow(main);
            windows.AddWindow(asking);
            settings.Changed += OnSettings;
        }
        catch
        {
            M3.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        settings.Changed -= OnSettings;
        windows.RemoveAllWindows();
        M3.Dispose();
    }

    public void Open() => main.OpenAndRestore();

    /// <summary>Opens the window on the setup's page, for a click on the info bar entry.</summary>
    public void OpenSetup() => OpenOn(SettingsFile.SetupPage);

    public void OpenRanks() => OpenOn(SettingsFile.RanksPage);

    private void OpenOn(string page)
    {
        main.ShowPage(page);
        main.OpenAndRestore();
    }

    private void OnSettings()
    {
        orderChanged = true;
        // here and not only when the page draws: a folded window draws nothing
        main.DropStaleDraft();
    }

    private void Reorder()
    {
        orderChanged = false;
        var order = settings.PageOrder;
        var same = SettingsFile.SameOrder(order, main.Order);
        var wanted = string.Join(", ", order);
        if (main.Reorder(order))
        {
            stuckSaid = null;
            if (!same) diag?.Invoke($"window: pages now {wanted}");
        }
        // once per order: every change of a setting comes through here
        else if (wanted != stuckSaid)
        {
            stuckSaid = wanted;
            diag?.Invoke($"window: the sidebar keeps its order until the plugin reloads ({Main.StuckWhy}); wanted: {wanted}");
        }
    }

    public void Toggle()
    {
        main.Toggle();
        // at once: with the interface hidden no frame is drawn to notice the close
        if (main.IsOpen) return;
        asking.Drop("the window was closed");
        main.DropDraft("the window was closed");
    }

    // a pinned window ignores Escape, and neither window has a title bar for Dalamud's menu
    private static void Plain(Window window)
    {
        window.AllowPinning = false;
        window.AllowClickthrough = false;
        window.AllowBackgroundBlur = false;
    }

    public void Draw()
    {
        try
        {
            if (!frameFailed)
            {
                try
                {
                    M3.BeginFrame();
                }
                catch (Exception ex)
                {
                    // said once, not at every frame; the windows still draw at the sizes last read
                    frameFailed = true;
                    log.Error(ex, "the window's component library could not start a frame; its sizes stay as they are until the plugin reloads");
                }
            }
            // between frames: the library walks its page list while it draws
            if (orderChanged) Reorder();
            windows.Draw();
        }
        finally
        {
            // after the windows: the icon follows the mouse outside of them while it is dragged to a hotbar
            rsrButton?.DrawDrag();
        }
    }

    private static void Note(string id, string text, M3Severity severity, FontAwesomeIcon icon)
    {
        M3Widgets.Banner(id, text, severity, icon);
        ImGui.Dummy(new Vector2(0f, M3.Space1));
    }

    private static void Muted(string text) => M3Text.Draw(text, M3TextStyle.Muted, wrap: true);

    // the library's RowCombo leaves an empty choice blank
    private static bool RowCombo(string label, string? supporting, ref int index, IReadOnlyList<string> items, string empty)
    {
        var widest = M3Widgets.ComboWidthFor(empty);
        foreach (var item in items) widest = MathF.Max(widest, M3Widgets.ComboWidthFor(item));
        // the library's own bounds for a dropdown in a row
        var width = MathF.Min(MathF.Max(160f * M3.Scale, widest), MathF.Max(120f * M3.Scale, M3SettingRow.MaxControlWidth() * 0.6f));
        var row = M3SettingRow.Begin(label, supporting, new Vector2(width, M3Widgets.ComboHeight));
        ImGui.SetCursorScreenPos(row.ControlPosition);
        var before = index;
        var picked = M3Widgets.Combo("##" + label, ref index, items, width, empty) && index != before;
        M3SettingRow.End(in row);
        return picked;
    }

    private sealed class Main : M3ShellWindow
    {
        private const string SetupPage = SettingsFile.SetupPage;
        private static readonly Vector2 FirstSize = new(820, 600);
        private static readonly WindowSizeConstraints Limits = new()
        {
            MinimumSize = new Vector2(420, 300),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };

        private readonly RsrButton? rsrButton;
        private readonly SetupWatcher? setup;
        private readonly RanksWatcher? ranks;
        private bool ranksHowOpen;
        private string? ranksHowJob;
        private readonly SealRockWatcher? sealRock;
        private readonly SettingsStore settings;
        private readonly CharacterStore characters;
        private readonly Asking asking;
        private readonly Action<string>? diag;
        private readonly Func<string, bool> run;
        private readonly OrderDraft draft = new();
        private ulong saidFor;
        private SetupWatcher.Outcome? said;
        private SetupSnapshot? factsOf;
        private DateTime factsDay;
        private List<SetupFact> facts = new();

        // a new id: the window that sized itself left a size behind under the old one
        /// <param name="order">Every page id of <see cref="SettingsFile.Pages"/>, in the sidebar's order.</param>
        public Main(RsrButton? rsrButton, SetupWatcher? setup, RanksWatcher? ranks, SealRockWatcher? sealRock, SettingsStore settings, CharacterStore characters,
                    Asking asking, IReadOnlyList<string> order, Action<string>? diag, Func<string, bool> run)
            : base($"{Product}###XIVHelperWindow", "xivhelper", Product, Product, FirstSize, Limits)
        {
            this.rsrButton = rsrButton;
            this.setup = setup;
            this.ranks = ranks;
            this.sealRock = sealRock;
            this.settings = settings;
            this.characters = characters;
            this.asking = asking;
            this.diag = diag;
            this.run = run;
            Order = order.ToList();
            BlocksGameInput = false;
            Plain(this);
            foreach (var id in Order)
            {
                var page = SettingsFile.Pages.First(known => known.Id == id);
                AddPage(id switch
                {
                    SettingsFile.ButtonPage => new M3Page(id, page.Label, FontAwesomeIcon.Crosshairs, page.Section,
                        "A hotbar button that shows whether Rotation Solver Reborn runs, and switches it.", DrawButton),
                    SettingsFile.RanksPage => new M3Page(id, page.Label, FontAwesomeIcon.ChartBar, page.Section,
                        "The jobs by damage, from FF Logs.", DrawRanks),
                    SettingsFile.SealRockPage => new M3Page(id, page.Label, FontAwesomeIcon.Flag, page.Section,
                        "When Seal Rock is the Frontline map, and the wins counted toward the Field Commander's Coat.", DrawSealRock),
                    SettingsFile.SetupPage => new M3Page(id, page.Label, FontAwesomeIcon.UserCheck, page.Section,
                        "Whether this character's mods and Customize+ edits are still as saved.", DrawSetup, badge: Badge),
                    SettingsFile.LegsPage => new M3Page(id, page.Label, FontAwesomeIcon.Socks, page.Section,
                        "Ticks one Customize+ template or another by the leg gear that is drawn.", DrawLegs),
                    _ => new M3Page(id, page.Label, FontAwesomeIcon.Cog, page.Section, "The order of this window's pages.", DrawSettings),
                });
            }
        }

        public const string StuckWhy = "this build of the window's library keeps its pages where the plugin does not find them";

        // the library adds pages and has no call to move one; a remade window would blink in and drop its question
        private static readonly FieldInfo? PageList = typeof(M3ShellWindow).GetField(SettingsFile.ShellPages, BindingFlags.Instance | BindingFlags.NonPublic);

        public IReadOnlyList<string> Order { get; private set; }

        /// <summary>Set when the sidebar could not take a new order; the saved one then shows after a reload.</summary>
        public bool Stuck { get; private set; }

        /// <summary>Puts the sidebar in the given order of every page id; false when the library's list is out of reach.</summary>
        public bool Reorder(IReadOnlyList<string> order)
        {
            // an order the sidebar already has needs nothing of the library, also after one it could not take
            Stuck = !SettingsFile.SameOrder(order, Order)
                    && (PageList?.GetValue(this) is not List<M3Page> pages || !SettingsFile.Sort(pages, page => page.Id, order));
            if (!Stuck) Order = order.ToList();
            return !Stuck;
        }

        public bool OnSetup => CurrentPageId == SetupPage;

        public void Say(SetupWatcher.Outcome outcome)
        {
            var failed = outcome.Ending == SetupWatcher.Ending.Failed;
            said = failed || outcome.Lines.Count > 0 ? outcome : null;
            if (!failed) M3Snackbar.Show(outcome.Head, severity: outcome.Ending == SetupWatcher.Ending.Done ? M3Severity.Success : M3Severity.Neutral);
        }

        public override void OnClose()
        {
            asking.Drop("the window was closed");
            DropDraft("the window was closed");
            base.OnClose();
        }

        // an order left unsaved and out of sight would be saved by a later press meant for another
        protected override void OnPageChanged(M3Page page)
        {
            if (page.Id != SettingsFile.SettingsPage) DropDraft("the settings page was left");
        }

        public void DropDraft(string why)
        {
            if (!draft.Any) return;
            draft.Drop();
            diag?.Invoke($"window: the unsaved page order was dropped ({why})");
        }

        public void DropStaleDraft()
        {
            if (draft.Stale(settings.PageOrder)) DropDraft("another order was saved meanwhile");
        }

        // the info bar's own word, for the foot of the sidebar
        private (string Text, Vector4 Colour, FontAwesomeIcon Icon)? Word()
        {
            if (setup?.Look() is not { Character: not 0 } view) return null;
            var scheme = M3.Scheme;
            var text = SetupWatch.Bar(view.Verdict).Text;
            return view.Verdict switch
            {
                SetupVerdict.Ok => (text, scheme.Success, FontAwesomeIcon.CheckCircle),
                SetupVerdict.Changed => (text, scheme.Error, FontAwesomeIcon.ExclamationTriangle),
                SetupVerdict.Unknown => (text, scheme.Warning, FontAwesomeIcon.QuestionCircle),
                SetupVerdict.Checking => (text, scheme.OnSurfaceVariant, FontAwesomeIcon.HourglassHalf),
                _ => ("No setup saved", scheme.OnSurfaceVariant, FontAwesomeIcon.InfoCircle),
            };
        }

        private string? Badge() => setup?.Look() is { Character: not 0 } view
            ? view.Verdict switch { SetupVerdict.Changed => "!", SetupVerdict.Unknown => "?", _ => null }
            : null;

        // the switch over the info bar entries, and under it the setup's word when there is one
        protected override float NavigationFooterHeight(bool expanded)
        {
            var bar = expanded ? M3Widgets.ChipHeight : M3Widgets.IconButtonSize;
            if (Word() is null) return bar + 2f * M3.Scale;
            return bar + ImGui.GetStyle().ItemSpacing.Y + (expanded ? M3Widgets.PillSize(string.Empty).Y : M3Widgets.IconButtonSize) + 2f * M3.Scale;
        }

        private void DrawBarSwitch(float width, bool expanded)
        {
            // each character has its own: without one in the game there is nothing to switch
            var known = characters.Character != 0;
            var on = characters.Current.InfoBar;
            var (icon, tip) = (on ? FontAwesomeIcon.Eye : FontAwesomeIcon.EyeSlash, BarSwitch.Tooltip(on, known));
            bool pressed;
            if (expanded) pressed = M3Widgets.Chip("##barSwitch", BarSwitch.Chip(on, known), known && on, icon, tip, enabled: known);
            else
            {
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, (width - M3Widgets.IconButtonSize) * 0.5f));
                pressed = M3Widgets.IconButton("##barSwitchIcon", icon, tip, M3ButtonStyle.Text, on ? null : M3.Scheme.OnSurfaceVariant, enabled: known);
            }
            if (pressed && known) BarSwitch.Press(characters);
        }

        protected override void DrawNavigationFooter(float width, bool expanded)
        {
            DrawBarSwitch(width, expanded);
            if (Word() is not { } word) return;
            bool pressed;
            if (expanded) pressed = M3Widgets.Pill("##setupWord", word.Text, word.Colour, word.Icon, "What the info bar says of this character's setup.", interactive: true);
            else
            {
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, (width - M3Widgets.IconButtonSize) * 0.5f));
                pressed = M3Widgets.IconButton("##setupWordIcon", word.Icon, word.Text, M3ButtonStyle.Text, word.Colour);
            }
            if (pressed) ShowPage(SetupPage);
        }

        private void DrawButton()
        {
            using (M3Card.Begin("##rsr", "Rotation Solver Reborn", FontAwesomeIcon.Crosshairs))
            {
                if (rsrButton is null)
                {
                    Note("##buttonMissing", "The button could not be set up in this session; see the Dalamud log.", M3Severity.Error, FontAwesomeIcon.ExclamationTriangle);
                    return;
                }
                DrawState(rsrButton);
            }
            using (M3Card.Begin("##rsrFrontline", "Frontline", FontAwesomeIcon.Flag))
            {
                var byJob = settings.Current.FrontlineByJob;
                if (M3Widgets.RowSwitch(RsrState.ByJobLabel, ref byJob, RsrState.ByJobLine(byJob)))
                    settings.Change(current => current with { FrontlineByJob = byJob }, $"Frontline targets by job {(byJob ? "on" : "off")}");
                M3Widgets.RowValue("A press in Frontline, on this job", RsrState.FrontlineStart(settings.Current.FrontlineByJob, RsrState.JobNow),
                    "Outside Frontline the button starts Manual, or Henched during a BOCCHI run.");
            }
        }

        private static void DrawState(RsrButton rsrButton)
        {
            var scheme = M3.Scheme;
            var (state, colour) = rsrButton.Running switch
            {
                true => ("Running", scheme.Success),
                false => ("Off", scheme.OnSurfaceVariant),
                null => ("Not loaded", scheme.Warning),
            };
            M3Widgets.RowValue("State", state, color: colour);
            var icon = new Vector2(48f * ImGuiHelpers.GlobalScale);
            var row = M3SettingRow.Begin("Hotbar icon", "Drag it onto a hotbar slot. The slot then shows the state, and a press flips it.",
                icon + ImGui.GetStyle().FramePadding * 2f);
            ImGui.SetCursorScreenPos(row.ControlPosition);
            rsrButton.DrawDragSource(icon);
            M3SettingRow.End(in row);
        }

        private void DrawRanks()
        {
            if (ranks is null)
            {
                Note("##ranksMissing", "The job rankings could not be set up in this session; see the Dalamud log.", M3Severity.Error, FontAwesomeIcon.ExclamationTriangle);
                return;
            }
            var view = ranks.Look();
            var now = DateTime.Now;
            if (view.Error is { } broken) Note("##ranksBroken", Sentence(broken), M3Severity.Error, FontAwesomeIcon.ExclamationTriangle);
            if (RanksRefresher.Banner(view.Refresh, view.File is not null, now) is { } failed)
                Note("##ranksFailed", failed, M3Severity.Warning, FontAwesomeIcon.ExclamationTriangle);
            if (view.File is not { } file)
            {
                if (view.Error is null)
                    M3Widgets.EmptyState("##ranksNone", "No rankings yet",
                        view.KeyWhy is null ? "Refresh reads them from FF Logs." : $"They are read from FF Logs once {Fflogs.KeyFile} holds a key, or from a {JobRanks.FileName} made by hand.",
                        FontAwesomeIcon.ChartBar);
                using (M3Card.Begin("##ranksSource", "Where the numbers are from", FontAwesomeIcon.Database))
                    DrawRefresh(view, now);
                return;
            }
            if (JobRanks.Stale(file.Read, now))
                Note("##ranksOld", $"These numbers were read {JobRanks.Age(file.Read, now)}, so they are out of date.", M3Severity.Warning, FontAwesomeIcon.HourglassHalf);
            using (M3Card.Begin("##ranksTop", "Best of each role", FontAwesomeIcon.Trophy))
            {
                foreach (var role in JobRanks.BarOrder)
                    M3Widgets.RowValue(JobRanks.RolePlural(role), JobRanks.TopLine(view.Rows, role), color: Tone(role));
            }
            using (M3Card.Begin("##ranksAll", "All jobs", FontAwesomeIcon.ListOl))
                DrawRankTable(view.Rows);
            DrawRanksHow(file, view.Rows, view.KeyWhy is null);
            using (M3Card.Begin("##ranksSource", "Where the numbers are from", FontAwesomeIcon.Database))
            {
                M3Widgets.RowValue("From", file.Title.Length > 0 ? file.Title : "FF Logs", file.View.Length > 0 ? file.View : null);
                M3Widgets.RowValue("Read", Moment.Alone(file.Read, now), JobRanks.Days(file.Read, now) < 2 ? null : Sentence(JobRanks.Age(file.Read, now)));
                DrawRefresh(view, now);
                if (JobRanks.Link(file) is { } link && M3Widgets.RowButton("On FF Logs", "Open the page", "In this computer's browser.", M3ButtonStyle.Tonal, FontAwesomeIcon.ExternalLinkAlt))
                    Dalamud.Utility.Util.OpenLink(link);
            }
            using (M3Card.Begin("##ranksBar", "Info bar", FontAwesomeIcon.InfoCircle))
            {
                var inBar = view.InBar;
                if (inBar && characters.Character != 0 && !characters.Current.InfoBar) Note("##ranksBarOff", BarSwitch.OffNote, M3Severity.Info, FontAwesomeIcon.EyeSlash);
                if (M3Widgets.RowSwitch("Name the best jobs in the info bar", ref inBar, "The two best of each role. A click on the entry opens this page.")) ranks.SetInBar(inBar);
                var styles = Enum.GetValues<BarStyle>();
                var examples = styles.Select(style => JobRanks.StyleLabel(style, view.Rows)).ToList();
                var chosen = Array.IndexOf(styles, view.Style);
                if (RowCombo("How the entry reads", "Letters name the roles, or colours do: red DPS, blue tanks, green healers.", ref chosen, examples, "Pick one")
                    && chosen >= 0 && chosen < styles.Length)
                    ranks.SetStyle(styles[chosen]);
            }
        }

        private void DrawSealRock()
        {
            if (sealRock is null)
            {
                Note("##sealRockMissing", "The Seal Rock page could not be set up in this session; see the Dalamud log.", M3Severity.Error, FontAwesomeIcon.ExclamationTriangle);
                return;
            }
            var view = sealRock.Look();
            var (utc, zone) = (view.Now, TimeZoneInfo.Local);
            var on = M3.Scheme.Success;
            if (SealRock.Doubt(view.Odd, utc, zone) is { } doubt) Note("##sealRockDoubt", doubt, M3Severity.Warning, FontAwesomeIcon.ExclamationTriangle);
            using (M3Card.Begin("##sealRockWhen", "Frontline", FontAwesomeIcon.Flag))
            {
                M3Widgets.RowValue(SealRock.Name, SealRock.State(utc), SealRock.StateUnder(utc, zone), SealRock.IsOn(utc) ? on : null);
                M3Widgets.RowValue("After that", SealRock.Again(utc, zone));
                var entered = SealRock.Entered(view.Seen, utc, zone);
                M3Widgets.RowValue("Schedule check", entered.Value, entered.Under);
            }
            using (M3Card.Begin("##sealRockDays", "The coming days", FontAwesomeIcon.CalendarAlt))
            {
                foreach (var (when, map) in SealRock.Coming(utc, zone, SealRock.Cycle.Count))
                    M3Widgets.RowValue(when, map, color: map == SealRock.Name ? on : null);
                ImGui.Dummy(new Vector2(0f, M3.Space1));
                Muted($"The map changes every day at {SealRock.ChangeTime(utc, zone)}, in a round of eight days. It is the game's own schedule, read from its "
                      + "tables on Dec 4, 2026.");
            }
            using (M3Card.Begin("##sealRockWins", SealRock.Reward, FontAwesomeIcon.Trophy))
            {
                var count = SealRock.Count(view.Wins, view.InGame, view.Asking, view.Failed, utc, zone);
                M3Widgets.RowValue("Seal Rock wins", count.Value, count.Under);
                if (SealRock.Estimate(view.Wins, view.Record) is { } estimate) M3Widgets.RowValue("At your record", estimate.Value, estimate.Under);
                if (M3Widgets.RowButton("Read the count again", view.Asking ? "Reading" : "Refresh", "Asks the game for the achievement's progress.", M3ButtonStyle.Tonal,
                        FontAwesomeIcon.Sync, view.InGame && !view.Asking && !view.Unavailable))
                    sealRock.Refresh();
                ImGui.Dummy(new Vector2(0f, M3.Space1));
                Muted($"The coat is the reward of the achievement \"Between a Rock and a Hard Place V\": {SealRock.WinsNeeded} Seal Rock wins, whichever Grand Company they were "
                      + "won with. The count is the achievement's own, read the first time this page is open after a login and again after a Seal Rock match.");
            }
        }

        private void DrawRefresh(RanksWatcher.View view, DateTime now)
        {
            if (M3Widgets.RowButton("Read FF Logs again", view.Refresh.Busy ? "Reading" : "Refresh", RanksRefresher.Under(view.Refresh, view.KeyWhy, now), M3ButtonStyle.Tonal,
                    FontAwesomeIcon.Sync, view.KeyWhy is null && !view.Refresh.Busy))
                ranks?.Refresh();
            ImGui.Dummy(new Vector2(0f, M3.Space1));
            Muted(view.KeyWhy is null
                ? $"The plugin asks FF Logs with the key in {Fflogs.KeyFile}, at every login and when Refresh is pressed. For each boss of the newest savage tier it takes every "
                  + "job's 100 best parses by aDPS. A job's score on a boss is the middle of them against the best job's, which counts 100, and the list holds the average "
                  + $"over the bosses.{(view.File is null ? "" : $" \"{RanksExplain.Title}\" above goes through it step by step.")} Only amounts are kept, never a "
                  + "player's name."
                : $"With a key the plugin reads FF Logs itself, at every login and when Refresh is pressed: make an API client at fflogs.com/api/clients and put its id on the "
                  + $"first line of {Fflogs.KeyFile} in this plugin's config folder and its secret on the second. Without one the numbers are those of {JobRanks.FileName}, "
                  + "made by hand as the README tells.");
        }

        private static Vector4? Tone(JobRole? role)
        {
            if (role is not { } known) return null;
            var (r, g, b) = JobRanks.Rgb(known);
            return new Vector4(r / 255f, g / 255f, b / 255f, 1f);
        }

        private static string Sentence(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

        private static void DrawRankTable(IReadOnlyList<RankRow> rows)
        {
            // a reading by hand has a Max and no aDPS, one from the API the other way round
            var (damage, highest) = (rows.Any(row => row.Dps is not null), rows.Any(row => row.Max is not null));
            var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X - M3Card.RightInset);
            using var style = M3Table.PushStyle();
            if (!ImGui.BeginTable("##ranksTable", 4 + (damage ? 1 : 0) + (highest ? 1 : 0), ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.PadOuterX,
                    new Vector2(width, 0f)))
                return;
            ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthStretch, 0.6f);
            ImGui.TableSetupColumn("Job", ImGuiTableColumnFlags.WidthStretch, 3f);
            ImGui.TableSetupColumn("Role", ImGuiTableColumnFlags.WidthStretch, 1.6f);
            ImGui.TableSetupColumn("Score", ImGuiTableColumnFlags.WidthStretch, 1.2f);
            if (damage) ImGui.TableSetupColumn("aDPS", ImGuiTableColumnFlags.WidthStretch, 1.4f);
            if (highest) ImGui.TableSetupColumn("Max", ImGuiTableColumnFlags.WidthStretch, 1.2f);
            ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
            ImGui.TableNextColumn();
            M3Table.Header("#", "Place among all jobs");
            ImGui.TableNextColumn();
            M3Table.Header("Job", null, center: false);
            ImGui.TableNextColumn();
            M3Table.Header("Role", "The role, and the job's place within it");
            ImGui.TableNextColumn();
            M3Table.Header("Score", "The number the jobs are ranked by");
            if (damage)
            {
                ImGui.TableNextColumn();
                M3Table.Header("aDPS", "Damage a second in the middle of the job's 100 best parses, averaged over the bosses");
            }
            if (highest)
            {
                ImGui.TableNextColumn();
                M3Table.Header("Max", "The page's highest number for the job");
            }
            foreach (var row in rows)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                M3Table.CenteredText(row.Rank.ToString());
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(row.Abbreviation.Length > 0 ? $"{row.Name} ({row.Abbreviation})" : row.Name);
                ImGui.TableNextColumn();
                M3Table.CenteredText(row.Role is null ? JobRanks.RoleName(null) : $"{JobRanks.RoleName(row.Role)} {row.RoleRank}", Tone(row.Role));
                ImGui.TableNextColumn();
                M3Table.CenteredText(JobRanks.Number(row.Score));
                if (damage)
                {
                    ImGui.TableNextColumn();
                    M3Table.CenteredText(row.Dps is { } dps ? JobRanks.Damage(dps) : "");
                }
                if (highest)
                {
                    ImGui.TableNextColumn();
                    M3Table.CenteredText(row.Max is { } max ? JobRanks.Number(max) : "");
                }
            }
            ImGui.EndTable();
            if (JobRanks.Unknown(rows) is > 0 and var unknown)
            {
                ImGui.Dummy(new Vector2(0f, M3.Space1));
                Muted($"{unknown} of them {(unknown == 1 ? "is no job" : "are no jobs")} this game lists, so {(unknown == 1 ? "it has" : "they have")} no role here.");
            }
        }

        private void DrawRanksHow(RanksFile file, IReadOnlyList<RankRow> rows, bool key)
        {
            using var card = M3ExpandableCard.Begin("##ranksHow", RanksExplain.Title, ref ranksHowOpen, FontAwesomeIcon.Calculator);
            if (!card.Expanded) return;
            var source = RanksExplain.Source(file);
            var madeUp = !ReferenceEquals(source, file);
            if (madeUp) Note("##ranksHowMadeUp", RanksExplain.MadeUpNote(key), M3Severity.Info, FontAwesomeIcon.InfoCircle);
            var jobs = RanksExplain.Jobs(source);
            if (jobs.Count == 0) return;
            // a job a newer reading no longer lists gives way to the best one
            var chosen = Math.Max(0, jobs.IndexOf(ranksHowJob ?? ""));
            if (RowCombo(RanksExplain.PickLabel, RanksExplain.PickUnder, ref chosen, jobs, "Pick one") && chosen >= 0 && chosen < jobs.Count) ranksHowJob = jobs[chosen];
            chosen = Math.Clamp(chosen, 0, jobs.Count - 1);
            if (RanksExplain.For(source, jobs[chosen]) is not { } job) return;

            Step(RanksExplain.StepLists, RanksExplain.ListsBody(source));
            M3Widgets.RowValue("Bosses with parses", RanksExplain.BossNames(source));
            if (!madeUp && file.View.Length > 0) M3Widgets.RowValue("Leaderboard", file.View);

            Step(RanksExplain.StepMiddle, RanksExplain.MiddleBody);
            Grid("##ranksHowMiddle", new[] { ("Boss", 2.6f), ("Parses", 1f), ("Highest", 1.3f), ("Around the middle", 2.6f), ("Middle", 1.3f), ("Lowest", 1.3f) },
                job.Bosses.Select(boss => boss.Own is { } own
                    ? new[] { boss.Boss, own.Parses.ToString(), RanksExplain.Amount(own.Best), RanksExplain.Around(own), RanksExplain.Amount(own.Middle), RanksExplain.Amount(own.Last) }
                    : new[] { boss.Boss, "none", "", "", "", "" }));
            foreach (var boss in job.Counted) M3Text.Bullet(RanksExplain.MiddleSum(boss.Boss, boss.Own!), M3TextStyle.Muted);

            Step(RanksExplain.StepPercent, RanksExplain.PercentBody);
            Grid("##ranksHowPercent", new[] { ("Boss", 2.6f), (job.Job, 1.6f), ("Best job", 2f), ("Its middle", 1.4f), ("Percent", 1.2f) },
                job.Bosses.Select(boss => new[]
                {
                    boss.Boss, boss.Own is { } own ? RanksExplain.Amount(own.Middle) : "none", boss.BestJob, RanksExplain.Amount(boss.BestMiddle),
                    boss.Percent is { } percent ? RanksExplain.Number(percent) : "",
                }));
            foreach (var boss in job.Bosses) M3Text.Bullet(RanksExplain.PercentSum(job.Job, boss), M3TextStyle.Muted);

            Step(RanksExplain.StepScore, RanksExplain.ScoreBody);
            M3Text.Draw(RanksExplain.ScoreSum(job), M3TextStyle.Accent, wrap: true);
            if (RanksExplain.ScoreByHand(job) is { } scoreByHand) M3Text.Draw(scoreByHand, M3TextStyle.Muted, wrap: true);
            if (!madeUp) M3Text.Draw(RanksExplain.ScoreCheck(job), job.AddsUp ? M3TextStyle.Muted : M3TextStyle.Warning, wrap: true);

            Step(RanksExplain.StepDps, RanksExplain.DpsBody);
            M3Text.Draw(RanksExplain.DpsSum(job), M3TextStyle.Accent, wrap: true);
            if (RanksExplain.DpsByHand(job) is { } dpsByHand) M3Text.Draw(dpsByHand, M3TextStyle.Muted, wrap: true);
            if (!madeUp) M3Text.Draw(RanksExplain.DpsCheck(job), job.DpsAddsUp ? M3TextStyle.Muted : M3TextStyle.Warning, wrap: true);

            Step(RanksExplain.StepPlaces, RanksExplain.PlacesBody);
            if (!madeUp && RanksExplain.PlaceLine(job.Job, rows) is { Length: > 0 } place) M3Text.Draw(place, M3TextStyle.Accent, wrap: true);

            Step(RanksExplain.Words, null);
            foreach (var (word, meaning) in RanksExplain.Glossary)
            {
                M3Text.Draw(word, M3TextStyle.Label);
                M3Text.Draw(meaning, M3TextStyle.Muted, wrap: true);
                ImGui.Dummy(new Vector2(0f, M3.Space1));
            }

            Step(RanksExplain.Notes, null);
            foreach (var note in RanksExplain.GoodToKnow) M3Text.Bullet(note, M3TextStyle.Muted);
        }

        private static void Step(string title, string? body)
        {
            ImGui.Dummy(new Vector2(0f, M3.Space2));
            M3Widgets.SectionLabel(title);
            if (body is not null) M3Text.Draw(body, M3TextStyle.Body, wrap: true);
            ImGui.Dummy(new Vector2(0f, M3.Space1));
        }

        // the first column reads as text, the others as figures
        private static void Grid(string id, IReadOnlyList<(string Title, float Weight)> columns, IEnumerable<string[]> rows)
        {
            var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X - M3Card.RightInset);
            using (M3Table.PushStyle())
            {
                if (ImGui.BeginTable(id, columns.Count, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.PadOuterX, new Vector2(width, 0f)))
                {
                    foreach (var (title, weight) in columns) ImGui.TableSetupColumn(title, ImGuiTableColumnFlags.WidthStretch, weight);
                    ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
                    for (var at = 0; at < columns.Count; at++)
                    {
                        ImGui.TableNextColumn();
                        M3Table.Header(columns[at].Title, null, center: at > 0);
                    }
                    foreach (var row in rows)
                    {
                        ImGui.TableNextRow();
                        for (var at = 0; at < columns.Count; at++)
                        {
                            ImGui.TableNextColumn();
                            if (at == 0) ImGui.TextUnformatted(row[at]);
                            else M3Table.CenteredText(row[at]);
                        }
                    }
                    ImGui.EndTable();
                }
            }
            ImGui.Dummy(new Vector2(0f, M3.Space1));
        }

        private void DrawSettings()
        {
            if (settings.Error is { } broken) Note("##settingsBroken", Sentence(broken) + ".", M3Severity.Warning, FontAwesomeIcon.ExclamationTriangle);
            if (Stuck)
                Note("##settingsStuck", $"The sidebar could not be put in the order below: {StuckWhy}. It takes the saved order when the plugin is reloaded.",
                    M3Severity.Warning, FontAwesomeIcon.ExclamationTriangle);
            using var card = M3Card.Begin("##settingsPages", "Pages in the sidebar", FontAwesomeIcon.ListOl);
            Muted("From the top down. The first one is the page the window opens on after the plugin loads, and the page a click on the window's title goes to.");
            var saved = settings.PageOrder;
            var pages = draft.Shown(saved);
            (string Id, int Step)? move = null;
            for (var at = 0; at < pages.Count; at++)
            {
                var id = pages[at];
                var page = SettingsFile.Pages.First(known => known.Id == id);
                var row = M3SettingRow.Begin(page.Label, page.Section, new Vector2(M3Widgets.IconButtonSize * 2f, M3Widgets.IconButtonSize));
                ImGui.SetCursorScreenPos(row.ControlPosition);
                if (M3Widgets.IconButton($"##pageUp{id}", FontAwesomeIcon.ArrowUp, at > 0 ? "Move up" : null, enabled: at > 0)) move = (id, -1);
                ImGui.SameLine(0f, 0f);
                var last = at == pages.Count - 1;
                if (M3Widgets.IconButton($"##pageDown{id}", FontAwesomeIcon.ArrowDown, last ? null : "Move down", enabled: !last)) move = (id, 1);
                M3SettingRow.End(in row);
            }
            ImGui.Dummy(new Vector2(0f, M3.Space1));
            M3Text.Draw("The sidebar shows a section's name wherever the section changes, so a section's pages read best side by side.", M3TextStyle.Faint, wrap: true);
            ImGui.Dummy(new Vector2(0f, M3.Space1));
            var unsaved = draft.Unsaved(saved);
            // switched off rather than left out, and above the note: nothing on the page moves when an arrow is pressed
            var gap = M3.Space2;
            var width = M3Widgets.ButtonWidth(FontAwesomeIcon.Undo, "Discard") + gap + M3Widgets.ButtonWidth(FontAwesomeIcon.Save, "Save");
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, ImGui.GetContentRegionAvail().X - M3Card.RightInset - width));
            var discard = M3Widgets.Button("##orderDiscard", "Discard", M3ButtonStyle.Outlined, FontAwesomeIcon.Undo, enabled: unsaved,
                tooltip: unsaved ? "Back to the saved order" : "The order is as saved.");
            ImGui.SameLine(0f, gap);
            var save = M3Widgets.Button("##orderSave", "Save", M3ButtonStyle.Filled, FontAwesomeIcon.Save, enabled: unsaved,
                tooltip: unsaved ? "Put the sidebar in this order" : "The order is as saved.");
            if (unsaved)
            {
                ImGui.Dummy(new Vector2(0f, M3.Space1));
                Note("##settingsUnsaved", "Not saved. The sidebar keeps its order until this one is saved, and leaving this page drops it.", M3Severity.Info, FontAwesomeIcon.InfoCircle);
            }
            // one press a frame, acted on after everything is drawn
            if (save && unsaved)
            {
                switch (draft.Save(settings))
                {
                    case OrderSave.Saved when settings.Error is null:
                        M3Snackbar.Show("The order is saved.", severity: M3Severity.Success);
                        break;
                    case OrderSave.Superseded:
                        diag?.Invoke("window: the page order was not saved, another one was saved meanwhile");
                        M3Snackbar.Show("Not saved: another order was saved meanwhile, and the list now shows that one.", severity: M3Severity.Warning);
                        break;
                }
            }
            else if (discard && unsaved) DropDraft("discarded");
            else if (move is { } step && draft.Move(saved, step.Id, step.Step))
                diag?.Invoke(draft.Any ? $"window: page order being arranged, not saved: {string.Join(", ", draft.Shown(saved))}" : "window: page order arranged back to the saved one");
        }

        private void DrawSetup()
        {
            if (setup is null)
            {
                Note("##setupMissing", "The setup watch could not be set up in this session; see the Dalamud log.", M3Severity.Error, FontAwesomeIcon.ExclamationTriangle);
                return;
            }
            var view = setup.Look();
            if (view.Character != saidFor)
            {
                saidFor = view.Character;
                said = null;
            }
            if (view.Character == 0)
            {
                M3Widgets.EmptyState("##setupNobody", "Not logged in", "Log in on a character to see its setup.", FontAwesomeIcon.UserSlash);
                return;
            }
            using (M3Card.Begin("##setupNow", "Now", FontAwesomeIcon.Eye))
            {
                DrawVerdict(view);
                if (!characters.Current.InfoBar && view.Verdict != SetupVerdict.Hidden) Note("##setupBarOff", BarSwitch.OffNote, M3Severity.Info, FontAwesomeIcon.EyeSlash);
                // read only while a setup is watched, so only then is it current
                if (view.Template is not null && view.Verdict != SetupVerdict.Hidden && view.SavedError is null)
                    M3Widgets.RowValue("Customize+ template in use", view.Template, view.Profile is null ? null : $"In the profile \"{view.Profile}\".");
            }
            DrawOthers();
            using (M3Card.Begin("##setupSaved", "Saved setup", FontAwesomeIcon.Save))
            {
                if (view.Saved is { } saved) DrawSaved(saved);
                else Muted(view.SavedError is null ? "None yet. Saving records the state as it is now." : "It could not be read. Saving replaces it, forgetting removes it.");
                DrawSave(setup, view);
            }
            using (M3Card.Begin("##setupBar", "Info bar", FontAwesomeIcon.InfoCircle))
            {
                var showName = view.ShowName;
                if (M3Widgets.RowSwitch("Name the template in the info bar", ref showName,
                        "The setup entry is then the Customize+ template in use: in the bar's own colour while all is as saved, orange once something changed."))
                    setup.SetShowName(showName);
            }
        }

        // each plugin's own command: with no argument it shows the window, or hides it when shown
        private void DrawOthers()
        {
            using var card = M3Card.Begin("##others", "Other plugins", FontAwesomeIcon.PuzzlePiece);
            Open("Customize+", "/customize", "Templates and profiles. A second press hides its window.");
            Open("Penumbra", "/penumbra", "Mods and collections. A second press hides its window.");
        }

        private void Open(string plugin, string command, string about)
        {
            if (M3Widgets.RowButton(plugin, "Open", about, M3ButtonStyle.Tonal, FontAwesomeIcon.ExternalLinkAlt) && !run(command))
                M3Snackbar.Show($"{plugin} did not take the command: it is not loaded.", severity: M3Severity.Warning);
        }

        private void DrawSave(SetupWatcher watch, SetupWatcher.View view)
        {
            var save = view.Saved is null ? "Save this as the setup..." : "Save the current state...";
            var forgettable = view.Saved is not null || view.SavedError is not null;
            var gap = M3.Space2;
            var width = M3Widgets.ButtonWidth(FontAwesomeIcon.Save, save) + (forgettable ? gap + M3Widgets.ButtonWidth(FontAwesomeIcon.TrashAlt, "Forget...") : 0f);
            ImGui.Dummy(new Vector2(0f, M3.Space1));
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, ImGui.GetContentRegionAvail().X - M3Card.RightInset - width));
            if (forgettable)
            {
                if (M3Widgets.Button("##setupForget", "Forget...", M3ButtonStyle.Outlined, FontAwesomeIcon.TrashAlt))
                {
                    said = null;
                    asking.Ask(Question.Forget, view.Character, null);
                }
                ImGui.SameLine(0f, gap);
            }
            if (M3Widgets.Button("##setupSave", save, M3ButtonStyle.Filled, FontAwesomeIcon.Save))
            {
                said = null;
                asking.Ask(Question.Save, view.Character, watch.Prepare());
            }
            if (said is not { } outcome) return;
            ImGui.Dummy(new Vector2(0f, M3.Space1));
            // a save that went through said so in passing; cautions and failures stay
            var failed = outcome.Ending == SetupWatcher.Ending.Failed;
            var lines = failed ? outcome.Lines.Prepend(outcome.Head).ToList() : outcome.Lines;
            for (var i = 0; i < lines.Count; i++)
                Note($"##setupSaid{i}", lines[i], failed ? M3Severity.Error : M3Severity.Warning, FontAwesomeIcon.ExclamationTriangle);
        }

        private static void DrawVerdict(SetupWatcher.View view)
        {
            var scheme = M3.Scheme;
            switch (view.Verdict)
            {
                case SetupVerdict.Ok:
                    Note("##setupVerdict", "Nothing differs from the saved setup.", M3Severity.Success, FontAwesomeIcon.CheckCircle);
                    break;
                case SetupVerdict.Checking:
                    Note("##setupVerdict", "Just logged in or loaded: a difference is waited out before it counts as a change.", M3Severity.Info, FontAwesomeIcon.HourglassHalf);
                    break;
                case SetupVerdict.Changed:
                    Note("##setupVerdict", "Different from the saved setup:", M3Severity.Error, FontAwesomeIcon.ExclamationTriangle);
                    foreach (var line in view.Lines) M3Text.Bullet(line, dot: scheme.Error);
                    break;
                case SetupVerdict.Unknown:
                    Note("##setupVerdict", "Not checked:", M3Severity.Warning, FontAwesomeIcon.QuestionCircle);
                    foreach (var line in view.Lines) M3Text.Bullet(line, dot: scheme.Warning);
                    break;
                default:
                    Note("##setupVerdict", "No setup is saved for this character, so nothing is watched.", M3Severity.Info, FontAwesomeIcon.InfoCircle);
                    break;
            }
        }

        private void DrawSaved(SetupSnapshot saved)
        {
            // "today" in them is true for a day
            if (!ReferenceEquals(saved, factsOf) || factsDay != DateTime.Today)
            {
                factsOf = saved;
                factsDay = DateTime.Today;
                facts = SetupWatch.Facts(saved);
            }
            foreach (var fact in facts)
            {
                M3Widgets.RowValue(fact.Label, fact.Value);
                if (fact.Items is not { Count: > 0 } items) continue;
                ImGui.Indent(M3.Space2);
                foreach (var item in items) M3Text.Bullet(item, M3TextStyle.Muted);
                ImGui.Unindent(M3.Space2);
            }
        }

        private void DrawLegs()
        {
            if (setup is null)
            {
                Note("##legsMissing", "The setup watch could not be set up in this session; see the Dalamud log.", M3Severity.Error, FontAwesomeIcon.ExclamationTriangle);
                return;
            }
            var view = setup.LookLegs();
            if (view.Character == 0)
            {
                M3Widgets.EmptyState("##legsNobody", "Not logged in", "Log in on a character to see its rule.", FontAwesomeIcon.UserSlash);
                return;
            }
            using (M3Card.Begin("##legsRule", "Rule", FontAwesomeIcon.ExchangeAlt))
                DrawRule(setup, view);
            DrawOthers();
            if (view.Rule is not { } listed) return;
            using (M3Card.Begin("##legsListed", char.ToUpperInvariant(LegRules.Shaped[0]) + LegRules.Shaped[1..], FontAwesomeIcon.ListUl))
                DrawListed(setup, view, listed);
        }

        private static void DrawRule(SetupWatcher watch, SetupWatcher.LegsView view)
        {
            if (view.RuleError is { } broken) Note("##legsBroken", broken, M3Severity.Warning, FontAwesomeIcon.ExclamationTriangle);
            if (view.Rule is { } rule)
            {
                var unfit = view.State == LegState.Unfit;
                var state = LegRules.StateLine(view.State, view.TemplateName ?? "", view.ListedName, view.Unfit, LegRules.OneTemplate(rule));
                var on = rule.On;
                if (M3Widgets.RowSwitch("Switch templates by leg gear", ref on, unfit ? null : state)) watch.SetRule(rule with { On = on });
                if (unfit) Note("##legsUnfit", state, M3Severity.Warning, FontAwesomeIcon.ExclamationTriangle);
                if (view.Fault is { } fault) Note("##legsFault", fault, M3Severity.Error, FontAwesomeIcon.ExclamationTriangle);
            }
            else
            {
                if (view.RuleError is null) Muted(LegRules.StateLine(LegState.NoRule, "", null));
                M3Widgets.RowValue("Leg gear drawn now", view.LegsLabel);
            }

            if (view.Rows.Count == 0 || view.Profile is not { } profile)
                Muted("Customize+ lists no templates of a profile of this character's own, so there is none to pick.");
            else DrawTemplates(watch, view, profile);
            if (view.Rule is not null)
            {
                M3Widgets.Divider();
                if (M3Widgets.RowHoldButton("Remove the rule", "Hold to remove", "The templates then stay as they are ticked in Customize+.", icon: FontAwesomeIcon.TrashAlt))
                    watch.SetRule(null);
            }
            ImGui.Dummy(new Vector2(0f, M3.Space1));
            M3Text.Draw(LegRules.Hint(view.Watched), M3TextStyle.Faint, wrap: true);
        }

        private static void DrawTemplates(SetupWatcher watch, SetupWatcher.LegsView view, string profile)
        {
            string Name(string id) => view.Rows.FirstOrDefault(row => string.Equals(row.Id, id, StringComparison.OrdinalIgnoreCase))?.Name ?? id;
            var fits = LegRules.Fitting(view.Rule, profile);
            if (fits is not null) DrawSets(watch, view.Rows, fits);
            var (ids, chosen) = LegRules.Choices(view.Rows, fits, listed: false);
            var hint = view.Rule is null ? "Pick one to make a rule. It starts switched off."
                : fits is null ? "The rule is for another profile. Picking one moves it here, switched off."
                : $"Ticked whenever the leg gear drawn is not {LegRules.Shape}.";
            if (RowCombo("Template under other leg gear", hint, ref chosen, ids.ConvertAll(Name), "Pick a template") && chosen >= 0 && chosen < ids.Count)
                watch.SetRule(LegRules.Picked(view.Rule, profile, ids[chosen]));
            if (fits is null) return;
            var (others, other) = LegRules.Choices(view.Rows, fits, listed: true);
            var names = others.ConvertAll(id => id.Length == 0 ? "Nothing" : Name(id));
            var swap = LegRules.OneTemplate(fits) ? "The same template, so nothing is switched." : $"Ticked in its place while {LegRules.Shaped} is drawn.";
            if (RowCombo($"Template under {LegRules.Shaped}", swap, ref other, names, "Not in this profile")
                && other >= 0 && other < others.Count)
                watch.SetRule(fits with { Listed = others[other] });
        }

        private static void DrawSets(SetupWatcher watch, IReadOnlyList<SetupTemplate> rows, LegRule rule)
        {
            var (sets, chosen) = LegRules.SetList(rows, rule);
            var back = LegRules.Back(rows, rule);
            // nothing to choose between and nowhere to go back to
            if (back is null && (sets.Count == 0 || (sets.Count == 1 && chosen == 0))) return;
            var backLabel = "Back to " + (LegRules.BackLabel(rows, rule) ?? "...");
            // one width for every label, so the arrows beside it stay put
            var backWidth = sets.Select(set => "Back to " + set.Label).Append("Back to " + LegRules.BackUnnamed)
                .Max(text => M3Widgets.ButtonWidth(FontAwesomeIcon.ExchangeAlt, text));
            var (height, arrow, gap) = (M3Widgets.ButtonHeight, M3Widgets.IconButtonSize, M3.Space2);
            var marked = LegRules.MarkedPlaces(sets, rule).Count;
            var row = M3SettingRow.Begin("Template set", LegRules.SetsHint(marked), new Vector2(backWidth + gap + arrow * 2f, height));
            LegRule? next = null;
            ImGui.SetCursorScreenPos(row.ControlPosition);
            if (M3Widgets.Button("##setBack", backLabel, M3ButtonStyle.Tonal, FontAwesomeIcon.ExchangeAlt, backWidth, back is not null,
                    "The templates in use before the last change.") && back is not null)
                next = back;
            var arrows = row.ControlPosition + new Vector2(backWidth + gap, (height - arrow) * 0.5f);
            var (down, up) = (LegRules.Arrow(sets, chosen, -1, rule), LegRules.Arrow(sets, chosen, 1, rule));
            ImGui.SetCursorScreenPos(arrows);
            if (M3Widgets.IconButton("##setDown", FontAwesomeIcon.ChevronLeft, down.Tip, enabled: down.To is not null) && down.To is not null)
                next = down.To;
            ImGui.SetCursorScreenPos(arrows + new Vector2(arrow, 0f));
            if (M3Widgets.IconButton("##setUp", FontAwesomeIcon.ChevronRight, up.Tip, enabled: up.To is not null) && up.To is not null)
                next = up.To;
            M3SettingRow.End(in row);
            // in line with the row's label
            var indent = M3Style.Spacing(12f, 8f);
            ImGui.Indent(indent);
            var flow = new M3Flow();
            string? mark = null;
            for (var at = 0; at < sets.Count; at++)
            {
                var star = LegRules.IsMarked(rule, sets[at].Label) ? FontAwesomeIcon.Star : FontAwesomeIcon.None;
                flow.Next(M3Widgets.ChipWidth(sets[at].Label, star));
                // an id by position would name another choice once the list changes
                // the chip in use still takes a press while the rule is another form of its body
                if (M3Widgets.Chip($"##set{sets[at].Rule.Template}{sets[at].Rule.Listed}", sets[at].Label, at == chosen, star) && !LegRules.Same(sets[at].Rule, rule))
                    next = sets[at].Rule;
                // the chip is the last thing drawn: it shows no tooltip of its own
                if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) mark = sets[at].Label;
            }
            ImGui.Unindent(indent);
            ImGui.Dummy(new Vector2(0f, M3.Space1));
            // held, not pressed: it changes what every chip does
            var named = LegRules.Renamable(rows, rule) is { } names && LegRules.Names(rows, rule) is { } own
                && M3Widgets.RowHoldButton("Change what the set chips do", "Hold to change", LegRules.SetsLine(names, own), icon: FontAwesomeIcon.Tags);
            if (named) watch.SetRule(rule, nameSets: true);
            else if (mark is not null) watch.SetRule(LegRules.Marking(rule, mark));
            else if (next is not null) watch.SetRule(next);
        }

        private static void DrawListed(SetupWatcher watch, SetupWatcher.LegsView view, LegRule rule)
        {
            Muted($"Leg gear whose own model already has this shape. While one of these is drawn, the choice under \"Template under {LegRules.Shaped}\" applies.");
            if (rule.Models.Count == 0) Muted("None yet.");
            LegRule? next = null;
            for (var at = 0; at < rule.Models.Count; at++)
            {
                var model = rule.Models[at];
                var row = M3SettingRow.Begin(watch.LegLabel(model), null, new Vector2(M3Widgets.IconButtonSize * 3f, M3Widgets.IconButtonSize));
                ImGui.SetCursorScreenPos(row.ControlPosition);
                if (M3Widgets.IconButton($"##legsUp{model}", FontAwesomeIcon.ArrowUp, "Move up", enabled: at > 0)) next = LegRules.Moved(rule, model, -1);
                ImGui.SameLine(0f, 0f);
                if (M3Widgets.IconButton($"##legsDown{model}", FontAwesomeIcon.ArrowDown, "Move down", enabled: at < rule.Models.Count - 1)) next = LegRules.Moved(rule, model, 1);
                ImGui.SameLine(0f, 0f);
                if (M3Widgets.IconButton($"##legsOut{model}", FontAwesomeIcon.Times, "Remove it")) next = LegRules.Without(rule, model);
                M3SettingRow.End(in row);
            }
            // one change a frame, applied after the rows are drawn
            if (next is not null) watch.SetRule(next);
            var addable = view.Legs is { } drawn && !rule.Models.Contains(drawn);
            var why = view.Legs is null ? null : addable ? null : "It is among them already.";
            if (M3Widgets.RowButton("Drawn now: " + view.LegsLabel, "Add", why, M3ButtonStyle.Tonal, FontAwesomeIcon.Plus, addable) && view.Legs is { } add)
                watch.SetRule(LegRules.With(rule, add));
        }
    }

    // not a modal: a pop-up opened and then never drawn keeps the mouse from the game
    private sealed class Asking : M3Window
    {
        private static readonly WindowSizeConstraints Limits = new()
        {
            MinimumSize = new Vector2(380, 0),
            MaximumSize = new Vector2(560, 720),
        };

        private readonly SetupWatcher? setup;
        private readonly IPluginLog log;
        private readonly Action<string>? diag;
        private Question question;
        private ulong askedFor;
        private DateTime askedAt;
        private SetupWatcher.Pending? pending;
        private bool placing;

        public Action<SetupWatcher.Outcome>? Answered { get; set; }

        public Func<bool>? MainOpen { get; set; }

        public Asking(SetupWatcher? setup, IPluginLog log, Action<string>? diag)
            : base("XIV Helper question###XIVHelperQuestion", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings)
        {
            this.setup = setup;
            this.log = log;
            this.diag = diag;
            BlocksGameInput = false;
            Plain(this);
            PositionCondition = ImGuiCond.Always;
            SizeConstraints = Limits;
        }

        public void Ask(Question what, ulong character, SetupWatcher.Pending? asked)
        {
            question = what;
            askedFor = character;
            askedAt = DateTime.UtcNow;
            pending = asked;
            // beside the mouse, not under it: a second click of a double click lands on nothing
            Position = ImGui.GetMousePos() + new Vector2(12, 12);
            placing = true;
            IsOpen = true;
            BringToFront();
            diag?.Invoke($"setup: window asks ({what}): {(what == Question.Save ? asked?.Head : SetupWatch.ForgetQuestion)}");
        }

        public void Drop(string why)
        {
            if (!IsOpen && question == Question.None) return;
            diag?.Invoke($"setup: question dropped ({why})");
            IsOpen = false;
            question = Question.None;
            pending = null;
        }

        // every frame, drawn or not: a question does not outlive its window, its character or its two minutes
        public override void PreOpenCheck()
        {
            if (!IsOpen) return;
            if (setup is null || question == Question.None) Drop("nothing to ask");
            else if (MainOpen?.Invoke() == false) Drop("the setup's page went out of sight");
            else if (SetupWatch.Refusal(askedFor, setup.Look().Character, askedAt, DateTime.UtcNow) is { } stale) Drop(stale);
        }

        // Escape answers "no"
        public override void OnClose()
        {
            if (question != Question.None) Drop("closed without an answer");
            base.OnClose();
        }

        // the library's dialog shape, on a window of our own
        protected override void PreDrawThemed()
        {
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(24f) * M3.Scale);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, M3.ShapeExtraLarge);
        }

        protected override void PostDrawThemed() => ImGui.PopStyleVar(2);

        public override void Draw()
        {
            // placed once per question; after that it stays where the player drags it
            if (placing)
            {
                placing = false;
                Position = null;
            }
            if (setup is null) return;
            try
            {
                DrawQuestion(setup);
            }
            catch (Exception ex)
            {
                // Dalamud shows its error page in a window whose draw threw, until the plugin reloads
                log.Error(ex, "the setup question could not be drawn");
                Drop("it could not be drawn");
                Answered?.Invoke(new SetupWatcher.Outcome(SetupWatcher.Ending.Failed, $"the question could not be shown ({ex.Message}); see the Dalamud log.", Array.Empty<string>()));
            }
        }

        private void DrawQuestion(SetupWatcher setup)
        {
            if (question == Question.Save && pending is { } asked)
            {
                Head(asked.Snapshot is null ? "Nothing to save" : "Save the setup?", asked.Head);
                foreach (var line in asked.Lines) M3Text.Bullet(line);
                if (asked.Snapshot is null)
                {
                    if (Answer("Close") == 0) Drop("answered: no");
                    return;
                }
                switch (Answer("Cancel", ("Save", M3ButtonStyle.Filled)))
                {
                    case 0:
                        Drop("answered: no");
                        break;
                    case 1:
                        Answered?.Invoke(setup.Confirm(asked));
                        Drop("answered: save");
                        break;
                }
            }
            else if (question == Question.Forget)
            {
                Head("Forget the setup?", SetupWatch.ForgetQuestion);
                switch (Answer("Cancel", ("Forget", M3ButtonStyle.Danger)))
                {
                    case 0:
                        Drop("answered: no");
                        break;
                    case 1:
                        Answered?.Invoke(setup.Forget(askedFor, askedAt));
                        Drop("answered: forget");
                        break;
                }
            }
        }

        private static void Head(string headline, string supporting)
        {
            M3Text.Draw(headline, M3TextStyle.Heading, wrap: true);
            ImGui.Dummy(new Vector2(0f, M3.Space2));
            Muted(supporting);
            ImGui.Dummy(new Vector2(0f, M3.Space2));
        }

        // returns the answer pressed (0 = no), or -1
        private static int Answer(string no, (string Label, M3ButtonStyle Style)? yes = null)
        {
            var gap = M3.Space2;
            var width = M3Widgets.ButtonWidth(FontAwesomeIcon.None, no) + (yes is { } wide ? gap + M3Widgets.ButtonWidth(FontAwesomeIcon.None, wide.Label) : 0f);
            ImGui.Dummy(new Vector2(0f, M3.Space3));
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, ImGui.GetContentRegionAvail().X - width));
            var pressed = M3Widgets.Button("##answerNo", no, M3ButtonStyle.Text) ? 0 : -1;
            // a key press on a fresh question lands on the answer that changes nothing
            ImGui.SetItemDefaultFocus();
            if (yes is not { } action) return pressed;
            ImGui.SameLine(0f, gap);
            return M3Widgets.Button("##answerYes", action.Label, action.Style) ? 1 : pressed;
        }
    }
}
