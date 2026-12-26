using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Odyle.Core;
using Odyle.Reader;

// Previews of how readable the card is (#16), written by "--readable-screenshots <dir>" in English and Czech: the card and
// compact mode in the usual size, the smallest and the largest, in two made-up contrast themes, the reader's tile while it
// listens, and a card with everything open on a 1920x1080 screen. Drawn by the processor on a surface nobody sees.
static partial class ReaderChecks
{
    // The card as in play: a party inside a force, a run, your characters, tasks and entries, all on this window.
    static PacketCapture FillCard(MainWindow window)
    {
        var now = DateTimeOffset.UtcNow; var inert = new PacketCapture(); void Set(string name, object? value) => Field(name).SetValue(window, value);
        GameGroup ours = new("0a0b0c0d0e0f0001", "0f0e0d0c0b0a0001"), others = new("0a0b0c0d0e0f0002", ours.Force), theirs = new("0a0b0c0d0e0f0003");
        Character[] mine = [Player("c1", "u", "TestHero", 390, job: "Chanter") with { GameGroup = ours, Parts = new(320, 70) }, Player("c2", "u", "Kaelina", 795, "saved", "Cleric"), Player("c3", "u", "Bořivojka z Lumielu", 35, "saved", "Templar") with { Parts = new(35, 1200), Value = 1235 }];
        RoomMember Mate(string id, string name, int value, GameGroup? group = null, string presence = "live", string job = "Ranger") => new("m-" + id, id, "reporter", name, [Player(id + "1", id, name, value, presence, job) with { GameGroup = group }], true);
        var room = new Room("r1", "The evening expedition", 40, "reporter", true, ["c1", "c2", "c3"]);
        RoomSnapshot snapshot = new(room, [new("m0", "u", "reporter", "Sample account", mine, true), Mate("l", "Lumina", 180, ours, job: "Cleric"), Mate("r", "Rin", 220, others), Mate("t", "Tor", 310, theirs, job: "Templar"), Mate("v", "Vex", 95, theirs, job: "Sorcerer"), Mate("k", "Kaelen", 235, presence: "stale"), Mate("e", "Elowen of the Silver Woods", 1040, job: "Gladiator"), Mate("n", "Nyx", 72)],
            now.ToString("O"), [new PlannedRun("run9", "Fire Temple", Stamp(now.AddMinutes(85.5)), "", "l", ["u", "l", "r", "v", "n"], ["k"], [], [])], [new("Fire Temple", 80, false, 5)], roles);
        window.Link.Endpoint = "https://party.example"; window.Link.Api = new PartyApi("http://127.0.0.1:8090");
        Set("accountId", "u"); Set("accountName", "Sample account"); Set("currentCharacterId", "c1"); Set("activeCharacterId", "c1"); Set("capture", inert); Set("rooms", new[] { room }); Set("snapshots", new[] { snapshot }); Set("characters", mine);
        var game = window.Attribution; game.GameKey = game.DetectedKey = game.OwnerKey = "TestHero|2304"; game.Latest = new PacketCandidate(390, OdyleDecoder.Version) { Base = 320, Bonus = 70 }; game.LatestAt = now;
        Set("checklist", new AccountTasks([new("t1", "u", "Daily dungeon run", "daily", Stamp(now)), new("t2", "u", "Odyle bounty", "daily"), new("t3", "u", "Transformation contract", "daily"), new("t4", "u", "Weekly raid", "weekly", Stamp(now)), new("t5", "u", "Guild boss", "weekly")], new(), Loaded: true));
        Call(window, "OnKeys", inert, new KeysObservation(EntryCounts.Of(new(0, 4), new(1, 0), new(8, 19), new(0, 1), new(14, 15), new(13, 25)), CandidateSource.Update)); ((DispatcherTimer)Field("keysDelay").GetValue(window)!).Stop();
        Call(window, "ShowConnected", true); Reader(window, "Live"); Call(window, "RenderHero"); Call(window, "RenderParty");
        return inert;
    }
    static void Reader(MainWindow window, string state) => Call(window, "SetReaderState", Enum.Parse(typeof(MainWindow).GetNestedType("ReaderState", System.Reflection.BindingFlags.NonPublic)!, state), state);
    static void Empty(MainWindow window) { Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Attribution.Latest = null; window.Link.Api = null; }
    // Everything that opens on the card, opened.
    static void OpenAll(MainWindow window, bool tasks)
    {
        Call(window, "RunToggle_Click", window, new RoutedEventArgs()); Field("altsOpened").SetValue(window, true); ((HashSet<string>)Field("openMates").GetValue(window)!).UnionWith(["l1", "k1"]);
        Call(window, "RenderHero"); Call(window, "RenderParty"); if (tasks) { Call(window, "SetTasksShown", true, false); Call(window, "RenderTasks"); }
    }
    // The content of a window as large as it wants to be, up to a screen's working area, over back; what is under it shows
    // through where the window is clear.
    static Size Picture(Window window, string path, Brush? behind = null, double tallest = double.PositiveInfinity, double around = 0)
    {
        var size = Lay(window, tallest); var root = (FrameworkElement)window.Content; int width = (int)Math.Ceiling(size.Width + 2 * around), height = (int)Math.Ceiling(size.Height + 2 * around);
        var under = new DrawingVisual(); using (var draw = under.RenderOpen()) { if (behind is not null) draw.DrawRectangle(behind, null, new Rect(0, 0, width, height)); draw.DrawRectangle(window.Background, null, new Rect(around, around, size.Width, size.Height)); }
        root.Arrange(new Rect(new Point(around, around), size)); root.UpdateLayout();
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(under); bitmap.Render(root);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using (var file = File.Create(path)) encoder.Save(file);
        root.Arrange(new Rect(size)); return size;
    }
    static readonly Brush brightScene = new LinearGradientBrush(Color.FromRgb(0xE8, 0xF2, 0xFA), Color.FromRgb(0xF6, 0xD9, 0xA8), 35), darkScene = new LinearGradientBrush(Color.FromRgb(0x14, 0x1A, 0x2B), Color.FromRgb(0x05, 0x06, 0x08), 35);

