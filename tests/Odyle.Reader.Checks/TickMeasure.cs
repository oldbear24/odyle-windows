using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Odyle.Core;
using Odyle.Reader;

// What the app costs while it stays open beside the game (#128; the results are in docs/performance.md). Measured with
// made-up players on a surface nobody sees: no window opens, nothing is captured, played, told or sent.
//   --measure-tick <state>    a few hundred seconds one after another in one state (tray, idle, party or compact, or growth for
//                             bigger rooms): the time and the garbage of one, by part, and of one realtime message;
//                             "+names" hides the names, "+column" puts compact mode's players under each other
//   --measure-seconds <state> 50 real seconds in one state (also "-quiet", without readings and messages) with the messages such
//                             rooms send: the process's CPU, its garbage and collections, and the longest the window's thread
//                             was busy at once
// The numbers are this PC's: they fail nothing and CI does not run them.
static partial class ReaderChecks
{
    sealed record Cost(double Code, double Layout, long Bytes, int Collections) { public double Total => Code + Layout; }
    // A card in one state, drawn into a message-only window (which Windows never shows), so its layout and drawing run as on
    // screen up to where the picture is handed to WPF's render thread.
    sealed class TickBench : IDisposable
    {
        const BindingFlags Own = BindingFlags.Instance | BindingFlags.NonPublic;
        public readonly MainWindow Window; public readonly int Players; public readonly string State;
        readonly PacketCapture capture = new(); readonly HostedCard hosted; readonly FrameworkElement card; readonly DispatcherTimer clock;
        readonly Func<string, RealtimeNews, Task> news; readonly Action<PacketCapture, PacketCandidate> read;
        TimeSpan passed; int told, readings; string stopped = "";
        // From here on one player's reader has stopped.
        public void Stopped() => stopped = "x5";
        // The second as the window runs it, and what a player with the Discord status on adds (Discord itself is never told here).
        public readonly Action Tick; public readonly (string Name, Action Run)[] Parts;
        public bool Compact => State.StartsWith("compact", StringComparison.Ordinal);
        public TickBench(string state, int players)
        {
            State = state; Players = players; Window = NewWindow(); Window.Names.On = state.Contains("+names", StringComparison.Ordinal); if (state.Contains("+column", StringComparison.Ordinal)) Set("preferences", new Preferences(Strip: new(Column: true))); clock = (DispatcherTimer)Field("clock").GetValue(Window)!; clock.Stop();
            Action Part(string name) { var method = typeof(MainWindow).GetMethod(name, Own)!; return method.ReturnType == typeof(void) ? method.CreateDelegate<Action>(Window) : () => method.Invoke(Window, null); }
            var second = Part("Tick"); var status = typeof(MainWindow).GetMethod("PresenceNow", Own)!.CreateDelegate<Func<DiscordActivity?>>(Window);
            Tick = () => { second(); _ = status(); };
            string[] shown = ["RenderPill", "RenderAlts", "RenderClock", "RenderCompact", "TickTasks", "RenderRetry", "RenderBusy"], always = ["RenderRunChip", "RenderDiscord", "FollowUnnamed", "FollowReader"];
            Parts = [.. (state == "tray" ? always : [.. shown.Where(p => p != (Compact ? "RenderAlts" : "RenderCompact")), .. always]).Where(p => typeof(MainWindow).GetMethod(p, Own) is not null).Select(p => (p, Part(p))), ("PresenceNow", () => _ = status())];
            news = typeof(MainWindow).GetMethod("OnNewsAsync", Own)!.CreateDelegate<Func<string, RealtimeNews, Task>>(Window); read = typeof(MainWindow).GetMethod("OnCandidate", Own)!.CreateDelegate<Action<PacketCapture, PacketCandidate>>(Window);
            Fill(); hosted = new HostedCard(Window); card = (FrameworkElement)hosted.Source.RootVisual;
            // What the card inherits from its window, and the window's way of taking the content's size.
            System.Windows.Documents.TextElement.SetFontFamily(card, Window.FontFamily); System.Windows.Documents.TextElement.SetFontSize(card, Window.FontSize); System.Windows.Documents.TextElement.SetForeground(card, Window.Foreground);
            TextOptions.SetTextFormattingMode(card, TextFormattingMode.Display); TextOptions.SetTextRenderingMode(card, TextRenderingMode.ClearType); card.UseLayoutRounding = true;
            hosted.Source.SizeToContent = SizeToContent.WidthAndHeight;
            // In the tray the window is hidden and its card with it: laid out when it changes, never drawn.
            if (state == "tray") card.Visibility = Visibility.Hidden; else Shown(true);
            HostedCard.Settle();
        }
        // IsVisible of a window that is on screen; this one never is.
        void Shown(bool on) => typeof(UIElement).GetMethod("WriteFlag", Own)!.Invoke(Window, [Enum.Parse(typeof(UIElement).Assembly.GetType("System.Windows.CoreFlags")!, "IsVisibleCache"), on]);
        // You play c1 of eight characters. Idle: alone. Otherwise two rooms share the other players: a party of four with you, a
        // force around it, every second one telling where it is; and a run you go to, opened on the card with your characters and
        // the checklist.
        void Fill()
        {
            var now = DateTimeOffset.UtcNow; var idle = State == "idle"; var server = new QuietServer();
            Set("accountId", "u"); Set("accountName", "Sample account"); Set("currentCharacterId", "c1"); Set("activeCharacterId", "c1"); Set("capture", capture); Set("gamePresent", true); Set("gameSince", (DateTimeOffset?)now.AddHours(-1)); Set("publishBlockedUntil", now.AddDays(1));
            Window.Link.Api = new PartyApi("https://party.example", "token", null, server); Conn(Window).DiscordApp = "1"; Call(Window, "SetDiscordStatus", true, false);
            var mine = Enumerable.Range(1, 8).Select(i => (i == 1 ? Player("c1", "u", "TestHero", 390, job: "Chanter") : Player("c" + i, "u", "Character" + i, 90 * i, "saved", "Cleric")) with { GameGroup = i == 1 ? new("p0", "f0") : null }).ToArray();
            string[] jobs = ["Templar", "Cleric", "Chanter", "Ranger", "Sorcerer", "Gladiator"];
            RoomMember Mate(int i, string room) => new("m" + i, "u" + i, "reporter", "Player" + i, [Player("x" + i, "u" + i, "Adventurer" + i, 40 + i * 37 % 800, job: jobs[i % 6]) with
            {
                Location = i % 2 == 0 ? new Place(1110 + i % 4, 10, 20, 30, Source: GameLocation.Load, At: Stamp(now.AddSeconds(-97 * i))) : null, GameGroup = i < 3 ? new("p0", "f0") : i < 8 ? new("p1", "f0") : i < 12 ? new("p2") : null,
            }], true);
            var others = idle ? 0 : Players / 2; Room[] rooms = [new("r1", "The evening expedition", 40, "owner", true, ["c1"]), new("r2", "Sunday raids", 40, "reporter", true, ["c1"])];
            RoomSnapshot Snapshot(int r) => new(rooms[r], [new("m0" + r, "u", "owner", "Sample account", mine, true), .. Enumerable.Range(r * others, others).Select(i => Mate(i, rooms[r].Id))], Stamp(now),
                idle || r > 0 ? [] : [new("run1", "Fire Temple", Stamp(now.AddMinutes(85)), "", "u", ["u", "u0", "u1", "u2", "u5"], [], [], [])], [new("Fire Temple", 80, false, 5)], roles);
            Set("characters", mine); Set("rooms", idle ? rooms[..1] : rooms); Set("snapshots", idle ? new[] { Snapshot(0) } : new[] { Snapshot(0), Snapshot(1) }); Set("maps", new[] { new GameMap(1110, "Altgard"), new GameMap(1111, "Eltnen") });
            Set("checklist", new AccountTasks([.. Enumerable.Range(0, 10).Select(i => new UserTask("t" + i, "u", "A task to do " + i, i % 2 == 0 ? "daily" : "weekly"))], new(), Loaded: true));
            var game = Window.Attribution; game.ConnectionNamed = game.ConnectionRead = true; game.GameName = "TestHero"; game.GameId = 7; game.GameKey = game.DetectedKey = game.OwnerKey = "TestHero|2304";
            game.Latest = new PacketCandidate(390, OdyleDecoder.Version) { Base = 390, Bonus = 0 }; game.LatestAt = now; Reader(now);
            if (!idle) Call(Window, "OnKeys", capture, new KeysObservation(EntryCounts.Of(new(0, 4), new(1, 0), new(8, 19), new(0, 1), new(14, 15), new(13, 25)), CandidateSource.Update));
            ((DispatcherTimer)Field("keysDelay").GetValue(Window)!).Stop();
            Call(Window, "ShowConnected", true); Call(Window, "RenderHero"); Call(Window, "RenderParty");
            if (!idle) { Call(Window, "RunToggle_Click", Window, new RoutedEventArgs()); Call(Window, "AltToggle_Click", Window, new RoutedEventArgs()); Call(Window, "SetTasksShown", true, false); Set("checklist", Field("checklist").GetValue(Window)!); }
            if (Compact) Call(Window, "SetCompact", true, false);
        }
        void Set(string name, object value) => Field(name).SetValue(Window, value);
        // The steps of reading (1.12.0): a capture on six adapters that reads the game.
        void Reader(DateTimeOffset now)
        {
            capture.Looked = new(6, Connected: true); for (var i = 0; i < 6; i++) { capture.CountersOf("adapter" + i).HandleOpened(); capture.CountersOf("adapter" + i).Capturing(); }
            Window.Attribution.ChangedAt = now.AddMinutes(-3);
        }
        // Lets a second pass for a run faster than time: everything the card knows happened a second longer ago. What the two
        // clocks count to the hour (the next +15) is put off by a second instead, so it is written anew as each second does.
        public void Pass()
        {
            var second = TimeSpan.FromSeconds(1); passed += second; Moments.Source = () => Moments.SinceStart() + passed;
            string Back(string at) => Readiness.Parse(at) is { } moment ? Stamp(moment - second) : at;
            // Players who play report every 20 seconds, so they stay live; one of them loads a new map every three minutes.
            // One whose reader stopped (Stopped) was seen 46 to 89 seconds ago, as long as it is listed.
            Character Older(Character c, int at) => c with { LastSeenAt = c.Id != stopped ? c.LastSeenAt : Readiness.Parse(c.LastSeenAt) is { } seen && DateTimeOffset.UtcNow - seen < TimeSpan.FromSeconds(88) ? Back(c.LastSeenAt) : Stamp(DateTimeOffset.UtcNow.AddSeconds(-46)), LastReadingAt = Back(c.LastReadingAt), Location = c.Location is { } place ? place with { At = at == 2 && passed.TotalSeconds % 180 == 0 ? Stamp(DateTimeOffset.UtcNow) : Back(place.At) } : null };
            var snapshots = (RoomSnapshot[])Field("snapshots").GetValue(Window)!; var known = ReferenceEquals(Field("runSnapshots").GetValue(Window), snapshots);
            snapshots = [.. snapshots.Select(s => s with { Members = [.. s.Members.Select((m, i) => m with { Characters = [.. m.Characters.Select(c => Older(c, i))] })], Runs = [.. s.Runs!.Select(r => r with { StartsAt = Back(r.StartsAt) })] })];
            Set("snapshots", snapshots); if (known) Set("runSnapshots", snapshots); Set("characters", ((Character[])Field("characters").GetValue(Window)!).Select(c => Older(c, 0)).ToArray());
            Set("runCountedAt", (DateTimeOffset)Field("runCountedAt").GetValue(Window)! - second); Window.Attribution.LatestAt -= second;
            Control<TextBlock>(Window, "RefillCountdown").Text = "1:23:4" + (int)passed.TotalSeconds % 10; Draw(); Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
        }
        // Layout, OnRender and WPF's own pass over the changed part of the card, up to the render thread.
        public void Draw() { card.UpdateLayout(); Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Loaded); }
        public Cost Of(Action run)
        {
            var collections = GC.CollectionCount(0); var bytes = GC.GetAllocatedBytesForCurrentThread(); var from = Stopwatch.GetTimestamp();
            run(); var ran = Stopwatch.GetTimestamp(); Draw(); var drew = Stopwatch.GetTimestamp();
            return new(Stopwatch.GetElapsedTime(from, ran).TotalMilliseconds, Stopwatch.GetElapsedTime(ran, drew).TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - bytes, GC.CollectionCount(0) - collections);
        }
        // The game's Odyle, another number each time: the most a reading changes on the card.
        public void Read() { var value = 390 - readings++ % 40; read(capture, new PacketCandidate(value, OdyleDecoder.Version) { Base = value, Bonus = 0 }); }
        // A player's heartbeat, and a player's changed reading, as the server's messages.
        public void Heartbeat() { var i = told++ % Players; if ("x" + i == stopped) i++; Tell(RealtimeTopics.Presence, i, $$$"""{"seen":{"x{{{i}}}":"{{{Stamp(DateTimeOffset.UtcNow)}}}"}}"""); }
        public void Changed()
        {
            var i = told++ % Players; var room = ((RoomSnapshot[])Field("snapshots").GetValue(Window)!)[i < Players / 2 ? 0 : 1]; var mate = room.Members.SelectMany(m => m.Characters).First(c => c.Id == "x" + i);
            Tell(RealtimeTopics.Room, i, JsonSerializer.Serialize(new { characters = new[] { mate with { Value = mate.Value + 15, LastReadingAt = Stamp(DateTimeOffset.UtcNow) } } }, JsonSerializerOptions.Web));
        }
        void Tell(string topic, int player, string text) { using var data = JsonDocument.Parse(text); _ = news(topic + (player < Players / 2 ? "r1" : "r2"), RealtimeNews.Parse(data.RootElement)); }
        // The whole card painted by the processor: more than any second asks of the render thread, which paints on the
        // graphics card and only where something changed.
        public double Paint()
        {
            var from = Stopwatch.GetTimestamp(); var picture = new RenderTargetBitmap(Math.Max(1, (int)card.ActualWidth), Math.Max(1, (int)card.ActualHeight), 96, 96, PixelFormats.Pbgra32); picture.Render(card);
            return Stopwatch.GetElapsedTime(from).TotalMilliseconds;
        }
        public string Size => $"{card.ActualWidth:0}x{card.ActualHeight:0}";
        public void StartClock() => clock.Start();
        public void Dispose()
        {
            clock.Stop(); Shown(false); hosted.Dispose(); Moments.Source = Moments.SinceStart; Set("capture", null!); Window.Attribution.Reset(); Window.Attribution.Latest = null; Call(Window, "SetDiscordStatus", false, false);
            Window.Link.Api = null; Set("activeCharacterId", "");
        }
    }
    // Answers everything with nothing; no request of the measurement leaves the process.
    sealed class QuietServer : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("{}", Encoding.UTF8, "application/json") });
    }
    static double At(IEnumerable<double> values, double part) { var sorted = values.Order().ToArray(); return sorted[Math.Min(sorted.Length - 1, (int)(sorted.Length * part))]; }
    static string Row(string name, List<Cost> costs) => string.Create(System.Globalization.CultureInfo.InvariantCulture,
        $"{name,-34} {At(costs.Select(c => c.Code), 0.5),7:0.000} {At(costs.Select(c => c.Layout), 0.5),7:0.000} {At(costs.Select(c => c.Total), 0.5),8:0.000} {costs.Average(c => c.Total),7:0.000} {At(costs.Select(c => c.Total), 0.99),7:0.00} {costs.Max(c => c.Total),7:0.00} {costs.Average(c => c.Bytes) / 1024,8:0.0} {costs.Sum(c => c.Collections),4}");

    static async Task MeasureTick(string chosen)
    {
        const int warm = 60; var growth = chosen == "growth"; var seconds = growth ? 60 : 300;
        Console.WriteLine($"Odyle {Updater.Current.ToString(3)}, {Environment.ProcessorCount} threads, {RuntimeInformation.FrameworkDescription}, times in ms, garbage in KB");
        Console.WriteLine($"{"one second",-34} {"code",7} {"layout",7} {"median",8} {"mean",7} {"p99",7} {"max",7} {"garbage",8} {"GCs",4}");
        // A pause between two seconds, so that one does not only profit from what the one before it left in the processor's cache.
        async Task Run(TickBench bench, string name, Action run)
        {
            var costs = new List<Cost>();
            for (var i = -warm; i < seconds; i++) { bench.Pass(); await Task.Delay(1); var cost = bench.Of(run); if (i >= 0) costs.Add(cost); }
            Console.WriteLine(Row(name, costs));
        }
        async Task Messages(TickBench bench)
        {
            await Run(bench, "  message: a heartbeat", bench.Heartbeat); await Run(bench, "  message: a changed reading", bench.Changed);
            bench.Stopped(); await Run(bench, "  a heartbeat, one player stale", bench.Heartbeat);
        }
        foreach (var (state, players) in growth ? new[] { ("party", 40), ("party", 80), ("compact", 40), ("compact", 80) } : [(chosen, 20)])
        {
            var bench = new TickBench(state, players);
            try
            {
                await Run(bench, $"{state}, {(state == "idle" ? 0 : players)} players ({bench.Size})", bench.Tick);
                if (growth) { await Messages(bench); continue; }
                await Run(bench, "the same with a reading", () => { bench.Read(); bench.Tick(); });
                var parts = bench.Parts.Select(p => (p.Name, p.Run, Costs: new List<Cost>())).ToArray();
                for (var i = -20; i < seconds / 2; i++) { bench.Pass(); foreach (var (_, run, costs) in parts) { var cost = bench.Of(run); if (i >= 0) costs.Add(cost); } }
                foreach (var (name, _, costs) in parts.OrderByDescending(p => p.Costs.Average(c => c.Total))) Console.WriteLine(Row("  " + name, costs));
                if (state != "idle") await Messages(bench);
                if (state != "tray") { for (var i = 0; i < 5; i++) bench.Paint(); Console.WriteLine(FormattableString.Invariant($"  the whole card painted by the processor: {At(Enumerable.Range(0, 20).Select(_ => bench.Paint()), 0.5):0.00} ms")); }
            }
            finally { var window = bench.Window; bench.Dispose(); await Retire(window); }
        }
    }
    // Real seconds: the window's own clock ticks, the rooms' messages come when they would, and the processor rests between.
    static async Task MeasureSeconds(string name)
    {
        var state = name.Split('-')[0]; var quiet = name.EndsWith("-quiet", StringComparison.Ordinal); const int players = 20, seconds = 50;
        var bench = new TickBench(state, players); var dispatcher = Dispatcher.CurrentDispatcher; var busy = new List<double>(); long from = 0; var depth = 0;
        // Everything the window's thread does is a dispatcher operation; one inside another counts with it.
        void Started(object? sender, DispatcherHookEventArgs e) { if (depth++ == 0) from = Stopwatch.GetTimestamp(); }
        void Completed(object? sender, DispatcherHookEventArgs e) { if (depth > 0 && --depth == 0) busy.Add(Stopwatch.GetElapsedTime(from).TotalMilliseconds); }
        // Each player's reader reports every 20 seconds and one of them reads another number every 10; the game's own reading each second.
        var beat = quiet || state == "idle" ? Timeout.InfiniteTimeSpan : TimeSpan.FromSeconds(20.0 / players);
        using var heartbeats = new Timer(_ => dispatcher.BeginInvoke(bench.Heartbeat), null, beat, beat);
        using var changes = new Timer(_ => dispatcher.BeginInvoke(bench.Changed), null, quiet || state == "idle" ? Timeout.InfiniteTimeSpan : TimeSpan.FromSeconds(9.7), TimeSpan.FromSeconds(10));
        using var reads = new Timer(_ => dispatcher.BeginInvoke(bench.Read), null, quiet ? Timeout.InfiniteTimeSpan : TimeSpan.FromMilliseconds(400), TimeSpan.FromSeconds(1));
        bench.StartClock(); await Task.Delay(8000);
        dispatcher.Hooks.OperationStarted += Started; dispatcher.Hooks.OperationCompleted += Completed;
        var perMs = CyclesPerMs(); var threads = ByThread(); var cycles = Cycles(); var bytes = GC.GetTotalAllocatedBytes(); var young = GC.CollectionCount(0); var full = GC.CollectionCount(2); var paused = GC.GetTotalPauseDuration(); var began = Stopwatch.GetTimestamp();
        await Task.Delay(seconds * 1000);
        var took = Stopwatch.GetElapsedTime(began); var used = Cycles() - cycles; bytes = GC.GetTotalAllocatedBytes() - bytes; young = GC.CollectionCount(0) - young; full = GC.CollectionCount(2) - full; paused = GC.GetTotalPauseDuration() - paused;
        dispatcher.Hooks.OperationStarted -= Started; dispatcher.Hooks.OperationCompleted -= Completed;
        // The .NET compiler that makes hot code faster works in the first minutes only, on threads that end: named by itself.
        double Share(ulong spent) => spent / perMs / took.TotalMilliseconds * 100;
        var spent = ByThread().ToDictionary(t => t.Key, t => t.Value - threads.GetValueOrDefault(t.Key)); var own = spent.Where(t => !t.Key.Contains("Tiered", StringComparison.Ordinal)).Aggregate(0UL, (sum, t) => sum + t.Value);
        Console.WriteLine(FormattableString.Invariant($"Odyle {Updater.Current.ToString(3)}, {name}: {Share(own):0.00} % of one core for the process (and {Share(used - Math.Min(used, own)):0.0} % compiling), {busy.Sum() / took.TotalMilliseconds * 100:0.00} % on the window's thread in {busy.Count / took.TotalSeconds:0.0} operations a second, the longest {busy.Max():0.0} ms (p99 {At(busy, 0.99):0.00}); {bytes / took.TotalHours / 1048576:0} MB of garbage an hour, {young / took.TotalMinutes:0.0} collections a minute ({full} full), paused {paused.TotalMilliseconds:0.0} ms"));
        foreach (var (thread, cost) in spent.Where(t => t.Value > 0).OrderByDescending(t => t.Value).Take(4)) Console.WriteLine(FormattableString.Invariant($"  {Share(cost),6:0.00} %  {thread}"));
        var window = bench.Window; bench.Dispose(); await Retire(window);
    }
    // The same by thread, by the name each has.
    static Dictionary<string, ulong> ByThread()
    {
        var found = new Dictionary<string, ulong>();
        foreach (ProcessThread thread in Process.GetCurrentProcess().Threads)
        {
            var handle = OpenThread(0x0040, false, (uint)thread.Id); if (handle == IntPtr.Zero) continue;
            var name = GetThreadDescription(handle, out var text) >= 0 ? Marshal.PtrToStringUni(text) : ""; Marshal.FreeHGlobal(text);
            if (QueryThreadCycleTime(handle, out var cycles)) found[$"{(name is { Length: > 0 } ? name : "unnamed")} {thread.Id}"] = cycles;
            CloseHandle(handle);
        }
        return found;
    }
    // Processor time to the cycle: Windows counts a process's time in steps of 15.6 ms, more than most seconds here take.
    static ulong Cycles() { QueryProcessCycleTime(Process.GetCurrentProcess().Handle, out var cycles); return cycles; }
    static double CyclesPerMs()
    {
        // The most of a few tries: in the others something else may have had the processor meanwhile.
        static double Try()
        {
            var from = Stopwatch.GetTimestamp(); QueryThreadCycleTime(GetCurrentThread(), out var before); while (Stopwatch.GetElapsedTime(from).TotalMilliseconds < 5) { }
            QueryThreadCycleTime(GetCurrentThread(), out var after); return (after - before) / Stopwatch.GetElapsedTime(from).TotalMilliseconds;
        }
        return Enumerable.Range(0, 40).Max(_ => Try());
    }
    [DllImport("kernel32.dll")] static extern bool QueryProcessCycleTime(IntPtr process, out ulong cycles);
    [DllImport("kernel32.dll")] static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
    [DllImport("kernel32.dll")] static extern IntPtr OpenThread(uint access, bool inherit, uint thread);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] static extern int GetThreadDescription(IntPtr thread, out IntPtr text);
}
