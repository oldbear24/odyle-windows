using System.Globalization;
using static System.Globalization.CultureInfo;

namespace Odyle.Core;
// What the reader counts for a bug report (Settings → Copy diagnostics, #134): numbers only, kept in memory and sent
// nowhere. One thread, the adapter's capture, adds to them; another reads them for the report, where a number a moment
// old does no harm, so nothing is locked and a packet costs a few additions.
//
// Why a connection's reading started over: a missing segment never came (Lost), two copies of the same bytes differed
// (Conflict), more waited behind a gap than is kept (Overflow), or the bytes were no frames (Unreadable).
public enum ResyncReason { Lost, Conflict, Overflow, Unreadable }
public sealed class StreamCounters
{
    // Segments with data of the game's connections, also of one that is blocked; the frames read, heartbeats and the
    // frames inside bundles too; the chunks that were no frames.
    public long Segments { get; set; }
    public long Frames { get; set; }
    public long Refused { get; set; }
    // Times a segment came before the one it follows, and segments that brought only bytes already had.
    public long Gaps { get; set; }
    public long Duplicates { get; set; }
    // Connections given up after repeated resyncs, until they close.
    public long Blocked { get; set; }
    // Of those, the ones that have not closed yet: what they bring is not read.
    public int GivenUp { get; set; }
    // What waits behind a gap at the last look (every two seconds).
    public int WaitingSegments { get; set; }
    public int WaitingBytes { get; set; }
    // The adapter is not read any more: nothing waits and no connection is open here.
    public void Closed() => WaitingSegments = WaitingBytes = GivenUp = 0;
    private readonly long[] resyncs = new long[4];
    public void Resynced(ResyncReason reason) => resyncs[(int)reason]++;
    public long Resyncs(ResyncReason reason) => resyncs[(int)reason];
    public long AllResyncs => resyncs.Sum();
}
// One capture interface. What Npcap counts (pcap_stats) are the packets that passed the capture filter, the game port's,
// and the ones lost because Odyle did not fetch them in time; it is looked at every two seconds. It starts at zero with every handle and is 32 bits wide: Captured
// and Dropped add up the differences over all handles, and are null, never zero, until Npcap gave a number.
public sealed class AdapterCounters(string description)
{
    private uint received, dropped;
    private long captured = -1, lost = -1;
    // Its name for people, as Windows gives it.
    public string Description { get; set; } = description;
    public StreamCounters Streams { get; } = new();
    // Times it was opened, and the packets it handed to Odyle.
    public int Opened { get; private set; }
    public long Packets { get; set; }
    public long? Captured => Volatile.Read(ref captured) is var value and >= 0 ? value : null;
    public long? Dropped => Volatile.Read(ref lost) is var value and >= 0 ? value : null;
    // Right after a handle is opened, before anything can ask it: its numbers start at zero. Capturing: it can be read.
    public void HandleOpened() { received = dropped = 0; Streams.Closed(); }
    public void Capturing() => Opened++;
    public void Counted(uint nowReceived, uint nowDropped)
    {
        Volatile.Write(ref captured, Math.Max(0, captured) + unchecked(nowReceived - received)); received = nowReceived;
        Volatile.Write(ref lost, Math.Max(0, lost) + unchecked(nowDropped - dropped)); dropped = nowDropped;
    }
}
public static partial class Diagnostics
{
    // The counters of the adapters that were opened, for the report: in English, like the rest of it. frame: how long ago
    // the last whole frame of the game came, null when none did.
    public static IEnumerable<string> Counters(IReadOnlyList<AdapterCounters> adapters, TimeSpan? frame)
    {
        static string N(long value) => value.ToString("N0", InvariantCulture);
        var opened = adapters.Where(a => a.Opened > 0).ToArray();
        // A PC has many adapters the game does not use; one without a packet, or trouble, is only counted.
        var telling = opened.Where(a => a.Packets > 0 || a.Opened > 1 || a.Captured is not 0 || a.Dropped is not 0).ToArray();
        foreach (var adapter in telling)
            yield return $"{adapter.Description}: {(adapter.Captured is { } captured ? N(captured) : "not available")} captured, {(adapter.Dropped is { } dropped ? N(dropped) : "not available")} dropped (Npcap), {N(adapter.Packets)} read by Odyle, opened {adapter.Opened}×";
        if (opened.Length > telling.Length) yield return $"{opened.Length - telling.Length} more adapters: nothing captured";
        if (opened.Length == 0) yield return "no adapter was opened";
        long Sum(Func<StreamCounters, long> of) => opened.Sum(a => of(a.Streams));
        long Resyncs(ResyncReason reason) => Sum(s => s.Resyncs(reason));
        yield return $"game data: {N(Sum(s => s.Segments))} segments, {N(Sum(s => s.Gaps))} gaps, {N(Sum(s => s.Duplicates))} duplicates, waiting now {N(Sum(s => s.WaitingSegments))} segments ({N(Sum(s => s.WaitingBytes))} bytes)";
        yield return $"resyncs: {N(Sum(s => s.AllResyncs))} (lost {N(Resyncs(ResyncReason.Lost))}, unreadable {N(Resyncs(ResyncReason.Unreadable))}, conflicting {N(Resyncs(ResyncReason.Conflict))}, too much waiting {N(Resyncs(ResyncReason.Overflow))}), connections given up {N(Sum(s => s.Blocked))}";
        yield return $"frames: {N(Sum(s => s.Frames))} read, {N(Sum(s => s.Refused))} refused, last one {(frame is { } ago ? Ago(ago) : "never")}";
    }
    private static string Ago(TimeSpan ago) => ago.TotalSeconds < 120 ? $"{(long)ago.TotalSeconds} s ago" : ago.TotalMinutes < 120 ? $"{(long)ago.TotalMinutes} min ago" : $"{(long)ago.TotalHours} h ago";
}
