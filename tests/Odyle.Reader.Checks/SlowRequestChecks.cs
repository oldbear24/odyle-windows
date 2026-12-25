using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Windows.Threading;
using Odyle.Core;
using Odyle.Reader;

// The game's messages against the app's own requests: the game goes on while a request holds the operations lock, so a
// name, a switch and the next character's snapshot can wait together. Driven through the capture's events, as the
// reader hears them.
static partial class ReaderChecks
{
    // One event of a capture, and everything the window queued for it.
    static async Task Raise(PacketCapture capture, string name, params object[] args)
    {
        ((Delegate?)typeof(PacketCapture).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(capture))!.DynamicInvoke(args);
        await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
    }
    // A reader as the app starts it, with its capture's events wired but no Npcap.
    static async Task<PacketCapture> StartInertReader(MainWindow window)
    {
        var probe = Npcap.Probe; Npcap.Probe = () => true; Field("startCapture").SetValue(window, (Action<PacketCapture>)(_ => { }));
        try { await (Task)Call(window, "StartReaderAsync")!; } finally { Npcap.Probe = probe; }
        return (PacketCapture)Field("capture").GetValue(window)!;
    }
    // Two characters' server: what was sent for whom, and a character request that can be held or failed.
    sealed class TwoCharacters : HttpMessageHandler
    {
        public readonly List<string> Sent = [], Counts = [], Groups = [], Places = [];
        public TaskCompletionSource? Hold;
        public HttpStatusCode Character = HttpStatusCode.OK;
        public int CharacterRequests;
        private readonly Dictionary<string, int> values = new() { ["a"] = 300, ["b"] = 500 };
        private string Saved(string id) => $$"""{"id":"{{id}}","user":"u","characterName":"{{(id == "a" ? "Ayla" : "Bram")}}","server":"Lumiel","region":"GLOBAL_EU","value":{{values[id]}},"confirmed":true,"valid":true,"lastReadingAt":"2026-12-20 12:00:00.000Z"}""";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(token); var route = request.RequestUri!.AbsolutePath;
            var root = body.StartsWith('{') ? JsonDocument.Parse(body).RootElement : default;
            string Id() => root.TryGetProperty("characterId", out var id) && id.GetString() is { Length: > 0 } known ? known : body.Contains("Bram", StringComparison.Ordinal) ? "b" : "a";
            switch (route)
            {
                case "/api/odyle/character":
                    CharacterRequests++;
                    if (Hold is { } wait) await wait.Task;
                    return Character == HttpStatusCode.OK ? Json(Character, $$"""{"character":{{Saved(Id())}}}""") : Json(Character, """{"status":502,"message":"Bad gateway."}""");
                case "/api/odyle/report":
                    values[Id()] = root.GetProperty("value").GetInt32(); Sent.Add(Id() + " " + values[Id()]);
                    return Json(HttpStatusCode.OK, $$"""{"character":{{Saved(Id())}}}""");
                case "/api/odyle/keys": Counts.Add(Id() + " " + root.GetProperty("keys").GetRawText()); return Json(HttpStatusCode.OK, "{}");
                case "/api/odyle/game-group": Groups.Add(Id() + " " + root.GetProperty("party").GetString()); return Json(HttpStatusCode.OK, "{}");
                case "/api/odyle/location": Places.Add(Id() + " " + root.GetProperty("map").GetInt32()); return Json(HttpStatusCode.OK, """{"shared":true}""");
                case "/api/odyle/no-odyle": Sent.Add(Id() + " none"); return Json(HttpStatusCode.OK, "{}");
                case "/api/collections/characters/records": return Json(HttpStatusCode.OK, $$"""{"items":[{{Saved("a")}},{{Saved("b")}}]}""");
                case "/api/odyle/rooms": return Json(HttpStatusCode.OK, """{"rooms":[],"odylePerCube":40,"announcement":null}""");
                case "/api/odyle/session": return Json(HttpStatusCode.OK, """{"sessionId":"s1","sequence":0}""");
                default: return Json(HttpStatusCode.OK, "{}");
            }
        }
    }
    static readonly GameIdentity Ayla = new(1, "Ayla", 2304, "Lumiel", "GLOBAL_EU"), Bram = new(2, "Bram", 2304, "Lumiel", "GLOBAL_EU");
    static PacketCandidate Loaded(int total) => new(total, OdyleDecoder.Version, CandidateSource.Snapshot) { Base = 0, Bonus = total };
    static PacketCandidate Changed(int total) => new(total, OdyleDecoder.Version, CandidateSource.Update) { Base = 0, Bonus = total };
    // The wall clock set back: every time of day the attribution remembers is that much ahead of it.
    static void ClockBack(MainWindow window, TimeSpan by) => window.Attribution.LatestAt += by;
    static async Task SlowRequestScenario(MainWindow window)
    {
        var server = new TwoCharacters(); var keysDelay = (DispatcherTimer)Field("keysDelay").GetValue(window)!; var publishDelay = (DispatcherTimer)Field("publishDelay").GetValue(window)!;
        window.Link.Api = new PartyApi("https://party.example", "token", null, server); window.Link.SessionId = "s1"; window.Link.LastTick = window.Link.TokenRenewedAt = DateTimeOffset.UtcNow;
        Field("accountId").SetValue(window, "u"); await (Task)Call(window, "ReloadAsync")!;
        var capture = await StartInertReader(window);
        // A request that holds the operations lock while the game goes on.
        TaskCompletionSource Busy() { var gate = new TaskCompletionSource(); _ = (Task)Call(window, "ExecuteAsync", (Func<Task>)(() => gate.Task), true)!; return gate; }
        async Task Settled() { await Until(() => ((SemaphoreSlim)Field("operations").GetValue(window)!).CurrentCount == 1, 200); await Task.Delay(60); }
        string Sent() => string.Join(", ", server.Sent);
        // The game's own time goes on without waiting for it.
        var later = TimeSpan.Zero; Moments.Source = () => Moments.SinceStart() + later; void Later(double seconds) => later += TimeSpan.FromSeconds(seconds);
        async Task Load(int map) => await Raise(capture, "LocationObserved", new GameLocation(map, 10, 20, 30, 0, GameLocation.Load));
        Conn(window).ShareLocation = true;
        // Bram enters the world: the snapshot, its counts and the world load, before the game names him.
        async Task Enter(int odyle, int keys, int map) { await Raise(capture, "Candidate", Loaded(odyle)); await Raise(capture, "KeysObserved", new KeysObservation(EntryCounts.Of(new KeyCount(keys, 0)), CandidateSource.Snapshot)); await Load(map); }
        // Everything starts over, as with a new game.
        async Task Over() { await Settled(); publishDelay.Stop(); keysDelay.Stop(); window.Attribution.Reset(); window.Attribution.Latest = null; Field("activeCharacterId").SetValue(window, ""); Field("currentCharacterId").SetValue(window, ""); Field("publishedTotal").SetValue(window, -1); server.Sent.Clear(); server.Counts.Clear(); server.Places.Clear(); Later(60); }
        try
        {
            // The game names Ayla and then switches to Bram, all while one request runs.
            var slow = Busy();
            await Raise(capture, "IdentityObserved", Ayla);
            await Raise(capture, "Candidate", Loaded(520)); await Raise(capture, "KeysObserved", new KeysObservation(EntryCounts.Of(new KeyCount(3, 3)), CandidateSource.Snapshot));
            await Raise(capture, "CharacterChanged", 2UL); await Raise(capture, "GroupObserved", new GameGroupEvent(GroupChange.Party, "ba0b0600b2dff723", 9, 2)); await Raise(capture, "IdentityObserved", Bram);
            slow.SetResult(); await Settled(); await (Task)Call(window, "SendKeysAsync")!;
            Check(server.Sent.SequenceEqual(["b 520"]), "a reading that came after Ayla's name is not hers: " + Sent());
            Check(server.Counts is [var only] && only.StartsWith("b ", StringComparison.Ordinal), "nor are the entry counts: " + string.Join(", ", server.Counts));
            Check(server.Groups.Count > 0 && server.Groups[^1] == "b ba0b0600b2dff723" && !server.Groups.Any(g => g.StartsWith("a b", StringComparison.Ordinal)), "and Bram's party is kept for him: " + string.Join(", ", server.Groups));
            await Over();
            // The same while Ayla's own save is on its way, and Bram is not named yet when it ends.
            server.Hold = new(); var saves = server.CharacterRequests;
            await Raise(capture, "IdentityObserved", Ayla); await Until(() => server.CharacterRequests > saves, 200);
            Later(5.6); await Enter(530, 2, 1220);
            server.Hold.SetResult(); server.Hold = null; await Settled(); await (Task)Call(window, "SendKeysAsync")!; Later(6); Call(window, "AttributePending"); await (Task)Call(window, "PublishLatestAsync")!;
            Check(server.Sent.Count == 0 && server.Counts.Count == 0 && server.Places.Count == 0 && window.Attribution.OwnerKey == "", "a snapshot read while Ayla is saved waits for the game's next name: " + Sent() + " / " + string.Join(", ", server.Counts));
            await Raise(capture, "CharacterChanged", 2UL); await Raise(capture, "IdentityObserved", Bram); await Settled(); await (Task)Call(window, "SendKeysAsync")!;
            Check(server.Sent.SequenceEqual(["b 530"]) && server.Counts.Count == 1 && server.Counts[0].StartsWith("b ", StringComparison.Ordinal) && server.Places.SequenceEqual(["b 1220"]), "and is Bram's, with the counts and the map: " + string.Join(", ", server.Places) + " / " + Sent() + " / " + string.Join(", ", server.Counts));
            await Over();
            // Ayla's own snapshot comes just after her name, while she is saved: nobody else is named, so it is hers at once.
            server.Hold = new(); saves = server.CharacterRequests;
            await Raise(capture, "IdentityObserved", Ayla); await Until(() => server.CharacterRequests > saves, 200);
            Later(2); await Enter(315, 4, 1110); server.Hold.SetResult(); server.Hold = null; await Settled(); await (Task)Call(window, "SendKeysAsync")!;
            Check(server.Sent.SequenceEqual(["a 315"]) && server.Counts.Count == 1 && server.Counts[0].StartsWith("a ", StringComparison.Ordinal) && server.Places.SequenceEqual(["a 1110"]), "a snapshot two seconds after its name is that login's: " + Sent() + " / " + string.Join(", ", server.Counts) + " / " + string.Join(", ", server.Places));
            await Over();
            // The same two seconds, but a switch waits: it is Bram's.
            server.Hold = new(); saves = server.CharacterRequests;
            await Raise(capture, "IdentityObserved", Ayla); await Until(() => server.CharacterRequests > saves, 200);
            Later(2); await Enter(535, 5, 1220); await Raise(capture, "CharacterChanged", 2UL); await Raise(capture, "IdentityObserved", Bram);
            server.Hold.SetResult(); server.Hold = null; await Settled(); await (Task)Call(window, "SendKeysAsync")!;
            Check(server.Sent.SequenceEqual(["b 535"]) && server.Counts.Count == 1 && server.Counts[0].StartsWith("b ", StringComparison.Ordinal) && server.Places.SequenceEqual(["b 1220"]), "with a switch waiting it is not: " + Sent() + " / " + string.Join(", ", server.Counts) + " / " + string.Join(", ", server.Places));
            await Over();
            // What came before the name is still hers, with every change since, as soon as the request is over.
            slow = Busy();
            await Raise(capture, "Candidate", Loaded(310)); await Raise(capture, "IdentityObserved", Ayla); await Raise(capture, "Candidate", Changed(325));
            slow.SetResult(); await Settled();
            Check(server.Sent.SequenceEqual(["a 325"]), "a snapshot before the name and the change after it are Ayla's: " + Sent());
            await Over();
            // A reader started in the middle of the game: a change needs no snapshot, and no switch came.
            slow = Busy();
            await Raise(capture, "IdentityObserved", Ayla); await Raise(capture, "Candidate", Changed(330));
            slow.SetResult(); await Settled();
            Check(server.Sent.SequenceEqual(["a 330"]), "a change right after the name is Ayla's: " + Sent());
            // Ayla is played on; the switch to Bram waits behind a request longer than a snapshot waits for a name.
            slow = Busy();
            await Raise(capture, "Candidate", Loaded(550)); await Raise(capture, "KeysObserved", new KeysObservation(EntryCounts.Of(new KeyCount(1, 0)), CandidateSource.Snapshot)); await Raise(capture, "CharacterChanged", 2UL);
            Later(60); Call(window, "AttributePending"); Call(window, "SettleKeys");
            Check(window.Attribution.OwnerKey == "" && window.Keys.Owner == "", "neither the reading nor the counts fall to Ayla after 30 seconds");
            await Raise(capture, "IdentityObserved", Bram); slow.SetResult(); await Settled(); await (Task)Call(window, "SendKeysAsync")!;
            Check(server.Sent.SequenceEqual(["a 330", "b 550"]) && server.Counts is [var late] && late.StartsWith("b ", StringComparison.Ordinal), "both are Bram's: " + Sent() + " / " + string.Join(", ", server.Counts));
            await Over();
            // A loading screen of a minute, as one of the owner's took: nothing says who comes until the game names Bram.
            await Raise(capture, "Candidate", Loaded(320)); await Raise(capture, "IdentityObserved", Ayla); await Settled(); Later(20);
            await Enter(560, 6, 1220); Later(58); Call(window, "AttributePending"); Call(window, "SettleKeys"); await (Task)Call(window, "PublishLatestAsync")!; await (Task)Call(window, "SendKeysAsync")!; await Settled();
            Check(server.Sent.SequenceEqual(["a 320"]) && server.Counts.Count == 0 && window.Attribution.OwnerKey == "" && window.Keys.Owner == "", "on a long loading screen nothing falls to Ayla: " + Sent() + " / " + string.Join(", ", server.Counts));
            await Raise(capture, "CharacterChanged", 2UL); await Raise(capture, "IdentityObserved", Bram); await Settled(); await (Task)Call(window, "SendKeysAsync")!;
            Check(server.Sent.SequenceEqual(["a 320", "b 560"]) && server.Counts.Count == 1 && server.Counts[0].StartsWith("b ", StringComparison.Ordinal), "and Bram's reading is his once he is named: " + Sent() + " / " + string.Join(", ", server.Counts));
            await Over();
            // Windows sets the clock back an hour: what the app remembers is then ahead of it. On a new connection only the
            // name says that it is Bram, who even has the same number.
            await Raise(capture, "Candidate", Loaded(510)); await Raise(capture, "IdentityObserved", Ayla); await Settled(); Later(20);
            ClockBack(window, TimeSpan.FromHours(1));
            await Raise(capture, "Status", CaptureStatus.Listening, "a new connection"); await Enter(510, 7, 1220); Later(6); await Raise(capture, "IdentityObserved", Bram); await Settled(); await (Task)Call(window, "SendKeysAsync")!;
            Check(server.Sent.SequenceEqual(["a 510", "b 510"]) && server.Counts.Count == 1 && server.Counts[0].StartsWith("b ", StringComparison.Ordinal) && window.Attribution.GameKey == "Bram|2304", "with the clock set back Bram's reading is still his: " + Sent() + " / " + window.Attribution.GameKey);
            await Over();
            // Ayla could not be saved; the retry comes after the game named Bram and must not bring her back.
            server.Character = HttpStatusCode.BadGateway; await Raise(capture, "IdentityObserved", Ayla); await Settled();
            Check(Field("pendingIdentity").GetValue(window) is not null, "a name the server could not take is kept for the next heartbeat");
            server.Character = HttpStatusCode.OK;
            await Raise(capture, "Candidate", Loaded(540)); await Raise(capture, "CharacterChanged", 2UL); await Raise(capture, "IdentityObserved", Bram); await Settled();
            await (Task)Call(window, "PulseAsync")!; await Settled(); await Task.Delay(60);
            await Raise(capture, "Candidate", Changed(500)); Call(window, "AttributePending"); await (Task)Call(window, "PublishLatestAsync")!; await Settled();
            Check(server.Sent.SequenceEqual(["b 540", "b 500"]) && window.Attribution.GameKey == "Bram|2304", "an older name tried again takes nothing over: " + Sent() + " / " + window.Attribution.GameKey);
            await Over();
            // The game closes before the retry: she is saved, but nobody plays, also once the game is back and not named yet.
            async Task Failed() { server.Character = HttpStatusCode.BadGateway; await Raise(capture, "Status", CaptureStatus.Listening, "up"); await Raise(capture, "IdentityObserved", Ayla); await Settled(); server.Character = HttpStatusCode.OK; }
            await Failed(); await Raise(capture, "Status", CaptureStatus.Waiting, "closed"); await (Task)Call(window, "PulseAsync")!; await Settled();
            Check(window.Attribution.DetectedKey == "Ayla|2304" && !window.Attribution.Playing, "a name saved late does not put a character in a closed game");
            await Raise(capture, "Status", CaptureStatus.Listening, "up"); Check(!window.Attribution.Playing, "nor in the next one");
            await Raise(capture, "IdentityObserved", Ayla); await Settled(); Check(window.Attribution.Playing, "its own name does");
            await Over();
            // Two game clients meanwhile: the name kept from before may be the other one's.
            await Failed(); Check(Field("pendingIdentity").GetValue(window) is not null, "kept again");
            capture.TwoClients = true; await Raise(capture, "Status", CaptureStatus.TwoClients, "two"); var forgotten = Field("pendingIdentity").GetValue(window) is null;
            capture.TwoClients = false; await Raise(capture, "Status", CaptureStatus.Listening, "one"); await (Task)Call(window, "PulseAsync")!; await Settled();
            Check(forgotten && window.Attribution.GameKey == "", "two clients end it: " + window.Attribution.GameKey);
            // The same when its save fails only while both run.
            server.Hold = new(); saves = server.CharacterRequests; server.Character = HttpStatusCode.BadGateway; await Raise(capture, "IdentityObserved", Ayla); await Until(() => server.CharacterRequests > saves, 200);
            capture.TwoClients = true; await Raise(capture, "Status", CaptureStatus.TwoClients, "two"); server.Hold.SetResult(); server.Hold = null; await Settled(); server.Character = HttpStatusCode.OK;
            capture.TwoClients = false; await Raise(capture, "Status", CaptureStatus.Listening, "one"); await (Task)Call(window, "PulseAsync")!; await Settled();
            Check(window.Attribution.GameKey == "", "also when it failed while both ran: " + window.Attribution.GameKey);
        }
        finally
        {
            Moments.Source = Moments.SinceStart; Conn(window).ShareLocation = false;
            publishDelay.Stop(); keysDelay.Stop(); Field("pendingIdentity").SetValue(window, null); Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Attribution.Latest = null;
            Field("activeCharacterId").SetValue(window, ""); Field("currentCharacterId").SetValue(window, ""); window.Link.SessionId = ""; window.Link.Api = null;
        }
    }
    // "In play" through a login, in the order the capture sends it: its own report that the game is connected comes once
    // a second, so it can follow the first snapshot (PacketCapture.Report), as can a second connection of the game.
    static async Task InPlayScenario(MainWindow window)
    {
        var server = new TwoCharacters(); var publishDelay = (DispatcherTimer)Field("publishDelay").GetValue(window)!;
        window.Link.Api = new PartyApi("https://party.example", "token", null, server); window.Link.SessionId = "s1"; Field("accountId").SetValue(window, "u"); await (Task)Call(window, "ReloadAsync")!;
        var capture = await StartInertReader(window);
        async Task Game(CaptureStatus status) => await Raise(capture, "Status", status, status.ToString());
        string Reader() => (string)Call(window, "ReaderStatus")!;
        try
        {
            await Game(CaptureStatus.Listening); Check(Reader() == "listening", "connected, nothing is read yet: " + Reader());
            await Raise(capture, "Candidate", Loaded(310)); await Game(CaptureStatus.Listening);
            Check(window.Attribution.ConnectionRead, "the capture's report after the first snapshot does not take the reading back");
            await Raise(capture, "IdentityObserved", Ayla); await Until(() => server.Sent.Count == 1, 200);
            Check(window.Attribution.InPlay, "once named, the character is in play");
            await Game(CaptureStatus.Listening); Check(window.Attribution.InPlay, "and stays so through a second connection of the same game");
            // A snapshot without Odyle counts the same.
            await Game(CaptureStatus.Waiting); Check(!window.Attribution.InPlay && Reader() == "waiting", "the game closed: nobody is in play");
            await Game(CaptureStatus.Listening); await Raise(capture, "SnapshotWithoutOdyle"); await Game(CaptureStatus.Listening);
            Check(window.Attribution.ConnectionRead, "a snapshot without Odyle before the report counts too");
            // The last packets of a closing game are read after it was reported gone: they belong to the game that closed.
            await Raise(capture, "IdentityObserved", Ayla); await Game(CaptureStatus.Waiting); await Raise(capture, "Candidate", Changed(300));
            await Game(CaptureStatus.Listening); await Raise(capture, "IdentityObserved", Ayla);
            Check(!window.Attribution.InPlay, "a reading in the last packets does not put the next game's character in play before its own");
            await Raise(capture, "Candidate", Loaded(295)); await Raise(capture, "IdentityObserved", Ayla); await Until(() => window.Attribution.OwnerSaved, 200);
            Check(window.Attribution.InPlay, "its own reading does");
            // The PC slept: the game's connection may still be listed, and the character may have been played elsewhere.
            Call(window, "Resumed", window, new Microsoft.Win32.PowerModeChangedEventArgs(Microsoft.Win32.PowerModes.Resume)); await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.Background); await Game(CaptureStatus.Listening);
            Check(!window.Attribution.InPlay, "after sleep it is not in play until it is read again");
            // Two clients, and a reader stopped and started by hand.
            await Raise(capture, "Candidate", Changed(290)); Check(window.Attribution.ConnectionRead, "read again");
            await Game(CaptureStatus.TwoClients); Check(!window.Attribution.ConnectionRead, "two game clients: nothing counts as read");
            await Game(CaptureStatus.Listening); await Raise(capture, "Candidate", Loaded(290));
            await (Task)Call(window, "StopReaderAsync")!; capture = await StartInertReader(window); await Game(CaptureStatus.Midstream);
            Check(!window.Attribution.ConnectionRead, "a reader started again has read nothing yet");
        }
        finally
        {
            publishDelay.Stop(); Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Attribution.Latest = null; Field("activeCharacterId").SetValue(window, ""); Field("currentCharacterId").SetValue(window, ""); window.Link.SessionId = ""; window.Link.Api = null;
        }
    }
}
// Adding to a moment (Moments) as to a time.
static class MomentExtensions
{
    public static TimeSpan AddSeconds(this TimeSpan at, double seconds) => at + TimeSpan.FromSeconds(seconds);
    public static TimeSpan AddMinutes(this TimeSpan at, double minutes) => at + TimeSpan.FromMinutes(minutes);
}
