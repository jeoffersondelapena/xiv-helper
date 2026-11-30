using System.Numerics;
using Dalamud.Bindings.ImGui;
using XIVHelper.HotbarButton;
using XIVHelper.Setup;

namespace XIVHelper;

/// <summary>The plugin's one window: the RSR hotbar button to drag out, and the character's setup with its Save and
/// Forget. Both of those ask first, and neither has a command, because a command recalled from the chat history runs
/// again on one key.</summary>
internal sealed class HelperWindow
{
    private const string Title = "XIV Helper";
    private const float WrapEm = 30;
    private static readonly Vector4 Orange = new(1f, 0.48f, 0.10f, 1f);
    private static readonly Vector4 Amber = new(1f, 0.71f, 0.10f, 1f);

    private enum Question
    {
        None,
        Save,
        Forget,
    }

    private readonly RsrButton? rsrButton;
    private readonly SetupWatcher? setup;
    private readonly Action<string>? diag;
    private bool open;
    private Question question;
    private bool questionNew;
    private ulong askedFor;
    private DateTime askedAt;
    private SetupWatcher.Pending? pending;
    private ulong saidFor;
    private IReadOnlyList<string> said = Array.Empty<string>();

    public HelperWindow(RsrButton? rsrButton, SetupWatcher? setup, Action<string>? diag)
    {
        this.rsrButton = rsrButton;
        this.setup = setup;
        this.diag = diag;
    }

    public void Open() => open = true;

    public void Toggle() => open = !open;

    public void Draw()
    {
        if (open)
        {
            if (ImGui.Begin(Title, ref open, ImGuiWindowFlags.AlwaysAutoResize))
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
            }
            ImGui.End();
        }
        if (setup is not null) DrawQuestion(setup);
        // after the window: the icon follows the mouse outside of it while it is dragged to a hotbar
        rsrButton?.DrawDrag();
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
            pending = watch.Prepare();
            Ask(Question.Save, view.Character, pending.Head);
        }
        if (view.Saved is not null || view.SavedError is not null)
        {
            ImGui.SameLine();
            if (ImGui.Button("Forget...")) Ask(Question.Forget, view.Character, SetupWatch.ForgetQuestion);
        }
        foreach (var line in said) Wrapped(line);
    }

    private void Ask(Question what, ulong character, string words)
    {
        question = what;
        questionNew = true;
        askedFor = character;
        askedAt = DateTime.UtcNow;
        said = Array.Empty<string>();
        diag?.Invoke($"setup: window asks ({what}): {words}");
    }

    private void Dismiss(string why)
    {
        diag?.Invoke($"setup: question dropped ({why})");
        question = Question.None;
        pending = null;
    }

    // A window of its own, not an ImGui pop-up: an open pop-up that stops being drawn (a logout, a cutscene, this
    // window closed by its command) stays open inside ImGui and keeps the mouse from the game.
    private void DrawQuestion(SetupWatcher watch)
    {
        if (question == Question.None) return;
        if (!open)
        {
            Dismiss("the window was closed");
            return;
        }
        if (SetupWatch.Refusal(askedFor, watch.Look().Character, askedAt, DateTime.UtcNow) is { } stale)
        {
            Dismiss(stale);
            return;
        }
        if (questionNew)
        {
            questionNew = false;
            ImGui.SetNextWindowPos(ImGui.GetMousePos() + new Vector2(12, 12));
            ImGui.SetNextWindowFocus();
        }
        var keep = true;
        var title = (question == Question.Save ? "Save the setup?" : "Forget the setup?") + "###XIVHelperQuestion";
        if (ImGui.Begin(title, ref keep, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings))
        {
            if (question == Question.Save && pending is { } asked)
            {
                Wrapped(asked.Head);
                foreach (var line in asked.Lines) Wrapped("- " + line);
                ImGui.Spacing();
                if (asked.Snapshot is not null)
                {
                    if (ImGui.Button("Save"))
                    {
                        said = watch.Confirm(asked);
                        keep = false;
                    }
                    ImGui.SameLine();
                }
                if (ImGui.Button(asked.Snapshot is null ? "Close" : "Cancel")) keep = false;
                // a key press on a fresh question lands on the answer that changes nothing
                ImGui.SetItemDefaultFocus();
            }
            else if (question == Question.Forget)
            {
                Wrapped(SetupWatch.ForgetQuestion);
                ImGui.Spacing();
                if (ImGui.Button("Forget"))
                {
                    said = watch.Forget(askedFor, askedAt);
                    keep = false;
                }
                ImGui.SameLine();
                if (ImGui.Button("Cancel")) keep = false;
                ImGui.SetItemDefaultFocus();
            }
            else keep = false;
        }
        ImGui.End();
        if (!keep) Dismiss("answered or closed");
    }

    // an auto-sized window has no width of its own to wrap at
    private static void Wrapped(string text)
    {
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + ImGui.GetFontSize() * WrapEm);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
    }
}
