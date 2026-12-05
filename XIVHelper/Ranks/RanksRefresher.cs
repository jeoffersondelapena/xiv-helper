using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace XIVHelper.Ranks;

public enum RefreshPhase
{
    Idle,
    NoKey,
    Running,
    Done,
    Skipped,
    Failed,
}

/// <summary>Where the reading from FF Logs stands; the text is a clause the window completes.</summary>
public sealed record RefreshState(RefreshPhase Phase, string Text, DateTime At, DateTime? Numbers = null)
{
    public bool Busy => Phase == RefreshPhase.Running;
}

/// <summary>Makes the plugin's rankings file from FF Logs' API, off the frame thread, one reading at a time across
/// the game windows.</summary>
public sealed class RanksRefresher : IDisposable
{
    public const int LoginGapMinutes = 30;
    public const int MoveTries = 5;
    public const int MovePauseMs = 100;
    public const int WaitSeconds = 120;
    public const int WaitPollMs = 250;
    public const double KeySeconds = 5;
    public const string LockFile = "job-ranks.lock";

    private readonly string filePath;
    private readonly string keyPath;
    private readonly string lockPath;
    private readonly FflogsClient client;
    private readonly Action<string>? diag;
    private readonly Func<DateTime> clock;
    private readonly CancellationTokenSource stop = new();
    private readonly object gate = new();
    private RefreshState state;
    private Task? running;
    private bool disposed;
    private DateTime keyLooked = DateTime.MinValue;
    private DateTime keyTime;
    private string? keyWhy;

    public TimeSpan Patience { get; init; } = TimeSpan.FromSeconds(WaitSeconds);

    public TimeSpan Poll { get; init; } = TimeSpan.FromMilliseconds(WaitPollMs);

    public RanksRefresher(string folder, FflogsClient client, Action<string>? diag = null, Func<DateTime>? clock = null)
    {
        filePath = Path.Combine(folder, JobRanks.FileName);
        keyPath = Path.Combine(folder, Fflogs.KeyFile);
        lockPath = Path.Combine(folder, LockFile);
        this.client = client;
        this.diag = diag;
        this.clock = clock ?? (() => DateTime.Now);
        state = new RefreshState(RefreshPhase.Idle, "", this.clock());
        keyWhy = ReadKey().Why;
        keyTime = KeyOnDisk();
    }

    public RefreshState State => Volatile.Read(ref state);

    /// <summary>Why FF Logs cannot be asked, or null when the key file holds a key.</summary>
    public string? KeyWhy(DateTime now)
    {
        if ((now - keyLooked).TotalSeconds < KeySeconds) return keyWhy;
        keyLooked = now;
        var onDisk = KeyOnDisk();
        if (onDisk == keyTime) return keyWhy;
        keyTime = onDisk;
        keyWhy = ReadKey().Why;
        diag?.Invoke($"ranks api: the key file changed; {(keyWhy is null ? "it holds a key" : keyWhy)}");
        return keyWhy;
    }

    /// <summary>False while a reading runs and after the unload.</summary>
    public bool Start(bool login, string why)
    {
        lock (gate)
        {
            if (disposed || running is { IsCompleted: false }) return false;
            Volatile.Write(ref state, new RefreshState(RefreshPhase.Running, "asking FF Logs", clock()));
            var token = stop.Token;
            running = Task.Run(() => Run(login, token, why));
            return true;
        }
    }

