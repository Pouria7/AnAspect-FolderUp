using System.Buffers.Binary;
using DesktopFolders.Abstractions.Icons;
using DesktopFolders.Core.Icons;

namespace DesktopFolders.Tests;

public sealed class IcoEncoderTests
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    [Fact]
    public void Encode_MultiResolutionFrames_WritesValidIcoHeaderAndEntries()
    {
        var renderer = new AdaptiveIconLayoutRenderer();
        int[] sizes = [256, 64, 48, 32];
        var frames = sizes
            .Select(s => renderer.Render(new IconLayoutRequest(s, [], IsDarkTheme: true)))
            .ToList();

        byte[] ico = IcoEncoder.Encode(frames);

        // ICONDIR header
        Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(0, 2)));
        Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(2, 2)));
        Assert.Equal(4, BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(4, 2)));

        for (int i = 0; i < sizes.Length; i++)
        {
            int entryPos = 6 + (i * 16);
            byte expectedDimByte = sizes[i] == 256 ? (byte)0 : (byte)sizes[i];

            Assert.Equal(expectedDimByte, ico[entryPos]);
            Assert.Equal(expectedDimByte, ico[entryPos + 1]);
            Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(entryPos + 4, 2)));
            Assert.Equal(32, BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(entryPos + 6, 2)));

            uint dataSize = BinaryPrimitives.ReadUInt32LittleEndian(ico.AsSpan(entryPos + 8, 4));
            uint dataOffset = BinaryPrimitives.ReadUInt32LittleEndian(ico.AsSpan(entryPos + 12, 4));

            Assert.Equal((uint)frames[i].PngBytes.Length, dataSize);
            Assert.Equal(PngSignature, ico.AsSpan((int)dataOffset, PngSignature.Length).ToArray());
        }
    }
}
