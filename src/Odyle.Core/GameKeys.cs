namespace Odyle.Core;

/// <summary>
/// One of the counts the game shows on its character selection: the name the backend knows it by, its stat
/// resource and whether it belongs to the server, being the same on every character there. LogName is for the log.
/// </summary>
public sealed record EntryKind(string Name, uint Resource, bool Server, string LogName);

/// <summary>
/// The own character's entry counts, from the same stat records as Odyle (resource ids, base and bonus as
/// the game shows them, docs/packet-reader.md Wire format): the six the game itself lists on its character
/// selection. The backend stores them under the decoder's adapter name.
/// </summary>
public static class GameKeys
{
    /// <summary>Shugo Festival keys: resource 1, the snapshot's first record, base and bonus as the game's festival
    /// window shows them ("2(+3)/21"), the same on every character of the server. A spent key took the base from 3
    /// to 2 on 2026-12-03.</summary>
    public const uint ShugoResource = 1;
    /// <summary>Dimensional Invasion reward keys: resource 8, base only, the same on every character of the server. A
    /// key spent at an invasion took it from 4 to 3 on 2026-12-03, when the game had shown 4. (90000004, read as these
    /// keys in 1.3.0, differs per character; 102 and 103, the candidates of 1.3.1, did not move.)</summary>
    public const uint InvasionResource = 8;
    /// <summary>The counts read, in the order of the game's character selection. On 2026-12-24 all six equalled what
    /// that screen showed for two characters of a server: 8 + 19 and 14 + 8 (Nightmare), 0 + 1 and 1 (Ludra), and the
    /// same on both 0 + 4 (Shugo), 1 (invasion), 14 + 15 (Daily Dungeon) and 3 + 25 (Ascension Trial, 80000001, which
    /// 1.3.0 read as the Shugo keys). Those four belong to the server: a trial done on one character is spent on all.</summary>
    public static readonly IReadOnlyList<EntryKind> Kinds =
    [
        new("nightmare", 4, false, "Nightmare entries"),
        new("ludra", 90000002, false, "Ludra rewards"),
        new("shugo", ShugoResource, true, "Shugo Festival keys"),
        new("invasion", InvasionResource, true, "Dimensional Invasion keys"),
        new("daily", 101, true, "Daily Dungeon entries"),
        new("ascension", 80000001, true, "Ascension Trial entries"),
    ];
    /// <summary>A total above this is no count: the record is not read.</summary>
    public const int Limit = 1000;
    /// <summary>The place of a resource's count in Kinds, -1 for any other resource.</summary>
    public static int IndexOf(uint resource)
    {
        for (var i = 0; i < Kinds.Count; i++) if (Kinds[i].Resource == resource) return i;
        return -1;
    }
    public static bool IsKey(uint resource) => IndexOf(resource) >= 0;
    /// <summary>Every count of a walked snapshot (Read), those without a readable record left out.</summary>
    public static EntryCounts ReadAll(IReadOnlyList<StatRecord> records)
    {
        var counts = EntryCounts.None;
        for (var i = 0; i < Kinds.Count; i++) if (Read(records, Kinds[i].Resource) is { } count) counts = counts.With(i, count);
        return counts;
    }

    /// <summary>
    /// The stat snapshot (0B61) walked whole with the live client's record format: a tag, the resource id (u32 LE),
    /// the base varint (tag bit 4), the bonus varint (bit 8), then 8 bytes for bit 1 and 8 for bit 2 (timers: 3 and
    /// 7 hours in milliseconds are seen). Null unless the records end exactly with the payload and its count, so a
    /// layout this does not understand yields nothing rather than a guess. Never throws.
    /// </summary>
    public static List<StatRecord>? Walk(ReadOnlySpan<byte> payload)
    {
        var p = 0;
        if (!OdyleDecoder.TryVarint(payload, ref p, out var count) || count > (ulong)payload.Length / 5) return null;
        var records = new List<StatRecord>((int)count);
        for (var i = 0UL; i < count; i++)
        {
            if (payload.Length - p < 5 || (payload[p] & ~0x0f) != 0) return null;
            var tag = payload[p]; var resource = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(payload[(p + 1)..]); p += 5;
            ulong value = 0, bonus = 0;
            if ((tag & 4) != 0 && !OdyleDecoder.TryVarint(payload, ref p, out value)) return null;
            if ((tag & 8) != 0 && !OdyleDecoder.TryVarint(payload, ref p, out bonus)) return null;
            var timers = ((tag & 1) != 0 ? 8 : 0) + ((tag & 2) != 0 ? 8 : 0);
            if (payload.Length - p < timers) return null;
            p += timers;
            records.Add(new(tag, resource, (long)value, (long)bonus));
        }
        return p == payload.Length ? records : null;
    }

