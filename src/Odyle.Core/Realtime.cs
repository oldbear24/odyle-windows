using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Odyle.Core;
// News from the backend's realtime topics (the dashboard's docs/api.md#realtime): a room's
// changes and its characters' heartbeats, and the account's own changes. Refresh means
// "fetch again"; Characters are changed characters to apply in place, Seen heartbeats
// (character id → lastSeenAt) and Removed that the account left the room. News for everyone
// comes on the account's topic too: Release is the version of a newer Windows release, and
// AnnouncementChanged says the announcement changed to Announcement (null when cleared).
// Notifications are the account's notification settings, saved meanwhile on the dashboard, and
// CapAlerts the cap alerts of its characters (CapAlerts.cs) and MembershipAlerts the warnings that the game's
// membership ends (GameMembership.cs), and AffordAlerts, ShortAlerts and EntryAlerts the alerts the player chose
// (ChosenAlerts.cs).
public sealed record RealtimeNews(bool Refresh, bool Removed, Character[] Characters, IReadOnlyDictionary<string, string> Seen)
{
    public Version? Release { get; init; }
    // The Windows versions held back, when the server's operators changed them (#19); null otherwise.
    public Version[]? HeldBack { get; init; }
    // The server's operators asked every app to update now (the dashboard's admin pages); null otherwise.
    public UpdateRequest? UpdateNow { get; init; }
    public bool AnnouncementChanged { get; init; }
    public Announcement? Announcement { get; init; }
    public NotificationSettings? Notifications { get; init; }
    public CapAlert[] CapAlerts { get; init; } = [];
    // Runs whose party is ready (odyle-dashboard#48).
    public PartyReady[] PartyReady { get; init; } = [];
    // Runs planned from the wishlist that invite the account (odyle-dashboard#45), and calls to a run now.
    public RunInvite[] Invites { get; init; } = [];
    // Warnings that the game's membership ends soon or ended (odyle-dashboard 2.9.0).
    public MembershipAlert[] MembershipAlerts { get; init; } = [];
    // The alerts the player chose (odyle-dashboard#277).
    public AffordAlert[] AffordAlerts { get; init; } = [];
    public ShortAlert[] ShortAlerts { get; init; } = [];
    public EntryAlert[] EntryAlerts { get; init; } = [];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    // A message the app cannot read means "fetch again".
    public static RealtimeNews Parse(JsonElement data)
    {
        var again = new RealtimeNews(true, false, [], new Dictionary<string, string>());
        if (data.ValueKind != JsonValueKind.Object) return again;
        bool Flag(string name) => data.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
        Character[] characters;
        try { characters = data.TryGetProperty("characters", out var list) && list.ValueKind == JsonValueKind.Array ? list.Deserialize<Character[]>(Json) ?? [] : []; }
        catch (JsonException) { return again; }
        // A character without an id could not be applied anywhere (PartyNews matches by id): it is dropped (#83).
        characters = characters.Where(c => c is { Id.Length: > 0 }).ToArray();
        var seen = new Dictionary<string, string>();
        if (data.TryGetProperty("seen", out var times) && times.ValueKind == JsonValueKind.Object)
            foreach (var entry in times.EnumerateObject()) if (entry.Value.ValueKind == JsonValueKind.String) seen[entry.Name] = entry.Value.GetString()!;
        Version? release = null;
        if (data.TryGetProperty("release", out var news) && news.ValueKind == JsonValueKind.Object && news.TryGetProperty("version", out var text) && text.ValueKind == JsonValueKind.String && Version.TryParse(text.GetString(), out var parsed))
            release = ReleaseFeed.Normalize(parsed);
        var changed = data.TryGetProperty("announcement", out var message) && message.ValueKind is JsonValueKind.Object or JsonValueKind.Null;
        Announcement? announcement = null;
        if (changed && message.ValueKind == JsonValueKind.Object)
        {
            try { announcement = message.Deserialize<Announcement>(Json); } catch (JsonException) { changed = false; }
            if (announcement is not { Text.Length: > 0 }) announcement = null;
        }
        NotificationSettings? notifications = null;
        if (data.TryGetProperty("notifications", out var settings) && settings.ValueKind == JsonValueKind.Object)
            try { notifications = settings.Deserialize<NotificationSettings>(Json); } catch (JsonException) { }
        CapAlert[] alerts = [];
        if (data.TryGetProperty("capAlerts", out var told) && told.ValueKind == JsonValueKind.Array)
            try { alerts = told.Deserialize<CapAlert[]>(Json)?.Where(a => a is { CharacterName.Length: > 0, State: "soon" or "full" }).ToArray() ?? []; } catch (JsonException) { }
        PartyReady[] ready = [];
        if (data.TryGetProperty("partyReady", out var parties) && parties.ValueKind == JsonValueKind.Array)
            try { ready = parties.Deserialize<PartyReady[]>(Json)?.Where(p => p is { RunId.Length: > 0, Dungeon.Length: > 0, Of: > 0 }).ToArray() ?? []; } catch (JsonException) { }
        RunInvite[] invites = [];
        if (data.TryGetProperty("invites", out var invited) && invited.ValueKind == JsonValueKind.Array)
            try { invites = invited.Deserialize<RunInvite[]>(Json)?.Where(i => i is { RunId.Length: > 0, Dungeon.Length: > 0 }).ToArray() ?? []; } catch (JsonException) { }
        MembershipAlert[] membership = [];
        if (data.TryGetProperty("membershipAlerts", out var warned) && warned.ValueKind == JsonValueKind.Array)
            try { membership = warned.Deserialize<MembershipAlert[]>(Json)?.Where(a => a is not null && MembershipAlert.Known(a.State)).ToArray() ?? []; } catch (JsonException) { }
        // The items of a list the app can say something of; a list it cannot read says nothing.
        T[] Told<T>(string name, Func<T, bool> known) where T : class
        {
            if (!data.TryGetProperty(name, out var list) || list.ValueKind != JsonValueKind.Array) return [];
            try { return list.Deserialize<T?[]>(Json)?.OfType<T>().Where(known).ToArray() ?? []; } catch (JsonException) { return []; }
        }
        var afford = Told<AffordAlert>("affordAlerts", a => a is { CharacterName.Length: > 0, Dungeons.Length: > 0 } && a.Dungeons.All(d => d is { Name.Length: > 0 }));
        var shorts = Told<ShortAlert>("shortAlerts", a => a is { CharacterName.Length: > 0, Dungeon.Length: > 0, Missing: > 0 } && Readiness.Parse(a.StartsAt) is not null);
        var entries = Told<EntryAlert>("entryAlerts", a => a is { Server.Length: > 0, Entries.Length: > 0 } && Readiness.Parse(a.ResetAt) is not null && a.Entries.All(e => e is { Name.Length: > 0 }));
        Version[]? heldBack = null;
        if (data.TryGetProperty("windowsBlocked", out var held) && held.ValueKind == JsonValueKind.Array)
            heldBack = ReleaseFeed.HeldBack(held.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()!));
        UpdateRequest? update = null;
        if (data.TryGetProperty("windowsUpdate", out var asked) && asked.ValueKind == JsonValueKind.Object)
            update = new(asked.TryGetProperty("version", out var latest) && latest.ValueKind == JsonValueKind.String && ReleaseFeed.TryParseTag(latest.GetString(), out var known) ? known : null);
        return new(Flag("refresh"), Flag("removed"), characters, seen) { Release = release, HeldBack = heldBack, UpdateNow = update, PartyReady = ready, Invites = invites, AnnouncementChanged = changed, Announcement = announcement, Notifications = notifications, CapAlerts = alerts, MembershipAlerts = membership, AffordAlerts = afford, ShortAlerts = shorts, EntryAlerts = entries };
    }
}
// "Update all apps now" (windowsUpdate): Version is the latest release the server knows, null when it
// knows none. An app at that version or newer stays as it is; an older one installs the latest release
// it is allowed (never a held-back one) and restarts, handing its live character over.
public sealed record UpdateRequest(Version? Version)
{
    public bool Needed(Version current) => Version is not { } latest || latest > ReleaseFeed.Normalize(current);
}
// The topics the app listens to: its account's own and, for each of its rooms, the room's
// changes and its heartbeats.
public static class RealtimeTopics
{
    public const string Own = "odyle.user.", Room = "odyle.room.", Presence = "odyle.presence.";
    public static string[] For(string accountId, IEnumerable<Room> rooms) => [Own + accountId, .. rooms.SelectMany(r => new[] { Room + r.Id, Presence + r.Id })];
}
// Realtime news applied to what the app shows, without fetching it again. complete is
// false when a changed character was not listed yet: the app then fetches again.
public static class PartyNews
{
    public static RoomSnapshot[] WithCharacters(RoomSnapshot[] snapshots, string roomId, Character[] changed, out bool complete)
    {
        var changedById = ById(changed);
        var found = new HashSet<string>();
        var next = snapshots.Select(s => s.Room.Id != roomId ? s : s with
        {
            // A copy without the room's shared flag keeps the one the snapshot had.
            Members = s.Members.Select(m => m with { Characters = m.Characters.Select(c => { if (!changedById.TryGetValue(c.Id, out var n)) return c; found.Add(c.Id); return n with { Shared = n.Shared ?? c.Shared }; }).ToArray() }).ToArray(),
        }).ToArray();
        complete = changedById.Keys.All(found.Contains);
        return next;
    }
    public static Character[] WithCharacters(Character[] own, Character[] changed, out bool complete)
    {
        var known = own.Select(c => c.Id).ToHashSet();
        complete = changed.All(c => known.Contains(c.Id));
        var changedById = ById(changed);
        return own.Select(c => changedById.TryGetValue(c.Id, out var n) ? n : c).ToArray();
    }
    // Heartbeats: a later lastSeenAt replaces an earlier one, never the other way round.
    public static RoomSnapshot[] WithSeen(RoomSnapshot[] snapshots, string roomId, IReadOnlyDictionary<string, string> seen) =>
        snapshots.Select(s => s.Room.Id != roomId ? s : s with
        {
            Members = s.Members.Select(m => m with { Characters = m.Characters.Select(c => seen.TryGetValue(c.Id, out var at) && Later(at, c.LastSeenAt) ? c with { LastSeenAt = at } : c).ToArray() }).ToArray(),
        }).ToArray();
    // The last copy of each character.
    private static Dictionary<string, Character> ById(Character[] changed) => changed.GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.Last());
    private static bool Later(string at, string than) => Readiness.Parse(at) is { } next && (Readiness.Parse(than) is not { } before || next > before);
}
// The realtime connection: PocketBase's server-sent events at /api/realtime. Once started
// it keeps itself up: after a drop, or any failure at all, it connects again (1, 2, 5, 10 s,
// then every 30 s) and subscribes its topics again with the account's current token. A
// connection whose answer does not begin within 30 seconds, or that stays silent for six
// minutes (the server closes idle ones after five), counts as dropped; Reconnect drops it at
// once (the app calls it when the PC wakes from sleep). Connected tells whether it is a
// reconnect: news may have been missed meanwhile. Events come from a background thread.
public sealed class RealtimeClient : IDisposable
{
    private static readonly TimeSpan[] Steps = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)];
    public static readonly TimeSpan DefaultSilence = TimeSpan.FromMinutes(6), DefaultConnectTimeout = TimeSpan.FromSeconds(30);
    // One event's data is at most this long; a longer one drops the connection.
    public const int EventLimit = 4 * 1024 * 1024;
    // The checks shorten the silence and connect limits and the waits between attempts.
    public TimeSpan Silence { get; init; } = DefaultSilence;
    public TimeSpan ConnectTimeout { get; init; } = DefaultConnectTimeout;
    public Func<int, TimeSpan> Delay { get; init; } = Backoff;
    private readonly PartyApi api;
    private readonly HttpClient http;
    private readonly CancellationTokenSource stop = new();
    private readonly object gate = new();
    // topics: what the app wants to hear; subscribed: what the server took on this connection,
    // which is less after a refused room (403).
    private string[] topics = [], subscribed = [];
    private string? clientId;
    private CancellationTokenSource? connection;
    private bool started, connectedBefore;
    public event Action<bool>? Connected;
    public event Action? Disconnected;
    public event Action<string, JsonElement>? Message;
    public bool IsConnected { get; private set; }
    // Why the last connection failed or ended, for the log.
    public string? LastProblem { get; private set; }
    public string[] Subscribed { get { lock (gate) return subscribed; } }
    public static TimeSpan Backoff(int attempt) => Steps[Math.Clamp(attempt, 0, Steps.Length - 1)];
    // Without a handler of its own it uses the one the checks gave the PartyApi, else the network.
    public RealtimeClient(PartyApi api, HttpMessageHandler? handler = null)
    {
        this.api = api;
        handler ??= api.Handler;
        http = handler is null ? new HttpClient(PartyApi.NewHandler()) : new HttpClient(handler, disposeHandler: false);
        http.BaseAddress = new Uri(api.Endpoint + "/"); http.Timeout = Timeout.InfiniteTimeSpan;
    }
    public void Start(IEnumerable<string> listen)
    {
        lock (gate) { topics = listen.Distinct().ToArray(); if (started) return; started = true; }
        _ = Task.Run(() => RunAsync(stop.Token));
    }
    // Changes the topics, for example after the account joined or left a room. The same topics are
    // subscribed again while the server took fewer of them (a room it refused just before).
    public async Task ListenAsync(IEnumerable<string> listen)
    {
        var next = listen.Distinct().ToArray();
        lock (gate) { if (next.SequenceEqual(topics) && next.SequenceEqual(subscribed)) return; topics = next; }
        if (IsConnected) { try { await SubscribeAsync(); } catch (Exception error) { LastProblem = error.Message; } }
    }
    // Drops the connection now; it connects again after a second.
    public void Reconnect(string why)
    {
        lock (gate)
        {
            if (connection is null) return;
            LastProblem = why;
            try { connection.Cancel(); } catch (ObjectDisposedException) { }
        }
    }
    private async Task SubscribeAsync()
    {
        string? id; string[] wanted;
        lock (gate) { id = clientId; wanted = topics; }
        if (id is null) return;
        var taken = wanted;
        try { await api.SubscribeAsync(id, wanted); }
        // A room the account no longer belongs to is refused: listen to the rest until the
        // app has the new list of rooms.
        catch (HttpRequestException error) when (error.StatusCode == HttpStatusCode.Forbidden && wanted.Length > 1)
        {
            taken = wanted.Where(t => t.StartsWith(RealtimeTopics.Own, StringComparison.Ordinal)).ToArray();
            await api.SubscribeAsync(id, taken);
        }
        lock (gate) if (clientId == id) subscribed = taken;
    }
    private async Task RunAsync(CancellationToken token)
    {
        var attempt = 0;
        while (!token.IsCancellationRequested)
        {
            using var current = CancellationTokenSource.CreateLinkedTokenSource(token);
            lock (gate) connection = current;
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, "api/realtime");
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
                HttpResponseMessage answer;
                using (var connecting = CancellationTokenSource.CreateLinkedTokenSource(current.Token))
                {
                    connecting.CancelAfter(ConnectTimeout);
                    try { answer = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, connecting.Token); }
                    catch (OperationCanceledException) when (!current.IsCancellationRequested) { throw new TimeoutException($"The realtime connection did not answer within {ConnectTimeout.TotalSeconds:0} s."); }
                }
                using var response = answer;
                response.EnsureSuccessStatusCode();
                using var stream = await response.Content.ReadAsStreamAsync(current.Token);
                using var reader = new StreamReader(stream, Encoding.UTF8);
                string? name = null; var data = new StringBuilder();
                while (true)
                {
                    string? line;
                    using (var quiet = CancellationTokenSource.CreateLinkedTokenSource(current.Token))
                    {
                        quiet.CancelAfter(Silence);
                        try { line = await reader.ReadLineAsync(quiet.Token); }
                        catch (OperationCanceledException) when (!current.IsCancellationRequested) { throw new TimeoutException($"The realtime connection was silent for {Silence.TotalSeconds:0} s."); }
                    }
                    if (line is null) break;
                    if (line.Length > 0)
                    {
                        if (line.StartsWith("event:", StringComparison.Ordinal)) name = line[6..].Trim();
                        else if (line.StartsWith("data:", StringComparison.Ordinal)) data.Append(data.Length > 0 ? "\n" : "").Append(line[5..].TrimStart());
                        if (data.Length > EventLimit) throw new InvalidDataException("A realtime event was larger than 4 MB.");
                        continue;
                    }
                    if (name is not null && data.Length > 0 && await DispatchAsync(name, data.ToString())) attempt = 0;
                    name = null; data.Clear();
                }
                LastProblem = "The server closed the realtime connection.";
            }
            catch (Exception) when (token.IsCancellationRequested) { break; }
            // Reconnect: LastProblem already says why.
            catch (Exception) when (current.IsCancellationRequested) { }
            // Whatever went wrong, the connection is made again; nothing ends this loop but Dispose.
            catch (Exception error) { LastProblem = error.Message; }
            lock (gate) { clientId = null; subscribed = []; connection = null; }
            if (IsConnected)
            {
                IsConnected = false;
                try { Disconnected?.Invoke(); } catch (Exception error) { LastProblem = error.Message; }
            }
            try { await Task.Delay(Delay(attempt++), token); } catch (OperationCanceledException) { break; }
        }
    }
    // Answers whether the event was the connection's start, subscribed.
    private async Task<bool> DispatchAsync(string name, string data)
    {
        using var parsed = JsonDocument.Parse(data);
        if (name == "PB_CONNECT")
        {
            lock (gate) clientId = parsed.RootElement.GetProperty("clientId").GetString();
            await SubscribeAsync();
            var again = connectedBefore; connectedBefore = true; IsConnected = true; LastProblem = null;
            Connected?.Invoke(again);
            return true;
        }
        Message?.Invoke(name, parsed.RootElement.Clone());
        return false;
    }
    public void Dispose()
    {
        stop.Cancel(); http.Dispose();
    }
}
