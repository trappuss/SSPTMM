using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TCFModManager.Core.Services;

namespace TCFModManager.App.Behaviors;

//
// Fork (1.5.1): what a mod's card shows where its sp-mod.com picture would be (see SitePictures): a
// puzzle piece on one of a few colours, the same colour for the same mod every time. Drawn here;
// nothing is downloaded. UI thread only.
//
internal static class ModTile
{
    private const int Side = 256;
    private const int Colours = 18;

    private static readonly BitmapSource?[] Made = new BitmapSource?[Colours];

    public static BitmapSource For(string url)
    {
        var index = SitePictures.TileOf(url, Colours);
        return Made[index] ??= Draw(index * 360.0 / Colours);
    }

    private static BitmapSource Draw(double hue)
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            var back = new LinearGradientBrush(Colour(hue, 0.34, 0.30), Colour(hue, 0.42, 0.15), 60);
            context.DrawRectangle(back, null, new Rect(0, 0, Side, Side));
            context.DrawGeometry(new SolidColorBrush(Color.FromArgb(0x4D, 0xFF, 0xFF, 0xFF)), null, Piece());
        }

        var bitmap = new RenderTargetBitmap(Side, Side, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    // A square with a knob on its top and right, and a notch in its left and bottom.
    private static Geometry Piece()
    {
        const double Left = 74, Top = 90, Size = 92, Knob = 17;
        Geometry shape = new RectangleGeometry(new Rect(Left, Top, Size, Size), 8, 8);

        Geometry Round(double x, double y) => new EllipseGeometry(new Point(x, y), Knob, Knob);

        shape = Geometry.Combine(shape, Round(Left + Size / 2, Top - Knob * 0.6), GeometryCombineMode.Union, null);
        shape = Geometry.Combine(shape, Round(Left + Size + Knob * 0.6, Top + Size / 2), GeometryCombineMode.Union, null);
        shape = Geometry.Combine(shape, Round(Left + Knob * 0.6, Top + Size / 2), GeometryCombineMode.Exclude, null);
        return Geometry.Combine(shape, Round(Left + Size / 2, Top + Size - Knob * 0.6), GeometryCombineMode.Exclude, null);
    }

    private static Color Colour(double hue, double saturation, double lightness)
    {
        double Part(double n)
        {
            var k = (n + hue / 30) % 12;
            return lightness - saturation * Math.Min(lightness, 1 - lightness) * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1));
        }

        return Color.FromRgb((byte)(Part(0) * 255), (byte)(Part(8) * 255), (byte)(Part(4) * 255));
    }
}
