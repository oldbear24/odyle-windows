using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Odyle.Core;
using Odyle.Reader;

// Previews of what compact mode can show and of hidden names (#127), written by "--strip-screenshots <dir>" in English and
// Czech: the strip as it was and with each option, warnings with everything turned off, the card, the notifications and the
// tray's words without names, and the new part of Settings. Made-up players, some with long Czech names. Twice as large as on
// the screen, and nothing is shown.
static partial class ReaderChecks
{
    static readonly GameGroup stripParty = new("a1", "f1");
    // Your rooms: in the first a party of yours (two of its players in the room), a stale player and long names; in the second
    // one player more.
    static RoomSnapshot[] StripRooms(bool inParty = true, bool longNames = false)
    {
        Character Of(string id, string user, string name, int value, string presence = "live", string job = "Chanter", GameGroup? group = null) => Player(id, user, name, value, presence, job) with { GameGroup = inParty ? group : null };
        RoomMember One(string user, string name, Character c) => new("m" + user, user, "reporter", name, [c], true);
        string N(string plain, string full) => longNames ? full : plain;
        RoomMember you = new("m1", "u", "owner", "Sample account", [Of("c1", "u", "Borivojka", 390, group: stripParty), Of("c2", "u", "Kaelina", 250, "saved", "Cleric")], true);
        return
        [
            new(new Room("r1", N("Evening expedition", "Večerní výprava Neohrožených dobrodruhů"), 40, "owner", true, ["c1", "c2"]),
            [
                you, One("l", "Lumina", Of("l1", "l", N("Lumina", "Nejneobhospodařovávatelnější"), 1180, group: stripParty)), One("k", "Kaelen", Of("k1", "k", N("Kaelen", "Dobrovolník z Horní Dolní"), 235, group: stripParty) with { Location = new Place(1110, 1, 2, 3, At: Stamp(DateTimeOffset.UtcNow.AddMinutes(-2))) }),
                One("n", "Severin", Of("n1", "n", N("Nyx", "Žluťoučký kůň Bajaja"), 400, job: "Ranger", group: new("a2", "f1"))), One("t", "Tor", Of("t1", "t", "Tor", 95, "stale", "Templar")),
            ], DateTime.UtcNow.ToString("O"), [new PlannedRun("run9", "Fire Temple", Stamp(DateTimeOffset.UtcNow.AddMinutes(85.5)), "Kaelen brings the keys", "l", ["u", "l", "k", "t"], ["t"], [], [])], [new("Fire Temple", 80, false, 5)], roles),
            new(new Room("r2", N("Sunday raids", "Nedělní rajdy a čaj"), 40, "reporter", true, ["c1"]), [you, One("b", "Bořek", Of("b1", "b", "Borin", 310, job: "Cleric"))], DateTime.UtcNow.ToString("O")),
        ];
    }
    static void ShowStrip(MainWindow window, RoomSnapshot[] snapshots, StripOptions? options = null, bool compact = true)
    {
        Field("preferences").SetValue(window, ((Preferences)Field("preferences").GetValue(window)!) with { Strip = options });
        Field("rooms").SetValue(window, snapshots.Select(s => s.Room).ToArray()); Field("snapshots").SetValue(window, snapshots); Field("characters").SetValue(window, snapshots[0].Members.First(m => m.User == "u").Characters);
        Conn(window).RoomsFetched = true; Call(window, "ForgetRun"); Call(window, "SetCompact", compact, false); Call(window, "RenderRooms"); Call(window, "RenderParty"); Call(window, "RenderHero");
    }
    // A window whose reader reads Borivojka, live.
    static void StripReads(MainWindow window, PacketCapture capture)
    {
        window.Link.Endpoint = "https://party.example"; window.Link.Api = new PartyApi("http://127.0.0.1:8090"); Field("accountId").SetValue(window, "u"); Field("accountName").SetValue(window, "Sample account"); Field("capture").SetValue(window, capture); Field("maps").SetValue(window, new[] { new GameMap(1110, "Altgard") });
        Field("currentCharacterId").SetValue(window, "c1"); Field("activeCharacterId").SetValue(window, "c1"); var game = window.Attribution; game.GameName = "Borivojka"; game.GameKey = game.DetectedKey = game.OwnerKey = "Borivojka|2304";
        game.Latest = new PacketCandidate(390, OdyleDecoder.Version) { Base = 390, Bonus = 0 }; game.LatestAt = DateTimeOffset.UtcNow;
    }
    static async Task StripScreenshots(string directory)
    {
        Directory.CreateDirectory(directory); var probe = Npcap.Probe;
        foreach (var language in new[] { "en", "cs" })
        {
            Localizer.Use(language); Npcap.Probe = () => true;
            var window = NewWindow(); var inert = new PacketCapture(); var settings = Settings(window); var words = new List<string>();
            string At(string name) => Path.Combine(directory, $"{language}-{name}.png");
            // Drawn without a window, a part laid out before keeps its old size unless it is told to measure again.
            void Card(string name) { HostedCard.Settle(); foreach (var part in Visuals((DependencyObject)window.Content).OfType<UIElement>()) part.InvalidateMeasure(); Snapshot(window, At(name), scale: 2); }
            void Strip(string name, StripOptions? options = null, RoomSnapshot[]? rooms = null) { ShowStrip(window, rooms ?? StripRooms(), options); Snapshot(window, At("strip-" + name), (int)CompactStrip.Width, 2); }
            StripOptions nothing = new(Cubes: false, Tick: false, Run: false, Stale: false);
            try
            {
                StripReads(window, inert);
                Strip("01-today"); Strip("02-column", new(Column: true));
                Strip("03-no-cubes", new(Cubes: false)); Strip("04-no-tick", new(Tick: false)); Strip("05-no-run", new(Run: false)); Strip("06-no-stale", new(Stale: false));
                Strip("07-everything-off", nothing);
                Strip("08-one-room", new("r2")); Strip("09-party", new(StripOptions.Party)); Strip("10-no-party", new(StripOptions.Party), StripRooms(inParty: false));
                Strip("11-long-names", null, StripRooms(longNames: true)); Strip("12-long-names-column", new(Column: true), StripRooms(longNames: true));
                Call(window, "SetLocked", true, false); words.Add("locked, the strip's tooltip: " + Control<Border>(window, "CompactPanel").ToolTip); words.Add("locked, the card's header: " + Control<DockPanel>(window, "Header").ToolTip); Call(window, "SetLocked", false, false);
                words.Add("no known party, the note's tooltip: " + CompactCard.Show(new(DateTimeOffset.UtcNow) { Connected = true, AccountId = "u", Rooms = [StripRooms()[0].Room], Snapshots = [StripRooms(inParty: false)[0]] }, new("", null, "", true), new(), new(StripOptions.Party)).NoteHint);
                // What is wrong, with everything turned off that can be.
                window.Link.NeedsReconnect = true; Strip("20-off-server", nothing); window.Link.NeedsReconnect = false;
                Conn(window).AdapterOutdated = true; window.Link.StartHeartbeat(DateTimeOffset.UtcNow); Call(window, "FollowReader"); Field("publishFailure").SetValue(window, (ServerFact.Outdated, "")); Strip("21-off-update-needed", nothing); words.Add("update needed, the note's tooltip: " + Control<TextBlock>(window, "CompactNote").ToolTip);
                Conn(window).AdapterOutdated = false; Field("publishFailure").SetValue(window, null);
                Field("capture").SetValue(window, null); Npcap.Probe = () => false; Call(window, "ShowNpcapProblem", new object[] { null! }); Call(window, "FollowReader"); Strip("22-off-npcap", nothing); Npcap.Probe = () => true;
                ((DispatcherTimer)Field("npcapTimer").GetValue(window)!).Stop(); window.Link.Heartbeat.Stop(); Field("capture").SetValue(window, inert); Call(window, "FollowReader"); Call(window, "SetReaderState", Enum.Parse(typeof(MainWindow).GetNestedType("ReaderState", System.Reflection.BindingFlags.NonPublic)!, "Live"), "Live");

                // Names shown and hidden: the card with a player, the run and your characters opened, the strip, the tray and its notices.
                window.Reminders.Settings = NotificationSettings.Default with { Kinds = new(Cap: true) };
                foreach (var hidden in new[] { false, true })
                {
                    var which = hidden ? "hidden" : "shown"; Call(window, "SetHideNames", hidden, true);
                    ((HashSet<string>)Field("openMates").GetValue(window)!).Clear(); ((HashSet<string>)Field("openMates").GetValue(window)!).Add("k1"); Field("altsOpened").SetValue(window, true);
                    ShowStrip(window, StripRooms(), compact: false); Call(window, "RunToggle_Click", window, new RoutedEventArgs());
                    Card("names-card-" + which);
                    Strip("names-" + which);
                    Call(window, "TrayMenuOpening"); var items = (System.Collections.IEnumerable)TrayItem(window, "Characters").GetType().GetProperty("DropDownItems")!.GetValue(TrayItem(window, "Characters"))!;
                    foreach (var item in items) words.Add($"{which}, tray menu: {item}");
                    void Told(string what) { if (window.LastNotice is { } notice) words.Add($"{which}, {what}: {notice.Title} | {notice.Text.ReplaceLineEndings(" / ")}"); window.LastNotice = null; }
                    async Task News(string json) => await (Task)Call(window, "OnNewsAsync", RealtimeTopics.Own + "u", RealtimeNews.Parse(System.Text.Json.JsonDocument.Parse(json).RootElement.Clone()))!;
                    Field("preferences").SetValue(window, ((Preferences)Field("preferences").GetValue(window)!) with { RemindedRuns = null }); window.LastNotice = null;
                    var due = StripRooms(); due[0] = due[0] with { Runs = [due[0].Runs![0] with { StartsAt = Stamp(DateTimeOffset.UtcNow.AddMinutes(14.5)) }] }; Field("snapshots").SetValue(window, due); Call(window, "CheckReminders"); Told("a reminder");
                    await News("""{"capAlerts":[{"characterId":"c2","characterName":"Kaelina","state":"full","base":840,"cap":840,"settled":true,"tick":15}]}"""); Told("a cap alert");
                    await News($$"""{"invites":[{"runId":"x","roomId":"r1","room":"Evening expedition","dungeon":"Fire Temple","startsAt":"{{Stamp(DateTimeOffset.UtcNow.AddMinutes(5))}}","by":"Kaelen","now":true}]}"""); Told("a call");
                    await News("""{"announcement":{"text":"Kaelen looks after the server on Thursday.","level":"warning"}}"""); Told("the operators' message");
                    Field("snapshots").SetValue(window, StripRooms()); Call(window, "SetCompact", false, false); Call(window, "RenderHero"); Card("names-announcement-" + which); Call(window, "ShowAnnouncement", new object[] { null! });
                }
                Call(window, "SetHideNames", false, true);

                // Settings: the window's part closed and open, the switch for names with its note, and all of it at once.
                ShowStrip(window, StripRooms(longNames: true), new("r1", Column: true, Stale: false), compact: false); Call(window, "ShowConnected", true); Call(window, "SetDiscordStatus", false, false); settings.MaxHeight = double.PositiveInfinity;
                var options = (Expander)settings.FindName("StripOptions"); var tile = (FrameworkElement)((FrameworkElement)settings.FindName("LockToggle")).Parent; var play = (FrameworkElement)((FrameworkElement)settings.FindName("HideNamesToggle")).Parent;
                // A tile of the picture just drawn, cut out of it with a little room around.
                void Part(string whole, FrameworkElement part, string name)
                {
                    part = (FrameworkElement)part.Parent; var at = part.TranslatePoint(new Point(-8, -8), (UIElement)settings.Content); using var drawn = File.OpenRead(At(whole)); var all = BitmapFrame.Create(drawn, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(new CroppedBitmap(all, new Int32Rect((int)at.X * 2, (int)at.Y * 2, (int)part.ActualWidth * 2 + 32, (int)part.ActualHeight * 2 + 32)))); using var file = File.Create(At(name)); encoder.Save(file);
                }
                Snapshot(settings, At("settings-closed"), (int)settings.Width, 2); Part("settings-closed", tile, "settings-window-closed"); options.IsExpanded = true; ((CheckBox)settings.FindName("HideNamesToggle")).IsChecked = true;
                Snapshot(settings, At("settings-open"), (int)settings.Width, 2); Part("settings-open", tile, "settings-window-open"); Part("settings-open", play, "settings-play");
                var list = (ComboBox)settings.FindName("StripPlayersInput"); list.ApplyTemplate(); var popup = (FrameworkElement)((System.Windows.Controls.Primitives.Popup)list.Template.FindName("PART_Popup", list)).Child;
                popup.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); popup.Arrange(new Rect(popup.DesiredSize)); popup.UpdateLayout(); Draw(popup, settings.Background, (int)Math.Ceiling(popup.DesiredSize.Width), (int)Math.Ceiling(popup.DesiredSize.Height), At("settings-players"), 2);
                File.WriteAllLines(Path.Combine(directory, language + "-words.txt"), words);
            }
            finally { ((DispatcherTimer)Field("npcapTimer").GetValue(window)!).Stop(); window.Link.Heartbeat.Stop(); Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Attribution.Latest = null; window.Link.Api = null; await Retire(window); }
        }
        Localizer.Use("en"); Npcap.Probe = probe; Console.WriteLine("Rendered the strip's previews to " + directory);
    }
}
