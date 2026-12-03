using System.Text.Json.Nodes;
using XIVHelper.Ranks;
using Xunit;

namespace XIVHelper.Tests;

public sealed class FflogsTests
{
    // FF Logs' own answer to the opening question on 2026-12-03, cut down to thirteen of its zones
    internal const string RealStart = """
{"data":{"rateLimitData":{"limitPerHour":1000,"pointsSpentThisHour":48.59,"pointsResetIn":3222,"databaseLimitPerHour":250,"databasePointsSpentThisHour":32},"gameData":{"classes":[{"specs":[{"name":"Astrologian","slug":"Astrologian"},
{"name":"Bard","slug":"Bard"},{"name":"Black Mage","slug":"BlackMage"},{"name":"Dark Knight","slug":"DarkKnight"},{"name":"Dragoon","slug":"Dragoon"},
{"name":"Machinist","slug":"Machinist"},{"name":"Monk","slug":"Monk"},{"name":"Ninja","slug":"Ninja"},{"name":"Paladin","slug":"Paladin"},
{"name":"Scholar","slug":"Scholar"},{"name":"Summoner","slug":"Summoner"},{"name":"Warrior","slug":"Warrior"},{"name":"White Mage","slug":"WhiteMage"},
{"name":"Red Mage","slug":"RedMage"},{"name":"Samurai","slug":"Samurai"},{"name":"Dancer","slug":"Dancer"},{"name":"Gunbreaker","slug":"Gunbreaker"},
{"name":"Reaper","slug":"Reaper"},{"name":"Sage","slug":"Sage"},{"name":"Viper","slug":"Viper"},
{"name":"Pictomancer","slug":"Pictomancer"}]}]},"worldData":{"expansions":[{"zones":[{"id":77,"name":"The Forked Tower: Magic","difficulties":[{"id":101,"name":"Savage","sizes":[48]},
{"id":100,"name":"Normal","sizes":[48]}],"partitions":[{"id":1,"name":"7.55","default":true},{"id":2,"name":"7.55","default":true},
{"id":3,"name":"7.55","default":true}],"encounters":[{"id":2075,"name":"Two-headed Aevis"},{"id":2076,"name":"Sword Dancer"},{"id":2077,"name":"Necrophobia"},
{"id":2078,"name":"Index"}]},{"id":73,"name":"AAC Heavyweight","difficulties":[{"id":101,"name":"Savage","sizes":[8]},
{"id":100,"name":"Normal","sizes":[8]}],"partitions":[{"id":1,"name":"Standard Comps (7.4)","default":false},{"id":2,"name":"Non-Standard Comps (7.4)","default":false},
{"id":3,"name":"Standard Comps (7.4)","default":false},{"id":4,"name":"Non-Standard Comps (7.4)","default":false},{"id":5,"name":"Standard Comps (7.4)","default":false},
{"id":6,"name":"Non-Standard Comps (7.4)","default":false},{"id":7,"name":"Standard Comps (7.5)","default":true},
{"id":8,"name":"Non-Standard Comps (7.5)","default":false},{"id":9,"name":"Standard Comps (7.5)","default":true},
{"id":10,"name":"Non-Standard Comps (7.5)","default":false},{"id":11,"name":"Standard Comps (7.5)","default":true},
{"id":12,"name":"Non-Standard Comps (7.5)","default":false},{"id":13,"name":"Standard Comps (Echo)","default":false},
{"id":14,"name":"Non-Standard Comps (Echo)","default":false},{"id":15,"name":"Standard Comps (Echo)","default":false},
{"id":16,"name":"Non-Standard Comps (Echo)","default":false},{"id":17,"name":"Standard Comps (Echo)","default":false},
{"id":18,"name":"Non-Standard Comps (Echo)","default":false}],"encounters":[{"id":101,"name":"Vamp Fatale"},{"id":102,"name":"Red Hot and Deep Blue"},
{"id":103,"name":"The Tyrant"},{"id":104,"name":"Lindwurm"},{"id":105,"name":"Lindwurm II"}]},
{"id":68,"name":"AAC Cruiserweight","difficulties":[{"id":101,"name":"Savage","sizes":[8]},
{"id":100,"name":"Normal","sizes":[8]}],"partitions":[{"id":1,"name":"Standard Comps (7.2)","default":false},{"id":2,"name":"Non-Standard Comps (7.2)","default":false},
{"id":3,"name":"Standard Comps (7.2)","default":false},{"id":4,"name":"Non-Standard Comps (7.2)","default":false},{"id":5,"name":"Standard Comps (7.2)","default":false},
{"id":6,"name":"Non-Standard Comps (7.2)","default":false},{"id":7,"name":"Standard Comps (7.3)","default":true},
{"id":8,"name":"Non-Standard Comps (7.3)","default":false},{"id":9,"name":"Standard Comps (7.3)","default":true},
{"id":10,"name":"Non-Standard Comps (7.3)","default":false},{"id":11,"name":"Standard Comps (7.3)","default":true},
{"id":12,"name":"Non-Standard Comps (7.3)","default":false}],"encounters":[{"id":97,"name":"Dancing Green"},{"id":98,"name":"Sugar Riot"},
{"id":99,"name":"Brute Abombinator"},{"id":100,"name":"Howling Blade"}]},{"id":62,"name":"AAC Light-Heavyweight","difficulties":[{"id":101,"name":"Savage","sizes":[8]},
{"id":100,"name":"Normal","sizes":[8]}],"partitions":[{"id":1,"name":"Standard Comps (7.0)","default":false},{"id":2,"name":"Non-Standard Comps (7.0)","default":false},
{"id":3,"name":"Standard Comps (7.0)","default":false},{"id":4,"name":"Non-Standard Comps (7.0)","default":false},{"id":5,"name":"Standard Comps (7.0)","default":false},
{"id":6,"name":"Non-Standard Comps (7.0)","default":false},{"id":7,"name":"Standard Comps (7.05)","default":false},
{"id":8,"name":"Non-Standard Comps (7.05)","default":false},{"id":9,"name":"Standard Comps (7.05)","default":false},
{"id":10,"name":"Non-Standard Comps (7.05)","default":false},{"id":11,"name":"Standard Comps (7.05)","default":false},
{"id":12,"name":"Non-Standard Comps (7.05)","default":false},{"id":13,"name":"Standard Comps (7.1)","default":true},
{"id":14,"name":"Non-Standard Comps (7.1)","default":false},{"id":15,"name":"Standard Comps (7.1)","default":true},
{"id":16,"name":"Non-Standard Comps (7.1)","default":false},{"id":17,"name":"Standard Comps (7.1)","default":true},
{"id":18,"name":"Non-Standard Comps (7.1)","default":false}],"encounters":[{"id":93,"name":"Black Cat"},{"id":94,"name":"Honey B. Lovely"},
{"id":95,"name":"Brute Bomber"},{"id":96,"name":"Wicked Thunder"}]},
{"id":76,"name":"Dancing Mad","difficulties":[{"id":100,"name":"Normal","sizes":[8]}],"partitions":[{"id":1,"name":"Standard Comps (7.51)","default":true},
{"id":2,"name":"Non-Standard Comps (7.51)","default":false},{"id":3,"name":"Standard Comps (7.51)","default":true},
{"id":4,"name":"Non-Standard Comps (7.51)","default":false},{"id":5,"name":"Standard Comps (7.51)","default":true},
{"id":6,"name":"Non-Standard Comps (7.51)","default":false}],"encounters":[{"id":1085,"name":"Dancing Mad"}]},
{"id":72,"name":"Trials III (Extreme)","difficulties":[{"id":100,"name":"Normal","sizes":[8]}],"partitions":[{"id":1,"name":"Standard Comps (7.4)","default":false},
{"id":2,"name":"Non-Standard Comps (7.4)","default":false},{"id":3,"name":"Standard Comps (7.4)","default":false},
{"id":4,"name":"Non-Standard Comps (7.4)","default":false},{"id":5,"name":"Standard Comps (7.4)","default":false},
{"id":6,"name":"Non-Standard Comps (7.4)","default":false},{"id":7,"name":"Standard Comps (7.5)","default":true},
{"id":8,"name":"Non-Standard Comps (7.5)","default":false},{"id":9,"name":"Standard Comps (7.5)","default":true},
{"id":10,"name":"Non-Standard Comps (7.5)","default":false},{"id":11,"name":"Standard Comps (7.5)","default":true},
{"id":12,"name":"Non-Standard Comps (7.5)","default":false}],"encounters":[{"id":1083,"name":"Doomtrain"},{"id":1084,"name":"Enuo"}]},
{"id":61,"name":"Dungeons (Criterion Legacy)","difficulties":[{"id":11,"name":"Savage","sizes":[4]},
{"id":10,"name":"Normal","sizes":[4]}],"partitions":[{"id":1,"name":"default","default":true},{"id":2,"name":"default","default":true},
{"id":3,"name":"default","default":true}],"encounters":[{"id":4542,"name":"Another Sil'dihn Subterrane"},{"id":4543,"name":"Another Mount Rokkon"},
{"id":4544,"name":"Another Aloalo Island"}]},{"id":60,"name":"Delubrum Reginae","difficulties":[{"id":101,"name":"Savage","sizes":[48]},
{"id":100,"name":"Normal","sizes":[24]}],"partitions":[{"id":1,"name":"default","default":true},{"id":2,"name":"default","default":true},
{"id":3,"name":"default","default":true}],"encounters":[{"id":2053,"name":"Trinity Seeker"},{"id":2054,"name":"The Queen's Guard"},{"id":2055,"name":"Trinity Avowed"},
{"id":2056,"name":"The Queen"}]},{"id":71,"name":"Deep Dungeons","difficulties":[{"id":101,"name":"Savage","sizes":[4]},
{"id":100,"name":"Normal","sizes":[4]}],"partitions":[{"id":1,"name":"default","default":true},{"id":2,"name":"default","default":true},
{"id":3,"name":"default","default":true}],"encounters":[{"id":4548,"name":"Eminent Grief"}]}]},
{"zones":[{"id":54,"name":"Anabaseios","difficulties":[{"id":101,"name":"Savage","sizes":[8]},
{"id":100,"name":"Normal","sizes":[8]}],"partitions":[{"id":1,"name":"Standard Comps (6.4)","default":false},{"id":2,"name":"Non-Standard Comps (6.4)","default":false},
{"id":3,"name":"Standard Comps (6.4)","default":false},{"id":4,"name":"Non-Standard Comps (6.4)","default":false},{"id":5,"name":"Standard Comps (6.4)","default":false},
{"id":6,"name":"Non-Standard Comps (6.4)","default":false},{"id":7,"name":"Standard Comps (6.5)","default":true},
{"id":8,"name":"Non-Standard Comps (6.5)","default":false},{"id":9,"name":"Standard Comps (6.5)","default":true},
{"id":10,"name":"Non-Standard Comps (6.5)","default":false},{"id":11,"name":"Standard Comps (6.5)","default":true},
{"id":12,"name":"Non-Standard Comps (6.5)","default":false},{"id":13,"name":"Standard Comps (Echo)","default":false},
{"id":14,"name":"Non-Standard Comps (Echo)","default":false},{"id":15,"name":"Standard Comps (Echo)","default":false},
{"id":16,"name":"Non-Standard Comps (Echo)","default":false},{"id":17,"name":"Standard Comps (Echo)","default":false},
{"id":18,"name":"Non-Standard Comps (Echo)","default":false}],"encounters":[{"id":88,"name":"Kokytos"},{"id":89,"name":"Pandaemonium"},{"id":90,"name":"Themis"},
{"id":91,"name":"Athena"},{"id":92,"name":"Pallas Athena"}]},{"id":51,"name":"Dungeons (Criterion)","difficulties":[{"id":11,"name":"Savage","sizes":[4]},
{"id":10,"name":"Normal","sizes":[4]}],"partitions":[{"id":1,"name":"default","default":true},{"id":2,"name":"default","default":true},
{"id":3,"name":"default","default":true}],"encounters":[{"id":4533,"name":"Another Sil'dihn Subterrane"},{"id":4536,"name":"Another Mount Rokkon"},
{"id":4538,"name":"Another Aloalo Island"}]}]},
{"zones":[{"id":25,"name":"Omega: Alphascape (Savage)","difficulties":[{"id":100,"name":"Normal","sizes":[8]}],"partitions":[{"id":1,"name":"Standard Comps","default":true},
{"id":2,"name":"Non-Standard Comps","default":false},{"id":3,"name":"Standard Comps","default":true},{"id":4,"name":"Non-Standard Comps","default":false},
{"id":5,"name":"Standard Comps","default":true},{"id":6,"name":"Non-Standard Comps","default":false},{"id":7,"name":"Standard Comps (Echo)","default":false},
{"id":8,"name":"Non-Standard Comps (Echo)","default":false},{"id":9,"name":"Standard Comps (Echo)","default":false},
{"id":10,"name":"Non-Standard Comps (Echo)","default":false},{"id":11,"name":"Standard Comps (Echo)","default":false},
{"id":12,"name":"Non-Standard Comps (Echo)","default":false}],"encounters":[{"id":60,"name":"Chaos"},{"id":61,"name":"Midgardsormr"},{"id":62,"name":"Omega"},
{"id":63,"name":"Omega-M and Omega-F"},{"id":64,"name":"The Final Omega"}]}]},
{"zones":[{"id":13,"name":"Alexander: The Creator (Savage)","difficulties":[{"id":100,"name":"Normal","sizes":[8]}],"partitions":[{"id":1,"name":"Standard Comps","default":true},
{"id":2,"name":"Non-Standard Comps","default":false},{"id":3,"name":"Standard Comps (3.55b+)","default":false},
{"id":4,"name":"Non-Standard Comps (3.55b+)","default":false},{"id":5,"name":"Standard Comps (Echo)","default":false},
{"id":6,"name":"Non-Standard Comps (Echo)","default":false}],"encounters":[{"id":34,"name":"Refurbisher 0"},{"id":35,"name":"Lamebrix Strikebocks"},
{"id":36,"name":"Cruise Chaser"},{"id":37,"name":"Alexander Prime"},{"id":5008,"name":"Faust Z"}]}]}]}}}
""";

