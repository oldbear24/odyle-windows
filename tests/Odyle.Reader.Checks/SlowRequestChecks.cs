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
        public readonly List<string> Sent = [], Counts = [], Groups = [];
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
        // Everything starts over, as with a new game.
        async Task Over() { await Settled(); publishDelay.Stop(); keysDelay.Stop(); window.Attribution.Reset(); window.Attribution.Latest = null; Field("activeCharacterId").SetValue(window, ""); Field("currentCharacterId").SetValue(window, ""); Field("publishedTotal").SetValue(window, -1); server.Sent.Clear(); server.Counts.Clear(); }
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
            await Raise(capture, "Candidate", Loaded(530)); await Raise(capture, "KeysObserved", new KeysObservation(EntryCounts.Of(new KeyCount(2, 3)), CandidateSource.Snapshot));
            server.Hold.SetResult(); server.Hold = null; await Settled(); await (Task)Call(window, "SendKeysAsync")!; window.Attribution.AttributePending(DateTimeOffset.UtcNow.AddSeconds(6)); await (Task)Call(window, "PublishLatestAsync")!;
            Check(server.Sent.Count == 0 && server.Counts.Count == 0 && window.Attribution.OwnerKey == "", "a snapshot read while Ayla is saved waits for the game's next name: " + Sent() + " / " + string.Join(", ", server.Counts));
            await Raise(capture, "CharacterChanged", 2UL); await Raise(capture, "IdentityObserved", Bram); await Settled(); await (Task)Call(window, "SendKeysAsync")!;
            Check(server.Sent.SequenceEqual(["b 530"]) && server.Counts.Count == 1 && server.Counts[0].StartsWith("b ", StringComparison.Ordinal), "and is Bram's: " + Sent() + " / " + string.Join(", ", server.Counts));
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
            window.Attribution.AttributePending(DateTimeOffset.UtcNow.AddSeconds(60)); Call(window, "SettleKeys", DateTimeOffset.UtcNow.AddSeconds(60));
            Check(window.Attribution.OwnerKey == "" && window.Keys.Owner == "", "neither the reading nor the counts fall to Ayla after 30 seconds");
            await Raise(capture, "IdentityObserved", Bram); slow.SetResult(); await Settled(); await (Task)Call(window, "SendKeysAsync")!;
            Check(server.Sent.SequenceEqual(["a 330", "b 550"]) && server.Counts is [var late] && late.StartsWith("b ", StringComparison.Ordinal), "both are Bram's: " + Sent() + " / " + string.Join(", ", server.Counts));
            await Over();
            // Ayla could not be saved; the retry comes after the game named Bram and must not bring her back.
            server.Character = HttpStatusCode.BadGateway; await Raise(capture, "IdentityObserved", Ayla); await Settled();
            Check(Field("pendingIdentity").GetValue(window) is not null, "a name the server could not take is kept for the next heartbeat");
            server.Character = HttpStatusCode.OK;
            await Raise(capture, "Candidate", Loaded(540)); await Raise(capture, "CharacterChanged", 2UL); await Raise(capture, "IdentityObserved", Bram); await Settled();
            await (Task)Call(window, "PulseAsync")!; await Settled(); await Task.Delay(60);
            await Raise(capture, "Candidate", Changed(500)); window.Attribution.AttributePending(DateTimeOffset.UtcNow); await (Task)Call(window, "PublishLatestAsync")!; await Settled();
            Check(server.Sent.SequenceEqual(["b 540", "b 500"]) && window.Attribution.GameKey == "Bram|2304", "an older name tried again takes nothing over: " + Sent() + " / " + window.Attribution.GameKey);
        }
        finally
        {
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
