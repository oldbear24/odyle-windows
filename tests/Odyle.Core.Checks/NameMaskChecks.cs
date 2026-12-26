using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Odyle.Core;

// Hidden names (NameMask, #127): nothing a view makes from masked data holds a name, everybody keeps a label of their own,
// and what is left of names in texts and in the log's lines. The window around it is the Reader checks' (hidden-names).
static class NameMaskChecks
{
    static readonly DateTimeOffset now = DateTimeOffset.Parse("2026-12-25T12:00:00Z");
    static string At(double minutes) => now.AddMinutes(minutes).ToString("yyyy-MM-dd HH:mm:ss.fffZ");
    // Made up so that none is part of anything Odyle says; Text compares them in any case.
    static readonly string[] secrets = ["Qvorimund", "Qvorinka", "Zlatobýl", "Zlatomíra", "Xerxibal", "Xerxilda", "Wuzmorda", "Wuzmordin", "Fjordulf", "Yggdraun"];
    static readonly JsonSerializerOptions whole = new() { IncludeFields = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    static string? Leak(params object?[] shown) { var text = JsonSerializer.Serialize(shown, whole); return secrets.FirstOrDefault(s => text.Contains(s, StringComparison.OrdinalIgnoreCase)); }
    static Character C(string id, string user, string name, int value, double seen = -0.05) => new(id, user, name, "Lumiel", "GLOBAL_EU", value, true, true, At(-10), At(seen), "packet", new(value, 0), NaturalMax: 700, Shared: true, AnsweredCap: 840, GameGroup: new("p1", "f1"), Location: new(1110, 1, 2, 3, At: At(-2)));
    static Room R(string id, string name) => new(id, name, 40, "reporter", true, ["c1", "c2"]);
    // You with two characters, a player with two, one called as its player, and two rooms.
    static RoomSnapshot[] Rooms(bool reversed = false)
    {
        RoomMember[] members = [new("m1", "u", "owner", "Qvorimund", [C("c1", "u", "Qvorinka", 390), C("c2", "u", "Zlatomíra", 90, -300)]), new("m2", "a", "reporter", "Xerxibal", [C("a1", "a", "Xerxilda", 180), C("a2", "a", "Wuzmorda", 30, -1)]), new("m3", "b", "reporter", "Wuzmordin", [C("b1", "b", "Wuzmordin", 60)])];
        return [new(R("r1", "Zlatobýl"), reversed ? [.. members.Reverse()] : members, At(0), [new("run", "Fire Temple", At(50), "Yggdraun brings Xerxilda", "a", ["u", "a", "b"], ["b"], new() { ["u"] = "c2" }, [])], [new("Fire Temple", 80, false, 5)]), new(R("r2", "Fjordulf"), [members[0]], At(0))];
    }
    static CardFacts Facts(RoomSnapshot[]? snapshots = null)
    {
        snapshots ??= Rooms(); var mine = snapshots[0].Members.First(m => m.User == "u").Characters;
        return new(now) { Connected = true, AccountId = "u", Characters = mine, Character = mine[0], Rooms = [.. snapshots.Select(s => s.Room)], Snapshots = snapshots, Maps = [new(1110, "Altgard")] };
    }
    static object?[] Views(CardFacts card)
    {
        var shown = RunCard.Follow(ShownRun.None, card, "run"); var run = shown.OnCard!; var party = RunReadiness.Party(card.Snapshots[0], run.Run, card.Characters, card.ServerNow, card.Rules, card.PerCube); var cubes = RunCard.Cubes(run, card)!;
        return [PartyCard.Rooms(card, new HashSet<string> { "a1", "b1" }), Roster.Rows(card, true), CompactCard.Show(card, new(card.Character!.CharacterName, 390, "Live", true, null, run, cubes), new()), RunCard.Show(shown, now, true), RunPanel.Open(run, card.Snapshots[0], party, card, true), RunChip.CubesLine(cubes, "c1"), RunChip.CubesHint(run, cubes), Reminders.Due(card.Snapshots, "u", now, new HashSet<string>(), [60])];
    }
    public static void Run()
    {
        Off(); Seen(); Labels(); Alerts(); Texts(); LogLines(); Sources();
        Console.WriteLine("Hidden names: every view, alert, text and log line, and labels that stay whatever the order passed.");
    }
    static void Off()
    {
        var mask = new NameMask(); var card = Facts();
        Check(ReferenceEquals(mask.Of(card), card), mask.Own("Qvorinka") == "Qvorinka", mask.Player("Xerxibal") == "Xerxibal", mask.Text("Xerxibal") == "Xerxibal", "names show unless they are hidden");
        Check(Leak(Views(card)) is not null, "the views name them, so the next check can fail");
    }
    static void Seen()
    {
        var mask = new NameMask { On = true }; var card = mask.Of(Facts());
        Check(Leak(card) is null && Leak(Views(card)) is null, "a view made from masked data names nobody: " + Leak(card) + Leak(Views(card)));
        // Everything but the names is as it was, and the same card makes nothing new: the strip asks for it every second.
        var plain = Facts(); Check(card.Snapshots[0].Members[1].Characters[0] with { CharacterName = "" } == plain.Snapshots[0].Members[1].Characters[0] with { CharacterName = "", Parts = card.Snapshots[0].Members[1].Characters[0].Parts }, "only names change");
        var facts = Facts(); var first = mask.Of(facts); var second = mask.Of(facts with { Now = now.AddSeconds(1) });
        Check(ReferenceEquals(first.Snapshots, second.Snapshots) && ReferenceEquals(first.Characters, second.Characters) && ReferenceEquals(first.Rooms, second.Rooms), "a second that changes nothing masks nothing again");
        RoomSnapshot[] news = [facts.Snapshots[0], facts.Snapshots[1] with { ServerNow = At(1) }]; var third = mask.Of(facts with { Snapshots = news }); Check(ReferenceEquals(third.Snapshots[0], first.Snapshots[0]) && !ReferenceEquals(third.Snapshots[1], first.Snapshots[1]), "news of one room masks that room");
        // The window changes the account's characters in their array (a saved reading).
        facts.Characters[0] = facts.Characters[0] with { Value = 391 }; Check(mask.Of(facts).Characters[0] is { Value: 391, CharacterName: "Character 1" }, "a changed character shows its new value");
    }
    static string Of(CardFacts card) => string.Join(", ", card.Snapshots[0].Members.OrderBy(m => m.User).Select(m => m.DisplayName + ": " + string.Join(" / ", m.Characters.Select(c => c.CharacterName)))) + " in " + string.Join(", ", card.Rooms.Select(r => r.Name));
    static void Labels()
    {
        var mask = new NameMask { On = true }; const string all = "Player 1: Player 1 / Player 1 (2), Player 2: Player 2, You: Character 1 / Character 2 in Room 1, Room 2";
        Check(Of(mask.Of(Facts())) == all, "everybody apart: " + Of(mask.Of(Facts())));
        mask.On = false; mask.On = true; Check(Of(mask.Of(Facts(Rooms(reversed: true)))) == all, "the same in another order and after the switch: " + Of(mask.Of(Facts(Rooms(reversed: true)))));
        Check(mask.Own("Qvorinka") == "Character 1" && mask.Own("Newcomer") == "Character 3" && mask.Of(Facts() with { Characters = [.. Facts().Characters, C("c9", "u", "Newcomer", 1)] }).Characters[2].CharacterName == "Character 3" && mask.Own("") == "", "a character the game names is the one it is saved as");
        // Whoever is online when they are first seen has the low numbers.
        var room = Rooms()[0]; RoomMember offline = new("m0", "z", "reporter", "Yggdraun", [C("z1", "z", "Yggdraun", 5, -500)]); var fresh = new NameMask { On = true }.Of(Facts([room with { Members = [offline, .. room.Members] }]));
        Check(fresh.Snapshots[0].Members[0].DisplayName == "Player 3", "the ones online come first: " + fresh.Snapshots[0].Members[0].DisplayName);
        // Another account on this PC: whose characters are yours changes with it.
        var shared = Facts(); _ = mask.Of(shared); Check(mask.Of(shared with { AccountId = "a" }).Snapshots[0].Members[1].DisplayName == "You", "another account is you now");
        try { Localizer.Use("cs"); Check(Of(new NameMask { On = true }.Of(Facts())).StartsWith("Hráč 1: Hráč 1 / Hráč 1 (2)", StringComparison.Ordinal), "in Czech"); } finally { Localizer.Use("en"); }
    }
    static void Alerts()
    {
        var mask = new NameMask { On = true }; _ = mask.Of(Facts());
        (string, string)[] told =
        [
            mask.Of(new RunInvite("x", "r1", "Zlatobýl", "Fire Temple", At(5), "Xerxibal", true)).Notice(now), mask.Of(new RunInvite("x", "r7", "Fjordulf", "Fire Temple", At(500), "Yggdraun")).Notice(now), mask.Of(new PartyReady("x", "r1", "Zlatobýl", "Fire Temple", At(5), 5)).Notice(),
            mask.Of(new CapAlert("c2", "Zlatomíra", "soon", 800, 840, true, 15, At(60))).Notice(), mask.Of(new AffordAlert("c2", "Zlatomíra", 90, false, [new("Fire Temple", 80)])).Notice(), mask.Of(new ShortAlert("x", "r1", "Zlatobýl", "Fire Temple", At(60), "c1", "Qvorinka", 80, 60, 20)).Notice(),
            mask.Of(new EntryAlert("Lumiel", "GLOBAL_EU", At(60), [new("ludra", 2, "c1", "Qvorinka"), new("daily", 3)])).Notice(),
        ];
        Check(Leak(told) is null && told[0] == ("Player 1 calls the party to Fire Temple", $"Room 1 · starts {Readiness.Parse(At(5))!.Value.ToLocalTime():HH:mm}") && told[1].Item1 == "Player 3 invites you to Fire Temple" && told[3].Item1 == "Character 2 caps soon" && told[6].Item2.Contains("Ludra 2 (Character 1), Daily Dungeon 3"), "alerts: " + string.Join(" / ", told));
        // News that leaves out who called, or where: nobody is made up for it.
        Check(mask.Of(new RunInvite("x", null!, null!, "Fire Temple", "", null!)) is { By: "", Room: "" } && mask.Of(new PartyReady("x", null!, "Zlatobýl", "Fire Temple", "", 5)).Room.StartsWith("Room ", StringComparison.Ordinal) && mask.Of(new CapAlert(null!, "Zlatomíra", "full", 1, 1, true, 15)).CharacterName == "Character 2", "an invitation without a caller");
        // Known by the name alone first, then in a room of yours.
        var room = Rooms()[0]; Check(mask.Of(Facts([room with { Members = [.. room.Members, new("m9", "y", "reporter", "Yggdraun", [])] }])).Snapshots[0].Members[3].DisplayName == "Player 3", "a stranger who joins your room stays the same player");
    }
    static void Texts()
    {
        var mask = new NameMask { On = true }; _ = mask.Of(Facts([Rooms()[0] with { Members = [.. Rooms()[0].Members, new("m4", "s", "reporter", "Tor", [])] }]));
        Check(mask.Text("Give xerxilda the key") == "Give Player 1 the key", mask.Text("Dát Xerxildě klíč od Xerxibala") == "Dát Player 1 klíč od Player 1", "names in a player's own words, in any case and bent: " + mask.Text("Dát Xerxildě klíč od Xerxibala"));
        Check(mask.Text("Tor and the Torch, a tor") == "Player 3 and the Torch, a Player 3", mask.Text("Zlatobýl2 · Qvorimund's") == "Room 1 · You's", "a short name in any case, but never a part of a word: " + mask.Text("Tor and the Torch, a tor"));
        // Names that are words too: hidden where they are written just so and do not begin the title. Digits are no name.
        string[] called = ["Do", "Max", "Vlk", "PvP", "Kai", "Bo", "Žak", "A", "x", "10", "2024"]; var named = new NameMask { On = true }; _ = named.Of(Facts([Rooms()[0] with { Members = [Rooms()[0].Members[0], .. called.Select((w, i) => new RoomMember("w" + i, "w" + i, "reporter", w, []))] }]));
        foreach (var title in new[] { "Do the daily, max x 3", "Max 3 runs a day, do or DO it", "(Max) 3 runs", "Už mám klíč na vlka a vlk", "PvP a pvp", "10 keys at 10:00 in 2024", "Boss, Kaiser, Bobr" }) Check(named.Text(title) == title, "ordinary words and numbers stay, though players are called so: " + named.Text(title));
        Check(named.Text("Boss with Max") == "Boss with Player 2", named.Text("Raid: Vlk, Do") == "Raid: Player 3, Player 1", named.Text("ask kai, BO and žak") == "ask Player 5, Player 6 and Player 7", named.Text("Kai and Max") == "Player 5 and Player 2", "but not such a name: " + named.Text("Boss with Max") + " / " + named.Text("Raid: Vlk, Do") + " / " + named.Text("ask kai, BO and žak"));
        // A title nobody may read yet.
        var tasks = new AccountTasks([new("t", "u", "Boss with Ubrmalt", "daily"), new("t2", "u", "Boss", "weekly", "x", Character: "c1", CharacterName: "Qvorinka")], new(), Loaded: true); Check(mask.Untitled(tasks).Tasks is [{ Id: "t", Title: "Task 1", Cadence: "daily" }, { Id: "t2", Title: "Task 2", DoneAt: "x", CharacterName: "Character 1" }] && mask.Untitled(tasks).Loaded && ReferenceEquals(new NameMask().Untitled(tasks), tasks), "tasks without their titles: " + mask.Untitled(tasks).Tasks[1]);
        var list = mask.Of(new AccountTasks([new("t", "u", "Boss with Wuzmordin", "daily", Character: "c1", CharacterName: "Qvorinka"), new("t2", "u", "Boss", "weekly")], new(), Loaded: true, Problem: "Xerxilda")); Check(Leak(list) is null && list.Tasks[0] is { Id: "t", Title: "Boss with Player 2", CharacterName: "Character 1" } && list.Tasks[1].Title == "Boss", "the checklist: " + list.Tasks[0]);
    }
    static void LogLines()
    {
        // The log's own sentences as it writes them, about people of an earlier run nobody knows any more.
        const string t = "2026-12-25 12:00:00.000 +01:00 INFO  "; var mask = new NameMask { On = true }; _ = mask.Of(Facts([Rooms()[1]]));
        string[] lines = [t + "Decoder: own character Xerxilda, server 2304 (Lumiel, GLOBAL_EU), class 25.", t + "Xerxilda was named before the character the game plays now and is not followed again.", t + "Offline: Xerxilda is followed and saved once the server answers.", t + "Xerxilda · Lumiel is saved to the account.",
            t + "No Odyle yet on Xerxilda: the rooms are told.", t + "No Odyle yet on Xerxilda, not told to the server: no answer", t + "Did not take over Xerxilda: the game loaded a character since the restart.", t + "Took over Xerxilda (390 Odyle) from before the restart.", t + "Handing Xerxilda over to the restart.",
            t + "Status: Detected Xerxilda, but its server (9999) is not supported yet. Its Odyle is not saved.", t + "Status: " + string.Format(Czech.Texts["Detected {0}, but its server ({1}) is not supported yet. Its Odyle is not saved."], "Xerxilda", 9999), t.Replace("INFO ", "WARN ") + "Reading has been interrupted for a while: The server of Xerxilda is not supported yet · since 14:05.",
            t + "Notification: Xerxilda caps soon", t + "Announcement from the server: Yggdraun\n    looks after Xerxilda\n    today.", t + "Reader Live: Live", t + "Qvorinka · Lumiel is saved to the account."];
        var masked = mask.Lines(lines); var text = string.Join('\n', masked);
        Check(Leak(text) is null && masked[0].EndsWith("own character [name], server 2304 (Lumiel, GLOBAL_EU), class 25.", StringComparison.Ordinal) && masked[7].EndsWith("Took over [name] (390 Odyle) from before the restart.", StringComparison.Ordinal) && text.Contains("Reader Live: Live") && text.EndsWith("INFO  Character 1 · Lumiel is saved to the account.", StringComparison.Ordinal) && text.Contains("Announcement from the server: [left out, names are hidden]\n2026"), "the log's lines: " + Leak(text) + "\n" + text);
        // The report's lines may begin in the middle of an announcement: what goes on from a line that is not there is left out.
        string[] cut = ["    looks after Yggdraun", "    ", "    today, says Yggdraun.", .. lines[14..]]; Check(mask.Lines(cut) is [var begins, _] && begins.EndsWith("Reader Live: Live", StringComparison.Ordinal), "a message whose beginning is cut off: " + string.Join('\n', mask.Lines(cut)));
        mask.On = false; Check(mask.Lines(cut).Length == 5, "which stays while names show"); Check(mask.Lines(lines).SequenceEqual(lines), "and as they are while names show");
    }
    // Every line of the log that names a character asks the mask: a new one that does not would show the name in a log opened
    // on a stream, and in the copied report.
    static void Sources()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory); while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src", "Odyle.Reader"))) root = root.Parent;
        var named = 0; var raw = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root!.FullName, "src", "Odyle.Reader"), "*.cs")) foreach (var line in File.ReadLines(file).Where(l => l.Contains("Log.", StringComparison.Ordinal)))
        {
            named += Regex.Count(line, @"names\.Own\(\w+\.(?:Character|Game)Name\)");
            if (Regex.IsMatch(line, @"Log\.(?:Info|Warn|Error)\([^;]*\{[^}]*?(?<!names\.Own\([\w.]*)\b(?:CharacterName|GameName|DisplayName|accountName)\b[^}]*\}")) raw.Add(line.Trim());
        }
        Check(named >= 8, raw.Count == 0, "log lines with a name that is never hidden: " + string.Join("\n", raw));
    }
}
