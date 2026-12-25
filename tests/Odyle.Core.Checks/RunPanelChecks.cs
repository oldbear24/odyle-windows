using System.Text.Json;
using Odyle.Core;

// Who goes to the run on the card (#126): RunReadiness.Party and the words RunPanel makes of it, the character you bring,
// what a server from before each answer is offered, and every joined run watched. The rules shared with the dashboard are
// SharedCaseChecks'; these are the cases only the card has.
static class RunPanelChecks
{
    static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    static readonly DateTimeOffset now = DateTimeOffset.Parse("2026-10-15T12:00:00Z");
    static string At(double minutes) => now.AddMinutes(minutes).ToString("yyyy-MM-dd HH:mm:ss.fffZ");
    // seen and read: how many minutes ago. The regeneration ticks are at 13:00, 16:00, 19:00, …
    static Character C(string id, int value, double seen = 0.05, double read = 1, string? job = null, bool parts = true) =>
        new(id, "", id, "Lumiel", "GLOBAL_EU", value, true, true, At(-read), At(-seen), "packet", parts ? new(value, 0) : null, Shared: true, NaturalMax: 100, AnsweredCap: 560, ClassName: job);
    static Character Unread(string id) => C(id, 0) with { Confirmed = false, LastReadingAt = "", Parts = null };
    static readonly ClassRole[] roles = [new("Templar", "tank"), new("Cleric", "healer"), new("Ranger", "damage")];
    static RoomSnapshot Room(PlannedRun run, string role = "reporter", int size = 5, params (string User, Character[] Characters)[] members) =>
        new(new Room("r1", "Evening", 40, role, true), members.Select(m => new RoomMember("m" + m.User, m.User, m.User == "u" ? role : "reporter", m.User.ToUpperInvariant(), m.Characters)).ToArray(), At(0), [run], [new("Fire Temple", 80, false, size)], roles);
    static PlannedRun Run(double minutes, string[] attendees, string[]? waiting = null, Dictionary<string, string>? picks = null, string[]? cant = null) =>
        new("run1", "Fire Temple", At(minutes), "", "k", attendees, waiting ?? [], picks ?? [], cant ?? []);
    static CardFacts Facts(params RoomSnapshot[] snapshots) => new(now) { Connected = true, AccountId = "u", Snapshots = snapshots };
    static RunParty Party(RoomSnapshot room, DateTimeOffset? at = null) => RunReadiness.Party(room, room.Runs![0], [], at ?? now, null, 40);
    static RunOpened Open(RoomSnapshot room, RunPick? pick = null, bool named = false)
    {
        var card = Facts(room); var run = RunPanel.With(RunChip.Pick(card.Snapshots, "u", now)!, pick, "u");
        return RunPanel.Open(run, room, RunReadiness.Party(room, run.Run, card.Characters, now, null, 40), card, named);
    }
    static string Line(RunRow r) => string.Join("|", r.Name, r.Character, r.State, r.Odyle, r.Lacks, r.Ready ? "ready" : "");

    public static void Run()
    {
        Counted(); Opened(); Everyone(); MissingRoles(); Choosing(); Answers(); OlderServers(); Watched();
        Console.WriteLine("Who goes to the next run and is ready, the opened run, the character you bring, older servers and every joined run passed.");
    }

