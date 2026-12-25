using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using Odyle.Core;
using static Odyle.Core.Localizer;

namespace Odyle.Reader;

// Passive capture of the game's incoming traffic through Npcap. A supervisor keeps one
// worker per capture interface, each on its own thread that waits in Npcap until a packet
// arrives or the 200 ms read timeout passes: a worker that stops (adapter reset or removed, capture
// broken) is opened again after a short delay that grows while it keeps failing, the
// interface list is scanned again every 30 seconds for new adapters (VPN, accelerator,
// a reset network card), and everything restarts after the PC resumes from sleep. The
// status is the capture's as a whole: Problem only while no interface can capture. When
// AION2 runs but its connection does not show up, the waiting line says why if it can.
public sealed class PacketCapture : IAsyncDisposable
{
    private readonly CancellationTokenSource cancellation = new();
    private Task supervisor = Task.CompletedTask;
    public event Action<CaptureStatus, string>? Status;
    public event Action<PacketCandidate>? Candidate;
    public event Action<ulong>? CharacterChanged;
    public event Action<GameIdentity>? IdentityObserved;
    public event Action? SnapshotWithoutOdyle;
    public event Action<ushort, int>? FrameObserved;
    public event Action<OdyleUpdateObservation>? UpdateObserved;
    public event Action<OdyleFrameLayout>? LayoutObserved;
    public event Action<OdyleSnapshotObservation>? SnapshotObserved;
    // The own character's key counts (GameKeys), from the same stat frames as Odyle.
    public event Action<KeysObservation>? KeysObserved;
    // The game account's timed benefits at a login (GameMembership), the membership's end among them.
    public event Action<MembershipObservation>? MembershipObserved;
    public event Action<GameLocation>? LocationObserved;
    public event Action<GameGroupEvent>? GroupObserved;
    public event Action<IReadOnlyList<string>>? TeammatesObserved;
    // PvP stats (GamePvp): frames of other players, kill credits and hits are read only while
    // ReadPvp is on (the account's opt-in, or the patch-day trace); off, the decoders skip them.
    public event Action<PvpEvent>? PvpObserved;
    public event Action<PvpRead>? PvpFrameObserved;
    private volatile bool readPvp;
    public bool ReadPvp { get => readPvp; set => readPvp = value; }
    // What each interface counts for Copy diagnostics, in the order they were found; kept while it is opened again.
    private readonly List<(string Name, AdapterCounters Counters)> counters = [];
    public IReadOnlyList<AdapterCounters> Counters { get { lock (counters) return counters.Select(c => c.Counters).ToArray(); } }
    internal AdapterCounters CountersOf(string name)
    {
        lock (counters)
        {
            foreach (var (known, kept) in counters) if (known == name) return kept;
            var added = new AdapterCounters("unnamed"); counters.Add((name, added)); return added;
        }
    }
    // What the capture found at its last look, once a second, for the steps in Settings (ReaderWatch): the interfaces being
    // read, whether all failed, whether the one that delivered the game's data last is not read now, and the game's connection.
    internal sealed record Found(int Capturing = 0, bool Broken = false, bool GameAdapterDown = false, bool Connected = false, MissingConnection? Missing = null);
    private volatile Found looked = new();
    internal Found Looked { get => looked; set => looked = value; }
    private volatile string gameAdapter = "";
    private long receivedPackets, gameBytes;
    public long ReceivedPackets => Interlocked.Read(ref receivedPackets);
    // Payload bytes that reached a decoder; blocked or unknown connections add nothing.
    public long GameBytes => Interlocked.Read(ref gameBytes);
    private sealed class Worker
    {
        public Task Task = Task.CompletedTask;
        public CancellationTokenSource? Stop;
        public volatile bool Capturing;
        public bool Unsupported;
        public int Failures;
        public bool Announced;
        public DateTimeOffset RetryAt, OpenedAt;
    }
    private readonly Dictionary<string, Worker> workers = new();
    private volatile bool restart, subscribed;
    private bool? reportedConnected;
    private int reportedCapturing = -1;
    [StructLayout(LayoutKind.Sequential)] private struct Device { public IntPtr Next, Name, Description, Addresses; public uint Flags; }
    [StructLayout(LayoutKind.Sequential)] private struct Filter { public uint Length; public IntPtr Instructions; }
    // pcap_stat: its first three numbers are all that pcap_stats fills in here; the rest is room for the fields newer headers add.
    [StructLayout(LayoutKind.Sequential)] private struct Stats { public uint Received, Dropped, InterfaceDropped, Room1, Room2, Room3, Room4, Room5; }
    static PacketCapture()
    {
        NativeLibrary.SetDllImportResolver(typeof(PacketCapture).Assembly, (name, _, _) =>
        {
            if (name != "wpcap") return IntPtr.Zero;
            var path = Path.Combine(Environment.SystemDirectory, "Npcap", "wpcap.dll");
            if (!File.Exists(path)) throw new DllNotFoundException(T("Install Npcap from npcap.com before starting the packet reader."));
            var handle = LoadLibraryEx(path, IntPtr.Zero, 0x1100);
            if (handle == IntPtr.Zero) throw new DllNotFoundException(T("Npcap could not load. Check its installation and CPU architecture."));
            return handle;
        });
    }
    // The signatures Npcap has always been called with: other string marshalling would change what reaches it.
#pragma warning disable CA2101, CA1838
    [DllImport("kernel32", CharSet = CharSet.Unicode, EntryPoint = "LoadLibraryExW")] private static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);
    [DllImport("wpcap", CallingConvention = CallingConvention.Cdecl)] private static extern int pcap_findalldevs(out IntPtr devices, StringBuilder error);
    [DllImport("wpcap", CallingConvention = CallingConvention.Cdecl)] private static extern void pcap_freealldevs(IntPtr devices);
    [DllImport("wpcap", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)] private static extern IntPtr pcap_open_live(string name, int snaplen, int promiscuous, int timeout, StringBuilder error);
    [DllImport("wpcap", CallingConvention = CallingConvention.Cdecl)] private static extern void pcap_close(IntPtr handle);
    [DllImport("wpcap", CallingConvention = CallingConvention.Cdecl)] private static extern int pcap_next_ex(IntPtr handle, out IntPtr header, out IntPtr bytes);
    [DllImport("wpcap", CallingConvention = CallingConvention.Cdecl)] private static extern int pcap_stats(IntPtr handle, ref Stats stats);
    [DllImport("wpcap", CallingConvention = CallingConvention.Cdecl)] private static extern int pcap_datalink(IntPtr handle);
    [DllImport("wpcap", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)] private static extern int pcap_compile(IntPtr handle, out Filter filter, string expression, int optimize, uint netmask);
    [DllImport("wpcap", CallingConvention = CallingConvention.Cdecl)] private static extern int pcap_setfilter(IntPtr handle, ref Filter filter);
    [DllImport("wpcap", CallingConvention = CallingConvention.Cdecl)] private static extern void pcap_freecode(ref Filter filter);
