using Dalamud.Game;
using Dalamud.Game.Gui.Dtr;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace XIVHelper.Ranks;

/// <summary>Game side of <see cref="RanksReader"/>: the game's job table, the login, and the entry in the server info
/// bar. Frame thread only.</summary>
internal sealed class RanksWatcher : IDisposable
{
    public sealed record View(RanksFile? File, string? Error, IReadOnlyList<RankRow> Rows, bool InBar, BarStyle Style);

    private readonly IDtrBarEntry entry;
    private readonly IClientState clientState;
    private readonly SettingsStore settings;
    private readonly Action<string>? diag;
    private readonly RanksReader reader;
    private bool loggedIn;
    private string shownText = "";
    private string shownTooltip = "";
    private BarStyle shownStyle;

    public Action? OpenWindow { get; set; }

    public RanksWatcher(IDalamudPluginInterface pluginInterface, IDtrBar dtrBar, IClientState clientState, IDataManager data, SettingsStore settings,
                        Action<string>? diag)
    {
        this.clientState = clientState;
        this.settings = settings;
        this.diag = diag;
        // before the entry is taken: a throw here leaves nothing behind
        reader = new RanksReader(Path.Combine(pluginInterface.ConfigDirectory.FullName, JobRanks.FileName), JobRanks.Table(GameJobs(data)), diag);
        loggedIn = clientState.IsLoggedIn;
        entry = dtrBar.Get(JobRanks.BarTitle);
        try
        {
            entry.Shown = false;
            entry.OnClick = _ => Clicked();
            Show();
        }
        catch
        {
            entry.Remove();
            throw;
        }
        settings.Changed += Show;
    }

    public void Dispose()
    {
        settings.Changed -= Show;
        entry.Remove();
    }

    public View Look() => new(reader.Reading, reader.Error, reader.Rows, settings.Current.RanksInBar, settings.Current.RanksBar);

    public void SetInBar(bool on) => settings.Change(current => current with { RanksInBar = on }, $"job ranks in the info bar {(on ? "on" : "off")}");

    public void SetStyle(BarStyle style) => settings.Change(current => current with { RanksBar = style }, $"job ranks in the info bar as {style}");

    public void Tick(DateTime now)
    {
        var inGame = clientState.IsLoggedIn;
        var login = inGame && !loggedIn;
        loggedIn = inGame;
        // also when the file is as it was: the tooltip tells the reading's age
        if (reader.Follow(now, login)) Show();
    }

    // English names whatever the client's language: the file names the jobs as FF Logs does
    private static IEnumerable<JobInfo> GameJobs(IDataManager data)
    {
        foreach (var job in data.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>(ClientLanguage.English))
        {
            if (job.JobIndex == 0) continue;
            JobRole? role = job.Role switch { 1 => JobRole.Tank, 4 => JobRole.Healer, 2 or 3 => JobRole.Dps, _ => null };
            if (role is { } known) yield return new JobInfo(job.NameEnglish.ExtractText(), job.Abbreviation.ExtractText(), known);
        }
    }

    private void Show()
    {
        var style = settings.Current.RanksBar;
        if (reader.Entry(settings.Current.RanksInBar, style, DateTime.Now) is not { } shown)
        {
            if (entry.Shown)
            {
                entry.Shown = false;
                diag?.Invoke("ranks: info bar entry hidden");
            }
            shownText = shownTooltip = "";
            return;
        }
        var text = JobRanks.BarText(shown.Parts);
        if (text != shownText || style != shownStyle)
        {
            var builder = new SeStringBuilder();
            foreach (var (run, colour) in shown.Parts)
            {
                if (colour == 0) builder.AddText(run);
                else builder.AddUiForeground(run, colour);
            }
            entry.Text = builder.Build();
            shownText = text;
            shownStyle = style;
            diag?.Invoke($"ranks: info bar says {text} ({style})");
        }
        if (shown.Tooltip != shownTooltip)
        {
            entry.Tooltip = shown.Tooltip;
            shownTooltip = shown.Tooltip;
        }
        if (!entry.Shown) entry.Shown = true;
    }

    private void Clicked()
    {
        diag?.Invoke("ranks: entry clicked");
        OpenWindow?.Invoke();
    }
}
