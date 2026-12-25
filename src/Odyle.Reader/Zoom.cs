using System.Windows;
using System.Windows.Media;

namespace Odyle.Reader;
// The chosen size (CardSize, #16): a window's content is scaled as a whole, so everything in it keeps its proportions and the
// window, which takes its size from the content, follows. Windows' own scale comes on top, as before.
internal static class Zoom
{
    internal static void Use(FrameworkElement content, double zoom)
    {
        content.LayoutTransform = Of(zoom);
        // At the usual size letters stand on whole pixels, laid out for exactly that size; scaled, they would keep those
        // steps and stand unevenly, so they are laid out by their true widths, and edges are drawn on whole pixels.
        TextOptions.SetTextFormattingMode(content, zoom == 1 ? TextFormattingMode.Display : TextFormattingMode.Ideal); content.SnapsToDevicePixels = zoom != 1;
    }
    // Tooltips stand outside the windows and take it from the application's resources (App.xaml). A list that drops down
    // follows the box it belongs to by itself.
    internal static void UseTips(double zoom) => Application.Current.Resources["Zoom"] = Of(zoom);
    private static Transform Of(double zoom)
    {
        if (zoom == 1) return Transform.Identity;
        var scale = new ScaleTransform(zoom, zoom); scale.Freeze(); return scale;
    }
}
