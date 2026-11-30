using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using XIVHelper.HotbarButton;
using XIVHelper.Setup;

namespace XIVHelper;

/// <summary>The plugin's window, and the question it asks before the setup is saved or forgotten.</summary>
internal sealed class HelperWindow
{
    private const float WrapEm = 30;
    private static readonly Vector4 Orange = new(1f, 0.48f, 0.10f, 1f);
    private static readonly Vector4 Amber = new(1f, 0.71f, 0.10f, 1f);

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

    public HelperWindow(RsrButton? rsrButton, SetupWatcher? setup, Action<string>? diag)
    {
        this.rsrButton = rsrButton;
        asking = new Asking(setup, diag);
        main = new Main(rsrButton, setup, asking);
        asking.Answered = main.Say;
        asking.MainOpen = () => main.IsOpen;
        windows.AddWindow(main);
        windows.AddWindow(asking);
    }

    public void Open() => main.IsOpen = true;

    public void Toggle()
    {
        main.Toggle();
        // at once: with the interface hidden no frame is drawn to notice the close
        if (!main.IsOpen) asking.Drop("the window was closed");
    }

    // Dalamud's window menu is an ImGui pop-up, and a pinned window ignores Escape
    private static void Plain(Window window)
    {
        window.AllowPinning = false;
        window.AllowClickthrough = false;
        window.AllowBackgroundBlur = false;
    }

    public void Draw()
    {
        windows.Draw();
        // after the windows: the icon follows the mouse outside of them while it is dragged to a hotbar
        rsrButton?.DrawDrag();
    }

