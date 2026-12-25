using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using Odyle.Core;
using Odyle.Reader;

// The next run on the card opened and answered (#126): what a click shows, the character you bring through refreshes, each
// answer as the server gets it, one that fails, and one that ends after the account is gone. Who is ready and what an
// older server is offered are the Core checks' (RunPanelChecks); RunRoom is the previews' room.
static partial class ReaderChecks
{
    // A server with one room: a refresh answers with Room, and the answers to the run (and to a task) with Answer.
    sealed class RunServer : HttpMessageHandler
    {
        public required Func<RoomSnapshot> Room;
        public Func<Task<HttpResponseMessage>> Answer = () => Task.FromResult(Json(HttpStatusCode.OK, """{"runs":[]}"""));
        public readonly List<string> Sent = [];
        public int Refreshes;
        static readonly JsonSerializerOptions web = new(JsonSerializerDefaults.Web);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var route = request.RequestUri!.AbsolutePath;
            if (route is "/api/odyle/plan" or "/api/odyle/task" or "/api/odyle/tasks")
            {
                if (request.Content is { } body) Sent.Add(await body.ReadAsStringAsync(token));
                return await Answer().WaitAsync(token);
            }
            if (route.StartsWith("/api/odyle/snapshot/", StringComparison.Ordinal)) { Refreshes++; return Json(HttpStatusCode.OK, JsonSerializer.Serialize(Room(), web)); }
            return Json(HttpStatusCode.OK, route == "/api/odyle/rooms" ? JsonSerializer.Serialize(new { rooms = new[] { Room().Room }, odylePerCube = 40 }, web) : "{}");
        }
        public static Task<HttpResponseMessage> TimesOut() => Task.FromException<HttpResponseMessage>(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout of 12 seconds elapsing."));
    }
    static PartyApi ShowRun(MainWindow window, RunServer server)
    {
        var current = new PartyApi("http://127.0.0.1:8090", "token", null, server); window.Link.Api = current;
        Field("accountId").SetValue(window, "u"); var room = server.Room();
        Field("rooms").SetValue(window, new[] { room.Room }); Field("characters").SetValue(window, room.Members[0].Characters); Field("currentCharacterId").SetValue(window, "c1");
        Call(window, "ForgetRun"); Fetched(window, room); return current;
    }
    static void Fetched(MainWindow window, RoomSnapshot room) => Call(window, "ApplySnapshots", new object[] { new[] { new FetchedSnapshot("r1", room, DateTimeOffset.UtcNow) } });
    static void Click(MainWindow window, string button) => Control<Button>(window, button).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    static bool Seen(MainWindow window, string name) => Control<FrameworkElement>(window, name).Visibility == Visibility.Visible;
    static string Chosen(MainWindow window) => Control<ComboBox>(window, "RunBringInput").SelectedValue as string ?? "(none)";

