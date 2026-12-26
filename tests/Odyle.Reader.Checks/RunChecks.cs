using System.Net;
using System.Net.Http;
using System.Reflection;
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
            return Json(HttpStatusCode.OK, route == "/api/odyle/rooms" ? JsonSerializer.Serialize(new { rooms = new[] { Room().Room }, odylePerCube = 40, clock = NoTickSoon }, web) : "{}");
        }
        public static Task<HttpResponseMessage> TimesOut() => Task.FromException<HttpResponseMessage>(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout of 12 seconds elapsing."));
    }
    // The natural pool's only tick is half a day away: these scenarios run at any time of the day, and what a tick before the
    // start or since the last reading brings is the Core checks', whose clock stands still.
    static ClockRules NoTickSoon => ClockRules.Default with { TickHours = [(DateTimeOffset.UtcNow.Hour + 12) % 24] };
    static PartyApi ShowRun(MainWindow window, RunServer server)
    {
        var current = new PartyApi("http://127.0.0.1:8090", "token", null, server); window.Link.Api = current; Field("clockRules").SetValue(window, NoTickSoon);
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
        bool Says(string end) => System.Text.RegularExpressions.Regex.IsMatch(AutomationProperties.GetName(toggle), @"^Fire Temple · in (49|50)m · The evening expedition · 5/5 going · 1 waiting · ≈3 ready · 4 cubes at 80 Odyle each · " + end + "$");
        Check(toggle.Focusable && toggle.IsTabStop && Says("show the details"), "it says what the row shows, then what a press does: " + AutomationProperties.GetName(toggle));
        Click(window, "RunToggle");
        Check(Seen(window, "RunDetails") && Says("hide the details") && (string)Control<Button>(window, "RunGoingButton").Content == "Leave", "a click opens it in place, and the answer says what it does");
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
        string Strip() => string.Concat(Text("CompactRun").Inlines.OfType<System.Windows.Documents.Run>().Select(r => r.Text));
        bool Soon(string text) => System.Text.RegularExpressions.Regex.IsMatch(text, @"^(RUN )?(29|30):\d\d$");
        Check(Seen(window, "RunDetails") && Text("RunChipLabel").Text.StartsWith("Fire Temple · ", StringComparison.Ordinal), "the open run stays under the pointer: " + Text("RunChipLabel").Text);
        // The tile, compact mode and the Discord status go by the next run meanwhile, at that run's own cost.
        Check(Soon(Text("RunCountdown").Text), "the tile counts down to the next run: " + Text("RunCountdown").Text);
        Call(window, "SetCompact", true, false); Call(window, "RenderCompact");
        Check(Soon(Strip()) && Text("CompactCubes").Text == "9 cubes" && Text("CompactRun").ToolTip is null, "compact mode too: " + Strip() + " / " + Text("CompactCubes").Text);
        Call(window, "SetCompact", false, false);
        Check(Seen(window, "RunDetails") && Text("RunChipLabel").Text.StartsWith("Fire Temple · ", StringComparison.Ordinal), "back from compact mode it is still open");
        Check(DiscordState(window)?.StartsWith("Ice Cave · in ", StringComparison.Ordinal) == true, "and the Discord status: " + DiscordState(window));
        Click(window, "RunToggle");
        Check(!Seen(window, "RunDetails") && Control<ItemsControl>(window, "RunPlayers").ItemsSource is null && Text("RunChipLabel").Text.StartsWith("Ice Cave · ", StringComparison.Ordinal), "the next click closes it, and the soonest run takes its place");
        // The seconds between change only the countdown: what a click or a refresh counted is not counted again.
        Fetched(window, room); Click(window, "RunToggle"); players = (RunPlayer[])Control<ItemsControl>(window, "RunPlayers").ItemsSource; var counted = Field("runCountedAt").GetValue(window);
        for (var i = 0; i < 5; i++) Call(window, "Tick");
        Check(Equals(counted, Field("runCountedAt").GetValue(window)) && ReferenceEquals(players, Control<ItemsControl>(window, "RunPlayers").ItemsSource), "a second passing counts nobody again");
        Field("runCountedAt").SetValue(window, DateTimeOffset.UtcNow.AddSeconds(-31)); Call(window, "Tick");
        Check(!Equals(counted, Field("runCountedAt").GetValue(window)), "twice a minute it does, since a live player goes stale by the time alone");
        // The start itself: from that second on nobody is ready or short, without waiting for a refresh. The server's clock
        // goes past it here, since a start a moment ahead would depend on how fast the checks run.
        var due = RunRoom(start, ["l", "k", "u"], []); Call(window, "ForgetRun"); Fetched(window, due); Click(window, "RunToggle");
        Check(Text("RunCountsLabel").Text == "3/5 going · 2 ready" && ((RunPlayer[])Control<ItemsControl>(window, "RunPlayers").ItemsSource)[1].Row.Lacks == "short 8", "before the start: " + Text("RunCountsLabel").Text);
        var offset = Field("serverOffset"); var kept = offset.GetValue(window); offset.SetValue(window, TimeSpan.FromMinutes(51)); Call(window, "Tick"); var begun = (RunPlayer[])Control<ItemsControl>(window, "RunPlayers").ItemsSource;
        Check(Text("RunCountsLabel").Text == "3/5 going" && Text("RunCountsLabel").ToolTip is null && begun.All(p => p.Row is { Lacks: "", Ready: false }) && begun[1].Row.Odyle == "≈72" && !Seen(window, "RunEveryoneLabel"), "from the start on: " + Text("RunCountsLabel").Text);
        Check(((string)Control<ComboBox>(window, "RunBringInput").ToolTip).Contains("their Odyle now", StringComparison.Ordinal), "and in the list: " + Control<ComboBox>(window, "RunBringInput").ToolTip);
        offset.SetValue(window, kept); Call(window, "ForgetRun"); Fetched(window, room); Click(window, "RunToggle");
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
    // control does (a list dropping down, the tree a screen reader sees). The surface is a message-only window, which can
    // hold the keyboard in this process but never come in front of another program, and its list drops down fully
    // transparent: these checks also run on a PC somebody plays on. Disposed, the window has its content back.
    static HostedCard Hosted(MainWindow window) => new(window);
    sealed class HostedCard : IDisposable
    {
        readonly MainWindow window; readonly FrameworkElement card;
        public HwndSource Source { get; }
        public HostedCard(MainWindow window)
        {
            this.window = window; card = (FrameworkElement)window.Content; window.Content = null;
            Source = new(new HwndSourceParameters("run check") { ParentWindow = new IntPtr(-3), WindowStyle = 0, Width = (int)MainWindow.CardWidth, Height = 900 }) { RootVisual = card };
            card.UpdateLayout(); Settle();
            foreach (var list in Tree(card).OfType<ComboBox>()) { list.ApplyTemplate(); ((Popup)list.Template.FindName("PART_Popup", list)).Child.Opacity = 0; }
        }
        public static void Settle() => System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        public void Dispose() { Source.RootVisual = null; Source.Dispose(); window.Content = card; }
    }

    // The state line Discord would show, for the character on the card.
    static string? DiscordState(MainWindow window)
    {
        var game = window.Attribution; Call(window, "SetDiscordStatus", true, false); Field("capture").SetValue(window, new PacketCapture()); Field("gamePresent").SetValue(window, true);
        game.ConnectionNamed = true; game.GameName = "TestHero"; game.GameKey = game.DetectedKey = game.OwnerKey = "TestHero|2304";
        try { return ((DiscordActivity?)Call(window, "PresenceNow"))?.State; }
        finally { Field("capture").SetValue(window, null); Field("gamePresent").SetValue(window, false); game.Reset(); Call(window, "SetDiscordStatus", false, false); }
    }

    // Where something of the card is on the screen, near its left end; and a mouse press at a place of the screen: on what is
    // there now, unless the card takes it away. Answers what was pressed, "" for nothing. The time is the message's.
    static Point Aim(MainWindow window, string name)
    {
        var target = Control<FrameworkElement>(window, name); var at = target.TranslatePoint(new Point(30, target.ActualHeight / 2), Control<Border>(window, "RootBorder"));
        return new(window.Left + at.X, window.Top + at.Y);
    }
    static ButtonBase? Under(MainWindow window, Point at)
    {
        var hit = Control<Border>(window, "RootBorder").InputHitTest(new Point(at.X - window.Left, at.Y - window.Top)) as DependencyObject;
        while (hit is not null and not ButtonBase) hit = hit is System.Windows.Media.Visual ? System.Windows.Media.VisualTreeHelper.GetParent(hit) : LogicalTreeHelper.GetParent(hit);
        return hit as ButtonBase;
    }
    static bool Ignored(UIElement on, int time)
    {
        var press = new MouseButtonEventArgs(Mouse.PrimaryDevice, time, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent }; on.RaiseEvent(press);
        return press.Handled;
    }
    static string PressAt(MainWindow window, Point at, int time)
    {
        if (Under(window, at) is not { IsEnabled: true } button || Ignored(button, time)) return "";
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); return button.Name;
    }
    // At the bottom edge the opened run pushes the card up by its own height, and Can't come lands where the row was: the
    // second press of a double-click there answers nothing.
    static async Task RunPressScenario(MainWindow window)
    {
        var start = DateTimeOffset.UtcNow.AddMinutes(50); var room = RunRoom(start, ["l", "u"], []); var server = new RunServer { Room = () => room }; ShowRun(window, server);
        new WindowInteropHelper(window).EnsureHandle(); using var hosted = new HostedCard(window); var card = Control<Border>(window, "RootBorder"); var screen = new ScreenArea(0, 0, 1600, 1000);
        void Settled() { card.UpdateLayout(); Call(window, "Place", MainWindow.CardWidth, card.DesiredSize.Height, screen); }
        // The presses are timed from the moment the card itself took for its move (MovedUnder), not from one read after it:
        // held up between the two on a busy PC, a press meant for half a double-click later came after it.
        int Moves()
        {
            var from = Environment.TickCount64; Settled(); var taken = (long?)typeof(MovedUnder).GetField("movedAt", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Field("movedUnder").GetValue(window));
            Check(taken >= from && taken <= Environment.TickCount64, $"the card takes the time as it moves: {taken}, from {from}"); return unchecked((int)(taken ?? 0));
        }
        var twice = (int)GetDoubleClickTime(); window.Left = 100; window.Top = 1000 - card.DesiredSize.Height; Settled(); var low = window.Top;
        var at = Aim(window, "RunToggle"); var time = Environment.TickCount;
        Check(PressAt(window, at, time) == "RunToggle" && Seen(window, "RunDetails"), "a press where nothing moved opens the run"); var moved = Moves();
        Check(window.Top < low && Under(window, at)?.Name == "RunCantButton", $"the card moved from {low} to {window.Top}, and under the pointer is now {Under(window, at)?.Name}");
        Check(PressAt(window, at, moved) == "" && PressAt(window, at, time) == "" && PressAt(window, at, moved + twice / 2) == "" && PressAt(window, at, moved + twice - 1) == "" && server.Sent.Count == 0 && Seen(window, "RunDetails"), "the second press does nothing, however late it is handled: " + string.Join(" ", server.Sent));
        // The rest of the card too, and the open list; the keyboard goes on.
        var bring = Control<ComboBox>(window, "RunBringInput"); Check(Ignored(bring, moved) && Ignored(Control<Button>(window, "ReaderChip"), moved) && Ignored(Control<Button>(window, "NpcapLink"), moved), "nor on the list or any other button");
        bring.IsDropDownOpen = true; HostedCard.Settle(); Check(Ignored((ComboBoxItem)bring.ItemContainerGenerator.ContainerFromIndex(1), moved), "nor on a character of the open list"); bring.IsDropDownOpen = false;
        var space = new KeyEventArgs(Keyboard.PrimaryDevice, hosted.Source, moved, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent }; Control<Button>(window, "RunToggle").Focus(); Control<Button>(window, "RunToggle").RaiseEvent(space); moved = Moves();
        Check(!Seen(window, "RunDetails") && window.Top == low, "the keyboard closes the run at once, and the card is back");
        // Closing moved it too. After the time of a double-click the mouse works again.
        Check(PressAt(window, at, moved) == "" && PressAt(window, at, moved + twice - 1) == "" && !Seen(window, "RunDetails"), "a press right after closing does not open it again");
        Check(PressAt(window, at, moved + twice) == "RunToggle" && Seen(window, "RunDetails"), "a press after that time does");
        moved = Moves(); Check(PressAt(window, at, moved + twice) == "RunCantButton", "and one on Can't come answers"); await Until(() => server.Sent.Count == 1, 200);
        Check(server.Sent[0].Contains("\"cant\":true"), "as the player asked: " + server.Sent[0]);
    }

    // The keyboard after an answer: back on what gave it, though that was disabled while the answer was on its way.
    // On a card that scrolls too: there a disabled button hands the keyboard to what scrolls around it, which is nowhere either.
    static Task RunFocusScenario(MainWindow window) => RunFocus(window, scrolls: false);
    static Task RunFocusScrollingScenario(MainWindow window) => RunFocus(window, scrolls: true);
    static async Task RunFocus(MainWindow window, bool scrolls)
    {
        if (scrolls) Control<Border>(window, "RootBorder").MaxHeight = 300;
        var start = DateTimeOffset.UtcNow.AddMinutes(50); var room = RunRoom(start, ["l", "k"], []);
        var server = new RunServer { Room = () => room }; ShowRun(window, server); Click(window, "RunToggle"); Call(window, "RunGoing_Click", window, new RoutedEventArgs()); await Until(() => server.Sent.Count == 1 && Control<Button>(window, "RunGoingButton").IsEnabled, 200);
        using var hosted = new HostedCard(window); var inFront = true; Check(Control<ScrollViewer>(window, "CardScroll").Focusable == scrolls, "whether the card scrolls: " + scrolls); Field("cardInFront").SetValue(window, (Func<bool>)(() => inFront));
        foreach (var name in new[] { "RunGoingButton", "RunCantButton" })
        {
            var button = Control<Button>(window, name); var gate = new TaskCompletionSource<HttpResponseMessage>(); server.Answer = () => gate.Task; var sent = server.Sent.Count;
            button.Focus(); Check(button.IsKeyboardFocused, "the keyboard is on " + name);
            Click(window, name); await Until(() => server.Sent.Count == sent + 1, 200); HostedCard.Settle();
            Check(!button.IsEnabled && !button.IsKeyboardFocused, name + " is off while its answer is on its way, and lost the keyboard to " + Keyboard.FocusedElement); Check(!scrolls || Keyboard.FocusedElement == Control<ScrollViewer>(window, "CardScroll"), "to the scrolling card");
            gate.SetResult(Json(HttpStatusCode.OK, "{}")); await Until(() => button.IsEnabled, 200);
            Check(button.IsKeyboardFocused, name + " has the keyboard again: " + Keyboard.FocusedElement);
        }
        // Another program came in front while the answer was on its way: the card asks for no keyboard, which could raise it.
        var asked = Control<Button>(window, "RunCantButton"); var late = new TaskCompletionSource<HttpResponseMessage>(); server.Answer = () => late.Task;
        asked.Focus(); Click(window, "RunCantButton"); HostedCard.Settle(); inFront = false; var focus = 0; void Counts(object sender, KeyboardFocusChangedEventArgs e) => focus++;
        var root = Control<Border>(window, "RootBorder"); root.AddHandler(Keyboard.GotKeyboardFocusEvent, (KeyboardFocusChangedEventHandler)Counts, handledEventsToo: true);
        late.SetResult(Json(HttpStatusCode.OK, "{}")); await Until(() => asked.IsEnabled, 200); HostedCard.Settle();
        Check(focus == 0 && !asked.IsKeyboardFocused, "another program is in front: no Focus(), but the keyboard went to " + Keyboard.FocusedElement);
        inFront = true; root.RemoveHandler(Keyboard.GotKeyboardFocusEvent, (KeyboardFocusChangedEventHandler)Counts);
        // A choice from the open list, for a run not joined and for one joined, where it is an answer.
        var bring = Control<ComboBox>(window, "RunBringInput"); server.Answer = () => Task.FromResult(Json(HttpStatusCode.OK, "{}"));
        foreach (var joined in new[] { false, true })
        {
            if (joined) { room = RunRoom(start, ["l", "k", "u"], []); Fetched(window, room); }
            var sent = server.Sent.Count; bring.Focus(); bring.IsDropDownOpen = true; HostedCard.Settle();
            ((ComboBoxItem)bring.ItemContainerGenerator.ContainerFromIndex(2)).Focus(); HostedCard.Settle();
            if (joined) server.Answer = () => { room = RunRoom(start, ["l", "k", "u"], [], picks: new() { ["u"] = "c2" }); return Task.FromResult(Json(HttpStatusCode.OK, "{}")); };
            bring.SelectedValue = "c2"; bring.IsDropDownOpen = false; await Until(() => server.Sent.Count == sent + (joined ? 1 : 0) && bring.IsEnabled, 200); await Task.Delay(400);
            Check(bring.IsKeyboardFocused && Chosen(window) == "c2", $"after a choice (joined: {joined}) the keyboard is on the list: " + Keyboard.FocusedElement);
        }
        // Meanwhile the player went elsewhere: the keyboard stays there.
        var last = new TaskCompletionSource<HttpResponseMessage>(); server.Answer = () => last.Task; var leave = Control<Button>(window, "RunGoingButton"); leave.Focus(); Click(window, "RunGoingButton");
        var elsewhere = Control<Button>(window, "RunRoomButton"); elsewhere.Focus(); last.SetResult(Json(HttpStatusCode.OK, "{}")); await Until(() => leave.IsEnabled, 200);
        Check(elsewhere.IsKeyboardFocused, "an answer takes the keyboard from nobody: " + Keyboard.FocusedElement);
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
