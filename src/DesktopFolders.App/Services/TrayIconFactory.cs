using System.Buffers.Binary;
using System.IO.Compression;
using Avalonia.Controls;
using Avalonia.Platform;

namespace DesktopFolders.App.Services;

/// <summary>
/// Loads the custom FolderUp app icon from embedded Avalonia resources, falling back to a
/// programmatic icon if the resource cannot be opened.
/// </summary>
public static class TrayIconFactory
{
    private static readonly Uri AppIconUri = new("avares://DesktopFolders.App/Assets/app-icon.png");

    public static WindowIcon CreateDefaultIcon()
    {
        try
        {
            if (AssetLoader.Exists(AppIconUri))
            {
                using Stream stream = AssetLoader.Open(AppIconUri);
                return new WindowIcon(stream);
            }
        }
        catch
        {
            // Fall back to programmatic icon below.
        }

        byte[] pngBytes = BuildTrayIconPng(size: 32);
        using var fallbackStream = new MemoryStream(pngBytes);
        return new WindowIcon(fallbackStream);
    }

    private static byte[] BuildTrayIconPng(int size)
    {
        // RGBA scanlines with filter byte 0 per row.
        int stride = 1 + (size * 4);
        byte[] raw = new byte[size * stride];

        for (int y = 0; y < size; y++)
        {
            int rowStart = y * stride;
            raw[rowStart] = 0; // filter: None

            for (int x = 0; x < size; x++)
            {
                var (r, g, b, a) = SamplePixel(x + 0.5, y + 0.5, size);
                int idx = rowStart + 1 + (x * 4);
                raw[idx] = r;
                raw[idx + 1] = g;
                raw[idx + 2] = b;
                raw[idx + 3] = a;
            }
        }

        byte[] idat;
        using (var compressed = new MemoryStream())
        {
            using (var zlib = new ZLibStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true))
            {
                zlib.Write(raw, 0, raw.Length);
            }

            idat = compressed.ToArray();
        }

        using var png = new MemoryStream();
        // PNG signature
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        // IHDR chunk
        Span<byte> ihdr = stackalloc byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr[..4], (uint)size);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr[4..8], (uint)size);
        ihdr[8] = 8;  // bit depth
        ihdr[9] = 6;  // color type: RGBA
        ihdr[10] = 0; // compression
        ihdr[11] = 0; // filter
        ihdr[12] = 0; // interlace
        WriteChunk(png, "IHDR"u8, ihdr);

        // IDAT chunk
        WriteChunk(png, "IDAT"u8, idat);

        // IEND chunk
        WriteChunk(png, "IEND"u8, []);

        return png.ToArray();
    }

    private static (byte R, byte G, byte B, byte A) SamplePixel(double x, double y, int size)
    {
        // Outer rounded square container (translucent slate-blue).
        if (!InsideRoundedRect(x, y, 2, 2, size - 4, size - 4, 7))
        {
            return (0, 0, 0, 0);
        }

        // 2x2 rounded tiles representing dynamic folder items.
        bool topLeft = InsideRoundedRect(x, y, 6.5, 6.5, 8.5, 8.5, 2.2);
        bool topRight = InsideRoundedRect(x, y, 17, 6.5, 8.5, 8.5, 2.2);
        bool bottomLeft = InsideRoundedRect(x, y, 6.5, 17, 8.5, 8.5, 2.2);
        bool bottomRight = InsideRoundedRect(x, y, 17, 17, 8.5, 8.5, 2.2);

        if (topLeft) return (96, 185, 255, 255);
        if (topRight) return (255, 210, 96, 255);
        if (bottomLeft) return (130, 224, 165, 255);
        if (bottomRight) return (240, 244, 255, 245);

        // Subtle border ring
        if (!InsideRoundedRect(x, y, 3.2, 3.2, size - 6.4, size - 6.4, 5.8))
        {
            return (135, 160, 210, 230);
        }

        // Container fill
        return (40, 52, 74, 240);
    }

    private static bool InsideRoundedRect(double px, double py, double x, double y, double w, double h, double r)
    {
        if (px < x || px > x + w || py < y || py > y + h)
        {
            return false;
        }

        double cx = Math.Clamp(px, x + r, x + w - r);
        double cy = Math.Clamp(py, y + r, y + h - r);
        double dx = px - cx;
        double dy = py - cy;
        return (dx * dx) + (dy * dy) <= r * r;
    }

    private static void WriteChunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> lenBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(lenBytes, (uint)data.Length);
        output.Write(lenBytes);
        output.Write(type);
        output.Write(data);

        uint crc = ComputeCrc32(type, data);
        Span<byte> crcBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crcBytes, crc);
        output.Write(crcBytes);
    }

    private static uint ComputeCrc32(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;
        crc = UpdateCrc(crc, type);
        crc = UpdateCrc(crc, data);
        return crc ^ 0xFFFFFFFF;
    }

    private static uint UpdateCrc(uint crc, ReadOnlySpan<byte> bytes)
    {
        foreach (byte b in bytes)
        {
            crc ^= b;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }

        return crc;
    }
}