    private static readonly FflogsBoss Boss = new(101, "Vamp Fatale");
    private static readonly FflogsJob[] Three = { new("Viper", "Viper"), new("Black Mage", "BlackMage"), new("Sage", "Sage") };
    private static readonly FflogsTier Heavyweight = new(73, "AAC Heavyweight (Savage)", 101, 7, "Standard Comps (7.5)",
        new[] { Boss, new FflogsBoss(102, "Red Hot and Deep Blue") });

    private static JsonNode Start() => JsonNode.Parse(RealStart)!;

    private static IEnumerable<JsonArray> ZoneLists(JsonNode start) => start["data"]!["worldData"]!["expansions"]!.AsArray().Select(expansion => expansion!["zones"]!.AsArray());

    private static JsonNode Zone(JsonNode start, int id) => ZoneLists(start).SelectMany(zones => zones).First(zone => zone!["id"]!.GetValue<int>() == id)!;

    private static void Remove(JsonNode start, int id)
    {
        foreach (var zones in ZoneLists(start))
            foreach (var zone in zones.Where(zone => zone!["id"]!.GetValue<int>() == id).ToList()) zones.Remove(zone);
    }

    private static FflogsBossRanks Ranks(FflogsBoss boss, params (string Slug, double[] Amounts)[] lists)
        => new(boss, lists.ToDictionary(list => list.Slug, list => (IReadOnlyList<double>)list.Amounts), new Dictionary<string, string>(), new Dictionary<string, int>(), null, lists.Length);

