using System.Buffers.Binary;
using DesktopFolders.Abstractions.Icons;

namespace DesktopFolders.Core.Icons;

/// <summary>
/// Encodes one or more square PNG frames into a standard multi-resolution Windows <c>.ico</c> file.
/// </summary>
public static class IcoEncoder
{
    public static byte[] Encode(IReadOnlyList<RenderedIconResult> frames)
    {
        ArgumentNullException.ThrowIfNull(frames);

        if (frames.Count == 0)
        {
            throw new ArgumentException("At least one icon frame is required.", nameof(frames));
        }

        const int headerSize = 6;
        const int entrySize = 16;

        int imageDataOffset = headerSize + (entrySize * frames.Count);
        int totalSize = imageDataOffset;
        foreach (var frame in frames)
        {
            totalSize = checked(totalSize + frame.PngBytes.Length);
        }

        byte[] ico = new byte[totalSize];
        Span<byte> span = ico.AsSpan();

        // ICONDIR header
        BinaryPrimitives.WriteUInt16LittleEndian(span[0..2], 0); // reserved
        BinaryPrimitives.WriteUInt16LittleEndian(span[2..4], 1); // type: 1 = ICO
        BinaryPrimitives.WriteUInt16LittleEndian(span[4..6], (ushort)frames.Count);

        int currentOffset = imageDataOffset;
        for (int i = 0; i < frames.Count; i++)
        {
            var frame = frames[i];
            int entryPos = headerSize + (i * entrySize);

            span[entryPos] = frame.Width >= 256 ? (byte)0 : (byte)frame.Width;
            span[entryPos + 1] = frame.Height >= 256 ? (byte)0 : (byte)frame.Height;
            span[entryPos + 2] = 0; // color palette count
            span[entryPos + 3] = 0; // reserved
            BinaryPrimitives.WriteUInt16LittleEndian(span[(entryPos + 4)..(entryPos + 6)], 1);  // color planes
            BinaryPrimitives.WriteUInt16LittleEndian(span[(entryPos + 6)..(entryPos + 8)], 32); // bits per pixel
            BinaryPrimitives.WriteUInt32LittleEndian(span[(entryPos + 8)..(entryPos + 12)], (uint)frame.PngBytes.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(span[(entryPos + 12)..(entryPos + 16)], (uint)currentOffset);

            frame.PngBytes.CopyTo(span.Slice(currentOffset, frame.PngBytes.Length));
            currentOffset += frame.PngBytes.Length;
        }

        return ico;
    }
}
