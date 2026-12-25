using System.Text.RegularExpressions;
using Odyle.Core;

// What keeps the card readable (#16): contrast by WCAG 2, what a Windows contrast theme puts in place of the app's colours,
// and the sizes of the card. (What is drawn with them is checked on the windows, in the Reader checks.)
static class ReadableChecks
{
    public static void Run()
    {
        // The contrast of known pairs: WCAG's own extremes, the grey that just reads on white and the one that just does not.
        Shade black = Shade.Parse("#000000"), white = Shade.Parse("#FFFFFF");
        Check(Math.Abs(white.On(black) - 21) < 0.001, Math.Abs(black.On(white) - 21) < 0.001, white.On(white) == 1, "white and black");
        Check(Shade.Parse("#767676").On(white) is >= Shade.Readable and < 4.55, Shade.Parse("#777777").On(white) is < Shade.Readable and > 4.45, Math.Abs(Shade.Parse("#FF0000").On(white) - 3.998) < 0.01, "greys and red on white");
        Check(Shade.Parse("#80FF0010") is { R: 255, G: 0, B: 16 } half && Math.Abs(half.Opacity - 128 / 255.0) < 1e-9, Shade.Parse("0F1613") == new Shade(15, 22, 19), "a colour as the XAML writes it");
        // See-through colours are drawn over what is under them first: half white on black is a mid grey, nothing changes nothing.
        Check(Shade.Parse("#80FFFFFF").Over(black) == new Shade(128, 128, 128), Shade.Parse("#00FFFFFF").Over(black) == black, Shade.Parse("#00FFFFFF").On(white) == 1, "one colour over another");

        // A contrast theme as Windows makes them: each colour goes where its pair is the one Windows promises.
        ContrastTheme night = new(black, white, Shade.Parse("#D6B4FD"), Shade.Parse("#2B2B2B"), Shade.Parse("#8080FF"));
        Check(night.Of(ShadeRole.Back) == black, night.Of(ShadeRole.Text) == white, night.Of(ShadeRole.Accent) == night.Highlight, night.Of(ShadeRole.AccentInk) == night.HighlightText, "a dark theme"); Check(night.Of(ShadeRole.Second) == night.Link, night.Of(ShadeRole.Clear).Opacity == 0, "its second accent, and no washes");
        // One the player made: whatever they chose, what is written with it reads, as long as the theme's own text does.
        Shade[] any = [black, white, .. new[] { "#808080", "#FFFF00", "#1AEBFF", "#37006E", "#0F1613", "#E9F3EC", "#FF00FF", "#3FF23F" }.Select(Shade.Parse)]; var tried = 0;
        foreach (var window in any) foreach (var text in any.Where(t => t.On(window) >= Shade.Readable)) foreach (var highlight in any) foreach (var ink in any) foreach (var link in any)
        {
            var theme = new ContrastTheme(window, text, highlight, ink, link); tried++;
            foreach (var (on, back) in new[] { (ShadeRole.Text, ShadeRole.Back), (ShadeRole.Accent, ShadeRole.Back), (ShadeRole.Second, ShadeRole.Back), (ShadeRole.AccentInk, ShadeRole.Accent) })
                if (theme.Of(on).On(theme.Of(back)) < Shade.Readable) throw new Exception($"{on} on {back} does not read in {theme}: {theme.Of(on).On(theme.Of(back)):0.00}");
            // The highlight is used wherever it can be.
            if (highlight.On(window) >= Shade.Readable && ink.On(highlight) >= Shade.Readable && theme.Of(ShadeRole.Accent) != highlight) throw new Exception("a highlight that reads is used: " + theme);
        }
        Check(tried > 10_000, "every pair of a contrast theme reads, in " + tried + " themes");

        // The sizes: the usual one among them, and whatever a preferences file says ends at one of them.
        Check(CardSize.Steps.Contains(CardSize.Usual), CardSize.Steps.SequenceEqual(CardSize.Steps.Order()), CardSize.Steps[0] >= 80 && CardSize.Steps[^1] <= 200, CardSize.Steps.All(s => CardSize.Nearest(s) == s), "the steps");
        Check(CardSize.Nearest(0) == 90, CardSize.Nearest(-5) == 90, CardSize.Nearest(108) == 115, CardSize.Nearest(140) == 130, "anything else goes to the nearest"); Check(CardSize.Nearest(int.MinValue) == 90, CardSize.Nearest(int.MaxValue) == 150, "however far off");
        // How tall the card may be, in its own units: the working area divided by the size, whole units, never next to nothing.
        var screen = new ScreenArea(0, 0, 1920, 1032);
        Check(CardSize.Tallest(screen, 100) == 1032, CardSize.Tallest(screen, 150) == 688, CardSize.Tallest(screen, 115) == 897, CardSize.Tallest(screen, 90) == 1146, "the card's tallest"); Check(CardSize.Tallest(new(-1280, 40, 0, 760), 100) == 720, CardSize.Tallest(new(0, 0, 800, 90), 150) == 200, "on another screen, and on hardly any");
        foreach (var size in CardSize.Steps) Check(CardSize.Tallest(screen, size) * size / 100 <= 1032, size + " % fits the screen");

        // The colours of App.xaml are all named with what a contrast theme puts in their place, and no window has one of its own.
        var root = LocalizationChecks.RepositoryRoot(); var app = File.ReadAllText(Path.Combine(root, "src", "Odyle.Reader", "App.xaml"));
        var plain = Regex.Matches(app, "<SolidColorBrush[^>]*>").Select(m => m.Value).Where(b => !b.Contains("{local:Shade #", StringComparison.Ordinal)).ToArray();
        Check(plain.Length == 0, "brushes a contrast theme leaves as they are: " + string.Join(" ", plain));
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src", "Odyle.Reader"), "*.xaml"))
        {
            var literal = Regex.Matches(File.ReadAllText(file), "\"#[0-9A-Fa-f]{6,8}\"").Select(m => m.Value).ToArray();
            Check(literal.Length == 0, $"{Path.GetFileName(file)} writes a colour of its own, which a contrast theme cannot change: {string.Join(" ", literal)}");
        }
        Console.WriteLine($"Contrast, {tried} contrast themes and the card's sizes passed.");
    }
}