    private static FflogsBossRanks Refusing(FflogsBossRanks ranks, params (string Slug, string Why)[] refused)
        => ranks with { Refused = refused.ToDictionary(job => job.Slug, job => job.Why) };

    private const string KeyId = "0b6f2a5e-1111-2222-3333-444455556666";
    private const string KeySecret = "s3cr3tS3cr3tS3cr3tS3cr3tS3cr3tS3cr3tS3cr";
    private const string TwoLines = "fflogs-key.txt needs two lines, the client id and under it the client secret";

    [Theory]
    [InlineData(KeyId + "\n" + KeySecret)]
    [InlineData(KeyId + "\r\n" + KeySecret + "\r\n")]
    [InlineData("\uFEFF" + KeyId + "\n\n   " + KeySecret + "   \n\n")]
    [InlineData("Client ID: " + KeyId + "\nClient Secret: " + KeySecret)]
    [InlineData("id = " + KeyId + "\nsecret\t=\t" + KeySecret + "\nsomething else")]
    [InlineData("Client ID\n" + KeyId + "\nClient Secret\n" + KeySecret + "\n")]
    [InlineData("client_id:\r\n" + KeyId + "\r\n\r\nclient_secret:\r\n" + KeySecret)]
    [InlineData("From https://www.fflogs.com/api/clients/\n" + KeyId + "\n" + KeySecret)]
    [InlineData(KeyId + "  # fflogs.com/api/clients\n" + KeySecret + " (secret)\n")]
    [InlineData("FFLOGS_CLIENT_ID=\"" + KeyId + "\"\nFFLOGS_CLIENT_SECRET=\"" + KeySecret + "\"\n")]
    [InlineData("client_id: '" + KeyId + "',\nclient_secret: '" + KeySecret + "';")]
    [InlineData("\"client_id\": \"" + KeyId + "\",\n\"client_secret\": \"" + KeySecret + "\"")]
    [InlineData("Client ID:\u00A0" + KeyId + "\nClient Secret:\u00A0" + KeySecret)]
    [InlineData("Client ID\u00A0" + KeyId + "\nClient Secret\u3000" + KeySecret)]
    [InlineData("\u200B" + KeyId + "\u200B\n<" + KeySecret + ">")]
    [InlineData("`" + KeyId + "`\n(" + KeySecret + ")\n")]
    [InlineData(KeyId + "  # client-for-xiv-helper\n" + KeySecret + "  # made-2026-12-03-for-the-helper\n")]
    [InlineData("Name: xivhelper-rankings\n" + KeyId + "\n" + KeySecret)]
    [InlineData("FFLOGS_CLIENT_ID\n" + KeyId + "\nFFLOGS_CLIENT_SECRET\n" + KeySecret)]
    [InlineData("{\"client_id\":\"" + KeyId + "\",\"client_secret\":\"" + KeySecret + "\"}")]
    [InlineData(KeySecret + "\n" + KeyId + "\n")]
    [InlineData("Client ID: " + KeyId + ".\nClient Secret: " + KeySecret + ".")]
    [InlineData("**" + KeyId + "**\n**" + KeySecret + "**")]
    [InlineData("Client ID: " + KeyId + "\nSecret: " + KeySecret + ".\nmade-for-the-helper-today")]
    [InlineData("- " + KeyId + "\n- __" + KeySecret + "__\n")]
    [InlineData("#" + KeyId + " | " + KeySecret + "!")]
    [InlineData("xivhelper-rankings-for-my-characters\n" + KeyId + "\nthe_secret_of_my_client_for_the_helper_x\n" + KeySecret)]
    public void A_key_is_the_first_two_values_whatever_labels_stand_before_or_above_them(string text)
        => Assert.Equal((new FflogsKey(KeyId, KeySecret), null), Fflogs.ReadKey(text));

