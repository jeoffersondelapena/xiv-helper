namespace XIVHelper.Ranks;

/// <summary>The reading as it lies in the config folder, and what the info bar makes of it.</summary>
public sealed class RanksReader
{
    public const double FollowSeconds = 5;

    private readonly string path;
    private readonly IReadOnlyDictionary<string, JobInfo> jobs;
    private readonly Action<string>? diag;
    private DateTime fileTime;
    private DateTime lastCheck = DateTime.MinValue;
    private string? saidError;

    public RanksFile? Reading { get; private set; }

    public string? Error { get; private set; }

    public IReadOnlyList<RankRow> Rows { get; private set; } = Array.Empty<RankRow>();

    public RanksReader(string path, IReadOnlyDictionary<string, JobInfo> jobs, Action<string>? diag = null)
    {
        this.path = path;
        this.jobs = jobs;
        this.diag = diag;
        Load("at load");
    }

    /// <summary>Reads the file again at once for the reason given, else every few seconds when it changed. True when
    /// it looked.</summary>
    public bool Follow(DateTime now, string? atOnce = null)
    {
        if (atOnce is not null)
        {
            Load(atOnce);
            return true;
        }
        if ((now - lastCheck).TotalSeconds < FollowSeconds) return false;
        lastCheck = now;
        if (OnDisk() != fileTime) Load("the file changed on disk");
        // caught half written, it can keep the time it was first seen with
        else if (Error is not null) Load("read again after a failure");
        return true;
    }

    /// <summary>The info bar entry as runs of text with its tooltip, or null for no entry.</summary>
    public (List<(string Text, ushort Colour)> Parts, string Tooltip)? Entry(bool inBar, BarStyle style, DateTime now)
    {
        if (Reading is null || !inBar) return null;
        var parts = JobRanks.Bar(Rows, style);
        return parts.Count == 0 ? null : (parts, JobRanks.Tooltip(Reading, now));
    }

    private DateTime OnDisk()
    {
        try { return File.Exists(path) ? File.GetLastWriteTimeUtc(path) : default; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return fileTime; }
    }

    private void Load(string why)
    {
        Reading = null;
        Error = null;
        Rows = Array.Empty<RankRow>();
        fileTime = default;
        try
        {
            if (File.Exists(path))
            {
                fileTime = File.GetLastWriteTimeUtc(path);
                var (read, fault) = JobRanks.FromJson(File.ReadAllText(path));
                if (read is null) Error = JobRanks.Unreadable(fault ?? "no reason given");
                else
                {
                    Reading = read;
                    Rows = JobRanks.Rows(read, jobs);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error = JobRanks.Unreadable(ex.Message);
        }
        // a file that stays broken is read every few seconds and said once
        if (Error is null || Error != saidError) diag?.Invoke(JobRanks.LoadedTrace(Reading, Rows, Error, why));
        saidError = Error;
    }
}