    static void Counted()
    {
        // Five of five: ready live, ready by the clock only, short, saved and unread; two more wait and are not counted.
        var full = Room(Run(90, ["u", "k", "l", "n", "t", "b", "e"], ["b", "e"]), members: [("u", [C("u1", 160)]), ("k", [C("k1", 70)]), ("l", [C("l1", 30)]), ("n", [C("n1", 200, 300, 300)]), ("t", [Unread("t1")]), ("b", [C("b1", 400)]), ("e", [])]);
        var party = Party(full);
        Check(party is { Cost: 80, Size: 5, Ready: 3, Estimated: true, Known: true, AllReady: false, Rows.Length: 5, Waiting.Length: 2 }, "seats, the queue and who is ready: " + party);
        Check(RunPanel.Counts(party) == "5/5 going · 2 waiting · ≈3 ready", RunPanel.CountsHint(party) == "≈3 of 5 can open a cube at the start · 80 Odyle\n1 player without a reading", "said in one line: " + RunPanel.Counts(party) + " / " + RunPanel.CountsHint(party));
        // Only live readings that suffice now are certain; the tick that brings 85 makes it an estimate.
        RoomSnapshot Two(Character l, double start = 90) => Room(Run(start, ["u", "l"]), size: 0, members: [("u", [C("u1", 160)]), ("l", [l])]);
        Check(RunPanel.Counts(Party(Two(C("l1", 80)))) == "2 going · 2 ready", Party(Two(C("l1", 80))).AllReady, RunPanel.Counts(Party(Two(C("l1", 70)))) == "2 going · ≈2 ready", RunPanel.Counts(Party(Two(C("l1", 80, 300, 300)))) == "2 going · ≈2 ready", "read now, brought by a tick, and saved hours ago");
        // The same run moved before the tick: what the tick brings is no longer counted.
        Check(RunPanel.Counts(Party(Two(C("l1", 70), 50))) == "2 going · 1 ready", RunPanel.Counts(Party(Two(C("l1", 70), 60))) == "2 going · ≈2 ready", RunPanel.Counts(Party(Two(C("l1", 70), -5))) == "2 going · 1 ready", "a moved start counts with the ticks up to the new one, and a started run with none ahead");
        // Nobody going says nothing; nobody read is not "0 ready".
        Check(RunPanel.Counts(Party(Room(Run(90, [])))) == "", RunPanel.CountsHint(Party(Room(Run(90, [])))) == "", RunPanel.Counts(Party(Room(Run(90, ["k", "t"]), members: [("k", []), ("t", [Unread("t1")])]))) == "2/5 going", "nobody going, and nobody with a reading");
        Check(RunPanel.Counts(Party(Room(Run(90, ["k", "t"]), members: [("k", [C("k1", 10)]), ("t", [])]))) == "2/5 going · 0 ready", "one known to be short");
        try { Localizer.Use("cs"); Check(RunPanel.Counts(party) == "jde 5/5 · čekají 2 · ≈3 připravení", string.Join("|", new[] { 1, 2, 4, 5 }.Select(n => RunPanel.Counts(party with { Size = 0, Waiting = [], Rows = Enumerable.Repeat(party.Rows[4], n).ToArray() }))) == "jde 1|jdou 2|jdou 4|jde 5", "in Czech: " + RunPanel.Counts(party)); }
        finally { Localizer.Use("en"); }
    }

    static void Opened()
    {
        var room = Room(Run(90, ["u", "k", "l", "n", "t", "x", "b"], ["b"], new() { ["u"] = "u2", ["t"] = "t1" }), members:
            [("u", [C("u1", 300), C("u2", 160, job: "Cleric")]), ("k", [C("k1", 70)]), ("l", [C("l1", 30) with { CharacterName = "L" }]), ("n", [C("n1", 50, 300, 300)]), ("t", [Unread("t1"), C("t2", 500)]), ("x", []), ("b", [])]);
        var open = Open(room);
        string[] rows = open.Players.Select(Line).ToArray();
        // 300 minutes ago is 07:00: the ticks of 10:00 and 13:00 bring Nyx 30 more. A live value that is not enough counts with the tick.
        string[] wanted = ["You|u2|Live|160||ready", "K|k1|Live|≈85||ready", "L||Live|≈45|short ≈35|", "N|n1|Offline|≈80||ready", "T|t1|Unknown|no reading||", "X||Unknown|no reading||"];
        Check(rows.SequenceEqual(wanted), "each player, live, estimated or unknown, and what they lack: " + string.Join("  ", rows));
        Check(open is { Cost: "80 Odyle per cube", Waiting: "Waiting for a place: B", CanSayCant: true, Cant: false }, "the cost and who waits: " + open);
        Check(open.Players[0].Hint == "u2 · Cleric · Lv 0 · picked for this run · live from the game: 160 Odyle now" || open.Players[0].Hint == "u2 · Cleric · picked for this run · live from the game: 160 Odyle now", "whose reading it is: " + open.Players[0].Hint);
        Check(open.Players[3].Hint == "n1 · estimated from 50 Odyle read 5h ago · ≈80 at the start by the Odyle clock, if nothing is spent", "what an estimate rests on: " + open.Players[3].Hint);
        Check(open.Players[2].Spoken.StartsWith("L · ", StringComparison.Ordinal) && open.Players[2].Spoken.EndsWith(" · short ≈35", StringComparison.Ordinal), open.Players[4].Spoken == "T · t1 · picked for this run · no reading", open.Players[5].Spoken == "X · no reading", "the row in words: " + open.Players[2].Spoken + " / " + open.Players[4].Spoken);
        // A live value the clock adds nothing to before the start is read, not estimated.
        var soon = Open(Room(Run(20, ["k", "u"], ["u"]), members: [("k", [C("k1", 70)])]));
        Check(Line(soon.Players[0]) == "K|k1|Live|70|short 10|", soon.Waiting == "Waiting for a place: you", soon.Players.Length == 1, "short by a live reading, and you waiting: " + Line(soon.Players[0]));
        Check(Open(room, named: true).Cost == "", Open(room with { Catalog = [new("Fire Temple", 0, true, 5)] }, named: true).Cost == "40 Odyle per cube (unconfirmed)", "a cost the card names already is not said twice, an unconfirmed one is");
    }

