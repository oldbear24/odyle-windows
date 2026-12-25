using System;
using System.Reflection;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace Odyle.Reader;
// A tray icon's notification without a sound. NotifyIcon.ShowBalloonTip always lets Windows play its notification
// sound and has no way to ask for silence, so this sends the shell the same message with the flag for it (NIIF_NOSOUND).
// The shell knows an icon by its window and number, which NotifyIcon keeps to itself: they are read from its private
// fields. Without them, or when the shell refuses, the caller shows the notification the usual way.
internal static class TrayBalloon
{
    private const uint Modify = 1, Info = 0x10, IconInfo = 1, NoSound = 0x10;
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct Message
    {
        public int Size; public IntPtr Window; public uint Id, Flags, Callback; public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Text;
        public uint Timeout;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Title;
        public uint InfoFlags; public Guid Item; public IntPtr BalloonIcon;
    }
    [DllImport("shell32", CharSet = CharSet.Unicode, EntryPoint = "Shell_NotifyIconW")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool Shell_NotifyIcon(uint message, ref Message data);

    internal static bool ShowSilent(Forms.NotifyIcon icon, string title, string text)
    {
        if (Of(icon) is not { } known) return false;
        var message = Silent(known.Window, known.Id, title, text);
        try { return Shell_NotifyIcon(Modify, ref message); }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException) { return false; }
    }
    internal static Message Silent(IntPtr window, uint id, string title, string text) => new()
    {
        Size = Marshal.SizeOf<Message>(), Window = window, Id = id, Flags = Info, Tip = "", Title = title, Text = text, Timeout = 10000, InfoFlags = IconInfo | NoSound,
    };
    // The window and number the shell knows the icon by, null when this .NET keeps them elsewhere.
    internal static (IntPtr Window, uint Id)? Of(Forms.NotifyIcon icon) =>
        Private(icon, "_window") is Forms.NativeWindow { Handle: var window } && window != IntPtr.Zero && Private(icon, "_id") is uint id ? (window, id) : null;
    private static object? Private(Forms.NotifyIcon icon, string field) => typeof(Forms.NotifyIcon).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(icon);
}