    /// <summary>One count of a walked snapshot (a resource of Kinds): null without its record, with
    /// records that disagree, with timer bits (never seen on them: where their bytes sit beside the values is not
    /// known) or above Limit.</summary>
    public static KeyCount? Read(IReadOnlyList<StatRecord> records, uint resource)
    {
        KeyCount? found = null;
        foreach (var record in records)
        {
            if (record.Resource != resource) continue;
            if ((record.Tag & 3) != 0 || record.Total > Limit) return null;
            var count = new KeyCount((int)record.Base, (int)record.Bonus);
            if (found is { } first && first != count) return null;
            found = count;
        }
        return found;
    }
}

/// <summary>One key count: base and bonus as the game shows them ("3+3"; "6" when the bonus is 0).</summary>
public readonly record struct KeyCount(int Base, int Bonus)
{
    // Not sent: the backend takes base and bonus.
    [System.Text.Json.Serialization.JsonIgnore] public int Total => Base + Bonus;
    public override string ToString() => Bonus == 0 ? Base.ToString(System.Globalization.CultureInfo.InvariantCulture) : $"{Base}+{Bonus}";
}

/// <summary>
/// The counts known, one place for each of GameKeys.Kinds; an unknown one is null. Immutable, and equal
/// when every count is.
/// </summary>
public sealed class EntryCounts : IEquatable<EntryCounts>
{
    private readonly KeyCount?[] counts;
    private EntryCounts(KeyCount?[] counts) => this.counts = counts;
    public static readonly EntryCounts None = new(new KeyCount?[GameKeys.Kinds.Count]);
    public static EntryCounts Of(KeyCount? shugo = null, KeyCount? invasion = null, KeyCount? nightmare = null, KeyCount? ludra = null, KeyCount? daily = null, KeyCount? ascension = null) =>
        new([nightmare, ludra, shugo, invasion, daily, ascension]);
    /// <summary>The count at a place of GameKeys.Kinds.</summary>
    public KeyCount? this[int kind] => counts[kind];
    public KeyCount? Shugo => counts[GameKeys.IndexOf(GameKeys.ShugoResource)];
    public KeyCount? Invasion => counts[GameKeys.IndexOf(GameKeys.InvasionResource)];
    public bool Any => counts.Any(c => c is not null);
    public EntryCounts With(int kind, KeyCount count)
    {
        var next = (KeyCount?[])counts.Clone(); next[kind] = count;
        return new(next);
    }
    /// <summary>These counts with the ones an update knows in their place.</summary>
    public EntryCounts With(EntryCounts update) => new(counts.Select((count, i) => update.counts[i] ?? count).ToArray());
    /// <summary>The known counts by the names the backend stores them under.</summary>
    public Dictionary<string, KeyCount> ByName()
    {
        var known = new Dictionary<string, KeyCount>();
        for (var i = 0; i < counts.Length; i++) if (counts[i] is { } count) known[GameKeys.Kinds[i].Name] = count;
        return known;
    }
    public bool Equals(EntryCounts? other) => other is not null && counts.AsSpan().SequenceEqual(other.counts);
    public override bool Equals(object? obj) => Equals(obj as EntryCounts);
    public override int GetHashCode() { var hash = new HashCode(); foreach (var count in counts) hash.Add(count); return hash.ToHashCode(); }
    /// <summary>"nightmare 8+19, shugo 0+4": the known counts, for the log and the signature of a refused set.</summary>
    public override string ToString() => string.Join(", ", ByName().Select(c => c.Key + " " + c.Value));
}

/// <summary>
/// The counts of one stat frame. A snapshot (0B61) carries every count it holds; one it holds no
/// readable record of is null. An update (0C61) carries the one count it changed; the others are null.
/// </summary>
public sealed record KeysObservation(EntryCounts Counts, CandidateSource Source);