    static void Everyone()
    {
        string From(double start, params Character[] each) => Open(Room(Run(start, each.Select(c => c.Id).ToArray()), members: each.Select(c => (c.Id, new[] { c })).ToArray())).Everyone;
        string On(string at) => "Everyone can open a cube from ≈ " + DateTimeOffset.Parse(at).ToLocalTime().ToString("ddd HH:mm", Localizer.Culture);
        Check(From(20, C("a", 70), C("b", 100)) == On("2026-10-15T13:00:00Z"), From(20, C("a", 70), C("b", 50)) == On("2026-10-15T16:00:00Z"), From(20, C("b", 50), C("a", 70)) == On("2026-10-15T16:00:00Z"), "the tick that gives the last of them a cube, in any order");
        Check(From(20, C("a", 80), C("b", 100)) == "", From(20, C("a", 70), Unread("b")) == "", From(20, C("a", 70, parts: false)) == "", "nothing once everyone has one, with somebody unknown, or without a clock for one");
        // 7 days of 8 ticks of 15 are 840: a cap of 560 is reached, a cost above it never.
        var party = Party(Room(Run(20, ["a"]), members: [("a", [C("a", 10)])]));
        Check(RunReadiness.EveryoneFrom(party, now, ClockRules.Default with { Paused = true }) is null, RunReadiness.EveryoneFrom(party with { Cost = 600 }, now, null) is null, RunReadiness.EveryoneFrom(party with { Rows = [] }, now, null) is null, "a paused clock, a cost no pool reaches, and nobody");
        // The light total of the clock is the clock's own, at every hour of a week and for each state of the pool.
        foreach (var (natural, items, tick, max, cap) in new (int, int, int?, int?, int?)[] { (100, 60, null, 100, 560), (550, 0, 20, 500, null), (600, 10, null, 700, 560), (0, 5, null, null, 840) })
            for (var hour = 0; hour < 24 * 7; hour++)
                Check(OdyleClock.TotalAt(natural, items, now, now.AddHours(hour), null, tick, max, cap) == OdyleClock.Of(natural, items, now, now.AddHours(hour), null, tick, max, cap)?.Total, $"the total after {hour} h from {natural}");
        Check(OdyleClock.TotalAt(100, 0, now, now, ClockRules.Default with { Paused = true }) is null, "a paused clock has no total");
    }

    static void MissingRoles()
    {
        static string Of(ClassRole[] table, params string?[] classes) => string.Join(",", RunReadiness.Missing(classes, table));
        Check(Of(roles, "Ranger", "Ranger", "ranger") == "tank,healer", Of(roles, "TEMPLAR", "Ranger", "Ranger") == "healer", Of(roles, "Templar", "Cleric", null) == "", "the roles nobody brings, by the server's table in any case");
        Check(Of(roles, "Ranger", "Ranger") == "", Of(roles, null, null, "") == "", Of(roles, "Ranger", null, null) == "tank,healer", "not below three players, nor without a class known");
        Check(Of([], "Ranger", "Ranger", "Ranger") == "", Of([new("Cleric", "healer"), null!, new()], "Ranger", "Ranger", "Ranger") == "healer", "a role the table does not name is not missed");
        var party = Room(Run(90, ["k", "l", "n"]), members: [("k", [C("k1", 70, job: "Ranger")]), ("l", [C("l1", 90, job: "Templar")]), ("n", [])]);
        Check(Open(party).Missing == "no healer", Open(party with { ClassRoles = null }).Missing == "", "on the opened run; a server without the table says nothing");
    }

