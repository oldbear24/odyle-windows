namespace Odyle.Core;

/// <summary>
/// The own character's key counts, from the same stat records as Odyle (resource ids, base and
/// bonus as the game shows them, docs/packet-reader.md Wire format). Only the Shugo Festival keys
/// are read so far; the Dimensional Invasion reward keys wait until a spent key shows which of
/// InvasionCandidates they are. The backend stores them under the decoder's adapter name.
/// </summary>
public static class GameKeys
{
    /// <summary>Shugo Festival keys: resource 1, the snapshot's first record, base and bonus as the game's festival
    /// window shows them ("2(+3)/21"), the same on every character of the server. A spent key took the base from 3
    /// to 2 on 2026-12-03. (80000001, read as these keys in 1.3.0, is another, per-character counter.)</summary>
    public const uint ShugoResource = 1;
    /// <summary>The Dimensional Invasion reward keys are one of these, not read yet: both are 7 (the keys' cap) on
    /// every character and refill at the 07:00 UTC reset. The log names each change, so the next key spent at an
    /// invasion tells which. (90000004, read as these keys in 1.3.0, differs per character.)</summary>
    public static readonly IReadOnlyList<uint> InvasionCandidates = [102, 103];
    /// <summary>A total above this is no key count: the record is not read.</summary>
    public const int Limit = 1000;
    public static bool IsKey(uint resource) => resource == ShugoResource;
    public static bool IsInvasionCandidate(uint resource) => resource is 102 or 103;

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

    /// <summary>The Shugo Festival keys of a walked snapshot: null without their record, with records that disagree,
    /// with timer bits (never seen on it: where their bytes sit beside the values is not known) or above Limit.</summary>
    public static KeyCount? Shugo(IReadOnlyList<StatRecord> records)
    {
        KeyCount? found = null;
        foreach (var record in records)
        {
            if (record.Resource != ShugoResource) continue;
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
/// The key counts of one stat frame. A snapshot (0B61) carries every key it holds; a key it holds
/// no readable record of is null. An update (0C61) carries the one key it changed; the other is null.
/// </summary>
public sealed record KeysObservation(KeyCount? Shugo, KeyCount? Invasion, CandidateSource Source);

/// <summary>
/// The own character's current key counts on the card, and which character they belong to. Like an
/// Odyle snapshot, a snapshot's keys belong to the character the game names next (it names it only
/// after the loading screen, so a switch's snapshot comes before the switch): they wait for that
/// name (Named), or, unnamed after 30 seconds, go to the named character (Settle). Updates keep the
/// owner of what they change; read without one, they go to the named character at once.
/// A switch drops keys that belong to the character left, never a snapshot still waiting for its name.
/// </summary>
public sealed class KeyTracker
{
    public static readonly TimeSpan NameWait = TimeSpan.FromSeconds(30);
    public KeyCount? Shugo { get; private set; }
    public KeyCount? Invasion { get; private set; }
    /// <summary>The character the keys belong to; "" while undecided.</summary>
    public string Owner { get; private set; } = "";
    /// <summary>A snapshot's keys wait for the game to name their character.</summary>
    public bool SnapshotDue { get; private set; }
    public DateTimeOffset PendingSince { get; private set; }
    public bool Any => Shugo is not null || Invasion is not null;
    private DateTimeOffset? snapshotAt;
    /// <summary>True when the counts shown changed.</summary>
    public bool Observe(KeysObservation observation, DateTimeOffset now)
    {
        var before = (Shugo, Invasion);
        if (observation.Source == CandidateSource.Snapshot)
        {
            // The same snapshot seen on a second capture interface moments later changes nothing.
            if (snapshotAt is { } last && now - last < TimeSpan.FromSeconds(2) && before == (observation.Shugo, observation.Invasion)) return false;
            snapshotAt = now;
            Shugo = observation.Shugo; Invasion = observation.Invasion;
            Owner = ""; SnapshotDue = true; PendingSince = now;
        }
        else
        {
            if (observation.Shugo is { } shugo) Shugo = shugo;
            if (observation.Invasion is { } invasion) Invasion = invasion;
        }
        return before != (Shugo, Invasion);
    }
    /// <summary>The game named its character, saved as owner: keys without an owner are its own; keys of another
    /// character that no snapshot replaced are dropped. True when the counts shown changed.</summary>
    public bool Named(string owner)
    {
        if (!Any) return false;
        if (Owner.Length == 0 || SnapshotDue) { Owner = owner; SnapshotDue = false; return false; }
        if (Owner == owner) return false;
        Clear(); return true;
    }
    /// <summary>The named character takes keys without an owner: updates at once, a snapshot unnamed after 30 seconds.</summary>
    public void Settle(string owner, DateTimeOffset now)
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
    public void Clear() { Shugo = Invasion = null; Owner = ""; SnapshotDue = false; snapshotAt = null; }
}

/// <summary>
/// What was sent to POST /api/odyle/keys on one connection: the same counts for the same session and
/// character go once; a new session (a reconnect), another character or a change sends again. A 404 (a
/// server from before key counts) stops them on this connection; a refused set (400) waits for the next
/// change; other failures try again after Retry.Backoff, a 429 when the server allows it.
/// </summary>
public sealed class KeysReporter
{
    private string? sent;
    private int failures;
    public bool Missing { get; private set; }
    public DateTimeOffset RetryAt { get; private set; } = DateTimeOffset.MinValue;
    public int Failures => failures;
    public static string Signature(string sessionId, string characterId, KeyCount? shugo, KeyCount? invasion) =>
        $"{sessionId}|{characterId}|{shugo?.Base}+{shugo?.Bonus}|{invasion?.Base}+{invasion?.Bonus}";
    /// <summary>Whether that set may go now.</summary>
    public bool Due(string signature, DateTimeOffset now) => !Missing && signature != sent && now >= RetryAt;
    /// <summary>Whether that set waits to go (now or after a failure's wait).</summary>
    public bool Waiting(string signature) => !Missing && signature != sent;
    public void Sent(string signature) { sent = signature; failures = 0; RetryAt = DateTimeOffset.MinValue; }
    /// <summary>The server refused that set: it is not sent again, the next change is.</summary>
    public void Refused(string signature) { sent = signature; failures = 0; RetryAt = DateTimeOffset.MinValue; }
    /// <summary>True the first time: the caller logs it.</summary>
    public bool NotFound() { var first = !Missing; Missing = true; return first; }
    public void Busy(DateTimeOffset until) => RetryAt = until;
    /// <summary>How long until the next try.</summary>
    public TimeSpan Failed(DateTimeOffset now) { var wait = Retry.Backoff(failures++); RetryAt = now + wait; return wait; }
}