    static async Task RunOpenScenario(MainWindow window)
    {
        var start = DateTimeOffset.UtcNow.AddMinutes(50); var room = RunRoom(start, ["l", "k", "n", "b", "e", "u"], ["u"]);
        ShowRun(window, new RunServer { Room = () => room });
        TextBlock Text(string name) => Control<TextBlock>(window, name);
        Check(!Seen(window, "RunDetails") && Text("RunCountsLabel").Text == "5/5 going · 1 waiting · ≈3 ready" && (string)Control<Button>(window, "RunGoingButton").Content == "Waitlisted", "closed: seats, the queue, who is ready and your answer: " + Text("RunCountsLabel").Text);
        // A keyboard and a screen reader open it the same way: a button with its own name and what the lines say.
        var toggle = Control<Button>(window, "RunToggle");
        Check(toggle.Focusable && toggle.IsTabStop && AutomationProperties.GetName(toggle) == "Fire Temple · show the details" && AutomationProperties.GetHelpText(toggle) == "5/5 going · 1 waiting · ≈3 ready", "the row has a name: " + AutomationProperties.GetName(toggle) + " / " + AutomationProperties.GetHelpText(toggle));
        Click(window, "RunToggle");
        Check(Seen(window, "RunDetails") && AutomationProperties.GetName(toggle) == "Fire Temple · hide the details" && (string)Control<Button>(window, "RunGoingButton").Content == "Leave", "a click opens it in place, and the answer says what it does");
        var players = (RunPlayer[])Control<ItemsControl>(window, "RunPlayers").ItemsSource;
        Check(players.Length == 5 && players[1] is { Row: { Name: "Kaelen", Odyle: "72", Lacks: "short 8" }, Character: "  KaelenAlt" } && Text("RunWaitingLabel").Text == "Waiting for a place: you" && Text("RunEveryoneLabel").Text.StartsWith("Everyone can open a cube from ≈ ", StringComparison.Ordinal), "its players, the queue and the earliest time for all: " + string.Join(", ", players.Select(p => p.Row)));
        // On a surface nobody sees, as in a window: the rows read as text to a screen reader, each with the player's words.
        using (var hosted = Hosted(window))
        {
            var rows = Visuals(Control<ItemsControl>(window, "RunPlayers")).OfType<Label>().ToArray();
            Check(rows.Length == 5 && rows.All(l => !l.Focusable && UIElementAutomationPeer.CreatePeerForElement(l) is { } peer && peer.IsControlElement() && peer.IsContentElement()) && UIElementAutomationPeer.CreatePeerForElement(rows[1]).GetName() == "Kaelen · KaelenAlt · Sorcerer · Lv 50 · live from the game: 72 Odyle now · short 8", "a row for screen readers: " + rows.Select(AutomationProperties.GetName).ElementAtOrDefault(1));
            // The keyboard opens the list of characters, and only the open list is chosen from; a refresh leaves an open one alone.
            var bring = Control<ComboBox>(window, "RunBringInput"); var listed = bring.ItemsSource;
            var down = new KeyEventArgs(Keyboard.PrimaryDevice, hosted.Source, 0, Key.Down) { RoutedEvent = Keyboard.PreviewKeyDownEvent }; bring.RaiseEvent(down);
            Check(down.Handled && bring.IsDropDownOpen && Chosen(window) == "", "the arrows open the list instead of choosing");
            HostedCard.Settle(); var spoken = UIElementAutomationPeer.CreatePeerForElement(bring).GetChildren().Select(c => c.GetName()).Where(n => n.Length > 0).ToArray();
            Check(spoken.SequenceEqual(((RunCharacter[])listed).Select(c => c.ToString())) && spoken[0].StartsWith("My best · TestHero · 390", StringComparison.Ordinal), "a screen reader hears each character with its Odyle: " + string.Join(" | ", spoken));
            var more = room.Members[0] with { Characters = [.. room.Members[0].Characters, Player("c4", "u", "Fourth", 500)] };
            Fetched(window, room with { Members = [more, .. room.Members[1..]] });
            Check(bring.IsDropDownOpen && ReferenceEquals(listed, bring.ItemsSource), "a refresh changes nothing in an open list");
            // It says it closed once it faded out.
            bring.IsDropDownOpen = false; await Until(() => ((RunCharacter[])bring.ItemsSource).Length == 5, 200);
            Check(((RunCharacter[])bring.ItemsSource)[^1].Id == "c4" && Chosen(window) == "", "closed, it has what came meanwhile");
        }
        foreach (var name in new[] { "RunCantButton", "RunRoomButton", "RunBringInput" }) Check(Control<System.Windows.Controls.Control>(window, name) is { Focusable: true, IsTabStop: true } control && (AutomationProperties.GetName(control).Length > 0 || control is Button { Content: string { Length: > 2 } }), "the keyboard reaches " + name + ", and it has a name");
        // Open, it stays so through a refresh that changes nothing (the same rows) and one that brings a sooner run you go to.
        Fetched(window, RunRoom(start, ["l", "k", "n", "b", "e", "u"], ["u"]) with { Members = room.Members });
        Check(Seen(window, "RunDetails") && ReferenceEquals(players, Control<ItemsControl>(window, "RunPlayers").ItemsSource), "a refresh with nothing new keeps the rows");
        var sooner = new PlannedRun("run8", "Ice Cave", Stamp(start.AddMinutes(-20)), "", "l", ["u"], [], [], []);
        Fetched(window, room with { Runs = [sooner, .. room.Runs!] });
        Check(Seen(window, "RunDetails") && Text("RunChipLabel").Text.StartsWith("Fire Temple · ", StringComparison.Ordinal), "the open run stays under the pointer: " + Text("RunChipLabel").Text);
        Click(window, "RunToggle");
        Check(!Seen(window, "RunDetails") && Control<ItemsControl>(window, "RunPlayers").ItemsSource is null && Text("RunChipLabel").Text.StartsWith("Ice Cave · ", StringComparison.Ordinal), "the next click closes it, and the soonest run takes its place");
        // The seconds between change only the countdown: what a click or a refresh counted is not counted again.
        Fetched(window, room); Click(window, "RunToggle"); players = (RunPlayer[])Control<ItemsControl>(window, "RunPlayers").ItemsSource; var counted = Field("runCountedAt").GetValue(window);
        for (var i = 0; i < 5; i++) Call(window, "Tick");
        Check(Equals(counted, Field("runCountedAt").GetValue(window)) && ReferenceEquals(players, Control<ItemsControl>(window, "RunPlayers").ItemsSource), "a second passing counts nobody again");
        Field("runCountedAt").SetValue(window, DateTimeOffset.UtcNow.AddSeconds(-31)); Call(window, "Tick");
        Check(!Equals(counted, Field("runCountedAt").GetValue(window)), "twice a minute it does, since a live player goes stale by the time alone");
        // Gone while open: cancelled, and nothing is left open for the next one.
        Fetched(window, room with { Runs = [] });
        Check(!Seen(window, "RunHead") && !Seen(window, "RunDetails") && Seen(window, "RunChipNotice") && Field("openRun").GetValue(window) is null, "a run cancelled while open closes with its notice");
        // A viewer reads it all and finds only the way to the room.
        ShowRun(window, new RunServer { Room = () => RunRoom(start, ["l", "k"], [], "viewer") }); Click(window, "RunToggle");
        Check(Seen(window, "RunDetails") && !Seen(window, "RunGoingButton") && !Seen(window, "RunCantButton") && !Seen(window, "RunBringPanel") && Seen(window, "RunRoomButton") && ((RunPlayer[])Control<ItemsControl>(window, "RunPlayers").ItemsSource).Length == 2, "a viewer only reads");
        // A server from before those answers: it is joined and left, and nothing it would refuse is offered.
        var old = RunRoom(start, ["l", "k"], []); ShowRun(window, new RunServer { Room = () => old with { ClassRoles = null, Runs = [old.Runs![0] with { Picks = null, Cant = null, Waiting = null }] } }); Click(window, "RunToggle");
        Check(Seen(window, "RunGoingButton") && !Seen(window, "RunCantButton") && !Seen(window, "RunBringPanel") && !Seen(window, "RunWaitingLabel"), "an older server is offered no answer it does not know");
        Localizer.Use("cs");
        try { Fetched(window, room); Check(Text("RunCountsLabel").Text == "jde 5/5 · čeká 1 · ≈3 připravení" && (string)Control<Button>(window, "RunCantButton").Content == "Nemůžu" && Text("RunWaitingLabel").Text == "Na místo čeká: ty", "in Czech: " + Text("RunCountsLabel").Text); }
        finally { Localizer.Use("en"); }
    }
    // The card on a surface of its own that is never shown: loaded and laid out as in a window, for what only a loaded
    // control does (a list dropping down, the tree a screen reader sees). Disposed, the window has its content back.
    static HostedCard Hosted(MainWindow window) => new(window);
    sealed class HostedCard : IDisposable
    {
        readonly MainWindow window; readonly FrameworkElement card;
        public HwndSource Source { get; }
        public HostedCard(MainWindow window)
        {
            this.window = window; card = (FrameworkElement)window.Content; window.Content = null;
            Source = new(new HwndSourceParameters("run check") { WindowStyle = unchecked((int)0x80000000), Width = (int)MainWindow.CardWidth, Height = 900, PositionX = -3000, PositionY = -3000 }) { RootVisual = card };
            card.UpdateLayout(); Settle();
        }
        public static void Settle() => System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        public void Dispose() { Source.RootVisual = null; Source.Dispose(); window.Content = card; }
    }

