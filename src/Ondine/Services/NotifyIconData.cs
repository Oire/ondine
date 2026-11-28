using System.Runtime.InteropServices;

namespace Oire.Ondine.Services;

/// <summary>Windows' <c>NOTIFYICONDATAW</c>, as <see cref="WindowsTrayShell"/> hands it to <c>Shell_NotifyIconW</c>.</summary>
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal struct NotifyIconData {
    public int Size;
    public nint Window;
    public uint Id;
    public uint Flags;
    public uint CallbackMessage;
    public nint Icon;

    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
    public string Tip;

    public uint State;
    public uint StateMask;

    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
    public string Info;

    /// <summary><c>uTimeout</c> or <c>uVersion</c>, which share their place.</summary>
    public uint Version;

    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
    public string InfoTitle;

    public uint InfoFlags;
    public Guid Item;
    public nint BalloonIcon;
}
