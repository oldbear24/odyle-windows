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
        Localizer.Use("en"); Short(); Own(); ByCap(); Elsewhere(); KeepsTheMark(); Party(); Words();
        Console.WriteLine("Your characters by their Odyle and by the natural cap, the party's rows, a disconnect and another account, and short times passed.");
    }
    static void Short()
    {
        string Age(double seconds) => Times.Age(now.AddSeconds(-seconds), now);
        Check(Age(-5) == "0s ago" && Age(59.9) == "59s ago" && Age(60) == "1m ago", Age(3599) == "59m ago" && Age(3600) == "1h ago", Age(86399) == "23h ago" && Age(86400) == "1d ago", "how long ago, never less than nothing");
        Check(Times.Countdown(TimeSpan.FromSeconds(245.9)) == "4:05" && Times.Countdown(TimeSpan.FromSeconds(3600)) == "1:00:00" && Times.Countdown(TimeSpan.FromHours(26)) == "26:00:00", Times.Hours(TimeSpan.FromMinutes(72)) == "1:12" && Times.Hours(TimeSpan.FromMinutes(4)) == "0:04", Times.Countdown(TimeSpan.FromSeconds(-1)) == "0:00" && Times.Hours(TimeSpan.FromSeconds(-1)) == "0:00", "countdowns to the second and the minute");
    }
    static string Names(RosterRow[] rows) => string.Join(" ", rows.Select(r => r.Name));
    static void Own()
    {
        var hero = C("c1", "u", "Hero", 390); var alt = C("c2", "u", "Altie", 1090); var early = C("c3", "u", "Early", 390, read: 7200); var never = C("c4", "u", "Never", 390) with { LastReadingAt = "" }; var nameless = C("c5", "u", "", 5000);
        Check(Names(Roster.Rows(Facts(hero, alt, early, never, nameless), false)) == "Altie Never Early Hero", "the fullest first, equal ones the longest unread first, nameless ones never");
        // A row's Odyle, cubes at the card's cost and age; its two numbers only once they are known, and no "+0".
        string Rest(Character c, int cost = 40) { var row = Roster.Rows(Facts(c) with { PerCube = cost }, false)[0]; return row.Odyle + row.Items + row.Rest; }
        Check(Rest(hero, 80) == "390 Odyle · 4 cubes · 10m ago", Rest(never) == "390 Odyle · 9 cubes", Rest(C("p", "u", "Parts", 2025, parts: new(825, 1200))) == "825+1,200 Odyle · 50 cubes · 10m ago", Rest(C("p", "u", "Parts", 825, parts: new(825, 0))) == "825 Odyle · 20 cubes · 10m ago", "a row's numbers: " + Rest(C("p", "u", "Parts", 2025, parts: new(825, 1200))));
        // Closed until asked for, by itself while the game switches characters, and never for a single one.
        Check(Roster.Show(Facts(hero, alt), false, false, false) is { Any: true, Open: false, Toggle: "Your characters (2) ▾", Rows.Length: 0 }, Roster.Show(Facts(hero, alt), false, true, false) is { Open: true, Toggle: "Your characters (2) ▴", Title: "Your characters (2)", Rows: [{ Name: "Altie" }, { Name: "Hero" }] },
            Roster.Show(Facts(hero, alt), false, false, true).Open, Roster.Show(Facts(hero, nameless), false, true, true) is { Any: false, Open: false, Rows.Length: 0 }, "when the list shows and when it is open");
        // Offline keeps the list of a pairing that is tried again; without a pairing there is none.
        Check(Roster.Show(Facts(hero, alt) with { Connected = false, Offline = true }, false, true, false).Rows.Length == 2, Roster.Show(Facts(hero, alt) with { Connected = false }, true, true, true) is { Any: false, Open: false }, "offline, and unpaired");
    }
    // By the natural cap (#125). It is 12:00 UTC, the ticks of 15 come at 13:00, 16:00, … and the readings are 10 minutes old.
    static Character Of(string name, int natural, int items = 0, double read = 600, int? cap = 840, int? held = null) => C("c-" + name, "u", name, natural + items, read: read, parts: new(natural, items)) with { NaturalMax = held, AnsweredCap = cap };
    static void ByCap()
    {
        RosterRow Row(Character c, ClockRules? rules = null) => Roster.Rows(Facts(c) with { Rules = rules }, true)[0];
        string Order(bool byCap, params Character[] mine) => Names(Roster.Rows(Facts(mine), byCap));
        string First(params Character[] mine) => string.Join(" ", Roster.Rows(Facts(mine), true).Where(r => r.First).Select(r => r.Name));
        // Less Odyle but nearly full comes before many items: the order the issue asks for, and why.
        var near = Of("Near", 795); var rich = Of("Rich", 100, 1900);
        Check(Order(true, rich, near) == "Near Rich", Order(false, near, rich) == "Rich Near", First(rich, near) == "Near", "a character near its cap goes before one with many items");
        Check(Row(near) is { Time: "≈ full in 7h 0m", Level: CapLevel.Soon, Odyle: "795", Items: "" }, Row(rich) is { Time: "≈ full in 6d 4h", Level: CapLevel.None, Odyle: "100", Items: "+1,900" }, "each says when it is full and keeps its two numbers apart: " + Row(near) + Row(rich));
        // Mixed caps: 545 is a tick from 560, 700 many from 840.
        Check(Order(true, Of("Member", 700), Of("Free", 545, cap: 560)) == "Free Member", Row(Of("Free", 545, cap: 560)) is { Time: "≈ full in 1h 0m", Level: CapLevel.Full }, Row(Of("Member", 700)).Time == "≈ full in 1d 4h", "each by its own cap: " + Row(Of("Member", 700)).Time);
        // Full by the reading, and by the clock from an older one; one full for more than a week by its reading says so, takes
        // no colour and no mark, and comes after the others.
        var full = Of("Full", 840, 60); var since = Of("Since", 810, read: 86400); var old = Of("Old", 300, 2000, read: 12 * 86400);
        Check(Row(full) is { Time: "full", Level: CapLevel.Full }, Row(since) is { Time: "≈ full", Level: CapLevel.Full, Rest: " Odyle · 20 cubes · 1d ago" }, Row(old) is { Time: "≈ full", Level: CapLevel.None, Rest: " Odyle · 57 cubes · stale · 12d ago" }, "full, full since, and too old to say: " + Row(old));
        // The longest full is first whatever items it holds, and one read as full counts from its reading at the latest.
        Check(Order(true, near, old, full, since) == "Since Full Old Near", First(near, old, since, full) == "Since", First(near, old) == "Near", First(old, rich) == "", "full ones first, the longest full leading, and the mark goes to the first that is known: " + Order(true, near, old, since, full));
        Check(Order(true, Of("Later", 840, 2000, read: 3600), Of("Sooner", 840, read: 7200)) == "Sooner Later", Order(true, Of("Items", 825, 2000, read: 86400), Of("Filled", 825, read: 2 * 86400)) == "Filled Items", "by when they filled, not by the items");
        // Spent down to nothing, it is as urgent at the tick that fills it as any other: a week after, by the 56th tick.
        var spent = Of("Spent", 0, read: 7 * 86400);
        Check(Row(spent) is { Time: "≈ full", Level: CapLevel.Full, Rest: " Odyle · 0 cubes · 7d ago" }, First(spent, near, rich) == "Spent", First(spent with { LastReadingAt = Ago(7 * 86400 - 3 * 3600) }, near) == "Spent", "full from nothing: " + Row(spent));
        // Advice ends a week after the pool was full: to the second from the reading that found it full, and from the tick
        // that filled it, 13:00 on the 8th.
        RosterRow After(Character c, double hours) => Roster.Rows(Facts(c, rich) with { Now = now.AddHours(hours) }, true)[0]; const double second = 1 / 3600.0;
        var read = Of("Read", 840, read: 7 * 86400); var filled = Of("Filled", 825, read: 7 * 86400);
        Check(After(read, 0) is { First: true, Level: CapLevel.Full, Rest: " Odyle · 21 cubes · 7d ago" }, After(read, second) is { First: false, Level: CapLevel.None, Rest: " Odyle · 21 cubes · stale · 7d ago" }, After(filled, 1) is { First: true, Level: CapLevel.Full }, After(filled, 1 + second) is { First: false, Level: CapLevel.None, Time: "≈ full" }, "advice ends a week after: " + After(filled, 1 + second));
        // What is not known is a word, never a time, comes last by its Odyle, and is never marked.
        var open = Of("Open", 500, 40, cap: null); var atCap = Of("AtCap", 560, cap: null); var unread = C("un", "u", "Unread", 0) with { Confirmed = false, LastReadingAt = "" }; var total = C("to", "u", "Total", 900);
        Check(Row(open) is { Time: "cap unknown", Level: CapLevel.Soon }, Row(atCap).Time == "cap unknown", Row(Of("Held", 500, cap: null, held: 600)).Time == "≈ full in 2d 19h", "a cap not settled yet, and one its readings settled: " + Row(Of("Held", 500, cap: null, held: 600)).Time);
        Check(Row(unread) is { Time: "no reading", Odyle: "", Items: "", Rest: "", Line: "Unread · no reading" }, Row(total) is { Time: "time unknown", Odyle: "900", Items: "" }, Row(near, ClockRules.Default with { Tick = 0 }).Time == "time unknown", "no reading, and one without its two numbers");
        Check(Order(true, unread, open, atCap, total, rich) == "Rich AtCap Open Total Unread", First(unread, open, atCap, total, rich) == "", "an open cap by its earliest fill, the unknown ones last, never marked: " + Order(true, unread, open, atCap, total, rich));
        // By the earliest fill, the coloured ones lead: 545 is full in an hour if its cap is 560, whatever the others hold.
        var tick = Of("Tick", 545, cap: null); var far = Of("Far", 60, 1900, cap: null); var gone = Of("Gone", 560, 1000, read: 8 * 86400, cap: null);
        Check(Order(true, far, open, gone, tick, atCap) == "AtCap Tick Open Far Gone", Roster.Rows(Facts(far, open, gone, tick, atCap), true).Select(r => r.Level).SequenceEqual([CapLevel.Full, CapLevel.Full, CapLevel.Soon, CapLevel.None, CapLevel.None]), "open caps in the order of their colours: " + Order(true, far, open, gone, tick, atCap));
        // The operators' pause: no times and no colours, and the order falls back to the Odyle.
        var paused = Roster.Rows(Facts(near, rich, full, unread) with { Rules = ClockRules.Default with { Paused = true } }, true);
        Check(Names(paused) == "Rich Full Near Unread", string.Join("|", paused.Select(r => r.Time)) == "clock paused|clock paused|clock paused|no reading", paused.All(r => r is { First: false, Level: CapLevel.None }), "a paused clock: " + string.Join("|", paused.Select(r => r.Time)));
        // Ties: the same tick fills both, then the Odyle, the longest unread, the name; the order they came in changes nothing.
        Character[] ties = [Of("B", 795), Of("A", 795), Of("More", 795, 5), Of("Early", 795, read: 1200)];
        Check(Order(true, ties) == "More Early A B", Order(true, [.. ties.Reverse()]) == "More Early A B", Order(false, ties) == "More Early A B", Order(false, [.. ties.Reverse()]) == "More Early A B", "ties: " + Order(true, ties));
        // Sorted before the limit: the last by Odyle is the first by the cap. Beyond the limit it takes its mark along, also
        // when another one near its cap is listed.
        Character[] many = [.. Enumerable.Range(0, 24).Select(i => Of("X" + i, 10 + i, 1000)), near, Of("Shown", 750, 1000)];
        Check(Roster.Rows(Facts(many), true) is { Length: Roster.Limit } soonest && soonest[0] is { Name: "Near", First: true }, Roster.Rows(Facts(many), false) is { Length: Roster.Limit } most && most[0] is { Name: "Shown", Level: CapLevel.Soon } && !most.Any(r => r.First || r.Name == "Near"), Roster.Show(Facts(many), true, true, false).Title == "Your characters (20)", "more than fit");
        // Marked in both orders, once, and not for a single character.
        Check(Roster.Rows(Facts(rich, near, full), false).Count(r => r.First) == 1, Roster.Rows(Facts(rich, near), false)[1] is { First: true, Tag: "play first", Line: "Near · play first · ≈ pool full in 7h 0m · 795 Odyle · 19 cubes · 10m ago" }, First(near) == "", First(Of("Far", 100), Of("Farther", 90)) == "", "the mark: " + Roster.Rows(Facts(rich, near), false)[1].Line);
        // Time passes while the list shows: the countdown, then the tick that fills it.
        string At(double hours) { var row = Roster.Rows(Facts(near) with { Now = now.AddHours(hours) }, true)[0]; return row.Time + "|" + row.Level; }
        Check(At(6.5) == "≈ full in 30m|Full", At(6.99) == "≈ full within a minute|Full", At(7) == "≈ full|Full", "a tick passes: " + At(6.99) + " " + At(7));
        // The tooltip: the clock's own line, so the two never disagree, or why there is none.
        Check(Row(near).Hint == "Near · Lumiel\nnatural 795 · items 0\n" + OdyleClock.Line(OdyleClock.Saved(near, now, null), now, false), Row(open).Hint.Contains(" at 560 / "), Row(old).Hint.EndsWith("\nThis reading is too old to go by", StringComparison.Ordinal), Row(near, ClockRules.Default with { Paused = true }).Hint.EndsWith("\nThe server's operators paused the Odyle clock.", StringComparison.Ordinal), "the tooltip: " + Row(open).Hint);
        Check(Roster.Rows(Facts(near, rich), true)[0].Hint.StartsWith("Near · Lumiel\nThe next of your characters with a recent reading to lose Odyle\n", StringComparison.Ordinal), Roster.Rows(Facts(near, full), true)[0].Hint.StartsWith("Full · Lumiel\nFull the longest of your characters with a recent reading\n", StringComparison.Ordinal), "the tooltip of the one to play first");
        // The character being played goes by the live reading the card shows, before the server has it: order, mark, numbers.
        Character[] pair = [near, Of("Mid", 700, 100)]; CardFacts Live(LiveReading live) => Facts(pair) with { Live = live };
        var just = Roster.Rows(Live(new("c-Near", 90, 40, 50, now.AddSeconds(-20))), true);
        Check(Names(just) == "Mid Near", just[1] is { Odyle: "40", Items: "+50", Rest: " Odyle · 2 cubes · just now", First: false }, just[0].First, Names(Roster.Rows(Live(new("c-Near", 90, 40, 50, now)), false)) == "Mid Near", "the live reading of the character being played: " + just[1]);
        Check(Roster.Rows(Live(new("c-Near", 90, null, null, now)), true)[1] is { Name: "Near", Time: "time unknown", Odyle: "90" }, Names(Roster.Rows(Live(new("c-other", 90, 40, 50, now)), true)) == "Near Mid", Roster.Rows(Facts(unread, near) with { Live = new("un", 840, 840, 0, now) }, true)[0] is { Name: "Unread", Time: "full", First: true }, "without its two numbers, another's, and the first reading of one never read");
    }
    // Whether the server has a newer reading of the character being played, from another PC: in the server's clock, with a
    // minute of slack, and never this PC's own reading, whenever it was saved.
    static void Elsewhere()
    {
        LiveReading here = new("c", 840, 840, 0, now); Character There(double after, int natural = 40) => Of("There", natural, read: -after);
        Check(here.Superseded(There(3600), default), !here.Superseded(There(-3600), default), !here.Superseded(There(3600) with { Confirmed = false }, default), !here.Superseded(There(0) with { LastReadingAt = "" }, default), "a newer saved reading wins, an older one does not, nor does none");
        Check(!here.Superseded(There(60), default) && here.Superseded(There(61), default), "a minute of slack");
        // This PC an hour slow, and an hour fast: only the moment itself counts.
        var hour = TimeSpan.FromHours(1);
        Check(!here.Superseded(There(3600 + 60), hour) && here.Superseded(There(3600 + 61), hour), !here.Superseded(There(-3600 + 60), -hour) && here.Superseded(There(-3600 + 61), -hour), "in the server's clock");
        // The same numbers saved later are this reading, sent late; the same total of other numbers is another one.
        Check(!here.Superseded(There(3600, 840), default), here.Superseded(Of("There", 800, 40, read: -3600), default), !(here with { Natural = null, Items = null }).Superseded(Of("There", 800, 40, read: -3600), default), "its own reading saved late is no other");
    }
    // The one to play first keeps its mark through its own login, which finds the pool full and reads that anew.
    static void KeepsTheMark()
    {
        var first = Of("First", 800, read: 86400); var rival = Of("Rival", 840, 900, read: 10 * 3600); IReadOnlyDictionary<string, FullPool>? pools = null;
        string Marked(CardFacts card) { pools = Roster.Follow(pools, card); return string.Join(" ", Roster.Rows(card with { Pools = pools }, true).Where(r => r.First).Select(r => r.Name)); }
        CardFacts At(double minutes, Character played, LiveReading? live = null) => Facts(rival, played) with { Now = now.AddMinutes(minutes), Live = live };
        LiveReading Live(double minutes, int natural, int items = 0) => new(first.Id, natural + items, natural, items, now.AddMinutes(minutes));
        Character Saved(double minutes, int natural, int items = 0) => Of("First", natural, items, read: -minutes * 60);
        Check(Marked(At(0, first)) == "First", Marked(At(1, first, Live(1, 840))) == "First", Marked(At(2, Saved(1, 840), Live(1, 840))) == "First", Marked(At(3, Saved(1, 840))) == "First", "logging in, saved and after it");
        Check(Marked(At(30, Saved(30, 840, 200), Live(30, 840, 200))) == "First", "items change nothing about it");
        // It filled at 13:00, after the last look at it, and the login at 14:00 replaced the reading that said so: still before
        // the other one, read full at 13:30.
        pools = null; Marked(Facts(Of("First", 825)));
        Check(Marked(Facts(Of("Rival", 840, 900, read: -90 * 60), Saved(120, 840)) with { Now = now.AddHours(3) }) == "First", "from the reading before the login's");
        pools = null; Marked(At(0, first));
        Check(Marked(At(40, Saved(30, 840, 200), Live(40, 700, 200))) == "Rival" && pools![first.Id].Since is null, "spent, it is no longer full and the mark goes on");
        Check(Marked(At(50, Saved(50, 840), Live(50, 840))) == "Rival", "full again, it counts from then");
        // Nothing is known from before a restart but the reading there is.
        pools = null; Check(Marked(At(5, Saved(5, 840))) == "Rival", "after a restart it counts from its reading");
        // What was known before does not make a fresh reading stale.
        pools = null; var old = Of("First", 840, read: 6.9 * 86400); Marked(At(0, old)); var fresh = At(60 * 24, Saved(60 * 24, 840)); Check(Marked(fresh) == "First" && !Roster.Rows(fresh with { Pools = pools }, true)[0].Rest.Contains("stale"), "a fresh reading is not stale however long the pool is full");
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
            Check(Roster.Show(Facts(hero, alt), false, true, false) is { Toggle: "Tvoje postavy (2) ▴", Rows: [{ Name: "Altie", Rest: " Odyle · 27 kostek · před 10 min", Time: "plná", Line: "Altie · hraj nejdřív · zásoba plná · 840+250 Odyle · 27 kostek · před 10 min" }, { Time: "neznámý čas" }] }, "your characters in Czech: " + Roster.Show(Facts(hero, alt), false, true, false).Rows[0]);
            string Said(Character c) => Roster.Rows(Facts(c), true)[0].Said;
            Check(Said(Of("A", 700)) == "≈ zásoba plná za 1 d 4 h", Said(Of("A", 810, read: 86400)) == "≈ zásoba plná", Said(Of("A", 500, cap: null)) == "neznámý strop", Roster.Rows(Facts(Of("A", 700, read: 5)), true)[0].Rest.EndsWith(" · právě teď", StringComparison.Ordinal), "in the tray and for screen readers it says what is full: " + Said(Of("A", 700)));
            string Time(Character c) => Roster.Rows(Facts(c), true)[0].Time;
            Check(Time(Of("A", 700)) == "≈ plná za 1 d 4 h", Time(Of("A", 810, read: 86400)) == "≈ plná", Time(Of("A", 500, cap: null)) == "neznámý strop", Time(C("a", "u", "A", 0) with { Confirmed = false }) == "bez hodnoty", "the times in Czech: " + Time(Of("A", 700)));
            var kael = PartyCard.Rooms(Facts() with { Snapshots = [Room("r", 40, Member("k", "Kaelen", C("k1", "k", "Kael", 45, seen: 60)))] }, none)[0].Mates[0].Row;
            Check(kael is { Cubes: "1 kostka" } && !kael.Detail.Contains("stale") && !kael.Hint.Contains("last value"), "a party row in Czech: " + kael);
        }
        finally { Localizer.Use("en"); }
    }
}
