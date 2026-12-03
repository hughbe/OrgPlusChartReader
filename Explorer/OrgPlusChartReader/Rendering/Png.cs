using System.IO.Compression;

namespace OrgPlusChartReader.Rendering;

/// <summary>Writes pixels as a PNG file: 8-bit RGB, each row unfiltered, the data deflated.</summary>
internal static class Png
{
    private static readonly uint[] s_crcTable = BuildCrcTable();

    public static byte[] Encode(int width, int height, ReadOnlySpan<uint> pixels)
    {
        var raw = new byte[height * (1 + width * 3)];
        int at = 0;
        for (int y = 0; y < height; y++)
        {
            raw[at++] = 0; // filter: none
            for (int x = 0; x < width; x++)
            {
                uint p = pixels[y * width + x];
                raw[at++] = (byte)(p >> 16);
                raw[at++] = (byte)(p >> 8);
                raw[at++] = (byte)p;
            }
        }

        using var output = new MemoryStream();
        output.Write(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A }, 0, 8);
        var header = new byte[13];
        WriteBigEndian(header, 0, (uint)width);
        WriteBigEndian(header, 4, (uint)height);
        header[8] = 8; // bits per channel
        header[9] = 2; // colour type: RGB
        WriteChunk(output, "IHDR", header);
        WriteChunk(output, "IDAT", Zlib(raw));
        WriteChunk(output, "IEND", Array.Empty<byte>());
        return output.ToArray();
    }

    private static byte[] Zlib(byte[] data)
    {
        using var output = new MemoryStream();
        output.WriteByte(0x78);
        output.WriteByte(0x9C);
        using (var deflate = new DeflateStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(data, 0, data.Length);
        }

        uint a = 1, b = 0;
        foreach (byte d in data)
        {
            a = (a + d) % 65521;
            b = (b + a) % 65521;
        }

        var adler = new byte[4];
        WriteBigEndian(adler, 0, b << 16 | a);
        output.Write(adler, 0, 4);
        return output.ToArray();
    }

    private static void WriteChunk(Stream output, string type, byte[] data)
    {
        var length = new byte[4];
        WriteBigEndian(length, 0, (uint)data.Length);
        output.Write(length, 0, 4);
        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        output.Write(typeBytes, 0, 4);
        output.Write(data, 0, data.Length);
        uint crc = 0xFFFFFFFF;
        foreach (byte d in typeBytes)
        {
            crc = s_crcTable[(crc ^ d) & 0xFF] ^ (crc >> 8);
        }

        foreach (byte d in data)
        {
            crc = s_crcTable[(crc ^ d) & 0xFF] ^ (crc >> 8);
        }

        var crcBytes = new byte[4];
        WriteBigEndian(crcBytes, 0, crc ^ 0xFFFFFFFF);
        output.Write(crcBytes, 0, 4);
    }

    private static void WriteBigEndian(byte[] into, int at, uint value)
    {
        into[at] = (byte)(value >> 24);
        into[at + 1] = (byte)(value >> 16);
        into[at + 2] = (byte)(value >> 8);
        into[at + 3] = (byte)value;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }
}
