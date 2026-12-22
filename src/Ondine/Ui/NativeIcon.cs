using System.Runtime.InteropServices;

namespace Oire.Ondine.Ui;

/// <summary>
/// A Windows icon handle (<c>HICON</c>) made from one image of an <c>.ico</c> file, for the notification icon, which
/// the shell takes only as a handle. Windows reads the image itself, a bitmap or a PNG, and Ondine frees the icon.
/// </summary>
internal static class NativeIcon {
    /// <summary>The version <c>CreateIconFromResourceEx</c> asks for.</summary>
    private const uint ResourceVersion = 0x00030000;

    /// <summary><c>IDI_APPLICATION</c>.</summary>
    private static readonly nint IdiApplication = 32512;

    /// <summary>
    /// An icon of <paramref name="size"/> pixels from the image of <paramref name="ico"/> that fits it best, or
    /// Windows' standard application icon when the file can't be read. Free it with <see cref="Destroy"/>.
    /// </summary>
    public static nint FromIco(byte[] ico, int size) {
        ArgumentNullException.ThrowIfNull(ico);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        if (IcoFile.Pick(IcoFile.Frames(ico), size) is not { } frame) {
            return StandardIcon;
        }

        var image = ico.AsSpan(frame.Offset, frame.Length).ToArray();
        var icon = CreateIconFromResourceEx(image, (uint)image.Length, true, ResourceVersion, size, size, 0);
        return icon != 0 ? icon : StandardIcon;
    }

    /// <summary>Windows' shared standard application icon, which is never freed.</summary>
    public static nint StandardIcon => LoadIcon(0, IdiApplication);

    /// <summary>
    /// Frees an icon <see cref="FromIco"/> made; Windows' shared standard icon is left alone, as it says to do.
    /// </summary>
    public static void Destroy(nint icon) {
        if (icon != 0 && icon != StandardIcon) {
            _ = DestroyIcon(icon);
        }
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