#pragma warning restore CA2101, CA1838

    // Fails at once without Npcap or without any interface, so the window can say so;
    // after that the supervisor only adds, re-opens and restarts.
    public void Start()
    {
        var names = Interfaces();
        if (names.Count == 0) throw new InvalidOperationException(T("No Npcap capture interfaces available."));
        Log.Info($"Capture starts on {names.Count} Npcap interface(s).");
        SystemEvents.PowerModeChanged += PowerChanged; subscribed = true;
        supervisor = Task.Run(() => SuperviseAsync(names));
    }
    private void PowerChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.Resume) return;
        Log.Info("The PC resumed from sleep; the capture restarts."); restart = true;
    }
    private List<string> Interfaces()
    {
        var devices = Devices();
        foreach (var (name, description) in devices) CountersOf(name).Description = Label(description);
        return devices.Select(d => d.Name).ToList();
    }
    private static string Label(string? description) => description is { Length: > 0 } text ? text : "unnamed";
    // The capture interfaces Npcap lists, by description, for Copy diagnostics.
    public static string[] Adapters() => Devices().Select(d => Label(d.Description)).ToArray();
    private static List<(string Name, string? Description)> Devices()
    {
        var error = new StringBuilder(256);
        if (pcap_findalldevs(out var list, error) != 0) throw new InvalidOperationException(T("Npcap device discovery failed. Check capture permissions."));
        var devices = new List<(string, string?)>();
        try { for (var p = list; p != IntPtr.Zero; ) { var device = Marshal.PtrToStructure<Device>(p); var name = Marshal.PtrToStringAnsi(device.Name); if (name is not null) devices.Add((name, Marshal.PtrToStringAnsi(device.Description))); p = device.Next; } }
        finally { if (list != IntPtr.Zero) pcap_freealldevs(list); }
        return devices;
    }
    private async Task SuperviseAsync(List<string> names)
    {
        var token = cancellation.Token; var scanAt = DateTimeOffset.UtcNow.AddSeconds(30);
        try
        {
            while (!token.IsCancellationRequested)
            {
                var now = DateTimeOffset.UtcNow;
                if (restart) { restart = false; await StopWorkersAsync(); ForgetFlows(); scanAt = now; }
                if (now >= scanAt)
                {
                    scanAt = now.AddSeconds(30);
                    try { var found = Interfaces(); foreach (var added in found.Except(names)) Log.Info("New capture interface " + added + "."); names = found; }
                    catch (Exception error) when (error is InvalidOperationException or DllNotFoundException) { Log.Warn("Interface scan failed: " + error.Message); }
                }
                foreach (var name in names) Ensure(name, now);
                Report();
                Look();
                await Task.Delay(1000, token);
            }
        }
        catch (OperationCanceledException) { }
        finally { await StopWorkersAsync(); }
    }
    // Opens an interface that has no worker yet, or again once its retry time has come.
    private void Ensure(string name, DateTimeOffset now)
    {
        if (!workers.TryGetValue(name, out var worker)) workers[name] = worker = new Worker();
        else if (!worker.Task.IsCompleted || worker.Unsupported || now < worker.RetryAt) return;
        worker.Stop?.Dispose(); worker.Stop = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token);
        var stop = worker.Stop.Token; var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        worker.Task = done.Task;
        // A dedicated thread, not the thread pool: it spends its life waiting in pcap_next_ex. It
        // sees a stop within the read timeout, and its task completes once the handle is closed.
        // As a background thread it never keeps the process alive.
        var thread = new Thread(() =>
        {
            try { Receive(name, worker, stop); }
            catch (Exception failure) { Log.Warn($"Capture interface {name} failed: {failure.Message}"); }
            finally { done.TrySetResult(); }
        }) { IsBackground = true, Name = "Odyle capture" };
        thread.Start();
    }
    private async Task StopWorkersAsync()
    {
        foreach (var worker in workers.Values) worker.Stop?.Cancel();
        await Task.WhenAll(workers.Values.Select(w => w.Task));
        foreach (var worker in workers.Values) worker.Stop?.Dispose();
        workers.Clear(); reportedCapturing = -1; reportedConnected = null; reportedTwoClients = false;
    }
    // A VPN or Bluetooth adapter that cannot be opened is normal: Problem only while no
    // interface captures at all once every one has tried. Otherwise one line says whether
    // the game is connected.
    private void Report()
    {
        var capturing = workers.Values.Count(w => w.Capturing);
        if (capturing == 0)
        {
            if (reportedCapturing != 0 && workers.Count > 0 && workers.Values.All(w => w.Task.IsCompleted))
            {
                reportedCapturing = 0; reportedConnected = null; Log.Warn("No capture interface works; retrying.");
                Status?.Invoke(CaptureStatus.Problem, T("No network interface can capture packets · check Npcap and its permissions. Retrying…"));
            }
            return;
        }
        if (reportedCapturing == 0) Log.Info($"Capturing again on {capturing} interface(s).");
        reportedCapturing = capturing;
        var connected = CurrentFlows(immediate: false).Length > 0; var now = DateTimeOffset.UtcNow;
        // Two game clients on this PC: their characters' messages would mix, so nothing is read
        // until one of them closes; the next report then starts over like a new connection.
        int clients; lock (flowsLock) clients = knownClients;
        if (clients > 1 != reportedTwoClients)
        {
            reportedTwoClients = clients > 1; reportedConnected = null;
            if (reportedTwoClients)
            {
                Log.Warn($"{clients} game clients are connected; reading pauses until one closes.");
                Status?.Invoke(CaptureStatus.TwoClients, T("Two game clients are running · Odyle reads one at a time. Close one to read again."));
                return;
            }
        }
        if (reportedTwoClients) return;
        if (connected != reportedConnected)
        {
            reportedConnected = connected; explainAt = now + ExplainAfter; explained = null; missing = null; explainEvery = ExplainFirst;
            if (connected) Status?.Invoke(CaptureStatus.Listening, T("Listening to AION2 · waiting for the Odyle snapshot."));
            else Status?.Invoke(CaptureStatus.Waiting, T("Waiting for the AION2 game connection…"));
            return;
        }
        // About a minute without the game's connection while AION2 runs: the connection table
        // may say why (an accelerator, other ports). Looking lists every process, so it is
        // done again after 15 seconds, then less often while the answer stays the same: after
        // 30 s, then every minute, so a reason still shows within a minute of the game starting.
        // Another answer, or the connection coming or going, starts over at 15 seconds.
        if (connected || now < explainAt) return;
        missing = ExplainMissingConnection(); var reason = missing.Text;
        explainEvery = reason == explained ? TimeSpan.FromTicks(Math.Min(explainEvery.Ticks * 2, ExplainAtMost.Ticks)) : ExplainFirst;
        explainAt = now + explainEvery;
        if (reason == explained) return;
        explained = reason;
        Status?.Invoke(CaptureStatus.Waiting, reason ?? T("Waiting for the AION2 game connection…"));
    }
    private void Look()
    {
        var capturing = workers.Values.Count(w => w.Capturing); var connected = capturing > 0 && CurrentFlows(immediate: false).Length > 0;
        looked = new(capturing, reportedCapturing == 0, gameAdapter is { Length: > 0 } last && !(workers.TryGetValue(last, out var worker) && worker.Capturing), connected, connected ? null : missing);
    }
    private static readonly TimeSpan ExplainAfter = TimeSpan.FromMinutes(1), ExplainFirst = TimeSpan.FromSeconds(15), ExplainAtMost = TimeSpan.FromMinutes(1);
    private TimeSpan explainEvery = ExplainFirst;
    private DateTimeOffset explainAt;
    private string? explained;
    // Why the connection is missing, as last explained (Looked).
    private MissingConnection? missing;
    // Unknown while no AION2 process runs; without a text when the table does not say (GameConnection.Look). A
    // failed look is no reason to stop the capture.
    private static MissingConnection ExplainMissingConnection()
    {
        try
        {
            var games = GameProcesses();
            return games.Count == 0 ? MissingConnection.Unknown : GameConnection.Look(GameConnections(games));
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or UnauthorizedAccessException) { return MissingConnection.Unknown; }
    }
    private static HashSet<int> GameProcesses()
    {
        var games = new HashSet<int>();
        foreach (var process in Process.GetProcesses())
            using (process) { try { if (GameConnection.IsGameProcess(process.ProcessName)) games.Add(process.Id); } catch (InvalidOperationException) { } }
        return games;
    }
    // Whether the game runs, by its process's name: for a reader without a capture that would see its connection.
    public static bool GameRunning()
    {
        try { return GameProcesses().Count > 0; }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or UnauthorizedAccessException) { return false; }
    }
    // The game's connections, shared by every capture worker: refreshed every two
    // seconds, or at once when a packet arrives on an unknown flow (at most ten
    // times a second, a SYN-ACK always), instead of each worker enumerating processes on its own.
    private readonly object flowsLock = new();
    private readonly KnownConnections known = new(TimeSpan.FromSeconds(10));
    private TcpFlow[] knownFlows = Array.Empty<TcpFlow>();
    // How many game processes own those connections: more than one is two clients on this PC.
    private int knownClients;
    // How the tables are read and a process is named; the checks answer like Windows.
    internal ConnectionTable.Source ReadTable = ConnectionTable.Windows;
    internal Func<int, string> NameOf = ProcessName;
    // The last failure of each table, logged once until it can be read again.
    private readonly uint[] tableErrors = new uint[2];
    private volatile bool reportedTwoClients;
    // Two game clients run on this PC (the last report): nothing may be read until one closes.
    internal bool TwoClients { get => reportedTwoClients; set => reportedTwoClients = value; }
    private DateTimeOffset knownFlowsAt = DateTimeOffset.MinValue;
    // A connection's SYN-ACK always gets its own look: the table read just before it may predate
    // the connection, and without the SYN-ACK the connection would be joined midstream and its
    // login snapshot lost. Only the capture filter's game-port packets get here, and at most
    // OpeningLooks a second, so a flood of SYN-ACKs cannot keep the table reads going.
    private const int OpeningLooks = 20;
    private DateTimeOffset openingLooksSince = DateTimeOffset.MinValue;
    private int openingLooks;
    private void ForgetFlows() { lock (flowsLock) knownFlowsAt = DateTimeOffset.MinValue; }
    private TcpFlow[] CurrentFlows(bool immediate, bool opening = false)
    {
        lock (flowsLock)
        {
            var now = DateTimeOffset.UtcNow;
            if (now - knownFlowsAt < (immediate ? TimeSpan.FromMilliseconds(100) : TimeSpan.FromSeconds(2)))
            {
                if (!opening) return knownFlows;
                if (now - openingLooksSince >= TimeSpan.FromSeconds(1)) { openingLooksSince = now; openingLooks = 0; }
                if (openingLooks >= OpeningLooks) return knownFlows;
                openingLooks++;
            }
            var names = new Dictionary<int, string>();
            known.Look(now, GameRowsIPv4(names), GameRowsIPv6(names));
            knownFlows = known.Flows; knownClients = known.Clients; knownFlowsAt = now; return knownFlows;
        }
    }
    private static string ProcessName(int pid)
    {
        try { using var process = Process.GetProcessById(pid); return process.ProcessName; } catch { return "process " + pid; }
    }
    private static string Named(int pid, Dictionary<int, string> cache, Func<int, string> nameOf) => cache.TryGetValue(pid, out var name) ? name : cache[pid] = nameOf(pid);
    private static byte[] Address(IntPtr row, int offset, int length = 16) { var bytes = new byte[length]; Marshal.Copy(IntPtr.Add(row, offset), bytes, 0, length); return bytes; }
    private static ushort PortAt(IntPtr row, int offset) => (ushort)((Marshal.ReadByte(row, offset) << 8) | Marshal.ReadByte(row, offset + 1));
    // The rows of a table that was read, or null: a failed look is no answer (KnownConnections).
    private (TcpFlow Flow, int Owner)[]? Rows(int index, uint error, List<(TcpFlow Flow, int Owner)> rows)
    {
        if (error != tableErrors[index])
        {
            var table = index == 0 ? "IPv4" : "IPv6"; tableErrors[index] = error;
            if (error == 0) Log.Info($"The {table} connection table can be read again.");
            else Log.Warn($"The {table} connection table could not be read (error {error}); the connections it listed last are kept for a moment.");
        }
        return error == 0 ? rows.ToArray() : null;
    }
    private (TcpFlow Flow, int Owner)[]? GameRowsIPv4(Dictionary<int, string> processes)
    {
        var result = new List<(TcpFlow Flow, int Owner)>();
        return Rows(0, ConnectionTable.Read(ReadTable, 2, 24, row =>
        {
            // Only live connections to the game port are checked against their owning
            // process; the game's HTTPS/login connections and every other program need
            // no process lookup at all. Live is SYN_SENT (3, where a connection is when its
            // SYN-ACK arrives), SYN_RCVD (4) or ESTABLISHED (5).
            if (result.Count >= 32 || PortAt(row, 16) != GameConnection.Port || Marshal.ReadInt32(row) is not (3 or 4 or 5)) return;
            var owner = Marshal.ReadInt32(row, 20);
            if (!GameConnection.IsGameProcess(Named(owner, processes, NameOf))) return;
            result.Add((new(FlowAddress.FromIPv4(Address(row, 4, 4)), PortAt(row, 8), FlowAddress.FromIPv4(Address(row, 12, 4)), PortAt(row, 16)), owner));
        }), result);
    }
    // The IPv6 table: connections over IPv6, and dual-mode sockets to an IPv4 server, listed
    // with IPv4-mapped addresses (::ffff:a.b.c.d). FlowAddress keeps IPv4 in that mapped form,
    // so such a row matches the connection's IPv4 packets.
    private (TcpFlow Flow, int Owner)[]? GameRowsIPv6(Dictionary<int, string> processes)
    {
        var result = new List<(TcpFlow Flow, int Owner)>();
        return Rows(1, ConnectionTable.Read(ReadTable, 23, 56, row =>
        {
            if (result.Count >= 32 || PortAt(row, 44) != GameConnection.Port || Marshal.ReadInt32(row, 48) is not (3 or 4 or 5)) return;
            var owner = Marshal.ReadInt32(row, 52);
            if (!GameConnection.IsGameProcess(Named(owner, processes, NameOf))) return;
            result.Add((new(FlowAddress.FromIPv6(Address(row, 0)), PortAt(row, 20), FlowAddress.FromIPv6(Address(row, 24)), PortAt(row, 44)), owner));
        }), result);
    }
    // What GameConnection.Explain needs: the live connections of the game's processes and every
    // live connection to the game port, over IPv4 and IPv6, with their owning process.
    private static List<TcpConnection> GameConnections(HashSet<int> games)
    {
        var result = new List<TcpConnection>(); var processes = new Dictionary<int, string>();
        void Add(IntPtr row, int state, int pid, int port, bool ipv6)
        {
            // An IPv4-mapped row of the IPv6 table is an IPv4 connection.
            if (ipv6 && GameConnection.MappedIPv4(Address(row, 24)) is not null) ipv6 = false;
            if (result.Count >= 64 || Marshal.ReadInt32(row, state) is not (3 or 4 or 5)) return;
            var owner = Marshal.ReadInt32(row, pid); var remote = PortAt(row, port); var game = games.Contains(owner);
            if (game || remote == GameConnection.Port) result.Add(new(game, Named(owner, processes, ProcessName), remote, ipv6));
        }
        _ = ConnectionTable.Read(ConnectionTable.Windows, 2, 24, row => Add(row, 0, 20, 16, false));
        _ = ConnectionTable.Read(ConnectionTable.Windows, 23, 56, row => Add(row, 48, 52, 44, true));
        return result;
    }
    private void Attach(OdyleDecoder decoder)
    {
        decoder.Candidate += c => Candidate?.Invoke(c); decoder.CharacterChanged += id => CharacterChanged?.Invoke(id); decoder.FrameObserved += (opcode, size) => FrameObserved?.Invoke(opcode, size);
        decoder.UpdateObserved += value => UpdateObserved?.Invoke(value); decoder.LayoutObserved += value => LayoutObserved?.Invoke(value); decoder.IdentityObserved += value => IdentityObserved?.Invoke(value);
        decoder.SnapshotObserved += value => SnapshotObserved?.Invoke(value); decoder.SnapshotWithoutOdyle += () => SnapshotWithoutOdyle?.Invoke();
        decoder.LocationObserved += value => LocationObserved?.Invoke(value); decoder.GroupObserved += value => GroupObserved?.Invoke(value);
        decoder.TeammatesObserved += value => TeammatesObserved?.Invoke(value); decoder.KeysObserved += value => KeysObserved?.Invoke(value);
        decoder.MembershipObserved += value => MembershipObserved?.Invoke(value);
        decoder.ReadPvp = () => readPvp; decoder.PvpObserved += value => PvpObserved?.Invoke(value); decoder.PvpFrameObserved += value => PvpFrameObserved?.Invoke(value);
    }
    // The game server's packets, over IPv4 and IPv6. The port test of a BPF filter reads the TCP
    // header right after the fixed IPv6 header, so IPv6 packets whose TCP header follows extension
    // headers (hop-by-hop 0, routing 43, fragment 44, authentication 51, destination options 60) pass
    // as well; TcpPacket and the port check in Receive sort them out, and such packets are rare.
    private const string GamePortFilter = "tcp and src port 13328";
    private const string GameFilter = "(" + GamePortFilter + ") or (ip6 and (ip6[6] == 0 or ip6[6] == 43 or ip6[6] == 44 or ip6[6] == 51 or ip6[6] == 60))";
    private volatile bool filterRefused;
    private static bool SetFilter(IntPtr handle, string expression)
    {
        if (pcap_compile(handle, out var filter, expression, 1, uint.MaxValue) != 0) return false;
        try { return pcap_setfilter(handle, ref filter) == 0; }
        finally { pcap_freecode(ref filter); }
    }
    // Each game connection is decoded on one interface only, the first to deliver it (FlowOwners).
    private readonly FlowOwners owners = new(TimeSpan.FromSeconds(10));
    private void Receive(string name, Worker worker, CancellationToken token)
    {
        var error = new StringBuilder(256); var handle = pcap_open_live(name, 65536, 0, 200, error);
        worker.OpenedAt = DateTimeOffset.UtcNow;
        if (handle == IntPtr.Zero) { Stopped(name, worker, token, "cannot be opened: " + error); return; }
        var counted = CountersOf(name); counted.HandleOpened();
        // What Npcap counted on this handle so far; a handle without statistics adds nothing, so they stay "not available".
        void Count() { var stats = new Stats(); if (pcap_stats(handle, ref stats) == 0) counted.Counted(stats.Received, stats.Dropped); }
        var streams = new GameStreams(Attach, (kind, message) => Status?.Invoke(kind, message), counted.Streams);
        var flows = Array.Empty<TcpFlow>(); var nextRefresh = DateTimeOffset.MinValue; var reason = ""; var packet = new byte[65536];
        try
        {
            var linkType = pcap_datalink(handle);
            if (!TcpPacket.IsSupportedLink(linkType)) { worker.Unsupported = true; return; }
            // Keep discovery open across reconnects. Every packet must still match a
            // connection owned by AION2 before decoding. Should Npcap refuse the filter with
            // IPv6 extension headers, the game-port filter alone still reads IPv4 and plain IPv6.
            if (!SetFilter(handle, GameFilter))
            {
                if (!SetFilter(handle, GamePortFilter)) throw new InvalidOperationException("Unable to configure game-only capture filter.");
                if (!filterRefused) { filterRefused = true; Log.Warn("Npcap refused the capture filter for IPv6 extension headers; IPv6 packets that carry them are not read."); }
            }
            worker.Capturing = true; counted.Capturing();
            if (worker.Announced) { worker.Announced = false; Log.Info($"Capture interface {name} works again."); }
            while (!token.IsCancellationRequested)
            {
                if (DateTimeOffset.UtcNow >= nextRefresh) { nextRefresh = DateTimeOffset.UtcNow.AddSeconds(2); flows = CurrentFlows(immediate: false); owners.Keep(flows); streams.Maintain(flows, DateTimeOffset.UtcNow); Count(); }
                // Blocking: 0 means the read timeout passed without a packet, so the loop still sees
                // a stop and refreshes the connections while nothing arrives. An adapter that answers
                // 0 at once instead of waiting would spin a core, so such an answer waits 50 ms.
                var asked = Environment.TickCount64;
                var received = pcap_next_ex(handle, out var header, out var pointer);
                if (received == 0) { if (Environment.TickCount64 - asked < 20) Thread.Sleep(50); continue; }
                if (received < 0) throw new InvalidOperationException("Packet capture disconnected.");
                Interlocked.Increment(ref receivedPackets); counted.Packets++;
                var length = Marshal.ReadInt32(header, 8);
                if (length < 1 || length > 65536 || length != Marshal.ReadInt32(header, 12)) continue;
                // One buffer per worker for every packet: the reassembly and the decoder copy what they keep.
                Marshal.Copy(pointer, packet, 0, length);
                try
                {
                    if (!TcpPacket.TryParse(packet.AsSpan(0, length), linkType, out var segment)) continue;
                    var flow = segment.Flow;
                    // The filter cannot see the port of an IPv6 packet with extension headers.
                    if (flow.RemotePort != GameConnection.Port) continue;
                    // A connection that is being read and just left the table is closing: its last packets still count.
                    if (!flows.Contains(flow) && ((segment.Flags & 2) != 0 || !streams.Holds(flow))) { flows = CurrentFlows(immediate: true, opening: (segment.Flags & 2) != 0); if (!flows.Contains(flow)) continue; }
                    if (!owners.Claim(flow, name, DateTimeOffset.UtcNow)) continue;
                    var decoded = streams.Feed(flow, segment.Sequence, segment.Flags, packet.AsSpan(segment.PayloadOffset, segment.PayloadLength));
                    if (decoded > 0) { Interlocked.Add(ref gameBytes, decoded); if (!ReferenceEquals(gameAdapter, name)) gameAdapter = name; }
                }
                finally { packet.AsSpan(0, length).Clear(); }
            }
        }
        catch (Exception failure) { reason = failure.Message; }
        finally { worker.Capturing = false; owners.Release(name); Count(); counted.Streams.Closed(); pcap_close(handle); if (!worker.Unsupported) Stopped(name, worker, token, reason); }
    }
    // A worker that ended without being asked to is opened again after 5 s, then 10, 20,
    // 40 and at most 60 seconds while it keeps failing; a minute of capturing resets that.
    // Only the first failure of a series is logged.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1068", Justification = "A private helper; its parameters follow the capture loop that calls it.")]
    private static void Stopped(string name, Worker worker, CancellationToken token, string reason)
    {
        if (token.IsCancellationRequested) return;
        var now = DateTimeOffset.UtcNow;
        if (now - worker.OpenedAt > TimeSpan.FromMinutes(1)) worker.Failures = 0;
        worker.Failures++; worker.RetryAt = now.AddSeconds(Math.Min(60, 5 << Math.Min(worker.Failures - 1, 4)));
        if (worker.Failures == 1) { worker.Announced = true; Log.Warn($"Capture interface {name} stopped{(reason.Length > 0 ? ": " + reason : "")}; it is opened again shortly."); }
    }
    public async ValueTask DisposeAsync()
    {
        if (subscribed) SystemEvents.PowerModeChanged -= PowerChanged;
        cancellation.Cancel(); await supervisor; cancellation.Dispose();
    }
}