    [Theory]
    [InlineData("0123456789abcdefghij\nklmnopqrstuvwxyz0123\n", "0123456789abcdefghij", "klmnopqrstuvwxyz0123")]
    [InlineData("Client ID: 0123456789abcdefghij\nClient Secret: klmnopqrstuvwxyz0123\nmade-for-the-helper-today\n", "0123456789abcdefghij", "klmnopqrstuvwxyz0123")]
    [InlineData(KeyId + "\nklmnopqrstuvwxyz0123\n", KeyId, "klmnopqrstuvwxyz0123")]
    [InlineData("0123456789abcdefghij\n" + KeySecret + "\n", "0123456789abcdefghij", KeySecret)]
    [InlineData("klmnopqrstuvwxyz0123\n" + KeyId, "klmnopqrstuvwxyz0123", KeyId)]
    [InlineData("id: 0123456789abcdefghij.\nsecret: *klmnopqrstuvwxyz0123*!", "0123456789abcdefghij", "klmnopqrstuvwxyz0123")]
    [InlineData("client-identifier-is 0123456789abcdefghij\nclient-secret-for-it klmnopqrstuvwxyz0123", "0123456789abcdefghij", "klmnopqrstuvwxyz0123")]
    public void A_key_of_another_shape_is_the_first_two_lines_that_hold_a_value(string text, string id, string secret)
        => Assert.Equal((new FflogsKey(id, secret), null), Fflogs.ReadKey(text));

    [Theory]
    [InlineData(null, "fflogs-key.txt is empty")]
    [InlineData("", "fflogs-key.txt is empty")]
    [InlineData(" \r\n\t\n", "fflogs-key.txt is empty")]
    [InlineData(KeyId + "\n", TwoLines)]
    [InlineData("\n\nClient ID: " + KeyId, TwoLines)]
    [InlineData("Client ID\nClient Secret\n", TwoLines)]
    [InlineData("too-short\nboth-of-them\n", TwoLines)]
    [InlineData("https://www.fflogs.com/api/clients/\nhttps://www.fflogs.com/oauth/token\n", TwoLines)]
    [InlineData("\uFEFF", "fflogs-key.txt is empty")]
    [InlineData(KeySecret + "\n", TwoLines)]
    [InlineData("{\"client_id\":\"0123456789abcdefghij\",\"client_secret\":\"klmnopqrstuvwxyz0123\"}", TwoLines)]
    [InlineData("\"\"\n''\n", TwoLines)]
    [InlineData("https://example.com/a-long-word-in-an-address\nhttps://example.com/another-long-word-there\n", TwoLines)]
    public void A_file_without_two_values_is_no_key_and_says_what_is_missing(string? text, string why)
        => Assert.Equal((null, why), Fflogs.ReadKey(text));

    [Fact]
    public void The_newest_savage_raid_for_eight_is_the_tier_with_its_bosses_partition_jobs_and_allowance()
    {
        var (start, why) = Fflogs.ReadStart(RealStart);
        Assert.Null(why);
        var tier = start!.Tier;
        Assert.Equal((73, "AAC Heavyweight (Savage)", 101, 7, "Standard Comps (7.5)"), (tier.Zone, tier.Name, tier.Difficulty, tier.Partition, tier.PartitionName));
        Assert.Equal(new[] { (101, "Vamp Fatale"), (102, "Red Hot and Deep Blue"), (103, "The Tyrant"), (104, "Lindwurm"), (105, "Lindwurm II") },
            tier.Bosses.Select(boss => (boss.Id, boss.Name)));
        Assert.Equal(21, start.Jobs.Count);
        Assert.Equal(new FflogsJob("Astrologian", "Astrologian"), start.Jobs[0]);
        Assert.Contains(new FflogsJob("Black Mage", "BlackMage"), start.Jobs);
        Assert.Equal(new FflogsBudget(1000, 48.59, 250, 32, 3222), start.Budget);
    }

    [Fact]
    public void Savage_for_another_party_size_or_in_the_name_only_is_no_raid_tier()
    {
        var start = Start();
        // without the three tiers of this expansion: the one before, not the tower for 48 or the dungeons for four
        foreach (var id in new[] { 73, 68, 62 }) Remove(start, id);
        Assert.Equal((54, "Anabaseios (Savage)"), (Fflogs.ReadStart(start.ToJsonString()).Start!.Tier.Zone, Fflogs.ReadStart(start.ToJsonString()).Start!.Tier.Name));
        Remove(start, 54);
        Assert.Equal((null, "FF Logs lists no savage raid for eight players"), Fflogs.ReadStart(start.ToJsonString()));
    }

    [Fact]
    public void A_newer_tier_is_taken_wherever_FF_Logs_lists_it()
    {
        var start = Start();
        var zone = JsonNode.Parse("""
            {"id":81,"name":"A New Raid","difficulties":[{"id":100,"name":"Normal","sizes":[8]},{"id":107,"name":"savage","sizes":[4,8]}],"partitions":[],
             "encounters":[{"id":201,"name":"First"},{"id":0,"name":""},{"name":"No Number"},{"id":202,"name":"Second"}]}
            """)!;
        start["data"]!["worldData"]!["expansions"]!.AsArray().Add(new JsonObject { ["zones"] = new JsonArray(zone) });
        var tier = Fflogs.ReadStart(start.ToJsonString()).Start!.Tier;
        Assert.Equal((81, "A New Raid (Savage)", 107, null, ""), (tier.Zone, tier.Name, tier.Difficulty, tier.Partition, tier.PartitionName));
        Assert.Equal(new[] { new FflogsBoss(201, "First"), new FflogsBoss(202, "Second") }, tier.Bosses);
        Assert.DoesNotContain("partition", Fflogs.RankQuery(tier, tier.Bosses[0], Three));
        zone["encounters"] = new JsonArray();
        Assert.Equal((null, "FF Logs lists no bosses for A New Raid"), Fflogs.ReadStart(start.ToJsonString()));
    }

