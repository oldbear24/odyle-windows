using Odyle.Core;

// What the player chose for compact mode (StripOptions, #127): whose players it lists, what it leaves out, and that what is
// wrong never is. The strip without a choice is CompactCardChecks'.
static class StripChecks
{
    static readonly DateTimeOffset now = DateTimeOffset.Parse("2026-12-25T12:00:00Z");
    static string Ago(double seconds) => now.AddSeconds(-seconds).ToString("yyyy-MM-dd HH:mm:ss.fffZ");
    static readonly GameGroup ours = new("p1", "f1");
    static Character C(string id, string user, string name, int value, GameGroup? group = null, double seen = 5) => new(id, user, name, "Lumiel", "GLOBAL_EU", value, true, true, Ago(600), Ago(seen), "packet", Shared: true, GameGroup: group);
    static readonly Room evening = new("r1", "Evening", 40, "reporter", true), sunday = new("r2", "Sunday", 80, "reporter", true);
    static RoomMember M(Character c) => new("m" + c.User, c.User, "reporter", c.User, [c]);
    static Character Me(GameGroup? group) => C("c1", "u", "Hero", 130, group);
    // Lumina is in your party and in both rooms, Nyx in your force, Tor stale; Zed is only in the second room.
    static RoomSnapshot[] Rooms(GameGroup? mine) =>
    [
        new(evening, [M(Me(mine)), M(C("l1", "l", "Lumina", 180, ours)), M(C("n1", "n", "Nyx", 90, new("p2", "f1"))), M(C("t1", "t", "Tor", 60, seen: 60))], Ago(0)),
        new(sunday, [M(Me(mine)), M(C("l1", "l", "Lumina", 180, ours)), M(C("z1", "z", "Zed", 900))], Ago(0)),
    ];
    static CardFacts Facts(GameGroup? mine = null, RoomSnapshot[]? snapshots = null) => new(now) { Connected = true, AccountId = "u", Character = Me(mine), Rooms = [evening, sunday], Snapshots = snapshots ?? Rooms(mine) };
    static readonly CardShown card = new("Hero · Lumiel", 130, "Saved", false, OdyleClock.Of(100, 30, now, now, null, null, null, 840), new(evening, new PlannedRun("a", "Fire Temple", ""), now.AddMinutes(130), true, 1), new(80, Character: C("c1", "u", "Hero", 130), Now: 1, AtStart: 1));
    static readonly ConnectionFacts fine = new();
    static IEnumerable<CompactRow> Flat(IEnumerable<Nested<CompactRow>> rows) => rows.SelectMany(n => n.IsBand ? Flat(n.Children!) : [n.Item!]);
    static CompactRow[] Mates(CompactView v) => [.. Flat(v.OwnParty is null ? [] : [v.OwnParty]), .. Flat(v.InForce), .. Flat(v.Rest)];
    static string Names(CompactView v) => string.Join(" ", Mates(v).Select(m => m.Name));
    static CompactView Show(StripOptions options, CardFacts? facts = null, ConnectionFacts? connection = null) => CompactCard.Show(facts ?? Facts(ours), card, connection ?? fine, options);
    static readonly StripOptions nothing = new(Cubes: false, Tick: false, Run: false, Stale: false);
    public static void Run()
    {
        Shows(); Wrong(); Whose();
        Console.WriteLine("Compact mode's choices, whose players it lists, no known party, a room that is gone and the warnings that always show passed.");
    }
    static void Shows()
    {
        var before = CompactCard.Show(Facts(ours), card, fine);
        Check(Show(new()) is { Cubes: "3 cubes at 40", State: "saved", Tick: { Lead: "+15", Rest: "1:00" }, Run.Rest: "2:10:00 · 1 cube at 80 Odyle", Note: "" } all && Names(all) == "Lumina Nyx Zed Tor" && Names(before) == Names(all) && before.Cubes == all.Cubes && before.Run == all.Run && before.Tick == all.Tick, "without a choice everything shows: " + Names(before));
        Check(Show(new(Cubes: false)) is { Cubes: "", State: "saved", Tick: not null, Run.Rest: "2:10:00" }, "without cubes the run says none either, and the value's word stays");
        Check(Show(new(Run: false)) is { Run: null, Cubes: "3 cubes", Tick: not null }, "without the run the cubes need not name their cost");
        Check(Show(new(Tick: false)) is { Tick: null, Run: not null, Cubes: "3 cubes at 40" }, "without the countdown");
        Check(CompactCard.Show(Facts(ours), card with { Clock = OdyleClock.Of(840, 0, now, now, null, null, null, 840) }, fine, new(Tick: false)).Level == CapLevel.Full, "the value still turns red with a full pool");
        Check(Names(Show(new(Stale: false))) == "Lumina Nyx Zed", "without the players who are not live: " + Names(Show(new(Stale: false))));
        // How many more are online counts the ones that would show.
        var many = Enumerable.Range(0, CompactStrip.MateLimit + 3).Select(i => M(C("x" + i, "x" + i, "X" + i, i, seen: i < 2 ? 60 : 5))).ToArray(); CardFacts crowd = Facts(snapshots: [new(evening, many, Ago(0))]);
        Check(Show(new(), crowd).Note == "+3 more online", Show(new(Stale: false), crowd).Note == "+1 more online", "how many more are online");
    }
    static void Wrong()
    {
        Check(Show(nothing) is { Cubes: "", Tick: null, Run: null, State: "saved", Note: "" } quiet && Names(quiet) == "Lumina Nyx Zed", "everything off leaves the value, its word and the players");
        foreach (var (what, connection, note) in new (string, ConnectionFacts, string)[]
        {
            ("a pause", new(ReaderPaused: true), "Paused by the server"), ("a busy server", new(BusyUntil: now.AddSeconds(30)), "Server busy · retrying in 30 s."), ("a lost session", new(NeedsReconnect: true), "Server unavailable · reconnecting."),
            ("a reader that cannot read", new(Fault: ("Npcap is not installed", "Install Npcap; reading then starts by itself.")), "Npcap is not installed"), ("an update that is needed", new(Fault: ("The server takes no readings from this version of Odyle", "")), "The server takes no readings from this version of Odyle"),
        }) foreach (var options in new[] { nothing, nothing with { Players = StripOptions.Party, Column = true }, new() }) Check(Show(options, connection: connection).Note == note && Show(options, Facts(), connection).Note == note, what + " shows whatever is off");
        Check(Show(nothing, connection: new(Fault: ("Npcap is not installed", "Install it."))).NoteHint == "Install it." && Show(nothing, connection: new(NeedsReconnect: true, Fault: ("The server does not answer", "Wait."))) is { Note: "Server unavailable · reconnecting.", NoteHint: "" }, "what helps is the note's tooltip, and a server that is gone is said once");
        Check(Show(nothing, new(now) { Offline = true }, new(now.AddSeconds(15))) is { Note: "Offline · retrying in 15 s.", State: "saved" }, Show(nothing, new(now)).Note == "Open settings to pair with the dashboard.", "offline and unpaired too");
    }
    static void Whose()
    {
        var one = Show(new("r2")); Check(Names(one) == "Lumina Zed" && Mates(one)[0].Cubes == "2 cubes" && Mates(Show(new()))[0].Cubes == "4 cubes", "one room, at its cost: " + Names(one));
        Check(Names(Show(new("gone"))) == Names(Show(new())), new StripOptions(null).Whose([evening]) == "", new StripOptions("r1").Whose([]) == "", new StripOptions(StripOptions.Party).Whose([]) == StripOptions.Party, "a room that is gone, or a file without one, is everyone");
        var party = Show(new(StripOptions.Party)); Check(Names(party) == "Lumina" && party is { Note: "", OwnParty: not null }, "your party, not the rest of its force: " + Names(party));
        // A player of your party whose reader went quiet is still in it, and shows or not as everybody else who is not live.
        var quiet = M(C("s1", "s", "Sol", 500, ours, seen: 60)); var room = Rooms(ours)[0]; var held = Facts(ours, [room with { Members = [.. room.Members, quiet] }]);
        Check(Mates(Show(new(StripOptions.Party), held)) is [{ Name: "Lumina", Live: true }, { Name: "Sol", Live: false }], "your party with its player who is not live: " + Names(Show(new(StripOptions.Party), held)));
        Check(Names(Show(new(StripOptions.Party, Stale: false), held)) == "Lumina" && Show(new(StripOptions.Party), Facts(ours, [room with { Members = [room.Members[0], quiet] }])) is { Note: "" } last && Names(last) == "Sol", "unless those are off, and one alone needs no note");
        // Two of a player's characters are on: the one in your party is listed, whichever is listed first.
        var two = new RoomMember("mt", "x", "reporter", "x", [C("x1", "x", "Xan", 900, new("p7")), C("x2", "x", "Xia", 80, ours)]); var both = Names(Show(new(StripOptions.Party), Facts(ours, [room with { Members = [.. room.Members, two] }]))); Check(both == "Lumina Xia", "a player with two characters: " + both);
        Check(Show(new(StripOptions.Party), Facts()) is { Note: "Odyle knows of no party of yours in the game." } none && Names(none) == "" && none.NoteHint.StartsWith("The game tells it when a party forms or changes.", StringComparison.Ordinal), "no known party says so");
        Check(Show(new(StripOptions.Party), Facts(new(Force: "f1"))).Note == "Odyle knows of no party of yours in the game.", "a force alone is no party");
        Check(Show(new(StripOptions.Party), Facts(new("p9"))) is { Note: "Nobody else of your party is online in your rooms.", NoteHint: "" }, "a party of strangers says that");
        Check(Show(new(StripOptions.Party), Facts(snapshots: [])).Note == "", Show(new(StripOptions.Party), Facts() with { Rooms = [], Snapshots = [] }).Note == "No rooms yet · create or join one on the dashboard.", "before the rooms are read it says nothing yet, and without rooms that");
        try { Localizer.Use("cs"); Check(Show(new(StripOptions.Party), Facts()).Note == "Odyle neví o žádné tvé partě ve hře.", "in Czech"); } finally { Localizer.Use("en"); }
    }
}
