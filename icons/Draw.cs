// ICO writer for the app and both taskbar themes. Run Build.ps1 -Icons.
using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static partial class Draw
{
    static readonly int[] Sizes = {16, 20, 24, 32, 40, 48, 64, 128, 256};

    static Brush ColorBrush(string color)
    {
        return new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + color));
    }

    static void Dot(DrawingContext g, Brush color, double x, double y, double radius)
    {
        g.DrawEllipse(color, null, new Point(x,y), radius, radius);
    }

    static byte[] Png(BitmapSource source)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using (var stream = new MemoryStream()) { encoder.Save(stream); return stream.ToArray(); }
    }

    // Small icons use 32-bit BGRA DIBs for Win32 and NSIS. Larger sizes use PNG.
    static byte[] Dib(BitmapSource source)
    {
        int width = source.PixelWidth, stride = width * 4;
        var pixels = new byte[stride * width];
        new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, stride, 0);
        using (var stream = new MemoryStream())
        using (var writer = new BinaryWriter(stream))
        {
            writer.Write(40); writer.Write(width); writer.Write(width * 2);
            writer.Write((short)1); writer.Write((short)32);
            writer.Write(0); writer.Write(pixels.Length); writer.Write(new byte[16]);
            for (int y = width - 1; y >= 0; --y) writer.Write(pixels, y * stride, stride);
            for (int y = width - 1; y >= 0; --y)
            {
                var mask = new byte[((width + 31) / 32) * 4];
                for (int x = 0; x < width; ++x)
                    if (pixels[y * stride + x * 4 + 3] == 0) mask[x / 8] |= (byte)(128 >> (x % 8));
                writer.Write(mask);
            }
            return stream.ToArray();
        }
    }

    static void WriteIcon(int style, string baseName, Func<int,BitmapSource> render)
    {
        int count = style == 0 ? Sizes.Length : 7;
        string suffix = new[] { "", "-dark", "-light" }[style];
        var frames = new byte[count][];
        using (var writer = new BinaryWriter(File.Create(baseName + suffix + ".ico")))
        {
            writer.Write((short)0); writer.Write((short)1); writer.Write((short)count);
            int offset = 6 + count * 16;
            for (int i = 0; i < count; ++i)
            {
                int side = Sizes[i];
                var face = render(side);
                frames[i] = side < 64 ? Dib(face) : Png(face);
                writer.Write((byte)side); writer.Write((byte)side); writer.Write((short)0);
                writer.Write((short)1); writer.Write((short)32);
                writer.Write(frames[i].Length); writer.Write(offset);
                offset += frames[i].Length;
            }
            foreach (var bytes in frames) writer.Write(bytes);
        }
    }
}
