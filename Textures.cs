using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace ModForgeStudio;

public static class Textures
{
    static readonly string[][] Colors = [
        ["331C31","773343","D84424","FF7725","FFBD42","FFF69A","A8F4FF"],
        ["172342","284476","2468AF","31A6EA","6DE4FF","D9FFFF","F4FFFF"],
        ["231743","51347F","784BD1","AB75FF","DF9FFF","FFEFFF","8EFDFF"],
        ["102B33","15515A","13846B","16B784","68EE9B","D6FEBC","FDFFC3"]
    ];

    public static BitmapSource Get(ModItem item)
    {
        if (item.Png != null) return Decode(item.Png);
        var colors = Colors[item.Palette].Select(s => (Color)ColorConverter.ConvertFromString("#" + s)).ToArray();
        var pixels = new byte[16 * 16 * 4];
        void Pixel(int x, int y, int index)
        {
            if (x < 0 || y < 0 || x >= 16 || y >= 16) return;
            var c = colors[index]; int i = (y * 16 + x) * 4;
            pixels[i] = c.B; pixels[i + 1] = c.G; pixels[i + 2] = c.R; pixels[i + 3] = 255;
        }
        if (item.Sword)
        {
            for (int x = 0; x < 16; x++)
                for (int y = 0; y < 16; y++)
                {
                    int d = x + y - 15;
                    if (x - y >= -3 && Math.Abs(d) <= 3)
                        Pixel(x, y, Math.Abs(d) == 3 ? 0 : d switch { -2 => 4, -1 => 5, 0 => x % 4 == 1 ? 5 : 4, 1 => 3, _ => 2 });
                }
            for (int t = 1; t <= 5; t++)
            {
                Pixel(t - 1, 15 - t, 0); Pixel(t, 16 - t, 0); Pixel(t, 15 - t, t % 2 == 0 ? 3 : 1);
            }
            for (int t = -3; t <= 3; t++)
            {
                int x = 5 + t, y = 10 + t;
                Pixel(x - 1, y, 0); Pixel(x, y + 1, 0); Pixel(x, y, 3); Pixel(x + 1, y, 4);
                if (Math.Abs(t) == 3) { Pixel(x + 1, y - 1, 2); Pixel(x + 1, y - 2, 4); }
            }
            Pixel(0, 14, 1); Pixel(1, 15, 1); Pixel(1, 14, 4); Pixel(5, 10, 6);
        }
        else
        {
            string[] lines = [".....0110.....","...01355310...","..0145555410..",".015555444310.",
                "01554444333210","02443333332210","01233332222110","0112222211110.",".01111221110..","..001111100...","....00000....."];
            for (int y = 0; y < lines.Length; y++)
                for (int x = 0; x < lines[y].Length; x++)
                    if (lines[y][x] != '.') Pixel(x + 1, y + 2, lines[y][x] - '0');
        }
        var bmp = BitmapSource.Create(16, 16, 96, 96, PixelFormats.Bgra32, null, pixels, 64);
        bmp.Freeze();
        return bmp;
    }

    public static BitmapSource Decode(byte[] bytes)
    {
        if (bytes.Length > 1_000_000) throw new InvalidDataException("贴图文件不能超过 1 MB。");
        using var input = new MemoryStream(bytes);
        var src = new PngBitmapDecoder(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnDemand).Frames[0];
        if (src.PixelWidth != src.PixelHeight || src.PixelWidth is not (16 or 32 or 64))
            throw new InvalidDataException("请使用 16、32 或 64 像素的正方形 PNG。");
        var converted = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        var result = new WriteableBitmap(converted);
        result.Freeze();
        return result;
    }

    public static byte[] Encode(BitmapSource bmp)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    // Group the exposed faces by color, so a 64px sprite does not create thousands of visual nodes.
    public static Model3DGroup Mesh(BitmapSource image)
    {
        int n = image.PixelWidth;
        var pixels = new uint[n * n];
        image.CopyPixels(pixels, n * 4, 0);
        bool Solid(int x, int y) => x >= 0 && x < n && y >= 0 && y < n && pixels[y * n + x] >> 24 > 0;
        var meshes = new Dictionary<uint, MeshGeometry3D>();
        double size = 16.0 / n;
        for (int row = 0; row < n; row++)
            for (int col = 0; col < n; col++)
            {
                if (!Solid(col, row)) continue;
                uint key = pixels[row * n + col];
                if (!meshes.TryGetValue(key, out var mesh)) meshes[key] = mesh = new();
                double x = col * size - 8, y = 8 - row * size;
                Point3D[] p = [new(x,y,.55),new(x,y-size,.55),new(x+size,y-size,.55),new(x+size,y,.55),
                         new(x,y,-.55),new(x,y-size,-.55),new(x+size,y-size,-.55),new(x+size,y,-.55)];
                void Quad(int a, int b, int c, int d)
                {
                    int i = mesh.Positions.Count;
                    foreach (int j in new[] { a, b, c, d }) mesh.Positions.Add(p[j]);
                    foreach (int j in new[] { 0, 1, 2, 0, 2, 3 }) mesh.TriangleIndices.Add(i + j);
                }
                Quad(0, 1, 2, 3); Quad(7, 6, 5, 4);
                if (!Solid(col - 1, row)) Quad(4, 5, 1, 0);
                if (!Solid(col + 1, row)) Quad(3, 2, 6, 7);
                if (!Solid(col, row - 1)) Quad(4, 0, 3, 7);
                if (!Solid(col, row + 1)) Quad(1, 5, 6, 2);
            }
        var group = new Model3DGroup();
        foreach (var (key, mesh) in meshes)
        {
            var brush = new SolidColorBrush(Color.FromArgb((byte)(key >> 24), (byte)(key >> 16), (byte)(key >> 8), (byte)key));
            group.Children.Add(new GeometryModel3D(mesh, new DiffuseMaterial(brush)));
        }
        group.Freeze();
        return group;
    }
}
