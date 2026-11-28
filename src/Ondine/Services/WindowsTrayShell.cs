using System.Runtime.InteropServices;

namespace Oire.Ondine.Services;

/// <summary>
/// The real <see cref="ITrayShell"/>: <c>Shell_NotifyIconW</c> for the icon, and a native popup menu shown the way
/// Windows asks for a notification icon's menu, so that it gets the keyboard and closes when the user clicks
/// elsewhere.
/// </summary>
internal sealed class WindowsTrayShell: ITrayShell {
    private const uint NimAdd = 0;
    private const uint NimModify = 1;
    private const uint NimDelete = 2;
    private const uint NimSetVersion = 4;
    private const uint NotifyIconVersion4 = 4;

    private const uint NifMessage = 0x01;
    private const uint NifIcon = 0x02;
    private const uint NifTip = 0x04;

    /// <summary>Under version 4 the shell shows the standard tooltip only with this flag.</summary>
    private const uint NifShowTip = 0x80;

    private const uint MfString = 0x0000;
    private const uint MfSeparator = 0x0800;
    private const uint TpmLeftAlign = 0x0000;
    private const uint TpmRightAlign = 0x0008;
    private const uint TpmBottomAlign = 0x0020;
    private const uint TpmRightButton = 0x0002;
    private const uint TpmReturnCmd = 0x0100;
    private const uint TpmLayoutRtl = 0x8000;
    private const int SmMenuDropAlignment = 40;
    private const uint WmNull = 0x0000;

    /// <summary>The longest tooltip <c>szTip</c> holds, its closing null left out.</summary>
    private const int MaxTooltip = 127;

    public bool Add(nint window, uint id, uint callbackMessage, nint icon, string tooltip) {
        var data = Data(window, id, NifMessage | NifIcon | NifTip | NifShowTip);
        data.CallbackMessage = callbackMessage;
        data.Icon = icon;
        data.Tip = Clip(tooltip);
        return Shell_NotifyIcon(NimAdd, ref data);
    }

    public bool SetVersion(nint window, uint id) {
        var data = Data(window, id, 0);
        data.Version = NotifyIconVersion4;
        return Shell_NotifyIcon(NimSetVersion, ref data);
    }

    public bool Modify(nint window, uint id, nint icon, string tooltip) {
        var data = Data(window, id, NifIcon | NifTip | NifShowTip);
        data.Icon = icon;
        data.Tip = Clip(tooltip);
        return Shell_NotifyIcon(NimModify, ref data);
    }

    public bool Delete(nint window, uint id) {
        var data = Data(window, id, 0);
        return Shell_NotifyIcon(NimDelete, ref data);
    }

    public int ShowMenu(nint window, IReadOnlyList<string?> items, int x, int y, bool rightToLeft) {
        ArgumentNullException.ThrowIfNull(items);
        var menu = CreatePopupMenu();
        if (menu == 0) {
            return -1;
        }

        try {
            for (var index = 0; index < items.Count; index++) {
                _ = items[index] is { } label
                    ? AppendMenu(menu, MfString, (nuint)(index + 1), label)
                    : AppendMenu(menu, MfSeparator, 0, null);
            }

            // As Windows asks: the menu's owner in front first, or the menu neither gets the keyboard nor closes
            // when the user clicks elsewhere; and a message to it afterwards, or a second menu closes at once.
            _ = SetForegroundWindow(window);
            var flags = TpmReturnCmd | TpmRightButton | TpmBottomAlign
                | (GetSystemMetrics(SmMenuDropAlignment) != 0 ? TpmRightAlign : TpmLeftAlign)
                | (rightToLeft ? TpmLayoutRtl : 0);
            var chosen = TrackPopupMenuEx(menu, flags, x, y, window, 0);
            _ = PostMessage(window, WmNull, 0, 0);
            return chosen > 0 ? chosen - 1 : -1;
        } finally {
            _ = DestroyMenu(menu);
        }
    }

    private static NotifyIconData Data(nint window, uint id, uint flags) => new() {
        Size = Marshal.SizeOf<NotifyIconData>(),
        Window = window,
        Id = id,
        Flags = flags,
        Tip = "",
        Info = "",
        InfoTitle = "",
    };

    private static string Clip(string tooltip) => tooltip.Length <= MaxTooltip ? tooltip : tooltip[..MaxTooltip];

    [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIcon(uint message, ref NotifyIconData data);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint CreatePopupMenu();

    [DllImport("user32.dll", EntryPoint = "AppendMenuW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AppendMenu(nint menu, uint flags, nuint id, string? item);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyMenu(nint menu);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint window, nint parameters);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint window);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll", EntryPoint = "PostMessageW", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(nint window, uint message, nint wParam, nint lParam);
}