    static void Choosing()
    {
        Character[] own = [C("u1", 160), C("u2", 300, 300, 300), Unread("u3"), C("hidden", 900) with { Shared = false }];
        RoomSnapshot Of(string[] attendees, string? pick = null, string role = "reporter") => Room(Run(90, attendees, picks: pick is null ? [] : new() { ["u"] = pick }), role, members: [("u", own), ("k", [C("k1", 70)])]);
        var free = Open(Of(["k"]));
        Check(free.Choice is { Chosen: "" } choice && choice.Characters.SequenceEqual([new("", "My best · u1", "160"), new("u1", "u1", "160"), new("u2", "u2", "≈330"), new("u3", "u3", "no reading")]), "the characters shared in the room, with their Odyle for the start: " + string.Join<RunCharacter>(", ", free.Choice!.Characters));
        Check(free.Choice.Characters[2].ToString() == "u2 · ≈330", new RunCharacter("", "My best", "").ToString() == "My best", "in words for a screen reader");
        // Whichever you choose, its row says the same number with the same mark, at any start and with a tick to come.
        Character[] mixed = [C("u1", 160), C("u2", 300, 300, 300), C("u3", 70), C("u4", 10), Unread("u5")];
        foreach (var start in new double[] { 20, 90, 300, -5 })
            foreach (var id in new[] { "", "u1", "u2", "u3", "u4", "u5" })
            {
                var open = Open(Room(Run(start, ["u"], picks: id.Length > 0 ? new() { ["u"] = id } : []), members: [("u", mixed)]));
                Check(open.Choice!.Characters.Single(c => c.Id == id).Odyle == open.Players[0].Odyle && open.Choice.Chosen == id, $"{(id.Length > 0 ? id : "your best")} at {start} min: {open.Choice.Characters.Single(c => c.Id == id).Odyle} in the list, {open.Players[0].Odyle} in the row");
            }
        Check(Open(Of(["k", "u"], "u2")).Choice?.Chosen == "u2", Open(Of(["k", "u"], "hidden")).Choice?.Chosen == "", Open(Of(["k"], role: "viewer")).Choice is null, "the pick the server has, one the room no longer sees, and a viewer");
        Check(Open(Room(Run(90, ["u"]), members: [("u", own[..1])])).Choice is null, "one character is no choice");
        // Chosen for a run not joined: every refresh keeps it, and the answer names it. It counts for you at once.
        var pick = new RunPick("run1", "u2"); NextRun Next(RoomSnapshot room) => RunChip.Pick([room], "u", now)!; var before = Of(["k"]);
        Check(RunPanel.Keep(pick, Next(before), asked: false) == pick, Open(before, pick).Choice?.Chosen == "u2", RunPanel.Brings(RunPanel.With(Next(before), pick, "u"), before, Facts(before)) == "u2", RunPanel.Brings(Next(before), before, Facts(before)) == "", "a choice outlives a refresh and goes with the answer");
        // Joined: shown while it is on its way, then the server's counts, also one picked on the dashboard meanwhile.
        var asked = Of(["k", "u"], "u1"); var done = Of(["k", "u"], "u2");
        Check(RunPanel.Keep(pick, Next(asked), asked: true) == pick, Open(asked, pick).Players[1].Character == "u2", Open(asked).Players[1].Character == "u1", RunPanel.Keep(pick, Next(asked), asked: false) is null, "a change of the pick shows while it is on its way and ends with the server's");
        var best = new RunPick("run1", "");
        Check(Open(done, best).Choice?.Chosen == "", Open(done, best).Players[1].Character == "u1", "back to your best one");
        Check(RunPanel.Keep(pick with { RunId = "other" }, Next(before), false) is null, RunPanel.Keep(pick, null, true) is null, RunPanel.With(Next(asked), pick with { RunId = "other" }, "u").Run.Picks!["u"] == "u1", RunPanel.Keep(null, Next(asked), true) is null, "a choice belongs to its run");
        // A character taken out of the room meanwhile is not sent: the server would refuse it.
        Check(RunPanel.Brings(RunPanel.With(Next(before), pick with { Character = "hidden" }, "u"), before, Facts(before)) == "", "one no longer shared is not named");
    }

