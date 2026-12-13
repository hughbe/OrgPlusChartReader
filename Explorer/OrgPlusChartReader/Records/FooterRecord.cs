using System.ComponentModel;
using System.Runtime.InteropServices;

namespace OrgPlusChartReader;

/// <summary>
/// The footer record (0x0FFF): the last 14 bytes of the file.
/// </summary>
public class FooterRecord : OrganizationChartRecord
{
    public ushort Size { get; set; }

    /// <summary>
    /// The sum of every byte before the footer, modulo 2^16.
    /// </summary>
    [TypeConverter(typeof(HexTypeConverter))]
    public ushort ByteSum { get; set; }

    /// <summary>
    /// The rotate-and-XOR checksum of every byte before the footer. See <see cref="ComputeChecksums"/>.
    /// </summary>
    [TypeConverter(typeof(HexTypeConverter))]
    public ushort RotateXorChecksum { get; set; }

    /// <summary>
    /// The offset of the footer, which is the length of the file minus 14.
    /// </summary>
    [TypeConverter(typeof(HexTypeConverter))]
    public uint FileSize { get; set; }

    internal FooterRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        int offset = 0;

        Size = ReadUInt16(offset);
        offset += 2;

        ByteSum = ReadUInt16(offset);
        offset += 2;

        RotateXorChecksum = ReadUInt16(offset);
        offset += 2;

        FileSize = ReadUInt32(offset);
    }

    /// <summary>
    /// Computes the two footer checksums over <paramref name="count"/> bytes of <paramref name="data"/>,
    /// starting at the beginning of the file.
    /// </summary>
    public static (ushort ByteSum, ushort RotateXorChecksum) ComputeChecksums(byte[] data, int count)
    {
        if (data == null)
        {
            throw new ArgumentNullException(nameof(data));
        }

        if (count < 0 || count > data.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(count));
        }

        // The program adds each byte to the sum, XORs it into the other and rotates that left one bit. So byte i ends up
        // rotated count - i times, and since sixteen rotations leave a u16 as it was, the bytes at the same place modulo 16
        // can be XORed together first and rotated once. That takes the bytes sixteen at a time, with the sum in lanes.
        var bytes = new ReadOnlySpan<byte>(data, 0, count);
        Span<byte> places = stackalloc byte[16];
        uint sum = 0;
        int done = 0;
        if (BitConverter.IsLittleEndian)
        {
            var words = MemoryMarshal.Cast<byte, ulong>(bytes.Slice(0, count & ~15));
            ulong low = 0, high = 0;
            for (int start = 0; start < words.Length; start += Flush)
            {
                // Four 16-bit sums of the bytes in pairs, which can't overflow before the next flush.
                ulong lanes = 0;
                int end = Math.Min(words.Length, start + Flush);
                for (int i = start; i < end; i += 2)
                {
                    ulong a = words[i], b = words[i + 1];
                    low ^= a;
                    high ^= b;
                    lanes += (a & 0x00FF00FF00FF00FF) + ((a >> 8) & 0x00FF00FF00FF00FF) +
                             (b & 0x00FF00FF00FF00FF) + ((b >> 8) & 0x00FF00FF00FF00FF);
                }

                sum += (uint)(lanes & 0xFFFF) + (uint)((lanes >> 16) & 0xFFFF) + (uint)((lanes >> 32) & 0xFFFF) + (uint)(lanes >> 48);
            }

            for (int i = 0; i < 8; i++)
            {
                places[i] = (byte)(low >> (8 * i));
                places[8 + i] = (byte)(high >> (8 * i));
            }

            done = count & ~15;
        }

        for (int i = done; i < count; i++)
        {
            sum += bytes[i];
            places[i & 15] ^= bytes[i];
        }

        int rotateXor = 0;
        for (int place = 0; place < 16; place++)
        {
            int turns = (count - place) & 15;
            rotateXor ^= (places[place] << turns) | (places[place] >> (16 - turns));
        }

        return ((ushort)sum, (ushort)rotateXor);
    }

    // Words of eight bytes summed in 16-bit lanes before the lanes are added up: each pair of words adds at most 4 * 255
    // to a lane, so 32 pairs stay below 65,536.
    private const int Flush = 64;
}