    [Fact]
    public void Of_the_default_partitions_the_first_is_asked_for_in_whatever_order_they_come()
    {
        var start = Start();
        var partitions = Zone(start, 73)["partitions"]!.AsArray();
        var turned = partitions.Reverse().Select(part => part!.DeepClone()).ToArray();
        partitions.Clear();
        foreach (var part in turned) partitions.Add(part);
        Assert.Equal((7, "Standard Comps (7.5)"), (Fflogs.ReadStart(start.ToJsonString()).Start!.Tier.Partition, Fflogs.ReadStart(start.ToJsonString()).Start!.Tier.PartitionName));
        foreach (var part in partitions) part!["default"] = false;
        Assert.Null(Fflogs.ReadStart(start.ToJsonString()).Start!.Tier.Partition);
    }

    [Fact]
    public void A_job_whose_slug_could_change_the_question_is_left_out()
    {
        var start = Start();
        var specs = start["data"]!["gameData"]!["classes"]![0]!["specs"]!.AsArray();
        specs.Add(new JsonObject { ["name"] = "Odd", ["slug"] = "Odd\") { name } other: zone(id: 1" });
        specs.Add(new JsonObject { ["name"] = "Spaced", ["slug"] = "Black Mage" });
        specs.Add(new JsonObject { ["name"] = "Viper again", ["slug"] = "viper" });
        specs.Add(new JsonObject { ["name"] = "", ["slug"] = "Nameless" });
        specs.Add(new JsonObject { ["name"] = "No slug" });
        var jobs = Fflogs.ReadStart(start.ToJsonString()).Start!.Jobs;
        Assert.Equal(21, jobs.Count);
        Assert.All(jobs, job => Assert.Matches("^[A-Za-z0-9]+$", job.Slug));
        Assert.DoesNotContain(jobs, job => job.Name is "Odd" or "Spaced" or "Viper again" or "No slug" || job.Name.Length == 0);
    }

    [Fact]
    public void Without_jobs_or_an_allowance_there_is_no_start()
    {
        var start = Start();
        start["data"]!["rateLimitData"]!.AsObject().Remove("pointsResetIn");
        Assert.Equal((null, "FF Logs did not say what this key may still spend"), Fflogs.ReadStart(start.ToJsonString()));
        start = Start();
        start["data"]!["gameData"]!["classes"] = new JsonArray();
        Assert.Equal((null, "FF Logs named no jobs"), Fflogs.ReadStart(start.ToJsonString()));
    }

    [Fact]
    public void A_key_without_the_separate_count_spends_its_reads_from_the_one_allowance()
    {
        var start = Start();
        var rate = start["data"]!["rateLimitData"]!.AsObject();
        rate.Remove("databaseLimitPerHour");
        rate.Remove("databasePointsSpentThisHour");
        Assert.Equal(new FflogsBudget(1000, 48.59, 1000, 48.59, 3222), Fflogs.ReadStart(start.ToJsonString()).Start!.Budget);
    }

    [Theory]
    [InlineData("{\"errors\":[{\"message\":\"Cannot query field \\\"nothing\\\" on type \\\"Query\\\".\"}]}", "FF Logs refused the question (Cannot query field \"nothing\" on type \"Query\")")]
    [InlineData("{\"errors\":[{}],\"data\":{}}", "FF Logs refused the question (no reason given)")]
    [InlineData("{\"errors\":[{\"message\":\"\"}]}", "FF Logs refused the question (no reason given)")]
    [InlineData("{\"errors\":[{\"message\":\" . \"}]}", "FF Logs refused the question (no reason given)")]
    [InlineData("<html><title>Just a moment...</title></html>", "FF Logs' answer could not be read (")]
    [InlineData("{\"message\":\"\"}", "FF Logs' answer holds no data")]
    [InlineData("{\"data\":null}", "FF Logs' answer holds no data")]
    [InlineData("[]", "FF Logs' answer holds no data")]
    public void An_answer_that_is_not_data_says_why_to_either_reader(string json, string why)
    {
        var (start, first) = Fflogs.ReadStart(json);
        var (ranks, second) = Fflogs.ReadRanks(json, Boss, Three);
        Assert.Null(start);
        Assert.Null(ranks);
        Assert.StartsWith(why, first);
        Assert.StartsWith(why, second);
    }

    [Fact]
    public void One_question_asks_every_jobs_aDPS_list_of_one_boss()
        => Assert.Equal("{ worldData { encounter(id: 102) { j0: characterRankings(specName: \"Viper\", metric: dps, difficulty: 101, partition: 7) "
                        + "j1: characterRankings(specName: \"BlackMage\", metric: dps, difficulty: 101, partition: 7) "
                        + "j2: characterRankings(specName: \"Sage\", metric: dps, difficulty: 101, partition: 7) } } "
                        + "rateLimitData { limitPerHour pointsSpentThisHour pointsResetIn databaseLimitPerHour databasePointsSpentThisHour } }",
            Fflogs.RankQuery(Heavyweight, Heavyweight.Bosses[1], Three));

    [Fact]
    public void The_amounts_are_read_and_the_regions_counted_and_nothing_else_of_a_parse()
    {
        const string json = """
            {"data":{"worldData":{"encounter":{
              "j0":{"page":1,"hasMorePages":true,"count":6,"rankings":[
                {"name":"Somebody Else","amount":48083.04,"server":{"id":1,"name":"Somewhere","region":"JP"},"aDPS":48083.04,"report":{"code":"abc","fightID":3}},
                {"name":"Another One","amount":47000,"server":{"id":2,"name":"Elsewhere","region":"NA"}},
                {"name":"Third","amount":46000.5}]},
              "j1":{"error":"Invalid class and spec specified."},
              "j2":{"page":1,"hasMorePages":false,"count":0,"rankings":[]}}},
             "rateLimitData":{"limitPerHour":1000,"pointsSpentThisHour":70.5,"pointsResetIn":1800,"databaseLimitPerHour":250,"databasePointsSpentThisHour":53}}}
            """;
        var (ranks, why) = Fflogs.ReadRanks(json, Boss, Three);
        Assert.Null(why);
        Assert.Equal(Boss, ranks!.Boss);
        Assert.Equal(new[] { 48083.04, 47000, 46000.5 }, ranks.Amounts["Viper"]);
        Assert.Empty(ranks.Amounts["BlackMage"]);
        Assert.Empty(ranks.Amounts["Sage"]);
        Assert.Equal(new Dictionary<string, int> { ["JP"] = 1, ["NA"] = 1, ["?"] = 1 }, ranks.Regions);
        Assert.Equal(new Dictionary<string, string> { ["BlackMage"] = "Invalid class and spec specified" }, ranks.Refused);
        Assert.Equal(new FflogsBudget(1000, 70.5, 250, 53, 1800), ranks.Budget);
        // the two lists sent: a refusal is none
        Assert.Equal(2, ranks.Sent);
    }

