using System.Net;
using Dalamud.Game;
using Dalamud.Game.Gui.Dtr;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Networking.Http;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace XIVHelper.Ranks;

/// <summary>Game side of <see cref="RanksReader"/> and <see cref="RanksRefresher"/>: the game's job table, the login,
/// and the entry in the server info bar. Frame thread only.</summary>
internal sealed class RanksWatcher : IDisposable
{
    public sealed record View(RanksFile? File, string? Error, IReadOnlyList<RankRow> Rows, bool InBar, BarStyle Style, RefreshState Refresh, string? KeyWhy);

    private readonly IDtrBarEntry entry;
    private readonly IClientState clientState;
    private readonly SettingsStore settings;
    private readonly Action<string>? diag;
    private readonly RanksReader reader;
    private readonly HappyEyeballsCallback connect;
    private readonly FflogsClient client;
    private readonly RanksRefresher refresher;
    private bool loggedIn;
    private RefreshState seen;
    private string shownText = "";
    private string shownTooltip = "";
    private BarStyle shownStyle;

    public Action? OpenWindow { get; set; }

    /// <summary>The character's switch over all the plugin's info bar entries; set by the plugin, on while it is not.</summary>
    public Func<bool>? BarOn { get; set; }

    /// <summary>Called when that switch may have changed: the entry goes or comes back at once.</summary>
    public void BarSwitched() => Show();

    public RanksWatcher(IDalamudPluginInterface pluginInterface, IDtrBar dtrBar, IClientState clientState, IDataManager data, SettingsStore settings,
                        Action<string>? diag)
    {
        this.clientState = clientState;
        this.settings = settings;
        this.diag = diag;
        // before the entry is taken: a throw here leaves nothing behind
        var folder = pluginInterface.ConfigDirectory.FullName;
        reader = new RanksReader(Path.Combine(folder, JobRanks.FileName), JobRanks.Table(GameJobs(data)), diag);
        loggedIn = clientState.IsLoggedIn;
        entry = dtrBar.Get(JobRanks.BarTitle);
        try
        {
            entry.Shown = false;
            entry.OnClick = _ => Clicked();
            // Dalamud's own way to connect: an address family that leads nowhere does not hold the request up
            connect = new HappyEyeballsCallback();
            client = new FflogsClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, ConnectCallback = connect.ConnectCallback });
            refresher = new RanksRefresher(folder, client, diag);
            seen = refresher.State;
            Show();
        }
        catch
        {
            entry.Remove();
            refresher?.Dispose();
            client?.Dispose();
            connect?.Dispose();
            throw;
        }
        settings.Changed += Show;
        // loaded on a character already in the game, the plugin has missed that login
        if (loggedIn) refresher.Start(login: true, "loaded in the game");
    }

    public void Dispose()
    {
        settings.Changed -= Show;
        entry.Remove();
        DropClient();
    }

    private void DropClient()
    {
        refresher.Dispose();
        client.Dispose();
        connect.Dispose();
    }

    // the state the tick last saw: the file was read with it
    public View Look()
        => new(reader.Reading, reader.Error, reader.Rows, settings.Current.RanksInBar, settings.Current.RanksBar,
            RanksRefresher.Shown(seen, reader.Reading?.Read), refresher.KeyWhy(DateTime.Now));

    /// <summary>Asks FF Logs again now; false while a reading is under way.</summary>
    public bool Refresh()
    {
        var started = refresher.Start(login: false, "pressed");
        diag?.Invoke($"ranks: Refresh pressed{(started ? "" : " while a reading was under way")}");
        return started;
    }

    public void SetInBar(bool on) => settings.Change(current => current with { RanksInBar = on }, $"job ranks in the info bar {(on ? "on" : "off")}");

    public void SetStyle(BarStyle style) => settings.Change(current => current with { RanksBar = style }, $"job ranks in the info bar as {style}");

    public void Tick(DateTime now)
    {
        var inGame = clientState.IsLoggedIn;
        var login = inGame && !loggedIn;
        loggedIn = inGame;
        if (login) refresher.Start(login: true, "login");
        // a reading that ended is said over its own numbers, so the file is read at once
        var state = refresher.State;
        var ended = !ReferenceEquals(state, seen) && !state.Busy;
        seen = state;
        // also when the file is as it was: the tooltip tells the reading's age
        if (reader.Follow(now, login ? "login" : ended ? "a reading ended" : null)) Show();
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
        if (reader.Entry(BarSwitch.Ranks(BarOn?.Invoke() ?? true, settings.Current), style, DateTime.Now) is not { } shown)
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
