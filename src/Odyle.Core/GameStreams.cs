using static Odyle.Core.Localizer;

namespace Odyle.Core;
// Resyncing: a connection lost bytes and waits for the next heartbeat; Resumed: it is read again.
public enum CaptureStatus { Waiting, Listening, Midstream, Resumed, Problem, Resyncing, TwoClients }
// The game's connections seen on one capture interface: reassembly and decoding per
// connection. Feed answers how many payload bytes reached a decoder, and only those
// count as game traffic, so 20 seconds without decodable bytes mark a value stale.
// A lost segment that does not arrive within three seconds, a conflicting retransmission
// or bytes that do not frame resync the connection: reassembly starts again at the next
// segment with bytes not yet read (an old retransmission is ignored) and the decoder waits for the next protocol heartbeat, keeping the character it
// knows. The lost bytes may have held a character switch, so the status says Resyncing and
// the app holds the next reading until the game names its character. More than five resyncs in a minute block the connection until it closes, so a
// changed protocol shows up as a problem instead of a loop.
// A FIN may carry the last bytes, and may arrive before a segment it follows: the connection ends once
// everything before the FIN was read, or three seconds later without what is missing. An RST ends it at
// once. For five seconds after either, late duplicates of its packets open nothing (#134).
// counters: what happens to the segments, for the report; the checks may leave them out.
public sealed class GameStreams(Action<OdyleDecoder> attach, Action<CaptureStatus, string> status, StreamCounters? counters = null)
{
    private static readonly TimeSpan GapLimit = TimeSpan.FromSeconds(3), ResyncWindow = TimeSpan.FromMinutes(1), ClosedFor = TimeSpan.FromSeconds(5);
    private const int ResyncLimit = 5;
    private readonly StreamCounters counted = counters ?? new();
    private sealed class Stream(bool aligned, StreamCounters counters)
    {
        public readonly TcpReceiveStream Tcp = new() { Counters = counters };
        public readonly OdyleDecoder Decoder = new(aligned) { Counters = counters };
        public readonly Queue<DateTimeOffset> Resyncs = new();
        public bool Blocked, Resyncing;
        // The SYN's sequence number, null for a connection joined midstream.
        public uint? Initial;
        // The sequence number just past the server's last byte once its FIN was seen, and since when.
        public uint? Final;
        public DateTimeOffset EndingSince;
        // The last look at the operating system's table did not list the connection any more.
        public bool Gone;
        // Bytes of the current segment that reached the decoder.
        public int Decoded;
    }
    private readonly Dictionary<TcpFlow, Stream> streams = new();
    // Connections that ended a moment ago, and the SYN they started with.
    private readonly Dictionary<TcpFlow, (DateTimeOffset At, uint? Initial)> closed = new();
    public int Count => streams.Count;
    public bool IsBlocked(TcpFlow flow) => streams.TryGetValue(flow, out var stream) && stream.Blocked;
    // Whether the connection is being read. One the operating system no longer lists stays for one more look: it
    // forgets a closed connection at once, while its last packets may still wait in the capture's buffer.
    public bool Holds(TcpFlow flow) => streams.ContainsKey(flow);
    // One TCP segment of a game connection; flags is the TCP flag byte (FIN 1, SYN 2, RST 4).
    public int Feed(TcpFlow flow, uint sequence, byte flags, ReadOnlySpan<byte> payload)
    {
        bool aligned = (flags & 2) != 0, ending = (flags & 1) != 0;
        // What an RST carries is no stream data.
        if ((flags & 4) != 0) { Close(flow); return 0; }
        if (payload.Length > 0) counted.Segments++;
        // A new connection on the ports of one that is ending.
        if (streams.TryGetValue(flow, out var stream) && aligned && sequence != stream.Initial && (stream.Gone || stream.Final is not null)) { streams.Remove(flow); stream = null; }
        if (stream is null)
        {
            // A closing connection's last packets must not open a new one, or a relog would look
            // like a midstream start.
            if (ending) { Close(flow); return 0; }
            if (!aligned && payload.Length == 0) return 0;
            if (closed.TryGetValue(flow, out var before))
            {
                if (aligned ? sequence == before.Initial : DateTimeOffset.UtcNow - before.At < ClosedFor) return 0;
                closed.Remove(flow);
            }
            streams[flow] = stream = new Stream(aligned, counted) { Initial = aligned ? sequence : null }; attach(stream.Decoder);
            // The SYN names the sequence number the stream starts after, so a first data segment
            // that is lost or arrives after the second is waited for instead of skipped.
            if (aligned) stream.Tcp.Start(sequence);
            // Joining an established connection means the startup snapshot and identity already
            // passed; live updates still carry the total, and the game repeats the identity after
            // every loading screen. A new connection replaces that warning.
            if (aligned) status(CaptureStatus.Listening, T("Listening to AION2 · waiting for the Odyle snapshot."));
            else status(CaptureStatus.Midstream, T("Started after login · the value appears at the next Odyle change; the game names your character after a loading screen: a teleport, channel change or login."));
        }
        if (stream.Blocked) { if (ending) Close(flow); return 0; }
        // The SYN itself takes one sequence number; data sent with it follows that.
        if (aligned) sequence = unchecked(sequence + 1);
        if (ending && stream.Final is null) { stream.Final = unchecked(sequence + (uint)payload.Length); stream.EndingSince = DateTimeOffset.UtcNow; }
        stream.Decoded = 0;
        try { stream.Tcp.Feed(sequence, payload, stream, Deliver); }
        catch (InvalidDataException)
        {
            var reason = stream.Tcp.Refusal; if (reason == ResyncReason.Unreadable) counted.Refused++;
            // Only the damaged connection resyncs; the game's other connections keep being read. One that is
            // ending has nothing left to resync with.
            if (stream.Final is not null) Close(flow);
            else Resync(stream, DateTimeOffset.UtcNow, reason, T("Unreadable game packets · resyncing with the game…"));
            return stream.Decoded;
        }
        var decoded = stream.Decoded;
        if (stream.Resyncing && stream.Decoder.Synchronized) { stream.Resyncing = false; status(CaptureStatus.Resumed, T("Back in sync with the game · the value updates at the next Odyle change.")); }
        if (stream.Final is { } final && stream.Tcp.Reached(final)) Close(flow);
        return decoded;
    }
    private void Close(TcpFlow flow)
    {
        var initial = streams.Remove(flow, out var stream) ? stream.Initial : closed.TryGetValue(flow, out var before) ? before.Initial : null;
        closed[flow] = (DateTimeOffset.UtcNow, initial);
    }
    // A chunk counts once the decoder has read it whole, as before: a chunk that does not frame counts nothing.
    private static readonly System.Buffers.ReadOnlySpanAction<byte, Stream> Deliver = static (chunk, stream) => { stream.Decoder.Feed(chunk); stream.Decoded += chunk.Length; };
    // Every two seconds: connections the game no longer has, two looks in a row, are dropped, and one
    // whose missing segment did not arrive within three seconds resyncs at the next segment, or is
    // dropped when it is ending.
    public void Maintain(IEnumerable<TcpFlow> live, DateTimeOffset now)
    {
        var current = live as ICollection<TcpFlow> ?? live.ToArray(); int waitingSegments = 0, waitingBytes = 0, givenUp = 0;
        foreach (var old in closed.Where(c => now - c.Value.At >= ClosedFor).Select(c => c.Key).ToArray()) closed.Remove(old);
        foreach (var (flow, stream) in streams.ToArray())
        {
            var gone = !current.Contains(flow);
            if (gone && stream.Gone) { streams.Remove(flow); continue; }
            stream.Gone = gone;
            if (stream.Final is not null) { if (now - stream.EndingSince > GapLimit) Close(flow); }
            else if (!gone && !stream.Blocked && stream.Tcp.GapSince is { } gap && now - gap > GapLimit) Resync(stream, now, ResyncReason.Lost, T("Game packets were lost on the way · resyncing with the game…"));
            waitingSegments += stream.Tcp.WaitingSegments; waitingBytes += stream.Tcp.WaitingBytes; if (stream.Blocked) givenUp++;
        }
        counted.WaitingSegments = waitingSegments; counted.WaitingBytes = waitingBytes; counted.GivenUp = givenUp;
    }
    private void Resync(Stream stream, DateTimeOffset now, ResyncReason reason, string message)
    {
        counted.Resynced(reason);
        while (stream.Resyncs.TryPeek(out var first) && now - first > ResyncWindow) stream.Resyncs.Dequeue();
        stream.Resyncs.Enqueue(now);
        if (stream.Resyncs.Count > ResyncLimit) { Block(stream, T("Unsupported or incomplete packets · reconnect the game before retrying.")); return; }
        stream.Tcp.Reset(); stream.Decoder.Resync(); stream.Resyncing = true; status(CaptureStatus.Resyncing, message);
    }
    private void Block(Stream stream, string message) { stream.Blocked = true; counted.Blocked++; stream.Tcp.Reset(); stream.Decoder.Reset(); status(CaptureStatus.Problem, message); }
}
