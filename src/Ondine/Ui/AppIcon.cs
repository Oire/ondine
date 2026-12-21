using System.Runtime.InteropServices;
using Serilog;
using WxKit;

namespace Oire.Ondine.Ui;

/// <summary>
/// Ondine's icon, <c>ondine.ico</c>, embedded in the assembly: every size of it for a window, and the size Windows
/// shows small icons at for the tray. <c>ApplicationIcon</c> puts the same file in the exe, for File Explorer,
/// shortcuts and the taskbar, but a window and the tray each need their own copy.
/// </summary>
internal static class AppIcon {
    /// <summary>The icon's name among the assembly's resources.</summary>
    internal const string ResourceName = "ondine.ico";

    /// <summary><c>SM_CXSMICON</c>: the width of a small icon, as the tray shows it.</summary>
    private const int SmallIconWidth = 49;

    private static readonly ILogger Logger = Log.ForContext(typeof(AppIcon));

    private static readonly Lazy<byte[]?> Contents = new(Read);

    /// <summary>The <c>.ico</c> file's bytes, or null when the assembly doesn't carry it.</summary>
    internal static byte[]? File => Contents.Value;

    /// <summary>The width Windows shows small icons at, such as 16 pixels at 100% scaling and 24 at 150%.</summary>
    internal static int SmallIconSize => Math.Max(GetSystemMetrics(SmallIconWidth), 16);

    /// <summary>
    /// Every size of the icon, for <see cref="TopLevelWindow.Icons"/>, so the title bar, the taskbar and Alt+Tab each
    /// take the size that fits; none when the icon can't be read, and the window keeps wxWidgets' own.
    /// </summary>
    public static IReadOnlyList<Icon> ForWindow() {
        if (File is not { } ico) {
            return [];
        }

        // Both, since an .ico can hold its 256-pixel image as PNG. Adding a handler twice keeps the first.
        Image.AddIconHandler();
        Image.AddPngHandler();
        List<Icon> icons = [];
        var count = IcoFile.Frames(ico).Count;
        for (var index = 0; index < count; index++) {
            try {
                using var stream = new MemoryStream(ico, writable: false);
                using var image = Image.FromStream(stream, BitmapType.Ico, index);
                using var bitmap = new Bitmap(image);
                icons.Add(Icon.FromBitmap(bitmap));
            } catch (IOException ex) {
                Logger.Warning(ex, "App icon: image {Index} of {Resource} couldn't be read", index, ResourceName);
            }
        }

        return icons;
    }

    /// <summary>
    /// The icon at the size Windows shows small icons at, for the tray, or Windows' standard application icon when it
    /// can't be read. Free it with <see cref="NativeIcon.Destroy"/>.
    /// </summary>
    public static nint ForTray() => File is { } ico ? NativeIcon.FromIco(ico, SmallIconSize) : NativeIcon.StandardIcon;

    private static byte[]? Read() {
        using var stream = typeof(AppIcon).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null) {
            Logger.Warning("App icon: the assembly has no {Resource} resource", ResourceName);
            return null;
        }

        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetSystemMetrics(int index);
}
