using System.Text.Json;
using Odyle.Core;

// What a run costs, the Odyle clock, your cubes for a run and who has a place on it, against the cases shared
// with the dashboard and its server: run-vectors.json is a copy of the dashboard's tests/run-vectors.json (#129).
// Change them there first and copy the file here (docs/api.md); the dashboard's integration suite checks that
// the copies match. The file's "clients" says which client runs what: the app has no planner, so its
// "forecasts" stay with the dashboard, and the words the card says are checked in RunCostChecks and ClockChecks.
static class SharedCaseChecks
{
    static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    static readonly List<string> failed = [];
    static int ran, skipped;

    public static void Run()
    {
        failed.Clear(); ran = skipped = 0;
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), "tests", "Odyle.Core.Checks", "run-vectors.json")));
        Each(file, "costs", Cost); Each(file, "clock", Clock); Each(file, "runs", PlannedRun); Each(file, "promotions", Promotion);
        // Every case ran: the names of all that failed, each with what differs.
        if (failed.Count > 0) throw new CheckFailed("run-vectors.json", 0, $"{failed.Count} shared cases failed\n  " + string.Join("\n  ", failed), "");
        Console.WriteLine($"{ran} shared cases with the dashboard for run costs, the Odyle clock, run readiness and the waitlist passed, {skipped} skipped with a reason.");
    }

    static void Each(JsonDocument file, string section, Action<JsonElement, Action<string, object?, object?>> check)
    {
        var cases = file.RootElement.GetProperty(section).EnumerateArray().ToArray();
        Check(cases.Length > 0, "shared cases of " + section);
        foreach (var one in cases)
        {
            if (one.TryGetProperty("skip", out var skip) && skip.TryGetProperty("windows", out _)) { skipped++; continue; }
            var name = $"{section}: {one.GetProperty("name").GetString()}: ";
            var wrong = new List<string>();
            try { check(one, (what, want, got) => { if (!Equals(want, got)) wrong.Add($"{what} is {got ?? "nothing"}, not {want ?? "nothing"}"); }); }
            catch (Exception error) { wrong.Add(error.ToString()); }
            if (wrong.Count > 0) failed.Add(name + string.Join("; ", wrong));
            ran++;
        }
    }

    static void Cost(JsonElement c, Action<string, object?, object?> same)
    {
        var dungeon = Text(c, "dungeon")!; var expect = c.GetProperty("expect");
        var snapshot = new RoomSnapshot(c.GetProperty("room").Deserialize<Room>(Web)!, [], "", null, c.GetProperty("catalog").Deserialize<CatalogDungeon[]>(Web));
        var cubes = RunReadiness.Of(snapshot, new PlannedRun("run1", dungeon, ""), "anna", [], DateTimeOffset.UnixEpoch, null, Number(c, "odylePerCube"));
        same("the cost", Number(expect, "cost"), cubes.Cost);
        same("unconfirmed", Flag(expect, "unconfirmed"), cubes.Unconfirmed);
    }

    static void Clock(JsonElement c, Action<string, object?, object?> same)
    {
        var now = Time(c, "now"); var rules = c.GetProperty("clock").Deserialize<ClockRules>(Web)!; var character = c.GetProperty("character").Deserialize<Character>(Web)!;
        var expect = c.GetProperty("expect"); var known = expect.ValueKind != JsonValueKind.Null;
        // Nobody reads the character right now, so its value is the estimate, or the saved one without.
        same("the value now", known ? Number(expect.GetProperty("estimated"), "total") : character.Value, RunReadiness.ValueAt(character, now, now, rules));
        // Without the two numbers or a reading the card never asks the clock.
        var state = character.Parts is { } parts && Readiness.Parse(character.LastReadingAt) is { } read ? OdyleClock.Of(parts.Base, parts.Bonus, read, now, rules, character.RegenTick, character.NaturalMax, character.AnsweredCap) : null;
        same("an estimate", known, state is not null);
        if (!known || state is null) return;
        var estimated = expect.GetProperty("estimated");
        same("the cap", Number(expect, "cap"), state.Cap); same("settled", Flag(expect, "settled"), state.Settled); same("the tick", Number(expect, "tick"), state.Tick);
        same("the natural pool", Number(estimated, "base"), state.Base); same("the total", Number(estimated, "total"), state.Total);
        same("projected", Flag(estimated, "projected"), state.Projected); same("full", Flag(estimated, "full"), state.Full);
        same("the next tick", Time(estimated, "next"), state.Next);
        same("when it is full", string.Join(", ", estimated.GetProperty("fills").EnumerateArray().Select(f => $"{Number(f, "cap")} at {Time(f, "at"):u}")), string.Join(", ", state.Fills.Select(f => $"{f.Cap} at {f.At:u}")));
        same("the colour", Text(estimated, "level"), OdyleClock.Level(state, now) switch { CapLevel.Full => "full", CapLevel.Soon => "soon", _ => "" });
    }

    // The run's party as the opened run shows it, and the account's own cubes, as the card's line counts them: each player of
    // the party takes their turn as the account, and both must say the same.
    static void PlannedRun(JsonElement c, Action<string, object?, object?> same)
    {
        var now = Time(c, "now"); var rules = c.GetProperty("clock").Deserialize<ClockRules>(Web)!; var expect = c.GetProperty("expect"); var account = Text(c, "account")!;
        var snapshot = c.GetProperty("snapshot").Deserialize<RoomSnapshot>(Web)!;
        // The server works out who waits and sends it with the run.
        var run = snapshot.Runs![0] with { Waiting = Names(expect, "waiting") }; snapshot = snapshot with { Runs = [run] };
        same("the party", string.Join(",", Names(expect, "party")), string.Join(",", run.Attendees!.Where(run.Goes)));
        var next = RunChip.Pick([snapshot], account, now);
        same("the account's place", Text(expect, "account"), next is { Going: true } ? "going" : next is { Waiting: true } ? "waiting" : null);
        same("how many go", Number(expect, "of"), next?.Attendees);
        var party = RunReadiness.Party(snapshot, run, [], now, rules, Number(c, "odylePerCube")); var rows = expect.GetProperty("rows").EnumerateArray().ToArray();
        same("the cost", Number(expect, "cost"), party.Cost); same("how many can claim a cube", Number(expect, "claim"), party.Ready);
        same("who waits", string.Join(",", Names(expect, "waiting")), string.Join(",", party.Waiting.Select(w => w.User)));
        same("the players", string.Join(",", rows.Select(row => Text(row, "user"))), string.Join(",", party.Rows.Select(r => r.User)));
        foreach (var (row, player) in rows.Zip(party.Rows))
        {
            var user = Text(row, "user")!; var observed = row.GetProperty("observed"); var estimated = row.GetProperty("estimated"); var character = player.Character;
            same($"{user}'s character", Text(row, "character"), character?.Id);
            same($"{user}'s pick", Flag(row, "picked"), player.Picked);
            same($"{user}'s state", Text(row, "state"), player.State.ToString().ToLowerInvariant());
            same($"{user}'s observed value", Whole(observed, "value"), character?.Value);
            same($"{user}'s estimated value", Whole(estimated, "value"), character is null ? null : player.AtStart);
            same($"{user} can claim a cube", Flag(estimated, "claims"), player.Claims);
            var cubes = RunReadiness.Of(snapshot, run, user, [], now, rules, Number(c, "odylePerCube"));
            same($"{user}'s own cost", Number(expect, "cost"), cubes.Cost);
            same($"{user}'s own character", player.Known ? character?.Id : null, cubes.Character?.Id);
            same($"{user}'s observed cubes", Number(observed, "cubes"), cubes.Now);
            same($"{user}'s estimated cubes", Number(estimated, "cubes"), cubes.AtStart);
        }
    }

    // Two looks at the room around a change: who had to wait and has a place now is told, nobody else.
    static void Promotion(JsonElement c, Action<string, object?, object?> same)
    {
        var now = Time(c, "now"); var promoted = Names(c, "promoted");
        RoomSnapshot Look(JsonElement places) => new(new Room("r1", "Evening", 40, "reporter", true), [], "",
            [new PlannedRun("run1", Text(places, "dungeon")!, Text(c, "startsAt")!, Attendees: Names(places, "attendees"), Waiting: Names(places.GetProperty("expect"), "waiting"))]);
        JsonElement was = c.GetProperty("before"), becomes = c.GetProperty("after"); RoomSnapshot before = Look(was), after = Look(becomes);
        foreach (var (places, look) in new[] { (was, before), (becomes, after) })
            same("the party", string.Join(",", Names(places.GetProperty("expect"), "party")), string.Join(",", look.Runs![0].Attendees!.Where(look.Runs[0].Goes)));
        foreach (var user in Names(was, "attendees").Union(Names(becomes, "attendees")))
            same($"a place opened for {user}", promoted.Contains(user), Reminders.Promoted([before], [after], user, now) is [{ Run.Id: "run1" }]);
    }

    static string? Text(JsonElement c, string name) => c.GetProperty(name).GetString();
    static int Number(JsonElement c, string name) => c.GetProperty(name).GetInt32();
    static int? Whole(JsonElement c, string name) => c.GetProperty(name).Deserialize<int?>();
    static bool Flag(JsonElement c, string name) => c.GetProperty(name).GetBoolean();
    static DateTimeOffset Time(JsonElement c, string name) => Readiness.Parse(Text(c, name))!.Value;
    static string[] Names(JsonElement c, string name) => c.GetProperty(name).Deserialize<string[]>()!;
    static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (Directory.Exists(Path.Combine(directory.FullName, "src", "Odyle.Reader"))) return directory.FullName;
        throw new Exception("Shared cases: the repository root was not found.");
    }
}
