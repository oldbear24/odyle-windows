using System.Globalization;
using System.Text.Json;
using Odyle.Core;

// The alerts a player chooses (ChosenAlerts.cs): what the app takes of the server's news, and what the tray says, as
// the dashboard's browser notifications say it.
static class ChosenAlertChecks
{
    // The example of the dashboard's docs/api.md, Chosen alerts.
    const string Example = """
        { "affordAlerts": [{ "characterId": "c", "characterName": "Lumina", "value": 50, "estimate": true, "dungeons": [{ "name": "Fire Temple", "cost": 40 }] }],
          "shortAlerts": [{ "runId": "r", "roomId": "m", "room": "Raid", "dungeon": "Fire Temple", "startsAt": "2026-12-26 19:00:00.000Z", "characterId": "c", "characterName": "Lumina", "cost": 40, "expected": 15, "missing": 25, "membershipUntil": "2026-12-26T10:00:00.000Z", "cap": 560 }],
          "entryAlerts": [{ "server": "Siel", "region": "GLOBAL_EU", "resetAt": "2026-12-30T07:00:00.000Z", "entries": [{ "name": "daily", "left": 6 }, { "name": "ludra", "left": 1, "characterId": "c", "characterName": "Lumina" }] }] }
        """;
    static readonly DateTime Start = new DateTimeOffset(2026, 12, 26, 19, 0, 0, TimeSpan.Zero).LocalDateTime, Reset = new DateTimeOffset(2026, 12, 30, 7, 0, 0, TimeSpan.Zero).LocalDateTime;
    static RealtimeNews News(string json) => RealtimeNews.Parse(JsonElement.Parse(json));
    public static void Run()
    {
        Reading();
        try { English(); Czech(); }
        finally { Localizer.Use("en", CultureInfo.GetCultureInfo("en-US"), CultureInfo.GetCultureInfo("en-US")); }
        Console.WriteLine("The alerts a player chooses, their news and their texts in both languages passed.");
    }
    static void Reading()
    {
        var news = News(Example);
        Check(news is { Refresh: false, AffordAlerts: [{ Value: 50, Estimate: true, Dungeons: [{ Cost: 40 }] }], ShortAlerts: [{ RoomId: "m", Expected: 15, Missing: 25, Cap: 560 }], EntryAlerts: [{ Region: "GLOBAL_EU", Entries: [{ CharacterName: null }, { CharacterName: "Lumina" }] }] }, "the server's example is read");
        // An older dashboard sends none of it, and news of something else says nothing here.
        Check(News("""{"refresh":true}""") is { AffordAlerts.Length: 0, ShortAlerts.Length: 0, EntryAlerts.Length: 0 }, "older dashboards change nothing");
        // An item without what its text needs is left out and the others stay; a list of another shape says nothing.
        var odd = News("""{"affordAlerts":[null,{"characterName":"","dungeons":[{"name":"x","cost":1}]},{"characterName":"Lumina","dungeons":[]},{"characterName":"Lumina","dungeons":[null]},{"characterName":"Kai","value":90,"dungeons":[{"name":"x","cost":1}]}],"shortAlerts":[{"characterName":"Lumina","dungeon":"x","missing":5,"startsAt":"soon"},{"characterName":"Lumina","dungeon":"x","missing":0,"startsAt":"2026-12-26 19:00:00.000Z"}],"entryAlerts":[{"server":"Siel","resetAt":"2026-12-30T07:00:00.000Z"}]}""");
        Check(odd is { Refresh: false, AffordAlerts: [{ CharacterName: "Kai", Estimate: false }], ShortAlerts.Length: 0, EntryAlerts.Length: 0 }, "what cannot be said is left out");
        Check(News("""{"affordAlerts":5,"shortAlerts":[{"missing":"many"}],"entryAlerts":{},"capAlerts":[{"characterName":"Lumina","state":"full"}]}""") is { AffordAlerts.Length: 0, ShortAlerts.Length: 0, EntryAlerts.Length: 0, CapAlerts.Length: 1 }, "an unreadable list costs the others nothing");
        // The server checked which of them the account turned on: only the tray's own switch counts.
        Check(NotificationSettings.Default.ChosenInTray, !new NotificationSettings(Channels: new(Tray: false)).ChosenInTray, "shown while the tray is on for the account");
        var end = News("""{"capAlerts":[{"characterId":"c","characterName":"Lumina","state":"soon","base":545,"cap":560,"settled":true,"tick":15,"at":"2026-12-26T19:00:00.000Z","membershipUntil":"2026-12-26T18:00:00.000Z"}]}""");
        Check(end.CapAlerts is [{ MembershipUntil: "2026-12-26T18:00:00.000Z" }], "a cap alert says when the membership ends first");
    }
    static void English()
    {
        var british = CultureInfo.GetCultureInfo("en-GB"); Localizer.Use("en", british, british); var news = News(Example);
        Is(news.AffordAlerts[0].Notice(), "Lumina has enough Odyle", "An estimate: about 50 Odyle now, enough for: Fire Temple (40).");
        Is((news.AffordAlerts[0] with { Estimate = false, Value = 1250, Dungeons = [new("Fire Temple", 40), new("Abyssal Forge: Ludra", 80)] }).Notice(), "Lumina has enough Odyle", "1,250 Odyle now, enough for: Fire Temple (40), Abyssal Forge: Ludra (80).");
        var at = Start.ToString("ddd d MMM HH:mm", british);
        Is(news.ShortAlerts[0].Notice(), "Lumina may be short for Fire Temple", $"An estimate for the start {at}: about 25 Odyle missing (15 of 40) · Raid. Your membership ends before it, so this counts with the cap of 560 from then on.");
        Is((news.ShortAlerts[0] with { MembershipUntil = null }).Notice(), "Lumina may be short for Fire Temple", $"An estimate for the start {at}: about 25 Odyle missing (15 of 40) · Raid.");
        Is(news.EntryAlerts[0].Notice(), "Siel: unused entries, reset " + Reset.ToString("ddd d MMM HH:mm", british), "Left as the game last showed them: Daily Dungeon 6, Ludra 1 (Lumina). They are lost at the weekly reset; tickets from items stay.");
        Is(new CapAlert("c", "Lumina", "soon", 545, 560, true, 15, "2026-12-26T19:00:00.000Z", "2026-12-26T18:00:00.000Z").Notice(), "Lumina caps soon", $"Its natural pool is full ≈ {Start.ToString("ddd HH:mm", british)}: by then your membership ends and the cap is 560. Each tick of 15 after that is lost.");
        // Six entries are named, and fewer when long names would push the end of the text out of the notification.
        EntryLeft[] Of(int characters, string name) => [new("daily", 6), new("ascension", 3), .. Enumerable.Range(1, characters).Select(i => new EntryLeft("ludra", 1, "c" + i, name + i))];
        Is(new EntryAlert("Siel", "GLOBAL_EU", "2026-12-30T07:00:00.000Z", Of(6, "Kai")).Notice(), "Siel: unused entries, reset " + Reset.ToString("ddd d MMM HH:mm", british), "Left as the game last showed them: Daily Dungeon 6, Ascension Trial 3, Ludra 1 (Kai1), Ludra 1 (Kai2), Ludra 1 (Kai3), Ludra 1 (Kai4), +2. They are lost at the weekly reset; tickets from items stay.");
        var tight = new EntryAlert("Siel", "GLOBAL_EU", "2026-12-30T07:00:00.000Z", Of(6, new string('W', 40))).Notice().Text;
        Check(tight.Length <= TrayText.TextLimit, tight.Contains("), +4. They are lost", StringComparison.Ordinal), "long names make room for the end: " + tight);
        var many = new AffordAlert("c", "Lumina", 900, true, [.. Enumerable.Range(1, 20).Select(i => new AffordDungeon("The Dungeon Number " + i, 40))]).Notice().Text;
        Check(many.Length <= TrayText.TextLimit, System.Text.RegularExpressions.Regex.IsMatch(many, @"\(40\), \+\d+\.$"), "and so do many dungeons: " + many);
        Check(new AffordAlert("c", "Lumina", 900, true, [new(new string('x', 300), 40), new("y", 40)]).Notice().Text.EndsWith(", +1.", StringComparison.Ordinal), "one name is always there, however long");
        Check(TrayText.Cut(new string('x', 64), TrayText.TitleLimit) is { Length: 63 } cut && cut[^1] == '…', TrayText.Cut("Lumina", TrayText.TitleLimit) == "Lumina", "what is still too long ends with …");
    }
    static void Czech()
    {
        var czech = CultureInfo.GetCultureInfo("cs-CZ"); Localizer.Use("cs", czech, czech); var news = News(Example);
        Is(news.AffordAlerts[0].Notice(), "Lumina má dost Odyle", "Odhad: teď asi 50 Odyle, to stačí na: Fire Temple (40).");
        Is((news.AffordAlerts[0] with { Estimate = false }).Notice(), "Lumina má dost Odyle", "Teď 50 Odyle, to stačí na: Fire Temple (40).");
        Is(news.ShortAlerts[0].Notice(), "Lumina možná nebude mít dost na Fire Temple", $"Odhad na začátek {Start.ToString("ddd d. M. HH:mm", czech)}: chybí asi 25 Odyle (15 z 40) · Raid. Členství ti skončí dřív, proto odhad od té chvíle počítá se stropem 560.");
        Is(news.EntryAlerts[0].Notice(), "Siel: nevyužité vstupy, reset " + Reset.ToString("ddd d. M. HH:mm", czech), "Podle hry naposledy zbývá: Daily Dungeon 6, Ludra 1 (Lumina). Týdenním resetem propadnou, tickety z předmětů ti zůstanou.");
        Is(new CapAlert("c", "Lumina", "soon", 545, 560, true, 15, "2026-12-26T19:00:00.000Z", "2026-12-26T18:00:00.000Z").Notice(), "Lumina brzy dosáhne stropu", $"Přirozená zásoba bude plná ≈ {Start.ToString("ddd HH:mm", czech)}: do té doby ti skončí členství a strop bude 560. Každých 15 potom propadá.");
    }
    static void Is((string Title, string Text) said, string title, string text) => Check(said == (title, text), $"said \"{said.Title}\" / \"{said.Text}\", not \"{title}\" / \"{text}\"");
}
