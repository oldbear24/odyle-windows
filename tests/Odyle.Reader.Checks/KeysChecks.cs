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
// the cubes, sent once the game named and saved the character, again on a change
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
            var line = Control<Grid>(window, "KeysLine");
            // The numbers beside their signs, and what a screen reader says of each.
            string Numbers() => string.Join(" | ", line.Children.Cast<StackPanel>().Select(cell => Shown((TextBlock)cell.Children[1])));
            string Names() => string.Join(" | ", line.Children.Cast<StackPanel>().Select(cell => System.Windows.Automation.AutomationProperties.GetName(cell)));
            double CardHeight() { var card = (FrameworkElement)window.Content; card.Measure(new Size(MainWindow.CardWidth, double.PositiveInfinity)); return card.DesiredSize.Height; }
            Check(line.Visibility == Visibility.Collapsed, "no keys line before a key count is known");
            var without = CardHeight();
            Task Send() { delay.Stop(); return (Task)Call(window, "SendKeysAsync")!; }
            // A login's snapshot: shown at once, sent once the game names its character.
            Call(window, "OnKeys", inert, new KeysObservation(EntryCounts.Of(new KeyCount(3, 3), new KeyCount(6, 0)), CandidateSource.Snapshot));
            Check(line.Visibility == Visibility.Visible && Numbers() == "3+3 | 6" && Names() == "Shugo Festival keys 3+3 | Dimensional Invasion keys 6", "the card shows the keys as the game shows them: " + Names());
            Check(line.ToolTip is "As the game shows them:\nShugo Festival keys: 3 + 3 from items · shared by the server's characters\nDimensional Invasion keys: 6 · shared by the server's characters", "the tooltip says what the numbers are: " + line.ToolTip);
            Check(Math.Abs(CardHeight() - without) < 0.5, $"one row fits beside the ring: the card stays {without} px tall, not {CardHeight()}");
            // All six, as the game's character selection shows them: two rows of three, nothing cut off.
            var two = window.Keys.Counts;
            Call(window, "OnKeys", inert, new KeysObservation(EntryCounts.Of(new(0, 4), new(1, 0), new(8, 19), new(0, 1), new(14, 15), new(13, 25)), CandidateSource.Update));
            Check(Numbers() == "8+19 | 0+1 | 0+4 | 1 | 14+15 | 13+25" && Grid.GetRow(line.Children[3]) == 1 && Grid.GetColumn(line.Children[3]) == 0, "all six counts in the game's order: " + Numbers());
            Check(line.ToolTip is string all && all.Contains("Nightmare entries: 8 + 19 from items\n") && all.Contains("Daily Dungeon entries: 14 + 15 from items · shared"), "the tooltip tells the server's counts from the character's: " + line.ToolTip);
            Check(CardHeight() - without < 16, $"six counts make the card at most a row taller: {without} px, now {CardHeight()}");
            var card = (FrameworkElement)window.Content; card.Arrange(new Rect(0, 0, MainWindow.CardWidth, CardHeight())); card.UpdateLayout();
            // The widest counts seen in game keep a gap between them.
            var wide = Enumerable.Range(0, 3).Sum(column => line.Children.Cast<StackPanel>().Where(cell => Grid.GetColumn(cell) == column * 2).Max(cell => cell.ActualWidth));
            Check(line.ActualWidth > 0 && wide + 8 <= line.ActualWidth, $"the three columns take {wide} of {line.ActualWidth} px");
            window.Keys.Clear(); Call(window, "OnKeys", inert, new KeysObservation(two, CandidateSource.Snapshot));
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
            Call(window, "OnKeys", inert, new KeysObservation(EntryCounts.Of(new KeyCount(3, 4), null), CandidateSource.Update));
            Call(window, "OnKeys", inert, new KeysObservation(EntryCounts.Of(new KeyCount(2, 4), null), CandidateSource.Update));
            Check(Numbers() == "2+4 | 6" && delay.IsEnabled && server.Requests.Count == 1, "a change shows at once and is timed: " + Numbers());
            await Until(() => server.Requests.Count == 2, 200);
            await Task.Delay(300);
            Check(server.Requests.Count == 2 && server.Requests[1].EndsWith("\"keys\":{\"shugo\":{\"base\":2,\"bonus\":4}}}", StringComparison.Ordinal), "the burst went once, with the newest count and not the others: " + string.Join(" | ", server.Requests));
            // Paused readers send nothing; a new reader session alone sends no old count, which the server would take as read now.
            Field("readerPaused").SetValue(window, true); window.Link.SessionId = "s2";
            await Send();
            Check(server.Requests.Count == 2, "nothing goes while the server pauses packet readers");
            Field("readerPaused").SetValue(window, false);
            await Send();
            Check(server.Requests.Count == 2 && Numbers() == "2+4 | 6", "a new reader session does not send the counts again: " + string.Join(" | ", server.Requests));
            // The game shows the same numbers at the next world load: they go, unchanged as they are.
            Call(window, "OnKeys", inert, new KeysObservation(EntryCounts.Of(new KeyCount(2, 4), new KeyCount(6, 0)), CandidateSource.Snapshot));
            await (Task)Call(window, "SaveDetectedCharacterAsync", inert, new GameIdentity(7, "Hero", 2304, "Lumiel", "GLOBAL_EU"))!; await Send();
            Check(server.Requests.Count == 3 && server.Requests[2] == """{"sessionId":"s2","characterId":"c1","adapter":"global-reference-v2","keys":{"shugo":{"base":2,"bonus":4},"invasion":{"base":6,"bonus":0}}}""", "the same counts shown again go again, under the session of now: " + server.Requests[^1]);
            // A failure waits as Retry.Backoff says instead of trying again at once.
            server.Status = HttpStatusCode.BadGateway;
            Call(window, "OnKeys", inert, new KeysObservation(EntryCounts.Of(null, new KeyCount(5, 0)), CandidateSource.Update));
            await Send();
            Check(server.Requests.Count == 4 && Conn(window).Keys.Failures == 1 && delay.IsEnabled && delay.Interval == TimeSpan.FromSeconds(15), "a failed send is tried again after 15 seconds");
            Call(window, "ScheduleKeys"); await Send();
            Check(server.Requests.Count == 4, "and not before, also not when a heartbeat or a change asks for a send");
            // A server from before key counts (404) gets none on this connection.
            Field("connection").SetValue(window, new ConnectionState()); server.Status = HttpStatusCode.NotFound;
            await Send();
            Check(server.Requests.Count == 5 && Conn(window).Keys.Missing, "a 404 is noted");
            server.Status = HttpStatusCode.OK;
            Call(window, "OnKeys", inert, new KeysObservation(EntryCounts.Of(new KeyCount(1, 4), null), CandidateSource.Update));
            await Send();
            Check(server.Requests.Count == 5, "and nothing more is sent to that server");
            // What never arrived is not lost: the next connection gets it, failed once and refused once as it was.
            Field("connection").SetValue(window, new ConnectionState()); await Send();
            Check(server.Requests.Count == 6 && server.Requests[5].EndsWith("\"keys\":{\"shugo\":{\"base\":1,\"bonus\":4},\"invasion\":{\"base\":5,\"bonus\":0}}}", StringComparison.Ordinal), "the counts that did not arrive go once a server takes them: " + server.Requests[^1]);
            // A switch drops the keys of the character left; the card hides the line.
            await (Task)Call(window, "CharacterChangedAsync", inert, 99UL)!;
            Check(!window.Keys.Any && line.Visibility == Visibility.Collapsed, "a character switch drops the keys of the character left");
            // A snapshot of the new character that came before the switch is kept for it.
            Call(window, "OnKeys", inert, new KeysObservation(EntryCounts.Of(new KeyCount(2, 0), null), CandidateSource.Snapshot));
            await (Task)Call(window, "CharacterChangedAsync", inert, 100UL)!;
            Check(window.Keys.Counts.Shugo == new KeyCount(2, 0) && Numbers() == "2", "a switch keeps the snapshot that waits for the new character's name: " + Numbers());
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
    // The live card of a character without key counts, with the Shugo keys only and with all six, in English and Czech.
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
                Call(window, "OnKeys", inert, new KeysObservation(EntryCounts.Of(new KeyCount(3, 3), null), CandidateSource.Snapshot));
                Snapshot(window, Path.Combine(directory, $"after-{language}-shugo.png"));
                Call(window, "OnKeys", inert, new KeysObservation(EntryCounts.Of(new(0, 4), new(1, 0), new(8, 19), new(0, 1), new(14, 15), new(3, 25)), CandidateSource.Snapshot));
                Snapshot(window, Path.Combine(directory, $"after-{language}-all.png"));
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
