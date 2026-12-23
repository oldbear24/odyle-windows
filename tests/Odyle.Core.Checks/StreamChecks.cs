using Odyle.Core;

// The edges of a game connection (#134): held segments at the buffer limit, the last bytes with or before the
// FIN, late duplicates of a closed connection, and connections the operating system's table did not list or
// could not be asked about.
static class StreamChecks
{
    static readonly TcpFlow Game = new("10.0.0.2", 50000, "203.0.113.5", 13328);
    // A stat update to a bonus value of Odyle: 60000001 is 01 87 93 03 on the wire.
    static byte[] Update(uint bonus) => Frame([0x0c, 0x61, 0, 0x08, 0x01, 0x87, 0x93, 0x03, .. Varint(bonus), 0]);
    public static void Run()
    {
        Limits(1000); Limits(uint.MaxValue - 3); Limits(uint.MaxValue - 200000);
        foreach (var isn in new uint[] { 1000, uint.MaxValue - 5 }) { Endings(isn); Duplicates(isn); Lists(isn); }
        Tables();
        Console.WriteLine("Held segments at the limit, connection endings, late duplicates and connection table looks passed.");
    }
    // What a gap holds is bounded by what it adds: a duplicate adds nothing, a longer retransmission its additional bytes.
    static void Limits(uint start)
    {
        const int Segments = 2048, Bytes = 524288;
        var data = new byte[Bytes + 2]; new Random(134).NextBytes(data);
        TcpReceiveStream tcp; List<byte> got;
        void Open() { tcp = new TcpReceiveStream(); got = []; Feed(0, 1); }
        void Feed(int at, int length) { foreach (var chunk in tcp.Feed(unchecked(start + (uint)at), data.AsSpan(at, length))) got.AddRange(chunk); }
        bool Refused(int at, int length, bool damaged = false)
        {
            var bytes = data.AsSpan(at, length).ToArray(); if (damaged) bytes[^1] ^= 0x5a;
            try { _ = tcp.Feed(unchecked(start + (uint)at), bytes).Count(); return false; } catch (InvalidDataException) { return true; }
        }
        // By count.
        Open(); for (var i = 0; i < Segments; i++) Feed(2 + i * 4, 4);
        Check(got.Count == 1 && !Refused(2, 4) && !Refused(2 + 1000 * 4, 4) && !Refused(2 + 1000 * 4, 3) && got.Count == 1, "with 2,048 segments held, a duplicate or shorter copy of one is ignored");
        Check(!Refused(2 + (Segments - 1) * 4, 9), "a longer copy of a held segment takes its place");
        Check(Refused(2 + 1000 * 4, 4, damaged: true), Refused(2 + 1000 * 4, 6, damaged: true), "a conflicting copy is still refused");
        Check(Refused(2 + Segments * 4 + 10, 4), "and so is one segment more");
        Feed(1, 1);
        Check(got.SequenceEqual(data[..(2 + Segments * 4 + 5)]), "the late segment releases every byte once, in order");
        // By bytes: 512 KB.
        Open(); for (var i = 0; i < 511; i++) Feed(2 + i * 1024, 1024);
        Feed(2 + 511 * 1024, 512);
        Check(!Refused(2, 1024) && !Refused(2 + 511 * 1024, 512), "near 512 KB held, duplicates are ignored");
        Check(!Refused(2 + 511 * 1024, 1024), "a longer copy that fills the 512 KB exactly fits");
        Check(!Refused(2 + 300 * 1024, 1024) && Refused(2 + 511 * 1024, 1024, damaged: true) && Refused(1 + Bytes - 1, 1, damaged: true), "at the limit duplicates are ignored and conflicts refused");
        Check(Refused(2 + 100, 1024), "one held byte more is refused");
        Feed(1, 1);
        Check(got.Count == data.Length && got.SequenceEqual(data), "all 512 KB are released once, in order");
        Open(); for (var i = 0; i < 511; i++) Feed(2 + i * 1024, 1024);
        Feed(2 + 511 * 1024, 1023);
        Check(Refused(2 + 510 * 1024, 1024 + 2), "a longer copy whose additional bytes no longer fit is refused");
        static bool Far(TcpReceiveStream stream, uint sequence) { try { _ = stream.Feed(sequence, new byte[] { 1 }).Count(); return false; } catch (InvalidDataException) { return true; } }
        Open(); Check(Far(tcp, unchecked(start + 1 + Bytes + 1)), !Far(tcp, unchecked(start + 1 + Bytes)), "a gap of more than 512 KB is refused");
    }
    sealed class Opened
    {
        public readonly GameStreams Streams; public readonly List<int> Read = []; public readonly List<CaptureStatus> Said = []; public uint Next;
        public Opened(uint isn)
        {
            Streams = new(decoder => decoder.Candidate += c => Read.Add(c.Total), (kind, _) => Said.Add(kind));
            Streams.Feed(Game, isn, 0x12, []); Next = unchecked(isn + 1); Data(Update(100));
        }
        public int Data(byte[] bytes, byte flags = 0x18) { var read = Streams.Feed(Game, Next, flags, bytes); Next = unchecked(Next + (uint)bytes.Length); return read; }
        // Some bytes further on, before what is missing arrives.
        public int Ahead(int by, byte[] bytes, byte flags = 0x18) => Streams.Feed(Game, unchecked(Next + (uint)by), flags, bytes);
        public bool Quiet => Said.SequenceEqual([CaptureStatus.Listening]);
        public string Told => $"read {string.Join(",", Read)}; said {string.Join(",", Said)}; open {Streams.Count}";
    }
    static void Endings(uint isn)
    {
        byte[] last = Update(140), more = Update(155);
        var s = new Opened(isn); s.Data([], 0x11);
        Check(s.Read.SequenceEqual([100]) && s.Streams.Count == 0 && s.Quiet, "an empty FIN closes the connection: " + s.Told);
        // The last change comes in the packet that also says goodbye.
        s = new Opened(isn); var at = s.Next;
        Check(s.Data(last, 0x19) == last.Length && s.Read.SequenceEqual([100, 140]) && s.Streams.Count == 0 && s.Quiet, "data with the FIN is read before the connection closes: " + s.Told);
        Check(s.Streams.Feed(Game, at, 0x19, last) == 0 && s.Streams.Feed(Game, at, 0x18, last) == 0 && s.Streams.Feed(Game, s.Next, 0x11, []) == 0 && s.Read.SequenceEqual([100, 140]) && s.Streams.Count == 0 && s.Quiet, "and never again when it arrives twice: " + s.Told);
        // The FIN overtakes what it follows.
        s = new Opened(isn);
        Check(s.Ahead(last.Length, [], 0x11) == 0 && s.Streams.Count == 1 && s.Data(last) == last.Length && s.Read.SequenceEqual([100, 140]) && s.Streams.Count == 0 && s.Quiet, "a FIN ahead of the last segment waits for it: " + s.Told);
        s = new Opened(isn); s.Ahead(last.Length, more, 0x19); s.Streams.Maintain([Game], DateTimeOffset.UtcNow.AddSeconds(1));
        Check(s.Streams.Count == 1 && s.Data(last) == last.Length + more.Length && s.Read.SequenceEqual([100, 140, 155]) && s.Streams.Count == 0 && s.Quiet, "and so does data that came with it: " + s.Told);
        // What is missing never comes: three seconds, then the tail goes, without a resync nobody needs.
        s = new Opened(isn); s.Ahead(last.Length, more, 0x19); s.Streams.Maintain([Game], DateTimeOffset.UtcNow.AddSeconds(4));
        Check(s.Streams.Count == 0 && s.Read.SequenceEqual([100]) && s.Quiet && s.Data(last) == 0 && s.Streams.Count == 0, "an incomplete tail is dropped after three seconds: " + s.Told);
        s = new Opened(isn); s.Ahead(9, last); s.Streams.Maintain([Game], DateTimeOffset.UtcNow.AddSeconds(4)); s.Ahead(9 + last.Length, [], 0x11);
        s.Streams.Maintain([Game], DateTimeOffset.UtcNow.AddSeconds(4));
        Check(s.Streams.Count == 0, "a FIN while the connection resyncs still ends it: " + s.Told);
        s = new Opened(isn); var damaged = Update(100); damaged[^1] ^= 0x5a;
        s.Ahead(-damaged.Length, damaged, 0x19);
        Check(s.Streams.Count == 0 && s.Quiet && s.Read.SequenceEqual([100]), "a conflict in the last packet closes the connection without a resync: " + s.Told);
        // An RST ends it at once: what it carries, and what waited behind a gap, is no data.
        s = new Opened(isn); s.Ahead(last.Length, more);
        Check(s.Data(last, 0x1c) == 0 && s.Read.SequenceEqual([100]) && s.Streams.Count == 0 && s.Quiet, "an RST drops the rest: " + s.Told);
    }
    static void Duplicates(uint isn)
    {
        foreach (var goodbye in new byte[] { 0x11, 0x14 })
        {
            var s = new Opened(isn); var first = unchecked(isn + 1); s.Data([], goodbye);
            Check(s.Streams.Feed(Game, first, 0x18, Update(100)) == 0 && s.Streams.Feed(Game, isn, 0x12, []) == 0 && s.Streams.Count == 0 && s.Quiet && s.Read.SequenceEqual([100]), $"late copies of a closed connection's packets open nothing ({goodbye:X2}): {s.Told}");
            // The same ports again: a new handshake is a new connection at once.
            var login = Update(120); var fresh = unchecked(isn + 90000); s.Streams.Feed(Game, fresh, 0x12, []);
            Check(s.Streams.Feed(Game, unchecked(fresh + 1), 0x18, login) == login.Length && s.Read.SequenceEqual([100, 120]) && s.Said.SequenceEqual([CaptureStatus.Listening, CaptureStatus.Listening]), "a new handshake on the same ports is read: " + s.Told);
            // Data that still comes long after is a connection of its own, joined midstream (an RST the game never took).
            s = new Opened(isn); s.Data([], goodbye); s.Streams.Maintain([Game], DateTimeOffset.UtcNow.AddSeconds(4)); s.Data(Update(130));
            Check(s.Streams.Count == 0, "four seconds later still nothing");
            s.Streams.Maintain([Game], DateTimeOffset.UtcNow.AddSeconds(6)); s.Data(Update(130));
            Check(s.Streams.Count == 1 && s.Said.SequenceEqual([CaptureStatus.Listening, CaptureStatus.Midstream]), "after five seconds a connection that goes on is joined again: " + s.Told);
        }
        // Closing packets of a connection never seen open nothing either.
        foreach (var goodbye in new byte[] { 0x19, 0x1c })
        {
            var said = 0; var streams = new GameStreams(_ => { }, (_, _) => said++);
            Check(streams.Feed(Game, 5, goodbye, Update(1)) == 0 && streams.Feed(Game, 5, 0x18, Update(1)) == 0 && streams.Count == 0 && said == 0, "the closing packets of an unknown connection open none");
        }
        // The same ports while the old connection still waits for its last segment.
        var ending = new Opened(isn); ending.Ahead(20, [], 0x11); var again = unchecked(isn + 90000); ending.Streams.Feed(Game, again, 0x12, []);
        Check(ending.Streams.Feed(Game, unchecked(again + 1), 0x18, Update(120)) > 0 && ending.Read.SequenceEqual([100, 120]) && ending.Streams.Count == 1, "a new handshake replaces a connection that is ending: " + ending.Told);
    }
    // Windows forgets a closed connection at once, and a look can miss one: a single look without it changes nothing.
    static void Lists(uint isn)
    {
        var last = Update(140); var now = DateTimeOffset.UtcNow;
        var s = new Opened(isn); s.Streams.Maintain([], now);
        Check(s.Streams.Holds(Game) && s.Data(last, 0x19) == last.Length && s.Read.SequenceEqual([100, 140]) && s.Quiet && !s.Streams.Holds(Game), "the last packets of a connection the table no longer lists are read: " + s.Told);
        s = new Opened(isn); s.Streams.Maintain([], now); s.Streams.Maintain([Game], now); s.Streams.Maintain([], now);
        Check(s.Data(last) == last.Length && s.Read.SequenceEqual([100, 140]) && s.Quiet, "a look that missed the connection loses nothing: " + s.Told);
        s = new Opened(isn); s.Ahead(9, last); s.Streams.Maintain([], now.AddSeconds(4));
        Check(s.Quiet && s.Streams.Count == 1, "a gap of a connection that left the table resyncs nothing");
        s.Streams.Maintain([], now.AddSeconds(6));
        Check(s.Streams.Count == 0 && !s.Streams.Holds(Game) && s.Quiet, "a closed connection is forgotten with the second look: " + s.Told);
    }
    // One table per address family: one that cannot be read keeps its connections for ten seconds, and never another's.
    static void Tables()
    {
        TcpFlow four = Game, six = new("2001:db8::2", 50001, "2001:db8:ffff::5", 13328), other = Game with { LocalPort = 50002 };
        var known = new KnownConnections(TimeSpan.FromSeconds(10)); var now = DateTimeOffset.UtcNow;
        known.Look(now, null, null);
        Check(known.Flows.Length == 0 && known.Clients == 0, "nothing is known before a look works");
        known.Look(now, [(four, 7)], []); known.Look(now.AddSeconds(2), null, []);
        Check(known.Flows.SequenceEqual([four]) && known.Clients == 1, "a failed IPv4 look keeps the IPv4 connection");
        known.Look(now.AddSeconds(4), null, [(six, 7)]);
        Check(known.Flows.SequenceEqual([four, six]) && known.Clients == 1, "while IPv6 connections come");
        known.Look(now.AddSeconds(6), [(four, 7)], null); known.Look(now.AddSeconds(8), [], null);
        Check(known.Flows.SequenceEqual([six]), "and the other way round: IPv4 is read again and its connection closed, IPv6 fails and stays");
        known.Look(now.AddSeconds(14), [], null); Check(known.Flows.SequenceEqual([six]), "ten seconds after its last look it is still known");
        known.Look(now.AddSeconds(15), [], null); Check(known.Flows.Length == 0 && known.Clients == 0, "then no longer");
        known.Look(now.AddSeconds(16), [], [(six, 7)]); known.Look(now.AddSeconds(18), [], []);
        Check(known.Flows.Length == 0, "a look that works and lists nothing means closed, at once");
        // Two game clients stay two when one table fails.
        known.Look(now.AddSeconds(20), [(four, 7), (other, 7)], [(six, 8)]); Check(known.Clients == 2, "two clients, over IPv4 and IPv6");
        known.Look(now.AddSeconds(22), [(four, 7)], null); Check(known.Clients == 2 && known.Flows.SequenceEqual([four, six]), "are two while the IPv6 table cannot be read");
        known.Look(now.AddSeconds(24), null, []); Check(known.Clients == 1 && known.Flows.SequenceEqual([four]), "and one once a look says the other closed");
    }
}
