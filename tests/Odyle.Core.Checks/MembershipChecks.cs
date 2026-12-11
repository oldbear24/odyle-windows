using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Odyle.Core;

// The game membership's end (GameMembership): the 3B E3 frame of a login as the owner's capture of 2026-12-11
// showed it, the request that sends the end, the backend's warnings on the account's topic and their texts.
static class MembershipChecks
{
    // The owner's frames, after the opcode: DaveTheChant's login (8 membership records, ids 34, 35, 37–42, kind 4)
    // and DaveCZ's (the same, and id 44 of kind 8, 60 days, which is no membership). Captured at 18:34:25 UTC, when
    // the game showed 18d 22h left.
    const string Alt = "0822040000004B2407F3A001000007EAE0C7A201000023040000004B2407F3A001000007EAE0C7A201000025040000004B2407F3A001000007EAE0C7A201000026040000004B2407F3A001000007EAE0C7A201000027040000004B2407F3A001000007EAE0C7A201000028040000004B2407F3A001000007EAE0C7A201000029040000004B2407F3A001000007EAE0C7A20100002A040000004B2407F3A001000007EAE0C7A2010000";
    const string Extra = "2C08000000CF47AC6AA1010000CFD7A99FA2010000";
    static readonly DateTimeOffset Seen = new(2026, 12, 11, 18, 34, 25, TimeSpan.Zero);
    static readonly DateTimeOffset End = DateTimeOffset.Parse("2026-12-30T16:55:35.687Z", CultureInfo.InvariantCulture);
    static byte[] Hex(string text) => Convert.FromHexString(text);
    static byte[] MainLogin() => [0x09, .. Hex(Alt)[1..], .. Hex(Extra)];
    static byte[] Membership(byte[] payload) => [GameMembership.Opcode0, GameMembership.Opcode1, .. payload];
    static byte[] Record(byte id, uint kind, DateTimeOffset start, DateTimeOffset end)
    {
        var bytes = new byte[21]; bytes[0] = id;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(1), kind);
        System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(5), start.ToUnixTimeMilliseconds());
        System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(13), end.ToUnixTimeMilliseconds());
        return bytes;
    }
    public static async Task Run()
    {
        Frames();
        Decoder();
        await Wire();
        News();
        Console.WriteLine("Membership frame, decoder, request, news and notice checks passed.");
    }
    static void Frames()
    {
        var alt = GameMembership.Read(Hex(Alt), Seen);
        Check(alt is { Records.Count: 8, Until: { } until } && until == End, alt!.Records.All(r => r.Kind == GameMembership.MembershipKind && r.End == End), "the alt's login: eight membership records ending 2026-12-30 16:55:35.687 UTC");
        Check(alt.Records.Select(r => (int)r.Id).SequenceEqual([34, 35, 37, 38, 39, 40, 41, 42]), alt.Records[0].Start == DateTimeOffset.Parse("2026-09-30T15:55:26.667Z", CultureInfo.InvariantCulture), "their ids and start");
        var left = End - Seen;
        Check(left.Days == 18, left.Hours == 22, "the game's 18d 22h at the capture");
        var main = GameMembership.Read(MainLogin(), Seen);
        Check(main is { Records.Count: 9, Until: { } same } && same == End, main!.Records[8] is { Id: 44, Kind: 8 } other && other.End == DateTimeOffset.Parse("2026-12-22T21:30:37.903Z", CultureInfo.InvariantCulture), "the main's login: the kind-8 record does not count, though it ends sooner");
        Check(alt.Records[0].ToString() == "id 34 kind 4 2026-09-30T15:55:26.667Z → 2026-12-30T16:55:35.687Z", GameMembership.Iso(End) == "2026-12-30T16:55:35.687Z", "the log's and the request's time format: " + alt.Records[0]);
        // The latest end of the membership's records wins; one without them, or none at all, gives no end.
        var later = End.AddDays(30);
        Check(GameMembership.Read([0x02, .. Record(34, 4, Seen, End), .. Record(35, 4, Seen, later)], Seen)?.Until == later, "the latest membership end");
        Check(GameMembership.Read([0x01, .. Hex(Extra)], Seen) is { Records.Count: 1, Until: null }, GameMembership.Read([0x00], Seen) is { Records.Count: 0, Until: null }, "no membership record: no end, and not a no either");
        // Ends no membership has: before 2020, or more than two years ahead.
        Check(GameMembership.Read([0x01, .. Record(34, 4, Seen, new DateTimeOffset(2019, 12, 31, 0, 0, 0, TimeSpan.Zero))], Seen)?.Until is null, GameMembership.Read([0x01, .. Record(34, 4, Seen, Seen.AddDays(800))], Seen)?.Until is null, "ends out of bounds are ignored");
        Check(GameMembership.Read([0x01, 34, 4, 0, 0, 0, .. new byte[8], 255, 255, 255, 255, 255, 255, 255, 127], Seen) is { Until: null } odd && odd.Records[0].ToString().EndsWith("→ 9223372036854775807", StringComparison.Ordinal), "a number that is no time is logged as sent");
        // A frame that does not walk whole is not read.
        var bytes = Hex(Alt);
        Check(GameMembership.Read([.. bytes, 0], Seen) is null, GameMembership.Read(bytes[..^1], Seen) is null, GameMembership.Read([0x09, .. bytes[1..]], Seen) is null, GameMembership.Read([], Seen) is null, "extra, missing or uncounted bytes");
        Check(GameMembership.Read([0xff, 0xff, 0xff, 0xff, 0x0f], Seen) is null, GameMembership.Read([0x80], Seen) is null, "a huge or broken count");
    }
    static void Decoder()
    {
        var decoder = new OdyleDecoder { Clock = () => Seen }; var seen = new List<MembershipObservation>(); var odyle = new List<PacketCandidate>();
        decoder.MembershipObserved += seen.Add; decoder.Candidate += odyle.Add;
        // As the game sends it: inside an LZ4 bundle with the login's other frames.
        decoder.Feed(Frame(Bundle([.. Frame(Identity(7, "DaveTheChant")), .. Frame(Membership(Hex(Alt)))])));
        Check(seen is [{ Until: { } until }] && until == End, seen[0].Records.Count == 8, odyle.Count == 0, "the bundled 3B E3 frame");
        // On its own, and after a transport flag.
        decoder.Feed(Frame(Membership(MainLogin())));
        decoder.Feed(Frame([0xf3, .. Membership(Hex(Alt))]));
        Check(seen.Count == 3, seen[1].Records.Count == 9, seen[2].Until == End, "a frame of its own, and one behind a transport flag");
        // A frame without membership records is still raised (its records are logged); one that does not walk is not.
        decoder.Feed(Frame(Membership([0x01, .. Hex(Extra)])));
        decoder.Feed(Frame(Membership([.. Hex(Alt), 0])));
        Check(seen.Count == 4, seen[3] is { Until: null, Records.Count: 1 }, "records without a membership are raised, a broken frame is not");
        // The decoder's clock decides the bounds: two years after the capture the same end is still within them.
        decoder.Clock = () => End.AddDays(700);
        decoder.Feed(Frame(Membership(Hex(Alt))));
        Check(seen.Last().Until == End, "an old end is still an end");
        Check(OdyleDecoder.Version == "global-reference-v2", "the decoder's adapter name stays");
    }
    static async Task Wire()
    {
        var requests = new List<(string Route, string Body)>(); var status = HttpStatusCode.OK;
        using var api = new PartyApi("https://party.example", "token", null, new Stub(async request =>
        {
            requests.Add((request.RequestUri!.AbsolutePath, await request.Content!.ReadAsStringAsync()));
            var body = status == HttpStatusCode.OK ? """{"membership":"yes","membershipUntil":"2026-12-30T16:55:35.687Z","serverNow":"2026-12-11T18:34:30.000Z"}""" : """{"status":404,"message":"The requested resource wasn't found.","data":{}}""";
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }));
        var answer = await api.MembershipAsync("s", End);
        Check(requests.Single().Route == "/api/odyle/game-membership", requests.Single().Body == """{"sessionId":"s","adapter":"global-reference-v2","until":"2026-12-30T16:55:35.687Z"}""", "the request names the session, the decoder's adapter and the end in UTC: " + requests.Single().Body);
        Check(answer is { Membership: "yes", MembershipUntil: "2026-12-30T16:55:35.687Z" }, "the answer says the account's membership");
        // An end in another offset goes in UTC.
        await api.MembershipAsync("s", End.ToOffset(TimeSpan.FromHours(1)));
        Check(requests.Last().Body.EndsWith("\"until\":\"2026-12-30T16:55:35.687Z\"}", StringComparison.Ordinal), "the end goes in UTC");
        status = HttpStatusCode.NotFound;
        try { await api.MembershipAsync("s", End); throw new Exception("Membership check failed: a 404 was taken for stored."); }
        catch (HttpRequestException error) when (error.StatusCode == HttpStatusCode.NotFound) { }
        Check(PartyApi.MembershipAdapterRefused == "This packet adapter is not accepted.", "the backend's refusal of the adapter, as for the key counts");
    }
    static void News()
    {
        static JsonElement Json(string text) => JsonElement.Parse(text);
        var news = RealtimeNews.Parse(Json("""{"membershipAlerts":[{"state":"soon","until":"2026-12-30T16:55:35.687Z"},{"state":"later","until":"x"},{"until":"2026-12-30T16:55:35.687Z"},{"state":"ended","until":"2026-12-30T16:55:35.687Z"}]}"""));
        Check(news is { Refresh: false, MembershipAlerts: [{ State: "soon" }, { State: "ended" }] }, RealtimeNews.Parse(Json("""{"refresh":true}""")).MembershipAlerts.Length == 0, RealtimeNews.Parse(Json("""{"membershipAlerts":5}""")).MembershipAlerts.Length == 0, "the warnings it knows, nothing else");
        // On until turned off, in the tray only while the tray is on.
        Check(NotificationSettings.Default.MembershipInTray, !new NotificationSettings(Kinds: new(Membership: false)).MembershipInTray, !new NotificationSettings(Channels: new(Tray: false)).MembershipInTray, "membership warnings show in the tray until turned off");
        var saved = RealtimeNews.Parse(Json("""{"notifications":{"channels":{"tray":true,"browser":true,"push":true},"leadMinutes":[15],"kinds":{"runs":true,"cap":false,"membership":false},"saved":true}}"""));
        Check(saved.Notifications is { MembershipInTray: false, ReadyInTray: true }, RealtimeNews.Parse(Json("""{"notifications":{"kinds":{"runs":true,"membership":null}}}""")).Notifications is { MembershipInTray: true }, "the account's switch, and null as on");
        try
        {
            Localizer.Use("en", CultureInfo.GetCultureInfo("en-GB"), CultureInfo.GetCultureInfo("en-GB"));
            var until = Iso(DateTimeOffset.Now.Date.AddDays(3).AddHours(17).AddMinutes(55));
            var soon = new MembershipAlert("soon", until).Notice(DateTimeOffset.Now.Date.AddHours(12));
            Check(soon.Title == "Your membership ends in 4 days", soon.Text.StartsWith("The game's membership ends ", StringComparison.Ordinal), soon.Text.EndsWith(" 17:55. Renew it in the game to keep its benefits.", StringComparison.Ordinal), "soon: whole days, rounded up, and the local time: " + soon.Text);
            Check(new MembershipAlert("soon", Iso(DateTimeOffset.Now.AddHours(30))).Notice(DateTimeOffset.Now).Title == "Your membership ends in 2 days", new MembershipAlert("soon", Iso(DateTimeOffset.Now.AddMinutes(5))).Notice(DateTimeOffset.Now).Title == "Your membership ends in 1 day", "at least a day");
            var evening = DateTimeOffset.Now.Date.AddHours(20);
            Check(new MembershipAlert("today", Iso(evening)).Notice(evening.AddHours(-8)) == ("Your membership ends today", "The game's membership ends at 20:00."), "today, in local time");
            Check(new MembershipAlert("today", Iso(evening.AddDays(1).AddHours(-12))).Notice(evening.AddHours(-2)).Title == "Your membership ends tomorrow", "tomorrow when it ends after midnight");
            Check(new MembershipAlert("ended", until).Notice(DateTimeOffset.Now) == ("Your membership has ended", "The Odyle clock now counts with the cap without the membership. Renewed it? Log in to the game with Odyle running and it reads the new end."), "ended");
            Localizer.Use("cs", CultureInfo.GetCultureInfo("cs-CZ"), CultureInfo.GetCultureInfo("cs-CZ"));
            Check(new MembershipAlert("soon", until).Notice(DateTimeOffset.Now.Date.AddHours(12)).Title == "Členství ti končí za 4 dny", new MembershipAlert("soon", Iso(DateTimeOffset.Now.AddDays(4.5))).Notice(DateTimeOffset.Now).Title == "Členství ti končí za 5 dní", new MembershipAlert("soon", Iso(DateTimeOffset.Now.AddHours(3))).Notice(DateTimeOffset.Now).Title == "Členství ti končí za 1 den", "Czech plurals");
            var czech = new MembershipAlert("soon", until).Notice(DateTimeOffset.Now.Date.AddHours(12)).Text;
            Check(czech.StartsWith("Členství ve hře skončí ", StringComparison.Ordinal), czech.Contains(DateTimeOffset.Now.Date.AddDays(3).ToString("d. M.", CultureInfo.GetCultureInfo("cs-CZ")) + " 17:55", StringComparison.Ordinal), "Czech date: " + czech);
            Check(new MembershipAlert("today", Iso(evening)).Notice(evening.AddHours(-8)) == ("Členství ti dnes končí", "Členství ve hře skončí v 20:00."), new MembershipAlert("ended", until).Notice(DateTimeOffset.Now).Title == "Členství ti skončilo", "Czech today and ended");
        }
        finally { Localizer.Use("en", CultureInfo.GetCultureInfo("en-US"), CultureInfo.GetCultureInfo("en-US")); }
    }
    static string Iso(DateTimeOffset at) => GameMembership.Iso(at);
    sealed class Stub(Func<HttpRequestMessage, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => answer(request);
    }
}
