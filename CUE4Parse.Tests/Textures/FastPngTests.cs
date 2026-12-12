using CUE4Parse_Conversion.Textures;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using ZlibngDotNet;

namespace CUE4Parse.Tests.Textures;

public class FastPngTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(37)]
    [InlineData(1024)]
    public void PreservesRgbaIncludingTransparentPixels(int width)
    {
        var path = Environment.GetEnvironmentVariable("CUE4PARSE_ZLIBNG");
        Assert.SkipUnless(File.Exists(path), "Set CUE4PARSE_ZLIBNG to the native zlib-ng library");
        using var zlib = new Zlibng(path!);
        var bytes = new byte[width * 4 * 3];
        new Random(42).NextBytes(bytes);
        bytes[3] = 0;
        // An identical second row favours Up. Odd widths also exercise the scalar tail.
        Array.Copy(bytes, 0, bytes, width * 4, width * 4);
        int rowBytes = width * 4 + 8;
        var padded = new byte[rowBytes * 3];
        for (int y = 0; y < 3; y++)
            Array.Copy(bytes, y * width * 4, padded, y * rowBytes, width * 4);
        var png = FastPng.Encode(bytes, width, 3, width * 4, zlib);
        Assert.Equal(png, FastPng.Encode(padded, width, 3, rowBytes, zlib));
        using var decoded = Image.Load<Rgba32>(png);
        var actual = new byte[bytes.Length];
        decoded.CopyPixelDataTo(actual);
        Assert.Equal(bytes, actual);
    }
}
