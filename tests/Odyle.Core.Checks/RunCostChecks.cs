using System.Text.Json;
using Odyle.Core;

// Your cubes for a planned run at its dungeon's own cost (RunReadiness.cs, #124): the dashboard's rules
// (src/runready.js, src/catalog.js), with the cases of its tests/unit/runready.test.mjs.
static class RunCostChecks
{
    static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    static readonly DateTimeOffset now = DateTimeOffset.Parse("2026-10-15T12:00:00Z");
    static string Ago(int seconds) => now.AddSeconds(-seconds).ToString("yyyy-MM-dd HH:mm:ss.fffZ");
    static Character C(string id, int value, int seen = 5, int read = 60, OdyleParts? parts = null, bool? shared = true) =>
        new(id, "", id, "Lumiel", "GLOBAL_EU", value, true, true, Ago(read), Ago(seen), "packet", parts, Shared: shared);
    static RoomSnapshot Room(string id, CatalogDungeon[]? catalog, PlannedRun[] runs, params (string User, Character[] Characters)[] members) =>
        new(new Room(id, "Room " + id, 40, "reporter", true), members.Select(m => new RoomMember("m" + m.User, m.User, "reporter", m.User, m.Characters)).ToArray(), Ago(0), runs, catalog);
    public static void Run()
    {
        Costs(); Brought(); Example(); Words();
    }
    // The snapshot as the server sends it, and what a run costs with and without its dungeon in the catalog.
    static void Costs()
    {
        var sent = JsonSerializer.Deserialize<RoomSnapshot>("""{"room":{"id":"r","name":"Evening","cost":40,"role":"owner","sharing":true},"serverNow":"2026-10-15T12:00:00.000Z","members":[],"runs":[{"id":"r1","dungeon":"Fire Temple","startsAt":"2026-10-15 14:30:00.000Z","attendees":["u"],"picks":{"u":"c2"},"cant":[],"waiting":[]}],"catalog":[{"name":"Fire Temple","cost":80,"partySize":5,"category":"Dungeons","unconfirmed":true,"modes":[{"name":"Hard","combatPower":2000}]},{"name":"Ice Cave","cost":0,"partySize":0,"category":"","unconfirmed":true}]}""", Web)!;
        Check(sent.Catalog is [{ Name: "Fire Temple", Cost: 80, Unconfirmed: true }, { Name: "Ice Cave", Cost: 0 }], sent.Runs is [{ Picks: { Count: 1 } picks }] && picks["u"] == "c2", "the catalog and a run's picks as the server sends them");
        Check(RunReadiness.Cost(sent, "Fire Temple", 40) == 80, RunReadiness.Cost(sent, "  fire   TEMPLE ", 40) == 80, "a listed dungeon's own cost, matched as the server matches names");
        Check(RunReadiness.Cost(sent, "Ice Cave", 40) == 40, RunReadiness.Cost(sent, "Nowhere", 40) == 40, "one without a cost of its own, or not listed, costs what the server says");
        Check(RunReadiness.Cost(sent with { Catalog = null }, "Fire Temple", 40) == 40, RunReadiness.Cost(sent with { Catalog = [null!, new(), new("Fire Temple", -5)] }, "Fire Temple", 40) == 40, "no catalog, and entries without a name or with a cost below zero");
        var bare = sent with { Catalog = [], Room = sent.Room with { Cost = 0 } };
        Check(RunReadiness.Cost(bare, "Fire Temple", 50) == 50, RunReadiness.Cost(bare, "Fire Temple", 0) == 1, "a room without a cost falls back to the server's, never to zero");
    }
    // The dashboard's cases: which character counts, and its cubes now and at the start.
    static void Brought()
    {
        Character[] anna = [C("main", 300), C("alt", 90)]; Character[] kaelen = [C("kael", 35, 3600, 3600, new(35, 0))]; Character[] nyx = [C("nyx", 50, 7200)];
        Check(RunReadiness.BroughtBy(anna, null, now) is { Character.Id: "main", Picked: false }, RunReadiness.BroughtBy(anna, "alt", now) is { Character.Id: "alt", Picked: true }, RunReadiness.BroughtBy(anna, "gone", now) is { Character.Id: "main", Picked: false }, "the pick, else the best live one");
        Check(RunReadiness.BroughtBy([C("off", 500, 3600), C("on", 80)], "", now).Character?.Id == "on", RunReadiness.BroughtBy(kaelen, null, now).Character?.Id == "kael", RunReadiness.BroughtBy([], "main", now) is (null, false), "a live one before a fuller saved one, a saved one when nothing is live, nobody without any");
        var run = new PlannedRun("r1", "Fire Temple", "2026-10-15 14:30:00.000Z", "", "", ["anna", "kaelen", "nyx"], Picks: new() { ["anna"] = "alt" });
        RunCubes Of(string user, int cost, PlannedRun? other = null) => RunReadiness.Of(Room("r", [new("Fire Temple", cost)], [run], ("anna", anna), ("kaelen", kaelen), ("nyx", nyx)), other ?? run, user, [], now, ClockRules.Default, 40);
        Check(Of("anna", 40) is { Character.Id: "alt", Picked: true, Now: 2, AtStart: 2 }, Of("kaelen", 40) is { Character.Id: "kael", Picked: false, Now: 0, AtStart: 1 }, Of("nyx", 40) is { Character.Id: "nyx", Now: 1, AtStart: 1 }, "cubes at the run's cost, now and at the start: the 13:00 tick brings Kaelen's");
        Check(Of("anna", 80).AtStart == 1, Of("kaelen", 80).AtStart == 0, Of("nyx", 80).AtStart == 0, "at 80 only one of them has a cube");
        var soon = run with { StartsAt = "2026-10-15 12:30:00.000Z" }; var begun = run with { StartsAt = "2026-10-15 11:55:00.000Z" };
        Check(Of("kaelen", 40, soon).AtStart == 0, Of("anna", 40, begun).AtStart == 2, Of("kaelen", 40, begun).AtStart == 0, "before the tick, and once the run has begun, what is there now");
        Check(RunReadiness.ValueAt(kaelen[0], now.AddHours(2), now, ClockRules.Default with { Paused = true }) == 35, RunReadiness.ValueAt(nyx[0], now.AddDays(1), now, null) == 50, "a paused clock, or a reading without the game's two numbers, projects nothing");
        Check(Of("ghost", 80) is { Cost: 80, Character: null, AtStart: 0 }, "an account the room does not list has a cost and no count");
    }
    // The issue's example, in two rooms that share the character, whichever comes first.
    static void Example()
    {
        var hero = C("hero", 160, 2, 60, new(160, 0)); var run = new PlannedRun("r1", "Fire Temple", "2026-10-15 12:45:00.000Z", "", "u", ["u"]); CatalogDungeon[] catalog = [new("Fire Temple", 80)];
        var plans = Room("a", catalog, [run], ("u", [hero])); var other = Room("b", catalog, [], ("u", [hero]));
        foreach (var rooms in new[] { new[] { plans, other }, [other, plans] })
        {
            var next = RunChip.Pick(rooms, "u", now)!; var cubes = RunReadiness.Of(rooms.First(s => s.Room.Id == next.Room.Id), next.Run, "u", [hero], now, null, 40);
            Check(next.Room.Id == "a" && cubes is { Cost: 80, Now: 2, AtStart: 2, Character.Id: "hero" } && hero.Value / 40 == 4, "160 Odyle: four cubes at 40, two in the run at 80, in any order of the rooms");
        }
        RunCubes Mine(Character character, params Character[] held) => RunReadiness.Of(Room("a", catalog, [run], ("u", [character])), run, "u", held, now, null, 40);
        Check(Mine(hero with { Shared = false }) is { Cost: 80, Character: null }, Mine(hero with { Confirmed = false, LastReadingAt = "", Value = 0 }) is { Cost: 80, Character: null }, "a character not shared in the run's room, or never read, is not counted");
        Check(RunReadiness.Of(Room("a", catalog, [run], ("u", [hero with { Confirmed = false }])), run with { Picks = new() { ["u"] = "hero" } }, "u", [], now, null, 40).Character is null, "nor is a pick nobody read yet");
        // The snapshot comes a moment after the reading: the run counts the newer of the two, as the card does.
        Check(Mine(hero, hero with { Value = 80, Parts = new(80, 0), LastReadingAt = Ago(1), Shared = null }).AtStart == 1, Mine(hero, hero with { Value = 80, LastReadingAt = Ago(600) }).AtStart == 2, Mine(hero with { Shared = false }, hero with { LastReadingAt = Ago(1) }).Character is null, "a newer reading counts, an older one does not, and neither shares the character");
    }
    static void Words()
    {
        var hero = C("hero", 150) with { CharacterName = "Ayla" }; var run = new NextRun(new Room("r", "Evening", 40, "owner", true), new PlannedRun("r1", "Fire Temple", ""), now, true, 1);
        RunCubes two = new(80, Character: hero, Now: 2, AtStart: 2), estimated = two with { Now = 1, Picked = true, Unconfirmed = true }, none = new(80);
        Check(RunChip.CubesLine(two, "hero") == "2 cubes at 80 Odyle each", RunChip.CubesLine(two with { Now = 1, AtStart = 1 }, "hero") == "1 cube at 80 Odyle", RunChip.CubesLine(two with { Now = 0, AtStart = 0 }, "hero") == "0 cubes at 80 Odyle each", "the run's count with its cost");
        Check(RunChip.CubesLine(estimated, "hero") == "≈2 cubes at 80 Odyle each", RunChip.CubesLine(two, "other") == "2 cubes at 80 Odyle each · Ayla", RunChip.CubesLine(none, "hero") == "80 Odyle per cube", "an estimate, another character than the card's, and nobody to count");
        Check(RunChip.CubesHint(run, two) == "Fire Temple · 80 Odyle per cube\nAyla · 2 cubes now", RunChip.CubesHint(run, estimated) == "Fire Temple · 80 Odyle per cube (unconfirmed)\nAyla · 1 cube now · picked for this run\n≈2 cubes at the start by the Odyle clock, if nothing is spent", RunChip.CubesHint(run, none) == "Fire Temple · 80 Odyle per cube\nNone of your characters with a reading is shared in Evening, so your cubes are not counted.", "what the count rests on");
        try
        {
            Localizer.Use("cs");
            Check(RunChip.CubesLine(two, "hero") == "2 kostky po 80 Odyle", RunChip.CubesLine(two with { Now = 1, AtStart = 1 }, "hero") == "1 kostka za 80 Odyle", RunChip.CubesLine(two with { Now = 5, AtStart = 5 }, "hero") == "5 kostek po 80 Odyle", "in Czech");
        }
        finally { Localizer.Use("en"); }
    }
}