    static void Answers()
    {
        RunView Shown(RoomSnapshot room, bool open) => RunCard.Show(RunCard.Follow(ShownRun.None, Facts(room)), now, open);
        var full = Room(Run(90, ["a", "b", "k"], ["k"]), size: 2); var going = Room(Run(90, ["u", "k"])); var viewer = Room(Run(90, ["k"]), "viewer");
        Check(Shown(going, false).Answer == "Going ✓", Shown(going, true).Answer == "Leave", Shown(full, true) is { Answer: "Join", AnswerHint: "The run is full · join to wait for a place" }, Shown(viewer, true).CanAnswer == false, "opened, the button says what it does");
        Check(Shown(Room(Run(90, ["a", "b"]) with { Waiting = null }, size: 2), true).AnswerHint == "Go to this run", "a server without a waitlist gives a place");
        Check(Open(viewer) is { CanSayCant: false, Choice: null, Players.Length: 1 }, Open(Room(Run(90, ["k"], cant: ["u"]))) is { CanSayCant: true, Cant: true }, "a viewer only reads; an answer given shows");
        // A run you cannot come to makes room for the next one you can, unless it is the only one or open.
        var cannot = Run(30, ["k"], cant: ["u"]); var other = Run(90, ["k"]) with { Id = "run2" }; var both = Room(cannot) with { Runs = [cannot, other] };
        Check(RunChip.Pick([both], "u", now)?.Run.Id == "run2", RunChip.Pick([Room(cannot)], "u", now) is { Cant: true, Run.Id: "run1" }, RunChip.Pick([both], "u", now, "run1")?.Run.Id == "run1", "one you cannot come to goes last");
        // The opened run stays through a refresh that brings another first, and leaves with its time or when it is gone.
        var joined = Run(20, ["u"]) with { Id = "run3" }; var busier = Room(other) with { Runs = [joined, other] };
        Check(RunChip.Pick([busier], "u", now)?.Run.Id == "run3", RunCard.Follow(ShownRun.None, Facts(busier), "run2").Next?.Run.Id == "run2", RunCard.Follow(ShownRun.None, Facts(busier), "gone").Next?.Run.Id == "run3", RunChip.Pick([busier], "u", now.AddMinutes(106), "run2") is null, "no refresh swaps the run under an answer");
    }

    static void OlderServers()
    {
        // As dashboards before 0.6 (picks), 0.30 (cant) and 0.41 (waiting, classRoles) send a room: the lists are not there.
        var old = JsonSerializer.Deserialize<RoomSnapshot>("""{"room":{"id":"r1","name":"Evening","cost":40,"role":"reporter","sharing":true},"serverNow":"","members":[{"id":"m1","user":"u","role":"reporter","displayName":"U","characters":[{"id":"u1","characterName":"u1","value":160,"confirmed":true,"valid":true,"source":"packet","lastReadingAt":"2026-10-15 11:59:00.000Z","lastSeenAt":"2026-10-15 11:59:58.000Z"},{"id":"u2","characterName":"u2","value":10,"confirmed":true,"valid":true,"lastReadingAt":"2026-10-15 11:00:00.000Z"}]}],"runs":[{"id":"run1","dungeon":"Fire Temple","startsAt":"2026-10-15 13:30:00.000Z","attendees":["u","gone"]}]}""", Web)!;
        var open = Open(old); var next = RunChip.Pick([old], "u", now)!;
        Check(open is { Choice: null, CanSayCant: false, Missing: "", Waiting: "", Cost: "40 Odyle per cube", Players: [{ Name: "You", Character: "u1", Odyle: "160", Ready: true }, { Name: "Member", Odyle: "no reading" }] }, "what an old server says shows, and nothing it does not know is offered: " + open);
        Check(RunPanel.Counts(Party(old)) == "2 going · 1 ready", RunCard.Show(RunCard.Follow(ShownRun.None, Facts(old)), now) is { CanAnswer: true, Joined: true }, RunPanel.Brings(RunPanel.With(next, new("run1", "u2"), "u"), old, Facts(old)) == "", "it still counts, joins and leaves, and gets no pick");
        var bare = old with { Runs = [old.Runs![0] with { Attendees = null }] };
        Check(RunPanel.Counts(Party(bare)) == "" && Open(bare).Players.Length == 0, "a run without its players");
        // What a new one sends, as docs/api.md of the dashboard has it.
        var sent = JsonSerializer.Deserialize<RoomSnapshot>("""{"room":{"id":"r1","name":"Evening","cost":40,"role":"owner","sharing":true},"serverNow":"","members":[],"runs":[{"id":"run1","dungeon":"Fire Temple","startsAt":"2026-10-15 13:30:00.000Z","attendees":["a"],"picks":{},"cant":["u"],"invited":["b"],"waiting":[],"called":false}],"catalog":[{"name":"Fire Temple","cost":80,"partySize":5}],"classRoles":[{"class":"Templar","role":"tank"}]}""", Web)!;
        Check(sent is { Runs: [{ Cant: ["u"], Picks.Count: 0 }], Catalog: [{ PartySize: 5 }], ClassRoles: [{ Class: "Templar", Role: "tank" }] }, "the fields as the server sends them");
    }

