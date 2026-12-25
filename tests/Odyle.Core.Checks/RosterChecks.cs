using Odyle.Core;

// The lists of characters on the card (#131): your own (Roster.cs), the other members' per room (PartyCard.cs), and the
// short times they say (Times.cs).
static class RosterChecks
{
    static readonly DateTimeOffset now = DateTimeOffset.Parse("2026-10-15T12:00:00Z");
    static string Ago(double seconds) => now.AddSeconds(-seconds).ToString("yyyy-MM-dd HH:mm:ss.fffZ");
    static Character C(string id, string user, string name, int value, double seen = 5, double read = 600, OdyleParts? parts = null, GameGroup? group = null) =>
        new(id, user, name, "Lumiel", "GLOBAL_EU", value, true, true, Ago(read), Ago(seen), "packet", parts, NaturalMax: 700, Shared: true, AnsweredCap: 840, GameGroup: group);
    static CardFacts Facts(params Character[] mine) => new(now) { Connected = true, AccountId = "u", Characters = mine };
    public static void Run()
    {
        Short(); Own(); Party(); Words();
        Console.WriteLine("Your characters, the party's rows, a disconnect and another account, and short times passed.");
    }
    static void Short()
    {
        string Age(double seconds) => Times.Age(now.AddSeconds(-seconds), now);
        Check(Age(-5) == "0s ago" && Age(59.9) == "59s ago" && Age(60) == "1m ago", Age(3599) == "59m ago" && Age(3600) == "1h ago", Age(86399) == "23h ago" && Age(86400) == "1d ago", "how long ago, never less than nothing");
        Check(Times.Countdown(TimeSpan.FromSeconds(245.9)) == "4:05" && Times.Countdown(TimeSpan.FromSeconds(3600)) == "1:00:00" && Times.Countdown(TimeSpan.FromHours(26)) == "26:00:00", Times.Hours(TimeSpan.FromMinutes(72)) == "1:12" && Times.Hours(TimeSpan.FromMinutes(4)) == "0:04", Times.Countdown(TimeSpan.FromSeconds(-1)) == "0:00" && Times.Hours(TimeSpan.FromSeconds(-1)) == "0:00", "countdowns to the second and the minute");
    }
    static void Own()
    {
        var hero = C("c1", "u", "Hero", 390); var alt = C("c2", "u", "Altie", 1090); var early = C("c3", "u", "Early", 390, read: 7200); var never = C("c4", "u", "Never", 390) with { LastReadingAt = "" }; var nameless = C("c5", "u", "", 5000);
        Check(Roster.Listed([hero, alt, early, never, nameless]).Select(c => c.CharacterName).SequenceEqual(["Altie", "Never", "Early", "Hero"]), "the fullest first, equal ones the longest unread first, nameless ones never");
        Check(Roster.Listed(Enumerable.Range(0, 30).Select(i => C("x" + i, "u", "X" + i, i))) is { Length: Roster.Limit } many && many[0].CharacterName == "X29", "sorted before the limit is applied");
        Check(Roster.Detail(hero, Facts() with { PerCube = 80 }) == "390 Odyle · 4 cubes · 10m ago", Roster.Detail(never, Facts()) == "390 Odyle · 9 cubes", "a row's Odyle, cubes at the card's cost and age");
        // Closed until asked for, by itself while the game switches characters, and never for a single one.
        Check(Roster.Show(Facts(hero, alt), false, false) is { Any: true, Open: false, Toggle: "Your characters (2) ▾", Rows.Length: 0 }, Roster.Show(Facts(hero, alt), true, false) is { Open: true, Toggle: "Your characters (2) ▴", Title: "Your characters (2)", Rows: [{ Name: "Altie" }, { Name: "Hero" }] },
            Roster.Show(Facts(hero, alt), false, true).Open, Roster.Show(Facts(hero, nameless), true, true) is { Any: false, Open: false, Rows.Length: 0 }, "when the list shows and when it is open");
        // Offline keeps the list of a pairing that is tried again; without a pairing there is none.
        Check(Roster.Show(Facts(hero, alt) with { Connected = false, Offline = true }, true, false).Rows.Length == 2, Roster.Show(Facts(hero, alt) with { Connected = false }, true, true) is { Any: false, Open: false }, "offline, and unpaired");
        // The natural pool near its cap: 840 by the membership answer, 15 at each tick (13:00, 16:00, …).
        string Level(int natural, double read = 60) { var row = Roster.Show(Facts(hero, C("n", "u", "Near", 9000, read: read, parts: new(natural, 0))), true, false).Rows[0]; return row.Level + "|" + row.Hint; }
        Check(Level(500) == "None|" && Level(700) == "Soon|Near · natural pool full within two days", Level(825) == "Full|Near · natural pool full, or full within the hour" && Level(810) == "Soon|Near · natural pool full within two days", Level(810, read: 3 * 3600) == "Full|Near · natural pool full, or full within the hour", "a pool near its cap, also one that filled since it was read: " + Level(810, read: 3 * 3600));
    }
    static RoomSnapshot Room(string name, int cost, params RoomMember[] members) => new(new Room(name, name, cost, "reporter", true), members, Ago(0));
    static RoomMember Member(string user, string name, params Character[] characters) => new("m" + user, user, "reporter", name, characters, true);
    static readonly HashSet<string> none = [];
    static void Party()
    {
        GameGroup ours = new("p1", "f1"); var place = new Place(1110, 1, 2, 3, null, "load", Ago(250));
        var rooms = new[] { Room("Evening", 40, Member("u", "You", C("c1", "u", "Hero", 390, group: ours)), Member("l", "Lu", C("l1", "l", "Lumina", 180, group: ours, parts: new(420, 0)) with { Level = 45, ClassName = "Chanter" }), Member("r", "Rin", C("r1", "r", "Rin", 900, group: new("p2", "f1")) with { Location = place }),
            Member("k", "Kaelen", C("k1", "k", "KaelAlt", 235, seen: 60), C("k2", "k", "Asleep", 500, seen: 100), C("k3", "k", "Hidden", 999) with { Shared = false })), Room("Quiet", 0, Member("u", "You")) };
        var shown = PartyCard.Rooms(Facts() with { Snapshots = rooms, Maps = [new(1110, "Altgard")], PerCube = 30 }, none);
        Check(shown is [{ Name: "Evening", Summary: "Party · 4 cubes · lowest Lu · 1 not live", Ready: true }], "a room with characters and its party line, yours included: " + shown[0].Summary);
        Check(shown[0].Mates.Select(m => m.Row.Name).SequenceEqual(["Lumina", "Rin", "KaelAlt"]), shown[0].Mates[0].Band is { YourParty: true, YourForce: true } && shown[0].Mates[1].Band is { YourParty: false, YourForce: true } && !shown[0].Mates[2].Band.Any, "your party's players, your force's, then the rest; never yours, offline or unshared ones");
        var (lumina, rin, kael) = (shown[0].Mates[0].Row, shown[0].Mates[1].Row, shown[0].Mates[2].Row);
        Check(lumina is { Key: "l1", Live: true, Detail: "Chanter · Lv 45 · Lu · Lumiel", Place: "", Value: "180", Cubes: "4 cubes", ToNext: "20/40 to the next cube", Tag: "party", Progress: 50, Hint: "Chanter · Lv 45 · Lu · live from the game\nIn your party in game\nIn your force in game" }, "a live one of your party: " + lumina);
        Check(rin is { Detail: "", Place: "Altgard · 4m ago", Tag: "", Hint: "Rin · live from the game\nIn your force in game" }, "a place takes the server's, and your force's others go untagged: " + rin);
        Check(kael is { Live: false, Detail: "stale · seen 1m ago · Kaelen · Lumiel", Tag: "1m ago", Cubes: "5 cubes", Hint: "Kaelen · last value; their reader stopped reporting" }, "a stale one says since when: " + kael);
        // A row opened by a click stays open by its character's key; one without an id goes by its player and name.
        Check(lumina is { Open: false, Toggle: "Lumina · show the details" }, PartyCard.Rooms(Facts() with { Snapshots = rooms }, new HashSet<string>(["l1"]))[0].Mates.Select(m => m.Row.Open).SequenceEqual([true, false, false]), PartyCard.Rooms(Facts() with { Snapshots = rooms }, new HashSet<string>(["l1"]))[0].Mates[0].Row.Toggle == "Lumina · hide the details",
            PartyCard.Rooms(Facts() with { Snapshots = [Room("r", 40, Member("l", "Lu", C("", "l", "Lumina", 1)))] }, new HashSet<string>(["l|Lumina"]))[0].Mates[0].Row.Open, "opened rows");
        // A room without a cost of its own takes the server's.
        Check(PartyCard.Rooms(Facts() with { Snapshots = [Room("r", 0, Member("l", "Lu", C("l1", "l", "Lumina", 95)))], PerCube = 30 }, none)[0].Mates[0].Row is { Cubes: "3 cubes", ToNext: "5/30 to the next cube" }, "the server's cost");
        // Presence passes with the time alone, by the server's clock; ages go by this PC's.
        string Later(CardFacts card) => string.Join(" ", PartyCard.Rooms(card with { Snapshots = rooms }, none)[0].Mates.Select(m => m.Row.Name + (m.Row.Live ? "" : "~")));
        Check(Later(Facts() with { Now = now.AddSeconds(39.9) }) == "Lumina Rin", Later(Facts() with { Now = now.AddSeconds(40) }) == "Rin~ Lumina~", Later(Facts() with { Now = now.AddSeconds(85) }) == "", Later(Facts() with { Now = now.AddHours(-1), ServerOffset = TimeSpan.FromHours(1) }) == "Lumina Rin KaelAlt~", "live, stale after 45 seconds, gone after 90: " + Later(Facts() with { Now = now.AddSeconds(40) }));
        // Another account in the same room: the first one's character is now somebody else's, and its own is not listed.
        Check(PartyCard.Rooms(Facts() with { Snapshots = rooms, AccountId = "l" }, none)[0].Mates.Select(m => m.Row.Name).SequenceEqual(["Hero", "Rin", "KaelAlt"]), PartyCard.Rooms(Facts() with { Snapshots = rooms, AccountId = "l" }, none)[0].Summary == "Party · 4 cubes · lowest you · 1 not live", "the party as another account sees it");
        Check(PartyCard.Rooms(Facts(), none).Length == 0, "no rooms after a disconnect");
    }
    static void Words()
    {
        var hero = C("c1", "u", "Hero", 390); var alt = C("c2", "u", "Altie", 1090, parts: new(840, 250));
        try
        {
            Localizer.Use("cs");
            Check(Roster.Show(Facts(hero, alt), true, false) is { Toggle: "Tvoje postavy (2) ▴", Rows: [{ Detail: var detail }, _] } && detail.EndsWith(" Odyle · 27 kostek · před 10 min", StringComparison.Ordinal), "your characters in Czech: " + Roster.Show(Facts(hero, alt), true, false));
            var kael = PartyCard.Rooms(Facts() with { Snapshots = [Room("r", 40, Member("k", "Kaelen", C("k1", "k", "Kael", 45, seen: 60)))] }, none)[0].Mates[0].Row;
            Check(kael is { Cubes: "1 kostka" } && !kael.Detail.Contains("stale") && !kael.Hint.Contains("last value"), "a party row in Czech: " + kael);
        }
        finally { Localizer.Use("en"); }
    }
}
