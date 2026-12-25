using System.Buffers;
using System.Buffers.Binary;
using K4os.Compression.LZ4;

namespace Odyle.Core;

// Bounded, receive-only TCP reassembly. Gaps never become guessed bytes.
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1711", Justification = "It reassembles one TCP stream; it is not a System.IO.Stream, and the decoder's names stay as they are.")]
public sealed class TcpReceiveStream
{
    // Held segments are bounded by their bytes (PendingLimit); the count limit only guards
    // against a flood of tiny segments, since every arriving segment is compared with each
    // held one. 2048 keeps that comparison cheap and still holds the whole 512 KB in segments
    // of 256 bytes or more, so a retransmission arriving hundreds of segments late is waited
    // for instead of resyncing the connection.
    private const int HistoryBytes = 65536, PendingLimit = 524288, PendingSegments = 2048;
    private uint? next;
    // After a reset: the sequence number just past the last byte delivered before it. A segment
    // that ends there or earlier is an old retransmission and must not decide where the stream
    // resumes, or newer data would wait behind it as a gap (and old bytes would be read again).
    private uint? resume;
    private readonly Dictionary<uint, byte[]> pending = new();
    private int pendingBytes;
    // The last 64 KB delivered, for overlap checks. It lives in the front of a
    // double-sized buffer: appending never allocates and compaction is one in-place
    // copy per 64 KB received instead of a fresh 64 KB array per segment.
    private readonly byte[] history = new byte[HistoryBytes * 2];
    private int historyLength;
    // Counted for the report (StreamCounters); the capture gives every stream of an adapter the same ones.
    public StreamCounters Counters { get; init; } = new();
    // Why the last Feed that threw did; the resync says it.
    public ResyncReason Refusal { get; private set; }
    public int WaitingSegments => pending.Count;
    public int WaitingBytes => pendingBytes;
    public DateTimeOffset? GapSince { get; private set; }
    public void Reset() { resume = next ?? resume; next = null; pending.Clear(); pendingBytes = 0; historyLength = 0; GapSince = null; }
    // The connection's SYN: its sequence number is the server's initial one and the first data
    // byte follows it. Knowing that, a first data segment that arrives late (or never) is a gap
    // instead of the start of the stream, so reading never begins in the middle of a message.
    public void Start(uint initialSequence)
    {
        if (next is not null) return;
        next = unchecked(initialSequence + 1); resume = null;
    }
    // Whether every byte before this sequence number was delivered (the server's FIN takes the number after its last byte).
    public bool Reached(uint sequence) => (next ?? resume) is { } delivered && unchecked((int)(delivered - sequence)) >= 0;
    // The in-order bytes of one segment as copies, for the checks; the capture uses the Feed below.
    public IEnumerable<byte[]> Feed(uint sequence, ReadOnlySpan<byte> payload)
    {
        var chunks = new List<byte[]>();
        Feed(sequence, payload, chunks, static (chunk, list) => list.Add(chunk.ToArray()));
        return chunks;
    }
    // Held segments that one Feed made contiguous, and where their new bytes start; reused, so a
    // segment allocates nothing unless it has to be held.
    private readonly List<uint> ready = new();
    private readonly List<(byte[] Bytes, int Start)> released = new();
    // One segment: hands `deliver` the bytes that are now in order, chunk by chunk (the segment's
    // new part, then each held segment it joined), each a span valid only during the call. The
    // stream has taken every chunk before the first is delivered, so a deliver that throws leaves
    // it where it would be had all been read.
    public void Feed<TState>(uint sequence, ReadOnlySpan<byte> payload, TState state, System.Buffers.ReadOnlySpanAction<byte, TState> deliver)
    {
        if (payload.Length == 0) return;
        if (next is null && resume is { } delivered)
        {
            if (unchecked((int)(sequence + (uint)payload.Length - delivered)) <= 0) { Counters.Duplicates++; return; }
            // A segment reaching past the last delivered byte resumes right after it, without repeating it.
            next = unchecked((int)(sequence - delivered)) < 0 ? delivered : sequence;
        }
        next ??= sequence;
        var distance = unchecked((int)(sequence - next.Value)); Refusal = ResyncReason.Conflict;
        CheckOverlap(sequence, payload, next.Value - (uint)historyLength, history.AsSpan(0, historyLength));
        foreach (var piece in pending) CheckOverlap(sequence, payload, piece.Key, piece.Value);
        if (distance > 0)
        {
            // A retransmission of a held segment adds nothing, and a longer one only its additional bytes: neither
            // may overflow buffers that have room for it (#134).
            var held = pending.TryGetValue(sequence, out var old) ? old.Length : 0;
            if (held >= payload.Length) { Counters.Duplicates++; return; }
            Refusal = ResyncReason.Overflow;
            if (distance > PendingLimit || held == 0 && pending.Count >= PendingSegments || pendingBytes - held + payload.Length > PendingLimit) throw new InvalidDataException("TCP gap exceeds buffer limit.");
            pending[sequence] = payload.ToArray(); pendingBytes += payload.Length - held; if (GapSince is null) { GapSince = DateTimeOffset.UtcNow; Counters.Gaps++; } return;
        }
        var first = Take(sequence, payload); if (first < 0) Counters.Duplicates++;
        // In the dictionary's order, as before: the held segments the stream has reached.
        while (pending.Count > 0)
        {
            ready.Clear();
            foreach (var key in pending.Keys) if (unchecked((int)(key - next!.Value)) <= 0) ready.Add(key);
            if (ready.Count == 0) break;
            foreach (var key in ready) { var bytes = pending[key]; pending.Remove(key); pendingBytes -= bytes.Length; var start = Take(key, bytes); if (start >= 0) released.Add((bytes, start)); }
        }
        ready.Clear(); Refusal = ResyncReason.Unreadable;
        if (pending.Count == 0) GapSince = null;
        try
        {
            if (first >= 0) deliver(payload[first..], state);
            foreach (var (bytes, start) in released) deliver(bytes.AsSpan(start), state);
        }
        finally { released.Clear(); }
    }
    // Moves past the new part of a segment and keeps it in the history: where that part starts in
    // data, or -1 when the segment has nothing new.
    private int Take(uint seq, ReadOnlySpan<byte> data)
    {
        var skip = unchecked((int)(next!.Value - seq));
        if (skip >= data.Length) return -1;
        var start = Math.Max(0, skip); var bytes = data[start..];
        next += (uint)bytes.Length; Retain(bytes); return start;
    }
    private void Retain(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= HistoryBytes) { bytes[^HistoryBytes..].CopyTo(history); historyLength = HistoryBytes; return; }
        if (historyLength + bytes.Length > history.Length)
        {
            var keep = HistoryBytes - bytes.Length;
            history.AsSpan(historyLength - keep, keep).CopyTo(history); historyLength = keep;
        }
        bytes.CopyTo(history.AsSpan(historyLength)); historyLength += bytes.Length;
    }
    private static void CheckOverlap(uint sequence, ReadOnlySpan<byte> data, uint otherSequence, ReadOnlySpan<byte> other)
    {
        var offset = (long)unchecked((int)(sequence - otherSequence));
        var start = Math.Max(0, offset); var end = Math.Min(other.Length, offset + data.Length);
        if (end > start && !data.Slice((int)(start - offset), (int)(end - start)).SequenceEqual(other.Slice((int)start, (int)(end - start))))
            throw new InvalidDataException("Conflicting TCP overlap.");
    }
}