/// <summary>
/// The own character's current key counts on the card, and which character they belong to. Like an
/// Odyle snapshot, a snapshot's keys belong to the character the game names next (it names it only
/// after the loading screen, so a switch's snapshot comes before the switch): they wait for that
/// name (Named), or, unnamed after 30 seconds without a loading screen, go to the named character (Settle). Updates keep the
/// owner of what they change; read without one, they go to the named character at once.
/// A switch drops keys that belong to the character left, never a snapshot still waiting for its name.
/// Unsent are the counts the game showed since they were last sent, changed or not: only those go to the server,
/// which takes a weekly count it gets as read this week (POST /api/odyle/keys). An older one stays on the card.
/// </summary>
public sealed class KeyTracker
{
    public static readonly TimeSpan NameWait = TimeSpan.FromSeconds(30);
    public EntryCounts Counts { get; private set; } = EntryCounts.None;
    public EntryCounts Unsent { get; private set; } = EntryCounts.None;
    /// <summary>The character the keys belong to; "" while undecided.</summary>
    public string Owner { get; private set; } = "";
    /// <summary>A snapshot's keys wait for the game to name their character.</summary>
    public bool SnapshotDue { get; private set; }
    public TimeSpan PendingSince { get; private set; }
    public bool Any => Counts.Any;
    private TimeSpan? snapshotAt;
    /// <summary>True when the counts shown changed.</summary>
    public bool Observe(KeysObservation observation, TimeSpan now)
    {
        var before = Counts;
        if (observation.Source == CandidateSource.Snapshot)
        {
            // The same snapshot seen on a second capture interface moments later changes nothing.
            if (snapshotAt is { } last && now - last < TimeSpan.FromSeconds(2) && before.Equals(observation.Counts)) return false;
            snapshotAt = now;
            Counts = Unsent = observation.Counts;
            Owner = ""; SnapshotDue = true; PendingSince = now;
        }
        else { Counts = Counts.With(observation.Counts); Unsent = Unsent.With(observation.Counts); }
        return !before.Equals(Counts);
    }
    /// <summary>The game named its character at said, saved as owner: keys without an owner are its own, except a
    /// snapshot's that came after the name (Moments.Names; others: another name or switch waits); keys of another character that no
    /// snapshot replaced are dropped. True when the counts shown changed.</summary>
    public bool Named(string owner, TimeSpan said, bool others = false)
    {
        if (!Any || SnapshotDue && !Moments.Names(said, PendingSince, others)) return false;
        if (Owner.Length == 0 || SnapshotDue) { Owner = owner; SnapshotDue = false; return false; }
        if (Owner == owner) return false;
        Clear(); return true;
    }
    /// <summary>The named character takes keys without an owner: updates at once, a snapshot unnamed after 30 seconds.</summary>
    public void Settle(string owner, TimeSpan now)
    {
        if (!Any || Owner.Length > 0 || SnapshotDue && now - PendingSince < NameWait) return;
        Owner = owner; SnapshotDue = false;
    }
    /// <summary>The game switched characters: true when keys of the character left were dropped.</summary>
    public bool Switched()
    {
        if (SnapshotDue || !Any) return false;
        Clear(); return true;
    }
    /// <summary>The counts to send now: what the game shows from here on is unsent again.</summary>
    public EntryCounts Take() { var taken = Unsent; Unsent = EntryCounts.None; return taken; }
    /// <summary>Taken counts of owner that did not arrive: they are unsent again, under what the game showed since.</summary>
    public void GiveBack(string owner, EntryCounts taken) { if (Owner == owner) Unsent = taken.With(Unsent); }
    public void Clear() { Counts = Unsent = EntryCounts.None; Owner = ""; SnapshotDue = false; snapshotAt = null; }
}

/// <summary>
/// When POST /api/odyle/keys may be asked on one connection; what goes are the counts the game showed since the
/// last time (KeyTracker.Unsent). A 404 (a server from before key counts) stops them on this connection; a refused
/// set (400) waits for a change, another character or a new session; other failures try again after Retry.Backoff,
/// a 429 when the server allows it.
/// </summary>
public sealed class KeysReporter
{
    private string? refused;
    private int failures;
    public bool Missing { get; private set; }
    public DateTimeOffset RetryAt { get; private set; } = DateTimeOffset.MinValue;
    public int Failures => failures;
    public static string Signature(string sessionId, string characterId, EntryCounts counts) => $"{sessionId}|{characterId}|{counts}";
    /// <summary>Whether that set may go now.</summary>
    public bool Due(string signature, DateTimeOffset now) => !Missing && signature != refused && now >= RetryAt;
    public void Sent() { refused = null; failures = 0; RetryAt = DateTimeOffset.MinValue; }
    /// <summary>The server refused that set: it is not sent again, the next change is.</summary>
    public void Refused(string signature) { refused = signature; failures = 0; RetryAt = DateTimeOffset.MinValue; }
    /// <summary>True the first time: the caller logs it.</summary>
    public bool NotFound() { var first = !Missing; Missing = true; return first; }
    public void Busy(DateTimeOffset until) => RetryAt = until;
    /// <summary>How long until the next try.</summary>
    public TimeSpan Failed(DateTimeOffset now) { var wait = Retry.Backoff(failures++); RetryAt = now + wait; return wait; }
}
