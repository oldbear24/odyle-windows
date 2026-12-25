using System.Net;
using System.Text;
using System.Text.Json;
using Odyle.Core;

// The key counts beside the decoder (PacketChecks.Keys): which character they belong to (KeyTracker),
// when they are sent again (KeysReporter) and the wire contract of POST /api/odyle/keys.
static class KeysChecks
{
    static KeysObservation Snapshot(KeyCount? shugo, KeyCount? invasion) => new(EntryCounts.Of(shugo, invasion), CandidateSource.Snapshot);
    static KeysObservation Update(KeyCount? shugo, KeyCount? invasion) => new(EntryCounts.Of(shugo, invasion), CandidateSource.Update);
    // The author's main character as the game showed it on 2026-12-24.
    static readonly EntryCounts Main = EntryCounts.Of(shugo: new(0, 4), invasion: new(1, 0), nightmare: new(8, 19), ludra: new(0, 1), daily: new(14, 15), ascension: new(3, 25));
    public static async Task Run()
    {
        Counts();
        Tracker();
        Unsent();
        Reporter();
        await Wire();
        Console.WriteLine("Key count ownership, sending rules and wire contract passed.");
    }
    static void Counts()
    {
        Check(!EntryCounts.None.Any, EntryCounts.None.ToString().Length == 0, Main.Any, "nothing known, and something");
        Check(Main.ToString() == "nightmare 8+19, ludra 0+1, shugo 0+4, invasion 1, daily 14+15, ascension 3+25", "in the game's order: " + Main);
        Check(GameKeys.Kinds.Where(k => k.Server).Select(k => k.Name).SequenceEqual(["shugo", "invasion", "daily", "ascension"]), GameKeys.Kinds.Select(k => k.Resource).Distinct().Count() == 6, "what belongs to the server");
        // Equal by their counts, whichever object holds them; a known zero is not an unknown count.
        Check(EntryCounts.Of(new(1, 2)).Equals(EntryCounts.Of(new(1, 2))), EntryCounts.Of(new(1, 2)).GetHashCode() == EntryCounts.Of(new(1, 2)).GetHashCode(), !EntryCounts.Of(new(0, 0)).Equals(EntryCounts.None), EntryCounts.Of(new(0, 0)).Any, "equality");
        var spent = Main.With(EntryCounts.None.With(0, new(7, 19)));
        Check(spent[0] == new KeyCount(7, 19), spent.Shugo == new KeyCount(0, 4), Main[0] == new KeyCount(8, 19), "an update replaces its count only, in a new object");
    }
    static void Tracker()
    {
        var at = TimeSpan.FromDays(20); var keys = new KeyTracker();
        Check(!keys.Any, !keys.Named("c1", at), keys.Owner == "", "nothing known: naming changes nothing");
        // A login: the snapshot comes first and waits for the game to name its character.
        Check(keys.Observe(Snapshot(new(3, 3), new(6, 0)), at), keys.SnapshotDue, keys.Owner == "", "a snapshot's keys wait for their character");
        keys.Settle("c1", at.AddSeconds(10));
        Check(keys.Owner == "", "the named character does not take a fresh snapshot before 30 seconds");
        Check(!keys.Named("c1", at.AddSeconds(-3.1)), !keys.Named("c1", at.AddSeconds(-2), others: true), keys.Owner == "", keys.SnapshotDue, "a name said before the snapshot, handled after a slow request, does not take it, nor one just before it while a switch waits");
        var swapped = new KeyTracker(); swapped.Observe(Snapshot(new(3, 3), null), at); swapped.Named("c1", at.AddSeconds(-2.9)); Check(swapped.Owner == "c1", "a name just before its own snapshot does");
        Check(!keys.Named("c1", at), keys.Owner == "c1", !keys.SnapshotDue, "the game names the snapshot's character");
        // The same snapshot seen on a second capture interface a moment later leaves the owner alone.
        Check(!keys.Observe(Snapshot(new(3, 3), new(6, 0)), at.AddSeconds(1)), keys.Owner == "c1", !keys.SnapshotDue, "a duplicate snapshot changes nothing");
        // Updates keep their owner; a change says so, the same counts again do not.
        Check(keys.Observe(Update(new(3, 4), null), at), keys.Counts.Shugo == new KeyCount(3, 4), keys.Counts.Invasion == new KeyCount(6, 0), keys.Owner == "c1", "a Shugo key gained, the invasion keys kept");
        Check(!keys.Observe(Update(new(3, 4), null), at), "the same count again is no change");
        Check(!keys.Named("c1", at.AddSeconds(2)), keys.Owner == "c1", "the game naming the same character again keeps the keys");
        // A teleport: a new snapshot with the same character, named again after the loading screen.
        keys.Observe(Snapshot(new(3, 4), new(6, 0)), at.AddMinutes(1));
        Check(keys.Owner == "", keys.SnapshotDue, "a teleport's snapshot waits for the name too");
        keys.Named("c1", at.AddMinutes(1).AddSeconds(8)); Check(keys.Owner == "c1", "and goes back to the same character");
        // A switch: the new character's snapshot comes before the switch, and survives it.
        keys.Observe(Snapshot(new(2, 0), null), at.AddMinutes(2));
        Check(!keys.Switched(), keys.Counts.Shugo == new KeyCount(2, 0), keys.Counts.Invasion is null, "a switch keeps the snapshot waiting for its name");
        keys.Named("c2", at.AddMinutes(3)); Check(keys.Owner == "c2", "the new character takes it");
        // A switch the snapshot did not come with (lost bytes): the keys of the character left go.
        Check(keys.Switched(), !keys.Any, keys.Owner == "", "a switch drops the keys of the character left");
        // An update read without a snapshot (a reader started after login) goes to the named character at once.
        keys.Observe(Update(null, new(5, 0)), at);
        Check(keys.Owner == "", !keys.SnapshotDue, "an update without an owner");
        keys.Settle("c1", at); Check(keys.Owner == "c1", keys.Counts.Invasion == new KeyCount(5, 0), keys.Counts.Shugo is null, "goes to the named character");
        // The game names another character without a switch or snapshot (a new connection): the old keys go.
        Check(keys.Named("c2", at), !keys.Any, "keys of another character are dropped when the game names a new one");
        // A snapshot unnamed for 30 seconds (one sent without a world load) goes to the named character.
        keys.Observe(Snapshot(new(1, 1), null), at);
        keys.Settle("c1", at.AddSeconds(29)); Check(keys.Owner == "", "not yet at 29 seconds");
        keys.Settle("c1", at.AddSeconds(30)); Check(keys.Owner == "c1", !keys.SnapshotDue, "at 30 seconds");
        // A snapshot without either key replaces nothing (the decoder raises nothing); one with a single key replaces both.
        keys.Observe(Update(null, new(7, 0)), at); keys.Observe(Snapshot(new(4, 0), null), at);
        Check(keys.Counts.Shugo == new KeyCount(4, 0), keys.Counts.Invasion is null, "a snapshot replaces the counts it does not hold too");
        keys.Clear(); Check(!keys.Any, !keys.Unsent.Any, keys.Owner == "", !keys.SnapshotDue, "clearing forgets everything");
    }
    // Only what the game showed since the last time goes: the server takes a weekly count it gets as read this week.
    static void Unsent()
    {
        var at = TimeSpan.FromDays(20); var keys = new KeyTracker();
        keys.Observe(new(Main, CandidateSource.Snapshot), at); keys.Named("c1", at.AddSeconds(8));
        Check(keys.Take().Equals(Main), !keys.Unsent.Any, keys.Counts.Equals(Main), "a snapshot goes whole, once, and stays on the card");
        keys.Observe(Update(new(0, 3), null), at.AddMinutes(1)); keys.Observe(Update(null, new(0, 0)), at.AddMinutes(1));
        Check(keys.Unsent.Equals(EntryCounts.Of(new(0, 3), new(0, 0))), keys.Counts.Equals(Main.With(keys.Unsent)), "of a change only the counts that changed, a spent key too");
        // A failure gives them back; what the game showed meanwhile is newer.
        var taken = keys.Take(); keys.Observe(Update(new(0, 2), null), at.AddMinutes(2)); keys.GiveBack("c1", taken);
        Check(keys.Unsent.Equals(EntryCounts.Of(new(0, 2), new(0, 0))), "nothing the game showed is lost, and the newest count wins");
        // The same numbers shown again, as at the first login after a reset with nothing spent, are news to the server.
        keys.Take(); keys.Observe(new(keys.Counts, CandidateSource.Snapshot), at.AddDays(1));
        Check(keys.Unsent.Equals(keys.Counts), "the same counts shown again go again");
        // Another character's request that fails late gives nothing to the one played now.
        keys.Named("c1", at.AddDays(1).AddSeconds(8)); taken = keys.Take(); keys.Observe(Snapshot(new(5, 0), null), at.AddDays(2)); keys.Switched(); keys.GiveBack("c1", taken);
        Check(keys.Unsent.Equals(EntryCounts.Of(new(5, 0))), "counts of the character left are not given to the next one");
        keys.Named("c2", at.AddDays(2).AddSeconds(8)); keys.GiveBack("c1", taken); Check(keys.Unsent.Equals(EntryCounts.Of(new(5, 0))), "nor once it is named");
        keys.Switched(); Check(!keys.Unsent.Any, "a switch drops the unsent counts of the character left");
    }
    static void Reporter()
    {
        var at = DateTimeOffset.UnixEpoch.AddDays(20000); var report = new KeysReporter();
        var first = KeysReporter.Signature("s1", "c1", EntryCounts.Of(new(3, 3), new(6, 0)));
        Check(report.Due(first, at), "the first counts are due");
        report.Refused(first);
        Check(!report.Due(first, at), "a refused set for the same session and character is not sent again");
        Check(report.Due(KeysReporter.Signature("s2", "c1", EntryCounts.Of(new(3, 3), new(6, 0))), at), "a new reader session tries it again");
        Check(report.Due(KeysReporter.Signature("s1", "c2", EntryCounts.Of(new(3, 3), new(6, 0))), at), report.Due(KeysReporter.Signature("s1", "c1", EntryCounts.Of(new(3, 4), new(6, 0))), at), "and so do another character and a change");
        Check(report.Due(KeysReporter.Signature("s1", "c1", EntryCounts.Of(new(3, 3), null)), at), KeysReporter.Signature("s1", "c1", EntryCounts.Of(null, new(3, 3))) != KeysReporter.Signature("s1", "c1", EntryCounts.Of(new(3, 3), null)), "a key that went unknown is a change too, and the keys are told apart");
        // A failure waits as Retry.Backoff says: 15 s, 30 s, 1 min, 2 min, then 5 min; a success resets it.
        var changed = KeysReporter.Signature("s1", "c1", EntryCounts.Of(new(2, 3), new(6, 0)));
        Check(report.Failed(at) == TimeSpan.FromSeconds(15), !report.Due(changed, at.AddSeconds(14)), report.Due(changed, at.AddSeconds(15)), "a failure waits 15 seconds");
        Check(report.Failed(at) == TimeSpan.FromSeconds(30), report.Failed(at) == TimeSpan.FromMinutes(1), report.Failed(at) == TimeSpan.FromMinutes(2), report.Failed(at) == TimeSpan.FromMinutes(5), "then longer, never more than every 5 minutes");
        Check(report.Failures == 5, "failures are counted for the log's once");
        report.Sent(); Check(report.Failures == 0, report.RetryAt == DateTimeOffset.MinValue, report.Due(first, at), report.Due(changed, at), "a success resets the wait, and the same counts shown again may go again");
        // 429: until the server allows requests again.
        var busy = KeysReporter.Signature("s1", "c1", EntryCounts.Of(new(1, 3), new(6, 0)));
        report.Busy(at.AddSeconds(40)); Check(!report.Due(busy, at.AddSeconds(39)), report.Due(busy, at.AddSeconds(40)), "a busy server is waited for");
        // 400: that set is not sent again, the next change is.
        report.Refused(busy); Check(!report.Due(busy, at.AddMinutes(10)), report.Due(KeysReporter.Signature("s1", "c1", EntryCounts.Of(new(0, 3), new(6, 0))), at.AddMinutes(10)), "a refused set waits for the next change");
        // 404: a server from before key counts gets none on this connection; it is logged once.
        Check(report.NotFound(), !report.NotFound(), report.Missing, "a 404 is noted once");
        Check(!report.Due(KeysReporter.Signature("s9", "c9", EntryCounts.Of(new(9, 9), null)), at.AddDays(1)), "and nothing is sent after it");
    }
    static async Task Wire()
    {
        var requests = new List<(string Route, string Body)>(); var status = HttpStatusCode.OK;
        using var api = new PartyApi("https://party.example", "token", null, new Stub(async request =>
        {
            requests.Add((request.RequestUri!.AbsolutePath, await request.Content!.ReadAsStringAsync()));
            var body = status == HttpStatusCode.OK ? """{"serverNow":"2026-12-03T20:00:00.000Z"}""" : """{"status":404,"message":"The requested resource wasn't found.","data":{}}""";
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }));
        await api.KeysAsync("s", "c", EntryCounts.Of(new KeyCount(3, 3), new KeyCount(6, 0)));
        using (var sent = JsonDocument.Parse(requests.Single().Body))
        {
            var root = sent.RootElement; var keys = root.GetProperty("keys");
            Check(requests.Single().Route == "/api/odyle/keys" && root.GetProperty("sessionId").GetString() == "s" && root.GetProperty("characterId").GetString() == "c" && root.GetProperty("adapter").GetString() == "global-reference-v2", "the keys' request names the session, character and the decoder's adapter");
            Check(keys.GetRawText() == """{"shugo":{"base":3,"bonus":3},"invasion":{"base":6,"bonus":0}}""", "the counts go as base and bonus: " + keys.GetRawText());
        }
        await api.KeysAsync("s", "c", EntryCounts.Of(new KeyCount(2, 4), null));
        using (var sent = JsonDocument.Parse(requests.Last().Body)) Check(sent.RootElement.GetProperty("keys").GetRawText() == """{"shugo":{"base":2,"bonus":4}}""", "an unknown key is left out");
        await api.KeysAsync("s", "c", EntryCounts.Of(null, new KeyCount(5, 0)));
        using (var sent = JsonDocument.Parse(requests.Last().Body)) Check(sent.RootElement.GetProperty("keys").GetRawText() == """{"invasion":{"base":5,"bonus":0}}""", "either key may be missing");
        // All six, by the names the backend stores them under, in the order of the game's character selection.
        await api.KeysAsync("s", "c", Main);
        using (var sent = JsonDocument.Parse(requests.Last().Body)) Check(sent.RootElement.GetProperty("keys").GetRawText() == """{"nightmare":{"base":8,"bonus":19},"ludra":{"base":0,"bonus":1},"shugo":{"base":0,"bonus":4},"invasion":{"base":1,"bonus":0},"daily":{"base":14,"bonus":15},"ascension":{"base":3,"bonus":25}}""", "every count goes by its name: " + requests.Last().Body);
        status = HttpStatusCode.NotFound;
        try { await api.KeysAsync("s", "c", EntryCounts.Of(new KeyCount(1, 1), null)); throw new Exception("Keys check failed: a 404 was taken for stored."); }
        catch (HttpRequestException error) when (error.StatusCode == HttpStatusCode.NotFound) { }
    }
    sealed class Stub(Func<HttpRequestMessage, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => answer(request);
    }
}