/// <summary>One Odyle observation decoded from the game stream.</summary>
/// <param name="Total">Base plus bonus energy as the game displays it.</param>
/// <param name="ParserVersion">Adapter name the backend must approve before storing the value.</param>
/// <param name="Source">Whether the value came from a full snapshot or an incremental update.</param>
public sealed record PacketCandidate(int Total, string ParserVersion, CandidateSource Source = CandidateSource.Snapshot)
{
    /// <summary>Base component; null when only the total is known (a reading handed over by a restart).</summary>
    public int? Base { get; init; }
    /// <summary>Bonus component; null when only the total is known.</summary>
    public int? Bonus { get; init; }
}
public enum CandidateSource { Snapshot, Update }

/// <summary>
/// One record of the stat snapshot (0B61) and stat update (0C61): a tag byte, the stat's
/// resource id as a little-endian u32, the base value as a varint when the tag has bit 4 and
/// the bonus value when it has bit 8. A value the tag leaves out is zero: 0C carries base and
/// bonus, 08 the bonus only, 04 the base only and 00 neither.
/// </summary>
public readonly record struct StatRecord(byte Tag, uint Resource, long Base, long Bonus)
{
    public long Total => Base + Bonus;
    public static bool IsTag(byte tag) => (tag & ~0x0c) == 0;
    /// <summary>Reads the record at offset and moves past it; false, offset unchanged, for an unknown tag or a short or oversized value. Never throws.</summary>
    public static bool TryRead(ReadOnlySpan<byte> data, ref int offset, out StatRecord record)
    {
        record = default; var p = offset;
        if (p < 0 || data.Length - p < 5 || !IsTag(data[p])) return false;
        var tag = data[p]; var resource = BinaryPrimitives.ReadUInt32LittleEndian(data[(p + 1)..]); p += 5;
        ulong value = 0, bonus = 0;
        if ((tag & 4) != 0 && !OdyleDecoder.TryVarint(data, ref p, out value)) return false;
        if ((tag & 8) != 0 && !OdyleDecoder.TryVarint(data, ref p, out bonus)) return false;
        record = new(tag, resource, (long)value, (long)bonus); offset = p; return true;
    }
}

