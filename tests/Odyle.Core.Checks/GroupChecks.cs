using System.Buffers.Binary;
using System.Net;
using System.Text;
using System.Text.Json;
using K4os.Compression.LZ4;
using Odyle.Core;

// Parties and forces: the own party's roster (00 92) and end (1F 92), the own force's roster (02 96),
// a player leaving it (22 96) and its end (2E 96), read only for the own entity, what the tracker
// keeps of them, the other members' names (Teammates), and the wire contracts of POST
// /api/odyle/game-group and /api/odyle/teammates. Synthetic frames in the
// layouts seen on Global, never captures. Then the bands the lists show (GameBands), the same
// cases as the dashboard's tests/party.test.cjs.
static class GroupChecks
{
    const ulong Own = 606, Mate = 5069, OwnCharacter = 0x0900_0000_0003_6c9a, MateCharacter = 0x090e_0000_0003_b300;
    static readonly byte[] PartyKey = [0xba, 0x0b, 0x06, 0x00, 0xb2, 0xdf, 0xf7, 0x23], ForceKey = [0x59, 0x1a, 0x00, 0x00, 0xb2, 0xdf, 0xf7, 0x23];
    const string Party = "ba0b0600b2dff723", Force = "591a0000b2dff723";
    public static async Task Run()
    {
        Frames();
        Teammates();
        Tracking();
        await Wire();
        Bands();
        Console.WriteLine("Party and force frame, tracking, wire and band checks passed.");
    }
    static void Bands()
    {
        // Rows as the lists hand them over: the player and the group (null unless live). A shape
        // lists the rows in order, a band's as player:party/force.
        (string, GameGroup?) P(string player, string? party = null, string? force = null) => (player, party is null && force is null ? null : new GameGroup(party, force));
        (Band Own, ((string, GameGroup?) Item, Band Band)[] Rows) Arrange(GameGroup? own, params (string, GameGroup?)[] rows) => GameBands.Arrange(rows, r => r, "me", own);
        string Shape((Band Own, ((string, GameGroup?) Item, Band Band)[] Rows) arranged) => string.Join(" ", arranged.Rows.Select(r => r.Item.Item1 + (r.Band.Any ? $":{r.Band.Party}/{r.Band.Force}" : "")));
        // Two players of one party, a third of the same force in another party, one outside both.
        (string, GameGroup?)[] room = [P("Anna", "p1", "f1"), P("Bram"), P("Cleo", "p1", "f1"), P("Dax", "p2", "f1")];
        Check(Shape(Arrange(null, room)) == "Anna:p1/f1 Cleo:p1/f1 Dax:/f1 Bram", "a party stands together inside its force, the force's other players after it");
        Check(Shape(Arrange(null, room[1], room[3], room[0], room[2])) == "Bram Dax:/f1 Anna:p1/f1 Cleo:p1/f1", "a band takes the place of its first row");
        Check(Shape(Arrange(null, room[..3])) == "Anna:p1/ Cleo:p1/ Bram", Shape(Arrange(null, room[0], room[1])) == "Anna Bram", "a force whose players all share one party is that party; one player alone makes no band");
        Check(Shape(Arrange(null, P("Anna", "p1"), P("Cleo", "p1", "f1"), P("Dax", force: "f1"))) == "Anna:p1/f1 Cleo:p1/f1 Dax:/f1", "a party without a force yet takes the force one of its players reported");
        Check(Shape(Arrange(null, P("Anna", "p1"), P("Cleo"), P("Cleo", "p1"))) == "Anna:p1/ Cleo:p1/ Cleo" && Shape(Arrange(null, P("Cleo", "p1"), P("Cleo", "p2"), P("Anna", "p2"))) == "Cleo Cleo Anna",
            "a player's first row with a group speaks for them");
        // You count as listed first: your band leads, and says it is yours.
        var yours = Arrange(new("p1", "f1"), P("Bram"), P("Zed", "p9"), P("Anna", "p1", "f1"), P("Dax", "p2", "f1"));
        Check(Shape(yours) == "Anna:p1/f1 Dax:/f1 Bram Zed" && yours.Own == new Band("p1", "f1", true, true) && yours.Rows[0].Band is { YourParty: true, YourForce: true } && yours.Rows[1].Band is { YourParty: false, YourForce: true },
            "your party and force come first and are marked yours");
        var others = Arrange(new("p1"), P("Bram"), P("Tor", "p3"), P("Vex", "p3"));
        Check(Shape(others) == "Bram Tor:p3/ Vex:p3/", others.Own == Band.None, !others.Rows[1].Band.YourParty, "others' party is a band that is not yours");
        Check(Shape(Arrange(null, P("me", "p1"), P("Anna", "p1"))) == "me Anna", Arrange(null).Rows.Length == 0, "your own rows never speak for you");
        // The lists frame them: a force around its parties and its other players, a party around its players (* yours).
        string Frames(Nested<(string, GameGroup?)>[] nested) => string.Join(" ", nested.Select(n => n.IsBand ? $"{n.Kind}{(n.Yours ? "*" : "")}[{Frames(n.Children!)}]" : n.Item.Item1));
        var framed = GameBands.Nest(Arrange(null, room).Rows);
        Check(Frames(framed) == "force[party[Anna Cleo] Dax] Bram", framed[0].Rows == 3, framed[1].Rows == 1, "a party's frame sits inside its force's, with the force's other players");
        Check(Frames(GameBands.Nest(yours.Rows)) == "force*[party*[Anna] Dax] Bram Zed" && Frames(GameBands.Nest(others.Rows)) == "Bram party[Tor Vex]" && GameBands.Nest(Arrange(null).Rows).Length == 0,
            "your frames lead and say so; others' parties are framed too");
        // The character's gameGroup as room snapshots and realtime news carry it.
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Check(JsonSerializer.Deserialize<Character>("""{"id":"c","user":"u","characterName":"A","server":"S","region":"GLOBAL_EU","value":1,"confirmed":true,"valid":true,"lastReadingAt":"","gameGroup":{"party":"ab","at":"2026-10-28 12:00:00.000Z"}}""", json)!.GameGroup == new GameGroup("ab", null, "2026-10-28 12:00:00.000Z")
            && JsonSerializer.Deserialize<Character>("""{"id":"c","user":"u","characterName":"A","server":"S","region":"GLOBAL_EU","value":1,"confirmed":true,"valid":true,"lastReadingAt":"","gameGroup":null}""", json)!.GameGroup is null, "a character's gameGroup is read");
        // Compact mode across your rooms: only live characters count, your own from any of your characters.
        var moment = DateTimeOffset.Parse("2026-10-28T12:00:00Z"); string Ago(int seconds) => moment.AddSeconds(-seconds).ToString("yyyy-MM-dd HH:mm:ss.fffZ");
        Character Seen(string id, string user, int value, int seconds, GameGroup? group = null) => new(id, user, id, "Lumiel", "GLOBAL_EU", value, true, true, Ago(600), Ago(seconds), "packet", GameGroup: group);
        RoomMember Member(string user, params Character[] characters) => new(user + "-m", user, "reporter", user, characters);
        RoomSnapshot Room(string id, params RoomMember[] members) => new(new Room(id, id, 40, "reporter", true), members, Ago(0));
        var rooms = new[] { Room("r1", Member("u", Seen("Hero", "u", 300, 5, new("p1", "f1")) with { Shared = false }), Member("l", Seen("Lumina", "l", 180, 5, new("p1", "f1"))), Member("z", Seen("Zed", "z", 900, 5))),
            Room("r2", Member("n", Seen("Nyx", "n", 90, 10, new("p2", "f1"))), Member("k", Seen("Kael", "k", 500, 60, new("p1", "f1")))) };
        var (mates, _, own) = CompactStrip.Mates(rooms, "u", moment, 40);
        Check(mates.Select(m => (m.Name, m.Band.Party, m.Band.Force)).SequenceEqual([("Lumina", "p1", "f1"), ("Nyx", "", "f1"), ("Zed", "", ""), ("Kael", "", "")]) && own == new Band("p1", "f1", true, true),
            "compact mode puts your party and force first across your rooms; a stale character's group says nothing");
        Check(CompactStrip.Mates(rooms, "u", moment.AddHours(3), 40) is { Own.Any: false }, GameBands.Own(rooms, "u", moment.AddHours(3)) is null, "without a live character you are in no band");
    }
    static void Frames()
    {
        var decoder = new OdyleDecoder(); var seen = new List<GameGroupEvent>(); var order = new List<string>();
        decoder.GroupObserved += e => { seen.Add(e); order.Add("group"); }; decoder.IdentityObserved += _ => order.Add("identity");
        // A roster before the own identity waits for it, and comes before the name.
        decoder.Feed(Frame(PartyRoster(0, (Mate, MateCharacter, "Mate"), (Own, OwnCharacter, "Hero"))));
        Check(seen.Count == 0, "a roster before the own identity waits");
        decoder.Feed(Frame(Identity(Own, "Hero")));
        Check(seen.Single() == new GameGroupEvent(GroupChange.Party, Party, OwnCharacter, Own), order.SequenceEqual(["group", "identity"]), "the held roster is read once the own id is known, before the name");
        // A roster of the updates' layout (flag 08 and a block before the members), and one inside a bundle.
        decoder.Feed(Frame(PartyRoster(8, (Own, OwnCharacter, "Hero"))));
        Check(seen.Last() == new GameGroupEvent(GroupChange.Party, Party, OwnCharacter, Own), "an updated roster is read");
        decoder.Feed(Frame(Bundle(Frame(ForceRoster((Mate, MateCharacter, "Mate"), (Own, OwnCharacter, "Hero"))))));
        Check(seen.Last() == new GameGroupEvent(GroupChange.Force, Force, OwnCharacter, Own), "a force roster inside a bundle is read");
        decoder.Feed(Frame([0x22, 0x96, .. U64(MateCharacter), .. PartyKey, 4]));
        Check(seen.Last() == new GameGroupEvent(GroupChange.ForceLeft, Party, MateCharacter), "a player leaving the force");
        decoder.Feed(Frame([0x2e, 0x96, .. ForceKey, 3]));
        Check(seen.Last() == new GameGroupEvent(GroupChange.ForceEnded, Force), "the force ended");
        decoder.Feed(Frame([0x1f, 0x92, 3]));
        Check(seen.Last() == new GameGroupEvent(GroupChange.PartyEnded), "the party ended");
        // Rosters without the own entity, or without its entry's layout, and odd lengths are ignored.
        var count = seen.Count;
        foreach (var odd in new byte[][]
        {
            PartyRoster(0, (Mate, MateCharacter, "Mate")), ForceRoster((Mate, MateCharacter, "Mate")),
            [.. PartyRoster(0, (Own, OwnCharacter, "Hero"))[..3], .. new byte[8], .. PartyRoster(0, (Own, OwnCharacter, "Hero"))[11..]],
            PartyRoster(0, (Own, OwnCharacter, "Hero"), guid: "not-a-guid-at-all-but-thirty-six-lon"),
            PartyRoster(0, (Own, OwnCharacter, "Hero"))[..60],
            [0x1f, 0x92], [0x1f, 0x92, 3, 0], [0x22, 0x96, .. U64(OwnCharacter), .. PartyKey], [0x2e, 0x96, .. ForceKey], [0x2e, 0x96, .. ForceKey, 3, 0],
            [0x07, 0x92, 0x34, 0x19, 0x00, 0x09, 0x04, .. "Mate"u8], [0x1c, 0x92, .. U64(MateCharacter), .. new byte[40]],
        })
        {
            decoder.Feed(Frame(odd));
        }
        Check(seen.Count == count, "rosters without the own entity, other party messages and odd lengths are ignored");
        // Random bodies behind these opcodes never throw.
        var random = new Random(11);
        for (var i = 0; i < 3000; i++)
        {
            var body = new byte[random.Next(0, 200)]; random.NextBytes(body);
            byte[] opcode = (i % 5) switch { 0 => [0x00, 0x92], 1 => [0x02, 0x96], 2 => [0x1f, 0x92], 3 => [0x22, 0x96], _ => [0x2e, 0x96] };
            GameGroups.Read([.. opcode, .. body], Own);
        }
        // Another connection starts unknown: its first roster waits for its own identity again.
        var next = new OdyleDecoder(); var later = new List<GameGroupEvent>(); next.GroupObserved += later.Add;
        next.Feed(Frame(PartyRoster(0, (Own, OwnCharacter, "Hero")))); next.Feed(Frame(Identity(Mate, "Mate")));
        Check(later.Count == 0, "a held roster without the entity the game then names is dropped");
    }
    // The other members' names of the own rosters, nothing else of them, for the armory's scout.
    static void Teammates()
    {
        const ulong Third = 7070, ThirdCharacter = 0x090e_0000_0004_0001;
        var decoder = new OdyleDecoder(); var names = new List<IReadOnlyList<string>>(); var groups = 0;
        decoder.GroupObserved += _ => groups++; decoder.TeammatesObserved += names.Add;
        // A held roster gives its names once the own identity is known, after the group.
        decoder.Feed(Frame(PartyRoster(0, (Mate, MateCharacter, "Mate"), (Own, OwnCharacter, "Hero"))));
        Check(names.Count == 0, "a roster before the own identity names nobody yet");
        decoder.Feed(Frame(Identity(Own, "Hero")));
        Check(groups == 1, names.Single().SequenceEqual(["Mate"]), "the held roster names the other member, not the own character");
        // A force roster names every other member once, whatever the case; a roster with the own
        // character alone names nobody.
        decoder.Feed(Frame(ForceRoster((Mate, MateCharacter, "Mate"), (Own, OwnCharacter, "Hero"), (Third, ThirdCharacter, "Ållan"), (Third + 1, ThirdCharacter + 1, "MATE"))));
        Check(names.Last().SequenceEqual(["Mate", "Ållan"]), "a force roster names the others once each");
        decoder.Feed(Frame(PartyRoster(8, (Own, OwnCharacter, "Hero"))));
        Check(names.Count == 2, groups == 3, "a roster of the own character alone names nobody");
        // Names that are not character names, and rosters without the own entity, give none.
        decoder.Feed(Frame(PartyRoster(0, (Mate, MateCharacter, "Ma te"), (Own, OwnCharacter, "Hero"))));
        decoder.Feed(Frame(PartyRoster(0, (Mate, MateCharacter, "1234"), (Own, OwnCharacter, "Hero"))));
        decoder.Feed(Frame(PartyRoster(0, (Mate, MateCharacter, "Mate"), (Third, ThirdCharacter, "Ållan"))));
        Check(names.Count == 2, "odd names and others' rosters name nobody");
        Check(GameGroups.Teammates(PartyRoster(0, (Mate, MateCharacter, "Mate"), (Own, OwnCharacter, "Hero")), null).Count == 0
            && GameGroups.Teammates([0x1f, 0x92, 3], Own).Count == 0, "without the own id, or for another message, no names");
        // A name cut short by the frame's end is left out; random bodies never throw.
        var cut = PartyRoster(0, (Own, OwnCharacter, "Hero"), (Mate, MateCharacter, "Mate"));
        Check(GameGroups.Teammates(cut[..^(cut.Length - Array.LastIndexOf(cut, (byte)'M') - 2)], Own).Count == 0, "a name cut short is left out");
        var random = new Random(12);
        for (var i = 0; i < 3000; i++)
        {
            var body = new byte[random.Next(0, 300)]; random.NextBytes(body);
            GameGroups.Teammates([.. (i % 2 == 0 ? new byte[] { 0x00, 0x92 } : [0x02, 0x96]), .. body], Own);
        }
        // At most as many names as the server takes in one request.
        var crowd = Enumerable.Range(0, 60).Select(n => ((ulong)(9000 + n), (ulong)(0x0900_0000_0005_0000 + n), "P" + new string((char)('a' + n % 26), 1) + (char)('a' + n / 26))).ToArray();
        byte[] big = [0x02, 0x96, 0, .. ForceKey, .. U64(OwnCharacter), 0, 20, 0, 0, 0, 2, 1, 0, 1, .. PartyKey, 1, 5, 0, 0, 0, 3, 61,
            .. Member(1, Own, OwnCharacter, "Hero", null), .. crowd.SelectMany((m, i) => Member((byte)(i + 2), m.Item1, m.Item2, m.Item3, null))];
        Check(GameGroups.Teammates(big, Own).Count == GameGroups.TeammatesLimit, "at most 48 names");
        // The decoder hands over the event it read instead of reading the roster again: the same names.
        var force = ForceRoster((Mate, MateCharacter, "Mate"), (Own, OwnCharacter, "Hero"), (Third, ThirdCharacter, "Ållan"));
        Check(GameGroups.TeammatesOf(force, GameGroups.Read(force, Own)!).SequenceEqual(GameGroups.Teammates(force, Own)), GameGroups.TeammatesOf(big, GameGroups.Read(big, Own)!).Count == GameGroups.TeammatesLimit,
            GameGroups.TeammatesOf([0x1f, 0x92, 3], GameGroups.Read([0x1f, 0x92, 3], Own)!).Count == 0, "names from the event the decoder read match a fresh read");
    }
    static void Tracking()
    {
        var tracker = new GroupTracker(); var at = DateTimeOffset.UnixEpoch.AddDays(20000);
        Check(tracker.Observe(new(GroupChange.Party, Party, OwnCharacter, Own), at), tracker is { Party: Party, Force: "", Owner: Own }, "a party roster sets the party");
        Check(!tracker.Observe(new(GroupChange.Party, Party, OwnCharacter, Own), at), "the same party again is no change");
        Check(tracker.Observe(new(GroupChange.Force, Force, OwnCharacter, Own), at), tracker is { Party: Party, Force: Force }, "a force roster sets the force");
        Check(!tracker.Observe(new(GroupChange.ForceLeft, Party, MateCharacter), at), tracker.Force == Force, "another player leaving changes nothing");
        Check(!tracker.Observe(new(GroupChange.ForceEnded, "0000000000000001"), at), tracker.Force == Force, "another force ending changes nothing");
        Check(tracker.Observe(new(GroupChange.ForceLeft, Party, OwnCharacter), at), tracker is { Party: Party, Force: "" }, "leaving the force clears it");
        tracker.Observe(new(GroupChange.Force, Force, OwnCharacter, Own), at);
        Check(tracker.Observe(new(GroupChange.ForceEnded, Force), at), tracker is { Party: Party, Force: "" }, "the force ending clears it");
        tracker.Observe(new(GroupChange.Force, Force, OwnCharacter, Own), at);
        Check(tracker.Observe(new(GroupChange.PartyEnded), at), tracker is { Party: "", Force: "" }, "leaving the party leaves the force too");
        Check(!tracker.Observe(new(GroupChange.PartyEnded), at), "ending no party is no change");
        // The rosters belong to the entity they listed.
        tracker.Observe(new(GroupChange.Party, Party, OwnCharacter, Own), at);
        tracker.Named(Own, at); Check(tracker.Party == Party, "naming the same entity keeps its party");
        tracker.Named(Mate, at); Check(tracker is { Party: "", Force: "", Owner: 0 }, "naming another entity forgets the party");
        tracker.Observe(new(GroupChange.Party, Party, OwnCharacter, Own), at); tracker.Observe(new(GroupChange.Force, Force, OwnCharacter, Own), at);
        Check(tracker.Observe(new(GroupChange.Party, "1122334455667788", MateCharacter, Mate), at), tracker is { Party: "1122334455667788", Force: "", Owner: Mate }, "another entity's roster starts over");
        // A name handled after a slow request does not forget the next character's roster, which came after it.
        tracker.Named(Own, at.AddSeconds(-1)); Check(tracker is { Party: "1122334455667788", Owner: Mate }, "a roster that came after a name stays for its own character");
        tracker.Reset(); Check(tracker is { Party: "", Force: "", Owner: 0, Member: 0 }, "a reset forgets everything");
        // A restart of the app hands them to the next start (Restore): they hold until a roster, an end or another
        // entity says otherwise, and never replace what this start read itself.
        var restored = new GroupTracker();
        Check(restored.Restore(Party, Force, Own, OwnCharacter), restored is { Party: Party, Force: Force, Owner: Own, Member: OwnCharacter }, "a restart's party and force are restored");
        restored.Named(Own, at); Check(restored is { Party: Party, Force: Force }, "naming the same entity keeps them");
        Check(restored.Observe(new(GroupChange.ForceLeft, Party, OwnCharacter), at), restored is { Party: Party, Force: "" }, "the own character leaving the force is still known by its id");
        Check(restored.Observe(new(GroupChange.Force, Force, OwnCharacter, Own), at), restored is { Party: Party, Force: Force }, "a roster of the same entity adds to them");
        restored.Named(Mate, at); Check(restored is { Party: "", Force: "", Owner: 0 }, "another entity forgets them");
        Check(!restored.Restore("", "", Own, OwnCharacter), !restored.Restore("BA0B0600B2DFF723", "", Own, OwnCharacter), !restored.Restore(Party, "short", Own, OwnCharacter), !restored.Restore(Party, Force, 0, OwnCharacter),
            "no group, ids not in the roster's form or no entity restore nothing");
        Check(restored is { Party: "", Force: "", Owner: 0 }, "and leave the tracker as it was");
        restored.Observe(new(GroupChange.Party, "1122334455667788", OwnCharacter, Own), at);
        Check(!restored.Restore(Party, Force, Own, OwnCharacter), restored is { Party: "1122334455667788", Force: "" }, "a roster this start read wins over the hand-over");
    }
    static async Task Wire()
    {
        var requests = new List<(string Route, string Body)>(); var status = HttpStatusCode.OK; var message = ""; var answer = """{"serverNow":"x"}""";
        using var api = new PartyApi("https://party.example", "token", null, new Stub(async request =>
        {
            requests.Add((request.RequestUri!.AbsolutePath, await request.Content!.ReadAsStringAsync()));
            var body = status == HttpStatusCode.OK ? answer : JsonSerializer.Serialize(new { message });
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }));
        await api.GameGroupAsync("s", "c", Party, Force);
        using (var sent = JsonDocument.Parse(requests.Single().Body))
        {
            var root = sent.RootElement;
            Check(requests.Single().Route == "/api/odyle/game-group" && root.GetProperty("sessionId").GetString() == "s" && root.GetProperty("characterId").GetString() == "c"
                && root.GetProperty("adapter").GetString() == "global-group-v1" && root.GetProperty("party").GetString() == Party && root.GetProperty("force").GetString() == Force, "the party and force wire contract");
        }
        await api.GameGroupAsync("s", "c", "", "");
        using (var sent = JsonDocument.Parse(requests.Last().Body)) Check(sent.RootElement.GetProperty("party").ValueKind == JsonValueKind.Null, sent.RootElement.GetProperty("force").ValueKind == JsonValueKind.Null, "outside a party and force both are null");
        // An older backend answers without `shared`: the names were taken (#81).
        Check(await api.TeammatesAsync("s", "c", ["Mate", "Ållan"]), "an answer without shared means the names were taken");
        answer = """{"shared":true,"queued":2,"serverNow":"x"}""";
        Check(await api.TeammatesAsync("s", "c", ["Mate"]), "shared: true means the names were taken");
        answer = """{"shared":false}""";
        Check(!await api.TeammatesAsync("s", "c", ["Mate"]), "shared: false means the account turned the names off");
        answer = """{"serverNow":"x"}""";
        // The account switch in the session and heartbeat answers: absent (older backends) means on.
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Check(JsonSerializer.Deserialize<PublisherSession>("""{"sessionId":"s","sequence":0,"shareTeammates":false}""", web) is { ShareTeammates: false }
            && JsonSerializer.Deserialize<PublisherSession>("""{"sessionId":"s","sequence":0}""", web) is { ShareTeammates: null }
            && JsonSerializer.Deserialize<HeartbeatResponse>("""{"serverNow":"x","shareTeammates":true}""", web) is { ShareTeammates: true }
            && JsonSerializer.Deserialize<HeartbeatResponse>("""{"serverNow":"x"}""", web) is { ShareTeammates: null }, "shareTeammates in the session and heartbeat answers");
        await api.TeammatesAsync("s", "c", ["Mate", "Ållan"]);
        using (var sent = JsonDocument.Parse(requests.Last().Body))
        {
            var root = sent.RootElement;
            Check(requests.Last().Route == "/api/odyle/teammates" && root.GetProperty("sessionId").GetString() == "s" && root.GetProperty("characterId").GetString() == "c"
                && root.GetProperty("adapter").GetString() == "global-teammates-v1" && root.GetProperty("names").EnumerateArray().Select(n => n.GetString()).SequenceEqual(["Mate", "Ållan"])
                && root.EnumerateObject().Count() == 4, "the teammates wire contract: the names and nothing else of them");
        }
        status = HttpStatusCode.BadRequest; message = PartyApi.GroupAdapterRefused;
        try { await api.GameGroupAsync("s", "c", Party, ""); throw new Exception("Group check failed: a refused adapter was accepted."); }
        catch (HttpRequestException error) when (error.StatusCode == HttpStatusCode.BadRequest && error.Message == PartyApi.GroupAdapterRefused) { }
        message = PartyApi.TeammateAdapterRefused;
        try { await api.TeammatesAsync("s", "c", ["Mate"]); throw new Exception("Group check failed: a refused teammate adapter was accepted."); }
        catch (HttpRequestException error) when (error.StatusCode == HttpStatusCode.BadRequest && error.Message == PartyApi.TeammateAdapterRefused) { }
    }
    sealed class Stub(Func<HttpRequestMessage, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => answer(request);
    }
    // 00 92: u8 flags, the party's id, the leader's character id, u32 size, 4 bytes, with flag 08 a
    // 121-byte block, u8 count, the members, then a tail.
    static byte[] PartyRoster(byte flag, (ulong Entity, ulong Character, string Name) first, (ulong Entity, ulong Character, string Name)? second = null, string? guid = null)
    {
        (ulong Entity, ulong Character, string Name)[] members = second is { } other ? [first, other] : [first];
        byte[] block = (flag & 8) != 0 ? [5, .. new byte[120]] : [];
        return [0x00, 0x92, flag, .. PartyKey, .. U64(members[0].Character), 5, 0, 0, 0, 2, 1, 0, 2, .. block, (byte)members.Length,
            .. members.SelectMany((m, i) => Member((byte)(i + 1), m.Entity, m.Character, m.Name, guid)), 1, 4];
    }
    // 02 96: u8 flags, the force's id, the leader's character id, a byte, u32 size, 4 bytes, the
    // party's id, its number, u32 size, a byte, u8 count, the members.
    static byte[] ForceRoster(params (ulong Entity, ulong Character, string Name)[] members) =>
        [0x02, 0x96, 0, .. ForceKey, .. U64(members[0].Character), 0, 20, 0, 0, 0, 2, 1, 0, 1, .. PartyKey, 1, 5, 0, 0, 0, 3, (byte)members.Length,
            .. members.SelectMany((m, i) => Member((byte)(i + 1), m.Entity, m.Character, m.Name, null))];
    // u8 mask, u8 slot, u32 entity, 4 bytes, the account GUID (u8 36 + 36 characters), u64 character id, the name, then the rest.
    static byte[] Member(byte slot, ulong entity, ulong character, string name, string? guid)
    {
        var id = Encoding.ASCII.GetBytes(guid ?? $"{entity:X8}-0000-4000-8000-{character:X12}"[..36]); var text = Encoding.UTF8.GetBytes(name);
        var entityBytes = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(entityBytes, (uint)entity);
        return [3, slot, .. entityBytes, 0, 9, 0, 9, 36, .. id, .. U64(character), (byte)text.Length, .. text, 24, 0, 0, 0, .. new byte[24], 7, 6, .. "Legion"u8, 2, 0, 0, 0];
    }
    static byte[] U64(ulong value) { var b = new byte[8]; BinaryPrimitives.WriteUInt64LittleEndian(b, value); return b; }
}