    [Theory]
    [InlineData("{\"name\":\"No Amount\",\"server\":{\"region\":\"EU\"}}")]
    [InlineData("{\"name\":\"Nothing\",\"amount\":0,\"server\":{\"region\":\"EU\"}}")]
    [InlineData("{\"name\":\"Less\",\"amount\":-5,\"server\":{\"region\":\"EU\"}}")]
    [InlineData("{\"name\":\"Words\",\"amount\":\"12\",\"server\":{\"region\":\"EU\"}}")]
    public void A_list_with_a_row_that_has_no_amount_is_no_list(string row)
    {
        var json = "{\"data\":{\"worldData\":{\"encounter\":{\"j0\":{\"rankings\":[{\"amount\":9,\"server\":{\"region\":\"JP\"}}," + row + ",{\"amount\":7}]},"
                   + "\"j1\":{\"rankings\":[{\"amount\":5,\"server\":{\"region\":\"NA\"}}]},\"j2\":{\"rankings\":[]}}}}}";
        var (ranks, why) = Fflogs.ReadRanks(json, Boss, Three);
        Assert.Null(why);
        Assert.Equal(new Dictionary<string, string> { ["Viper"] = "a row without an amount" }, ranks!.Refused);
        Assert.Empty(ranks.Amounts["Viper"]);
        Assert.Equal(new[] { 5.0 }, ranks.Amounts["BlackMage"]);
        // its rows are not counted either
        Assert.Equal(new Dictionary<string, int> { ["NA"] = 1 }, ranks.Regions);
        // it was sent all the same, and so was read
        Assert.Equal(3, ranks.Sent);
    }

    [Fact]
    public void A_boss_FF_Logs_does_not_know_or_refuses_for_every_job_is_no_reading()
    {
        Assert.Equal((null, "FF Logs does not know the boss Vamp Fatale"), Fflogs.ReadRanks("{\"data\":{\"worldData\":{\"encounter\":null}}}", Boss, Three));
        const string refused = "{\"data\":{\"worldData\":{\"encounter\":{\"j0\":{\"error\":\"Invalid class and spec specified.\"},\"j1\":{\"error\":\"Other\"},\"j2\":{\"page\":1}}}}}";
        Assert.Equal((null, "FF Logs gave no leaderboard for Vamp Fatale (Invalid class and spec specified)"), Fflogs.ReadRanks(refused, Boss, Three));
    }

    [Fact]
    public void A_job_without_a_list_is_named_with_the_reason_and_the_others_still_count()
    {
        var four = Three.Append(new FflogsJob("Monk", "Monk")).ToList();
        // left out of the answer, refused without a reason, and a list that holds no rankings
        var (ranks, why) = Fflogs.ReadRanks("{\"data\":{\"worldData\":{\"encounter\":{\"j1\":{\"error\":\"\"},\"j2\":{\"page\":1},\"j3\":{\"rankings\":[{\"amount\":5}]}}}}}", Boss, four);
        Assert.Null(why);
        Assert.Equal(new Dictionary<string, string> { ["Viper"] = "no list in the answer", ["BlackMage"] = "no reason given", ["Sage"] = "a list without rankings" }, ranks!.Refused);
        Assert.Equal(new[] { 5.0 }, ranks.Amounts["Monk"]);
        Assert.Null(ranks.Budget);
        Assert.Equal(2, ranks.Sent);
        // a refusal that is no text is one all the same, and no list
        var (odd, fine) = Fflogs.ReadRanks("{\"data\":{\"worldData\":{\"encounter\":{\"j0\":{\"error\":{\"message\":\"Other\"}},\"j1\":{\"error\":7,\"rankings\":[{\"amount\":5}]},"
                                           + "\"j2\":{\"error\":null,\"rankings\":[{\"amount\":6}]}}}}}", Boss, Three);
        Assert.Null(fine);
        Assert.Equal(new Dictionary<string, string> { ["Viper"] = "no reason given", ["BlackMage"] = "no reason given" }, odd!.Refused);
        Assert.Equal(new[] { 6.0 }, odd.Amounts["Sage"]);
        Assert.Equal(1, odd.Sent);
        // an empty list is a list: nobody has cleared the boss on that job
        var (empty, none) = Fflogs.ReadRanks("{\"data\":{\"worldData\":{\"encounter\":{\"j0\":{\"error\":\"Other\"},\"j1\":{\"rankings\":[]},\"j2\":{\"rankings\":[]}}}}}", Boss, Three);
        Assert.Null(none);
        Assert.Equal(new[] { "Viper" }, empty!.Refused.Keys);
    }

    [Fact]
    public void A_job_listed_on_one_boss_and_refused_on_another_ends_the_reading_and_one_refused_on_all_is_left_out()
    {
        const string invalid = "Invalid class and spec specified.";
        var (second, third) = (new FflogsBoss(102, "Second"), new FflogsBoss(103, "Third"));
        var lists = new[] { ("Viper", new[] { 1.0 }), ("BlackMage", new[] { 2.0 }), ("Sage", Array.Empty<double>()) };
        var first = Refusing(Ranks(Boss, lists), ("Sage", invalid));
        Assert.Null(Fflogs.Uneven(Three, Array.Empty<FflogsBossRanks>()));
        Assert.Null(Fflogs.Uneven(Three, new[] { first }));
        Assert.Null(Fflogs.Uneven(Three, new[] { first, Refusing(Ranks(second, lists), ("Sage", invalid)), Refusing(Ranks(third, lists), ("Sage", "Other words")) }));
        Assert.Equal("FF Logs gave no list for Viper on Second (Server busy)",
            Fflogs.Uneven(Three, new[] { first, Refusing(Ranks(second, lists), ("Viper", "Server busy"), ("Sage", invalid)) }));
        // listed after all on a later boss: the first boss is the one without a list
        Assert.Equal("FF Logs gave no list for Sage on Vamp Fatale (Invalid class and spec specified.)", Fflogs.Uneven(Three, new[] { first, Ranks(second, lists) }));
        Assert.Equal("FF Logs gave no list for Sage on Vamp Fatale (Invalid class and spec specified.)",
            Fflogs.Uneven(Three, new[] { first, Refusing(Ranks(second, lists), ("Sage", invalid)), Ranks(third, lists) }));
        // on a boss in the middle only
        Assert.Equal("FF Logs gave no list for Viper on Second (Server busy)",
            Fflogs.Uneven(Three, new[] { Ranks(Boss, lists), Refusing(Ranks(second, lists), ("Viper", "Server busy")), Ranks(third, lists) }));
        Assert.Equal("FF Logs gave no list for Sage on Vamp Fatale (Invalid class and spec specified.)",
            Fflogs.Uneven(Three, new[] { first, Ranks(second, lists), Refusing(Ranks(third, lists), ("Sage", invalid)) }));
        Assert.Equal(new[] { "Sage" }, Fflogs.LeftOut(Three, new[] { first, Refusing(Ranks(second, lists), ("Sage", invalid)) }));
        Assert.Empty(Fflogs.LeftOut(Three, new[] { first, Ranks(second, lists) }));
        Assert.Empty(Fflogs.LeftOut(Three, Array.Empty<FflogsBossRanks>()));
    }

