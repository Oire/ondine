using System.Runtime.InteropServices;
using AwesomeAssertions;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// Saves a picture of a shown window, its title bar included, as a PNG file. Windows draws the window itself into
/// the picture (<c>PrintWindow</c>), so whatever covers it on the screen stays out, and so does the desktop around it.
/// </summary>
/// <remarks>
/// wxKit's <see cref="WindowDC"/> copies from the screen instead: other windows over the one captured come out in the
/// picture, and its pixels have no alpha, so text is transparent in a PNG. The picture is handed to wxKit as a BMP,
/// and saved as a PNG through wxKit's PNG handler.
/// </remarks>
internal static class WindowCapture {
    /// <summary>PrintWindow's flag that includes what DirectComposition draws, as the screen shows it.</summary>
    private const uint RenderFullContent = 2;

    /// <summary>DWMWA_EXTENDED_FRAME_BOUNDS: the window's visible bounds, without its resize borders.</summary>
    private const uint ExtendedFrameBounds = 9;

    private const int BytesPerPixel = 4;

    /// <summary>Saves <paramref name="window"/> to <paramref name="path"/> as a PNG file.</summary>
    public static void SaveAsPng(TopLevelWindow window, string path) {
        ArgumentNullException.ThrowIfNull(window);

        // Without the PNG handler, saving shows a modal "no handler" message and waits for someone to close it.
        Image.AddPngHandler();
        Image.ImageExtensionWildcard.Should().Contain("*.png", "saving a PNG must not wait on a message box");

        var handle = window.NativeHandle;
        var bounds = new int[4];
        GetWindowRect(handle, bounds).Should().BeTrue();
        var visible = new int[4];
        if (DwmGetWindowAttribute(handle, ExtendedFrameBounds, visible, sizeof(int) * 4) != 0) {
            visible = bounds;
        }

        var width = bounds[2] - bounds[0];
        var height = bounds[3] - bounds[1];
        var pixels = Print(handle, width, height);

        // A right-to-left window comes out mirrored, as it draws into a left-to-right bitmap; it's turned back
        // when written.
        var mirrored = window.LayoutDirection == LayoutDirection.RightToLeft;

        // Only the part Windows shows: the resize borders around it are invisible, and come out black.
        var left = Math.Clamp(visible[0] - bounds[0], 0, width);
        var top = Math.Clamp(visible[1] - bounds[1], 0, height);
        var right = Math.Clamp(visible[2] - bounds[0], left, width);
        var bottom = Math.Clamp(visible[3] - bounds[1], top, height);
        if (mirrored) {
            (left, right) = (width - right, width - left);
        }

        using var bmp = new MemoryStream();
        WriteBmp(bmp, pixels, width, new Rect(left, top, right - left, bottom - top), mirrored);
        bmp.Position = 0;
        using var image = new Image();
        image.LoadFile(bmp, BitmapType.Bmp).Should().BeTrue();
        image.SaveFile(path, BitmapType.Png).Should().BeTrue();
    }

    /// <summary>Has Windows draw the window into a 32-bit top-down bitmap, and returns its pixels.</summary>
    private static byte[] Print(nint handle, int width, int height) {
        var screen = GetDC(0);
        var memory = CreateCompatibleDC(screen);
        // BITMAPINFO: the 40-byte header, a top-down 32-bit BI_RGB bitmap, and the one color entry it ends with.
        int[] info = [40, width, -height, 1 | (32 << 16), 0, 0, 0, 0, 0, 0, 0];
        var bitmap = CreateDIBSection(memory, info, 0, out var bits, 0, 0);
        try {
            bitmap.Should().NotBe(0);
            var previous = SelectObject(memory, bitmap);
            PrintWindow(handle, memory, RenderFullContent).Should().BeTrue();
            SelectObject(memory, previous);

            var pixels = new byte[width * height * BytesPerPixel];
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            return pixels;
        } finally {
            DeleteObject(bitmap).Should().BeTrue();
            DeleteDC(memory).Should().BeTrue();
            ReleaseDC(0, screen).Should().Be(1, "the screen's DC is given back");
        }
    }

    /// <summary>
    /// Writes the <paramref name="part"/> of 32-bit pixels as a 24-bit BMP file, whose rows go from the bottom up,
    /// turned right to left when <paramref name="mirror"/> is set.
    /// </summary>
    private static void WriteBmp(Stream stream, byte[] pixels, int stride, Rect part, bool mirror) {
        var (left, top, width, height) = part;
        var row = ((width * 3) + 3) & ~3;
        var imageSize = row * height;
        using var writer = new BinaryWriter(stream, System.Text.Encoding.ASCII, leaveOpen: true);
        writer.Write((byte)'B');
        writer.Write((byte)'M');
        writer.Write(14 + 40 + imageSize);
        writer.Write(0);
        writer.Write(14 + 40);
        writer.Write(40);
        writer.Write(width);
        writer.Write(height);
        writer.Write((short)1);
        writer.Write((short)24);
        writer.Write(0);
        writer.Write(imageSize);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);

        var line = new byte[row];
        for (var y = top + height - 1; y >= top; y--) {
            for (var x = 0; x < width; x++) {
                var source = ((y * stride) + left + (mirror ? width - 1 - x : x)) * BytesPerPixel;
                line[x * 3] = pixels[source];
                line[(x * 3) + 1] = pixels[source + 1];
                line[(x * 3) + 2] = pixels[source + 2];
            }

            writer.Write(line);
        }
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint window, [Out] int[] rect);

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int DwmGetWindowAttribute(nint window, uint attribute, [Out] int[] value, int size);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PrintWindow(nint window, nint dc, uint flags);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint GetDC(nint window);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int ReleaseDC(nint window, nint dc);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint CreateCompatibleDC(nint dc);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint CreateDIBSection(nint dc, [In] int[] info, uint usage, out nint bits, nint section,
        uint offset);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint SelectObject(nint dc, nint item);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(nint item);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(nint dc);
}
