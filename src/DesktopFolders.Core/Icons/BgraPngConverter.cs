using System.Runtime.InteropServices;
using DesktopFolders.Core.Services.Platform;
using SkiaSharp;

namespace DesktopFolders.Core.Icons;

/// <summary>
/// Converts raw top-down 32-bit BGRA bitmaps extracted from Win32 into PNG bytes.
/// </summary>
public static class BgraPngConverter
{
    public static byte[] ToPngBytes(ExtractedIconBitmap bitmap)
    {
        ArgumentNullException.ThrowIfNull(bitmap);

        if (bitmap.Width <= 0 || bitmap.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bitmap), "Bitmap dimensions must be positive.");
        }

        int expectedLength = checked(bitmap.Width * bitmap.Height * 4);
        if (bitmap.BgraPixels.Length < expectedLength)
        {
            throw new ArgumentException("BGRA buffer is smaller than expected for the given dimensions.", nameof(bitmap));
        }

        byte[] pixels = NormalizeLegacyAlphaIfNeeded(bitmap.BgraPixels, expectedLength);

        var info = new SKImageInfo(bitmap.Width, bitmap.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var skBitmap = new SKBitmap(info);
        Marshal.Copy(pixels, 0, skBitmap.GetPixels(), expectedLength);

        using var image = SKImage.FromBitmap(skBitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static byte[] NormalizeLegacyAlphaIfNeeded(byte[] source, int length)
    {
        bool anyAlpha = false;
        bool anyRgb = false;

        for (int i = 0; i < length; i += 4)
        {
            if (source[i + 3] != 0)
            {
                anyAlpha = true;
                break;
            }

            if (source[i] != 0 || source[i + 1] != 0 || source[i + 2] != 0)
            {
                anyRgb = true;
            }
        }

        if (anyAlpha || !anyRgb)
        {
            return source;
        }

        // Legacy non-alpha HBITMAP icons have all alpha bytes set to 0.
        byte[] copy = new byte[length];
        Buffer.BlockCopy(source, 0, copy, 0, length);
        for (int i = 0; i < length; i += 4)
        {
            if (copy[i] != 0 || copy[i + 1] != 0 || copy[i + 2] != 0)
            {
                copy[i + 3] = 255;
            }
        }

        return copy;
    }
}