    // Two joined runs in two rooms: what becomes of the one the card does not show is told too.
    static void Watched()
    {
        PlannedRun fire = Run(50, ["u", "k"]), cave = Run(200, ["k", "u"], ["u"]) with { Id = "run2", Dungeon = "Ice Cave" }, days = Run(60 * 50, ["u"]) with { Id = "run3", Dungeon = "Sky Tower" };
        RoomSnapshot first = Room(fire), second = Room(cave) with { Room = first.Room with { Id = "r2", Name = "Weekend" }, Runs = [cave, days] };
        var held = RunCard.Follow(ShownRun.None, Facts(first, second));
        static string Told(ShownRun run) => RunCard.Show(run, now).Notice;
        Check(held is { Next.Run.Id: "run1", Joined.Length: 3, Notices: [] } && Told(held) == "", "every joined run is held, the soonest shows");
        var cancelled = RunCard.Follow(held, Facts(first, second with { Runs = [days] }));
        Check(cancelled.Next?.Run.Id == "run1" && Told(cancelled).StartsWith("Ice Cave at ", StringComparison.Ordinal) && Told(cancelled).EndsWith(" was cancelled", StringComparison.Ordinal), "one you waited for, cancelled behind the shown one: " + Told(cancelled));
        var moved = RunCard.Follow(held, Facts(first, second with { Runs = [cave with { StartsAt = At(260) }, days] }));
        Check(moved.Next?.Run.Id == "run1" && Told(moved).StartsWith("Ice Cave moved to ", StringComparison.Ordinal), "moved: " + Told(moved));
        // One beyond the day the card looks ahead names its day.
        var later = Told(RunCard.Follow(held, Facts(first, second with { Runs = [cave] })));
        Check(later == $"Sky Tower on {now.AddMinutes(3000).ToLocalTime().DateTime.ToString("ddd d MMM HH:mm", Localizer.Culture)} was cancelled", "days ahead: " + later);
        // Two at once, and a later word on one run replaces the earlier.
        var both = RunCard.Follow(held, Facts(first with { Runs = [] }, second with { Runs = [days] }));
        Check(both.Next is null && Told(both).Split('\n').Length == 2, "both cancelled: " + Told(both));
        var after = RunCard.Follow(moved, Facts(first, second with { Runs = [days] }));
        Check(after.Notices is [{ RunId: "run2", Text: var last }] && last.EndsWith(" was cancelled", StringComparison.Ordinal), "moved, then cancelled: " + Told(after));
        // The rules of a cancellation (#122) hold for each: a room lost or without runs says nothing, nor does one you left.
        Check(Told(RunCard.Follow(held, Facts(first))) == "", Told(RunCard.Follow(held, Facts(first, second with { Runs = [], Room = second.Room with { Features = new(Runs: false) } }))) == "", Told(RunCard.Follow(RunCard.Follow(held, Facts(first, second with { Runs = [cave with { Attendees = ["k"], Waiting = [] }, days] })), Facts(first, second with { Runs = [days] }))) == "", "access lost, runs turned off, and left before it was cancelled");
        // Between two snapshots nothing is asked again: the held runs stay, and only the next one follows the clock.
        var ticked = RunCard.Follow(held, Facts(first, second) with { Now = now.AddMinutes(70) }, news: false);
        Check(ticked.Next?.Run.Id == "run2" && ReferenceEquals(ticked.Joined, held.Joined) && ReferenceEquals(ticked.Notices, held.Notices), "a second passing");
    }
}
