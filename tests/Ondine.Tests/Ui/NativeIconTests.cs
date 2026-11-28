using System.Runtime.InteropServices;
using AwesomeAssertions;
using Oire.Ondine.Ui;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary><see cref="NativeIcon"/>: the tray icon's picture, made into the handle the shell takes.</summary>
public sealed class NativeIconTests {
    private const int StandardApplicationIcon = 32512;

    [Fact]
    public Task TheTrayPicture_BecomesAnIconOfItsSize() => Gui.Run(() => {
        using var bitmap = ArtProvider.GetBitmap(ArtId.GoDown, ArtClient.Other, new Size(16, 16));
        bitmap.Should().NotBeNull();

        var icon = NativeIcon.From(bitmap!);
        try {
            icon.Should().NotBe(0);
            icon.Should().NotBe(LoadIcon(0, StandardApplicationIcon), "the picture's own pixels were used");
            GetIconInfo(icon, out var info).Should().BeTrue();
            try {
                info.IsIcon.Should().BeTrue();
                GetObject(info.Color, Marshal.SizeOf<BitmapHeader>(), out var header).Should().BeGreaterThan(0);
                (header.Width, header.Height).Should().Be((16, 16));
            } finally {
                _ = DeleteObject(info.Mask);
                _ = DeleteObject(info.Color);
            }
        } finally {
            NativeIcon.Destroy(icon);
        }
    });

    [Fact]
    public Task ABitmapWithNothingInIt_GivesWindowsStandardIcon_WhichIsNeverFreed() => Gui.Run(() => {
        using var empty = new Bitmap();

        var icon = NativeIcon.From(empty);

        icon.Should().Be(LoadIcon(0, StandardApplicationIcon));
        NativeIcon.Destroy(icon);
        NativeIcon.Destroy(0);
        GetIconInfo(icon, out var info).Should().BeTrue("the shared icon is still there");
        _ = DeleteObject(info.Mask);
        _ = DeleteObject(info.Color);
    });

    [Fact]
    public void TheResource_HasTheHeaderThePixelsAndTheMask() {
        var pixels = new byte[3 * 2 * 4];

        var resource = NativeIcon.Resource(3, 2, pixels);

        // A 40-byte header, the 32-bit pixels, then a 1-bit mask with each row padded to 4 bytes.
        resource.Should().HaveCount(40 + pixels.Length + (4 * 2));
        BitConverter.ToInt32(resource, 0).Should().Be(40);
        BitConverter.ToInt32(resource, 4).Should().Be(3);
        BitConverter.ToInt32(resource, 8).Should().Be(4, "an icon's header counts the mask's height too");
        BitConverter.ToInt16(resource, 14).Should().Be(32);
    }

    [Fact]
    public void ANullBitmap_IsRefused() =>
        FluentActions.Invoking(static () => NativeIcon.From(null!)).Should().Throw<ArgumentNullException>();

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetIconInfo(nint icon, out IconInfo info);

    [DllImport("gdi32.dll", EntryPoint = "GetObjectW", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetObject(nint handle, int size, out BitmapHeader header);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(nint handle);

    [DllImport("user32.dll", EntryPoint = "LoadIconW", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint LoadIcon(nint instance, nint name);
}