    // Two made-up contrast themes, a dark and a light one, whose highlight and links read on their background as Windows' own do.
    static readonly ContrastTheme nightTheme = new(new(0, 0, 0), new(255, 255, 255), new(214, 180, 253), new(43, 43, 43), new(128, 160, 255)), paperTheme = new(new(255, 250, 239), new(61, 61, 61), new(144, 57, 9), new(255, 245, 227), new(28, 94, 117));

    static async Task ReadableScreenshots(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (var language in new[] { "en", "cs" })
        {
            // Each language starts from what nobody chose anything in.
            Localizer.Use(language); PreferencesStore.Save(new()); var window = NewWindow(); string At(string name) => Path.Combine(directory, $"{language}-{name}.png");
            try
            {
                FillCard(window); Picture(window, At("card-100"));
                void Compact(string name) { Call(window, "SetCompact", true, false); Call(window, "RenderCompact"); Picture(window, At(name + "-bright"), brightScene, around: 14); Picture(window, At(name + "-dark"), darkScene, around: 14); Call(window, "SetCompact", false, false); }
                Compact("compact-100");
                foreach (var state in new[] { "Listening", "Paused", "Stopped", "Waiting", "Stale", "Problem" }) { Reader(window, state); Picture(window, At("reader-" + state.ToLowerInvariant())); }
                Reader(window, "Live");
                var api = window.Link.Api; window.Link.Api = null; window.Link.RetryAt = DateTimeOffset.UtcNow.AddSeconds(14.5); Call(window, "RenderHero"); Picture(window, At("card-offline")); window.Link.RetryAt = null; window.Link.Api = api; Call(window, "RenderHero");
                foreach (var percent in new[] { 90, 115, 150 }) { Call(window, "SetSize", percent, false); Picture(window, At("card-" + percent)); Compact("compact-" + percent); }
                // Everything open on a 1920x1080 screen with its taskbar, which Windows draws at 100 % and at 125 %, and in the
                // largest size: what does not fit scrolls.
                OpenAll(window, tasks: true);
                foreach (var (percent, tall, name) in new[] { (100, 1032, "all-100"), (100, 816, "all-100-on-125"), (150, 1032, "all-150") })
                {
                    Call(window, "SetSize", percent, false); Control<Border>(window, "RootBorder").MaxHeight = CardSize.Tallest(new ScreenArea(0, 0, 1920, tall), percent); Console.WriteLine($"{language} {name}: {Picture(window, At(name))}");
                    var scroll = Control<ScrollViewer>(window, "CardScroll"); scroll.ScrollToEnd(); Picture(window, At(name + "-end")); scroll.ScrollToTop();
                }
                Call(window, "SetSize", 100, false); Control<Border>(window, "RootBorder").MaxHeight = double.PositiveInfinity;
                void News(string name) { var news = new WhatsNewWindow(Changelog.Parse(WhatsNewWindow.Embedded()), $"{Updater.Current.Major}.{Updater.Current.Minor}.{Updater.Current.Build}") { Background = window.Background }; Picture(news, At(name), tallest: 500); news.Close(); }
                News("news-100");
                foreach (var (theme, name) in new[] { (nightTheme, "contrast-dark"), (paperTheme, "contrast-light") })
                {
                    Call(window, "UseContrast", theme); Call(window, "SetStayOnTop", true, false); Picture(window, At(name + "-all")); Compact(name + "-compact"); Call(window, "SetStayOnTop", false, false);
                    var settings = Settings(window); settings.MaxHeight = double.PositiveInfinity; Call(window, "FollowReader"); Call(window, "RenderSteps"); Picture(settings, At(name + "-settings"));
                    News(name + "-news");
                }
                Call(window, "UseContrast", new object[] { null! });
                Settings(window).MaxHeight = double.PositiveInfinity; Picture(Settings(window), At("settings-100")); Call(window, "SetSize", 150, false); Settings(window).MaxHeight = 1032; Picture(Settings(window), At("settings-150")); Call(window, "SetSize", 100, false);
                // With what compact mode can show, the locked position and hidden names (#127): their part of Settings, players
                // under each other in a contrast theme, near the cap and without the countdown, and names hidden at 150 %.
                var both = Settings(window); both.MaxHeight = double.PositiveInfinity; ShowStrip(window, StripRooms(), new(Column: true, Tick: false)); Call(window, "SetLocked", true, false); Call(window, "SetHideNames", true, true); Call(window, "SetDiscordStatus", true, false); ((Expander)both.FindName("StripOptions")).IsExpanded = true; Picture(both, At("joined-settings"));
                Call(window, "SetHideNames", false, true); window.Attribution.Latest = new PacketCandidate(2840, OdyleDecoder.Version) { Base = 790, Bonus = 2050 };
                foreach (var (theme, name) in new[] { (nightTheme, "dark"), (paperTheme, "light") }) { Call(window, "UseContrast", theme); foreach (var tick in new[] { true, false }) { ShowStrip(window, StripRooms(longNames: true), new(Column: true, Tick: tick)); Picture(window, At($"joined-column-{name}-{(tick ? "tick" : "no-tick")}"), name == "dark" ? brightScene : darkScene, around: 14); } }
                Call(window, "UseContrast", nightTheme); Call(window, "SetHideNames", true, true); Picture(both, At("joined-settings-contrast")); Call(window, "UseContrast", new object[] { null! });
                Call(window, "SetSize", 150, false); Call(window, "ForgetRun"); FillCard(window); ((HashSet<string>)Field("openMates").GetValue(window)!).UnionWith(["l1"]); Call(window, "ShowAnnouncement", new Announcement("Kaelen looks after the server.", "warning")); if (Seen(window, "RunDetails")) Call(window, "RunToggle_Click", window, new RoutedEventArgs()); Field("altsOpened").SetValue(window, true); Call(window, "SetTasksShown", false, false); Call(window, "SetCompact", false, false); Call(window, "RenderHero"); Call(window, "RenderParty"); Picture(window, At("joined-names-150")); Compact("joined-names-150-compact");
                Call(window, "ShowAnnouncement", new object[] { null! }); Call(window, "SetHideNames", false, true); Call(window, "SetSize", 100, false);
            }
            finally { Call(window, "UseContrast", new object[] { null! }); Empty(window); await Retire(window); }
        }
        Localizer.Use("en"); Console.WriteLine("Rendered the readable previews to " + directory);
    }
}