// Diagnostic fields only; the reading itself is the candidate. Resource is the stat's id:
// 60000001 is Odyle, anything else another counter that is never read.
public sealed record OdyleUpdateObservation(uint Resource, byte Tag, long Base, long Bonus, int TrailerBytes, byte Direction);
// The Odyle records of one stat snapshot: Records is the record count when the whole layout
// was walked, null when only the Odyle record's id was searched for.
public sealed record OdyleSnapshotField(int Offset, byte Tag, long Base, long Bonus);
public sealed record OdyleSnapshotObservation(int PayloadBytes, int? Records, OdyleSnapshotField[] Fields, bool Read);
public sealed record OdyleFrameLayout(ushort Opcode, byte Header0, byte Header1, byte Header2, int PayloadBytes);

/// <summary>
/// The production decoder of the Global AION2 stream: length-prefixed frames, optional transport
/// flag, LZ4 blocks, own identity (3336), stat snapshot (0B61), stat update (0C61) and the account's timed benefits (3BE3).
/// </summary>
public sealed class OdyleDecoder
{
    /// <summary>Adapter name sent with every reading. The backend registry lists the names it stores.</summary>
    public const string Version = "global-reference-v2";
    /// <summary>Stat resource id of Odyle, bytes 01 87 93 03 on the wire. GameKeys.Kinds lists the resources of the entry counts.</summary>
    public const uint OdyleResource = 60000001;
    private const int FrameLimit = 1048576, BundleLimit = 8 * 1048576, ValueLimit = 1000000;
    // Until a second heartbeat confirms a boundary found by scanning, a frame may claim at most
    // 64 KB; a full stat snapshot holds at least FullSnapshotRecords records (73 on Global).
    private const int ProbationFrameLimit = 65536, FullSnapshotRecords = 32;
    // Undecoded stream bytes live in buffer[start..end). Consuming a frame only moves
    // start; the data is compacted or grown when the tail runs out of room, instead
    // of shifting the whole remainder on every frame.
    private byte[] buffer = new byte[16384];
    private int start, end;
    private ulong? ownCharacter;
    private readonly bool startsAligned;
    private bool synchronized, probation;
    /// <param name="startsAligned">False for a connection joined midstream; framing then waits for a heartbeat.</param>
    public OdyleDecoder(bool startsAligned = true) { this.startsAligned = startsAligned; synchronized = startsAligned; }
    /// <summary>True once a frame boundary is known. A midstream start or a resync waits for a protocol heartbeat.</summary>
    public bool Synchronized => synchronized;
    /// <summary>Counts the frames read, for the report.</summary>
    public StreamCounters Counters { get; init; } = new();
    public event Action<PacketCandidate>? Candidate;
    /// <summary>The game's id of the character switched to: an own-character message with another id than before on this connection, also one whose name, server or class cannot be read (no IdentityObserved follows then).</summary>
    public event Action<ulong>? CharacterChanged;
    public event Action<GameIdentity>? IdentityObserved;
    /// <summary>A full stat snapshot (at least 32 records) whose layout was read whole has no Odyle record: the character has no Odyle yet.</summary>
    public event Action? SnapshotWithoutOdyle;
    public event Action<ushort, int>? FrameObserved;
    public event Action<OdyleUpdateObservation>? UpdateObserved;
    public event Action<OdyleFrameLayout>? LayoutObserved;
    public event Action<OdyleSnapshotObservation>? SnapshotObserved;
    /// <summary>The own character's key counts (GameKeys) of a stat snapshot that holds at least one, or of a stat update of one.</summary>
    public event Action<KeysObservation>? KeysObserved;
    /// <summary>The game account's timed benefits (GameMembership) at a login, with the membership's end when they hold one.</summary>
    public event Action<MembershipObservation>? MembershipObserved;
    /// <summary>The own character's map and position at a world load or arrival, or where one of its own effects landed (GameLocation).</summary>
    public event Action<GameLocation>? LocationObserved;
    /// <summary>The own character's party or force formed, changed or ended (GameGroups): only the ids the game gives them.</summary>
    public event Action<GameGroupEvent>? GroupObserved;
    /// <summary>The other members' names of the own party's or force's roster (GameGroups.Teammates), never anything else of them; raised after GroupObserved, never empty.</summary>
    public event Action<IReadOnlyList<string>>? TeammatesObserved;
    /// <summary>Whether PvP frames are read now: the account turned on PvP stats, or the patch-day trace runs. Unset or false, they are skipped unread.</summary>
    public Func<bool>? ReadPvp { get; set; }
    /// <summary>The time a PvP event happened at; the checks set their own.</summary>
    public Func<DateTimeOffset> Clock { get; set; } = () => DateTimeOffset.UtcNow;
    /// <summary>A kill, an assist or a PvP death of the own character (GamePvp), only while ReadPvp says so.</summary>
    public event Action<PvpEvent>? PvpObserved;
    /// <summary>What a PvP frame was read as, for the trace.</summary>
    public event Action<PvpRead>? PvpFrameObserved;
    private readonly PvpTracker pvp = new();
    private bool pvpRead;
    // A roster that came before the own character's id, read once the id is known.
    private byte[]? heldRoster;
    public void Reset() { start = end = 0; ownCharacter = null; heldRoster = null; synchronized = startsAligned; probation = false; pvp.Reset(); }
    /// <summary>Drops the undecoded bytes and waits for the next heartbeat; the own character stays known.</summary>
    public void Resync() { start = end = 0; synchronized = false; probation = false; }
    private void Push(ReadOnlySpan<byte> bytes)
    {
        if (end - start + bytes.Length > FrameLimit) throw new InvalidDataException("Frame buffer limit exceeded.");
        if (end + bytes.Length > buffer.Length)
        {
            if (start > 0) { buffer.AsSpan(start, end - start).CopyTo(buffer); end -= start; start = 0; }
            if (end + bytes.Length > buffer.Length) Array.Resize(ref buffer, Math.Max(buffer.Length * 2, end + bytes.Length));
        }
        bytes.CopyTo(buffer.AsSpan(end)); end += bytes.Length;
    }
    private void Drop(int count) { start += count; if (start >= end) start = end = 0; }
    public void Feed(ReadOnlySpan<byte> bytes)
    {
        Push(bytes);
        if (!synchronized && !Synchronize()) return;
        while (end > start)
        {
            var data = buffer.AsSpan(start, end - start);
            var header = Header(data, out var position, out var length);
            if (header == FrameHeader.Incomplete) return;
            if (header == FrameHeader.Invalid) throw new InvalidDataException("Unsupported game framing.");
            // A boundary found by scanning is on probation until the next heartbeat: a longer claim
            // means the heartbeat bytes were payload, and the scan goes on from the next byte instead
            // of waiting for up to 1 MB of stream.
            if (probation && length > ProbationFrameLimit)
            {
                Drop(1); synchronized = false;
                if (!Synchronize()) return;
                continue;
            }
            if (length == 0) { Drop(1); continue; }
            if (data.Length < length) return;
            // The frame is read in place: dropping only moves start, and nothing writes the buffer
            // until the next Feed. What must outlive the frame (a held roster) is copied.
            var frame = data.Slice(position, length - position);
            Drop(length);
            if (probation && frame is [0, 0x36, ..]) probation = false;
            DecodeFrame(frame, 0);
        }
    }
    private enum FrameHeader { Valid, Incomplete, Invalid }
    // A frame starts with a varint holding the size of the rest of the frame plus four; a
    // zero byte is padding. Valid frames hold at least a two-byte opcode and at most 1 MB.
    private static FrameHeader Header(ReadOnlySpan<byte> data, out int position, out int length)
    {
        position = 0; length = 0;
        if (!TryVarint(data, ref position, out var encoded)) return data.Length < 5 ? FrameHeader.Incomplete : FrameHeader.Invalid;
        if (encoded == 0) return FrameHeader.Valid;
        var total = (long)encoded + position - 4;
        if (total < position + 2 || total > FrameLimit) return FrameHeader.Invalid;
        length = (int)total; return FrameHeader.Valid;
    }
    // A midstream capture or a resync has no frame boundary. A complete protocol heartbeat
    // (06 00 36, or the 11-byte 0E 00 36 form) marks one, but only when the frame after it
    // starts with a valid length too: three matching bytes inside a payload are not enough.
    // The heartbeat is dropped, and the boundary stays on probation until the next one.
    private bool Synchronize()
    {
        var data = buffer.AsSpan(start, end - start);
        for (var i = 0; i + 3 <= data.Length; i++)
        {
            if (data[i + 1] != 0 || data[i + 2] != 0x36 || data[i] is not (6 or 0x0e)) continue;
            var next = i + (data[i] == 6 ? 3 : 11); var padding = 0;
            while (next < data.Length && data[next] == 0 && padding < 8) { next++; padding++; }
            if (padding == 8) continue;
            var header = Header(data[Math.Min(next, data.Length)..], out _, out _);
            if (header == FrameHeader.Invalid) continue;
            if (header == FrameHeader.Incomplete) { Drop(i); return false; }
            Drop(next); synchronized = probation = true; Counters.Frames++; return true;
        }
        if (data.Length > 10) Drop(data.Length - 10);
        return false;
    }
    private static bool Readable(byte first, byte second) => (first, second) is (0xff, 0xff) or (0x33, 0x36) or (0x0b, 0x61) or (0x0c, 0x61) or (0x21, 0x36) or (0x23, 0x36) or (0x2a, 0x38) or (GameMembership.Opcode0, GameMembership.Opcode1);
    private void DecodeFrame(ReadOnlySpan<byte> frame, int depth)
    {
        // Global frames can carry one transport flag (F0 to FE) before the opcode. It is taken for one
        // only before a frame this decoder reads (an LZ4 bundle, the identity, a stat frame); another
        // opcode that starts with such a byte stays whole instead of being read one byte off.
        if (frame.Length >= 3 && frame[0] is >= 0xf0 and <= 0xfe && (Readable(frame[1], frame[2]) || GamePvp.IsOpcode(frame[1], frame[2]) && ReadPvp?.Invoke() == true)) frame = frame[1..];
        if (frame.Length < 2) throw new InvalidDataException("Incomplete opcode.");
        if (frame[0] == 0xff && frame[1] == 0xff)
        {
            if (depth >= 3 || frame.Length < 6) throw new InvalidDataException("Invalid compressed frame.");
            var size = BinaryPrimitives.ReadInt32LittleEndian(frame[2..]);
            // LZ4 restores at most about 255 bytes per compressed byte; a larger claim is not a bundle.
            if (size < 1 || size > (frame.Length - 6) * 256L + 64) throw new InvalidDataException("Invalid LZ4 size.");
            // A bundle above 8 MB is skipped whole; the frames after it are read as usual.
            if (size > BundleLimit) return;
            // The restored bytes live in a pooled array (bundles reach megabytes), returned once the
            // bundle's frames are read; nothing keeps a span of them.
            var rented = ArrayPool<byte>.Shared.Rent(size);
            try
            {
                var restored = rented.AsSpan(0, size);
                if (LZ4Codec.Decode(frame[6..], restored) != size) throw new InvalidDataException("Incomplete LZ4 block.");
                var offset = 0;
                while (offset < restored.Length)
                {
                    var start = offset;
                    if (!TryVarint(restored, ref offset, out var encoded)) throw new InvalidDataException("Incomplete inner frame.");
                    if (encoded == 0) continue;
                    var length = (long)encoded + offset - start - 4;
                    if (length < offset - start + 2 || length > restored.Length - start) throw new InvalidDataException("Invalid inner frame.");
                    DecodeFrame(restored.Slice(offset, (int)length - offset + start), depth + 1); offset = start + (int)length;
                }
            }
            finally { ArrayPool<byte>.Shared.Return(rented); }
            return;
        }
        Counters.Frames++;
        FrameObserved?.Invoke(BinaryPrimitives.ReadUInt16BigEndian(frame), frame.Length - 2);
        // PvP stats turned off: the players seen and hit are forgotten with the next frame of any kind.
        if (pvpRead && ReadPvp?.Invoke() != true) { pvpRead = false; pvp.Forget(); }
        if (frame[0] == 0x33 && frame[1] == 0x36)
        {
            // The own-character identity arrives after its stat snapshot and again after every
            // world load. A 3336 without a readable id or with a short tail changes nothing, and
            // the same id again is a repeat. Another id is a switch even when the rest cannot be
            // read (a class or server this build does not know): the new character then stays
            // unnamed instead of its Odyle going to the previous one.
            var identity = GameIdentity.Read(frame[2..]); var offset = 2;
            if (!TryVarint(frame, ref offset, out var id) || id == 0 || identity is null && frame.Length - offset < 5) return;
            var switched = ownCharacter is { } previous && previous != id;
            ownCharacter = id; pvp.Own(id, identity?.CharacterName ?? "", identity?.ServerId ?? 0);
            if (switched) CharacterChanged?.Invoke(id);
            // A roster held for this id comes before the name, so the name finds it.
            if (heldRoster is { } held) { heldRoster = null; if (GameGroups.Read(held, id) is { } group) { GroupObserved?.Invoke(group); Teammates(held, group); } }
            if (identity is not null) IdentityObserved?.Invoke(identity);
            return;
        }
        // The own party's and force's rosters and ends (GameGroups), with the other members' names;
        // every other party or force message is never read.
        if (frame[1] is 0x92 or 0x96)
        {
            if (ownCharacter is null && GameGroups.IsRoster(frame)) heldRoster = frame.ToArray();
            else if (GameGroups.Read(frame, ownCharacter) is { } group) { GroupObserved?.Invoke(group); Teammates(frame, group); }
            return;
        }
        // World loads and arrivals (21 36, 23 36), and effects naming the own entity (2A 38) for its
        // position; another entity's effect, and every other effect or combat frame, is never read.
        if (frame[0] is 0x21 or 0x23 && frame[1] == 0x36 || frame[0] == 0x2a && frame[1] == 0x38)
        {
            if (frame[0] == 0x21) pvp.Loaded();
            if (GameLocation.Read(frame, ownCharacter) is { } location) LocationObserved?.Invoke(location);
            return;
        }
        // PvP stats (GamePvp), only for an account that turned them on: other players' names, kill
        // credits and the own character's hits. Off, these frames are skipped unread.
        if (GamePvp.IsOpcode(frame[0], frame[1]))
        {
            if (ReadPvp?.Invoke() == true) { pvpRead = true; ReadPvpFrame(frame); }
            return;
        }
        // The game account's timed benefits (GameMembership), the membership's end among them.
        if (frame[0] == GameMembership.Opcode0 && frame[1] == GameMembership.Opcode1)
        {
            if (MembershipObserved is { } observed && GameMembership.Read(frame[2..], Clock()) is { } membership) observed(membership);
            return;
        }
        if (frame[1] != 0x61) return; // Sprint/dash fields never enter this adapter.
        var payload = frame[2..];
        if (frame[0] is 0x0b or 0x0c && payload.Length >= 3)
            LayoutObserved?.Invoke(new(BinaryPrimitives.ReadUInt16BigEndian(frame), payload[0], payload[1], payload[2], payload.Length));
        if (frame[0] == 0x0b) ReadSnapshot(payload);
        else if (frame[0] == 0x0c) ReadUpdate(payload);
    }
    private void ReadPvpFrame(ReadOnlySpan<byte> frame)
    {
        var payload = frame[2..];
        switch (frame[0], frame[1])
        {
            case (0x45, 0x36):
                var named = GamePvp.Player(payload, out var entity, out var name, out var server);
                if (named) pvp.Player(entity, name, server);
                PvpFrameObserved?.Invoke(named ? PvpRead.Player : PvpRead.PlayerUnread);
                break;
            case (0x04, 0x8d):
                if (!GamePvp.Kill(payload, out var victim, out var killer, out var killerName, out var killerServer)) { PvpFrameObserved?.Invoke(PvpRead.CreditUnread); break; }
                var e = pvp.Kill(victim, killer, killerName, killerServer, Clock());
                PvpFrameObserved?.Invoke(e?.Kind switch { PvpKind.Kill => PvpRead.Kill, PvpKind.Assist => PvpRead.Assist, PvpKind.Death => PvpRead.Death, _ => PvpRead.Credit });
                if (e is not null) PvpObserved?.Invoke(e);
                break;
            default:
                if (GamePvp.Hit(frame, out var actor, out var target) && pvp.Hit(actor, target, Clock())) PvpFrameObserved?.Invoke(PvpRead.OwnHit);
                break;
        }
    }
    // The own character's stats: a varint record count, then the records. Odyle is the record
    // of resource 60000001 and the entry counts those of GameKeys.Kinds; another
    // resource is never read, whatever its shape.
    private void ReadSnapshot(ReadOnlySpan<byte> payload)
    {
        var fields = new List<OdyleSnapshotField>(); var p = 0; int? records = null;
        if (TryVarint(payload, ref p, out var count) && count <= (ulong)payload.Length)
        {
            var walked = 0UL;
            while (walked < count)
            {
                var at = p;
                if (!StatRecord.TryRead(payload, ref p, out var record)) break;
                walked++;
                if (record.Resource == OdyleResource) fields.Add(new(at, record.Tag, record.Base, record.Bonus));
            }
            if (walked == count && p == payload.Length) records = (int)count; else fields.Clear();
        }
        // A layout that is not walked whole (an unknown tag) is searched for the Odyle id after a valid tag.
        if (records is null)
            for (var i = 0; i + 5 <= payload.Length; i++)
            {
                var at = i;
                if (BinaryPrimitives.ReadUInt32LittleEndian(payload[(i + 1)..]) == OdyleResource && StatRecord.TryRead(payload, ref at, out var record))
                    fields.Add(new(i, record.Tag, record.Base, record.Bonus));
            }
        var read = fields.Count > 0 && fields.All(f => f.Base == fields[0].Base && f.Bonus == fields[0].Bonus) && fields[0].Base + fields[0].Bonus <= ValueLimit;
        SnapshotObserved?.Invoke(new(payload.Length, records, fields.ToArray(), read));
        if (read) Candidate?.Invoke(new((int)(fields[0].Base + fields[0].Bonus), Version) { Base = (int)fields[0].Base, Bonus = (int)fields[0].Bonus });
        // Only a full snapshot understood whole shows that the record is missing, not just unfound;
        // a short one may be a partial refresh.
        else if (records >= FullSnapshotRecords && fields.Count == 0) SnapshotWithoutOdyle?.Invoke();
        // The entry counts only from a snapshot walked whole with the live record format (GameKeys.Walk): some
        // ids (1, 4, 8 and 101) are too short to be searched for in a layout that is not understood.
        if (KeysObserved is not null && GameKeys.Walk(payload) is { } all)
        {
            var counts = GameKeys.ReadAll(all);
            if (counts.Any) KeysObserved.Invoke(new(counts, CandidateSource.Snapshot));
        }
    }
    // A stat update: direction byte, one record, trailer. An increase (direction 1) ends with a
    // flag byte and a 32-bit delta, a decrease or a regeneration tick (direction 0) with one byte;
    // other trailers are unknown layouts. Its record carries the new base and bonus, so it needs
    // no snapshot first: the regeneration tick repeats both, a spend drains base before bonus.
    private void ReadUpdate(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 6 || payload[0] > 1) return;
        var p = 1;
        if (!StatRecord.TryRead(payload, ref p, out var record)) return;
        var trailer = payload.Length - p;
        UpdateObserved?.Invoke(new(record.Resource, record.Tag, record.Base, record.Bonus, trailer, payload[0]));
        if (trailer != (payload[0] == 1 ? 5 : 1)) return;
        // An entry count's update: the same record and trailer as Odyle's, with the count's new base and bonus.
        if (GameKeys.IndexOf(record.Resource) is >= 0 and var kind)
        {
            if (record.Total > GameKeys.Limit) return;
            KeysObserved?.Invoke(new(EntryCounts.None.With(kind, new((int)record.Base, (int)record.Bonus)), CandidateSource.Update));
            return;
        }
        if (record.Resource != OdyleResource || record.Total > ValueLimit) return;
        Candidate?.Invoke(new((int)record.Total, Version, CandidateSource.Update) { Base = (int)record.Base, Bonus = (int)record.Bonus });
    }
    // A roster's other members' names, read only while someone listens for them; group is what
    // GameGroups.Read just answered for the same frame.
    private void Teammates(ReadOnlySpan<byte> frame, GameGroupEvent group)
    {
        if (TeammatesObserved is { } observed && GameGroups.TeammatesOf(frame, group) is { Count: > 0 } names) observed(names);
    }
    /// <summary>Reads a varint of at most five bytes. False, offset unchanged, when the data ends first or the varint is longer; never throws.</summary>
    public static bool TryVarint(ReadOnlySpan<byte> data, ref int offset, out ulong value)
    {
        value = 0; var start = offset;
        for (var shift = 0; shift < 35; shift += 7)
        {
            if (offset < 0 || offset >= data.Length) { offset = start; return false; }
            var b = data[offset++]; value |= (ulong)(b & 127) << shift;
            if ((b & 128) == 0) return true;
        }
        offset = start; value = 0; return false;
    }
}
