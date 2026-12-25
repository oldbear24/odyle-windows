using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Odyle.Core;
using Odyle.Reader;

// Previews of the next run closed, opened and answered (#126), written by "--run-screenshots <dir>" beside the ones of its
// cost (WindowChecks), in English and Czech. Made-up players, some with the longest names a server allows.
static partial class ReaderChecks
{
    static Character Player(string id, string user, string name, int value, string presence = "live", string? job = null)
    {
        var now = DateTimeOffset.UtcNow; var seen = presence switch { "live" => now.AddSeconds(-3), "stale" => now.AddSeconds(-60), _ => now.AddHours(-3) };
        var known = presence != "unread";
        return new(id, user, name, "Lumiel", "GLOBAL_EU", known ? value : 0, known, true, known ? Stamp(presence == "live" ? now.AddMinutes(-4) : seen) : "", Stamp(seen), "packet",
            known ? new OdyleParts(value, 0) : null, NaturalMax: 700, Shared: true, AnsweredCap: 840, Level: 50, ClassName: job);
    }
    static readonly ClassRole[] roles = [new("Templar", "tank"), new("Cleric", "healer"), new("Chanter", "support"), new("Ranger", "damage"), new("Sorcerer", "damage"), new("Gladiator", "damage")];
    // Eight members, you ("u") with three characters among them; the run of "Fire Temple" takes five at 80 Odyle.
    static RoomSnapshot RunRoom(DateTimeOffset start, string[] attendees, string[] waiting, string role = "reporter", Dictionary<string, string>? picks = null, string[]? cant = null, string dungeon = "Fire Temple") =>
        new(new Room("r1", "The evening expedition", 40, role, true, ["c1", "c2", "c3"]),
        [
            new("m1", "u", role, "Sample account", [Player("c1", "u", "TestHero", 390, job: "Chanter"), Player("c2", "u", "Kaelina", 250, "saved", "Cleric"), Player("c3", "u", "Bořivojka z Lumielu", 35, "saved", "Templar")], true),
            new("m2", "l", "owner", "Lumina", [Player("l1", "l", "Lumina", 180, job: "Ranger")], true),
            new("m3", "k", "reporter", "Kaelen", [Player("k1", "k", "KaelenAlt", 72, job: "Sorcerer")], true),
            new("m4", "n", "reporter", "Severin Dlouhojmenný", [Player("n1", "n", "Nyx the Unforgettable Wanderer", 45, "saved", "Gladiator")], true),
            new("m5", "t", "reporter", "Tor", [Player("t1", "t", "Tor", 0, "unread")], true),
            new("m6", "b", "reporter", "Borin", [Player("b1", "b", "Borin", 300, job: "Templar")], true),
            new("m7", "e", "reporter", "Elowen of the Silver Woods", [Player("e1", "e", "Elowen", 95, "stale", "Cleric")], true),
            new("m8", "x", "reporter", "Vex", [], false),
        ], DateTime.UtcNow.ToString("O"), [new PlannedRun("run9", dungeon, Stamp(start), "", "l", attendees, waiting, picks ?? [], cant ?? [])],
        [new("Fire Temple", 80, false, 5), new("Draupnir Cave", 0, true, 4), new("The Forgotten Library of the Abyss (Hard)", 120, true, 10)], roles);

