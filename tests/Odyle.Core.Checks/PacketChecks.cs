using System.Buffers.Binary;
using System.Text;
using K4os.Compression.LZ4;
using Odyle.Core;

static class PacketChecks
{
    // Synthetic protocol fixtures exercise transport and confidence behavior; they are not
    // captures. The stat fixtures rebuild the shapes the owner's decoder log recorded on
    // Global (EU Lumiel, 2026-10-14 and 15): record layout, resource ids and values.
    const uint Odyle = OdyleDecoder.OdyleResource, Counter = 80000001, Shugo = GameKeys.ShugoResource, Invasion = GameKeys.InvasionResource;
    static readonly byte[] Tags = [0x00, 0x04, 0x08, 0x0c];
    public static void Run()
    {
        Tcp();
        Records();
        Snapshots();
        Updates();
        Keys();
        Identities();
        Framing();
        Fuzz();
        Streams();
        LoginStarts();
        LateRetransmissions();
        OldRetransmissions();
        Console.WriteLine("Synthetic TCP, framing, heartbeat sync, LZ4, stat record, identity, candidate, fuzz, connection table, login start and retransmission checks passed.");
    }
    static void Tcp()
    {
        var tcp = new TcpReceiveStream();
        Check(tcp.Feed(100, new byte[] { 1, 2 }).Single().SequenceEqual(new byte[] { 1, 2 }), "initial segment");
        Check(!tcp.Feed(104, new byte[] { 5, 6 }).Any(), tcp.GapSince is not null, "hold gap");
        Check(tcp.Feed(102, new byte[] { 3, 4 }).SelectMany(x => x).SequenceEqual(new byte[] { 3, 4, 5, 6 }), tcp.GapSince is null, "reorder");
        Check(!tcp.Feed(100, new byte[] { 1, 2 }).Any(), "duplicate ignored");
        Reject(() => tcp.Feed(101, new byte[] { 9, 3 }), "conflicting retransmission");
        Reject(() => tcp.Feed(700000, new byte[] { 1 }), "bounded gap");
        tcp = new TcpReceiveStream(); tcp.Feed(uint.MaxValue - 1, new byte[] { 1, 2 });
        Check(tcp.Feed(0, new byte[] { 3 }).Single()[0] == 3, "sequence rollover");
        tcp.Reset(); tcp.Feed(100, new byte[] { 1 }); tcp.Feed(104, new byte[] { 5, 6 });
        Reject(() => tcp.Feed(103, new byte[] { 4, 9 }), "pending overlap");
        // The SYN's sequence number: the first data byte follows it, so a later segment is a gap.
        var started = new TcpReceiveStream(); started.Start(uint.MaxValue);
        Check(!started.Feed(2, new byte[] { 3, 4 }).Any(), started.GapSince is not null, "data after a lost first segment waits");
        Check(started.Feed(0, new byte[] { 1, 2 }).SelectMany(x => x).SequenceEqual(new byte[] { 1, 2, 3, 4 }), started.GapSince is null, "the first segment after the SYN fills the gap, across the sequence rollover");
        // After a reset, segments ending at or before the last delivered byte are old retransmissions.
        started.Reset();
        Check(!started.Feed(0, new byte[] { 1, 2 }).Any(), !started.Feed(2, new byte[] { 3, 4 }).Any(), "old retransmissions after a reset are ignored");
        Check(started.Feed(3, new byte[] { 4, 5, 6 }).SelectMany(x => x).SequenceEqual(new byte[] { 5, 6 }), "a segment reaching past the last delivered byte resumes right after it");
        started.Reset(); started.Reset();
        Check(!started.Feed(5, new byte[] { 6 }).Any(), started.Feed(20, new byte[] { 9 }).Single()[0] == 9, "a second reset keeps the mark, and newer data resumes at once");
        // Pending segments are bounded by bytes: a thousand small held segments are no overflow.
        var small = new TcpReceiveStream(); small.Feed(0, new byte[] { 0 });
        for (uint i = 2; i <= 1000; i++) small.Feed(i, new byte[] { (byte)i });
        Check(small.Feed(1, new byte[] { 1 }).SelectMany(x => x).SequenceEqual(Enumerable.Range(1, 1000).Select(i => (byte)i)), "a thousand held segments are released in order");
        var flood = new TcpReceiveStream(); flood.Feed(0, new byte[] { 0 });
        for (uint i = 2; i <= 2049; i++) flood.Feed(i, new byte[] { 1 });
        Reject(() => flood.Feed(5000, new byte[] { 1 }), "a flood of tiny held segments is bounded");
    }
    // [tag][u32 LE resource id][varint base if tag has 4][varint bonus if tag has 8].
    static void Records()
    {
        // 60000001 is 01 87 93 03 on the wire. The adapter before v2 matched "0c 01" and read the
        // varint 87 93 03 as owner 51591, and 80000001 (01 B4 C4 04) as owner 74292.
        Check(Stat(0x0c, Odyle, 1, 2)[1..5].SequenceEqual(new byte[] { 0x01, 0x87, 0x93, 0x03 }), Stat(0x0c, Counter, 3, 1)[1..5].SequenceEqual(new byte[] { 0x01, 0xb4, 0xc4, 0x04 }), "resource ids on the wire");
        foreach (var (tag, value, bonus) in new (byte, uint, uint)[] { (0x0c, 15, 940), (0x08, 0, 390), (0x04, 120, 0), (0x00, 0, 0) })
        {
            var bytes = Stat(tag, Odyle, value, bonus); var offset = 0;
            Check(StatRecord.TryRead(bytes, ref offset, out var record), record == new StatRecord(tag, Odyle, value, bonus), offset == bytes.Length, $"tag {tag:X2} record");
        }
        var at = 0;
        Check(!StatRecord.TryRead(new byte[] { 0x10, 1, 0x87, 0x93, 3, 5 }, ref at, out _), at == 0, "an unknown tag is not a record");
        Check(!StatRecord.TryRead(new byte[] { 0x0c, 1, 0x87, 0x93, 3, 0x85 }, ref at, out _), at == 0, "a truncated value is not a record");
        Check(!StatRecord.TryRead(new byte[] { 0x04, 1, 0x87, 0x93, 3, 0xff, 0xff, 0xff, 0xff, 0xff, 1 }, ref at, out _), at == 0, "an oversized value is not a record");
        Check(!OdyleDecoder.TryVarint(new byte[] { 0xff, 0xff, 0xff, 0xff, 0xff, 1 }, ref at, out _), at == 0, "an oversized varint answers false instead of throwing");
    }
    static void Snapshots()
    {
        var decoder = new OdyleDecoder(); var seen = new List<PacketCandidate>(); var observed = new List<OdyleSnapshotObservation>(); var missing = 0;
        decoder.Candidate += seen.Add; decoder.SnapshotObserved += observed.Add; decoder.SnapshotWithoutOdyle += () => missing++;
        // The snapshot after a teleport: Odyle 15 + 940 and the second counter 3 + 1 among other stats.
        decoder.Feed(Frame(Snapshot(Filler(0), Stat(0x0c, Odyle, 15, 940), Filler(1), Stat(0x0c, Counter, 3, 1), Filler(2))));
        Check(seen.Single() is { Total: 955, Base: 15, Bonus: 940, Source: CandidateSource.Snapshot, ParserVersion: OdyleDecoder.Version }, observed.Single() is { Records: 5, Read: true, Fields: [{ Tag: 0x0c, Base: 15, Bonus: 940 }] }, missing == 0, "a two-field snapshot reads resource 60000001 only");
        // The login snapshot with no base: tag 08, whatever byte comes before it.
        decoder.Feed(Frame(Snapshot(Stat(0x04, 10000001, 7), Stat(0x08, Odyle, 0, 390))));
        Check(seen.Last() is { Total: 390, Base: 0, Bonus: 390 }, "0 + 390 (bonus only)");
        decoder.Feed(Frame(Snapshot(Filler(3), Stat(0x0c, Odyle, 90, 990))));
        Check(seen.Last() is { Total: 1080, Base: 90, Bonus: 990 }, "90 + 990");
        // No bonus (tag 04) and nothing at all (tag 00) are readings too.
        decoder.Feed(Frame(Snapshot(Stat(0x04, Odyle, 120), Filler(4))));
        Check(seen.Last() is { Total: 120, Base: 120, Bonus: 0 }, "base only (tag 04)");
        decoder.Feed(Frame(Snapshot(Filler(5), Stat(0x00, Odyle))));
        Check(seen.Last() is { Total: 0, Base: 0, Bonus: 0 }, seen.Count == 5, missing == 0, "0 / 0 (tag 00)");
        // A full snapshot understood whole without the record: the character has no Odyle yet. A lone
        // record of the second counter is never taken for it.
        decoder.Feed(Frame(Snapshot([.. Enumerable.Range(6, 36).Select(Filler), Stat(0x0c, Counter, 3, 1)])));
        Check(seen.Count == 5, missing == 1, observed.Last() is { Records: 37, Read: false, Fields.Length: 0 }, "a lone 80000001 snapshot is not Odyle; the full snapshot says Odyle is missing");
        // A short snapshot (a partial refresh, or a count of 0) says nothing about Odyle.
        decoder.Feed(Frame(Snapshot(Filler(6), Stat(0x0c, Counter, 3, 1), Filler(7)))); decoder.Feed(Frame([0x0b, 0x61, 0]));
        Check(seen.Count == 5, missing == 1, observed.Last() is { Records: 0, Read: false }, "a short snapshot without the record is no proof that Odyle is missing");
        // A layout with an unknown tag is not walked; the Odyle record is then found by its id.
        decoder.Feed(Frame(Snapshot(Filler(8), [0x10, 1, 2, 3, 4, 5], Stat(0x0c, Odyle, 105, 1110))));
        Check(seen.Last() is { Total: 1215 }, observed.Last() is { Records: null, Read: true }, "the id search reads an unwalked layout");
        decoder.Feed(Frame(Snapshot([0x10, 1, 2, 3, 4, 5], Stat(0x0c, Counter, 2, 1))));
        Check(seen.Count == 6, missing == 1, "an unwalked layout without the record says nothing about Odyle");
        // A count that does not match the records is not walked either.
        decoder.Feed(Frame([0x0b, 0x61, 9, .. Stat(0x0c, Counter, 3, 1)]));
        Check(seen.Count == 6, missing == 1, observed.Last().Records is null, "a wrong record count is no proof of a missing record");
        // Two disagreeing records, a total above 1,000,000 and the id after a byte that is no tag are not read.
        decoder.Feed(Frame([0x0b, 0x61, 9, .. Stat(0x0c, Odyle, 1, 2), 0x77, .. Stat(0x0c, Odyle, 3, 4)]));
        decoder.Feed(Frame(Snapshot(Stat(0x0c, Odyle, 900000, 200000))));
        decoder.Feed(Frame([0x0b, 0x61, 0x99, 0x01, 0x87, 0x93, 0x03, 5, 5]));
        decoder.Feed(Frame([0x0b, 0x61]));
        Check(seen.Count == 6, missing == 1, "ambiguous, oversized, untagged and empty snapshots are not read");
    }
    static void Updates()
    {
        var decoder = new OdyleDecoder(); var seen = new List<PacketCandidate>(); var updates = new List<OdyleUpdateObservation>();
        decoder.Candidate += seen.Add; decoder.UpdateObserved += updates.Add;
        // No snapshot needed (a reader started after login): the regeneration tick, +15 to base
        // every three hours, repeats base and bonus.
        decoder.Feed(Frame(Update(0, Stat(0x0c, Odyle, 15, 895))));
        Check(seen.Single() is { Total: 910, Base: 15, Bonus: 895, Source: CandidateSource.Update }, updates.Single() is { Resource: Odyle, Tag: 0x0c, Base: 15, Bonus: 895, TrailerBytes: 1, Direction: 0 }, "a regeneration tick is a complete reading");
        // A spend drains base before bonus: 15 + 895 less 40 leaves 0 + 870, a bonus-only record.
        decoder.Feed(Frame(Update(0, Stat(0x08, Odyle, 0, 870))));
        Check(seen.Last() is { Total: 870, Base: 0, Bonus: 870 }, "a spend update");
        // An increase ends with a flag byte and a 32-bit delta.
        decoder.Feed(Frame(Update(1, Stat(0x08, Odyle, 0, 990))));
        decoder.Feed(Frame(Update(1, Stat(0x0c, Odyle, 90, 1000))));
        decoder.Feed(Frame(Update(0, Stat(0x04, Odyle, 105))));
        Check(seen.Select(c => c.Total).SequenceEqual([910, 870, 990, 1090, 105]), "increases and a base-only update");
        // The second counter's updates (logged as 3 + 1, then 2 + 1) are never Odyle, and are logged with their id.
        decoder.Feed(Frame(Update(0, Stat(0x0c, Counter, 3, 1)))); decoder.Feed(Frame(Update(0, Stat(0x0c, Counter, 2, 1))));
        Check(seen.Count == 5, updates.TakeLast(2).All(u => u is { Resource: Counter, Base: > 0 }), "updates of 80000001 are not read");
        // Unknown trailers and directions, totals above 1,000,000 and other stats' records are not readings.
        decoder.Feed(Frame(Update(1, Stat(0x08, Odyle, 0, 20), [0])));
        decoder.Feed(Frame([0x0c, 0x61, 2, .. Stat(0x08, Odyle, 0, 20), 0]));
        decoder.Feed(Frame(Update(0, Stat(0x0c, Odyle, 900000, 200000))));
        decoder.Feed(Frame(Update(0, Stat(0x04, 0x0a0b0c0a, 7))));
        decoder.Feed(Frame([0x0c, 0x61, 0, 0x0c, 1, 0x87]));
        Check(seen.Count == 5, "unknown layouts and other stats are not read");
        decoder.Feed(Frame(Update(0, Stat(0x08, Odyle, 0, 20))));
        Check(seen.Last().Total == 20, "other stats never disturb the Odyle reading");
    }
    // The key counts: the Shugo Festival keys (resource 1, the first record of the live client's stat snapshot,
    // base and bonus as the festival window shows them, "2(+3)/21") and the Dimensional Invasion keys (resource 8,
    // base only so far). The live snapshot walks whole only with its timer records (tag bit 1 and bit 2, 8 bytes
    // each), so the fixtures rebuild that layout from the 2026-12-03 probe: 73 records, resource 3 with both timers,
    // 9 and 13 with one, Odyle, 80000001 and 90000004 beside them.
    static void Keys()
    {
        Check(Shugo == 1, Invasion == 8, GameKeys.IsKey(Shugo) && GameKeys.IsKey(Invasion), "the keys' resource ids");
        Check(GameKeys.IsKey(4) && GameKeys.IsKey(90000002) && GameKeys.IsKey(101) && GameKeys.IsKey(Counter), "the other entries' resource ids");
        Check(!GameKeys.IsKey(Odyle), !GameKeys.IsKey(90000004), !GameKeys.IsKey(102) && !GameKeys.IsKey(103), !GameKeys.IsKey(60000002) && !GameKeys.IsKey(60000006) && !GameKeys.IsKey(70000001), "Odyle, 1.3.0's invasion counter, 1.3.1's candidates and the counters the game's character selection does not show are no entries");
        var decoder = new OdyleDecoder(); var keys = new List<KeysObservation>(); var seen = new List<PacketCandidate>();
        decoder.KeysObserved += keys.Add; decoder.Candidate += seen.Add;
        // The live layout: Odyle is still found by its id (the old walk stops at the first timer), the keys by the new walk.
        byte[] live = Live(Stat(0x0c, Shugo, 2, 3), Stat(0x0c, Odyle, 120, 800));
        decoder.Feed(Frame(live));
        Check(keys.Single() == new KeysObservation(LiveCounts(new KeyCount(2, 3), new KeyCount(4, 0)), CandidateSource.Snapshot), seen.Single() is { Total: 920, Base: 120, Bonus: 800 }, "the live snapshot's keys, and Odyle read the same");
        var walked = GameKeys.Walk(live.AsSpan(2));
        Check(walked?.Count == 73, walked?[0] == new StatRecord(0x0c, 1, 2, 3), walked?.Single(r => r.Resource == 8) == new StatRecord(0x04, 8, 4, 0), "the live snapshot walks whole: 73 records");
        Check(keys[0].Counts.Shugo.ToString() == "2+3", keys[0].Counts.Invasion.ToString() == "4", "a count shows its base and bonus");
        // Every tag of each key's record: 0C base and bonus, 08 bonus only, 04 base only, 00 none left.
        foreach (var (tag, expected) in new (byte, KeyCount)[] { (0x0c, new(3, 4)), (0x08, new(0, 4)), (0x04, new(3, 0)), (0x00, new(0, 0)) })
        {
            decoder.Feed(Frame(Live(Stat(tag, Shugo, 3, 4), Stat(0x0c, Odyle, 1, 1))));
            Check(keys.Last() == new KeysObservation(LiveCounts(expected, new KeyCount(4, 0)), CandidateSource.Snapshot), $"tag {tag:X2} Shugo record");
            decoder.Feed(Frame(Live(Stat(0x0c, Shugo, 2, 3), Stat(tag, Invasion, 3, 4))));
            Check(keys.Last() == new KeysObservation(LiveCounts(new KeyCount(2, 3), expected), CandidateSource.Snapshot), $"tag {tag:X2} invasion record");
        }
        // One key without the other: the snapshot holds what it can read.
        decoder.Feed(Frame(Live(Stat(0x0c, Odyle, 1, 1))));
        Check(keys.Last() == new KeysObservation(LiveCounts(null, new KeyCount(4, 0)), CandidateSource.Snapshot), "invasion keys without the Shugo record");
        decoder.Feed(Frame(Snapshot(Stat(0x0c, Shugo, 2, 3), Stat(0x04, Invasion, 4), Stat(0x04, Invasion, 3))));
        Check(keys.Last() == new KeysObservation(EntryCounts.Of(new KeyCount(2, 3), null), CandidateSource.Snapshot), "Shugo keys beside invasion records that disagree");
        var count = keys.Count;
        // No guessing: without the records, with a layout that does not end exactly, with an unknown tag, with
        // records that disagree, with timer bits on a key's record or above 1,000, the snapshot gives no keys.
        decoder.Feed(Frame(Snapshot(Stat(0x0c, Odyle, 1, 1), Filler(1))));
        decoder.Feed(Frame([.. live, 0]));
        decoder.Feed(Frame(live[..^1]));
        decoder.Feed(Frame(Snapshot(Stat(0x0c, Shugo, 2, 3), [0x10, 1, 2, 3, 4], Stat(0x0c, Odyle, 1, 1))));
        decoder.Feed(Frame(Snapshot(Stat(0x0c, Shugo, 2, 3), Stat(0x0c, Shugo, 1, 3))));
        decoder.Feed(Frame(Snapshot([0x0d, 1, 0, 0, 0, 2, 3, 0, 0, 0, 0, 0, 0, 0, 0], [0x05, 8, 0, 0, 0, 4, 0, 0, 0, 0, 0, 0, 0, 0])));
        decoder.Feed(Frame(Snapshot(Stat(0x0c, Shugo, 600, 401), Stat(0x04, Invasion, 1001))));
        // An id search would find 01 00 00 00 or 08 00 00 00 after a valid tag inside other records: never searched for.
        decoder.Feed(Frame([0x0b, 0x61, 0x49, 0x10, 0x0c, 1, 0, 0, 0, 2, 3, 0x04, 8, 0, 0, 0, 4]));
        Check(keys.Count == count, "no keys from a snapshot that does not walk whole or holds no single readable record");
        // Agreeing duplicates count once; the old shape (no timers) still walks.
        decoder.Feed(Frame(Snapshot(Stat(0x0c, Shugo, 2, 3), Stat(0x0c, Shugo, 2, 3), Filler(1))));
        Check(keys.Count == count + 1, keys.Last() == new KeysObservation(EntryCounts.Of(new KeyCount(2, 3), null), CandidateSource.Snapshot), "agreeing duplicates are read once");
        // Updates: direction 1 (a key gained) with its 5-byte trailer, direction 0 (a key spent) with 1 byte, as
        // Odyle's. On 2026-12-03 a Shugo key spent at the festival took the base from 3 to 2 (the bonus untouched),
        // and an invasion key spent took resource 8 from 4 to 3.
        decoder.Feed(Frame(Update(0, Stat(0x0c, Shugo, 2, 3))));
        Check(keys.Last() == new KeysObservation(EntryCounts.Of(new KeyCount(2, 3), null), CandidateSource.Update), "a Shugo key spent");
        decoder.Feed(Frame(Update(0, Stat(0x04, Invasion, 3))));
        Check(keys.Last() == new KeysObservation(EntryCounts.Of(null, new KeyCount(3, 0)), CandidateSource.Update), "an invasion key spent");
        decoder.Feed(Frame(Update(1, Stat(0x04, Invasion, 4))));
        Check(keys.Last() == new KeysObservation(EntryCounts.Of(null, new KeyCount(4, 0)), CandidateSource.Update), "an invasion key gained");
        decoder.Feed(Frame(Update(1, Stat(0x0c, Shugo, 3, 3))));
        decoder.Feed(Frame(Update(1, Stat(0x08, Shugo, 0, 4))));
        decoder.Feed(Frame(Update(0, Stat(0x04, Shugo, 3))));
        decoder.Feed(Frame(Update(0, Stat(0x00, Shugo))));
        Check(keys.TakeLast(4).Select(k => k.Counts.Shugo).SequenceEqual([new KeyCount(3, 3), new KeyCount(0, 4), new KeyCount(3, 0), new KeyCount(0, 0)]), keys.TakeLast(4).All(k => k.Counts.Invasion is null && k.Source == CandidateSource.Update), "Shugo keys gained and spent, in every shape");
        // The other four, each by its own update: a Nightmare and a Ludra spent, a Daily Dungeon and an Ascension Trial ticket gained.
        foreach (var (kind, direction, stat, expected) in new (string, byte, byte[], KeyCount)[]
            { ("nightmare", 0, Stat(0x0c, 4, 7, 19), new(7, 19)), ("ludra", 0, Stat(0x08, 90000002, 0, 1), new(0, 1)), ("daily", 1, Stat(0x0c, 101, 14, 16), new(14, 16)), ("ascension", 1, Stat(0x0c, Counter, 3, 26), new(3, 26)) })
        {
            decoder.Feed(Frame(Update(direction, stat)));
            Check(keys.Last().Source == CandidateSource.Update, keys.Last().Counts.ToString() == kind + " " + expected, "an update of " + kind + ": " + keys.Last().Counts);
        }
        count = keys.Count; var odyle = seen.Count;
        // 1.3.0's invasion counter, 1.3.1's candidates, a counter the game does not list, wrong trailers, unknown
        // directions and totals above 1,000 are no entry count, and never Odyle.
        decoder.Feed(Frame(Update(0, Stat(0x04, 60000006, 20))));
        decoder.Feed(Frame(Update(0, Stat(0x04, 90000004, 6))));
        decoder.Feed(Frame(Update(0, Stat(0x04, 102, 6))));
        decoder.Feed(Frame(Update(1, Stat(0x0c, Shugo, 3, 3), [0])));
        decoder.Feed(Frame(Update(0, Stat(0x04, Invasion, 3), [0, 0])));
        decoder.Feed(Frame([0x0c, 0x61, 2, .. Stat(0x0c, Shugo, 3, 3), 0]));
        decoder.Feed(Frame(Update(0, Stat(0x04, Shugo, 1001))));
        decoder.Feed(Frame(Update(0, Stat(0x04, Invasion, 1001))));
        Check(keys.Count == count, seen.Count == odyle, "other counters, wrong trailers, directions and oversized key updates are not read");
        // Odyle's updates are read as before, and raise no key count.
        decoder.Feed(Frame(Update(0, Stat(0x0c, Odyle, 15, 895))));
        Check(keys.Count == count, seen.Last() is { Total: 910, Source: CandidateSource.Update }, "Odyle updates are read as before");
    }
    // The live client's stat snapshot as the 2026-12-03 probe walked it (73 records): the given records first,
    // then timer records (tag 03 with two 8-byte values, tag 01 with one), plain counters (the invasion keys, 8,
    // at 4 unless given) and the 6/8/9xxxxxxx ones.
    // The counts of a Live snapshot besides the two keys.
    static EntryCounts LiveCounts(KeyCount? shugo, KeyCount? invasion) => EntryCounts.Of(shugo, invasion, nightmare: new(14, 3), ludra: new(4, 0), daily: new(10, 23), ascension: new(3, 3));
    static byte[] Live(params byte[][] first)
    {
        static byte[] Timers(byte tag, uint resource, params ulong[] values)
        {
            var bytes = new List<byte>(Stat((byte)(tag & 0x0c), resource)) { [0] = tag };
            foreach (var value in values) { var v = new byte[8]; BinaryPrimitives.WriteUInt64LittleEndian(v, value); bytes.AddRange(v); }
            return [.. bytes];
        }
        var records = new List<byte[]>(first)
        {
            Timers(0x03, 3, 22569000, 22196000), Stat(0x0c, 4, 14, 3), Stat(0x00, 6), Stat(0x04, 7, 32), Timers(0x01, 9, 25200000),
            Stat(0x04, 10, 14), Stat(0x04, 11, 2), Stat(0x04, 12, 14), Timers(0x01, 13, 10800000), Stat(0x04, 14, 14), Stat(0x04, 15, 14),
            Stat(0x0c, 101, 10, 23), Stat(0x04, 102, 7), Stat(0x04, 103, 7),
        };
        if (!first.Any(r => BinaryPrimitives.ReadUInt32LittleEndian(r.AsSpan(1)) == Invasion)) records.Add(Stat(0x04, Invasion, 4));
        records.AddRange(Enumerable.Range(201, 6).Select(id => Timers(0x01, (uint)id, 25200000)));
        records.AddRange(Enumerable.Range(1, 12).Select(n => n == 9 ? Timers(0x01, 10000000 + (uint)n, 130000) : Stat(0x00, 10000000 + (uint)n)));
        records.AddRange(new uint[] { 60000002, 60000003, 60000004, 60000005, 60000006, 60000007, 60000008, 60000009, 60000010 }.Select(id => Stat(0x04, id, 14)));
        records.AddRange(new uint[] { 60000101, 60000201, 60001101, 60001201, 60002101, 60002201, 60003101, 60003201, 60004101, 60004201, 60005301, 60006301, 60007101, 60007201, 60009101 }.Select(id => Stat(0x04, id, 7)));
        records.AddRange([Stat(0x04, 70000001, 3), Stat(0x0c, Counter, 3, 3), .. new uint[] { 90000001, 90000002, 90000003, 90000004, 90000005, 90000006 }.Select(id => Stat(0x04, id, 4))]);
        while (records.Count < 73) records.Add(Stat(0x04, 60009201 + (uint)records.Count, 7));
        return Snapshot([.. records.Take(73)]);
    }
    static void Identities()
    {
        var decoder = new OdyleDecoder(); var changes = new List<ulong>(); var named = new List<GameIdentity>(); var seen = new List<PacketCandidate>();
        decoder.CharacterChanged += changes.Add; decoder.IdentityObserved += named.Add; decoder.Candidate += seen.Add;
        decoder.Feed(Frame(Snapshot(Stat(0x08, Odyle, 0, 390))));
        decoder.Feed(Frame(Identity(42, "TestHero"))); decoder.Feed(Frame(Identity(42, "TestHero")));
        Check(changes.Count == 0, named.Count == 2, named[0] is { Id: 42, CharacterName: "TestHero", Server: "Lumiel", Class: 25 }, "the first and a repeated own identity are no switch");
        // A short 3336, one without a readable id and an unreadable one of the same character are no
        // identity: they neither switch nor stop the reading.
        decoder.Feed(Frame([0x33, 0x36])); decoder.Feed(Frame([0x33, 0x36, 43, 0, 0, 0, 0])); decoder.Feed(Frame([0x33, 0x36, 0, 0, 0, 0, 0, 1, 1, 65]));
        decoder.Feed(Frame([0x33, 0x36, 0xff, 0xff, 0xff, 0xff, 0xff, 1, 0, 0, 0, 0])); decoder.Feed(Frame(Identity(42, "$tutorial"))); decoder.Feed(Frame(Identity(42, "TestHero", job: 99)));
        decoder.Feed(Frame(Update(0, Stat(0x08, Odyle, 0, 380))));
        Check(changes.Count == 0, named.Count == 2, seen.Last().Total == 380, "short, id-less and unreadable 3336 frames of the same character change nothing");
        decoder.Feed(Frame(Identity(43, "Switched")));
        Check(changes.SequenceEqual([43UL]), named.Last().CharacterName == "Switched", "a valid identity with another id is a switch");
        decoder.Feed(Frame(Identity(43, "Switched"))); Check(changes.Count == 1, "its repeat is not another switch");
        // A character whose message this build cannot read (an unknown class, a mask without the
        // name, an unknown server) is still a switch, without a name: its Odyle never goes to the previous one.
        decoder.Feed(Frame(Identity(45, "Other", job: 99)));
        Check(changes.SequenceEqual([43UL, 45UL]), named.Count == 4, "an unreadable identity with another id is a switch that names nobody");
        decoder.Feed(Frame(Identity(45, "Other", server: 999))); decoder.Feed(Frame(Identity(45, "$tutorial")));
        Check(changes.Count == 2, named.Count == 4, "its repeats are no further switch");
        decoder.Feed(Frame(Identity(44, "Brawler", job: 46)));
        Check(named.Last() is { CharacterName: "Brawler", Class: 46 }, changes.Last() == 44, "a Brawler is named");
        // A resync keeps the character the decoder knew.
        decoder.Resync(); decoder.Feed([0x06, 0x00, 0x36, .. Frame(Identity(44, "Brawler", job: 46))]);
        Check(decoder.Synchronized, changes.Count == 3, "the same character after a resync is no switch");
    }
    static void Framing()
    {
        var decoder = new OdyleDecoder(); var seen = new List<PacketCandidate>(); decoder.Candidate += seen.Add;
        var snapshot = Frame(Snapshot(Stat(0x0c, Odyle, 100, 50)));
        decoder.Feed(snapshot.AsSpan(0, 3)); Check(seen.Count == 0, "fragment incomplete");
        decoder.Feed(snapshot.AsSpan(3)); Check(seen.Single().Total == 150, "fragments join");
        decoder.Feed(Frame(Bundle(snapshot))); Check(seen.Count == 2, seen.Last().Total == 150, "LZ4 frame");
        // A bundle restoring more than 8 MB is skipped whole; the frames after it are read.
        var big = new byte[6 + 40000]; big[0] = big[1] = 0xff; BinaryPrimitives.WriteInt32LittleEndian(big.AsSpan(2), 9 * 1048576);
        decoder.Feed([.. Frame(big), .. snapshot]); Check(seen.Count == 3, "an oversized bundle is skipped, not fatal");
        Reject(() => new OdyleDecoder().Feed(new byte[] { 255, 255, 255, 255, 255, 1 }), "oversized framing");
        Reject(() => new OdyleDecoder().Feed(Frame(new byte[] { 255, 255, 255, 255, 127, 0 })), "a size no LZ4 block can restore");
        // Midstream: a heartbeat is trusted once the frame after it starts with a valid length.
        var midstream = new OdyleDecoder(startsAligned: false); var midSeen = new List<PacketCandidate>(); midstream.Candidate += midSeen.Add;
        midstream.Feed(snapshot); Check(midSeen.Count == 0, !midstream.Synchronized, "no reading before a frame boundary");
        midstream.Feed(new byte[] { 0x06, 0x00 }); midstream.Feed(new byte[] { 0x36 });
        Check(!midstream.Synchronized, "a heartbeat waits for the next frame's length");
        midstream.Feed(Frame([0xf4, .. Snapshot(Stat(0x08, Odyle, 0, 390))]));
        Check(midSeen.Single() is { Base: 0, Bonus: 390, Total: 390 }, midstream.Synchronized, "flagged 0 plus 390 after a heartbeat");
        // A byte from F0 to FE is a transport flag only before a frame the decoder reads; another opcode starting with one stays whole.
        var opcodes = new List<int>(); var flagged = new OdyleDecoder(); flagged.FrameObserved += (opcode, _) => opcodes.Add(opcode);
        flagged.Feed(Frame([0xf4, 0x12, 0x34, 0x56])); flagged.Feed(Frame([0xf2, 0x33])); flagged.Feed(Frame([0xf4, .. Snapshot(Stat(0x08, Odyle, 0, 5))]));
        Check(opcodes.SequenceEqual(new[] { 0xf412, 0xf233, 0x0b61 }), "a flag byte is stripped only before a readable frame: " + string.Join(",", opcodes.Select(o => o.ToString("X4"))));
        // One owner per game connection: the first interface to deliver it, until it goes quiet or stops.
        var owners = new FlowOwners(TimeSpan.FromSeconds(10)); var flowA = new TcpFlow("10.0.0.2", 50000, "1.2.3.4", 13328); var at = DateTimeOffset.UnixEpoch;
        Check(owners.Claim(flowA, "eth", at), !owners.Claim(flowA, "vswitch", at.AddSeconds(1)), owners.Claim(flowA, "eth", at.AddSeconds(5)), "the first interface keeps the connection");
        Check(owners.Claim(flowA, "vswitch", at.AddSeconds(16)), owners.OwnerOf(flowA) == "vswitch", !owners.Claim(flowA, "eth", at.AddSeconds(17)), "a quiet owner hands it over");
        owners.Release("vswitch"); Check(owners.OwnerOf(flowA) is null, owners.Claim(flowA, "eth", at.AddSeconds(18)), "a stopped interface gives it up");
        owners.Keep(Array.Empty<TcpFlow>()); Check(owners.OwnerOf(flowA) is null, "connections the game closed are forgotten");
        var falseMatch = new OdyleDecoder(startsAligned: false); var falseSeen = new List<PacketCandidate>(); falseMatch.Candidate += falseSeen.Add;
        falseMatch.Feed(new byte[] { 0x06, 0x00, 0x36, 0xff, 0xff, 0xff, 0xff, 0xff, 0x01 });
        Check(!falseMatch.Synchronized, "heartbeat bytes before an impossible length are not trusted");
        falseMatch.Feed([0x0e, 0x00, 0x36, 1, 2, 3, 4, 5, 6, 7, 8, 0, 0, .. Frame(Snapshot(Stat(0x08, Odyle, 0, 70)))]);
        Check(falseMatch.Synchronized, falseSeen.Single().Total == 70, "the long heartbeat and zero padding synchronise");
        // Heartbeat bytes inside a payload before a length near 1 MB: the scan goes on at once
        // instead of waiting for a megabyte of stream.
        var swallow = new OdyleDecoder(startsAligned: false); var swallowSeen = new List<PacketCandidate>(); swallow.Candidate += swallowSeen.Add;
        swallow.Feed([0x06, 0x00, 0x36, 0xff, 0xff, 0x3f, 1, 2, 3, 0x06, 0x00, 0x36, .. Frame(Snapshot(Stat(0x08, Odyle, 0, 80)))]);
        Check(swallow.Synchronized, swallowSeen.Single().Total == 80, "a scanned boundary before a frame above 64 KB is not trusted");
        // Once the next heartbeat confirms the boundary, large frames are read as usual.
        var large = new byte[70000]; large[0] = 0x7a; large[1] = 0x01;
        swallow.Feed([0x06, 0x00, 0x36, .. Frame(large), .. Frame(Snapshot(Stat(0x08, Odyle, 0, 85)))]);
        Check(swallowSeen.Last().Total == 85, swallowSeen.Count == 2, "a confirmed boundary reads frames above 64 KB");
    }
    // Random input never makes the stat, identity or framing code throw anything but the
    // framing error a connection resyncs on; random layouts read exactly their Odyle record.
    static void Fuzz()
    {
        var random = new Random(20261015);
        for (var round = 0; round < 400; round++)
        {
            var records = new List<byte[]>(); int? expected = null; var count = random.Next(0, 80); var odyleAt = random.Next(-1, count);
            for (var i = 0; i < count; i++)
            {
                var tag = Tags[random.Next(4)];
                if (i == odyleAt) { var value = (uint)random.Next(0, 2000); var bonus = (uint)random.Next(0, 5000); records.Add(Stat(tag, Odyle, value, bonus)); expected = (int)(((tag & 4) != 0 ? value : 0) + ((tag & 8) != 0 ? bonus : 0)); }
                else { var resource = (uint)random.Next(); records.Add(Stat(tag, resource == Odyle ? Counter : resource, (uint)random.Next(), (uint)random.Next())); }
            }
            var decoder = new OdyleDecoder(); int? read = null; var missing = false;
            decoder.Candidate += c => read = c.Total; decoder.SnapshotWithoutOdyle += () => missing = true;
            decoder.Feed(Frame(Snapshot([.. records])));
            Check(read == expected, missing == (expected is null && count >= 32), "random stat layout " + round);
        }
        byte[][] opcodes = [[0x0b, 0x61], [0x0c, 0x61], [0x33, 0x36]];
        var framed = new OdyleDecoder();
        for (var round = 0; round < 3000; round++)
        {
            var body = new byte[random.Next(0, 300)]; random.NextBytes(body);
            // Often plant a tag and the Odyle id to reach the record paths.
            if (body.Length > 6 && random.Next(2) == 0) { var at = random.Next(0, body.Length - 5); body[at] = Tags[random.Next(4)]; BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(at + 1), Odyle); }
            framed.Feed(Frame([.. opcodes[random.Next(opcodes.Length)], .. body]));
        }
        for (var round = 0; round < 2000; round++)
        {
            var bytes = new byte[random.Next(0, 400)]; random.NextBytes(bytes);
            if (bytes.Length > 3 && random.Next(3) == 0) { bytes[0] = 0x06; bytes[1] = 0; bytes[2] = 0x36; }
            try { new OdyleDecoder(random.Next(2) == 0).Feed(bytes); } catch (InvalidDataException) { }
        }
        var streams = new GameStreams(_ => { }, (_, _) => { }); uint sequence = 1;
        for (var round = 0; round < 2000; round++)
        {
            var segment = new byte[random.Next(0, 200)]; random.NextBytes(segment);
            streams.Feed(new TcpFlow("10.0.0.2", (ushort)(50100 + round / 250), "203.0.113.5", 13328), sequence, (byte)(random.Next(10) == 0 ? 0x02 : 0x18), segment);
            sequence += random.Next(4) == 0 ? (uint)random.Next(0, 1000) : (uint)segment.Length;
        }
    }
    // The connection table of one capture interface: only bytes that reach a decoder count as
    // game traffic; a lost segment or bytes that do not frame resync that connection, and too
    // many resyncs block it until the game reconnects.
    static void Streams()
    {
        var statuses = new List<(CaptureStatus Kind, string Message)>(); var candidates = new List<PacketCandidate>(); var changes = new List<ulong>();
        var streams = new GameStreams(decoder => { decoder.Candidate += candidates.Add; decoder.CharacterChanged += changes.Add; }, (kind, message) => statuses.Add((kind, message)));
        var game = new TcpFlow("10.0.0.2", 50000, "203.0.113.5", 13328); var snapshot = Frame(Snapshot(Stat(0x0c, Odyle, 100, 50))); var identity = Frame(Identity(42, "TestHero"));
        Check(streams.Feed(game, 1000, 0x02, []) == 0, statuses.Last().Kind == CaptureStatus.Listening, "a new connection waits for the snapshot");
        Check(streams.Feed(game, 1001, 0x18, snapshot) == snapshot.Length, candidates.Single().Total == 150, "decoded bytes count as game traffic");
        Check(streams.Feed(game, 1001, 0x18, snapshot) == 0, "a retransmission adds nothing");
        var next = 1001u + (uint)snapshot.Length; streams.Feed(game, next, 0x18, identity); next += (uint)identity.Length;
        Check(streams.Feed(game, next + 10, 0x18, snapshot) == 0, "data after a lost segment waits and does not count");
        streams.Maintain([game], DateTimeOffset.UtcNow.AddSeconds(1)); Check(statuses.Last().Kind == CaptureStatus.Listening, "a short gap is waited out");
        streams.Maintain([game], DateTimeOffset.UtcNow.AddSeconds(4));
        Check(!streams.IsBlocked(game) && statuses.Last() is { Kind: CaptureStatus.Resyncing, Message: var lost } && lost.Contains("lost") && lost.Contains("resyncing"), "a persistent gap resyncs the connection instead of blocking it");
        // Reading picks up at the next heartbeat, and the character the decoder knew is still known.
        byte[] resumed = [0x06, 0x00, 0x36, .. Frame(Update(0, Stat(0x08, Odyle, 0, 140))), .. identity];
        var later = next + 5000;
        Check(streams.Feed(game, later, 0x18, resumed) == resumed.Length, candidates.Last().Total == 140, changes.Count == 0, statuses.Last().Kind == CaptureStatus.Resumed, "after a resync the next heartbeat resumes reading without a switch");
        later += (uint)resumed.Length;
        Check(streams.Feed(game, later - 3, 0x18, new byte[] { 9, 9, 9 }) == 0, !streams.IsBlocked(game), statuses.Last().Kind == CaptureStatus.Resyncing, "a conflicting retransmission resyncs");
        // Two heartbeats, then a length no frame can have.
        var unframed = new byte[] { 0x06, 0x00, 0x36, 0x06, 0x00, 0x36, 0x01, 0x00 };
        int Unframed() { var decoded = streams.Feed(game, later, 0x18, unframed); later += (uint)unframed.Length; return decoded; }
        Check(Unframed() == 0 && !streams.IsBlocked(game) && statuses.Last() is { Kind: CaptureStatus.Resyncing, Message: var unreadable } && unreadable.StartsWith("Unreadable", StringComparison.Ordinal), "bytes that do not frame resync");
        var resyncs = statuses.Count(s => s.Kind == CaptureStatus.Resyncing);
        streams.Feed(game, later - (uint)unframed.Length, 0x18, unframed);
        Check(statuses.Count(s => s.Kind == CaptureStatus.Resyncing) == resyncs, "a retransmission of bytes already read does not resync again");
        Unframed(); Unframed();
        Check(!streams.IsBlocked(game), "five resyncs in a minute are tolerated");
        Unframed();
        Check(streams.IsBlocked(game) && statuses.Last() is { Kind: CaptureStatus.Problem, Message: var damaged } && damaged.StartsWith("Unsupported", StringComparison.Ordinal), "a sixth resync within a minute blocks the connection and says so");
        Check(streams.Feed(game, 1, 0x18, snapshot) == 0, candidates.Last().Total == 140, "a blocked connection is not decoded and counts no bytes");
        streams.Feed(game, 1, 0x11, []); Check(streams.Count == 0, "FIN ends the connection");
        var relog = game with { LocalPort = 50001 };
        streams.Feed(relog, 5000, 0x02, []);
        Check(streams.Feed(relog, 5001, 0x18, snapshot) == snapshot.Length, candidates.Last().Total == 150, statuses.Last().Kind == CaptureStatus.Listening, "a new connection is read again");
        var midstream = game with { LocalPort = 50002 };
        Check(streams.Feed(midstream, 9000, 0x18, new byte[] { 1, 2, 3 }) == 3 && statuses.Last() is { Kind: CaptureStatus.Midstream, Message: var late } && late.Contains("after a loading screen: a teleport, channel change or login"), "a connection joined after login waits for a heartbeat and the game's identity");
        streams.Maintain([midstream], DateTimeOffset.UtcNow); streams.Maintain([midstream], DateTimeOffset.UtcNow); Check(streams.Count == 1, !streams.IsBlocked(midstream), "connections the game closed are forgotten");
        Check(streams.Feed(game with { LocalPort = 50003 }, 1, 0x10, []) == 0, streams.Count == 1, "an empty ACK opens no connection");
    }
    // A connection seen from its SYN-ACK whose first data segment arrives after the second, or
    // never (a segment the capture dropped): the login snapshot is read when its segment arrives,
    // and reading never starts in the middle of a message.
    static void LoginStarts()
    {
        var game = new TcpFlow("10.0.0.2", 50000, "203.0.113.5", 13328); const uint isn = 1000;
        byte[] login = [.. Frame(Identity(42, "TestHero")), .. Frame(Snapshot(Stat(0x0c, Odyle, 100, 50))), 0x06, 0x00, 0x36];
        byte[] after = [.. Frame(Update(0, Stat(0x08, Odyle, 0, 140))), 0x06, 0x00, 0x36, .. Frame(Update(0, Stat(0x08, Odyle, 0, 130)))];
        for (var cut = 1; cut < login.Length; cut++)
        {
            var statuses = new List<CaptureStatus>(); var candidates = new List<int>(); var named = new List<GameIdentity>();
            var streams = new GameStreams(decoder => { decoder.Candidate += c => candidates.Add(c.Total); decoder.IdentityObserved += named.Add; }, (kind, _) => statuses.Add(kind));
            streams.Feed(game, isn, 0x12, []);
            Check(streams.Feed(game, isn + 1 + (uint)cut, 0x18, login.AsSpan(cut)) == 0, candidates.Count == 0, $"a second segment before the first waits (cut {cut})");
            Check(streams.Feed(game, isn + 1, 0x18, login.AsSpan(0, cut)) == login.Length, candidates.SequenceEqual([150]), named.Single().CharacterName == "TestHero", $"the login snapshot is read when the first segment arrives late (cut {cut})");
            streams.Feed(game, isn + 1 + (uint)login.Length, 0x18, after);
            Check(candidates.SequenceEqual([150, 140, 130]), statuses.SequenceEqual([CaptureStatus.Listening]), $"the connection reads on without a resync (cut {cut})");
        }
        // Random login traffic in 1400-byte segments: the first arrives up to five segments late,
        // or never. Late, everything is read; lost, the connection resyncs and reads only what
        // follows a heartbeat after the gap, never the snapshot from the middle of a message.
        var random = new Random(20261023);
        for (var run = 0; run < 300; run++)
        {
            var (stream, updates) = LoginTraffic(random);
            var segments = new List<(uint Sequence, byte[] Bytes)>();
            for (var at = 0; at < stream.Length; at += 1400) segments.Add((isn + 1 + (uint)at, stream[at..Math.Min(stream.Length, at + 1400)]));
            var lost = run % 2 == 1;
            var statuses = new List<CaptureStatus>(); var candidates = new List<int>();
            var streams = new GameStreams(decoder => decoder.Candidate += c => candidates.Add(c.Total), (kind, _) => statuses.Add(kind));
            streams.Feed(game, isn, 0x12, []);
            if (!lost)
            {
                var order = segments.Skip(1).ToList(); order.Insert(Math.Min(order.Count, random.Next(1, 6)), segments[0]);
                foreach (var (sequence, bytes) in order) streams.Feed(game, sequence, 0x18, bytes);
                Check(candidates.SequenceEqual([150, .. updates]), statuses.SequenceEqual([CaptureStatus.Listening]), $"a late first segment loses nothing (run {run})");
                continue;
            }
            var half = segments.Count / 2;
            foreach (var (sequence, bytes) in segments.Skip(1).Take(half - 1)) streams.Feed(game, sequence, 0x18, bytes);
            Check(candidates.Count == 0, $"nothing is read while the first segment is missing (run {run})");
            streams.Maintain([game], DateTimeOffset.UtcNow.AddSeconds(4));
            foreach (var (sequence, bytes) in segments.Skip(half)) streams.Feed(game, sequence, 0x18, bytes);
            Check(candidates.Count > 0, candidates.All(updates.Contains), candidates.SequenceEqual(candidates.Order()), statuses.SequenceEqual([CaptureStatus.Listening, CaptureStatus.Resyncing, CaptureStatus.Resumed]), $"a lost first segment resyncs and reads only later updates (run {run})");
        }
    }
    // A connection's first 400 frames: random opcodes and payloads, a heartbeat every 15 frames,
    // the login snapshot (Odyle 100 + 50 among 70 other stats) at frame 25 and an Odyle update
    // every 40 frames after it.
    static (byte[] Stream, List<int> Updates) LoginTraffic(Random random)
    {
        var bytes = new List<byte>(); var updates = new List<int>();
        for (var i = 0; i < 400; i++)
        {
            if (i == 25) bytes.AddRange(Frame(Snapshot([.. Enumerable.Range(0, 70).Select(n => Stat(0x0c, 10000001 + (uint)n * 1000, (uint)random.Next(1000), (uint)random.Next(100))), Stat(0x0c, Odyle, 100, 50)])));
            else if (i % 15 == 14) bytes.AddRange([0x06, 0x00, 0x36]);
            else if (i > 40 && i % 40 == 0) { bytes.AddRange(Frame(Update(0, Stat(0x08, Odyle, 0, (uint)(1000 + i))))); updates.Add(1000 + i); }
            else
            {
                var payload = new byte[random.Next(4, random.Next(10) == 0 ? 2000 : 300)]; random.NextBytes(payload);
                byte first = (byte)random.Next(0x01, 0xf0), second = (byte)random.Next(256);
                bytes.AddRange(Frame([first, second == 0x61 ? (byte)0x62 : second, .. payload]));
            }
        }
        return (bytes.ToArray(), updates);
    }
    // One segment of a burst retransmitted long after the segments behind it: held segments are
    // bounded by their bytes, so it is waited for instead of resyncing (and losing a third of the
    // burst) once more than 64 segments wait behind it.
    static void LateRetransmissions()
    {
        var game = new TcpFlow("10.0.0.2", 50000, "203.0.113.5", 13328);
        foreach (var (count, size, lateBy) in new[] { (200, 1400, 100), (1200, 0, 1000) })
        {
            var statuses = new List<CaptureStatus>(); var candidates = new List<int>();
            var streams = new GameStreams(decoder => decoder.Candidate += c => candidates.Add(c.Total), (kind, _) => statuses.Add(kind));
            var segments = new List<byte[]>();
            for (var i = 0; i < count; i++)
            {
                var body = new List<byte> { 0x06, 0x00, 0x36 }; body.AddRange(Frame(Update(0, Stat(0x08, Odyle, 0, (uint)(2000 + i)))));
                while (body.Count < size - 8) body.AddRange(Frame([0x44, 0x01, 0, 0, 0, 0]));
                segments.Add(body.ToArray());
            }
            const uint isn = 7000; streams.Feed(game, isn, 0x12, []);
            var sequences = new uint[count]; var at = isn + 1;
            for (var i = 0; i < count; i++) { sequences[i] = at; at += (uint)segments[i].Length; }
            var order = Enumerable.Range(0, count).Where(i => i != 20).ToList(); order.Insert(20 + lateBy, 20);
            foreach (var i in order) streams.Feed(game, sequences[i], 0x18, segments[i]);
            streams.Maintain([game], DateTimeOffset.UtcNow.AddSeconds(4));
            Check(candidates.SequenceEqual(Enumerable.Range(2000, count)), statuses.SequenceEqual([CaptureStatus.Listening]), $"a segment {lateBy} segments late is waited for ({count} segments)");
        }
    }
    // After a resync the first segment may be an old retransmission: it is ignored, so newer data
    // is read at once instead of waiting three seconds as a gap (and resyncing again), and bytes
    // already read are never read twice.
    static void OldRetransmissions()
    {
        var game = new TcpFlow("10.0.0.2", 50000, "203.0.113.5", 13328); const uint isn = 3000;
        byte[] tail = [0x06, 0x00, 0x36, .. Frame(Update(0, Stat(0x08, Odyle, 0, 140)))];
        byte[] first = [.. Frame(Snapshot(Stat(0x0c, Odyle, 100, 50))), .. tail];
        byte[] lost = [0x06, 0x00, 0x36, .. Frame(Update(0, Stat(0x08, Odyle, 0, 120)))];
        byte[] after = [0x06, 0x00, 0x36, .. Frame(Update(0, Stat(0x08, Odyle, 0, 110)))];
        var end = isn + 1 + (uint)first.Length;
        foreach (var straddles in new[] { false, true })
        {
            var statuses = new List<CaptureStatus>(); var candidates = new List<int>();
            var streams = new GameStreams(decoder => decoder.Candidate += c => candidates.Add(c.Total), (kind, _) => statuses.Add(kind));
            streams.Feed(game, isn, 0x12, []); streams.Feed(game, isn + 1, 0x18, first);
            // The segment after the first goes missing for longer than three seconds.
            streams.Feed(game, end + (uint)lost.Length, 0x18, after);
            streams.Maintain([game], DateTimeOffset.UtcNow.AddSeconds(4));
            Check(candidates.SequenceEqual([150, 140]), statuses.Last() == CaptureStatus.Resyncing, "a lost segment resyncs");
            if (!straddles)
            {
                Check(streams.Feed(game, isn + 1, 0x18, first) == 0, candidates.Count == 2, "an old retransmission after a resync is not read again");
                Check(streams.Feed(game, end + (uint)lost.Length, 0x18, after) == after.Length, candidates.SequenceEqual([150, 140, 110]), statuses.Last() == CaptureStatus.Resumed, "newer data after it is read at once");
            }
            else
            {
                // A retransmission that repeats the end of the bytes read and carries the lost ones.
                Check(streams.Feed(game, end - (uint)tail.Length, 0x18, [.. tail, .. lost]) == lost.Length, candidates.SequenceEqual([150, 140, 120]), statuses.Last() == CaptureStatus.Resumed, "a retransmission reaching past the bytes read resumes after them without repeating a reading");
                streams.Feed(game, end + (uint)lost.Length, 0x18, after);
                Check(candidates.SequenceEqual([150, 140, 120, 110]), "the stream reads on after it");
            }
            streams.Maintain([game], DateTimeOffset.UtcNow.AddSeconds(8));
            Check(statuses.Count(s => s == CaptureStatus.Resyncing) == 1, "no gap is left to resync again");
        }
    }
    // One stat record; the tag decides which values are written.
    static byte[] Stat(byte tag, uint resource, uint value = 0, uint bonus = 0)
    {
        var id = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(id, resource);
        var bytes = new List<byte> { tag }; bytes.AddRange(id);
        if ((tag & 4) != 0) bytes.AddRange(Varint(value));
        if ((tag & 8) != 0) bytes.AddRange(Varint(bonus));
        return bytes.ToArray();
    }
    // Other stats around the Odyle record, of every tag; one value is far above Odyle's range.
    static byte[] Filler(int n) => Stat(Tags[n % 4], 10000001 + (uint)n * 1000, (uint)(n * 37), n == 2 ? 5000000u : (uint)(n * 11 + 1));
    static byte[] Snapshot(params byte[][] records) => [0x0b, 0x61, .. Varint((uint)records.Length), .. records.SelectMany(r => r)];
    // Direction 1 (an increase) ends with a flag byte and a 32-bit delta, direction 0 with one byte.
    static byte[] Update(byte direction, byte[] record, byte[]? trailer = null) => [0x0c, 0x61, direction, .. record, .. trailer ?? (direction == 1 ? [1, 20, 0, 0, 0] : [0])];
    static void Reject(Action action, string name) { try { action(); } catch (InvalidDataException) { return; } throw new Exception("Expected rejection: " + name); }
}
