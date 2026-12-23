namespace Odyle.Core;
// The game's connections as the operating system's tables list them, one table per address family (IPv4,
// IPv6). A table that could not be read says nothing about its connections (#134): they stay as the last look
// that worked had them, for at most `trust`. A connection keeps its owner until a new handshake, and that is
// looked up on its own, so what is read meanwhile is still the game's; a connection nobody listed yet waits
// for a look that works. Clients: how many game processes own them; more than one is two clients on this PC,
// also when one of the tables fails.
public sealed class KnownConnections(TimeSpan trust)
{
    private sealed class Family { public (TcpFlow Flow, int Owner)[] Rows = []; public DateTimeOffset At = DateTimeOffset.MinValue; }
    private readonly Family[] families = [new(), new()];
    public TcpFlow[] Flows { get; private set; } = [];
    public int Clients { get; private set; }
    // One look: the rows of each family's table, null for one that could not be read.
    public void Look(DateTimeOffset now, (TcpFlow Flow, int Owner)[]? ipv4, (TcpFlow Flow, int Owner)[]? ipv6)
    {
        foreach (var (family, rows) in new[] { (families[0], ipv4), (families[1], ipv6) })
        {
            if (rows is not null) { family.Rows = rows; family.At = now; }
            else if (now - family.At > trust) family.Rows = [];
        }
        var all = families.SelectMany(f => f.Rows).ToArray();
        Flows = all.Select(r => r.Flow).Distinct().ToArray(); Clients = all.Select(r => r.Owner).Distinct().Count();
    }
}
// Which capture interface decodes each game connection (#5). A connection can reach this PC on
// more than one Npcap interface (a virtual switch, a bridge), and each interface used to decode it
// on its own. The first interface to deliver a segment of a connection now owns it; the others skip
// it, so it is decoded once. An owner that delivered nothing for `quiet` gives it up to the next
// interface that does (an adapter that went away), and connections the game no longer has, or that
// a stopped interface owned, are forgotten. Capture workers call it from their own threads.
public sealed class FlowOwners(TimeSpan quiet)
{
    private readonly Dictionary<TcpFlow, (string Owner, DateTimeOffset At)> owners = new();
    private readonly object gate = new();
    // Whether `worker` decodes this segment of `flow`, received at `now`.
    public bool Claim(TcpFlow flow, string worker, DateTimeOffset now)
    {
        lock (gate)
        {
            if (owners.TryGetValue(flow, out var current) && current.Owner != worker && now - current.At <= quiet) return false;
            owners[flow] = (worker, now); return true;
        }
    }
    // The connections the game still has; the others are forgotten.
    public void Keep(IReadOnlyCollection<TcpFlow> live)
    {
        lock (gate) foreach (var gone in owners.Keys.Where(flow => !live.Contains(flow)).ToArray()) owners.Remove(gone);
    }
    // A stopped interface gives up its connections at once.
    public void Release(string worker)
    {
        lock (gate) foreach (var flow in owners.Where(o => o.Value.Owner == worker).Select(o => o.Key).ToArray()) owners.Remove(flow);
    }
    public string? OwnerOf(TcpFlow flow) { lock (gate) return owners.TryGetValue(flow, out var current) ? current.Owner : null; }
}