    [Fact]
    public void A_job_scores_the_middle_of_its_list_against_the_best_jobs_averaged_over_its_bosses()
    {
        var second = new FflogsBoss(102, "Second");
        var nobody = Ranks(new FflogsBoss(103, "Nobody yet"), ("Viper", Array.Empty<double>()));
        // middles 40, 40 and 20: the best is 40
        var first = Ranks(Boss, ("Viper", new[] { 30.0, 50, 40 }), ("BlackMage", new[] { 45.0, 35 }), ("Sage", new[] { 20.0 }));
        // middles 20, 40 and 20
        var jobs = Fflogs.Combine(Three, new[] { first, Ranks(second, ("Viper", new[] { 30.0, 10 }), ("BlackMage", new[] { 40.0 }), ("Sage", new[] { 10.0, 30 })), nobody });
        Assert.Equal(new[] { ("Black Mage", 100.0, (double?)40.0), ("Viper", 75.0, 30.0), ("Sage", 50.0, 20.0) }, jobs.Select(job => (job.Job, job.Score, job.Dps)));
        Assert.All(jobs, job => Assert.Null(job.Max));
        // the Sage on one boss only: averages over different bosses are not given as damage
        jobs = Fflogs.Combine(Three, new[] { first, Ranks(second, ("Viper", new[] { 30.0, 10 }), ("BlackMage", new[] { 40.0 }), ("Sage", Array.Empty<double>())), nobody });
        Assert.Equal(new[] { ("Black Mage", 100.0, (double?)null), ("Viper", 75.0, null), ("Sage", 50.0, null) }, jobs.Select(job => (job.Job, job.Score, job.Dps)));
    }

    [Fact]
    public void Scores_worked_out_on_paper_are_the_ones_given()
    {
        // middles 70, 90 and 20 against 90, then 50, 50 and 45 against 50
        var jobs = Fflogs.Combine(Three, new[]
        {
            Ranks(Boss, ("Viper", new[] { 100.0, 80, 60, 40 }), ("BlackMage", new[] { 90.0 }), ("Sage", new[] { 10.0, 20, 30 })),
            Ranks(new FflogsBoss(102, "Second"), ("Viper", new[] { 50.0 }), ("BlackMage", new[] { 25.0, 75 }), ("Sage", new[] { 40.0, 45, 100 })),
        });
        Assert.Equal(new[] { ("Black Mage", 100.0, (double?)70.0), ("Viper", 88.89, 60.0), ("Sage", 56.11, 32.5) }, jobs.Select(job => (job.Job, job.Score, job.Dps)));
    }

    [Fact]
    public void Jobs_a_rounding_apart_keep_their_order_and_a_job_never_listed_is_left_out()
    {
        var four = new[] { new FflogsJob("Lower", "Lower"), new FflogsJob("Higher", "Higher"), new FflogsJob("Best", "Best"), new FflogsJob("Absent", "Absent") };
        var jobs = Fflogs.Combine(four, new[] { Ranks(Boss, ("Lower", new[] { 99998.0 }), ("Higher", new[] { 99999.0 }), ("Best", new[] { 100000.0 })) });
        Assert.Equal(new[] { ("Best", 100.0), ("Higher", 100.0), ("Lower", 100.0) }, jobs.Select(job => (job.Job, job.Score)));
        Assert.Empty(Fflogs.Combine(four, Array.Empty<FflogsBossRanks>()));
    }

    [Fact]
    public void Whatever_the_lists_hold_the_scores_are_those_worked_out_by_hand()
    {
        var random = new Random(20261203);
        var evens = 0;
        for (var round = 0; round < 300; round++)
        {
            var jobs = Enumerable.Range(0, random.Next(1, 9)).Select(at => new FflogsJob($"Job {at}", $"Job{at}")).ToArray();
            var lists = Enumerable.Range(0, random.Next(1, 6)).Select(boss => jobs.ToDictionary(job => job.Slug,
                _ => Enumerable.Range(0, random.Next(0, 8)).Select(_ => Math.Round(20000 + random.NextDouble() * 30000, 1)).ToArray())).ToArray();
            var sums = new Dictionary<string, (double Score, double Dps, int Bosses)>();
            foreach (var boss in lists)
            {
                var middles = new Dictionary<string, double>();
                foreach (var (slug, amounts) in boss)
                {
                    if (amounts.Length == 0) continue;
                    var sorted = amounts.OrderBy(amount => amount).ToArray();
                    middles[slug] = sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2;
                }
                foreach (var (slug, middle) in middles)
                {
                    var sum = sums.GetValueOrDefault(slug);
                    sums[slug] = (sum.Score + 100 * middle / middles.Values.Max(), sum.Dps + middle, sum.Bosses + 1);
                }
            }
            var expected = jobs.Where(job => sums.ContainsKey(job.Slug)).OrderByDescending(job => sums[job.Slug].Score / sums[job.Slug].Bosses).ToList();
            // the damage only when every job is on every boss somebody is on
            var even = sums.Values.All(sum => sum.Bosses == lists.Count(boss => boss.Values.Any(amounts => amounts.Length > 0)));
            evens += even ? 1 : 0;
            var combined = Fflogs.Combine(jobs, lists.Select((boss, at) => Ranks(new FflogsBoss(at, $"Boss {at}"), boss.Select(list => (list.Key, list.Value)).ToArray())).ToList());
            Assert.Equal(expected.Select(job => job.Name), combined.Select(job => job.Job));
            foreach (var (job, made) in expected.Zip(combined))
            {
                Assert.Equal(sums[job.Slug].Score / sums[job.Slug].Bosses, made.Score, 0.0051);
                if (even) Assert.Equal(sums[job.Slug].Dps / sums[job.Slug].Bosses, made.Dps!.Value, 0.051);
                else Assert.Null(made.Dps);
                Assert.InRange(made.Score, 0, 100);
            }
            Assert.Equal(lists.Count(boss => boss.Values.Any(amounts => amounts.Length > 0)),
                Fflogs.Counted(lists.Select((boss, at) => Ranks(new FflogsBoss(at, "Boss"), boss.Select(list => (list.Key, list.Value)).ToArray())).ToList()));
        }
        // both kinds came up
        Assert.InRange(evens, 20, 280);
    }

