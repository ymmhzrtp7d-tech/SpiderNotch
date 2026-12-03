// AppIcons.cs
// Sharp icons and thumbnails from Windows' own shell (the same pictures File
// Explorer shows): app icons for the switcher, file thumbnails for the Cocoon.

using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SpiderNotch.Windows.Native;

namespace SpiderNotch.Windows.Island;

internal static class AppIcons
{
    private static readonly Dictionary<string, BitmapSource?> cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The icon of a program or file, at about <paramref name="pixels"/> pixels.</summary>
    public static BitmapSource? ForFile(string path, int pixels = 96) => Shell(path, pixels, iconOnly: true);

    /// <summary>A preview of a file (a photo, a PDF page…), or its icon when there's none.</summary>
    public static BitmapSource? Thumbnail(string path, int pixels = 128) => Shell(path, pixels, iconOnly: false);

    public static void Forget(string path)
    {
        foreach (var key in cache.Keys.Where(k => k.StartsWith(path + "|", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            cache.Remove(key);
        }
    }

    private static BitmapSource? Shell(string path, int pixels, bool iconOnly)
    {
        var key = $"{path}|{pixels}|{iconOnly}";
        if (cache.TryGetValue(key, out var cached)) return cached;
        BitmapSource? image = null;
        try
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var factory) == 0 && factory != null)
            {
                var flags = iconOnly ? SIIGBF_ICONONLY : SIIGBF_RESIZETOFIT;
                if (factory.GetImage(new SIZE { cx = pixels, cy = pixels }, flags, out var bitmap) == 0 && bitmap != IntPtr.Zero)
                {
                    image = FromHBitmap(bitmap);
                    DeleteObject(bitmap);
                }
                Marshal.ReleaseComObject(factory);
            }
        }
        catch
        {
            image = null;
        }
        if (image == null && iconOnly)
        {
            try
            {
                using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
                if (icon != null)
                {
                    image = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    image.Freeze();
                }
            }
            catch
            {
                image = null;
            }
        }
        if (cache.Count > 400) cache.Clear();
        cache[key] = image;
        return image;
    }

    /// <summary>A window's own icon (for apps whose program file has none, like Store apps).</summary>
    public static BitmapSource? ForWindow(IntPtr hwnd)
    {
        try
        {
            Win32.SendMessageTimeout(hwnd, Win32.WM_GETICON, new IntPtr(Win32.ICON_BIG), IntPtr.Zero, 0x0002, 200, out var icon);
            if (icon == IntPtr.Zero) Win32.SendMessageTimeout(hwnd, Win32.WM_GETICON, new IntPtr(Win32.ICON_SMALL2), IntPtr.Zero, 0x0002, 200, out icon);
            if (icon == IntPtr.Zero) icon = Win32.GetClassLongPtr(hwnd, Win32.GCLP_HICON);
            if (icon == IntPtr.Zero) return null;
            var image = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>A 32-bit shell bitmap (premultiplied, maybe stored bottom-up) → a WPF picture that keeps its transparency.</summary>
    private static BitmapSource? FromHBitmap(IntPtr bitmap)
    {
        if (GetObject(bitmap, Marshal.SizeOf<BITMAP>(), out var info) == 0 || info.bmBitsPixel != 32 || info.bmBits == IntPtr.Zero)
        {
            var fallback = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            fallback.Freeze();
            return fallback;
        }
        var width = info.bmWidth;
        var height = Math.Abs(info.bmHeight);
        var stride = width * 4;
        var pixels = new byte[stride * height];
        Marshal.Copy(info.bmBits, pixels, 0, pixels.Length);
        if (info.bmHeight > 0)
        {
            // Bottom-up: flip it.
            var flipped = new byte[pixels.Length];
            for (var row = 0; row < height; row++) Buffer.BlockCopy(pixels, row * stride, flipped, (height - 1 - row) * stride, stride);
            pixels = flipped;
        }
        // Some icons come without any transparency information: treat them as solid.
        var anyAlpha = false;
        for (var i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] != 0)
            {
                anyAlpha = true;
                break;
            }
        }
        var format = anyAlpha ? PixelFormats.Pbgra32 : PixelFormats.Bgr32;
        var image = BitmapSource.Create(width, height, 96, 96, format, null, pixels, stride);
        image.Freeze();
        return image;
    }

    private const int SIIGBF_RESIZETOFIT = 0x00;
    private const int SIIGBF_ICONONLY = 0x04;

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE
    {
        public int cx;
        public int cy;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAP
    {
        public int bmType;
        public int bmWidth;
        public int bmHeight;
        public int bmWidthBytes;
        public ushort bmPlanes;
        public ushort bmBitsPixel;
        public IntPtr bmBits;
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(SIZE size, int flags, out IntPtr bitmap);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid riid,
                                                          [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory? item);

    [DllImport("gdi32.dll")]
    private static extern int GetObject(IntPtr handle, int size, out BITMAP bitmap);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr handle);
}
