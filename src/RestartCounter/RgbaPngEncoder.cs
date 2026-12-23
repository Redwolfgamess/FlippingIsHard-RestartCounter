using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;

namespace RestartCounter;

/// <summary>Encodes Unity's RGBA readback as a PNG without using the IL2CPP PNG marshaller.</summary>
internal static class RgbaPngEncoder
{
    private static readonly uint[] CrcTable = CreateCrcTable();

    public static byte[] Encode(int width, int height, byte[] rgba, CancellationToken cancellationToken = default)
    {
        if (width <= 0 || height <= 0 || rgba == null || rgba.Length != checked(width * height * 4))
            throw new ArgumentException("Expected one RGBA pixel per image location.");

        using var output = new MemoryStream();
        output.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4, 4), height);
        header[8] = 8;
        header[9] = 6;
        WriteChunk(output, "IHDR", header);

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, true))
        {
            int stride = checked(width * 4);
            // Unity stores rows bottom-up, while PNG stores them top-down.
            for (int row = height - 1; row >= 0; row--)
            {
                cancellationToken.ThrowIfCancellationRequested();
                zlib.WriteByte(0);
                zlib.Write(rgba, row * stride, stride);
            }
        }
        WriteChunk(output, "IDAT", compressed.ToArray());
        WriteChunk(output, "IEND", Array.Empty<byte>());
        return output.ToArray();
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        // PNG stores chunk lengths and CRCs in big-endian order. The CRC covers type and data.
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        stream.Write(number);
        byte[] name = Encoding.ASCII.GetBytes(type);
        stream.Write(name, 0, name.Length);
        stream.Write(data, 0, data.Length);
        uint crc = UpdateCrc(uint.MaxValue, name);
        crc = UpdateCrc(crc, data) ^ uint.MaxValue;
        BinaryPrimitives.WriteUInt32BigEndian(number, crc);
        stream.Write(number);
    }

    private static uint UpdateCrc(uint crc, byte[] bytes)
    {
        foreach (byte value in bytes) crc = CrcTable[(crc ^ value) & 255] ^ (crc >> 8);
        return crc;
    }

    private static uint[] CreateCrcTable()
    {
        // Precompute the PNG CRC-32 table once for all chunks.
        var table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            uint value = i;
            for (int bit = 0; bit < 8; bit++)
                value = (value & 1) != 0 ? 0xedb88320U ^ (value >> 1) : value >> 1;
            table[i] = value;
        }
        return table;
    }
}