    [Theory]
    [InlineData(new[] { 3.0 }, 3.0)]
    [InlineData(new[] { 9.0, 1.0 }, 5.0)]
    [InlineData(new[] { 9.0, 1.0, 4.0 }, 4.0)]
    [InlineData(new[] { 8.0, 2.0, 6.0, 4.0 }, 5.0)]
    public void The_middle_of_a_list_is_its_median(double[] values, double middle) => Assert.Equal(middle, Fflogs.Middle(values));

    [Fact]
    public void The_time_the_allowance_is_whole_again_is_a_minute_in_which_a_press_is_covered()
    {
        var now = new DateTime(2026, 12, 3, 20, 51, 0, DateTimeKind.Local);
        // on the minute it is that minute, a second past it the next
        Assert.Equal("8:57 PM", Fflogs.Again(360, now));
        Assert.Equal("8:58 PM", Fflogs.Again(361, now));
        Assert.Equal("8:58 PM", Fflogs.Again(420, now));
        Assert.Equal("12:04 AM", Fflogs.Again(360, new DateTime(2026, 12, 3, 23, 58, 0, DateTimeKind.Local)));
        // a count below nothing is none
        Assert.Equal("8:51 PM", Fflogs.Again(-120, now));
        // the requests go by a UTC clock
        Assert.Equal("8:57 PM", Fflogs.Again(360, now.ToUniversalTime()));
    }

    [Fact]
    public void A_refresh_is_made_only_when_the_hours_allowance_covers_it()
    {
        var now = new DateTime(2026, 12, 3, 20, 51, 12, DateTimeKind.Local);
        Assert.Null(Fflogs.Short(new FflogsBudget(1000, 48.59, 250, 32, 3222), 105, now));
        Assert.Null(Fflogs.Short(new FflogsBudget(1000, 48.59, 250, 145, 3222), 105, now));
        Assert.Equal("FF Logs allows this key 250 leaderboard reads an hour and 104 are left; a refresh takes 105. The allowance is whole again at 9:45 PM",
            Fflogs.Short(new FflogsBudget(1000, 48.59, 250, 146, 3222), 105, now));
        Assert.Equal("FF Logs allows this key 250 leaderboard reads an hour and 0 are left; a refresh takes 105. The allowance is whole again at 8:52 PM",
            Fflogs.Short(new FflogsBudget(1000, 48.59, 250, 260, 30), 105, now));
        Assert.Null(Fflogs.Short(new FflogsBudget(1000, 885, 250, 0, 600), 105, now));
        Assert.Equal("FF Logs allows this key 1000 points an hour and 114 are left; a refresh takes about 115. The allowance is whole again at 9:02 PM",
            Fflogs.Short(new FflogsBudget(1000, 885.5, 250, 0, 600), 105, now));
        Assert.Equal("137 of this hour's 250 leaderboard reads are used", Fflogs.Spent(new FflogsBudget(1000, 150.2, 250, 137, 600)));
    }

    [Fact]
    public void The_reading_is_a_file_the_rest_of_the_plugin_takes()
    {
        var read = new DateTime(2026, 12, 3, 9, 42, 0, DateTimeKind.Utc);
        var jobs = new List<JobScore> { new() { Job = "Viper", Score = 99.61, Dps = 45773.6 }, new() { Job = "Black Mage", Score = 98.2, Dps = 45120.4 } };
        var file = Fflogs.Reading(Heavyweight, jobs, 5, read);
        Assert.Equal(("https://www.fflogs.com/zone/rankings/73?metric=dps&dpstype=pdps", "AAC Heavyweight (Savage)", "aDPS, Standard Comps (7.5), each job's 100 best parses on 5 bosses", read),
            (file.Source, file.Title, file.View, file.Read));
        Assert.Equal(file.Source, JobRanks.Link(file));
        Assert.Null(JobRanks.Fault(file));
        Assert.Equal("aDPS, each job's 100 best parses on 1 boss", Fflogs.Reading(Heavyweight with { Partition = null, PartitionName = "" }, jobs, 1, read).View);
        var (back, error) = JobRanks.FromJson(JobRanks.ToJson(file));
        Assert.Null(error);
        Assert.Equal(new double?[] { 45773.6, 45120.4 }, back!.Jobs.Select(job => job.Dps));
        Assert.Equal(read, back.Read.ToUniversalTime());
        var rows = JobRanks.Rows(back, JobRanks.Table(new[] { new JobInfo("Viper", "VPR", JobRole.Dps), new JobInfo("Black Mage", "BLM", JobRole.Dps) }));
        Assert.Equal(new[] { ("VPR", (double?)45773.6), ("BLM", 45120.4) }, rows.Select(row => (row.Abbreviation, row.Dps)));
        Assert.Equal("45,774", JobRanks.Damage(45773.6));
        Assert.Equal("a number of Viper is no number", JobRanks.Fault(file with { Jobs = new List<JobScore> { new() { Job = "Viper", Score = 1, Dps = double.NaN } } }));
    }

    [Fact]
    public void A_long_or_many_lined_reason_is_said_in_one_short_line()
    {
        Assert.Equal("one two three", Fflogs.Clip(" one\r\n two\t\tthree "));
        Assert.Equal(163, Fflogs.Clip(new string('x', 400)).Length);
        Assert.Equal("", Fflogs.Clip(null));
        // put into a sentence that closes itself
        Assert.Equal("Access to the path is denied", Fflogs.Clip("Access to the path is denied."));
        Assert.Equal("Just a moment", Fflogs.Clip("Just a moment... \n"));
        Assert.Equal("denied", Fflogs.Clip("denied ."));
        Assert.Equal("", Fflogs.Clip(" . "));
        Assert.Equal("v1.2 of it", Fflogs.Clip("v1.2 of it"));
    }
}
