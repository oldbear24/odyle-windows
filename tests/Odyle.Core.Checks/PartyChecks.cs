using System.Text.Json;
using Odyle.Core;

// Party readiness (PartyReadiness.cs) against the dashboard's shared cases: readiness-vectors.json
// is a copy of the dashboard's tests/readiness-vectors.json, which its reference rules
// (src/readiness.js) run too; the dashboard's integration suite checks that the copies match.
static class PartyChecks
{
    static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    public static void Run()
    {
        using var vectors = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), "tests", "Odyle.Core.Checks", "readiness-vectors.json")));
        var now = DateTimeOffset.Parse(vectors.RootElement.GetProperty("now").GetString()!);
        string Ids(IEnumerable<PartyEntry> list) => string.Join(",", list.Select(e => e.Id));
        string Strings(JsonElement list) => string.Join(",", list.EnumerateArray().Select(e => e.GetString()));
        var cases = 0;
        foreach (var party in vectors.RootElement.GetProperty("parties").EnumerateArray())
        {
            var name = party.GetProperty("name").GetString()!; var expect = party.GetProperty("expect");
            var answer = PartyReadiness.Party(party.GetProperty("entries").Deserialize<PartyEntry[]>(Web)!, now, party.GetProperty("cost").GetInt32());
            Check(Ids(answer.Characters) == Strings(expect.GetProperty("characters")) && Ids(answer.Live) == Strings(expect.GetProperty("live")) && Ids(answer.Ready) == Strings(expect.GetProperty("ready"))
                && Ids(answer.Players) == Strings(expect.GetProperty("players")) && answer.Lowest?.Id == (expect.GetProperty("lowest").ValueKind == JsonValueKind.Null ? null : expect.GetProperty("lowest").GetString())
                && answer.Cubes == expect.GetProperty("cubes").GetInt32() && string.Join(",", answer.Uncounted) == Strings(expect.GetProperty("uncounted")), name);
            cases++;
        }
        foreach (var one in vectors.RootElement.GetProperty("characters").EnumerateArray())
        {
            var name = one.GetProperty("name").GetString()!; var expect = one.GetProperty("expect");
            var got = PartyReadiness.Character(one.GetProperty("character").Deserialize<PartyEntry>(Web)!, now, one.GetProperty("cost").GetInt32());
            Check(string.Equals(got.State.ToString(), expect.GetProperty("state").GetString(), StringComparison.OrdinalIgnoreCase), got.Known == expect.GetProperty("known").GetBoolean(), got.Cubes == expect.GetProperty("cubes").GetInt32(), got.Ready == expect.GetProperty("ready").GetBoolean(), name);
            cases++;
        }
        Check(PartyReadiness.Party([], now, 40) is { Characters.Length: 0, Players.Length: 0, Lowest: null, Cubes: 0, Uncounted.Length: 0 }, "an empty room");
        // A room snapshot lists each member's characters shared in the room, or the member alone.
        var snapshot = JsonSerializer.Deserialize<RoomSnapshot>("""{"room":{"id":"r","name":"Evening","cost":40,"role":"owner","sharing":true},"serverNow":"2026-10-15T12:00:00.000Z","members":[{"id":"m1","user":"u","role":"owner","displayName":"You","sharing":true,"characters":[{"id":"c1","user":"u","characterName":"Ayla","server":"S","region":"GLOBAL_EU","value":90,"confirmed":true,"valid":true,"source":"packet","lastReadingAt":"2026-10-15 11:00:00.000Z","lastSeenAt":"2026-10-15 11:59:58.000Z","shared":true},{"id":"c2","user":"u","characterName":"Hidden","server":"S","region":"GLOBAL_EU","value":500,"confirmed":true,"valid":true,"lastReadingAt":"2026-10-15 11:00:00.000Z","shared":false}]},{"id":"m2","user":"l","role":"viewer","displayName":"Watcher","characters":[]}]}""", Web)!;
        var entries = PartyReadiness.Entries(snapshot);
        Check(entries is [{ Id: "c1", User: "u", DisplayName: "You", Sharing: true }, { Id: "", User: "l", Role: "viewer", CharacterName: "" }], "a snapshot's party: shared characters, else the member");
        Check(PartyReadiness.Party(entries, now, 40) is { Cubes: 2, Lowest.Id: "c1", Uncounted.Length: 0 }, "viewers are never missing from the party");
        // The room's party line.
        Check(RunChip.PartyLine(PartyReadiness.Party(entries, now, 40), "u") == "Party · 2 cubes · lowest you", "your own character can be the lowest");
        Check(RunChip.PartyLine(PartyReadiness.Party(entries, now.AddMinutes(5), 40), "u") == "Party · nobody live", "nobody live");
        var mates = PartyReadiness.Party([entries[0] with { User = "k", DisplayName = "Kaelen", Value = 45 }, new PartyEntry("", "n", "reporter", "Nyx")], now, 40);
        Check(RunChip.PartyLine(mates, "u") == "Party · 1 cube · lowest Kaelen · 1 not live", "the lowest player by name, and who is not live");
        // The next run: one you go to first, then the soonest; a countdown, then "starting now".
        RoomSnapshot WithRuns(params PlannedRun[] runs) => snapshot with { Runs = runs };
        var mine = new PlannedRun("r1", "Fire Temple", "2026-10-15 13:30:00.000Z", "", "u", ["u", "l"]);
        var other = new PlannedRun("r2", "Ice Cave", "2026-10-15 12:30:00.000Z", "", "l", ["l"]);
        var next = RunChip.Pick([WithRuns(other, mine)], "u", now)!;
        Check(next is { Going: true, Attendees: 2, Run.Id: "r1" }, RunChip.Line(next, now) == "Fire Temple · in 1h 30m · Evening", "a run you go to comes first, with a countdown");
        var crowded = mine with { Attendees = ["u", "l", "k"], Waiting = ["k"] };
        Check(RunChip.Pick([WithRuns(crowded)], "u", now) is { Going: true, Attendees: 2 }, RunChip.Pick([WithRuns(crowded with { Waiting = null })], "u", now) is { Attendees: 3 }, "players waiting for a place are not counted as going");
        Check(RunChip.Pick([WithRuns(other)], "u", now) is { Going: false, Run.Id: "r2" }, RunChip.Pick([WithRuns(other)], "", now) is null, "else the soonest run of your rooms");
        Check(RunChip.Line(next, now.AddMinutes(89.5)) == "Fire Temple · starting now · Evening", RunChip.Pick([WithRuns(mine)], "u", now.AddMinutes(106)) is null, "starting now, gone 15 minutes after the start");
        Check(RunChip.Pick([WithRuns(mine with { StartsAt = "2026-10-16 13:00:00.000Z" })], "u", now) is null, "only the next 24 hours");
        // Waiting for a place on a full run is neither going nor not signed up (#119): you stay in attendees, and runs with a place for you come first.
        var reserve = mine with { Id = "r3", StartsAt = "2026-10-15 12:40:00.000Z", Attendees = ["l", "k", "u"], Waiting = ["u"] };
        var waits = RunChip.Pick([WithRuns(other, reserve)], "u", now)!;
        Check(waits is { Going: false, Waiting: true, Joined: true, Attendees: 2, Run.Id: "r3" }, "the first reserve waits, is not counted as going, and the run still comes before ones you have not joined");
        Check(RunChip.Pick([WithRuns(reserve, mine)], "u", now) is { Going: true, Waiting: false, Run.Id: "r1" }, "a later run you have a place on comes before one you wait for");
        Check(RunChip.Pick([WithRuns(reserve with { Waiting = [] })], "u", now) is { Going: true, Waiting: false, Attendees: 3 }, RunChip.Pick([WithRuns(reserve with { Attendees = ["l", "k"], Waiting = [] })], "u", now) is { Joined: false }, "with a place you go; after leaving you are off the run");
        Check(RunChip.Pick([WithRuns(reserve with { Waiting = null })], "u", now) is { Going: true, Waiting: false }, "a server from before the waitlist only knows who joined");
        Check(DiscordPresence.Activity("Ayla", 90, 40, null, waits, now, null).State == "2 cubes" && DiscordPresence.Activity("Ayla", 90, 40, null, waits with { Going = true, Waiting = false }, now, null).State.StartsWith("Fire Temple · in ", StringComparison.Ordinal), "Discord never says you go to a run you only wait for");
        // A place that opens is told once, from the snapshots around a refresh.
        RoomSnapshot full = WithRuns(reserve), open = WithRuns(reserve with { Attendees = ["l", "u"], Waiting = [] });
        Check(Reminders.Promoted([full], [open], "u", now) is [{ Run.Id: "r3", Room.Name: "Evening" }], Reminders.Promoted([open], [open], "u", now).Length == 0, Reminders.Promoted([full], [full], "u", now).Length == 0, "a place that opens is told, and not again with the next refresh");
        Check(Reminders.Promoted([full], [WithRuns(reserve with { Attendees = ["l", "k"], Waiting = [] })], "u", now).Length == 0, Reminders.Promoted([full], [WithRuns(reserve with { Waiting = null })], "u", now).Length == 0, Reminders.Promoted([full], [WithRuns()], "u", now).Length == 0
            && Reminders.Promoted([full], [], "u", now).Length == 0, "leaving, a snapshot that no longer says who waits, a run gone and a room gone tell nothing");
        Check(Reminders.Promoted([], [open], "u", now).Length == 0, Reminders.Promoted([full], [open], "", now).Length == 0, Reminders.Promoted([full], [open], "k", now).Length == 0, Reminders.Promoted([full], [open], "u", now.AddMinutes(41)).Length == 0, "nor do a first look, no account, somebody else's place and a run that started");
        Check(Reminders.Due([full], "u", now.AddMinutes(30), new HashSet<string>()) is [{ Waiting: true }], Reminders.Due([open], "u", now.AddMinutes(30), new HashSet<string>()) is [{ Waiting: false }], "a reminder knows whether you have a place");
        // A run you had joined that was cancelled or moved says so.
        Check(RunChip.Change(next, [WithRuns()], now)!.StartsWith("Fire Temple at ", StringComparison.Ordinal), RunChip.Change(next, [WithRuns()], now)!.EndsWith(" was cancelled", StringComparison.Ordinal), "a cancelled run");
        Check(RunChip.Change(next, [WithRuns(mine with { StartsAt = "2026-10-15 14:00:00.000Z" })], now)!.StartsWith("Fire Temple moved to ", StringComparison.Ordinal), "a moved run");
        Check(RunChip.Change(next, [WithRuns(mine)], now) is null, RunChip.Change(next with { Going = false }, [WithRuns()], now) is null, "nothing for an unchanged run or one you were not going to");
        // The server deletes a run marked done, which it takes only after the start, like a cancelled one: missing says
        // cancelled only before the start, and only while the room is there and plans runs (#122).
        Check(RunChip.Change(next, [WithRuns()], now.AddMinutes(89))?.EndsWith(" was cancelled", StringComparison.Ordinal) == true, RunChip.Change(next, [WithRuns()], now.AddMinutes(95)) is null, RunChip.Change(next, [WithRuns()], now.AddMinutes(90)) is null, "a run gone from its start on may have been done: nothing");
        Check(RunChip.Change(next, [], now) is null, RunChip.Change(next, [WithRuns() with { Room = snapshot.Room with { Id = "elsewhere" } }], now) is null, RunChip.Change(next, [snapshot with { Runs = null }], now) is null, "a room you no longer see, or whose runs did not come, cancels nothing");
        Check(RunChip.Change(next, [WithRuns() with { Room = snapshot.Room with { Features = new(Runs: false) } }], now) is null, RunChip.Change(next, [WithRuns() with { Room = snapshot.Room with { Features = new() } }], now) is not null, "a room whose owner turned planned runs off cancels nothing either");
        Check(RunChip.Change(waits, [WithRuns()], now)?.EndsWith(" was cancelled", StringComparison.Ordinal) == true, "a cancelled run you waited for says so too");
        Check(RunChip.Change(next, [WithRuns(mine with { StartsAt = "2026-10-15 14:00:00.000Z" })], now.AddMinutes(95))!.StartsWith("Fire Temple moved to ", StringComparison.Ordinal), "a run moved after its start still says so");
        Room Listed(string features) => JsonSerializer.Deserialize<Room>($$"""{"id":"r","name":"Evening","cost":40,"role":"owner","sharing":true{{features}}}""", Web)!;
        Check(Listed(""","features":{"board":true,"runs":false,"wishlist":true,"week":true}""").Features is { Runs: false }, Listed(""","features":{"board":false}""").Features is { Runs: true }, Listed("").Features is null, "a room's features as the server sends them, and a server without them");
        try
        {
            Localizer.Use("cs");
            Check(RunChip.Line(next, now) == "Fire Temple · za 1 h 30 min · Evening", RunChip.PartyLine(mates, "u") == "Parta · 1 kostka · nejnižší Kaelen · 1 není živě", "the run and party lines in Czech");
            string Away(int n) => RunChip.PartyLine(mates with { Uncounted = Enumerable.Range(0, n).Select(i => "p" + i).ToArray() }, "u").Split(" · ")[^1];
            Check(new[] { 1, 2, 4, 5, 12, 22 }.Select(Away).SequenceEqual(["1 není živě", "2 nejsou živě", "4 nejsou živě", "5 není živě", "12 není živě", "22 není živě"]), "how many are not live in Czech: " + Away(4));
        }
        finally { Localizer.Use("en"); }
        // Class and level as the dashboard keeps them from PLAYNC (#25); older backends send neither.
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        const string bare = """{"id":"c","user":"u","characterName":"Lumina","server":"Lumiel","region":"GLOBAL_EU","lastReadingAt":"","value":905,"confirmed":true,"valid":true""";
        Check(JsonSerializer.Deserialize<Character>(bare + ""","level":45,"className":"Chanter","classId":36,"officialId":"x"}""", web) is { Level: 45, ClassLine: "Chanter · Lv 45" }, "a character carries its class and level");
        Check(JsonSerializer.Deserialize<Character>(bare + ""","level":12,"className":""}""", web)!.ClassLine == "Lv 12", "a class not named yet shows the level alone");
        Check(JsonSerializer.Deserialize<Character>(bare + "}", web)!.ClassLine == "", "an older backend sends neither");
        Console.WriteLine($"Party readiness, {cases} shared cases with the dashboard, room snapshots, the party line and the next run passed.");
    }
    static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (Directory.Exists(Path.Combine(directory.FullName, "src", "Odyle.Reader"))) return directory.FullName;
        throw new Exception("Party check: the repository root was not found.");
    }
}
