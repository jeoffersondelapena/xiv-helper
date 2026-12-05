using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using XIVHelper.Ranks;
using Xunit;

namespace XIVHelper.Tests;

public sealed class RanksRefresherTests : IDisposable
{
    private const string Id = "0b6f2a5e-1111-2222-3333-444455556666";
    private const string Secret = "s3cr3tS3cr3tS3cr3tS3cr3tS3cr3tS3cr3tS3cr";
    private const string Player = "Somebody Else";

    private static readonly JobInfo[] Game =
    {
        new("Paladin", "PLD", JobRole.Tank), new("Warrior", "WAR", JobRole.Tank), new("Dark Knight", "DRK", JobRole.Tank),
        new("White Mage", "WHM", JobRole.Healer), new("Scholar", "SCH", JobRole.Healer), new("Sage", "SGE", JobRole.Healer),
        new("Monk", "MNK", JobRole.Dps), new("Samurai", "SAM", JobRole.Dps), new("Viper", "VPR", JobRole.Dps), new("Black Mage", "BLM", JobRole.Dps),
    };

    private static readonly Dictionary<string, JobInfo> Jobs = JobRanks.Table(Game);

    /// <summary>FF Logs as the plugin meets it: the token, the opening question and one question a boss.</summary>
    private sealed class Site : HttpMessageHandler
    {
        public readonly List<string> Asked = new();
        public readonly List<(int Id, string Name)> Bosses = new() { (101, "First"), (102, "Second"), (103, "Third") };
        public readonly List<(string Name, string Slug)> Specs = Game.Select(job => (job.Name, job.Name.Replace(" ", ""))).ToList();
        public readonly Dictionary<(int Boss, string Slug), double[]> Amounts = new();
        public readonly Dictionary<(int Boss, string Slug), string> Refused = new();
        public readonly HashSet<(int Boss, string Slug)> Damaged = new();
        public readonly HashSet<string> Tokens = new();
        public string Secret = RanksRefresherTests.Secret;
        public string? Valid;
        public double DatabaseSpent = 32;
        public bool Tier = true;
        public Func<string, HttpResponseMessage?>? Instead;
        public TaskCompletionSource? Hold;

        public int Count(string what)
        {
            lock (Asked) return Asked.Count(asked => asked == what);
        }

        public List<string> Sequence()
        {
            lock (Asked) return Asked.ToList();
        }

        public static HttpResponseMessage Json(HttpStatusCode status, string body)
            => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

        private JsonObject Rate() => new()
        {
            ["limitPerHour"] = 1000, ["pointsSpentThisHour"] = 48.59 + DatabaseSpent, ["pointsResetIn"] = 1800,
            ["databaseLimitPerHour"] = 250, ["databasePointsSpentThisHour"] = DatabaseSpent,
        };

        private static JsonObject Zone(int id, string name, int players, IEnumerable<(int Id, string Name)> bosses) => new()
        {
            ["id"] = id, ["name"] = name,
            ["difficulties"] = new JsonArray(new JsonObject { ["id"] = 101, ["name"] = "Savage", ["sizes"] = new JsonArray(players) },
                new JsonObject { ["id"] = 100, ["name"] = "Normal", ["sizes"] = new JsonArray(players) }),
            ["partitions"] = new JsonArray(new JsonObject { ["id"] = 5, ["name"] = "Standard Comps (7.4)", ["default"] = false },
                new JsonObject { ["id"] = 7, ["name"] = "Standard Comps (7.5)", ["default"] = true },
                new JsonObject { ["id"] = 9, ["name"] = "Standard Comps (7.5)", ["default"] = true }),
            ["encounters"] = new JsonArray(bosses.Select(boss => (JsonNode)new JsonObject { ["id"] = boss.Id, ["name"] = boss.Name }).ToArray()),
        };

