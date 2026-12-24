using System.Runtime.InteropServices;
using DesktopFolders.Core.Services.Platform;
using DesktopFolders.Win32.Native;

namespace DesktopFolders.Win32.Services;

/// <summary>
/// Extracts shell thumbnails and icons using <see cref="IShellItemImageFactory"/> with a
/// <c>SHGetFileInfoW</c> + <c>DrawIconEx</c> fallback so shortcuts (e.g. Unity, custom launchers)
/// always resolve a crisp alpha-preserved bitmap.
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
        ExtractedIconBitmap? bitmap = TryExtractViaImageFactory(itemPath, size, SIIGBF.ResizeToFit | SIIGBF.BiggerSizeOk);
        if (bitmap is not null && !IsBlankBitmap(bitmap))
        {
            return bitmap;
        }

        bitmap = TryExtractViaImageFactory(itemPath, size, SIIGBF.IconOnly);
        if (bitmap is not null && !IsBlankBitmap(bitmap))
        {
            return bitmap;
        }

        bitmap = TryExtractViaSHGetFileInfo(itemPath, size);
        if (bitmap is not null && !IsBlankBitmap(bitmap))
        {
            return bitmap;
        }

        return null;
    }

    private static ExtractedIconBitmap? TryExtractViaImageFactory(string itemPath, int size, SIIGBF flags)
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

            hr = factory.GetImage(new SIZE(size, size), flags, out hBitmap);
            if (hr != 0 || hBitmap == IntPtr.Zero)
            {
                return null;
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

    private static ExtractedIconBitmap? TryExtractViaSHGetFileInfo(string itemPath, int size)
    {
        IntPtr hIcon = IntPtr.Zero;
        IntPtr screenDc = IntPtr.Zero;
        IntPtr memDc = IntPtr.Zero;
        IntPtr hDib = IntPtr.Zero;
        IntPtr oldObj = IntPtr.Zero;

        try
        {
            IntPtr ok = Shell32.SHGetFileInfoW(
                itemPath,
                0,
                out Shell32.SHFILEINFOW info,
                (uint)Marshal.SizeOf<Shell32.SHFILEINFOW>(),
                Shell32.SHGFI_ICON | Shell32.SHGFI_LARGEICON);

            if (ok == IntPtr.Zero || info.hIcon == IntPtr.Zero)
            {
                return null;
            }

            hIcon = info.hIcon;
            int drawSize = Math.Clamp(size, 32, 128);

            screenDc = User32.GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero)
            {
                return null;
            }

            memDc = Gdi32.CreateCompatibleDC(screenDc);
            if (memDc == IntPtr.Zero)
            {
                return null;
            }

            var bmi = new Gdi32.BITMAPINFO
            {
                bmiHeader = new Gdi32.BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf<Gdi32.BITMAPINFOHEADER>(),
                    biWidth = drawSize,
                    biHeight = -drawSize, // top-down DIB
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = Gdi32.BI_RGB
                }
            };

            hDib = Gdi32.CreateDIBSection(memDc, ref bmi, Gdi32.DIB_RGB_COLORS, out IntPtr bitsPtr, IntPtr.Zero, 0);
            if (hDib == IntPtr.Zero || bitsPtr == IntPtr.Zero)
            {
                return null;
            }

            oldObj = Gdi32.SelectObject(memDc, hDib);
            if (!User32.DrawIconEx(memDc, 0, 0, hIcon, drawSize, drawSize, 0, IntPtr.Zero, User32.DI_NORMAL))
            {
                return null;
            }

            int byteCount = checked(drawSize * drawSize * 4);
            byte[] pixels = new byte[byteCount];
            Marshal.Copy(bitsPtr, pixels, 0, byteCount);
            return new ExtractedIconBitmap(pixels, drawSize, drawSize);
        }
        catch
        {
            return null;
        }
        finally
        {
            if (oldObj != IntPtr.Zero && memDc != IntPtr.Zero)
            {
                Gdi32.SelectObject(memDc, oldObj);
            }

            if (hDib != IntPtr.Zero)
            {
                Gdi32.DeleteObject(hDib);
            }

            if (memDc != IntPtr.Zero)
            {
                Gdi32.DeleteDC(memDc);
            }

            if (screenDc != IntPtr.Zero)
            {
                User32.ReleaseDC(IntPtr.Zero, screenDc);
            }

            if (hIcon != IntPtr.Zero)
            {
                User32.DestroyIcon(hIcon);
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

    private static bool IsBlankBitmap(ExtractedIconBitmap bitmap)
    {
        byte[] pixels = bitmap.BgraPixels;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i] != 0 || pixels[i + 1] != 0 || pixels[i + 2] != 0 || pixels[i + 3] != 0)
            {
                return false;
            }
        }

        return true;
    }
}
