using System.Buffers.Binary;

namespace Oire.Ondine.Ui;

/// <summary>
/// The directory of an <c>.ico</c> file: which sizes it holds and where each one is, so the one that fits can be handed
/// to Windows as it is, whether it's stored as a bitmap or as PNG.
/// </summary>
internal static class IcoFile {
    private const int HeaderSize = 6;
    private const int EntrySize = 16;

    /// <summary>
    /// The images in <paramref name="ico"/>, in the file's order, or none when it isn't an icon file or an entry points
    /// past its end.
    /// </summary>
    public static IReadOnlyList<IcoFrame> Frames(ReadOnlySpan<byte> ico) {
        if (ico.Length < HeaderSize
            || BinaryPrimitives.ReadUInt16LittleEndian(ico) != 0
            || BinaryPrimitives.ReadUInt16LittleEndian(ico[2..]) != 1) {
            return [];
        }

        var count = BinaryPrimitives.ReadUInt16LittleEndian(ico[4..]);
        if (count == 0 || ico.Length < HeaderSize + (count * EntrySize)) {
            return [];
        }

        List<IcoFrame> frames = [];
        for (var index = 0; index < count; index++) {
            var entry = ico.Slice(HeaderSize + (index * EntrySize), EntrySize);
            // A width of 0 means 256, which doesn't fit in the byte.
            var size = entry[0] == 0 ? 256 : entry[0];
            var length = BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]);
            var offset = BinaryPrimitives.ReadUInt32LittleEndian(entry[12..]);
            if (length == 0 || offset + (long)length > ico.Length) {
                return [];
            }

            frames.Add(new IcoFrame(size, (int)offset, (int)length));
        }

        return frames;
    }

    /// <summary>
    /// The image to show at <paramref name="size"/> pixels: that size, or else the smallest larger one, which Windows
    /// scales down, or else the largest. Null when there are none.
    /// </summary>
    public static IcoFrame? Pick(IReadOnlyList<IcoFrame> frames, int size) {
        ArgumentNullException.ThrowIfNull(frames);
        return frames.FirstOrDefault(frame => frame.Size == size)
            ?? frames.Where(frame => frame.Size > size).MinBy(static frame => frame.Size)
            ?? frames.MaxBy(static frame => frame.Size);
    }
}
