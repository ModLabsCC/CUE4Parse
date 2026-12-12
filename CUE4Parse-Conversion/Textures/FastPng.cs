using System.IO.Hashing;
using System.Numerics;
using OffiUtils;
using ZlibngDotNet;
using static System.Buffers.Binary.BinaryPrimitives;

namespace CUE4Parse_Conversion.Textures;

// Lossless RGBA8 path for bulk texture exports using the already loaded zlib-ng.
internal static class FastPng
{
    internal static byte[] Encode(ReadOnlySpan<byte> source, int width, int height, int rowBytes, Zlibng zlib)
    {
        int stride = checked(width * 4 + 1);
        int length = checked(stride * height);
        int capacity = checked((int)zlib.CompressBound(length));
        // Exact-size scratch avoids rounding a 2048² image up to a retained 64 MiB pool bucket.
        var scratch = MemoryUtils.NativeAlloc<byte>(checked(length + Math.Max(stride, capacity)), out var address);
        try
        {
            for (int y = 0; y < height; y++)
            {
                var row = source.Slice(y * rowBytes, stride - 1);
                var dest = scratch.Slice(y * stride, stride);
                // Choose Sub or Up by the sum of absolute signed residuals, as in libpng.
                dest[0] = 1;
                row[..4].CopyTo(dest[1..]);
                int score = Filter(row[4..], row, dest[5..]);
                if (y == 0) continue;
                var up = scratch.Slice(length, stride - 1);
                var previous = source.Slice((y - 1) * rowBytes, stride - 1);
                if (Filter(row, previous, up) < score)
                {
                    dest[0] = 2;
                    up.CopyTo(dest[1..]);
                }
            }

            // The Up predictor's scratch row is free for compression once all rows are filtered.
            var buffer = scratch.Slice(length);
            var result = zlib.Compress2(buffer, scratch.Slice(0, length), (ZlibngCompressionLevel)2, out int size);
            if (result != ZlibngCompressionResult.Ok)
                throw new InvalidDataException($"PNG compression failed: {result}");

            var png = new byte[checked(57 + size)];
            WriteUInt64BigEndian(png, 0x89504E470D0A1A0A);
            WriteInt32BigEndian(png.AsSpan(16), width);
            WriteInt32BigEndian(png.AsSpan(20), height);
            png[24] = 8;
            png[25] = 6;
            Chunk(png.AsSpan(8, 25), "IHDR"u8);
            buffer[..size].CopyTo(png.AsSpan(41));
            Chunk(png.AsSpan(33, size + 12), "IDAT"u8);
            Chunk(png.AsSpan(45 + size), "IEND"u8);
            return png;
        }
        finally { MemoryUtils.NativeFree(address); }
    }

    private static int Filter(ReadOnlySpan<byte> row, ReadOnlySpan<byte> predictor, Span<byte> dest)
    {
        int score = 0, i = 0;
        for (; i <= row.Length - Vector<byte>.Count; i += Vector<byte>.Count)
        {
            var delta = new Vector<byte>(row[i..]) - new Vector<byte>(predictor[i..]);
            delta.CopyTo(dest[i..]);
            var abs = Vector.AsVectorByte(Vector.Abs(Vector.AsVectorSByte(delta)));
            score += Vector.Sum(Vector.WidenLower(abs) + Vector.WidenUpper(abs));
        }
        for (; i < row.Length; i++)
        {
            dest[i] = unchecked((byte)(row[i] - predictor[i]));
            score += Math.Abs((int)unchecked((sbyte)dest[i]));
        }
        return score;
    }

    private static void Chunk(Span<byte> chunk, ReadOnlySpan<byte> type)
    {
        WriteInt32BigEndian(chunk, chunk.Length - 12);
        type.CopyTo(chunk[4..]);
        WriteUInt32BigEndian(chunk[^4..], Crc32.HashToUInt32(chunk[4..^4]));
    }
}
