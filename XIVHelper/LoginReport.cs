namespace XIVHelper;

public static class LoginReport
{
    public const double HealthWaitSeconds = 90;
    public const double SettleAfterZoneSeconds = 5;
    public const double SettleCapSeconds = 45;
    public const double QuietChatSeconds = 5;
    public const int ReminderMinutes = 30;
    public const string DefaultInstruction = "Paste this line to your assistant.";
    // the exact wording is personal and lives in instruction.txt beside the config, not in the repo
    public static string Instruction { get; set; } = DefaultInstruction;

    // a login line is easy to miss; standing notes repeat until cleared
    public static bool ReminderDue(DateTime? lastShown, DateTime now, bool anyNotes)
        => anyNotes && (lastShown is null || (now - lastShown.Value).TotalMinutes >= ReminderMinutes);

    public static string Reminder(IReadOnlyList<string> attention)
        => "XIV Helper: attention, still open. " + string.Join(" ", attention.Select(p => p.TrimEnd('.') + ".")) + " " + Instruction;

    /// <summary>Print once both layers answered (or the wait ran out) and the login flood has gone quiet, so the line lands last.</summary>
    public static bool ReadyToPrint(double sinceLogin, double? sinceZone, double? sinceChat, bool bothHealthy)
    {
        var healthSettled = bothHealthy || sinceLogin >= HealthWaitSeconds;
        var chatQuiet = sinceChat is null || sinceChat >= QuietChatSeconds;
        var linesSettled = (sinceZone is >= SettleAfterZoneSeconds && chatQuiet) || sinceLogin >= SettleCapSeconds;
        return healthSettled && linesSettled;
    }

    public static string Line(Report iinact, Report browsingway, IReadOnlyList<string> attention, bool waitedOut = false)
    {
        var fine = iinact.Loaded && iinact.Healthy && browsingway.Loaded && browsingway.Healthy;
        if (fine && attention.Count == 0)
            return $"XIV Helper: all good; parser healthy, {browsingway.Status}.";
        var parts = new List<string>();
        if (!fine)
        {
            var parser = iinact.Loaded ? (iinact.Healthy ? "healthy" : "unwell") : iinact.Status;
            var suffix = waitedOut ? $" (still not ready after {HealthWaitSeconds:F0} s)" : "";
            // no advice the command could not follow
            var advice = Doctor.Plan(iinact, browsingway).Count == 0 ? "" : $"; use /helper {Doctor.RepairWords}";
            parts.Add($"IINACT {parser} | Browsingway {browsingway.Status}{suffix}{advice}");
        }
        parts.AddRange(attention);
        var line = "XIV Helper: attention. " + string.Join(" ", parts.Select(p => p.TrimEnd('.') + "."));
        return attention.Count > 0 ? line + " " + Instruction : line;
    }
}
