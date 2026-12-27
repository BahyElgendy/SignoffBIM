using System.Windows;
using System.Windows.Media;

namespace SignoffBIM.UI;

/// <summary>SignoffBIM's own icons. They are shapes, not pictures, so they stay sharp at any size and on any screen.</summary>
public static class Icons
{
    private const string Brand = "#0F5E7D", BrandOnDark = "#7CC7E2", Ink = "#FFFFFF", InkOnDark = "#10252E";

    /// <summary>A drawing sheet with a check mark and a signature line, 32 units wide.</summary>
    public static ImageSource CheckLarge(bool dark) => Draw(32, dc =>
    {
        (Brush sheet, Brush ink, Brush fold) = (Solid(dark ? BrandOnDark : Brand), Solid(dark ? InkOnDark : Ink), Solid(dark ? InkOnDark : Ink, 0.45));
        dc.DrawGeometry(sheet, null, Geometry.Parse("M4,2 L22,2 28,8 28,30 4,30 Z"));
        dc.DrawGeometry(fold, null, Geometry.Parse("M22,2 L22,8 28,8 Z"));
        dc.DrawGeometry(null, new Pen(ink, 3.2), Geometry.Parse("M9.5,15.5 L14.2,20.2 23,11.5"));
        dc.DrawGeometry(null, new Pen(ink, 2), Geometry.Parse("M16,26 L24,26"));
    });

    /// <summary>The same sheet for 16 units, without the fold, which would only be a smudge.</summary>
    public static ImageSource CheckSmall(bool dark) => Draw(16, dc =>
    {
        (Brush sheet, Brush ink) = (Solid(dark ? BrandOnDark : Brand), Solid(dark ? InkOnDark : Ink));
        dc.DrawGeometry(sheet, null, Geometry.Parse("M2,1 L14,1 14,15 2,15 Z"));
        dc.DrawGeometry(null, new Pen(ink, 2), Geometry.Parse("M4.5,7 L7.1,9.6 11.8,4.5"));
        dc.DrawGeometry(null, new Pen(ink, 1), Geometry.Parse("M9,12.5 L12,12.5"));
    });

    public static ImageSource RuleFiles(bool dark, double size) => Outline(dark, size, "M3.5,1.5 L10,1.5 13,4.5 13,14.5 3.5,14.5 Z M6,7.5 L10.5,7.5 M6,10.5 L10.5,10.5");

    public static ImageSource Help(bool dark, double size) => Outline(dark, size, Circle + " M5.9,6.3 A2.1,2.1 0 1 1 8.7,8.2 Q8,8.5 8,9.6 M8,11 L8,12.3");

    public static ImageSource About(bool dark, double size) => Outline(dark, size, Circle + " M8,7 L8,11.7 M8,4.2 L8,5.6");

    private const string Circle = "M8,1.5 A6.5,6.5 0 1 1 7.99,1.5 Z";

    private static ImageSource Outline(bool dark, double size, string shape) => Draw(size, dc =>
    {
        dc.PushTransform(new ScaleTransform(size / 16, size / 16)); // the shapes are 16 units wide
        dc.DrawGeometry(null, new Pen(Solid(dark ? BrandOnDark : Brand), 1.4), Geometry.Parse(shape));
        dc.Pop();
    });

    private static ImageSource Draw(double size, System.Action<DrawingContext> draw)
    {
        var drawing = new DrawingGroup();
        using (DrawingContext dc = drawing.Open())
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, size, size)); // keeps the empty edge, so every icon has the same size
            draw(dc);
        }
        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }

    private static SolidColorBrush Solid(string colour, double opacity = 1) => new((Color)ColorConverter.ConvertFromString(colour)) { Opacity = opacity };
}