    // an auto-sized window has no width of its own to wrap at
    private static void Wrapped(string text)
    {
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + ImGui.GetFontSize() * WrapEm);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
    }

    private sealed class Main : Window
    {
        private readonly RsrButton? rsrButton;
        private readonly SetupWatcher? setup;
        private readonly Asking asking;
        private ulong saidFor;
        private IReadOnlyList<string> said = Array.Empty<string>();

        public Main(RsrButton? rsrButton, SetupWatcher? setup, Asking asking)
            : base("XIV Helper###XIVHelperMain", ImGuiWindowFlags.AlwaysAutoResize)
        {
            this.rsrButton = rsrButton;
            this.setup = setup;
            this.asking = asking;
            Plain(this);
        }

        /// <summary>What a save or a forget did, shown under the buttons.</summary>
        public void Say(IReadOnlyList<string> lines) => said = lines;

        public override void OnClose() => asking.Drop("the window was closed");

        public override void Draw()
        {
            ImGui.TextDisabled("RSR hotbar button");
            if (rsrButton is null) Wrapped("It could not be set up in this session; see the Dalamud log.");
            else rsrButton.DrawSection();
            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();
            ImGui.TextDisabled("Setup");
            if (setup is null) Wrapped("The setup watch could not be set up in this session; see the Dalamud log.");
            else DrawSetup(setup);
            if (setup is null) return;
            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();
            ImGui.TextDisabled("Body by leg gear");
            DrawLegs(setup);
        }

        private static void Coloured(Vector4 colour, string text)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, colour);
            Wrapped(text);
            ImGui.PopStyleColor();
        }

        private static void DrawLegs(SetupWatcher watch)
        {
            var view = watch.LookLegs();
            if (view.Character == 0)
            {
                Wrapped("Log in on a character to see its rule.");
                return;
            }
            Wrapped($"Leg gear drawn now: {view.LegsLabel}.");
            if (view.RuleError is { } broken) Coloured(Amber, broken);
            if (view.Rule is { } rule)
            {
                var on = rule.On;
                if (ImGui.Checkbox("Switch templates by leg gear", ref on)) watch.SetRule(rule with { On = on });
                var template = view.TemplateName ?? "";
                Wrapped(LegRules.RuleLine(template, view.ListedName));
                if (rule.Models.Count == 0) Wrapped("- none yet");
                foreach (var model in rule.Models) Wrapped("- " + watch.LegLabel(model));
                var state = LegRules.StateLine(view.State, template, view.ListedName, view.Unfit);
                if (view.State == LegState.Unfit) Coloured(Amber, state);
                else Wrapped(state);
                if (view.Fault is { } fault) Coloured(Orange, fault);
            }
            else if (view.RuleError is null) Wrapped(LegRules.StateLine(LegState.NoRule, "", null));

            // a header and radio buttons, not combos: a combo's list is an ImGui pop-up
            if (!ImGui.CollapsingHeader("Change the rule")) return;
            if (view.Rows.Count == 0 || view.Profile is not { } profile)
                Wrapped("Customize+ lists no templates of a profile of this character's own, so there is none to pick.");
            else
            {
                var fits = view.Rule is { } current && current.Profile == profile ? current : null;
                Wrapped("Ticked under other leg gear:");
                foreach (var row in view.Rows)
                {
                    var picked = fits?.Template == row.Id;
                    if (!ImGui.RadioButton($"{row.Name}##legsTemplate{row.Id}", picked) || picked) continue;
                    // a rule made or moved here starts switched off: one click must not change how the character looks
                    watch.SetRule(new LegRule
                    {
                        On = fits?.On ?? false,
                        Profile = profile,
                        Template = row.Id,
                        Listed = fits is null ? "" : fits.Listed == row.Id ? fits.Template : fits.Listed,
                        Models = view.Rule?.Models.ToList() ?? new List<int>(),
                    });
                }
                if (fits is not null)
                {
                    Wrapped("Ticked in its place while listed leg gear is drawn:");
                    if (ImGui.RadioButton("nothing##legsListedNone", fits.Listed.Length == 0) && fits.Listed.Length > 0) watch.SetRule(fits with { Listed = "" });
                    foreach (var row in view.Rows)
                    {
                        if (row.Id == fits.Template) continue;
                        var picked = fits.Listed == row.Id;
                        if (ImGui.RadioButton($"{row.Name}##legsListed{row.Id}", picked) && !picked) watch.SetRule(fits with { Listed = row.Id });
                    }
                }
            }
            if (view.Rule is { } listed)
            {
                var addable = view.Legs is { } drawn && !listed.Models.Contains(drawn);
                ImGui.BeginDisabled(!addable);
                if (ImGui.Button("Add the leg gear drawn now") && view.Legs is { } add) watch.SetRule(LegRules.With(listed, add));
                ImGui.EndDisabled();
                foreach (var model in listed.Models)
                    if (ImGui.Button($"Take out {watch.LegLabel(model)}##legsOut{model}")) watch.SetRule(LegRules.Without(listed, model));
                if (ImGui.Button("Remove the rule")) watch.SetRule(null);
            }
            Wrapped(LegRules.Hint(view.Watched));
        }

        private void DrawSetup(SetupWatcher watch)
        {
            var view = watch.Look();
            if (view.Character != saidFor)
            {
                saidFor = view.Character;
                said = Array.Empty<string>();
            }
            if (view.Character == 0)
            {
                Wrapped("Log in on a character to see its setup.");
                return;
            }
            var state = SetupWatch.Bar(view.Verdict).Text;
            switch (view.Verdict)
            {
                case SetupVerdict.Changed: ImGui.TextColored(Orange, state); break;
                case SetupVerdict.Unknown: ImGui.TextColored(Amber, state); break;
                case SetupVerdict.Hidden: Wrapped("No setup is saved for this character, so nothing is watched."); break;
                default: ImGui.TextUnformatted(state); break;
            }
            if (view.Saved is { } saved) Wrapped($"Saved on {SetupWatch.When(saved.SavedAt)}: {SetupWatch.Summary(saved)}.");
            if (view.Verdict is SetupVerdict.Changed or SetupVerdict.Unknown)
            {
                Wrapped(view.Verdict == SetupVerdict.Changed ? "Different now:" : "Not checked:");
                foreach (var line in view.Lines) Wrapped("- " + line);
            }
            // read only while a setup is watched, so only then is it current
            if (view.Template is not null && view.Verdict != SetupVerdict.Hidden && view.SavedError is null)
                Wrapped($"Customize+ template in use: {view.Template}" + (view.Profile is null ? "" : $" (profile \"{view.Profile}\")"));

            ImGui.Spacing();
            var showName = view.ShowName;
            if (ImGui.Checkbox("Name the template in the info bar", ref showName)) watch.SetShowName(showName);

            if (ImGui.Button(view.Saved is null ? "Save this as the setup..." : "Save the current state..."))
            {
                said = Array.Empty<string>();
                asking.Ask(Question.Save, view.Character, watch.Prepare());
            }
            if (view.Saved is not null || view.SavedError is not null)
            {
                ImGui.SameLine();
                if (ImGui.Button("Forget..."))
                {
                    said = Array.Empty<string>();
                    asking.Ask(Question.Forget, view.Character, null);
                }
            }
            foreach (var line in said) Wrapped(line);
        }
    }

    /// <summary>A window, not an ImGui pop-up: one of those left open and no longer drawn keeps the mouse from the game.</summary>
    private sealed class Asking : Window
    {
        private const string Id = "###XIVHelperQuestion";
        private readonly SetupWatcher? setup;
        private readonly Action<string>? diag;
        private Question question;
        private ulong askedFor;
        private DateTime askedAt;
        private SetupWatcher.Pending? pending;
        private bool placing;

        public Action<IReadOnlyList<string>>? Answered { get; set; }

        public Func<bool>? MainOpen { get; set; }

        public Asking(SetupWatcher? setup, Action<string>? diag)
            : base("Question" + Id, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings)
        {
            this.setup = setup;
            this.diag = diag;
            Plain(this);
            PositionCondition = ImGuiCond.Always;
        }

        public void Ask(Question what, ulong character, SetupWatcher.Pending? asked)
        {
            question = what;
            askedFor = character;
            askedAt = DateTime.UtcNow;
            pending = asked;
            WindowName = (what == Question.Save ? "Save the setup?" : "Forget the setup?") + Id;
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
            else if (MainOpen?.Invoke() == false) Drop("the window was closed");
            else if (SetupWatch.Refusal(askedFor, setup.Look().Character, askedAt, DateTime.UtcNow) is { } stale) Drop(stale);
        }

        // the close button and Escape answer "no"
        public override void OnClose()
        {
            if (question != Question.None) Drop("closed without an answer");
        }

        public override void Draw()
        {
            // placed once per question; after that it stays where the player drags it
            if (placing)
            {
                placing = false;
                Position = null;
            }
            if (setup is null) return;
            if (question == Question.Save && pending is { } asked)
            {
                Wrapped(asked.Head);
                foreach (var line in asked.Lines) Wrapped("- " + line);
                ImGui.Spacing();
                if (asked.Snapshot is not null)
                {
                    if (ImGui.Button("Save"))
                    {
                        Answered?.Invoke(setup.Confirm(asked));
                        Drop("answered: save");
                    }
                    ImGui.SameLine();
                }
                if (ImGui.Button(asked.Snapshot is null ? "Close" : "Cancel")) Drop("answered: no");
                // a key press on a fresh question lands on the answer that changes nothing
                ImGui.SetItemDefaultFocus();
            }
            else if (question == Question.Forget)
            {
                Wrapped(SetupWatch.ForgetQuestion);
                ImGui.Spacing();
                if (ImGui.Button("Forget"))
                {
                    Answered?.Invoke(setup.Forget(askedFor, askedAt));
                    Drop("answered: forget");
                }
                ImGui.SameLine();
                if (ImGui.Button("Cancel")) Drop("answered: no");
                ImGui.SetItemDefaultFocus();
            }
        }
    }
}
