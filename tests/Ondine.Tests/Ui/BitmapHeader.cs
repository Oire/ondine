using System.Runtime.InteropServices;

namespace Oire.Ondine.Tests.Ui;

/// <summary>Windows' <c>BITMAP</c>, for reading back the size of an icon's picture.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct BitmapHeader {
    public int Type;
    public int Width;
    public int Height;
    public int WidthBytes;
    public short Planes;
    public short BitsPixel;
    public nint Bits;
}
