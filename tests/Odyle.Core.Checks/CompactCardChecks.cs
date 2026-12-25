using Odyle.Core;

// Compact mode's strip (CompactCard.cs, #131): your row, whose chips follow it, the countdowns, and the note about the
// connection. Which characters it lists and in which order is CompactStrip.Mates' (DesktopChecks, GroupChecks).
static class CompactCardChecks
{
    static readonly DateTimeOffset now = DateTimeOffset.Parse("2026-10-15T12:00:00Z");
    static string Ago(double seconds) => now.AddSeconds(-seconds).ToString("yyyy-MM-dd HH:mm:ss.fffZ");
    static Character C(string id, string user, string name, int value, GameGroup? group = null, double seen = 5) => new(id, user, name, "Lumiel", "GLOBAL_EU", value, true, true, Ago(600), Ago(seen), "packet", Shared: true, GameGroup: group);
    static readonly Room evening = new("r1", "Evening", 40, "reporter", true);
    static RoomSnapshot Of(params Character[] characters) => new(evening, characters.Select(c => new RoomMember("m" + c.User, c.User, "reporter", c.User, [c])).ToArray(), Ago(0));
    static CardFacts Facts(params Character[] characters) => new(now) { Connected = true, AccountId = "u", Character = C("c1", "u", "Hero", 130), Rooms = [evening], Snapshots = [Of(characters)] };
    static readonly CardShown card = new("Hero · Lumiel", 130, "Saved", false);
    static readonly ConnectionFacts fine = new();
    static string Names(Nested<CompactRow>[] rows) => string.Join(" ", rows.Select(n => n.IsBand ? $"{n.Kind}[{Names(n.Children!)}]" : n.Item!.Name));
    // Your row's party and force, then the others: "party[…] force[…] | rest".
    static string Chips(CompactView v) => $"{(v.OwnParty is null ? "" : $"party[{Names(v.OwnParty.Children!)}] ")}{(v.OwnForce is null ? "" : $"force[{Names(v.InForce)}] ")}| {Names(v.Rest)}{(v.Divider ? " -" : "")}";
    public static void Run()
    {
        Row(); Mates(); Counts(); Notes();
        Console.WriteLine("Compact mode's row, chips, countdowns and notes, offline, unpaired and after an account change passed.");
    }
    static void Row()
    {
        Check(CompactCard.Show(Facts(), card, fine) is { Name: "Hero", Cubes: "3 cubes", State: "saved", Hint: "Hero · Lumiel · Saved · double-click for the full card", Note: "", Divider: false }, "your row");
        Check(CompactCard.Show(Facts(), card with { Live = true, State = "Live" }, fine).State == "", CompactCard.Show(Facts(), card with { Value = null }, fine).Cubes == "", CompactCard.Show(Facts(), card with { RunCubes = new(80) }, fine).Cubes == "3 cubes at 40", CompactCard.Show(Facts() with { Character = null }, card, fine).Name == "Hero · Lumiel", "a live value needs no word, no value has no cubes, and a run's cost names the card's");
        // Offline the reader still shows what it reads, by the card's title; unpaired there is no value to name.
        Check(CompactCard.Show(Facts() with { Connected = false, Offline = true }, card with { State = "Offline" }, fine) is { Name: "Hero · Lumiel", Cubes: "", State: "offline" }, CompactCard.Show(new(now), card with { State = "Offline" }, fine) is { State: "", Cubes: "" }, "offline and unpaired");
    }
    static void Mates()
    {
        Character lu = C("l1", "l", "Lumina", 180), zed = C("z1", "z", "Zed", 900);
        var plain = CompactCard.Show(Facts(lu, zed), card, fine);
        Check(Chips(plain) == "| Zed Lumina -", plain.Rest[1].Item is { Value: "180", Cubes: "4 cubes", Live: true, Hint: "l · live from the game", Band.Any: false }, "the others behind a divider: " + Chips(plain));
        GameGroup party = new("p1"), force = new("p1", "f1"), second = new("p2", "f1");
        Character Mine(GameGroup group) => C("c1", "u", "Hero", 130, group);
        string With(GameGroup mine, params Character[] others) => Chips(CompactCard.Show(Facts([Mine(mine), .. others]), card, fine));
        Check(With(party, lu with { GameGroup = party }, zed) == "party[Lumina] | Zed", With(new(Force: "f1"), lu with { GameGroup = second }, zed) == "force[Lumina] | Zed", "your party's chips follow your row, or your force's without a party");
        Check(With(force, lu with { GameGroup = force }, C("n1", "n", "Nyx", 90, second), C("o1", "o", "Oz", 80, second), zed) == "party[Lumina] force[party[Nyx Oz]] | Zed", "your party, the rest of your force with its other party, then the others: " + With(force, lu with { GameGroup = force }, C("n1", "n", "Nyx", 90, second), C("o1", "o", "Oz", 80, second), zed));
        Check(With(new("p9"), lu with { GameGroup = party }, zed with { GameGroup = party }) == "| party[Zed Lumina] -", "others' party is no frame of yours");
        Check(CompactCard.Show(Facts(Mine(party), lu with { GameGroup = party }), card, fine).Hint.EndsWith("full card\nIn your party in game", StringComparison.Ordinal), "your row's tooltip names your party");
        // Another account: what was your character is one of the others, and your party is that account's.
        Check(Chips(CompactCard.Show(Facts(Mine(party), lu with { GameGroup = party }) with { AccountId = "l" }, card, fine)) == "party[Hero] | ", "the same room for another account");
        Check(CompactCard.Show(Facts(lu, zed) with { Connected = false }, card, fine) is { Rest.Length: 0, OwnParty: null, OwnForce: null, Divider: false }, "without a connection nobody is listed, though the snapshots are still there");
        var many = Enumerable.Range(0, CompactStrip.MateLimit + 3).Select(i => C("x" + i, "x" + i, "X" + i, i)).ToArray();
        Check(CompactCard.Show(Facts(many), card, fine).Note == "+3 more online", CompactCard.Show(Facts() with { Rooms = [], Snapshots = [] }, card, fine).Note == "No rooms yet · create or join one on the dashboard.", "how many more, and no rooms at all");
        var placed = CompactCard.Show(Facts(lu with { Location = new(1110, 1, 2, 3, At: Ago(120)) }) with { Maps = [new(1110, "Altgard")] }, card, fine).Rest[0].Item!;
        Check(placed.Hint == "l · live from the game · Altgard · 2m ago", CompactCard.Show(Facts(C("l1", "l", "Lumina", 180, seen: 60)), card, fine).Rest[0].Item is { Live: false, Hint: "l · last value; their reader stopped reporting" }, "a chip's tooltip");
    }
    static void Counts()
    {
        var clock = OdyleClock.Of(100, 0, now, now, null, null, null, 840)!;
        var run = new NextRun(evening, new PlannedRun("a", "Fire Temple", ""), now.AddMinutes(130), true, 1); var hero = C("c1", "u", "Hero", 160);
        var shown = CompactCard.Show(Facts(), card with { Clock = clock, Run = run }, fine);
        Check(shown is { Tick: { Lead: "+15", Rest: "1:00" }, Level: CapLevel.None, Run: { Lead: "RUN", Rest: "2:10:00" } }, "the next tick and the run count down: " + shown.Tick + shown.Run);
        Check(CompactCard.Show(Facts(), card with { Run = run, RunCubes = new(80, Character: hero, Now: 2, AtStart: 2) }, fine).Run?.Rest == "2:10:00 · 2 cubes at 80 Odyle each", "the run with its own cubes");
        Check(CompactCard.Show(Facts() with { Now = now.AddMinutes(130) }, card with { Run = run }, fine).Run is null, CompactCard.Show(Facts() with { Now = now.AddMinutes(70), ServerOffset = TimeSpan.FromMinutes(60) }, card with { Run = run }, fine).Run is null, CompactCard.Show(Facts() with { Now = now.AddMinutes(-60), ServerOffset = TimeSpan.FromMinutes(60) }, card with { Run = run }, fine).Run?.Rest == "2:10:00", "it goes at the start, by the server's clock");
        Check(CompactCard.Show(Facts(), card with { Clock = clock with { Full = true } }, fine) is { Tick: null, Level: CapLevel.Full }, CompactCard.Show(Facts(), card, fine) is { Tick: null, Run: null, Level: CapLevel.None }, CompactCard.Show(new(now) { Offline = true }, card with { Clock = clock with { Full = true } }, fine) is { Tick: null, Level: CapLevel.None }, "a full pool has no next tick, and without a connection there is no clock");
    }
    static void Notes()
    {
        string Note(CardFacts facts, ConnectionFacts connection) => CompactCard.Show(facts, card, connection).Note;
        CardFacts online = Facts(), offline = new(now) { Offline = true };
        Check(Note(new(now), fine) == "Open settings to pair with the dashboard.", "without a pairing it asks for one");
        Check(Note(offline, new(now.AddSeconds(14.5))) == "Offline · retrying in 15 s.", Note(offline, new(now.AddMinutes(2), RetryBusy: true)) == "Server busy · retrying in 2 min.", Note(offline, new(now.AddSeconds(15), ReadHere: true)) == "Offline · retrying in 15 s.\nRead here, sent when the server is back.", "a saved pairing is tried again, and what is read meanwhile stays here");
        Check(Note(online with { AccountId = "" }, fine) == "Connecting to your account…", Note(online, new(ReaderPaused: true, NeedsReconnect: true)) == "Paused by the server", "connecting, and the operators' pause before anything else");
        Check(Note(online, new(BusyUntil: now.AddSeconds(30))) == "Server busy · retrying in 30 s.", Note(online, new(BusyUntil: now)) == "", Note(online, new(NeedsReconnect: true)) == "Server unavailable · reconnecting.", Note(online, new(RetryAt: now.AddSeconds(9), ReadHere: true)) == "", "a busy server until its wait is over, a lost session, and nothing once connected");
        // What is wrong comes before how many more are online.
        Check(Note(Facts(Enumerable.Range(0, CompactStrip.MateLimit + 1).Select(i => C("x" + i, "x" + i, "X" + i, i)).ToArray()), new(ReaderPaused: true)) == "Paused by the server", "one note at a time");
        try
        {
            Localizer.Use("cs");
            Check(CompactCard.Show(online, card with { State = Localizer.T("Paused") }, new(ReaderPaused: true)) is { State: "pozastaveno", Note: "Pozastaveno serverem", Cubes: "3 kostky" }, "in Czech");
        }
        finally { Localizer.Use("en"); }
    }
}
