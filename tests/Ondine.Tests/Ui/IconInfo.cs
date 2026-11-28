using System.Runtime.InteropServices;

namespace Oire.Ondine.Tests.Ui;

/// <summary>Windows' <c>ICONINFO</c>, for reading back an icon <see cref="Oire.Ondine.Ui.NativeIcon"/> made.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct IconInfo {
    [MarshalAs(UnmanagedType.Bool)]
    public bool IsIcon;
    public int HotspotX;
    public int HotspotY;
    public nint Mask;
    public nint Color;
}
