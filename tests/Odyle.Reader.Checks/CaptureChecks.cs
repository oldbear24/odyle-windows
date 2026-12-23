using System.Buffers.Binary;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Threading;
using Odyle.Core;
using Odyle.Reader;

// The capture's side of a game connection (#134): the operating system's connection table when it grows, fails or
// lists nothing, two game clients, and what the last packets bring once the game closed. Nothing is captured.
static partial class ReaderChecks
{
    // The connection table as Windows hands it out, with a game process 7 (and 8) and another program 9.
    static void ConnectionTableScenario()
    {
        Check(ConnectionTable.Read(ConnectionTable.Windows, 2, 24, _ => { }) == 0 && ConnectionTable.Read(ConnectionTable.Windows, 23, 56, _ => { }) == 0, "Windows' own tables can be read");
        static byte[] Four(ushort local, int pid, int state = 5)
        {
            var row = new byte[24]; BitConverter.TryWriteBytes(row, state); IPAddress.Parse("10.0.0.2").GetAddressBytes().CopyTo(row, 4); BinaryPrimitives.WriteUInt16BigEndian(row.AsSpan(8), local);
            IPAddress.Parse("203.0.113.5").GetAddressBytes().CopyTo(row, 12); BinaryPrimitives.WriteUInt16BigEndian(row.AsSpan(16), 13328); BitConverter.TryWriteBytes(row.AsSpan(20), pid); return row;
        }
        static byte[] Six(ushort local, int pid, int state = 5)
        {
            var row = new byte[56]; IPAddress.Parse("2001:db8::2").GetAddressBytes().CopyTo(row, 0); BinaryPrimitives.WriteUInt16BigEndian(row.AsSpan(20), local);
            IPAddress.Parse("2001:db8:ffff::5").GetAddressBytes().CopyTo(row, 24); BinaryPrimitives.WriteUInt16BigEndian(row.AsSpan(44), 13328); BitConverter.TryWriteBytes(row.AsSpan(48), state); BitConverter.TryWriteBytes(row.AsSpan(52), pid); return row;
        }
        byte[][] ipv4 = [], ipv6 = []; uint fails4 = 0, fails6 = 0; var grows = 0; var calls = 0;
        uint Table(IntPtr table, ref int size, int family)
        {
            calls++; var rows = family == 2 ? ipv4 : ipv6; var error = family == 2 ? fails4 : fails6;
            if (error != 0) return error;
            // Connections that open between the question for the size and the read.
            if (table != IntPtr.Zero && grows > 0) { grows--; size += 24 * 40; return ConnectionTable.InsufficientBuffer; }
            byte[] all = [.. BitConverter.GetBytes(rows.Length), .. rows.SelectMany(r => r)];
            if (size < all.Length) { size = all.Length; return ConnectionTable.InsufficientBuffer; }
            Marshal.Copy(all, 0, table, all.Length); return 0;
        }
        var capture = new PacketCapture { ReadTable = Table, NameOf = pid => pid is 7 or 8 ? "AION2" : "browser" }; const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var lookedAt = typeof(PacketCapture).GetField("knownFlowsAt", flags)!; var clients = typeof(PacketCapture).GetField("knownClients", flags)!; var current = typeof(PacketCapture).GetMethod("CurrentFlows", flags)!;
        string Look() { lookedAt.SetValue(capture, DateTimeOffset.MinValue); return string.Join(",", ((TcpFlow[])current.Invoke(capture, [false, false])!).Select(f => f.LocalPort)) + " of " + clients.GetValue(capture); }
        Check(Look() == " of 0", "no connections: " + Look());
        ipv4 = [Four(50001, 7), Four(50002, 9), Four(50003, 7, state: 8)]; ipv6 = [Six(50004, 9), Six(50005, 7)];
        Check(Look() == "50001,50005 of 1", "the game's open connections of both tables: " + Look());
        grows = 3; Check(Look() == "50001,50005 of 1" && grows == 0, "a table that grows while it is read is read again");
        grows = int.MaxValue; calls = 0; Check(Look() == "50001,50005 of 1" && calls <= 12, $"one that never stops growing is given up after a few tries ({calls} calls), and the connections stay"); grows = 0;
        fails4 = 5; ipv6 = [Six(50005, 7), Six(50006, 7)]; Check(Look() == "50001,50005,50006 of 1", "without the IPv4 table its connection stays, and IPv6 goes on: " + Look());
        fails4 = 0; fails6 = 1450; ipv4 = []; Check(Look() == "50005,50006 of 1", "a closed IPv4 connection goes while the IPv6 table fails: " + Look());
        ipv4 = [Four(50007, 8)]; Check(Look() == "50007,50005,50006 of 2", "a second client is noticed meanwhile: " + Look());
        fails6 = 0; ipv6 = []; Check(Look() == "50007 of 1", "the table is back and says they closed: " + Look());
        var log = System.IO.File.ReadAllText(Log.FilePath);
        Check(log.Contains("The IPv4 connection table could not be read (error 5)") && log.Contains("The IPv4 connection table can be read again.") && log.Contains("The IPv6 connection table could not be read (error 1450)"), "the log names the table, once per failure");
        // A table that claims more rows than it holds hands out none.
        var rows = 0; uint Damaged(IntPtr table, ref int size, int family) { if (size < 100) { size = 100; return ConnectionTable.InsufficientBuffer; } Marshal.WriteInt32(table, 100000); return 0; }
        Check(ConnectionTable.Read(Damaged, 2, 24, _ => rows++) == ConnectionTable.InvalidData && rows == 0, "a damaged table is not read");
    }
    // The reader as it starts, with its capture's events but no Npcap; Tell raises one of the capture's statuses.
    static async Task<(PacketCapture Capture, Func<CaptureStatus, Task> Tell)> Reading(MainWindow window)
    {
        var probeNpcap = Npcap.Probe; Npcap.Probe = () => true; Field("startCapture").SetValue(window, (Action<PacketCapture>)(_ => { }));
        await (Task)Call(window, "StartReaderAsync")!; Npcap.Probe = probeNpcap; var capture = (PacketCapture)Field("capture").GetValue(window)!;
        return (capture, async status =>
        {
            ((Action<CaptureStatus, string>)typeof(PacketCapture).GetField("Status", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(capture)!)(status, status.ToString());
            await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
        });
    }
    static string ReaderStateOf(MainWindow window) => Field("readerState").GetValue(window)!.ToString()!;
    // Two game clients: nothing is read from the moment the capture says so until it says one is left, whatever their
    // connections report meanwhile; then the reader starts over by itself.
    static async Task TwoClientsScenario(MainWindow window)
    {
        window.Link.Api = new PartyApi("http://127.0.0.1:8090", "token", null, new FakeServer()); Field("publishBlockedUntil").SetValue(window, DateTimeOffset.MaxValue);
        var (capture, tell) = await Reading(window); var value = Control<TextBlock>(window, "ValueLabel");
        PacketCandidate Value(int total) => new(total, OdyleDecoder.Version, CandidateSource.Update) { Base = 0, Bonus = total };
        await tell(CaptureStatus.Midstream); Call(window, "OnCandidate", capture, Value(300));
        Check(value.Text == "300" && !window.Attribution.TwoClients, "one client is read");
        capture.TwoClients = true; await tell(CaptureStatus.TwoClients);
        Check(window.Attribution.TwoClients && ReaderStateOf(window) == "Problem" && value.Text == "—", "two clients stop the reading: " + value.Text);
        Call(window, "OnCandidate", capture, Value(500));
        Check(window.Attribution.Latest is null && value.Text == "—", "nothing either of them sends is read: " + value.Text);
        // Either client teleports, resyncs or is joined midstream.
        foreach (var status in new[] { CaptureStatus.Listening, CaptureStatus.Midstream, CaptureStatus.Resyncing, CaptureStatus.Resumed })
        {
            await tell(status); Call(window, "OnCandidate", capture, Value(510));
            Check(window.Attribution.TwoClients && window.Attribution.Latest is null, $"nor after one of their connections says {status}");
        }
        capture.TwoClients = false; await tell(CaptureStatus.Listening); Call(window, "OnCandidate", capture, Value(320));
        Check(!window.Attribution.TwoClients && value.Text == "320" && ReaderStateOf(window) == "Listening", "once one closed the other is read again: " + value.Text);
        // One closes and nothing else happens: the capture's own line is all there is.
        capture.TwoClients = true; await tell(CaptureStatus.TwoClients); capture.TwoClients = false; await tell(CaptureStatus.Listening); Call(window, "OnCandidate", capture, Value(330));
        Check(!window.Attribution.TwoClients && value.Text == "330", "the other is read again without waiting for anything else: " + value.Text);
        // Both close, and the game comes back.
        capture.TwoClients = true; await tell(CaptureStatus.TwoClients); capture.TwoClients = false; await tell(CaptureStatus.Waiting);
        Check(!window.Attribution.TwoClients && ReaderStateOf(window) == "Waiting", "both closing ends it too");
        ((DispatcherTimer)Field("publishDelay").GetValue(window)!).Stop(); Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Link.Api = null;
    }
    // The game closed, and its last packets still brought a change: it is shown and saved, but nothing says the game is back.
    static async Task LastPacketsScenario(MainWindow window)
    {
        var server = new FakeServer { Refusal = null }; window.Link.Api = new PartyApi("http://127.0.0.1:8090", "token", null, server); window.Link.SessionId = "s";
        var (capture, tell) = await Reading(window); var delay = (DispatcherTimer)Field("publishDelay").GetValue(window)!;
        PacketCandidate Value(int total, CandidateSource source = CandidateSource.Update) => new(total, OdyleDecoder.Version, source) { Base = total, Bonus = 0 };
        await tell(CaptureStatus.Listening); Call(window, "OnCandidate", capture, Value(30, CandidateSource.Snapshot));
        await (Task)Call(window, "SaveDetectedCharacterAsync", capture, new GameIdentity(50, "Newcomer", 2304, "Lumiel", "GLOBAL_EU"))!;
        Check(ReaderStateOf(window) == "Live" && (bool)Field("gamePresent").GetValue(window)! && server.Reports == 1, "the reader is live: " + ReaderStateOf(window));
        await tell(CaptureStatus.Waiting);
        Check(ReaderStateOf(window) == "Waiting" && !(bool)Field("gamePresent").GetValue(window)!, "the game closed");
        Call(window, "OnCandidate", capture, Value(15)); delay.Stop(); await (Task)Call(window, "PublishLatestAsync")!; await Until(() => server.Reports == 2, 100);
        Check(server.Reports == 2 && server.LastReport.Contains("\"value\":15") && Control<TextBlock>(window, "ValueLabel").Text == "15", "its last change is shown and saved: " + server.LastReport);
        Check(ReaderStateOf(window) == "Waiting" && !(bool)Field("gamePresent").GetValue(window)! && (string)typeof(MainWindow).GetMethod("FollowStep", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [false, Field("readerState").GetValue(window)])! == "",
            "and the reader still waits for the game: " + ReaderStateOf(window));
        await tell(CaptureStatus.Waiting); Call(window, "OnCandidate", capture, Value(14));
        Check(ReaderStateOf(window) == "Waiting", "also after another waiting line: " + ReaderStateOf(window));
        // The next start of the game is a reading like any other.
        await tell(CaptureStatus.Listening); Call(window, "OnCandidate", capture, Value(45)); delay.Stop(); await (Task)Call(window, "PublishLatestAsync")!;
        Check(ReaderStateOf(window) == "Live" && (bool)Field("gamePresent").GetValue(window)!, "the game is back: " + ReaderStateOf(window));
        delay.Stop(); Field("capture").SetValue(window, null); window.Attribution.Reset(); window.Link.Api = null;
    }
}