    static async Task RunAnswerScreenshots(string directory)
    {
        foreach (var language in new[] { "en", "cs" })
        {
            Localizer.Use(language);
            var window = NewWindow(); var inert = new PacketCapture();
            void Show(string name, RoomSnapshot? room, bool open = false, bool list = false)
            {
                Call(window, "SetCompact", false, false); Call(window, "ForgetRun");
                var shown = room ?? RunRoom(DateTimeOffset.UtcNow, [], []) with { Runs = [] };
                Field("rooms").SetValue(window, new[] { shown.Room }); Field("snapshots").SetValue(window, new[] { shown }); Field("characters").SetValue(window, shown.Members[0].Characters);
                Call(window, "RenderHero"); Call(window, "RenderParty");
                if (open) Call(window, "RunToggle_Click", window, new RoutedEventArgs());
                Snapshot(window, Path.Combine(directory, $"{language}-{name}.png"));
                if (list) ListSnapshot(window, Path.Combine(directory, $"{language}-{name}-list.png"));
            }
            try
            {
                window.Link.Endpoint = "https://party.example"; window.Link.Api = new PartyApi("http://127.0.0.1:8090"); Field("accountId").SetValue(window, "u"); Field("accountName").SetValue(window, "Sample account"); Field("capture").SetValue(window, inert);
                Field("currentCharacterId").SetValue(window, "c1"); Field("activeCharacterId").SetValue(window, "c1");
                window.Attribution.GameKey = window.Attribution.DetectedKey = window.Attribution.OwnerKey = "TestHero|2304"; window.Attribution.Latest = new PacketCandidate(390, OdyleDecoder.Version) { Base = 390, Bonus = 0 }; window.Attribution.LatestAt = DateTimeOffset.UtcNow;
                DateTimeOffset soon = DateTimeOffset.UtcNow.AddMinutes(85.5), later = DateTimeOffset.UtcNow.AddHours(5);
                Show("run-1-none", null);
                Show("run-2-closed-ready", RunRoom(soon, ["u", "l", "b"], []));
                Show("run-3-closed-short", RunRoom(soon, ["u", "l", "k", "n", "t", "b"], ["b"]));
                Show("run-4-open-full-mixed", RunRoom(later, ["u", "l", "k", "n", "t", "b", "e"], ["b", "e"], picks: new() { ["u"] = "c2" }), open: true);
                Show("run-5-open-waiting", RunRoom(soon, ["l", "k", "n", "b", "e", "u"], ["u"]), open: true);
                Show("run-6-open-choosing", RunRoom(soon, ["l", "k"], []), open: true, list: true);
                Show("run-7-open-viewer", RunRoom(soon, ["l", "k", "b"], [], role: "viewer"), open: true);
                Show("run-8-open-cannot-come", RunRoom(soon, ["l", "k", "b"], [], cant: ["u"], dungeon: "Draupnir Cave"), open: true);
                Show("run-9-open-long-names", RunRoom(soon, ["u", "l", "k", "n", "t", "b", "e", "x"], [], picks: new() { ["u"] = "c3" }, dungeon: "The Forgotten Library of the Abyss (Hard)"), open: true);
                Show("run-10-closed-nobody", RunRoom(soon, [], []));
                Show("run-12-started-closed", RunRoom(DateTimeOffset.UtcNow.AddMinutes(-5.5), ["u", "l", "k", "n", "t", "b"], ["b"]));
                Show("run-13-started-open", RunRoom(DateTimeOffset.UtcNow.AddMinutes(-5.5), ["u", "l", "k", "n", "t", "b"], ["b"], picks: new() { ["u"] = "c2" }), open: true);
                Show("run-3-closed-short", RunRoom(soon, ["u", "l", "k", "n", "t", "b"], ["b"])); Call(window, "SetCompact", true, false); Call(window, "RenderHero"); Snapshot(window, Path.Combine(directory, $"{language}-run-11-compact.png"), (int)CompactStrip.Width);
            }
            finally { Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Link.Api = null; await Retire(window); }
        }
        Localizer.Use("en");
    }
    // The list of your characters as it drops down: a popup is a window of its own, so its content is drawn by itself.
    static void ListSnapshot(MainWindow window, string path)
    {
        var popup = (Popup)Control<ComboBox>(window, "RunBringInput").Template.FindName("PART_Popup", Control<ComboBox>(window, "RunBringInput")); var content = (FrameworkElement)popup.Child;
        content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); content.Arrange(new Rect(content.DesiredSize)); content.UpdateLayout();
        Draw(content, window.Background, (int)Math.Ceiling(content.DesiredSize.Width), (int)Math.Ceiling(content.DesiredSize.Height), path);
    }
}
