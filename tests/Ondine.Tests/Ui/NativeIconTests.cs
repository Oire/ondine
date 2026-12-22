using System.Buffers.Binary;
using System.Runtime.InteropServices;
using AwesomeAssertions;
using Oire.Ondine.Ui;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary><see cref="NativeIcon"/>: one image of an <c>.ico</c> file, made into the handle the shell takes.</summary>
public sealed class NativeIconTests {
    [Theory]
    [InlineData(16)]
    [InlineData(24)]
    [InlineData(32)]
    public void OndinesIcon_BecomesAnIconOfTheSizeAskedFor(int size) {
        var icon = NativeIcon.FromIco(AppIcon.File!, size);
        try {
            icon.Should().NotBe(NativeIcon.StandardIcon, "the file's own image was used");
            SizeOf(icon).Should().Be((size, size));
        } finally {
            NativeIcon.Destroy(icon);
        }
    }

    [Fact]
    public Task AnImageStoredAsPng_IsReadToo() => Gui.Run(() => {
        // Windows' own large icons, and SIC!'s from 1.2, keep their 256-pixel image as a PNG file.
        Image.AddPngHandler();
        using var image = new Image(32, 32);
        image.InitAlpha();
        using var png = new MemoryStream();
        image.Save(png, BitmapType.Png);
        var ico = IcoFileTests.Ico((32, (int)png.Length));
        png.ToArray().CopyTo(ico, BinaryPrimitives.ReadInt32LittleEndian(ico.AsSpan(6 + 12)));

        var icon = NativeIcon.FromIco(ico, 32);
        try {
            icon.Should().NotBe(NativeIcon.StandardIcon);
            SizeOf(icon).Should().Be((32, 32));
        } finally {
            NativeIcon.Destroy(icon);
        }
    });

    [Fact]
    public void AFileThatIsntAnIcon_GivesWindowsStandardIcon() =>
        NativeIcon.FromIco([1, 2, 3], 16).Should().Be(NativeIcon.StandardIcon);

    [Fact]
    public void AnImageWindowsCantRead_GivesWindowsStandardIcon() =>
        NativeIcon.FromIco(IcoFileTests.Ico((16, 10)), 16).Should().Be(NativeIcon.StandardIcon,
            "ten zero bytes are neither a bitmap nor a PNG");

    [Fact]
    public void WindowsStandardIcon_IsNeverFreed() {
        var icon = NativeIcon.StandardIcon;

        NativeIcon.Destroy(icon);
        NativeIcon.Destroy(0);
        GetIconInfo(icon, out var info).Should().BeTrue("the shared icon is still there");
        _ = DeleteObject(info.Mask);
        _ = DeleteObject(info.Color);
    }

    [Fact]
    public void ANullFile_IsRefused() =>
        FluentActions.Invoking(static () => NativeIcon.FromIco(null!, 16)).Should().Throw<ArgumentNullException>();

    [Fact]
    public void ASizeOfZero_IsRefused() =>
        FluentActions.Invoking(static () => NativeIcon.FromIco(AppIcon.File!, 0))
            .Should().Throw<ArgumentOutOfRangeException>();

    /// <summary>The width and height of <paramref name="icon"/>'s color bitmap.</summary>
    internal static (int Width, int Height) SizeOf(nint icon) {
        GetIconInfo(icon, out var info).Should().BeTrue();
        try {
            GetObject(info.Color, Marshal.SizeOf<BitmapHeader>(), out var header).Should().BeGreaterThan(0);
            return (header.Width, header.Height);
        } finally {
            _ = DeleteObject(info.Mask);
            _ = DeleteObject(info.Color);
        }
    }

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
}
