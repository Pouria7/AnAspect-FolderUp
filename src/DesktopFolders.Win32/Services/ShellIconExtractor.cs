using System.Runtime.InteropServices;
using DesktopFolders.Core.Services.Platform;
using DesktopFolders.Win32.Native;

namespace DesktopFolders.Win32.Services;

/// <summary>
/// Extracts shell thumbnails and icons using <see cref="IShellItemImageFactory"/> while preserving alpha via <c>GetDIBits</c>.
/// </summary>
public sealed class ShellIconExtractor : IShellIconExtractor
{
    public ExtractedIconBitmap? ExtractIcon(string itemPath, int size)
    {
        if (string.IsNullOrWhiteSpace(itemPath) || size <= 0)
        {
            return null;
        }

        if (!File.Exists(itemPath) && !Directory.Exists(itemPath))
        {
            return null;
        }

        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
        {
            return ExtractCore(itemPath, size);
        }

        // Shell thumbnail handlers expect an STA apartment.
        ExtractedIconBitmap? result = null;
        var staThread = new Thread(() =>
        {
            result = ExtractCore(itemPath, size);
        });
        staThread.SetApartmentState(ApartmentState.STA);
        staThread.IsBackground = true;
        staThread.Start();
        staThread.Join();

        return result;
    }

    private static ExtractedIconBitmap? ExtractCore(string itemPath, int size)
    {
        IShellItemImageFactory? factory = null;
        IntPtr hBitmap = IntPtr.Zero;

        try
        {
            Guid iid = ShellComGuids.ShellItemImageFactory;
            int hr = Shell32.SHCreateItemFromParsingName(itemPath, IntPtr.Zero, in iid, out factory);
            if (hr != 0 || factory is null)
            {
                return null;
            }

            var requestedSize = new SIZE(size, size);

            // Try thumbnail/image first, fall back to shell icon.
            hr = factory.GetImage(requestedSize, SIIGBF.ResizeToFit | SIIGBF.BiggerSizeOk, out hBitmap);
            if (hr != 0 || hBitmap == IntPtr.Zero)
            {
                hr = factory.GetImage(requestedSize, SIIGBF.IconOnly | SIIGBF.BiggerSizeOk, out hBitmap);
                if (hr != 0 || hBitmap == IntPtr.Zero)
                {
                    return null;
                }
            }

            return ExtractBgraPixels(hBitmap);
        }
        catch
        {
            return null;
        }
        finally
        {
            if (hBitmap != IntPtr.Zero)
            {
                Gdi32.DeleteObject(hBitmap);
            }

            if (factory is not null && Marshal.IsComObject(factory))
            {
                Marshal.FinalReleaseComObject(factory);
            }
        }
    }

    private static ExtractedIconBitmap? ExtractBgraPixels(IntPtr hBitmap)
    {
        if (Gdi32.GetObject(hBitmap, Marshal.SizeOf<Gdi32.BITMAP>(), out Gdi32.BITMAP bitmap) == 0)
        {
            return null;
        }

        int width = bitmap.bmWidth;
        int height = bitmap.bmHeight;
        if (width <= 0 || height <= 0)
        {
            return null;
        }

        int byteCount = checked(width * height * 4);
        byte[] pixels = new byte[byteCount];

        var bmi = new Gdi32.BITMAPINFO
        {
            bmiHeader = new Gdi32.BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<Gdi32.BITMAPINFOHEADER>(),
                biWidth = width,
                biHeight = -height, // negative height produces a top-down DIB
                biPlanes = 1,
                biBitCount = 32,
                biCompression = Gdi32.BI_RGB
            }
        };

        IntPtr hdc = User32.GetDC(IntPtr.Zero);
        if (hdc == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            int scanLines = Gdi32.GetDIBits(hdc, hBitmap, 0, (uint)height, pixels, ref bmi, Gdi32.DIB_RGB_COLORS);
            if (scanLines == 0)
            {
                return null;
            }
        }
        finally
        {
            User32.ReleaseDC(IntPtr.Zero, hdc);
        }

        return new ExtractedIconBitmap(pixels, width, height);
    }
}
