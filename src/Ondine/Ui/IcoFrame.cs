namespace Oire.Ondine.Ui;

/// <summary>One image of an <c>.ico</c> file: its size in pixels, and where its bytes are in the file.</summary>
/// <param name="Size">Its width, which is its height too: an icon is square.</param>
/// <param name="Offset">Where its bytes start in the file.</param>
/// <param name="Length">How many bytes it has: a bitmap with its mask, or a PNG file.</param>
internal sealed record IcoFrame(int Size, int Offset, int Length);
