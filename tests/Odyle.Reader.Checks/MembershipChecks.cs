using System.Net;
using System.Net.Http;
using System.Text;
using Odyle.Core;
using Odyle.Reader;

// The game membership's end to the server: read at a login (3B E3), sent once the game named a character saved to
// the account, once per reader session and end, never while readers are paused; a 404 stops it on that connection.
// The window shows nothing of it: the server's warnings come as tray notices (PartyChecks).
static partial class ReaderChecks
{
    static async Task MembershipScenario(MainWindow window)
    {
        var server = new MembershipServer(); var inert = new PacketCapture();
        var end = DateTimeOffset.Parse("2026-12-30T16:55:35.687Z", System.Globalization.CultureInfo.InvariantCulture);
        MembershipObservation Login(DateTimeOffset? until) => new([new BenefitRecord(34, 4, 1790783726667, until?.ToUnixTimeMilliseconds() ?? 0)], until);
        try
        {
            window.Link.Api = new PartyApi("https://party.example", "token", null, server); window.Link.SessionId = "s1";
            var stamp = DateTime.UtcNow.AddSeconds(-40).ToString("yyyy-MM-dd HH:mm:ss.fffZ");
            Field("characters").SetValue(window, new[] { new Character("c1", "u", "Hero", "Lumiel", "GLOBAL_EU", 390, true, true, stamp) });
            Field("capture").SetValue(window, inert);
            // The login's frame comes before the game names the character: it waits.
            Call(window, "OnMembership", inert, Login(end));
            await Task.Delay(50);
            Check(server.Requests.Count == 0, "the end waits for the game to name a character saved to the account");
            Field("currentCharacterId").SetValue(window, "c1");
            window.Attribution.GameId = 7UL; window.Attribution.DetectedKey = "Hero|2304"; window.Attribution.GameKey = "Hero|2304"; window.Attribution.GameName = "Hero";
            await (Task)Call(window, "SaveDetectedCharacterAsync", inert, new GameIdentity(7, "Hero", 2304, "Lumiel", "GLOBAL_EU"))!;
            await Until(() => server.Requests.Count == 1, 100);
            Check(server.Requests is [var first] && first == """{"sessionId":"s1","adapter":"global-reference-v2","until":"2026-12-30T16:55:35.687Z"}""", "the naming sends the end under the session and the decoder's adapter: " + string.Join(" | ", server.Requests));
            // The game names the character again after every loading screen, and a second login brings the same end: sent once.
            await (Task)Call(window, "SaveDetectedCharacterAsync", inert, new GameIdentity(7, "Hero", 2304, "Lumiel", "GLOBAL_EU"))!;
            Call(window, "OnMembership", inert, Login(end));
            await Task.Delay(50);
            Check(server.Requests.Count == 1, "the same end goes once per session");
            // A frame without the membership's records sends nothing and keeps the end known.
            Call(window, "OnMembership", inert, Login(null));
            await Task.Delay(50);
            Check(server.Requests.Count == 1, "no membership record: nothing is sent");
            // A renewal at the next login goes at once; a new reader session sends the end again.
            var renewed = end.AddDays(30);
            Call(window, "OnMembership", inert, Login(renewed));
            await Until(() => server.Requests.Count == 2, 100);
            Check(server.Requests[1].Contains("\"until\":\"2027-01-29T16:55:35.687Z\""), "a new end goes at once: " + server.Requests[1]);
            window.Link.SessionId = "s2"; await (Task)Call(window, "SendMembershipAsync")!;
            await Until(() => server.Requests.Count == 3, 100);
            Check(server.Requests[2].Contains("\"sessionId\":\"s2\""), "a new reader session sends it again");
            // Paused readers send nothing.
            Field("readerPaused").SetValue(window, true); window.Link.SessionId = "s3";
            await (Task)Call(window, "SendMembershipAsync")!;
            Check(server.Requests.Count == 3, "nothing goes while the server pauses packet readers");
            Field("readerPaused").SetValue(window, false);
            // A failure is tried again at the next naming.
            server.Status = HttpStatusCode.BadGateway;
            await (Task)Call(window, "SendMembershipAsync")!;
            Check(server.Requests.Count == 4 && Conn(window).MembershipSent.StartsWith("s2|", StringComparison.Ordinal), "a failed send is not taken for sent");
            server.Status = HttpStatusCode.OK;
            await (Task)Call(window, "SaveDetectedCharacterAsync", inert, new GameIdentity(7, "Hero", 2304, "Lumiel", "GLOBAL_EU"))!;
            await Until(() => server.Requests.Count == 5, 100);
            Check(Conn(window).MembershipSent.StartsWith("s3|", StringComparison.Ordinal), "and goes at the next naming");
            // A server from before it (404) gets none on this connection.
            Field("connection").SetValue(window, new ConnectionState()); server.Status = HttpStatusCode.NotFound;
            await (Task)Call(window, "SendMembershipAsync")!;
            Check(server.Requests.Count == 6 && Conn(window).MembershipMissing, "a 404 is noted");
            server.Status = HttpStatusCode.OK;
            Call(window, "OnMembership", inert, Login(end.AddDays(60)));
            await Task.Delay(50);
            Check(server.Requests.Count == 6, "and nothing more is sent to that server");
            // A new connection to a server that takes it sends the end kept from the login.
            Field("connection").SetValue(window, new ConnectionState());
            await (Task)Call(window, "SendMembershipAsync")!;
            Check(server.Requests.Count == 7, "a new connection sends the end kept from the login");
        }
        finally
        {
            Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Link.Api = null; window.Link.SessionId = "";
            Field("currentCharacterId").SetValue(window, ""); Field("characters").SetValue(window, Array.Empty<Character>()); Field("membershipUntil").SetValue(window, null);
        }
    }
    // Answers every route with {} and the membership route with Status, keeping its request bodies.
    sealed class MembershipServer : HttpMessageHandler
    {
        public readonly List<string> Requests = [];
        public HttpStatusCode Status = HttpStatusCode.OK;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var membership = request.RequestUri!.AbsolutePath == "/api/odyle/game-membership";
            if (membership) Requests.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(token));
            var status = membership ? Status : HttpStatusCode.OK;
            var body = status != HttpStatusCode.OK ? $$"""{"status":{{(int)status}},"message":"Server says no."}""" : membership ? """{"membership":"yes","membershipUntil":"2026-12-30T16:55:35.687Z","serverNow":"2026-12-11T18:34:30.000Z"}""" : """{"serverNow":"2026-12-11T18:34:30.000Z"}""";
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
