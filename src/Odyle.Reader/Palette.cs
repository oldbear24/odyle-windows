using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using Odyle.Core;

namespace Odyle.Reader;
// The app's colours (App.xaml) and, while a Windows contrast theme is on, that theme's in their place (#16). The brushes
// stay the same objects under the same keys and only their colour changes, so whatever already uses one, in the XAML or
// from the code, follows at once and nothing is built anew.
internal static class Palette
{
    private static readonly List<PaletteColor> colors = [];
    // The contrast theme in use; null while the app wears its own colours.
    internal static ContrastTheme? Theme { get; private set; }
    // Whether one is on: what is told by colour alone is then told by its shape or a sign too.
    internal static bool Contrast => Theme is not null;
    internal static void Use(ContrastTheme? theme)
    {
        if (theme == Theme) return;
        Theme = theme;
        foreach (var color in colors) color.Follow();
        var resources = Application.Current.Resources;
        resources["FocusLine"] = new Thickness(Contrast ? 3 : 1.5); resources["DotLine"] = Contrast ? 1.0 : 0.0; resources["HeaderRest"] = Contrast ? 1.0 : 0.35;
    }
    // The theme Windows has on now, asked anew each time; null without one. The checks answer for Windows.
    internal static Func<ContrastTheme?> OfWindows = Read;
    private static ContrastTheme? Read()
    {
        if (!System.Windows.Forms.SystemInformation.HighContrast) return null;
        static Shade Of(System.Drawing.Color color) => new(color.R, color.G, color.B);
        return new(Of(System.Drawing.SystemColors.Window), Of(System.Drawing.SystemColors.WindowText), Of(System.Drawing.SystemColors.Highlight), Of(System.Drawing.SystemColors.HighlightText), Of(System.Drawing.SystemColors.HotTrack));
    }
    internal static Color ColorOf(Shade shade) => Color.FromArgb((byte)Math.Round(shade.Opacity * 255), shade.R, shade.G, shade.B);
    // The colour a brush of the palette has without a contrast theme, for the tray icon, which keeps its own dark ring.
    internal static Color Usual(Brush brush) => BindingOperations.GetBinding(brush, SolidColorBrush.ColorProperty)?.Source is PaletteColor known ? known.Usual : ((SolidColorBrush)brush).Color;
    internal static PaletteColor Add(Color usual, ShadeRole role) { var color = new PaletteColor(usual, role); colors.Add(color); return color; }
}
// One colour of the palette, which its brush is bound to. (Bound, a brush in the application's resources is not frozen.)
public sealed class PaletteColor(Color usual, ShadeRole role) : INotifyPropertyChanged
{
    public Color Usual => usual;
    public Color Color => Palette.Theme is { } theme ? Palette.ColorOf(theme.Of(role)) : usual;
    public event PropertyChangedEventHandler? PropertyChanged;
    internal void Follow() => PropertyChanged?.Invoke(this, new(nameof(Color)));
}
// {local:Shade #93A99B, Text}: a colour of the palette, and what it is for in a contrast theme.
public sealed class ShadeExtension(Color usual, ShadeRole role) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => new Binding(nameof(PaletteColor.Color)) { Source = Palette.Add(usual, role) }.ProvideValue(serviceProvider);
}
