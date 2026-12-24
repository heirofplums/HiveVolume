// Build the single release design from the project's vector artwork.
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

internal static class Release
{
    [System.STAThread]
    static void Main()
    {
        System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
        Draw.WriteArtwork("icons/HiveVolume");
    }
}

internal static partial class Draw
{
    // WPF samples horizontal and vertical edges differently. Average coverage
    // across the dial's diagonal in premultiplied color so both sides match.
    static BitmapSource BalanceDialEdges(BitmapSource source)
    {
        int side = source.PixelWidth, stride = side * 4;
        var pixels = new byte[side * stride];
        new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0).CopyPixels(pixels, stride, 0);
        for (int y = 0; y < side; y++)
        for (int x = 0; x < side - 1 - y; x++)
        {
            int a = y * stride + x * 4;
            int b = (side - 1 - x) * stride + (side - 1 - y) * 4;
            for (int c = 0; c < 4; c++)
                pixels[a+c] = pixels[b+c] = (byte)((pixels[a+c] + pixels[b+c] + 1) / 2);
        }
        return BitmapSource.Create(side, side, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
    }

    internal static void WriteArtwork(string artwork)
    {
        XElement svg = XElement.Load(artwork + ".svg");
        XNamespace ns = svg.Name.Namespace;
        XElement tile = svg.Element(ns + "rect"), dial = svg.Element(ns + "path"), marker = svg.Element(ns + "circle");
        Rect bounds = Rect.Parse((string)svg.Attribute("viewBox"));
        double corner = (double)tile.Attribute("rx");
        Brush plum = ColorBrush(((string)tile.Attribute("fill")).Substring(1));
        Brush ivory = ColorBrush(((string)dial.Attribute("fill")).Substring(1));
        Brush red = ColorBrush(((string)marker.Attribute("fill")).Substring(1));
        Point dot = new Point((double)marker.Attribute("cx"),(double)marker.Attribute("cy"));
        double radius = (double)marker.Attribute("r");
        Geometry outline = Geometry.Parse("F0 " + (string)dial.Attribute("d"));
        outline.Freeze();

        // The light taskbar uses the original app tile. Only the dark taskbar
        // swaps the tile and dial colors. Keep the same viewBox and red marker.
        for (int style=0; style<3; style++)
        {
            bool inverted = style == 1; // -dark.ico
            WriteIcon(style, artwork, side => {
                int factor = side < 64 ? 8 : 4;
                int pixels = side * factor;
                double scale = pixels / bounds.Width;
                var visual = new DrawingVisual();
                using (var g = visual.RenderOpen())
                {
                    g.PushTransform(new MatrixTransform(scale,0,0,scale,-bounds.X*scale,-bounds.Y*scale));
                    g.DrawRoundedRectangle(inverted ? ivory : plum,null,bounds,corner,corner);
                    g.DrawGeometry(inverted ? plum : ivory,null,outline);
                    // Keep the approved proportions even in Explorer's smallest views.
                    Dot(g,red,dot.X,dot.Y,radius);
                    g.Pop();
                }
                var bitmap = new RenderTargetBitmap(pixels,pixels,96,96,PixelFormats.Pbgra32);
                bitmap.Render(visual);
                var result = BalanceDialEdges(new TransformedBitmap(bitmap,new ScaleTransform(1.0/factor,1.0/factor)));
                if (style==0 && side==256) File.WriteAllBytes(artwork+".png",Png(result));
                return result;
            });
        }
    }
}
