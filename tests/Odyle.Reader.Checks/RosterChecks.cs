using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Odyle.Core;
using Odyle.Reader;

// "Your characters" by the natural cap (#125) as the window shows and keeps it: the choice, the tray, a restart, a second
// passing, and the previews. What the rows say and their order are Roster's, in the Core checks.
static partial class ReaderChecks
{
    // One of your characters, its reading so many hours old.
    static Character Own(string id, string name, int natural, int items, double hours, int? cap = 840) =>
        new(id, "u", name, "Lumiel", "GLOBAL_EU", natural + items, true, true, Stamp(DateTimeOffset.UtcNow.AddHours(-hours)), "", "packet", new(natural, items), AnsweredCap: cap);
    static RosterRow[] Alts(MainWindow window) => Control<ItemsControl>(window, "AltList").Items.Cast<AltRow>().Select(r => r.Row).ToArray();
    static Label[] AltLabels(MainWindow window) => Visuals(Control<ItemsControl>(window, "AltList")).OfType<Label>().ToArray();
    static string AltNames(MainWindow window) => string.Join(" ", Alts(window).Select(r => r.Name));
    // The tray's rows as its menu opens. (WinForms items are read through reflection: the checks reference WPF only.)
    static string[] TrayRows(MainWindow window)
    {
        Call(window, "TrayMenuOpening"); var item = typeof(Tray).GetField("Characters", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window.TrayIcon)!;
        return ((System.Collections.IEnumerable)item.GetType().GetProperty("DropDownItems")!.GetValue(item)!).Cast<object>().Select(row => (string)row.GetType().GetProperty("Text")!.GetValue(row)!).ToArray();
    }
    // A second passing as on a card that is on screen (the checks' window never is).
    static void TickShown(MainWindow window)
    {
        var flag = Enum.Parse(typeof(UIElement).Assembly.GetType("System.Windows.CoreFlags")!, "IsVisibleCache");
        void Visible(bool on) => typeof(UIElement).GetMethod("WriteFlag", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [flag, on]);
        Visible(true);
        try { Check(window.IsVisible, "the window counts as shown"); Call(window, "Tick"); } finally { Visible(false); }
    }
    // A press as the mouse and Space make it: the choice checks itself, then its click is raised.
    static void Press(MainWindow window, string choice) => typeof(System.Windows.Controls.Primitives.ToggleButton).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Control<RadioButton>(window, choice), null);
    static async Task CharactersByCapScenario(MainWindow window)
    {
        Character[] mine = [Own("c1", "TestHero", 300, 0, 0.1), Own("c2", "Rich", 100, 1900, 5), Own("c3", "Near", 800, 0, 1)];
        void Fill(MainWindow on)
        {
            on.Link.Api = new PartyApi("http://127.0.0.1:8090"); Field("accountId").SetValue(on, "u"); Field("characters").SetValue(on, mine.ToArray()); Field("currentCharacterId").SetValue(on, "c1"); Call(on, "RenderHero");
        }
        Fill(window); RadioButton byOdyle = Control<RadioButton>(window, "AltByOdyle"), byCap = Control<RadioButton>(window, "AltByCap");
        Check(!Seen(window, "AltPanel"), "the choice waits with the list"); Click(window, "AltToggle");
        Check(Seen(window, "AltPanel") && byOdyle.IsChecked == true && byCap.IsChecked == false && AltNames(window) == "Rich Near TestHero", "opened, the highest Odyle is first: " + AltNames(window));
        Check(byOdyle.Focusable && byCap.Focusable && byCap.IsTabStop && KeyboardNavigation.GetAcceptsReturn(byCap) && (string)byCap.Content == "Natural cap soonest", "the keyboard reaches the choice, and Enter makes it as Space does");
        using (var hosted = Hosted(window))
        {
            var peer = UIElementAutomationPeer.CreatePeerForElement(byCap);
            Check(peer.GetName() == "Natural cap soonest" && peer.GetAutomationControlType() == AutomationControlType.RadioButton, "a screen reader hears a choice of two: " + peer.GetName());
            byCap.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, hosted.Source, 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent }); HostedCard.Settle();
            Check(byCap.IsChecked == true && byOdyle.IsChecked == false && AltNames(window) == "Near TestHero Rich", "chosen, the natural cap soonest is first: " + AltNames(window));
            var rows = AltLabels(window);
            Check(rows.Length == 3 && rows.All(l => !l.Focusable) && UIElementAutomationPeer.CreatePeerForElement(rows[0]).GetName() == Alts(window)[0].Line && Alts(window)[0].Line.StartsWith("Near · play first · ≈ pool full in ", StringComparison.Ordinal), "a row for screen readers: " + AutomationProperties.GetName(rows[0]));
            Check(Heard(UIElementAutomationPeer.CreatePeerForElement(Control<ItemsControl>(window, "AltList"))).ToArray() is var heard && heard.Contains(Alts(window)[0].Line) && !heard.Any(name => name.Contains("Odyle.", StringComparison.Ordinal)), "a screen reader hears each item as its row: " + string.Join(" | ", heard));
            // A screen reader selects it without a click.
            ((ISelectionItemProvider)UIElementAutomationPeer.CreatePeerForElement(byOdyle).GetPattern(PatternInterface.SelectionItem)).Select();
            Check(byOdyle.IsChecked == true && AltNames(window) == "Rich Near TestHero" && !PreferencesStore.Load().CharactersByCap, "chosen by a screen reader, it sorts and is saved: " + AltNames(window));
            ((ISelectionItemProvider)peer.GetPattern(PatternInterface.SelectionItem)).Select();
            Check(AltNames(window) == "Near TestHero Rich" && PreferencesStore.Load().CharactersByCap, "and back: " + AltNames(window));
            // What changes in a row changes in place, also when it moves: a tooltip on it stays open and a reader keeps its
            // place, and the rows beside it are left alone.
            HostedCard.Settle(); rows = AltLabels(window); var tips = 0; rows[2].DataContextChanged += (_, _) => tips++;
            Field("characters").SetValue(window, new[] { mine[0], mine[1], Own("c3", "Near", 40, 0, 1) }); Call(window, "RenderHero"); HostedCard.Settle(); var moved = AltLabels(window);
            Check(AltNames(window) == "TestHero Rich Near" && ReferenceEquals(moved[0], rows[1]) && ReferenceEquals(moved[1], rows[2]) && ReferenceEquals(moved[2], rows[0]) && tips == 0, "the rows are the same ones in their new order: " + AltNames(window));
            Check(AutomationProperties.GetName(moved[2]) == Alts(window)[2].Line && (string)moved[2].ToolTip == Alts(window)[2].Hint && Alts(window)[2].Odyle == "40" && Visuals(moved[2]).OfType<TextBlock>().Any(t => t.Text == Alts(window)[2].Time), "and say what is new: " + AutomationProperties.GetName(moved[2]));
            Field("characters").SetValue(window, new[] { mine[1] , mine[0] }); Call(window, "RenderHero"); HostedCard.Settle();
            Check(AltLabels(window).SequenceEqual([rows[1], rows[2]]), "one that is gone takes only its own row"); Field("characters").SetValue(window, mine.ToArray()); Call(window, "RenderHero");
        }
        Check(TrayRows(window).SequenceEqual(Alts(window).Select(r => r.Line)), "the tray lists the same rows in the same order: " + string.Join(" | ", TrayRows(window)));
        Check((string)Field("currentCharacterId").GetValue(window)! == "c1" && ((string)Field("heroTitle").GetValue(window)!).StartsWith("TestHero", StringComparison.Ordinal) && Control<TextBlock>(window, "ValueLabel").Text == "300", "the character on the card stays: " + Field("heroTitle").GetValue(window));
        // A second passing while the list shows, also with the reader stopped; closed or in compact mode it counts nothing.
        Field("characters").SetValue(window, new[] { mine[0], mine[1], Own("c3", "Near", 840, 0, 1) }); TickShown(window);
        Check(Alts(window)[0] is { Name: "Near", Time: "full" }, "a second passing brings the list up to date: " + Alts(window)[0].Time);
        Field("characters").SetValue(window, mine.ToArray()); Call(window, "SetCompact", true, false); TickShown(window);
        Check(Alts(window)[0].Time == "full", "in compact mode the list is not counted"); Call(window, "SetCompact", false, false);
        Check(Alts(window)[0].Time.StartsWith("≈ full in ", StringComparison.Ordinal), "and is up to date once the card is back"); Click(window, "AltToggle"); TickShown(window);
        Check(!Seen(window, "AltPanel") && Alts(window).Length == 0, "closed again, the choice goes with the list");
        // The next start has the choice, on the card and in the tray, and one click takes it back.
        Check(PreferencesStore.Load().CharactersByCap, "the choice is saved");
        var next = NewWindow();
        try
        {
            Fill(next); Check(TrayRows(next)[0].StartsWith("Near · ", StringComparison.Ordinal), "after a restart the tray has it before the list was ever opened"); Click(next, "AltToggle");
            Check(Control<RadioButton>(next, "AltByCap").IsChecked == true && AltNames(next) == "Near TestHero Rich", "after a restart the card has it: " + AltNames(next));
            Press(next, "AltByOdyle");
            Check(AltNames(next) == "Rich Near TestHero" && !PreferencesStore.Load().CharactersByCap && TrayRows(next)[0].StartsWith("Rich · ", StringComparison.Ordinal), "and back again: " + AltNames(next));
        }
        finally { next.Link.Api = null; await Retire(next); }
        // A file from before the choice keeps everything else; one with a setting this build does not know loads too, which
        // is how an older build reads the new file.
        File.WriteAllText(PreferencesStore.FilePath, """{"StayOnTop":true,"Language":"cs","SeenVersion":"1.9.0"}""");
        Check(PreferencesStore.Load() is { CharactersByCap: false, StayOnTop: true, Language: "cs", SeenVersion: "1.9.0" }, "an older preferences file");
        File.WriteAllText(PreferencesStore.FilePath, """{"StayOnTop":true,"CharactersByCap":true,"SomethingNewer":{"a":1}}""");
        Check(PreferencesStore.Load() is { CharactersByCap: true, StayOnTop: true }, "a newer one"); File.Delete(PreferencesStore.FilePath);
        Check(PreferencesStore.Load() is { CharactersByCap: false }, "and none");
        Check(JsonSerializer.Deserialize<Preferences>(JsonSerializer.Serialize(new Preferences(CharactersByCap: true))) == new Preferences(CharactersByCap: true), "what is saved is read back");
        window.Link.Api = null;
    }

    // The character being played goes by the live reading the card shows, which the server does not have yet; one whose
    // owner is not decided is nobody's.
    static void CharactersLiveScenario(MainWindow window)
    {
        window.Link.Api = new PartyApi("http://127.0.0.1:8090"); Field("accountId").SetValue(window, "u"); Field("capture").SetValue(window, new PacketCapture());
        Field("characters").SetValue(window, new[] { Own("c1", "TestHero", 800, 0, 1), Own("c2", "Next", 790, 0, 1) }); Field("currentCharacterId").SetValue(window, "c1");
        window.Attribution.GameKey = window.Attribution.DetectedKey = window.Attribution.OwnerKey = "TestHero|2304"; window.Attribution.Latest = new PacketCandidate(40, OdyleDecoder.Version) { Base = 40, Bonus = 0 }; window.Attribution.LatestAt = DateTimeOffset.UtcNow;
        try
        {
            Call(window, "RenderHero"); Click(window, "AltToggle");
            Check(Control<TextBlock>(window, "ValueLabel").Text == "40" && Alts(window) is [{ Name: "Next", First: true }, { Name: "TestHero", Odyle: "40", First: false, Level: CapLevel.None }] && Alts(window)[1].Rest.EndsWith(" · just now", StringComparison.Ordinal), "spent just now, it is no longer the one to play: " + string.Join(" | ", Alts(window).Select(r => r.Line)));
            Check(TrayRows(window).SequenceEqual(Alts(window).Select(r => r.Line)), "in the tray too");
            // Logging into the one marked keeps its mark, and so does its reading once saved, though both read it full anew.
            Field("characters").SetValue(window, new[] { Own("c1", "TestHero", 830, 0, 30), Own("c2", "Next", 840, 0, 5) }); window.Attribution.OwnerKey = ""; Call(window, "RenderHero"); var before = Alts(window).Single(r => r.First).Name;
            window.Attribution.Latest = new PacketCandidate(840, OdyleDecoder.Version) { Base = 840, Bonus = 0 }; window.Attribution.LatestAt = DateTimeOffset.UtcNow; window.Attribution.OwnerKey = "TestHero|2304"; Call(window, "RenderHero"); var login = Alts(window).Single(r => r.First).Name;
            Call(window, "UpdateCharacterInList", Own("c1", "TestHero", 840, 0, 0)); Call(window, "RenderHero");
            var after = Alts(window).Single(r => r.First).Name;
            Check(before == "TestHero" && login == before && after == before && TrayRows(window).Any(r => r.StartsWith("TestHero · play first", StringComparison.Ordinal)), $"the mark stays with the one logged into: {before}, {login}, {after}");
            Field("characters").SetValue(window, new[] { Own("c1", "TestHero", 800, 0, 1), Own("c2", "Next", 790, 0, 1) });
            window.Attribution.OwnerKey = ""; Call(window, "RenderHero");
            Check(Alts(window) is [{ Name: "TestHero", Odyle: "800" }, _], "a reading nobody owns yet is not given to it: " + Alts(window)[0].Line);
        }
        finally { Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Link.Api = null; }
    }
    // This PC keeps its last reading after the game closed. A newer one of the same character from another PC takes its place
    // on the card, in its row and in the tray; an older one, or its own saved late, does not.
    static void CharactersElsewhereScenario(MainWindow window)
    {
        window.Link.Api = new PartyApi("http://127.0.0.1:8090"); Field("accountId").SetValue(window, "u"); Field("capture").SetValue(window, new PacketCapture());
        Field("currentCharacterId").SetValue(window, "c1"); Field("activeCharacterId").SetValue(window, "c1");
        window.Attribution.GameKey = window.Attribution.DetectedKey = window.Attribution.OwnerKey = "TestHero|2304"; window.Attribution.Latest = new PacketCandidate(840, OdyleDecoder.Version) { Base = 840, Bonus = 0 }; window.Attribution.LatestAt = DateTimeOffset.UtcNow.AddHours(-20);
        void Saved(int natural, double hours) { Field("characters").SetValue(window, new[] { Own("c1", "TestHero", natural, 0, hours), Own("c2", "Next", 200, 0, 1) }); Call(window, "RenderHero"); }
        string Card() => Control<TextBlock>(window, "ValueLabel").Text + " " + Control<TextBlock>(window, "AgeLabel").Text + (Control<TextBlock>(window, "RefillCountdown").Text == "full" ? " full" : "");
        try
        {
            Saved(700, 30); Click(window, "AltToggle");
            Check(Card() == "840  full" && Alts(window)[0] is { Name: "TestHero", Odyle: "840", First: true } && Call(window, "LiveHandover") is not null, "a newer reading here shows, also before it is saved: " + Card());
            Saved(40, 2);
            Check(Card() == "40 saved 2h ago" && Alts(window).Single(r => r.Name == "TestHero") is { Odyle: "40", First: false } && !Alts(window).Any(r => r.First), "spent on another PC since, the card and the row show that: " + Card() + " | " + string.Join(" | ", Alts(window).Select(r => r.Line)));
            Check(TrayRows(window).SequenceEqual(Alts(window).Select(r => r.Line)) && Call(window, "LiveHandover") is null, "the tray too, and no restart hands the old one over");
            Saved(840, 2); Check(Card() == "840  full" && Alts(window)[0].First, "its own reading saved late is still live: " + Card());
        }
        finally { Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Attribution.Latest = null; Field("activeCharacterId").SetValue(window, ""); window.Link.Api = null; }
    }
    // The same character on two PCs, through the reader's own events: while it is played here this PC's reading stands,
    // whatever the server gets from the other one; with the game closed the other one's does, and this one's old reading is
    // not sent over it, but a new one always is.
    static async Task CharactersTwoPcsScenario(MainWindow window)
    {
        var sent = new List<int>(); var web = new JsonSerializerOptions(JsonSerializerDefaults.Web); var skew = TimeSpan.Zero; var next = Own("c2", "Next", 200, 0, 1); Character saved = Own("c1", "TestHero", 700, 0, 30);
        // What the server has: a value read so many hours ago, stamped by its clock.
        void Server(int natural, double hours) => saved = Own("c1", "TestHero", natural, 0, hours) with { LastReadingAt = Stamp(DateTimeOffset.UtcNow + skew - TimeSpan.FromHours(hours)) };
        var server = new Gated(async request =>
        {
            var route = request.RequestUri!.AbsolutePath; var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync();
            if (route == "/api/odyle/report") { sent.Add(JsonDocument.Parse(body).RootElement.GetProperty("value").GetInt32()); Server(sent[^1], 0); }
            return Json(System.Net.HttpStatusCode.OK, route switch
            {
                "/api/collections/characters/records" => JsonSerializer.Serialize(new { items = new[] { saved, next } }, web),
                "/api/odyle/character" or "/api/odyle/report" => JsonSerializer.Serialize(new { character = saved }, web),
                "/api/odyle/session" => """{"sessionId":"s1","sequence":0}""",
                "/api/odyle/rooms" => """{"rooms":[],"odylePerCube":40,"announcement":null}""",
                "/api/odyle/heartbeat" => JsonSerializer.Serialize(new { serverNow = Stamp(DateTimeOffset.UtcNow + skew) }, web),
                _ => "{}",
            });
        });
        window.Link.Api = new PartyApi("https://party.example", "token", null, server); window.Link.SessionId = "s0"; window.Link.LastTick = window.Link.TokenRenewedAt = DateTimeOffset.UtcNow; Field("accountId").SetValue(window, "u"); await (Task)Call(window, "ReloadAsync")!; Call(window, "SetDiscordStatus", true, false);
        var probeNpcap = Npcap.Probe; Npcap.Probe = () => true; Field("startCapture").SetValue(window, (Action<PacketCapture>)(_ => { }));
        await (Task)Call(window, "StartReaderAsync")!; var capture = (PacketCapture)Field("capture").GetValue(window)!; Npcap.Probe = probeNpcap; var hero = new GameIdentity(1, "TestHero", 2304, "Lumiel", "GLOBAL_EU");
        async Task Game(CaptureStatus status)
        {
            ((Action<CaptureStatus, string>)typeof(PacketCapture).GetField("Status", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(capture)!)(status, status.ToString());
            await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
        }
        async Task Name() => await (Task)Call(window, "SaveDetectedCharacterAsync", capture, hero)!;
        // The game's packets since the last heartbeat, then the heartbeat.
        async Task Pulse() { var bytes = typeof(PacketCapture).GetField("gameBytes", BindingFlags.Instance | BindingFlags.NonPublic)!; bytes.SetValue(capture, (long)bytes.GetValue(capture)! + 1000); await (Task)Call(window, "PulseAsync")!; }
        void Read(int natural, CandidateSource source = CandidateSource.Update) => Call(window, "OnCandidate", capture, new PacketCandidate(natural, OdyleDecoder.Version, source) { Base = natural, Bonus = 0 });
        void Known(int natural, double hours) { Server(natural, hours); Field("characters").SetValue(window, new[] { saved, next }); Call(window, "RenderHero"); }
        // Every place that shows the number: the card, compact mode, the list, the tray and Discord.
        string Shown()
        {
            Call(window, "RenderHero"); Call(window, "SetCompact", true, false); var compact = Control<TextBlock>(window, "CompactValue").Text; Call(window, "SetCompact", false, false);
            return $"{Control<TextBlock>(window, "ValueLabel").Text} {compact} {Alts(window).Single(r => r.Name == "TestHero").Odyle} {TrayRows(window).Single(r => r.StartsWith("TestHero", StringComparison.Ordinal)).Split(" · ")[^3]} {(Call(window, "PresenceNow") as DiscordActivity)?.Details}";
        }
        string Tip() => Control<TextBlock>(window, "SplitLabel").Text;
        try
        {
            Click(window, "AltToggle"); await Game(CaptureStatus.Listening); Read(440, CandidateSource.Snapshot); await Name(); Read(400); await Until(() => sent.Count == 2, 200);
            Check(sent.SequenceEqual([440, 400]) && Tip().Contains(" · −40 at "), "played here, each reading is sent, and the rings say the last change: " + string.Join(" ", sent) + " / " + Tip());
            // The value last changed three hours ago; meanwhile the other PC woke up and sent yesterday's 840 again.
            window.Attribution.LatestAt = DateTimeOffset.UtcNow.AddHours(-3); Known(840, 0.05);
            Check(Shown() == "400 400 400 400 Odyle TestHero · 400 Odyle" && Control<TextBlock>(window, "AgeLabel").Text == "" && Tip().Contains(" · −40 at "), "while it is played here this PC's reading stands everywhere: " + Shown());
            Check(Call(window, "LiveHandover") is Handover { Total: 400 }, "and a restart hands it over");
            // The game closes, and the character is played on the other PC.
            await Game(CaptureStatus.Waiting); Known(40, 0.05);
            Check(Shown() == "40 40 40 40 Odyle " && Control<TextBlock>(window, "AgeLabel").Text == "saved 3m ago" && Call(window, "LiveHandover") is null, "with the game closed the other PC's newer one shows: " + Shown());
            Check(Tip() == "natural 40 · items 0", "without this PC's last change: " + Tip());
            // The connection was lost while it was played here: what it knows is from then, and the packets of the end are new.
            await Pulse(); sent.Clear(); Known(700, 30); Server(40, 0.05); window.Link.NeedsReconnect = true; await Pulse();
            Check(sent.Count == 0 && window.Link.SessionId == "s1" && Shown().StartsWith("40 40 40 ", StringComparison.Ordinal), "after a lost connection the old reading is not sent over it: " + string.Join(" ", sent) + " / " + Shown());
            // The game starts here again: packets come before it names a character, and the name may come before the snapshot.
            await Game(CaptureStatus.Listening); await Pulse(); Check(sent.Count == 0, "nor with the first packets of a new game: " + string.Join(" ", sent));
            await Name(); Check(sent.Count == 0 && Shown().StartsWith("40 40 40 ", StringComparison.Ordinal), "nor once it is named, before its snapshot: " + string.Join(" ", sent) + " / " + Shown());
            Read(45, CandidateSource.Snapshot); await Name(); Check(sent.SequenceEqual([45]) && Shown().StartsWith("45 45 45 ", StringComparison.Ordinal), "its own new reading is: " + string.Join(" ", sent) + " / " + Shown());
            // Nobody played it elsewhere: a new session gets this PC's reading again, however long ago it was read.
            await Game(CaptureStatus.Waiting); window.Attribution.LatestAt = DateTimeOffset.UtcNow.AddHours(-3); sent.Clear(); window.Link.NeedsReconnect = true; await Pulse();
            Check(sent.SequenceEqual([45]), "its own reading is sent again under a new session: " + string.Join(" ", sent));
            // A new reading is sent at once and, held back by a busy server, with the next heartbeat, before the game named
            // anyone and whatever the two clocks say: hours apart either way, with the server's time not known and then known.
            foreach (var hours in new[] { 5.0, -5, 0 })
            {
                skew = TimeSpan.FromHours(hours); await Game(CaptureStatus.Waiting); await Game(CaptureStatus.Listening); Field("serverOffset").SetValue(window, TimeSpan.Zero); Known(300, 0.05); sent.Clear();
                Read(280); await Until(() => sent.Count == 1, 200); Check(sent.SequenceEqual([280]), $"a new reading is sent at once, the server {hours} h ahead: " + string.Join(" ", sent));
                async Task Held(int natural) { Known(300, 0.05); sent.Clear(); Field("publishBlockedUntil").SetValue(window, DateTimeOffset.MaxValue); Read(natural); await Task.Delay(30); var early = sent.Count; Field("publishBlockedUntil").SetValue(window, DateTimeOffset.MinValue); await Pulse(); Check(early == 0 && sent.SequenceEqual([natural]), $"held back, it goes with the next heartbeat, the server {hours} h ahead by {Field("serverOffset").GetValue(window)}: " + string.Join(" ", sent)); }
                await Held(270); Check(((TimeSpan)Field("serverOffset").GetValue(window)! - skew).Duration() < TimeSpan.FromSeconds(30), "a heartbeat tells the server's time: " + Field("serverOffset").GetValue(window)); await Held(260);
            }
        }
        finally
        {
            Call(window, "SetDiscordStatus", false, false); ((DispatcherTimer)Field("publishDelay").GetValue(window)!).Stop(); Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Attribution.Latest = null; Field("activeCharacterId").SetValue(window, ""); window.Link.SessionId = ""; window.Link.Api = null;
        }
    }
    // Near the bottom edge the list pushes the card up, and closed the card is back, whoever opened it (RestingPlace; the
    // window sizes itself to its content, so the content's own height is what it is placed with).
    static void CharactersPlaceScenario(MainWindow window)
    {
        window.Link.Api = new PartyApi("http://127.0.0.1:8090"); Field("accountId").SetValue(window, "u"); Field("characters").SetValue(window, Enumerable.Range(0, 6).Select(i => Own("c" + i, "Alt " + i, 100 * i, 0, 1)).ToArray()); Field("currentCharacterId").SetValue(window, "c0"); Call(window, "RenderHero");
        new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle(); var area = SystemParameters.WorkArea; var screen = new ScreenArea(area.Left, area.Top, area.Right, area.Bottom);
        double Fit() { var card = (FrameworkElement)window.Content; card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); card.UpdateLayout(); Call(window, "Place", MainWindow.CardWidth, card.DesiredSize.Height, screen); Call(window, "RememberPosition"); return card.DesiredSize.Height; }
        window.Left = area.Left + 40; var closed = Fit(); var low = Math.Floor(area.Bottom - closed); window.Top = low; Fit();
        Check(window.Top == low, "closed, the card fits at the bottom edge");
        Click(window, "AltToggle"); var open = Fit();
        Check(open > closed + 100 && window.Top == area.Bottom - open && PreferencesStore.Load().Top == low, $"opened by a click, the list pushes the card from {low} to {window.Top}");
        Click(window, "AltToggle"); Fit(); Check(window.Top == low, "closed, it is back: " + window.Top);
        try
        {
            Field("capture").SetValue(window, new PacketCapture()); window.Attribution.GameKey = "?"; Call(window, "RenderHero"); Fit();
            Check(Seen(window, "AltPanel") && window.Top < low, "opened by a character switch, it pushes it too: " + window.Top);
            window.Attribution.GameKey = "Alt 1|2304"; Call(window, "RenderHero"); Fit();
            Check(!Seen(window, "AltPanel") && window.Top == low && PreferencesStore.Load().Top == low, "once the game named the next one, it is back: " + window.Top);
        }
        finally { Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Link.Api = null; }
    }

    // Previews for the owner's look: "--characters-screenshots <dir>". Made-up characters, some with long names.
    static async Task CharactersScreenshots(string directory)
    {
        Directory.CreateDirectory(directory);
        Character[] mine =
        [
            Own("c1", "TestHero", 390, 0, 0.05), Own("c2", "Kaelina", 795, 40, 3.2), Own("c3", "Altie", 120, 1900, 7), Own("c4", "Bořivojka z Dolního Lumielu", 830, 2000, 30),
            Own("c5", "Elowen of the Silver Woods and Rivers", 805, 1200, 2.4), Own("c6", "Rin", 500, 260, 1.3, cap: null), Own("c7", "Dormouse", 210, 1450, 24 * 14), Own("c9", "Sleepy", 5, 300, 24 * 9), new("c8", "u", "Newcomer", "Lumiel", "GLOBAL_EU", 0, false, false, ""),
        ];
        foreach (var language in new[] { "en", "cs" })
        {
            Localizer.Use(language); var tray = new List<string>();
            var window = NewWindow(); var inert = new PacketCapture();
            void Show(string name, Character[] own, bool open, bool byCap, bool paused = false)
            {
                Field("characters").SetValue(window, own); Field("altsOpened").SetValue(window, open); Field("clockRules").SetValue(window, ClockRules.Default with { Paused = paused });
                Control<RadioButton>(window, byCap ? "AltByCap" : "AltByOdyle").IsChecked = true; Call(window, "RenderHero");
                Snapshot(window, Path.Combine(directory, $"{language}-characters-{name}.png"));
                tray.Add($"[{name}]"); tray.AddRange(TrayRows(window)); tray.Add("");
                if (open) { tray.Add($"[{name}: tooltips]"); tray.AddRange(Alts(window).Select(r => r.Hint.Replace("\n", "\n    "))); tray.Add(""); }
            }
            try
            {
                window.Link.Endpoint = "https://party.example"; window.Link.Api = new PartyApi("http://127.0.0.1:8090"); Field("accountId").SetValue(window, "u"); Field("accountName").SetValue(window, "Sample account"); Field("capture").SetValue(window, inert);
                Field("currentCharacterId").SetValue(window, "c1"); Field("activeCharacterId").SetValue(window, "c1");
                window.Attribution.GameKey = window.Attribution.DetectedKey = window.Attribution.OwnerKey = "TestHero|2304"; window.Attribution.Latest = new PacketCandidate(390, OdyleDecoder.Version) { Base = 390, Bonus = 0 }; window.Attribution.LatestAt = DateTimeOffset.UtcNow;
                Show("1-closed", mine, open: false, byCap: false);
                Show("2-highest-odyle", mine, open: true, byCap: false);
                Show("3-natural-cap-soonest", mine, open: true, byCap: true);
                Show("4-three-calm", [mine[0], mine[2], Own("c10", "Nyra", 240, 0, 9)], open: true, byCap: true);
                Show("5-more-than-fit", [.. mine, .. Enumerable.Range(0, 17).Select(i => Own("x" + i, "Extra " + (i + 1), 40 * i, 5 * i, i + 1))], open: true, byCap: true);
                Show("6-clock-paused", mine[..4], open: true, byCap: true, paused: true);
                File.WriteAllLines(Path.Combine(directory, $"{language}-tray.txt"), tray);
            }
            finally { Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Link.Api = null; await Retire(window); }
        }
        Localizer.Use("en");
    }
}
