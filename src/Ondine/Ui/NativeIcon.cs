using System.Runtime.InteropServices;
using WxKit;

namespace Oire.Ondine.Ui;

/// <summary>
/// A Windows icon handle (<c>HICON</c>) made from a wxWidgets bitmap, for the notification icon, which the shell
/// takes only as a handle. The pixels are copied into an icon of its own, which Ondine frees.
/// </summary>
internal static class NativeIcon {
    /// <summary>The version <c>CreateIconFromResourceEx</c> asks for.</summary>
    private const uint ResourceVersion = 0x00030000;

    private const int HeaderSize = 40;

    /// <summary><c>IDI_APPLICATION</c>.</summary>
    private static readonly nint IdiApplication = 32512;

    /// <summary>
    /// An icon with <paramref name="bitmap"/>'s pixels and transparency, or Windows' standard application icon when
    /// they can't be read. Free it with <see cref="Destroy"/>.
    /// </summary>
    public static nint From(Bitmap bitmap) {
        ArgumentNullException.ThrowIfNull(bitmap);
        using var image = bitmap.IsOk ? bitmap.ConvertToImage() : null;
        if (image is null || image.Width <= 0 || image.Height <= 0) {
            return LoadIcon(0, IdiApplication);
        }

        var width = image.Width;
        var height = image.Height;
        var hasAlpha = image.HasAlpha;
        var pixels = new byte[width * height * 4];

        // Bottom-up rows of blue, green, red and alpha, as an icon resource stores them.
        for (var y = 0; y < height; y++) {
            var row = (height - 1 - y) * width * 4;
            for (var x = 0; x < width; x++) {
                var at = row + (x * 4);
                var pixel = new Point(x, y);
                var color = image.GetRgb(pixel);
                pixels[at] = color.B;
                pixels[at + 1] = color.G;
                pixels[at + 2] = color.R;
                pixels[at + 3] = hasAlpha ? image.GetAlpha(pixel) : (byte)255;
            }
        }

        var resource = Resource(width, height, pixels);
        var icon = CreateIconFromResourceEx(resource, (uint)resource.Length, true, ResourceVersion, width, height, 0);
        return icon != 0 ? icon : LoadIcon(0, IdiApplication);
    }

    /// <summary>
    /// Frees an icon <see cref="From"/> made; Windows' shared standard icon is left alone, as it says to do.
    /// </summary>
    public static void Destroy(nint icon) {
        if (icon != 0 && icon != LoadIcon(0, IdiApplication)) {
            _ = DestroyIcon(icon);
        }
    }

    /// <summary>
    /// An icon resource: a <c>BITMAPINFOHEADER</c> of twice the height, the 32-bit pixels, then an all-clear AND mask,
    /// since the alpha says what's transparent.
    /// </summary>
    internal static byte[] Resource(int width, int height, byte[] pixels) {
        var maskStride = ((width + 31) / 32) * 4;
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream)) {
            writer.Write(HeaderSize);
            writer.Write(width);
            writer.Write(height * 2);
            writer.Write((short)1);
            writer.Write((short)32);
            writer.Write(0);
            writer.Write(pixels.Length + (maskStride * height));
            writer.Write(0);
            writer.Write(0);
            writer.Write(0);
            writer.Write(0);
            writer.Write(pixels);
            writer.Write(new byte[maskStride * height]);
        }

        return stream.ToArray();
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint CreateIconFromResourceEx(byte[] resource, uint size,
        [MarshalAs(UnmanagedType.Bool)] bool isIcon, uint version, int width, int height, uint flags);

    [DllImport("user32.dll", EntryPoint = "LoadIconW", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint LoadIcon(nint instance, nint name);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(nint icon);
}