    public void Dispose()
    {
        Task? last;
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            last = running;
        }
        stop.Cancel();
        // the reading ends by itself on the cancelled token and lets the lock go
        try { last?.Wait(TimeSpan.FromSeconds(2)); }
        catch (AggregateException) { }
        stop.Dispose();
    }

    /// <summary>One reading; the file changes only when all of it was read.</summary>
    public async Task<RefreshState> Run(bool login, CancellationToken cancel, string? what = null)
    {
        var why = what ?? (login ? "login" : "pressed");
        RefreshState end;
        try
        {
            end = await Work(login, why, cancel).ConfigureAwait(false);
        }
        catch (FflogsException ex)
        {
            end = Ended(RefreshPhase.Failed, ex.Message);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            end = Ended(RefreshPhase.Skipped, "the plugin was unloading");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            end = Ended(RefreshPhase.Failed, $"the plugin's config folder could not be used ({Fflogs.Clip(ex.Message)})");
        }
        catch (Exception ex)
        {
            // whatever it is, the page must not stay on "asking"
            end = Ended(RefreshPhase.Failed, $"{ex.GetType().Name}: {Fflogs.Clip(ex.Message)}");
        }
        Volatile.Write(ref state, end);
        diag?.Invoke($"ranks api: {Word(end.Phase)} ({why}): {end.Text}");
        return end;
    }

    // a reading is said over its own numbers, a try that read nothing until newer ones are there
    public static RefreshState Shown(RefreshState state, DateTime? read)
    {
        var past = state.Phase switch
        {
            RefreshPhase.Done => read?.ToUniversalTime() != state.Numbers?.ToUniversalTime(),
            RefreshPhase.Skipped or RefreshPhase.Failed => read is { } at && at.ToUniversalTime() > state.At.ToUniversalTime(),
            _ => false,
        };
        return past ? new RefreshState(RefreshPhase.Idle, "", state.At) : state;
    }

    /// <summary>The state as a sentence for the page.</summary>
    public static string Line(RefreshState state, string? keyWhy, DateTime now) => state.Phase switch
    {
        RefreshPhase.Running => Capital(state.Text) + "...",
        _ when keyWhy is not null => $"FF Logs cannot be asked: {keyWhy}.",
        RefreshPhase.Done => $"Read {Moment.On(state.At, now)}: {state.Text}.",
        RefreshPhase.Skipped => $"Not asked {Moment.On(state.At, now)}: {state.Text}.",
        RefreshPhase.Failed => $"Failed {Moment.On(state.At, now)}: {state.Text}.",
        _ => "FF Logs is asked at every login and when this is pressed.",
    };

    /// <summary>The banner over the numbers after a reading that failed, or null.</summary>
    public static string? Banner(RefreshState shown, bool numbers, DateTime now)
        => shown.Phase == RefreshPhase.Failed ? Line(shown, null, now) + (numbers ? " The numbers below are the earlier ones." : "") : null;

    /// <summary>The line under the Refresh button.</summary>
    public static string Under(RefreshState shown, string? keyWhy, DateTime now)
        => shown.Phase == RefreshPhase.Failed && keyWhy is null ? "Press to try again." : Line(shown, keyWhy, now);

    public static string Ago(int minutes) => minutes switch
    {
        0 => "less than a minute ago",
        1 => "a minute ago",
        _ => $"{minutes} minutes ago",
    };

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    private static string Word(RefreshPhase phase) => phase switch
    {
        RefreshPhase.Done => "done",
        RefreshPhase.Skipped => "not asked",
        RefreshPhase.NoKey => "no key",
        _ => "failed",
    };

    private static string Fresh(int minutes) => $"the numbers were read {Ago(minutes)}, so FF Logs was not asked again";

    private static string Failure(int minutes, string why)
        => $"a reading failed {Ago(minutes)}{(why.Length > 0 ? $" ({why})" : "")}, so FF Logs was not asked again; Refresh asks it now";

    private RefreshState Ended(RefreshPhase phase, string text) => new(phase, text.TrimEnd('.'), clock());

    private void Say(string text)
    {
        Volatile.Write(ref state, new RefreshState(RefreshPhase.Running, text, clock()));
    }

    private async Task<RefreshState> Work(bool login, string why, CancellationToken cancel)
    {
        var (key, missing) = ReadKey();
        if (key is null) return Ended(RefreshPhase.NoKey, missing ?? "no key");
        if (login && Recent(FileRead()) is { } fresh) return Ended(RefreshPhase.Skipped, Fresh(fresh));
        var began = clock().ToUniversalTime();
        var (claimed, waited) = await Hold(cancel).ConfigureAwait(false);
        using var held = claimed;
        if (held is null)
            return Ended(RefreshPhase.Skipped, $"another game window has been asking FF Logs for {Fflogs.Minutes((int)Patience.TotalSeconds)}, and this one did not wait longer");
        if (login)
        {
            // the other window may have finished between the two looks
            if (Recent(FileRead()) is { } since) return Ended(RefreshPhase.Skipped, Fresh(since));
            if (Mark(held) is { } mark && Recent(mark.At) is { } failed) return Ended(RefreshPhase.Skipped, Failure(failed, mark.Why));
        }
        else if (waited)
        {
            // a press that waited takes what the other window made of it meanwhile
            if (FileRead() is { } read && Since(read, began) is { } made) return Ended(RefreshPhase.Skipped, Fresh(made));
            if (Mark(held) is { } mark && Since(mark.At, began) is { } failed) return Ended(RefreshPhase.Skipped, Failure(failed, mark.Why));
        }
        diag?.Invoke($"ranks api: started ({why})");
        Say("asking FF Logs which raid tier is the current one");
        var watch = Stopwatch.StartNew();
        var (start, fault) = Fflogs.ReadStart(await client.Ask(key, Fflogs.StartQuery, clock().ToUniversalTime(), cancel).ConfigureAwait(false));
        if (start is null) return Ended(RefreshPhase.Failed, fault ?? "FF Logs' answer could not be used");
        var reads = start.Tier.Bosses.Count * start.Jobs.Count;
        diag?.Invoke($"ranks api: {start.Tier.Name} (zone {start.Tier.Zone}, difficulty {start.Tier.Difficulty}, partition {Partition(start.Tier)}), "
                     + $"{start.Tier.Bosses.Count} bosses, {start.Jobs.Count} jobs, {reads} reads; {Fflogs.Spent(start.Budget)}, whole again in {Fflogs.Minutes(start.Budget.ResetSeconds)}; "
                     + $"answered in {Took(watch)}");
        // nothing was tried and nothing went wrong: the hour ends by itself
        if (Fflogs.Short(start.Budget, reads, clock()) is { } shortOf) return Ended(RefreshPhase.Skipped, shortOf);
        RefreshState end;
        try
        {
            end = await Read(key, start, cancel).ConfigureAwait(false);
        }
        catch (FflogsException ex)
        {
            end = Ended(RefreshPhase.Failed, ex.Message);
        }
        // the next login does not spend the hour's reads on the same failure
        Mark(held, end.Phase == RefreshPhase.Failed ? (clock().ToUniversalTime(), end.Text) : null);
        return end;
    }

    // reads are spent from the first question on
    private async Task<RefreshState> Read(FflogsKey key, FflogsStart start, CancellationToken cancel)
    {
        var watch = new Stopwatch();
        var bosses = new List<FflogsBossRanks>();
        var budget = start.Budget;
        for (var at = 0; at < start.Tier.Bosses.Count; at++)
        {
            var boss = start.Tier.Bosses[at];
            Say($"reading {boss.Name} ({at + 1} of {start.Tier.Bosses.Count})");
            watch.Restart();
            var answer = await client.Ask(key, Fflogs.RankQuery(start.Tier, boss, start.Jobs), clock().ToUniversalTime(), cancel).ConfigureAwait(false);
            var (ranks, bad) = Fflogs.ReadRanks(answer, boss, start.Jobs);
            if (ranks is null) return Ended(RefreshPhase.Failed, bad ?? $"{boss.Name} could not be read");
            bosses.Add(ranks);
            budget = Fflogs.After(ranks.Budget ?? budget, ranks.Sent);
            diag?.Invoke($"ranks api: {boss.Name}: {ranks.Amounts.Values.Sum(listed => listed.Count)} parses of {ranks.Amounts.Values.Count(listed => listed.Count > 0)} jobs "
                         + $"in {Took(watch)}, {answer.Length / 1024} KB; from {Regions(ranks)}{NoList(start.Jobs, ranks)}");
            if (Fflogs.Uneven(start.Jobs, bosses) is { } uneven) return Ended(RefreshPhase.Failed, uneven);
        }
        var jobs = Fflogs.Combine(start.Jobs, bosses);
        if (jobs.Count == 0) return Ended(RefreshPhase.Failed, $"FF Logs lists no parses for {start.Tier.Name} yet");
        var counted = Fflogs.Counted(bosses);
        var file = Fflogs.Reading(start.Tier, jobs, counted, clock().ToUniversalTime(), Fflogs.Detail(start.Jobs, bosses));
        if (JobRanks.Fault(file) is { } unfit) return Ended(RefreshPhase.Failed, $"what FF Logs sent cannot be used ({unfit})");
        cancel.ThrowIfCancellationRequested();
        try
        {
            await Write(JobRanks.ToJson(file), cancel).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Ended(RefreshPhase.Failed, $"the numbers could not be written ({Fflogs.Clip(ex.Message)})");
        }
        var leftOut = Fflogs.LeftOut(start.Jobs, bosses);
        return Ended(RefreshPhase.Done, $"{jobs.Count} job{(jobs.Count == 1 ? "" : "s")} on {counted} boss{(counted == 1 ? "" : "es")} of {start.Tier.Name}"
                                        + $"{(leftOut.Count > 0 ? $", no list for {string.Join(", ", leftOut)}" : "")}; {Fflogs.Spent(budget)}") with { Numbers = file.Read };
    }

    private static string Partition(FflogsTier tier) => tier.Partition is { } id ? $"{id} \"{tier.PartitionName}\"" : "FF Logs' own choice";

    private static string Took(Stopwatch watch) => (watch.ElapsedMilliseconds / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " s";

    private static string Regions(FflogsBossRanks ranks)
        => ranks.Regions.Count == 0 ? "no region" : string.Join(", ", ranks.Regions.OrderByDescending(region => region.Value).Select(region => $"{region.Key} {region.Value}"));

    private static string NoList(IReadOnlyList<FflogsJob> jobs, FflogsBossRanks ranks)
    {
        var without = jobs.Where(job => ranks.Refused.ContainsKey(job.Slug)).Select(job => $"{job.Name} ({ranks.Refused[job.Slug]})").ToList();
        return without.Count == 0 ? "" : "; no list for " + string.Join(", ", without);
    }

    private DateTime KeyOnDisk()
    {
        try { return File.Exists(keyPath) ? File.GetLastWriteTimeUtc(keyPath) : default; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return keyTime; }
    }

    private (FflogsKey? Key, string? Why) ReadKey()
    {
        try
        {
            return File.Exists(keyPath) ? Fflogs.ReadKey(File.ReadAllText(keyPath)) : (null, $"there is no {Fflogs.KeyFile} in the plugin's config folder");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (null, $"{Fflogs.KeyFile} could not be opened ({Fflogs.Clip(ex.Message)})");
        }
    }

    // a time yet to come is from another clock
    private int? Recent(DateTime? at)
    {
        if (at is not { } then) return null;
        var age = clock().ToUniversalTime() - then.ToUniversalTime();
        return age >= TimeSpan.Zero && age.TotalMinutes < LoginGapMinutes ? (int)age.TotalMinutes : null;
    }

    // made while this window waited
    private int? Since(DateTime at, DateTime began) => at.ToUniversalTime() >= began ? Recent(at) : null;

    private DateTime? FileRead()
    {
        try
        {
            return File.Exists(filePath) && JobRanks.FromJson(File.ReadAllText(filePath)).File is { } file ? file.Read : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // the other window's reading is waited for: what it makes of it counts here too
    private async Task<(FileStream? Held, bool Waited)> Hold(CancellationToken cancel)
    {
        var watch = Stopwatch.StartNew();
        for (var waited = false; ; waited = true)
        {
            if (Claim() is { } held) return (held, waited);
            if (watch.Elapsed >= Patience) return (null, true);
            Say("waiting for the other game window, which is asking FF Logs");
            await Task.Delay(Poll, cancel).ConfigureAwait(false);
        }
    }

    // held open for the reading: a window that dies lets go of it too
    private FileStream? Claim()
    {
        try
        {
            return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException ex) when (ex is not (DirectoryNotFoundException or DriveNotFoundException or PathTooLongException))
        {
            return null;
        }
    }

    // the lock file's text: when and why a reading last failed after spending reads
    private static (DateTime At, string Why)? Mark(FileStream held)
    {
        held.Position = 0;
        using var reader = new StreamReader(held, Encoding.UTF8, false, 256, leaveOpen: true);
        var lines = reader.ReadToEnd().Split('\n', 2);
        return DateTime.TryParse(lines[0].Trim(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at)
            ? (at, lines.Length > 1 ? Fflogs.Clip(lines[1]) : "")
            : null;
    }

    private void Mark(FileStream held, (DateTime At, string Why)? failed)
    {
        try
        {
            held.SetLength(0);
            if (failed is { } mark) held.Write(Encoding.UTF8.GetBytes($"{mark.At.ToString("O", CultureInfo.InvariantCulture)}\n{mark.Why}"));
            held.Flush();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            diag?.Invoke($"ranks api: the lock file could not be written ({Fflogs.Clip(ex.Message)})");
        }
    }

    // whole or not at all: the windows read the file every few seconds
    private async Task Write(string text, CancellationToken cancel)
    {
        var draft = $"{filePath}.{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}.tmp";
        try
        {
            File.WriteAllText(draft, text);
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    File.Move(draft, filePath, overwrite: true);
                    return;
                }
                // a window reading the file: refused as in use or as no access
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < MoveTries)
                {
                }
                await Task.Delay(MovePauseMs, cancel).ConfigureAwait(false);
            }
        }
        catch
        {
            try { File.Delete(draft); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }
}