    static async Task RunAnswersScenario(MainWindow window)
    {
        var start = DateTimeOffset.UtcNow.AddMinutes(50); var room = RunRoom(start, ["l", "k"], []);
        var server = new RunServer { Room = () => room }; ShowRun(window, server); Click(window, "RunToggle");
        var bring = Control<ComboBox>(window, "RunBringInput"); var going = Control<Button>(window, "RunGoingButton"); var cant = Control<Button>(window, "RunCantButton"); var status = Control<TextBlock>(window, "StatusLabel");
        Check(Seen(window, "RunBringPanel") && Chosen(window) == "" && ((RunCharacter[])bring.ItemsSource).Select(c => c.Id).SequenceEqual(["", "c1", "c2", "c3"]), "your characters shared in the room, your best one first");
        // Chosen before joining: nothing is sent, the card's cubes follow, and refreshes keep the choice until Join takes it along.
        bring.SelectedValue = "c2"; await Task.Delay(50);
        Check(server.Sent.Count == 0 && Control<TextBlock>(window, "RunCubesLabel").Text == "3 cubes at 80 Odyle each · Kaelina", "a choice before joining waits: " + string.Join(" ", server.Sent) + " / " + Control<TextBlock>(window, "RunCubesLabel").Text);
        Fetched(window, room = RunRoom(start, ["l", "k", "b"], [])); await (Task)Call(window, "RefreshPartyAsync", new object?[] { null }!)!;
        Check(Chosen(window) == "c2" && server.Sent.Count == 0, "through refreshes: " + Chosen(window));
        server.Answer = () => { room = RunRoom(start, ["l", "k", "b", "u"], [], picks: new() { ["u"] = "c2" }); return Task.FromResult(Json(HttpStatusCode.OK, "{}")); };
        Click(window, "RunGoingButton"); await Until(() => going.IsEnabled && server.Sent.Count == 1, 200);
        Check(server.Sent[^1] == """{"roomId":"r1","id":"run9","going":true,"character":"c2"}""" && (string)going.Content == "Leave" && Chosen(window) == "c2" && Field("runPick").GetValue(window) is null, "Join names it, and the server's pick takes over: " + server.Sent[^1]);
        // Joined, a choice goes out at once, once, and shows while it is on its way; the answers wait for it.
        var gate = new TaskCompletionSource<HttpResponseMessage>(); server.Answer = () => gate.Task;
        bring.SelectedValue = "c1"; Fetched(window, room);
        Check(server.Sent.Count == 2 && server.Sent[^1] == """{"roomId":"r1","id":"run9","going":true,"character":"c1"}""" && Chosen(window) == "c1" && !going.IsEnabled && !cant.IsEnabled && !bring.IsEnabled, "a refresh meanwhile does not take it back: " + Chosen(window));
        Click(window, "RunCantButton"); room = RunRoom(start, ["l", "k", "b", "u"], [], picks: new() { ["u"] = "c1" }); gate.SetResult(Json(HttpStatusCode.OK, "{}")); await Until(() => going.IsEnabled, 200);
        Check(server.Sent.Count == 2 && Chosen(window) == "c1", "one answer at a time");
        // Back to the best one: the pick is dropped, which is an answer without a character.
        server.Answer = () => { room = RunRoom(start, ["l", "k", "b", "u"], []); return Task.FromResult(Json(HttpStatusCode.OK, "{}")); };
        bring.SelectedValue = ""; await Until(() => server.Sent.Count == 3 && going.IsEnabled, 200);
        Check(server.Sent[^1] == """{"roomId":"r1","id":"run9","going":true}""" && Chosen(window) == "", "your best one drops the pick: " + server.Sent[^1]);
        // One the server refuses says why, and the card shows the server's pick again.
        server.Answer = () => Task.FromResult(Json(HttpStatusCode.BadRequest, """{"status":400,"message":"Pick a character you share in this room."}"""));
        bring.SelectedValue = "c3"; await Until(() => server.Sent.Count == 4 && going.IsEnabled, 200);
        Check(status.Text == "Pick a character you share in this room." && Chosen(window) == "", "a refused choice: " + status.Text + " / " + Chosen(window));
        // Cannot come, which leaves the run too, and taking it back.
        server.Answer = () => { room = RunRoom(start, ["l", "k", "b"], [], cant: server.Sent[^1].Contains("true") ? ["u"] : []); return Task.FromResult(Json(HttpStatusCode.OK, "{}")); };
        Click(window, "RunCantButton"); await Until(() => server.Sent.Count == 5 && going.IsEnabled, 200);
        Check(server.Sent[^1] == """{"roomId":"r1","id":"run9","cant":true}""" && (string)cant.Content == "Can't come ✓" && (string)going.Content == "Join", "Can't come: " + server.Sent[^1] + " / " + cant.Content);
        Click(window, "RunCantButton"); await Until(() => server.Sent.Count == 6 && going.IsEnabled, 200);
        Check(server.Sent[^1] == """{"roomId":"r1","id":"run9","cant":false}""" && (string)cant.Content == "Can't come", "taken back: " + server.Sent[^1]);
        // Chosen here but joined on the dashboard with another one: the server's pick shows, not the one chosen before.
        bring.SelectedValue = "c2"; Fetched(window, RunRoom(start, ["l", "k", "b", "u"], [], picks: new() { ["u"] = "c1" }));
        Check(Chosen(window) == "c1", "joined on the dashboard with another character: " + Chosen(window)); Fetched(window, room);
        // Refreshed, not answered: what the player sees selected was never sent by the card itself.
        Check(server.Sent.Count == 6, "no refresh sends an answer: " + string.Join(" ", server.Sent));
        // A server that does not answer: the app's own words, in Czech too, never .NET's; the choice waits for the next try.
        bring.SelectedValue = "c2"; server.Answer = RunServer.TimesOut; Click(window, "RunGoingButton"); await Until(() => server.Sent.Count == 7 && going.IsEnabled, 200);
        Check(status.Text == "The server did not answer in time." && Chosen(window) == "c2" && (string)going.Content == "Join", "a timeout: " + status.Text);
        Localizer.Use("cs"); Click(window, "RunGoingButton"); await Until(() => server.Sent.Count == 8 && going.IsEnabled, 200);
        Check(status.Text == "Server neodpověděl včas." || status.Text == Localizer.T("The server did not answer in time.") && status.Text != "The server did not answer in time.", "a timeout in Czech: " + status.Text);
        Localizer.Use("en");
    }

