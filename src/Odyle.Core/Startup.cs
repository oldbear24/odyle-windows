namespace Odyle.Core;
// The Windows Run entry that starts Odyle in the tray when the user signs in to Windows:
// HKCU\Software\Microsoft\Windows\CurrentVersion\Run, value "Odyle". Settings and the
// installer's "Start with Windows" task write the same command.
public static class StartupCommand
{
    public const string ValueName = "Odyle", TrayArgument = "--tray";
    // The uninstaller runs "<Odyle.exe>" --unpair when asked to disconnect this PC: no window opens.
    public const string UnpairArgument = "--unpair";
    // It runs "<Odyle.exe>" --quit on every uninstall: a running Odyle closes so its files can be removed.
    public const string QuitArgument = "--quit";
    // "<Odyle.exe>" --decoder-trace: the patch-day trace (DecoderTrace), started by hand after a game patch.
    public const string TraceArgument = "--decoder-trace";
    // "<Odyle.exe>" --build-info <file>: the publish script asks a fresh package what it is (BuildInfo) and
    // refuses to release one that would not update itself. Nothing else starts.
    public const string BuildInfoArgument = "--build-info";
    // "<Odyle.exe>" --pair "odyle://pair?link=…": an Open in Odyle link from the dashboard (ConnectionDetails.FromAppLink).
    public const string PairArgument = "--pair";
    // "<Odyle.exe>" --do <action>: a task of the jump list (the taskbar button's right-click menu). A
    // running Odyle gets it over the Open in Odyle pipe as "odyle-do:<action>".
    public const string ActionArgument = "--do", PipeActionPrefix = "odyle-do:";
    public static readonly string[] Actions = ["compact", "tasks", "reader", "dashboard", "settings"];
    public static string For(string executable) => $"\"{executable}\" {TrayArgument}";
    // The executable a Run value starts: the quoted path, or the first word without quotes.
    public static string? PathOf(string? command)
    {
        var text = (command ?? "").Trim();
        if (text.StartsWith('"')) { var end = text.IndexOf('"', 1); return end > 1 ? text[1..end] : null; }
        var space = text.IndexOf(' ');
        return text.Length == 0 ? null : space < 0 ? text : text[..space];
    }
    // The arguments a start acts on. An Open in Odyle link starts "<Odyle.exe>" --pair "%1", and a link
    // with a quote in it (odyle://pair?link=x" --unpair ") can add arguments of its own: a start with
    // --pair acts only on exactly [--pair, <link>] and takes no other switch, and anything else that
    // carries --pair is ignored, so a link can never disconnect this PC or write a file (--unpair,
    // --build-info). The link itself still goes through the pairing confirmation.
    public static IReadOnlyList<string> Accepted(IReadOnlyList<string> args)
    {
        if (!Has(args, PairArgument)) return args;
        return args.Count == 2 && string.Equals(args[0], PairArgument, StringComparison.OrdinalIgnoreCase) && args[1].Length > 0 && !args[1].StartsWith("--", StringComparison.Ordinal) ? args : [];
    }
    public static bool InTray(IEnumerable<string> args) => Has(args, TrayArgument);
    public static bool Unpairs(IEnumerable<string> args) => Has(args, UnpairArgument);
    public static bool Quits(IEnumerable<string> args) => Has(args, QuitArgument);
    public static bool Traces(IEnumerable<string> args) => Has(args, TraceArgument);
    // The file --build-info writes to, or null without the argument (or without a file after it).
    public static string? BuildInfoPath(IReadOnlyList<string> args) => ValueAfter(args, BuildInfoArgument);
    // The link after --pair, or null without one.
    public static string? PairLinkOf(IReadOnlyList<string> args) => ValueAfter(args, PairArgument);
    // Whether a switch is among the arguments, in any case.
    private static bool Has(IEnumerable<string> args, string name) => args.Any(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
    // The first non-empty argument right after the switch, or null.
    private static string? ValueAfter(IReadOnlyList<string> args, string name)
    {
        for (var i = 0; i < args.Count - 1; i++) if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase) && args[i + 1].Length > 0) return args[i + 1];
        return null;
    }
    // The jump list action after --do, or null without a known one.
    public static string? ActionOf(IReadOnlyList<string> args)
    {
        for (var i = 0; i < args.Count - 1; i++) if (string.Equals(args[i], ActionArgument, StringComparison.OrdinalIgnoreCase) && Actions.Contains(args[i + 1].ToLowerInvariant())) return args[i + 1].ToLowerInvariant();
        return null;
    }
    // A jump list action the pipe carried, or null for anything else (an Open in Odyle link).
    public static string? PipeAction(string text) => text.StartsWith(PipeActionPrefix, StringComparison.Ordinal) && Actions.Contains(text[PipeActionPrefix.Length..]) ? text[PipeActionPrefix.Length..] : null;
    // What a build is: its version, whether it updates itself, its package kind.
    public static string BuildInfo(Version version, bool release, bool selfContained, string runtime) =>
        System.Text.Json.JsonSerializer.Serialize(new { version = $"{version.Major}.{version.Minor}.{Math.Max(version.Build, 0)}", release, selfContained, runtime });
    // A start in the tray stays there while the app is paired (even while the server is
    // still being retried); unpaired, the window and settings open as on a normal start.
    public static bool ShowsWindow(bool tray, bool paired) => !tray || !paired;
}
// A screen's working area in WPF units (device-independent pixels).
public readonly record struct ScreenArea(double Left, double Top, double Right, double Bottom);
public static class Placement
{
    // A remembered position counts while the window's caption would be on a connected
    // screen: the point 40 units right of and 12 below its top-left corner.
    public static bool OnScreen(double left, double top, IEnumerable<ScreenArea> areas) => areas.Any(a => left + 40 >= a.Left && left + 40 <= a.Right && top + 12 >= a.Top && top + 12 <= a.Bottom);
    // Moves a window that reaches past its screen's working area back inside; the
    // top-left corner wins when the window is larger than the screen.
    public static (double Left, double Top) Clamp(double left, double top, double width, double height, ScreenArea area) =>
        (Math.Max(area.Left, Math.Min(left, area.Right - width)), Math.Max(area.Top, Math.Min(top, area.Bottom - height)));
}
// Whether a mouse press was meant for what stood under the pointer before the window moved by itself: until a double-click's
// time after the move, by the time of the press itself, so also one made before the move that is handled only now.
public sealed class MovedUnder
{
    private long? movedAt;
    // now and movedAt are the 64-bit tick count, which never comes round; pressed is a message's, whose 32 bits do every 49
    // days, so of it only the age counts, which is short.
    public void Moved(long now) => movedAt = now;
    public bool Ignores(int pressed, long now, int doubleClick)
    {
        if (movedAt is not { } at) return false;
        if (now - unchecked((int)now - pressed) - at < doubleClick) return true;
        movedAt = null;
        return false;
    }
}
// The place the player gave the window, while something that made it larger (the opened run, a longer party list, the
// checklist) pushed it from there to stay on its screen: once there is room again it goes back, unless the player moved it
// meanwhile, and only the player's place is remembered.
public sealed class RestingPlace
{
    // Given: the player's place while pushed from it. Placed: where Fit put the window last.
    private (double Left, double Top)? given, placed;
    public bool Pushed => given is not null;
    // Where a window at left and top belongs with that size.
    public (double Left, double Top) Fit(double left, double top, double width, double height, ScreenArea area)
    {
        var wanted = given ?? (left, top); var fit = Placement.Clamp(wanted.Left, wanted.Top, width, height, area);
        given = fit == wanted ? null : wanted; placed = fit;
        return fit;
    }
    // The window is at left and top now: whether the player moved it there. Where it was put itself (to the pixel, which is
    // less than a unit of it) is no move, as when it comes back from being minimized.
    public bool Moved(double left, double top)
    {
        if (placed is { } at && Math.Abs(at.Left - left) < 1 && Math.Abs(at.Top - top) < 1) return false;
        given = placed = null;
        return true;
    }
    public (double Left, double Top) Kept(double left, double top) => given ?? (left, top);
}
