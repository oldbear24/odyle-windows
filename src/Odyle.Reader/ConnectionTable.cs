using System;
using System.Runtime.InteropServices;

namespace Odyle.Reader;
// The operating system's TCP connection table (connection metadata, never packets), one address family at a
// time: IPv4 (2) with 24-byte rows or IPv6 (23) with 56-byte rows. The table can grow between asking for its
// size and reading it; it is then read again with the size Windows names, a few times at most, and a look that
// still fails answers its error: "could not be read" is never "no connections" (#134).
internal static class ConnectionTable
{
    internal const uint InsufficientBuffer = 122, InvalidData = 13;
    private const int Attempts = 5, Largest = 4194304;
    // Fills table (size bytes) and answers 0, or an error with the size it needs.
    internal delegate uint Source(IntPtr table, ref int size, int family);
    internal static readonly Source Windows = static (IntPtr table, ref int size, int family) => GetExtendedTcpTable(table, ref size, false, family, 4, 0);
    [DllImport("iphlpapi")] private static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool sorted, int family, int tableClass, uint reserved);

    // Hands each row to `each` and answers 0, or the error of a table that could not be read (no row was handed out).
    internal static uint Read(Source source, int family, int rowSize, Action<IntPtr> each)
    {
        var size = 0; var error = source(IntPtr.Zero, ref size, family);
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            // Asked without a buffer, Windows answers "insufficient buffer" with the size it needs.
            if (error is not (0 or InsufficientBuffer)) return error;
            if (size is < 4 or > Largest) return InvalidData;
            // Room for the connections opened meanwhile.
            size = Math.Min(Largest, size + 16 * rowSize); var given = size;
            var table = Marshal.AllocHGlobal(given);
            try
            {
                error = source(table, ref size, family);
                if (error != 0) continue;
                var count = Marshal.ReadInt32(table);
                if (count < 0 || count > (given - 4) / rowSize) return InvalidData;
                for (var i = 0; i < count; i++) each(IntPtr.Add(table, 4 + i * rowSize));
                return 0;
            }
            finally { Marshal.FreeHGlobal(table); }
        }
        return error;
    }
}