        private string Start()
        {
            var zones = new JsonArray(Zone(77, "A Tower", 48, new[] { (901, "Tower Boss") }), Zone(68, "Old Tier", 8, new[] { (801, "Old Boss") }));
            if (Tier) zones.Add(Zone(73, "Test Tier", 8, Bosses));
            else zones.RemoveAt(1);
            return new JsonObject
            {
                ["data"] = new JsonObject
                {
                    ["rateLimitData"] = Rate(),
                    ["gameData"] = new JsonObject
                    {
                        ["classes"] = new JsonArray(new JsonObject
                        {
                            ["specs"] = new JsonArray(Specs.Select(spec => (JsonNode)new JsonObject { ["name"] = spec.Name, ["slug"] = spec.Slug }).ToArray()),
                        }),
                    },
                    ["worldData"] = new JsonObject { ["expansions"] = new JsonArray(new JsonObject { ["zones"] = zones }) },
                },
            }.ToJsonString();
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(stop);
            var query = "";
            string what;
            if (request.RequestUri!.AbsoluteUri == Fflogs.TokenAddress) what = "token";
            else
            {
                Assert.Equal(Fflogs.ApiAddress, request.RequestUri.AbsoluteUri);
                query = JsonDocument.Parse(body).RootElement.GetProperty("query").GetString()!;
                what = query == Fflogs.StartQuery ? "start" : "boss " + Regex.Match(query, @"encounter\(id: (\d+)\)").Groups[1].Value;
            }
            lock (Asked) Asked.Add(what);
            if (Hold is { } hold) await hold.Task.WaitAsync(stop);
            Assert.Equal(FflogsClient.Agent, request.Headers.UserAgent.ToString());
            if (Instead?.Invoke(what) is { } instead) return instead;
            if (what == "token")
            {
                Assert.Equal("grant_type=client_credentials", body);
                if (request.Headers.Authorization?.ToString() != "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Id}:{Secret}")))
                    return Json(HttpStatusCode.Unauthorized, "{\"error\":\"invalid_client\",\"error_description\":\"Client authentication failed\"}");
                Valid = $"token{Tokens.Count + 1}x{Guid.NewGuid():N}";
                Tokens.Add(Valid);
                return Json(HttpStatusCode.OK, $"{{\"token_type\":\"Bearer\",\"expires_in\":31104000,\"access_token\":\"{Valid}\"}}");
            }
            // what the real one answers to a token it does not know
            if (Valid is null || request.Headers.Authorization?.ToString() != "Bearer " + Valid) return Json(HttpStatusCode.NotFound, "{\n    \"message\": \"\"\n}");
            if (what == "start") return Json(HttpStatusCode.OK, Start());
            var boss = int.Parse(what[5..]);
            if (Bosses.All(known => known.Id != boss)) return Json(HttpStatusCode.OK, "{\"data\":{\"worldData\":{\"encounter\":null}}}");
            var lists = new JsonObject();
            // as the real one answers: what was spent before this question
            var rate = Rate();
            // any other measure, difficulty or partition is not this list
            foreach (Match asked in Regex.Matches(query, @"(j\d+): characterRankings\(specName: ""(\w+)"", metric: dps, difficulty: 101, partition: 7\)"))
            {
                if (Refused.TryGetValue((boss, asked.Groups[2].Value), out var refusal))
                {
                    lists[asked.Groups[1].Value] = new JsonObject { ["error"] = refusal };
                    continue;
                }
                var rows = new JsonArray();
                foreach (var amount in Amounts.GetValueOrDefault((boss, asked.Groups[2].Value)) ?? Array.Empty<double>())
                    rows.Add(new JsonObject { ["name"] = Player, ["amount"] = amount, ["server"] = new JsonObject { ["name"] = "Somewhere", ["region"] = "JP" } });
                if (Damaged.Contains((boss, asked.Groups[2].Value))) rows.Add(new JsonObject { ["name"] = Player, ["server"] = new JsonObject { ["name"] = "Somewhere", ["region"] = "JP" } });
                lists[asked.Groups[1].Value] = new JsonObject { ["page"] = 1, ["hasMorePages"] = true, ["rankings"] = rows };
                DatabaseSpent++;
            }
            return Json(HttpStatusCode.OK, new JsonObject { ["data"] = new JsonObject { ["worldData"] = new JsonObject { ["encounter"] = lists }, ["rateLimitData"] = rate } }.ToJsonString());
        }
    }

    private readonly string folder = Path.Combine(Path.GetTempPath(), "xivhelper-refresh-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> said = new();
    private readonly Site site = new();
    private readonly FflogsClient client;
    private readonly RanksRefresher refresher;
    private DateTime now = new(2026, 12, 3, 17, 42, 0, DateTimeKind.Local);

    public RanksRefresherTests()
    {
        Directory.CreateDirectory(folder);
        client = new FflogsClient(site);
        refresher = Refresher(client);
        File.WriteAllText(KeyPath, $"{Id}\n{Secret}\n");
        Fill(new Random(1));
    }

    private string FilePath => Path.Combine(folder, JobRanks.FileName);

    private string KeyPath => Path.Combine(folder, Fflogs.KeyFile);

    private string LockPath => Path.Combine(folder, RanksRefresher.LockFile);

    public void Dispose()
    {
        refresher.Dispose();
        client.Dispose();
        Directory.Delete(folder, true);
    }

    private RanksRefresher Refresher(FflogsClient with, int patienceMs = RanksRefresher.WaitSeconds * 1000)
        => new(folder, with, line => { lock (said) said.Add(line); }, () => now) { Poll = TimeSpan.FromMilliseconds(20), Patience = TimeSpan.FromMilliseconds(patienceMs) };

    private static HttpResponseMessage? Broken(string what) => what == "boss 102" ? Site.Json(HttpStatusCode.InternalServerError, "{\"message\":\"Server Error\"}") : null;

    // some lists long, some short, and with gaps now and then a job a boss does not list
    private void Fill(Random random, bool gaps = true)
    {
        site.Amounts.Clear();
        foreach (var boss in site.Bosses)
            foreach (var spec in site.Specs)
                site.Amounts[(boss.Id, spec.Slug)] = Enumerable.Range(0, gaps && random.Next(5) == 0 ? 0 : random.Next(1, 10))
                    .Select(_ => Math.Round(20000 + random.NextDouble() * 30000, 1)).OrderByDescending(amount => amount).ToArray();
    }

    // worked out here from the site's lists alone
    private List<(JobInfo Job, double Score, double? Dps)> Ranked()
    {
        var sums = new Dictionary<string, (double Score, double Dps, int Bosses)>();
        var counted = 0;
        foreach (var boss in site.Bosses)
        {
            var middles = new Dictionary<string, double>();
            foreach (var spec in site.Specs)
            {
                if (site.Refused.ContainsKey((boss.Id, spec.Slug)) || site.Damaged.Contains((boss.Id, spec.Slug))) continue;
                var sorted = (site.Amounts.GetValueOrDefault((boss.Id, spec.Slug)) ?? Array.Empty<double>()).OrderBy(amount => amount).ToArray();
                if (sorted.Length > 0) middles[spec.Name] = sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2;
            }
            if (middles.Count > 0) counted++;
            foreach (var (name, middle) in middles)
            {
                var sum = sums.GetValueOrDefault(name);
                sums[name] = (sum.Score + 100 * middle / middles.Values.Max(), sum.Dps + middle, sum.Bosses + 1);
            }
        }
        // the damage only when every job is on every boss somebody is on
        var even = sums.Values.All(sum => sum.Bosses == counted);
        return Game.Where(job => sums.ContainsKey(job.Name))
            .Select(job => (job, sums[job.Name].Score / sums[job.Name].Bosses, even ? sums[job.Name].Dps / sums[job.Name].Bosses : (double?)null))
            .OrderByDescending(job => job.Item2).ToList();
    }

    private string ExpectedBar()
    {
        var ranked = Ranked();
        var roles = new[] { (JobRole.Dps, 'D'), (JobRole.Tank, 'T'), (JobRole.Healer, 'H') }
            .Select(role => (role.Item2, Best: ranked.Where(job => job.Job.Role == role.Item1).Take(2).Select(job => job.Job.Abbreviation).ToList()))
            .Where(role => role.Best.Count > 0);
        return string.Join(", ", roles.Select(role => $"{role.Item1}:{string.Join('|', role.Best)}"));
    }

    private string? Bar()
    {
        var reader = new RanksReader(FilePath, Jobs);
        Assert.Null(reader.Error);
        return reader.Entry(true, BarStyle.Letters, now) is { } entry ? JobRanks.BarText(entry.Parts) : null;
    }

    private Task<RefreshState> Pressed() => refresher.Run(false, CancellationToken.None);

    private Task<RefreshState> Login() => refresher.Run(true, CancellationToken.None);

    private void NothingLeftBehind()
        => Assert.Equal(new[] { Fflogs.KeyFile, JobRanks.FileName, RanksRefresher.LockFile }.Where(name => File.Exists(Path.Combine(folder, name))),
            Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(name => name));

    private static HttpResponseMessage Check()
    {
        var check = new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("<html><title>Just a moment...</title></html>", Encoding.UTF8, "text/html") };
        check.Headers.Add("cf-mitigated", "challenge");
        return check;
    }

    [Fact]
    public async Task A_refresh_writes_the_ranking_the_leaderboards_give_and_the_info_bar_names_its_best()
    {
        var random = new Random(20261203);
        var evens = 0;
        for (var round = 0; round < 40; round++)
        {
            Fill(random, gaps: round % 2 == 0);
            // an hour on, with the allowance whole again
            now = now.AddHours(1);
            site.DatabaseSpent = 32;
            var before = site.Sequence().Count;
            var state = await Pressed();
            Assert.True(state.Phase == RefreshPhase.Done, state.Text);
            Assert.Equal(ExpectedBar(), Bar());
            var reader = new RanksReader(FilePath, Jobs);
            var ranked = Ranked();
            Assert.Equal(ranked.Select(job => job.Job.Name), reader.Rows.Select(row => row.Name));
            foreach (var (job, row) in ranked.Zip(reader.Rows))
            {
                Assert.Equal(job.Score, row.Score, 0.0051);
                Assert.Equal(job.Dps is null, row.Dps is null);
                if (job.Dps is { } dps) Assert.Equal(dps, row.Dps!.Value, 0.051);
            }
            evens += ranked.All(job => job.Dps is not null) ? 1 : 0;
            // the explanation is made of the same reading: every job's numbers by boss give the score the list shows
            foreach (var row in reader.Rows)
            {
                var explained = RanksExplain.For(reader.Reading!, row.Name);
                Assert.True(explained is { AddsUp: true }, $"{row.Name} in round {round}");
                Assert.Equal(row.Score, explained!.Score, 0.0051);
            }
            Assert.Equal(("Test Tier (Savage)", "aDPS, Standard Comps (7.5), each job's 100 best parses on 3 bosses", now.ToUniversalTime()),
                (reader.Reading!.Title, reader.Reading.View, reader.Reading.Read.ToUniversalTime()));
            // one question a boss, after the opening one
            Assert.Equal(new[] { "start", "boss 101", "boss 102", "boss 103" }, site.Sequence().Skip(before).Where(asked => asked != "token"));
            NothingLeftBehind();
        }
        Assert.Equal(1, site.Count("token"));
        // with the damage and without it
        Assert.InRange(evens, 20, 39);
    }

    [Fact]
    public async Task Leaderboards_worked_out_on_paper_end_in_the_file_as_worked_out()
    {
        site.Amounts.Clear();
        // middles 70, 90 and 20 against 90, then 50, 50 and 45 against 50, and nobody on the third boss
        site.Amounts[(101, "Viper")] = new[] { 100.0, 80, 60, 40 };
        site.Amounts[(101, "BlackMage")] = new[] { 90.0 };
        site.Amounts[(101, "Sage")] = new[] { 10.0, 20, 30 };
        site.Amounts[(102, "Viper")] = new[] { 50.0 };
        site.Amounts[(102, "BlackMage")] = new[] { 25.0, 75 };
        site.Amounts[(102, "Sage")] = new[] { 40.0, 45, 100 };
        Assert.Equal(RefreshPhase.Done, (await Pressed()).Phase);
        var reader = new RanksReader(FilePath, Jobs);
        Assert.Equal(new[] { ("Black Mage", 100.0, (double?)70.0), ("Viper", 88.89, 60.0), ("Sage", 56.11, 32.5) }, reader.Rows.Select(row => (row.Name, row.Score, row.Dps)));
        Assert.Equal("D:BLM|VPR, H:SGE", Bar());
        Assert.Equal("aDPS, Standard Comps (7.5), each job's 100 best parses on 2 bosses", reader.Reading!.View);
        // the file says what the scores were made of; the boss nobody is listed on is no part of it
        Assert.Equal(2, reader.Reading.Bosses!.Count);
        var viper = RanksExplain.For(reader.Reading, "Viper")!;
        Assert.Equal("(77.78 + 100.00) ÷ 2 = 88.89", RanksExplain.ScoreSum(viper));
        Assert.Equal("(70.0 + 50.0) ÷ 2 = 60.0", RanksExplain.DpsSum(viper));
    }

    [Fact]
    public async Task A_login_the_allowance_does_not_cover_is_not_asked_and_the_next_one_tries_again()
    {
        await Pressed();
        var old = File.ReadAllText(FilePath);
        // past the gap between logins, within FF Logs' hour
        now = now.AddMinutes(RanksRefresher.LoginGapMinutes + 1);
        site.DatabaseSpent = 221;
        var state = await Login();
        Assert.Equal(RefreshPhase.Skipped, state.Phase);
        Assert.Null(RanksRefresher.Banner(state, true, now));
        Assert.Equal("Not asked today at 6:13 PM: FF Logs allows this key 250 leaderboard reads an hour and 29 are left; a refresh takes 30. The allowance is whole again at 6:43 PM.",
            RanksRefresher.Under(state, null, now));
        Assert.Equal(old, File.ReadAllText(FilePath));
        Assert.Equal(0, new FileInfo(LockPath).Length);
        Assert.Contains(said, line => line.StartsWith("ranks api: not asked (login): FF Logs allows this key 250 leaderboard reads", StringComparison.Ordinal));
        // nothing is held against the next login
        now = now.AddMinutes(1);
        site.DatabaseSpent = 0;
        Assert.Equal(RefreshPhase.Done, (await Login()).Phase);
    }

    [Fact]
    public async Task The_page_says_how_the_reading_went()
    {
        Assert.Equal("FF Logs is asked at every login and when this is pressed.", RanksRefresher.Line(refresher.State, null, now));
        var state = await Pressed();
        Assert.Equal(state, refresher.State);
        const string went = "10 jobs on 3 bosses of Test Tier (Savage); 62 of this hour's 250 leaderboard reads are used.";
        Assert.Equal("Read today at 5:42 PM: " + went, RanksRefresher.Line(state, null, now.AddMinutes(5)));
        Assert.Equal("Read yesterday at 5:42 PM: " + went, RanksRefresher.Line(state, null, now.AddDays(1)));
        Assert.Equal("Read on Dec 3 at 5:42 PM: " + went, RanksRefresher.Line(state, null, now.AddDays(2)));
        Assert.Equal("Reading First (1 of 3)...", RanksRefresher.Line(new RefreshState(RefreshPhase.Running, "reading First (1 of 3)", now), null, now));
        Assert.Equal("Failed today at 5:42 PM: FF Logs answered HTTP 500.", RanksRefresher.Line(new RefreshState(RefreshPhase.Failed, "FF Logs answered HTTP 500", now), null, now));
        Assert.Equal("Not asked today at 5:42 PM: the plugin was unloading.", RanksRefresher.Line(new RefreshState(RefreshPhase.Skipped, "the plugin was unloading", now), null, now));
        Assert.Equal("FF Logs cannot be asked: fflogs-key.txt is empty.", RanksRefresher.Line(new RefreshState(RefreshPhase.NoKey, "fflogs-key.txt is empty", now), "fflogs-key.txt is empty", now));
        // over its own numbers a reading is still said
        Assert.Equal(state, RanksRefresher.Shown(state, new RanksReader(FilePath, Jobs).Reading!.Read));
    }

    [Fact]
    public void Without_a_key_the_page_says_so_whatever_the_last_reading_was()
    {
        const string why = "there is no fflogs-key.txt in the plugin's config folder";
        foreach (var phase in new[] { RefreshPhase.Idle, RefreshPhase.NoKey, RefreshPhase.Done, RefreshPhase.Skipped, RefreshPhase.Failed })
        {
            var state = new RefreshState(phase, "something", now);
            Assert.Equal($"FF Logs cannot be asked: {why}.", RanksRefresher.Line(state, why, now));
            Assert.Equal($"FF Logs cannot be asked: {why}.", RanksRefresher.Under(state, why, now));
        }
        // a reading under way began with a key
        Assert.Equal("Reading First (1 of 3)...", RanksRefresher.Under(new RefreshState(RefreshPhase.Running, "reading First (1 of 3)", now), why, now));
    }

    [Fact]
    public void A_failure_is_a_banner_until_newer_numbers_are_on_the_page()
    {
        var failed = new RefreshState(RefreshPhase.Failed, "FF Logs answered HTTP 500", now);
        Assert.Equal("Failed today at 5:42 PM: FF Logs answered HTTP 500. The numbers below are the earlier ones.", RanksRefresher.Banner(failed, true, now));
        Assert.Equal("Failed today at 5:42 PM: FF Logs answered HTTP 500.", RanksRefresher.Banner(failed, false, now));
        Assert.Equal("Press to try again.", RanksRefresher.Under(failed, null, now));
        foreach (var phase in new[] { RefreshPhase.Idle, RefreshPhase.NoKey, RefreshPhase.Running, RefreshPhase.Done, RefreshPhase.Skipped })
            Assert.Null(RanksRefresher.Banner(new RefreshState(phase, "something", now), true, now));
        // numbers read before the failure, at its moment, and by the other window after it
        var utc = now.ToUniversalTime();
        Assert.Equal(failed, RanksRefresher.Shown(failed, null));
        Assert.Equal(failed, RanksRefresher.Shown(failed, utc.AddMinutes(-5)));
        Assert.Equal(failed, RanksRefresher.Shown(failed, utc));
        Assert.Equal(RefreshPhase.Idle, RanksRefresher.Shown(failed, utc.AddSeconds(1)).Phase);
        Assert.Null(RanksRefresher.Banner(RanksRefresher.Shown(failed, utc.AddSeconds(1)), true, now));
        // a time that names no zone is this computer's own, as in a file made by hand
        Assert.Equal(RefreshPhase.Idle, RanksRefresher.Shown(failed, DateTime.SpecifyKind(now.AddSeconds(1), DateTimeKind.Unspecified)).Phase);
        Assert.Equal(failed, RanksRefresher.Shown(failed, DateTime.SpecifyKind(now.AddSeconds(-1), DateTimeKind.Unspecified)));
        var skipped = new RefreshState(RefreshPhase.Skipped, "something", now);
        Assert.Equal(skipped, RanksRefresher.Shown(skipped, utc));
        Assert.Equal(skipped, RanksRefresher.Shown(skipped, null));
        Assert.Equal("FF Logs is asked at every login and when this is pressed.", RanksRefresher.Under(RanksRefresher.Shown(skipped, utc.AddSeconds(1)), null, now));
        // a reading under way and a missing key are no outcomes
        foreach (var phase in new[] { RefreshPhase.Running, RefreshPhase.NoKey, RefreshPhase.Idle })
        {
            var other = new RefreshState(phase, "something", now);
            Assert.Equal(other, RanksRefresher.Shown(other, utc.AddHours(1)));
            Assert.Equal(other, RanksRefresher.Shown(other, null));
        }
    }

    [Fact]
    public async Task A_finished_reading_is_said_over_its_own_numbers_and_over_no_others()
    {
        now = now.AddTicks(1234567);
        var state = await Pressed();
        var read = new RanksReader(FilePath, Jobs).Reading!.Read;
        Assert.Equal(state, RanksRefresher.Shown(state, read));
        Assert.Equal(state, RanksRefresher.Shown(state, read.ToLocalTime()));
        // numbers put there by hand, earlier or later, and no file at all
        foreach (var other in new DateTime?[] { read.AddMinutes(-20), read.AddTicks(-1), read.AddTicks(1), read.AddHours(1), null })
            Assert.Equal("FF Logs is asked at every login and when this is pressed.", RanksRefresher.Under(RanksRefresher.Shown(state, other), null, now));
    }

    [Fact]
    public async Task A_login_soon_after_a_reading_does_not_ask_again_and_the_button_always_does()
    {
        Assert.Equal(RefreshPhase.Done, (await Login()).Phase);
        var asked = site.Sequence().Count;
        foreach (var minutes in new[] { 0, 1, 10, 29 })
        {
            now = new DateTime(2026, 12, 3, 17, 42, 0, DateTimeKind.Local).AddMinutes(minutes);
            var state = await Login();
            Assert.Equal(RefreshPhase.Skipped, state.Phase);
            var ago = minutes switch { 0 => "less than a minute ago", 1 => "a minute ago", _ => $"{minutes} minutes ago" };
            Assert.Equal($"the numbers were read {ago}, so FF Logs was not asked again", state.Text);
        }
        Assert.Equal(asked, site.Sequence().Count);
        Assert.Equal(RefreshPhase.Done, (await Pressed()).Phase);
        Assert.Equal(asked + 4, site.Sequence().Count);
        now = now.AddMinutes(RanksRefresher.LoginGapMinutes);
        Assert.Equal(RefreshPhase.Done, (await Login()).Phase);
        Assert.Equal(asked + 8, site.Sequence().Count);
    }

    [Fact]
    public async Task A_login_asks_when_the_file_is_old_broken_from_a_later_time_or_made_by_hand_long_ago()
    {
        var hand = new RanksFile { Title = "By hand", Read = new DateTime(2026, 12, 3, 17, 30, 0), Jobs = new List<JobScore> { new() { Job = "Monk", Score = 1 } } };
        // by hand a moment ago, with a time that names no zone: this computer's own
        File.WriteAllText(FilePath, JobRanks.ToJson(hand));
        Assert.Equal(RefreshPhase.Skipped, (await Login()).Phase);
        Assert.Equal("D:MNK", Bar());
        foreach (var text in new[] { JobRanks.ToJson(hand with { Read = now.AddMinutes(-31) }), JobRanks.ToJson(hand with { Read = now.AddMinutes(5) }), "{ \"Version\": 1, \"Jobs\": [" })
        {
            File.WriteAllText(FilePath, text);
            Assert.Equal(RefreshPhase.Done, (await Login()).Phase);
            Assert.Equal(ExpectedBar(), Bar());
        }
        File.Delete(FilePath);
        Assert.Equal(RefreshPhase.Done, (await Login()).Phase);
        Assert.Equal(ExpectedBar(), Bar());
    }

    [Theory]
    [InlineData(null, "there is no fflogs-key.txt in the plugin's config folder")]
    [InlineData("", "fflogs-key.txt is empty")]
    [InlineData("only-one-line\n", "fflogs-key.txt needs two lines, the client id and under it the client secret")]
    public async Task Without_a_key_nothing_is_asked_and_the_file_stays(string? key, string why)
    {
        if (key is null) File.Delete(KeyPath);
        else File.WriteAllText(KeyPath, key);
        File.WriteAllText(FilePath, "kept");
        foreach (var state in new[] { await Login(), await Pressed() })
            Assert.Equal((RefreshPhase.NoKey, why), (state.Phase, state.Text));
        Assert.Empty(site.Sequence());
        Assert.Equal("kept", File.ReadAllText(FilePath));
        Assert.Equal($"FF Logs cannot be asked: {why}.", RanksRefresher.Line(refresher.State, why, now));
        Assert.False(File.Exists(LockPath));
    }

    [Fact]
    public void The_page_follows_the_key_file_within_seconds()
    {
        File.Delete(KeyPath);
        var fresh = Refresher(client);
        Assert.Equal("there is no fflogs-key.txt in the plugin's config folder", fresh.KeyWhy(now));
        File.WriteAllText(KeyPath, $"{Id}\n");
        // looked at every few seconds, not every frame
        Assert.Equal("there is no fflogs-key.txt in the plugin's config folder", fresh.KeyWhy(now.AddSeconds(RanksRefresher.KeySeconds - 1)));
        Assert.Equal("fflogs-key.txt needs two lines, the client id and under it the client secret", fresh.KeyWhy(now = now.AddSeconds(RanksRefresher.KeySeconds)));
        File.WriteAllText(KeyPath, $"{Id}\n{Secret}\n");
        File.SetLastWriteTimeUtc(KeyPath, File.GetLastWriteTimeUtc(KeyPath).AddSeconds(2));
        Assert.Null(fresh.KeyWhy(now = now.AddSeconds(RanksRefresher.KeySeconds)));
        Assert.Contains("ranks api: the key file changed; it holds a key", said);
        fresh.Dispose();
    }

    [Fact]
    public async Task A_key_FF_Logs_does_not_accept_is_said_and_the_old_numbers_stay()
    {
        await Pressed();
        var old = File.ReadAllText(FilePath);
        site.Secret = "another";
        // the token of the earlier reading is no longer taken either
        site.Valid = null;
        Fill(new Random(7));
        var state = await Pressed();
        Assert.Equal((RefreshPhase.Failed, "FF Logs did not accept the key in fflogs-key.txt (invalid_client)"), (state.Phase, state.Text));
        Assert.Equal(old, File.ReadAllText(FilePath));
        NothingLeftBehind();
    }

    [Fact]
    public async Task A_key_that_changes_is_asked_a_token_of_its_own()
    {
        await Pressed();
        const string another = "an0therS3cr3tAn0therS3cr3tAn0therS3cr3tAn";
        File.WriteAllText(KeyPath, $"{Id}\n{another}\n");
        site.Secret = another;
        Assert.Equal(RefreshPhase.Done, (await Pressed()).Phase);
        Assert.Equal(2, site.Count("token"));
    }

    [Fact]
    public async Task An_allowance_that_does_not_cover_a_refresh_stops_it_before_a_single_read()
    {
        await Pressed();
        var old = File.ReadAllText(FilePath);
        var asked = site.Sequence().Count;
        Fill(new Random(7));
        // thirty reads: three bosses of ten jobs
        site.DatabaseSpent = 221;
        var state = await Pressed();
        Assert.Equal((RefreshPhase.Skipped, "FF Logs allows this key 250 leaderboard reads an hour and 29 are left; a refresh takes 30. The allowance is whole again at 6:12 PM"),
            (state.Phase, state.Text));
        // nothing failed: no banner over the numbers, and under the button the time from which a press is covered
        Assert.Null(RanksRefresher.Banner(state, true, now));
        Assert.Equal("Not asked today at 5:42 PM: FF Logs allows this key 250 leaderboard reads an hour and 29 are left; a refresh takes 30. The allowance is whole again at 6:12 PM.",
            RanksRefresher.Under(state, null, now));
        Assert.Equal(new[] { "start" }, site.Sequence().Skip(asked));
        Assert.Equal(old, File.ReadAllText(FilePath));
        site.DatabaseSpent = 220;
        Assert.Equal(RefreshPhase.Done, (await Pressed()).Phase);
        Assert.Equal(ExpectedBar(), Bar());
        NothingLeftBehind();
    }

    [Theory]
    [InlineData("start")]
    [InlineData("boss 101")]
    [InlineData("boss 103")]
    public async Task A_question_that_fails_ends_the_refresh_and_the_old_numbers_stay(string failing)
    {
        await Pressed();
        var old = File.ReadAllText(FilePath);
        Fill(new Random(7));
        var answers = new (Func<HttpResponseMessage> Answer, string Why)[]
        {
            (() => Site.Json(HttpStatusCode.InternalServerError, "{\"message\":\"Server Error\"}"), "FF Logs answered HTTP 500 (Server Error)"),
            (() => Site.Json(HttpStatusCode.BadGateway, "<html>bad gateway</html>"), "FF Logs answered HTTP 502"),
            (() => new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent("{}"), Headers = { RetryAfter = new(TimeSpan.FromSeconds(600)) } },
                "FF Logs says this key's hourly allowance is used up; it is whole again at 5:52 PM"),
            (Check, "FF Logs answered with a check for a human, which this plugin does not answer"),
            (() => Site.Json(HttpStatusCode.OK, "{\"errors\":[{\"message\":\"Too complex\"}]}"), "FF Logs refused the question (Too complex)"),
            (() => Site.Json(HttpStatusCode.OK, "not json"), "FF Logs' answer could not be read ("),
            (() => throw new HttpRequestException("No such host is known"), "FF Logs could not be reached (No such host is known)"),
        };
        foreach (var (answer, why) in answers)
        {
            var asked = site.Sequence().Count;
            site.Instead = what => what == failing ? answer() : null;
            var state = await Pressed();
            Assert.Equal(RefreshPhase.Failed, state.Phase);
            Assert.StartsWith(why, state.Text);
            // nothing is asked after the failure, and nothing twice
            Assert.Equal(failing, site.Sequence().Last());
            Assert.Equal(site.Sequence().Skip(asked).Distinct().Count(), site.Sequence().Count - asked);
            Assert.Equal(old, File.ReadAllText(FilePath));
            NothingLeftBehind();
        }
        site.Instead = null;
        Assert.Equal(RefreshPhase.Done, (await Pressed()).Phase);
        Assert.Equal(ExpectedBar(), Bar());
    }

    [Fact]
    public async Task A_check_for_a_human_at_the_token_is_said_as_that_and_not_as_a_bad_key()
    {
        site.Instead = what => what == "token" ? Check() : null;
        var state = await Pressed();
        Assert.Equal((RefreshPhase.Failed, "FF Logs answered with a check for a human, which this plugin does not answer"), (state.Phase, state.Text));
        Assert.Equal(new[] { "token" }, site.Sequence());
    }

    [Fact]
    public async Task An_answer_that_never_comes_ends_the_refresh()
    {
        using var slow = new FflogsClient(site, TimeSpan.FromMilliseconds(200));
        using var waiting = Refresher(slow);
        site.Hold = new TaskCompletionSource();
        var state = await waiting.Run(false, CancellationToken.None);
        Assert.Equal((RefreshPhase.Failed, "FF Logs did not answer within 1 seconds"), (state.Phase, state.Text));
        NothingLeftBehind();
    }

    [Fact]
    public async Task A_tier_without_parses_or_without_a_raid_leaves_the_file_alone()
    {
        await Pressed();
        var old = File.ReadAllText(FilePath);
        site.Amounts.Clear();
        var state = await Pressed();
        Assert.Equal((RefreshPhase.Failed, "FF Logs lists no parses for Test Tier (Savage) yet"), (state.Phase, state.Text));
        site.Tier = false;
        state = await Pressed();
        Assert.Equal((RefreshPhase.Failed, "FF Logs lists no savage raid for eight players"), (state.Phase, state.Text));
        Assert.Equal(old, File.ReadAllText(FilePath));
        NothingLeftBehind();
    }

    [Fact]
    public async Task A_boss_nobody_has_cleared_counts_for_nothing_and_the_view_says_how_many_did()
    {
        foreach (var spec in site.Specs) site.Amounts[(103, spec.Slug)] = Array.Empty<double>();
        Assert.Equal(RefreshPhase.Done, (await Pressed()).Phase);
        Assert.Equal(ExpectedBar(), Bar());
        Assert.Equal("aDPS, Standard Comps (7.5), each job's 100 best parses on 2 bosses", new RanksReader(FilePath, Jobs).Reading!.View);
    }

    [Fact]
    public async Task A_token_FF_Logs_no_longer_knows_is_asked_for_once_more()
    {
        await Pressed();
        site.Valid = "gone";
        Assert.Equal(RefreshPhase.Done, (await Pressed()).Phase);
        Assert.Equal(new[] { "token", "start", "boss 101", "boss 102", "boss 103", "start", "token", "start", "boss 101", "boss 102", "boss 103" }, site.Sequence());
        // refused whatever the token: one more try, then the reason
        site.Instead = what => what == "start" ? Site.Json(HttpStatusCode.NotFound, "{\"message\":\"\"}") : null;
        var asked = site.Sequence().Count;
        var state = await Pressed();
        Assert.Equal((RefreshPhase.Failed, "FF Logs answered HTTP 404"), (state.Phase, state.Text));
        Assert.Equal(new[] { "start", "token", "start" }, site.Sequence().Skip(asked));
    }

    [Fact]
    public async Task A_token_address_that_answers_something_else_is_said_with_its_status()
    {
        site.Instead = what => what == "token" ? Site.Json(HttpStatusCode.NotFound, "{\"message\":\"\"}") : null;
        var state = await Pressed();
        Assert.Equal((RefreshPhase.Failed, "FF Logs answered HTTP 404"), (state.Phase, state.Text));
        Assert.Equal(new[] { "token" }, site.Sequence());
    }

    [Theory]
    [InlineData("{\"message\":\"Server Error.\"}", "FF Logs answered HTTP 500 (Server Error)")]
    [InlineData("{\"message\":\".\"}", "FF Logs answered HTTP 500")]
    [InlineData("{\"message\":\" \"}", "FF Logs answered HTTP 500")]
    [InlineData("{\"error\":\"Too busy.\"}", "FF Logs answered HTTP 500 (Too busy)")]
    public async Task A_refusal_is_said_in_its_own_words_with_the_one_full_stop_of_the_page(string body, string why)
    {
        site.Instead = what => what == "start" ? Site.Json(HttpStatusCode.InternalServerError, body) : null;
        var state = await Pressed();
        Assert.Equal((RefreshPhase.Failed, why), (state.Phase, state.Text));
        Assert.Equal($"Failed today at 5:42 PM: {why}.", RanksRefresher.Line(state, null, now));
    }

    [Fact]
    public async Task A_job_FF_Logs_has_no_list_for_on_any_boss_is_left_out_and_named()
    {
        foreach (var boss in site.Bosses) site.Refused[(boss.Id, "Sage")] = "Invalid class and spec specified.";
        var state = await Pressed();
        Assert.Equal((RefreshPhase.Done, "9 jobs on 3 bosses of Test Tier (Savage), no list for Sage; 59 of this hour's 250 leaderboard reads are used"), (state.Phase, state.Text));
        Assert.Equal(ExpectedBar(), Bar());
        Assert.DoesNotContain(new RanksReader(FilePath, Jobs).Rows, row => row.Name == "Sage");
        Assert.Contains(said, line => line.StartsWith("ranks api: Second: ", StringComparison.Ordinal)
                                      && line.EndsWith("; no list for Sage (Invalid class and spec specified)", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_job_whose_lists_are_damaged_on_every_boss_is_left_out_and_its_lists_still_count_as_read()
    {
        foreach (var boss in site.Bosses) site.Damaged.Add((boss.Id, "Sage"));
        var state = await Pressed();
        // sent and so spent, all thirty of them
        Assert.Equal((RefreshPhase.Done, "9 jobs on 3 bosses of Test Tier (Savage), no list for Sage; 62 of this hour's 250 leaderboard reads are used"), (state.Phase, state.Text));
        Assert.Equal(62, site.DatabaseSpent);
        Assert.Equal(ExpectedBar(), Bar());
        Assert.DoesNotContain(new RanksReader(FilePath, Jobs).Rows, row => row.Name == "Sage");
        Assert.Contains(said, line => line.StartsWith("ranks api: Third: ", StringComparison.Ordinal) && line.EndsWith("; no list for Sage (a row without an amount)", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(101, "boss 102", "FF Logs gave no list for Sage on First (Server busy)")]
    [InlineData(102, "boss 102", "FF Logs gave no list for Sage on Second (Server busy)")]
    [InlineData(103, "boss 103", "FF Logs gave no list for Sage on Third (Server busy)")]
    public async Task A_job_without_a_list_on_one_boss_only_ends_the_reading_and_the_old_numbers_stay(int boss, string last, string why)
    {
        await Pressed();
        var old = File.ReadAllText(FilePath);
        Fill(new Random(7));
        site.Refused[(boss, "Sage")] = "Server busy.";
        var state = await Pressed();
        Assert.Equal((RefreshPhase.Failed, why), (state.Phase, state.Text));
        // one full stop on the page, the sentence's own
        Assert.Equal($"Failed today at 5:42 PM: {why}.", RanksRefresher.Line(state, null, now));
        // seen at the first boss that differs, and nothing is asked after it
        Assert.Equal(last, site.Sequence().Last());
        Assert.Equal(old, File.ReadAllText(FilePath));
        NothingLeftBehind();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task While_one_game_window_reads_the_other_waits_and_takes_its_numbers(bool login)
    {
        using var otherClient = new FflogsClient(site);
        using var other = Refresher(otherClient);
        site.Hold = new TaskCompletionSource();
        var first = Pressed();
        var second = other.Run(login, CancellationToken.None);
        Assert.Equal((RefreshPhase.Running, "waiting for the other game window, which is asking FF Logs"), (other.State.Phase, other.State.Text));
        Assert.Equal("Waiting for the other game window, which is asking FF Logs...", RanksRefresher.Under(other.State, null, now));
        await Task.Delay(100);
        Assert.Equal(new[] { "token" }, site.Sequence());
        Assert.False(first.IsCompleted);
        Assert.False(second.IsCompleted);
        site.Hold.SetResult();
        site.Hold = null;
        Assert.Equal(RefreshPhase.Done, (await first).Phase);
        var state = await second.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal((RefreshPhase.Skipped, "the numbers were read less than a minute ago, so FF Logs was not asked again"), (state.Phase, state.Text));
        // one reading for the two of them
        Assert.Equal(1, site.Count("start"));
        Assert.Equal(ExpectedBar(), Bar());
        // with nobody reading a press reads
        Assert.Equal(RefreshPhase.Done, (await other.Run(false, CancellationToken.None)).Phase);
        Assert.Equal(2, site.Count("start"));
        NothingLeftBehind();
    }

    [Fact]
    public async Task A_press_that_waited_for_a_reading_that_failed_says_why_and_the_next_press_reads()
    {
        using var otherClient = new FflogsClient(site);
        using var other = Refresher(otherClient);
        site.Instead = Broken;
        site.Hold = new TaskCompletionSource();
        var first = Pressed();
        var second = other.Run(false, CancellationToken.None);
        site.Hold.SetResult();
        site.Hold = null;
        Assert.Equal(RefreshPhase.Failed, (await first).Phase);
        var state = await second.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal((RefreshPhase.Skipped, "a reading failed less than a minute ago (FF Logs answered HTTP 500 (Server Error)), so FF Logs was not asked again; Refresh asks it now"),
            (state.Phase, state.Text));
        Assert.Equal(1, site.Count("start"));
        site.Instead = null;
        Assert.Equal(RefreshPhase.Done, (await other.Run(false, CancellationToken.None)).Phase);
        Assert.Equal(ExpectedBar(), Bar());
    }

    [Fact]
    public async Task A_press_that_waited_for_a_reading_that_came_to_nothing_reads_itself()
    {
        // numbers of twenty minutes ago and a failure of ten: neither is what the other window made of it meanwhile
        await Pressed();
        now = now.AddMinutes(10);
        site.Instead = Broken;
        Assert.Equal(RefreshPhase.Failed, (await Pressed()).Phase);
        now = now.AddMinutes(10);
        Fill(new Random(7));
        using var otherClient = new FflogsClient(site);
        using var other = Refresher(otherClient);
        var failures = 1;
        site.Instead = what => what == "start" && failures-- > 0 ? Site.Json(HttpStatusCode.InternalServerError, "{}") : null;
        site.Hold = new TaskCompletionSource();
        var first = Pressed();
        var second = other.Run(false, CancellationToken.None);
        site.Hold.SetResult();
        site.Hold = null;
        Assert.Equal((RefreshPhase.Failed, "FF Logs answered HTTP 500"), ((await first).Phase, (await first).Text));
        Assert.Equal(RefreshPhase.Done, (await second.WaitAsync(TimeSpan.FromSeconds(20))).Phase);
        Assert.Equal(ExpectedBar(), Bar());
    }

    [Fact]
    public async Task A_press_that_waited_does_not_take_numbers_from_a_later_time_for_the_other_windows()
    {
        // by hand, with a time yet to come
        var hand = new RanksFile { Title = "By hand", Read = now.AddHours(1).ToUniversalTime(), Jobs = new List<JobScore> { new() { Job = "Monk", Score = 1 } } };
        File.WriteAllText(FilePath, JobRanks.ToJson(hand));
        using var otherClient = new FflogsClient(site);
        using var other = Refresher(otherClient);
        var failures = 1;
        site.Instead = what => what == "start" && failures-- > 0 ? Site.Json(HttpStatusCode.InternalServerError, "{}") : null;
        site.Hold = new TaskCompletionSource();
        var first = Pressed();
        var second = other.Run(false, CancellationToken.None);
        site.Hold.SetResult();
        site.Hold = null;
        Assert.Equal(RefreshPhase.Failed, (await first).Phase);
        Assert.Equal(RefreshPhase.Done, (await second.WaitAsync(TimeSpan.FromSeconds(20))).Phase);
        Assert.Equal(ExpectedBar(), Bar());
    }

    [Fact]
    public async Task A_window_that_unloads_lets_the_waiting_one_read()
    {
        using var otherClient = new FflogsClient(site);
        using var other = Refresher(otherClient);
        using var cancel = new CancellationTokenSource();
        site.Hold = new TaskCompletionSource();
        var first = refresher.Run(false, cancel.Token);
        var second = other.Run(true, CancellationToken.None);
        site.Hold = null;
        cancel.Cancel();
        Assert.Equal("the plugin was unloading", (await first).Text);
        Assert.Equal(RefreshPhase.Done, (await second.WaitAsync(TimeSpan.FromSeconds(20))).Phase);
        Assert.Equal(ExpectedBar(), Bar());
    }

    [Fact]
    public async Task A_window_does_not_wait_for_ever_and_an_unload_ends_the_wait()
    {
        using var otherClient = new FflogsClient(site);
        using var impatient = Refresher(otherClient, patienceMs: 200);
        using var other = Refresher(otherClient);
        site.Hold = new TaskCompletionSource();
        var first = Pressed();
        var state = await impatient.Run(false, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal((RefreshPhase.Skipped, "another game window has been asking FF Logs for a minute, and this one did not wait longer"), (state.Phase, state.Text));
        using var cancel = new CancellationTokenSource();
        var waiting = other.Run(false, cancel.Token);
        await Task.Delay(100);
        Assert.False(waiting.IsCompleted);
        cancel.Cancel();
        Assert.Equal("the plugin was unloading", (await waiting.WaitAsync(TimeSpan.FromSeconds(20))).Text);
        Assert.Equal(new[] { "token" }, site.Sequence());
        site.Hold.SetResult();
        site.Hold = null;
        Assert.Equal(RefreshPhase.Done, (await first).Phase);
    }

    [Fact]
    public async Task A_lock_file_left_by_a_window_that_ended_holds_nothing_up()
    {
        // nobody holds it open: whatever it says, it is no failure of the last half hour
        foreach (var text in new[] { "", "4242", "not a time", now.ToUniversalTime().AddMinutes(-RanksRefresher.LoginGapMinutes).ToString("O"), now.ToUniversalTime().AddMinutes(1).ToString("O") })
        {
            File.WriteAllText(LockPath, text);
            File.Delete(FilePath);
            Assert.Equal(RefreshPhase.Done, (await Login()).Phase);
            Assert.Equal(ExpectedBar(), Bar());
        }
        NothingLeftBehind();
        // a failure of three minutes ago, its reason on the second line or lost
        File.Delete(FilePath);
        var asked = site.Sequence().Count;
        File.WriteAllText(LockPath, now.ToUniversalTime().AddMinutes(-3).ToString("O"));
        Assert.Equal("a reading failed 3 minutes ago, so FF Logs was not asked again; Refresh asks it now", (await Login()).Text);
        File.WriteAllText(LockPath, now.ToUniversalTime().AddMinutes(-3).ToString("O") + "\nthe reason\nand more of it\n");
        Assert.Equal("a reading failed 3 minutes ago (the reason and more of it), so FF Logs was not asked again; Refresh asks it now", (await Login()).Text);
        Assert.Equal(asked, site.Sequence().Count);
    }

    [Fact]
    public async Task A_reading_that_fails_after_spending_reads_is_not_made_again_by_a_login_soon_after()
    {
        site.Instead = Broken;
        Assert.Equal(RefreshPhase.Failed, (await Login()).Phase);
        var asked = site.Sequence().Count;
        using var otherClient = new FflogsClient(site);
        using var other = Refresher(otherClient);
        now = now.AddMinutes(5);
        // this window and the other one
        foreach (var state in new[] { await Login(), await other.Run(true, CancellationToken.None) })
            Assert.Equal((RefreshPhase.Skipped, "a reading failed 5 minutes ago (FF Logs answered HTTP 500 (Server Error)), so FF Logs was not asked again; Refresh asks it now"),
                (state.Phase, state.Text));
        Assert.Equal(asked, site.Sequence().Count);
        // the button asks, and its failure counts from then
        now = now.AddMinutes(20);
        Assert.Equal(RefreshPhase.Failed, (await Pressed()).Phase);
        now = now.AddMinutes(RanksRefresher.LoginGapMinutes - 1);
        Assert.Equal("a reading failed 29 minutes ago (FF Logs answered HTTP 500 (Server Error)), so FF Logs was not asked again; Refresh asks it now", (await Login()).Text);
        now = now.AddMinutes(1);
        site.Instead = null;
        Assert.Equal(RefreshPhase.Done, (await Login()).Phase);
        Assert.Equal(ExpectedBar(), Bar());
        // a reading that went well leaves no failure behind
        site.Instead = Broken;
        Assert.Equal(RefreshPhase.Failed, (await Pressed()).Phase);
        site.Instead = null;
        now = now.AddMinutes(5);
        Assert.Equal(RefreshPhase.Done, (await Pressed()).Phase);
        File.Delete(FilePath);
        Assert.Equal(RefreshPhase.Done, (await Login()).Phase);
        NothingLeftBehind();
    }

    [Fact]
    public async Task A_failure_before_any_read_is_tried_again_at_the_next_login()
    {
        site.Instead = what => what == "start" ? Site.Json(HttpStatusCode.InternalServerError, "{}") : null;
        Assert.Equal(RefreshPhase.Failed, (await Login()).Phase);
        site.Instead = null;
        site.DatabaseSpent = 221;
        Assert.StartsWith("FF Logs allows this key 250 leaderboard reads an hour", (await Login()).Text);
        site.DatabaseSpent = 32;
        Assert.Equal(RefreshPhase.Done, (await Login()).Phase);
        Assert.Equal(3, site.Count("start"));
        Assert.Equal(ExpectedBar(), Bar());
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "FF Logs answered HTTP 500 (Server Error)")]
    [InlineData(HttpStatusCode.BadGateway, "FF Logs answered HTTP 502 (Server Error)")]
    public async Task A_first_boss_that_gives_no_answer_is_remembered_too(HttpStatusCode status, string why)
    {
        // a question that got no answer may have been counted all the same
        site.Instead = what => what == "boss 101" ? Site.Json(status, "{\"message\":\"Server Error\"}") : null;
        var state = await Login();
        Assert.Equal((RefreshPhase.Failed, why), (state.Phase, state.Text));
        site.Instead = null;
        now = now.AddMinutes(5);
        var asked = site.Sequence().Count;
        Assert.Equal($"a reading failed 5 minutes ago ({why}), so FF Logs was not asked again; Refresh asks it now", (await Login()).Text);
        Assert.Equal(asked, site.Sequence().Count);
        Assert.Equal(RefreshPhase.Done, (await Pressed()).Phase);
    }

    [Fact]
    public async Task A_first_boss_answered_with_nothing_to_use_is_remembered()
    {
        site.Instead = what => what == "boss 101" ? Site.Json(HttpStatusCode.OK, "{\"data\":{\"worldData\":{\"encounter\":null}}}") : null;
        var state = await Login();
        Assert.Equal((RefreshPhase.Failed, "FF Logs does not know the boss First"), (state.Phase, state.Text));
        site.Instead = null;
        now = now.AddMinutes(5);
        var asked = site.Sequence().Count;
        Assert.Equal("a reading failed 5 minutes ago (FF Logs does not know the boss First), so FF Logs was not asked again; Refresh asks it now", (await Login()).Text);
        Assert.Equal(asked, site.Sequence().Count);
        Assert.Equal(RefreshPhase.Done, (await Pressed()).Phase);
    }

    [Fact]
    public async Task Numbers_that_cannot_be_written_are_said_and_no_draft_stays()
    {
        // a folder where the file belongs: the draft cannot take its place
        Directory.CreateDirectory(FilePath);
        var state = await Pressed();
        Assert.Equal(RefreshPhase.Failed, state.Phase);
        Assert.StartsWith("the numbers could not be written (", state.Text);
        Assert.Equal(new[] { Fflogs.KeyFile, RanksRefresher.LockFile }, Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(name => name));
        Directory.Delete(FilePath);
        Assert.Equal(RefreshPhase.Done, (await Pressed()).Phase);
        Assert.Equal(ExpectedBar(), Bar());
        NothingLeftBehind();
    }

    [Fact]
    public async Task An_unload_in_the_middle_ends_the_reading_without_a_file()
    {
        using var cancel = new CancellationTokenSource();
        site.Hold = new TaskCompletionSource();
        var running = refresher.Run(false, cancel.Token);
        cancel.Cancel();
        var state = await running;
        Assert.Equal((RefreshPhase.Skipped, "the plugin was unloading"), (state.Phase, state.Text));
        Assert.False(File.Exists(FilePath));
        NothingLeftBehind();
    }

    [Fact]
    public async Task An_unload_between_two_bosses_is_no_failure_and_the_next_login_reads()
    {
        using var cancel = new CancellationTokenSource();
        site.Instead = what =>
        {
            if (what == "boss 102") cancel.Cancel();
            return null;
        };
        var state = await refresher.Run(true, cancel.Token);
        Assert.Equal((RefreshPhase.Skipped, "the plugin was unloading"), (state.Phase, state.Text));
        Assert.False(File.Exists(FilePath));
        site.Instead = null;
        Assert.Equal(RefreshPhase.Done, (await Login()).Phase);
        Assert.Equal(ExpectedBar(), Bar());
    }

    [Fact]
    public async Task Started_in_the_background_one_reading_runs_at_a_time()
    {
        site.Hold = new TaskCompletionSource();
        Assert.True(refresher.Start(false, "pressed"));
        Assert.True(refresher.State.Busy);
        Assert.False(refresher.Start(false, "pressed"));
        Assert.False(refresher.Start(true, "login"));
        site.Hold.SetResult();
        site.Hold = null;
        for (var waited = 0; refresher.State.Busy && waited < 500; waited++) await Task.Delay(10);
        Assert.Equal(RefreshPhase.Done, refresher.State.Phase);
        Assert.Equal(1, site.Count("start"));
        Assert.Equal(ExpectedBar(), Bar());
        Assert.True(refresher.Start(true, "loaded in the game"));
        for (var waited = 0; refresher.State.Busy && waited < 500; waited++) await Task.Delay(10);
        // a login's reading, so soon after the last one it asks nothing
        Assert.Equal(1, site.Count("start"));
        Assert.Contains("ranks api: not asked (loaded in the game): the numbers were read less than a minute ago, so FF Logs was not asked again", said);
        Assert.True(refresher.Start(false, "pressed"));
        for (var waited = 0; refresher.State.Busy && waited < 500; waited++) await Task.Delay(10);
        Assert.Equal(2, site.Count("start"));
    }

    [Fact]
    public async Task Unloading_stops_a_reading_under_way_and_lets_the_lock_go()
    {
        using var otherClient = new FflogsClient(site);
        var other = Refresher(otherClient);
        site.Hold = new TaskCompletionSource();
        Assert.True(other.Start(false, "pressed"));
        for (var waited = 0; site.Sequence().Count == 0 && waited < 500; waited++) await Task.Delay(10);
        other.Dispose();
        Assert.Equal((RefreshPhase.Skipped, "the plugin was unloading"), (other.State.Phase, other.State.Text));
        Assert.False(File.Exists(FilePath));
        NothingLeftBehind();
        // the window that is left reads
        site.Hold = null;
        Assert.Equal(RefreshPhase.Done, (await Pressed()).Phase);
    }

    [Fact]
    public void After_the_unload_nothing_starts_and_a_second_unload_is_harmless()
    {
        using var otherClient = new FflogsClient(site);
        var other = Refresher(otherClient);
        other.Dispose();
        Assert.False(other.Start(false, "pressed"));
        Assert.False(other.Start(true, "login"));
        Assert.Equal(RefreshPhase.Idle, other.State.Phase);
        other.Dispose();
        Assert.Empty(site.Sequence());
    }

    [Fact]
    public async Task Neither_the_key_nor_a_token_nor_a_players_name_reaches_the_log_the_page_or_the_file()
    {
        await Pressed();
        site.Instead = what => what == "boss 102" ? Site.Json(HttpStatusCode.InternalServerError, "{\"message\":\"Server Error\"}") : null;
        await Pressed();
        site.Instead = null;
        site.Valid = "gone";
        await Pressed();
        site.Secret = "another";
        site.Valid = null;
        using var fresh = new FflogsClient(site);
        using var other = Refresher(fresh);
        var states = new List<RefreshState> { refresher.State, await other.Run(false, CancellationToken.None) };
        Assert.Equal(RefreshPhase.Failed, states[1].Phase);
        var written = said.Concat(states.Select(state => state.Text)).Append(File.ReadAllText(FilePath)).ToList();
        Assert.Contains(written, line => line.StartsWith("ranks api: First: ", StringComparison.Ordinal));
        Assert.Equal(2, site.Tokens.Count);
        foreach (var secret in site.Tokens.Append(Secret).Append(Id).Append(Player).Append("Somewhere"))
            Assert.DoesNotContain(written, line => line.Contains(secret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Every_step_of_a_reading_goes_to_the_log()
    {
        await Pressed();
        Assert.Equal("ranks api: started (pressed)", said[0]);
        Assert.StartsWith("ranks api: Test Tier (Savage) (zone 73, difficulty 101, partition 7 \"Standard Comps (7.5)\"), 3 bosses, 10 jobs, 30 reads; "
                          + "32 of this hour's 250 leaderboard reads are used, whole again in 30 minutes; answered in ", said[1]);
        Assert.Matches(@"^ranks api: First: \d+ parses of \d+ jobs in \d+\.\d s, \d+ KB; from JP \d+$", said[2]);
        Assert.Equal("ranks api: done (pressed): 10 jobs on 3 bosses of Test Tier (Savage); 62 of this hour's 250 leaderboard reads are used", said[^1]);
        Assert.Equal(6, said.Count);
        said.Clear();
        now = now.AddMinutes(3);
        await Login();
        Assert.Equal(new[] { "ranks api: not asked (login): the numbers were read 3 minutes ago, so FF Logs was not asked again" }, said);
    }
}
