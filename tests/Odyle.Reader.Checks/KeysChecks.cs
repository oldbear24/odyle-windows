using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Odyle.Core;
using Odyle.Reader;

// The key counts on the card and to the server: hidden until one is known, shown as the game shows them beside
// the cubes without making the card taller, sent once the game named and saved the character, again on a change
// (a burst goes as one) and under a new session, never while readers are paused; a failure waits, a 404 stops them.
static partial class ReaderChecks
{
    static async Task KeysScenario(MainWindow window)
    {
        var server = new KeysServer();
        var delay = (DispatcherTimer)Field("keysDelay").GetValue(window)!;
        var inert = new PacketCapture();
        try
        {
            window.Link.Api = new PartyApi("https://party.example", "token", null, server); window.Link.SessionId = "s1";
            var stamp = DateTime.UtcNow.AddSeconds(-40).ToString("yyyy-MM-dd HH:mm:ss.fffZ");
            Field("characters").SetValue(window, new[] { new Character("c1", "u", "Hero", "Lumiel", "GLOBAL_EU", 390, true, true, stamp) });
            Field("accountName").SetValue(window, "Sample account"); Field("currentCharacterId").SetValue(window, "c1"); Field("capture").SetValue(window, inert);
            window.Attribution.GameId = 7UL; window.Attribution.DetectedKey = "Hero|2304"; window.Attribution.GameKey = "Hero|2304"; window.Attribution.GameName = "Hero";
            Call(window, "RenderHero");
            var line = Control<DockPanel>(window, "KeysLine"); var label = Control<TextBlock>(window, "KeysLabel");
            double CardHeight() { var card = (FrameworkElement)window.Content; card.Measure(new Size(MainWindow.CardWidth, double.PositiveInfinity)); return card.DesiredSize.Height; }
            Check(line.Visibility == Visibility.Collapsed, "no keys line before a key count is known");
            var without = CardHeight();
            Task Send() { delay.Stop(); return (Task)Call(window, "SendKeysAsync")!; }
            // A login's snapshot: shown at once, sent once the game names its character.
            Call(window, "OnKeys", inert, new KeysObservation(new KeyCount(3, 3), new KeyCount(6, 0), CandidateSource.Snapshot));
            Check(line.Visibility == Visibility.Visible && Shown(label) == "SHUGO 3+3  ·  INVASION 6", "the card shows the keys as the game shows them: " + Shown(label));
            Check(line.ToolTip is "Shugo Festival keys · 3 + 3 as the game shows them\nDimensional Invasion keys · 6 as the game shows them", "the tooltip says what the numbers are: " + line.ToolTip);
            Check(Math.Abs(CardHeight() - without) < 0.5, $"the keys line fits beside the ring: the card stays {without} px tall, not {CardHeight()}");
            await Send();
            Check(server.Requests.Count == 0, "a snapshot's keys wait for the game to name their character");
            await (Task)Call(window, "SaveDetectedCharacterAsync", inert, new GameIdentity(7, "Hero", 2304, "Lumiel", "GLOBAL_EU"))!;
            Check(window.Keys.Owner == "c1" && delay.IsEnabled, "the game naming the character claims its keys and times a send");
            await Send();
            Check(server.Requests.Count == 1 && server.Requests[0] == """{"sessionId":"s1","characterId":"c1","adapter":"global-reference-v2","keys":{"shugo":{"base":3,"bonus":3},"invasion":{"base":6,"bonus":0}}}""",
                "the keys go to the named character under the session and the decoder's adapter: " + string.Join(" | ", server.Requests));
            await Send();
            Check(server.Requests.Count == 1, "the same counts go once");
            // A burst of changes within two seconds goes as one request.
            Call(window, "OnKeys", inert, new KeysObservation(new KeyCount(3, 4), null, CandidateSource.Update));
            Call(window, "OnKeys", inert, new KeysObservation(new KeyCount(2, 4), null, CandidateSource.Update));
            Check(Shown(label) == "SHUGO 2+4  ·  INVASION 6" && delay.IsEnabled && server.Requests.Count == 1, "a change shows at once and is timed: " + Shown(label));
            await Until(() => server.Requests.Count == 2, 200);
            await Task.Delay(300);
            Check(server.Requests.Count == 2 && server.Requests[1].Contains("\"shugo\":{\"base\":2,\"bonus\":4}"), "the burst went once, with the newest counts: " + string.Join(" | ", server.Requests));
            // Paused readers send nothing; a new reader session sends the counts again.
            Field("readerPaused").SetValue(window, true); window.Link.SessionId = "s2";
            await Send();
            Check(server.Requests.Count == 2, "nothing goes while the server pauses packet readers");
            Field("readerPaused").SetValue(window, false);
            await Send();
            Check(server.Requests.Count == 3 && server.Requests[2].Contains("\"sessionId\":\"s2\""), "a new reader session sends the counts again");
            // A failure waits as Retry.Backoff says instead of trying again at once.
            server.Status = HttpStatusCode.BadGateway;
            Call(window, "OnKeys", inert, new KeysObservation(null, new KeyCount(5, 0), CandidateSource.Update));
            await Send();
            Check(server.Requests.Count == 4 && Conn(window).Keys.Failures == 1 && delay.IsEnabled && delay.Interval == TimeSpan.FromSeconds(15), "a failed send is tried again after 15 seconds");
            Call(window, "ScheduleKeys"); await Send();
            Check(server.Requests.Count == 4, "and not before, also not when a heartbeat or a change asks for a send");
            // A server from before key counts (404) gets none on this connection.
            Field("connection").SetValue(window, new ConnectionState()); server.Status = HttpStatusCode.NotFound;
            await Send();
            Check(server.Requests.Count == 5 && Conn(window).Keys.Missing, "a 404 is noted");
            server.Status = HttpStatusCode.OK;
            Call(window, "OnKeys", inert, new KeysObservation(new KeyCount(1, 4), null, CandidateSource.Update));
            await Send();
            Check(server.Requests.Count == 5, "and nothing more is sent to that server");
            // A switch drops the keys of the character left; the card hides the line.
            await (Task)Call(window, "CharacterChangedAsync", inert, 99UL)!;
            Check(!window.Keys.Any && line.Visibility == Visibility.Collapsed, "a character switch drops the keys of the character left");
            // A snapshot of the new character that came before the switch is kept for it.
            Call(window, "OnKeys", inert, new KeysObservation(new KeyCount(2, 0), null, CandidateSource.Snapshot));
            await (Task)Call(window, "CharacterChangedAsync", inert, 100UL)!;
            Check(window.Keys.Shugo == new KeyCount(2, 0) && Shown(label) == "SHUGO 2", "a switch keeps the snapshot that waits for the new character's name: " + Shown(label));
            // Stopping the reader forgets them.
            Field("capture").SetValue(window, null); window.Attribution.Reset(); Call(window, "RenderHero");
            Check(!window.Keys.Any && line.Visibility == Visibility.Collapsed, "without a reader no keys line");
        }
        finally
        {
            delay.Stop(); Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Link.Api = null; window.Link.SessionId = "";
            Field("currentCharacterId").SetValue(window, ""); Field("characters").SetValue(window, Array.Empty<Character>());
        }
    }
    // The live card of a character without key counts, with the Shugo keys only and with both, in English and Czech.
    static async Task KeysScreenshots(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (var language in new[] { "en", "cs" })
        {
            Localizer.Use(language);
            var window = NewWindow(); var inert = new PacketCapture();
            try
            {
                Field("accountName").SetValue(window, "Sample account");
                window.Link.Api = new PartyApi("http://127.0.0.1:8090");
                var stamp = DateTime.UtcNow.AddSeconds(-40).ToString("yyyy-MM-dd HH:mm:ss.fffZ");
                Field("characters").SetValue(window, new[] { new Character("c1", "u", "TestHero", "Lumiel", "GLOBAL_EU", 390, true, true, stamp) });
                Field("rooms").SetValue(window, new[] { new Room("r1", "The evening expedition", 40, "owner", true, ["c1"]) });
                Field("currentCharacterId").SetValue(window, "c1"); Field("accountId").SetValue(window, "u"); Field("snapshots").SetValue(window, new[] { PartySnapshot(inGame: true) });
                Call(window, "ShowConnected", true); Call(window, "RenderRooms");
                Field("capture").SetValue(window, inert); Call(window, "RenderReaderButton");
                window.Attribution.DetectedKey = "TestHero|2304"; window.Attribution.GameKey = "TestHero|2304";
                Call(window, "OnCandidate", inert, new PacketCandidate(390, OdyleDecoder.Version) { Base = 0, Bonus = 390 });
                window.Attribution.OwnerKey = "TestHero|2304"; Field("activeCharacterId").SetValue(window, "c1");
                var state = typeof(MainWindow).GetNestedType("ReaderState", System.Reflection.BindingFlags.NonPublic)!;
                Call(window, "SetReaderState", Enum.Parse(state, "Live"), "Live");
                Call(window, "RenderHero"); Call(window, "RenderParty");
                Snapshot(window, Path.Combine(directory, $"after-{language}-none.png"));
                Call(window, "OnKeys", inert, new KeysObservation(new KeyCount(3, 3), null, CandidateSource.Snapshot));
                Snapshot(window, Path.Combine(directory, $"after-{language}-shugo.png"));
                Call(window, "OnKeys", inert, new KeysObservation(new KeyCount(3, 3), new KeyCount(6, 0), CandidateSource.Snapshot));
                Snapshot(window, Path.Combine(directory, $"after-{language}-both.png"));
            }
            finally
            {
                ((DispatcherTimer)Field("keysDelay").GetValue(window)!).Stop(); ((DispatcherTimer)Field("publishDelay").GetValue(window)!).Stop();
                Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Link.Api = null;
                await Retire(window);
            }
        }
        Localizer.Use("en");
        Console.WriteLine("Rendered the keys previews to " + directory);
    }
    // Answers every route with {} and the keys route with Status, keeping the keys' request bodies.
    sealed class KeysServer : HttpMessageHandler
    {
        public readonly List<string> Requests = [];
        public HttpStatusCode Status = HttpStatusCode.OK;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var keys = request.RequestUri!.AbsolutePath == "/api/odyle/keys";
            if (keys) Requests.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(token));
            var status = keys ? Status : HttpStatusCode.OK;
            var body = status == HttpStatusCode.OK ? """{"serverNow":"2026-12-03T20:00:00.000Z"}""" : $$"""{"status":{{(int)status}},"message":"Server says no."}""";
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
