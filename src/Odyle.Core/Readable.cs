using System.Globalization;

namespace Odyle.Core;

// What keeps the card readable (#16), without WPF: a colour and how well it reads on another, the colours a Windows
// contrast theme gives in place of the app's own, and the sizes of the card.

// A colour as App.xaml writes it (#AARRGGBB or #RRGGBB), and how it reads on another by WCAG 2: text needs a contrast of
// 4.5, large text and signs 3.
public readonly record struct Shade(byte R, byte G, byte B, double Opacity = 1)
{
    public const double Readable = 4.5, ReadableLarge = 3;
    public static Shade Parse(string text)
    {
        var hex = text.TrimStart('#'); var value = uint.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new((byte)(value >> 16), (byte)(value >> 8), (byte)value, hex.Length > 6 ? (value >> 24) / 255.0 : 1);
    }
    // What this colour drawn over back (a solid one) looks like.
    public Shade Over(Shade back)
    {
        var opacity = Opacity; byte Mix(byte top, byte under) => (byte)Math.Round(top * opacity + under * (1 - opacity));
        return new(Mix(R, back.R), Mix(G, back.G), Mix(B, back.B));
    }
    private double Luminance
    {
        get
        {
            static double Linear(byte part) { var c = part / 255.0; return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
            return 0.2126 * Linear(R) + 0.7152 * Linear(G) + 0.0722 * Linear(B);
        }
    }
    // The contrast of this colour drawn on back (a solid one), 1 to 21.
    public double On(Shade back)
    {
        double mine = Over(back).Luminance, under = back.Luminance;
        return (Math.Max(mine, under) + 0.05) / (Math.Min(mine, under) + 0.05);
    }
}

// What a colour of the app is for, which decides what a contrast theme puts in its place:
//   Back      behind text: the theme's window
//   Text      text, borders and signs: the theme's text
//   Accent    what is lit, chosen or filled, also as text: the theme's highlight
//   AccentInk what stands on Accent
//   Second    a second accent beside the first (what items added, a force)
//   Clear     a wash that only colours what is under it: nothing
public enum ShadeRole { Back, Text, Accent, AccentInk, Second, Clear }

// The colours of a Windows contrast theme, as the player chose them in Windows.
public sealed record ContrastTheme(Shade Window, Shade WindowText, Shade Highlight, Shade HighlightText, Shade Link)
{
    // Windows promises that WindowText reads on Window and HighlightText on Highlight; that Highlight or Link reads on
    // Window is only usual. One that does not gives way to the next, down to the theme's text, so every pair below reads.
    private bool HighlightReads => Reads(Highlight) && HighlightText.On(Highlight) >= Shade.Readable;
    private bool Reads(Shade ink) => ink.On(Window) >= Shade.Readable;
    public Shade Of(ShadeRole role) => role switch
    {
        ShadeRole.Back => Window,
        ShadeRole.Accent => HighlightReads ? Highlight : Reads(Link) ? Link : WindowText,
        ShadeRole.AccentInk => HighlightReads ? HighlightText : Window,
        ShadeRole.Second => Reads(Link) ? Link : WindowText,
        ShadeRole.Clear => Window with { Opacity = 0 },
        _ => WindowText,
    };
}

// The size of the card, compact mode and the app's other windows, chosen in Settings and kept on this PC, in percent of
// the size they are drawn for. Windows' own scale comes on top.
public static class CardSize
{
    public const int Usual = 100;
    public static readonly int[] Steps = [90, 100, 115, 130, 150];
    // The step nearest to what a preferences file says, so no value there can hide the card or lose it.
    public static int Nearest(int percent) => Steps.MinBy(step => Math.Abs((long)step - percent));
    // How tall what is drawn at that size may be to fit its screen, in its own units.
    public static double Tallest(ScreenArea area, int percent) => Math.Max(200, Math.Floor((area.Bottom - area.Top) * 100 / percent));
}
