using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using RebornMaterial;
using XIVHelper.HotbarButton;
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
    private readonly IPluginLog log;
    private bool frameFailed;

    /// <param name="run">Sends a chat command; false when no plugin took it.</param>
    public HelperWindow(IDalamudPluginInterface pluginInterface, RsrButton? rsrButton, SetupWatcher? setup, IPluginLog log, Action<string>? diag,
                        Func<string, bool>? run = null)
    {
        this.rsrButton = rsrButton;
        this.log = log;
        try
        {
            // the size GatherBuddy Reborn draws the library's components at
            M3.ElementBaseline = 0.75f;
            M3.Initialize(pluginInterface);
            M3Brand.Name = Product;
            M3Brand.FallbackIcon = FontAwesomeIcon.LifeRing;
            asking = new Asking(setup, log, diag);
            main = new Main(rsrButton, setup, asking, command =>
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
        }
        catch
        {
            M3.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        windows.RemoveAllWindows();
        M3.Dispose();
    }

    public void Open() => main.OpenAndRestore();

    /// <summary>Opens the window on the setup's page, for a click on the info bar entry.</summary>
    public void OpenSetup()
    {
        main.ShowSetup();
        main.OpenAndRestore();
    }

    public void Toggle()
    {
        main.Toggle();
        // at once: with the interface hidden no frame is drawn to notice the close
        if (!main.IsOpen) asking.Drop("the window was closed");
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
        private const string SetupPage = "setup";
        private static readonly Vector2 FirstSize = new(820, 600);
        private static readonly WindowSizeConstraints Limits = new()
        {
            MinimumSize = new Vector2(420, 300),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };

        private readonly RsrButton? rsrButton;
        private readonly SetupWatcher? setup;
        private readonly Asking asking;
        private readonly Func<string, bool> run;
        private ulong saidFor;
        private SetupWatcher.Outcome? said;
        private SetupSnapshot? factsOf;
        private List<SetupFact> facts = new();

        // a new id: the window that sized itself left a size behind under the old one
        public Main(RsrButton? rsrButton, SetupWatcher? setup, Asking asking, Func<string, bool> run)
            : base($"{Product}###XIVHelperWindow", "xivhelper", Product, Product, FirstSize, Limits)
        {
            this.rsrButton = rsrButton;
            this.setup = setup;
            this.asking = asking;
            this.run = run;
            BlocksGameInput = false;
            Plain(this);
            AddPage(new M3Page("button", "Rotation button", FontAwesomeIcon.Crosshairs, "Combat",
                "A hotbar button that shows whether Rotation Solver Reborn runs, and switches it.", DrawButton));
            AddPage(new M3Page(SetupPage, "Setup", FontAwesomeIcon.UserCheck, "Look",
                "Whether this character's mods and Customize+ edits are still as saved.", DrawSetup, badge: Badge));
            AddPage(new M3Page("legs", "Body by leg gear", FontAwesomeIcon.Socks, "Look",
                "Ticks one Customize+ template or another by the leg gear that is drawn.", DrawLegs));
        }

        public void ShowSetup() => ShowPage(SetupPage);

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
            base.OnClose();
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

        protected override float NavigationFooterHeight(bool expanded)
            => Word() is null ? 0f : (expanded ? M3Widgets.PillSize(string.Empty).Y : M3Widgets.IconButtonSize) + 2f * M3.Scale;

        protected override void DrawNavigationFooter(float width, bool expanded)
        {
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
            using var card = M3Card.Begin("##rsr", "Rotation Solver Reborn", FontAwesomeIcon.Crosshairs);
            if (rsrButton is null)
            {
                Note("##buttonMissing", "The button could not be set up in this session; see the Dalamud log.", M3Severity.Error, FontAwesomeIcon.ExclamationTriangle);
                return;
            }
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
                if (M3Widgets.RowSwitch("Name the template in the info bar", ref showName, "Adds the Customize+ template in use to the setup entry.")) setup.SetShowName(showName);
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
            if (!ReferenceEquals(saved, factsOf))
            {
                factsOf = saved;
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
            var row = M3SettingRow.Begin("Template set", "One press puts both templates of a set in place. The arrows step through them.",
                new Vector2(backWidth + gap + arrow * 2f, height));
            LegRule? next = null;
            ImGui.SetCursorScreenPos(row.ControlPosition);
            if (M3Widgets.Button("##setBack", backLabel, M3ButtonStyle.Tonal, FontAwesomeIcon.ExchangeAlt, backWidth, back is not null,
                    "The templates in use before the last change.") && back is not null)
                next = back;
            var arrows = row.ControlPosition + new Vector2(backWidth + gap, (height - arrow) * 0.5f);
            var (down, up) = (LegRules.Step(sets, chosen, -1), LegRules.Step(sets, chosen, 1));
            ImGui.SetCursorScreenPos(arrows);
            if (M3Widgets.IconButton("##setDown", FontAwesomeIcon.ChevronLeft, "One choice down the list", enabled: down is not null) && down is not null)
                next = down;
            ImGui.SetCursorScreenPos(arrows + new Vector2(arrow, 0f));
            if (M3Widgets.IconButton("##setUp", FontAwesomeIcon.ChevronRight, "One choice up the list", enabled: up is not null) && up is not null)
                next = up;
            M3SettingRow.End(in row);
            // in line with the row's label
            var indent = M3Style.Spacing(12f, 8f);
            ImGui.Indent(indent);
            var flow = new M3Flow();
            for (var at = 0; at < sets.Count; at++)
            {
                flow.Next(M3Widgets.ChipWidth(sets[at].Label));
                // an id by position would name another choice once the list changes
                // the chip in use still takes a press while the rule is another form of its body
                if (M3Widgets.Chip($"##set{sets[at].Rule.Template}{sets[at].Rule.Listed}", sets[at].Label, at == chosen) && !LegRules.Same(sets[at].Rule, rule))
                    next = sets[at].Rule;
            }
            ImGui.Unindent(indent);
            ImGui.Dummy(new Vector2(0f, M3.Space1));
            // held, not pressed: it changes what every chip does
            var named = LegRules.Renamable(rows, rule) is { } names && LegRules.Names(rows, rule) is { } own
                && M3Widgets.RowHoldButton("Change what the set chips do", "Hold to change", LegRules.SetsLine(names, own), icon: FontAwesomeIcon.Tags);
            if (named) watch.SetRule(rule, nameSets: true);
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