    // An answer that ends after a disconnect or an account switch, well or not, is no longer the card's (#126).
    static async Task RunAnswerGoneScenario(MainWindow window)
    {
        var start = DateTimeOffset.UtcNow.AddMinutes(50); var status = Control<TextBlock>(window, "StatusLabel"); var going = Control<Button>(window, "RunGoingButton");
        foreach (var fails in new[] { true, false })
        {
            var gate = new TaskCompletionSource<HttpResponseMessage>(); var server = new RunServer { Room = () => RunRoom(start, ["l", "k"], []), Answer = () => gate.Task };
            HttpResponseMessage Late() => fails ? Json(HttpStatusCode.NotFound, """{"status":404,"message":"This run is no longer planned."}""") : Json(HttpStatusCode.OK, "{}");
            // Disconnected while it is on its way.
            ShowRun(window, server); Click(window, "RunGoingButton"); await Until(() => server.Sent.Count == 1, 200);
            await (Task)Call(window, "DisconnectAsync", "Disconnected.", true)!; gate.TrySetResult(Late()); await Task.Delay(150);
            Check(status.Text == "Disconnected." && !Seen(window, "RunChipBox") && server.Refreshes == 0, $"an answer that ends after a disconnect (failing: {fails}) says nothing: " + status.Text);
            // Another account took over: its own run answers at once, and the first one's answer changes nothing there.
            gate = new(); ShowRun(window, server); Click(window, "RunToggle"); Control<ComboBox>(window, "RunBringInput").SelectedValue = "c2"; Click(window, "RunGoingButton"); await Until(() => server.Sent.Count == 2, 200);
            var other = new RunServer { Room = () => RunRoom(start, ["l", "u"], []) }; status.Text = ""; ShowRun(window, other);
            Check(going.IsEnabled && !Seen(window, "RunDetails") && Field("runPick").GetValue(window) is null, "the next account's run waits for nobody and starts closed, without a choice");
            gate.TrySetResult(Late()); await Task.Delay(150);
            Check(status.Text == "" && other.Refreshes == 0 && other.Sent.Count == 0 && (string)going.Content == "Going ✓" && going.IsEnabled, $"an answer of the account before (failing: {fails}) shows nothing to the next one: " + status.Text);
        }
        // The same for a ticked task and for loading the checklist; on their own connection they say so in the app's words.
        var task = new TaskItem(new UserTask("t1", "u", "Daily dungeon", "daily"), false, "");
        var tasks = new RunServer { Room = () => RunRoom(start, [], []), Answer = RunServer.TimesOut }; ShowRun(window, tasks);
        await (Task)Call(window, "ToggleTaskAsync", task, true)!;
        Check(status.Text == "Could not update the task: The server did not answer in time.", "a tick that times out: " + status.Text);
        Call(window, "SetTasksShown", true, false); await Task.Delay(50); await (Task)Call(window, "RefreshTasksAsync")!;
        Check(Control<TextBlock>(window, "TasksHint").Text == "Could not load the tasks: The server did not answer in time.", "a checklist that times out: " + Control<TextBlock>(window, "TasksHint").Text);
        var late = new TaskCompletionSource<HttpResponseMessage>(); tasks.Answer = () => late.Task; var ticking = (Task)Call(window, "ToggleTaskAsync", task, true)!;
        status.Text = ""; ShowRun(window, new RunServer { Room = () => RunRoom(start, [], []) }); late.SetResult(Json(HttpStatusCode.InternalServerError, "{}")); await ticking;
        Check(status.Text == "", "a tick of the account before says nothing to the next one: " + status.Text);
        Call(window, "SetTasksShown", false, false);
    }
}
