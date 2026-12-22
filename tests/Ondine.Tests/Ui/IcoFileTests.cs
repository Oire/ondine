using System.Buffers.Binary;
using AwesomeAssertions;
using Oire.Ondine.Ui;

namespace Oire.Ondine.Tests.Ui;

/// <summary><see cref="IcoFile"/>: the directory of an <c>.ico</c> file, and the image picked for a size.</summary>
public sealed class IcoFileTests {
    [Fact]
    public void OndinesIcon_HasTheEightSizesOfAWindowsApplicationIcon() {
        var frames = IcoFile.Frames(AppIcon.File);

        frames.Select(static frame => frame.Size).Should().BeEquivalentTo([16, 20, 24, 32, 40, 48, 64, 256]);
    }

    [Fact]
    public void AnEntry_GivesItsSizeAndWhereItsBytesAre() {
        var ico = Ico((16, 10), (0, 20));

        IcoFile.Frames(ico).Should().Equal(new IcoFrame(16, 38, 10), new IcoFrame(256, 48, 20));
    }

    [Theory]
    [InlineData(16, 16)]
    [InlineData(24, 24)]
    [InlineData(28, 32)]
    [InlineData(100, 256)]
    [InlineData(512, 256)]
    public void Pick_TakesTheSize_ElseTheSmallestLarger_ElseTheLargest(int size, int expected) {
        var frames = IcoFile.Frames(AppIcon.File);

        IcoFile.Pick(frames, size)!.Size.Should().Be(expected);
    }

    [Fact]
    public void Pick_FromNoImages_IsNull() => IcoFile.Pick([], 16).Should().BeNull();

    [Fact]
    public void AFileTooShortForItsHeader_HasNoImages() => IcoFile.Frames(new byte[5]).Should().BeEmpty();

    [Fact]
    public void ACursorFile_HasNoImages() {
        var cursor = Ico((16, 10));
        cursor[2] = 2;

        IcoFile.Frames(cursor).Should().BeEmpty("type 2 is a cursor");
    }

    [Fact]
    public void AFileWithNoEntries_HasNoImages() => IcoFile.Frames(Ico()).Should().BeEmpty();

    [Fact]
    public void AnEntryPastTheEndOfTheFile_LeavesNoImages() {
        var ico = Ico((16, 10));

        IcoFile.Frames(ico.AsSpan(0, ico.Length - 1)).Should().BeEmpty();
    }

    [Fact]
    public void AFileShorterThanItsDirectory_HasNoImages() {
        var ico = Ico((16, 10));
        ico[4] = 3;

        IcoFile.Frames(ico).Should().BeEmpty("it says it has three entries and has room for one");
    }

    /// <summary>
    /// An icon file whose entries have these widths (0 for 256) and lengths, their bytes laid out one after another
    /// after the directory.
    /// </summary>
    internal static byte[] Ico(params (byte Width, int Length)[] entries) {
        var directory = 6 + (16 * entries.Length);
        var ico = new byte[directory + entries.Sum(static entry => entry.Length)];
        BinaryPrimitives.WriteUInt16LittleEndian(ico.AsSpan(2), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(ico.AsSpan(4), (ushort)entries.Length);
        var offset = directory;
        for (var index = 0; index < entries.Length; index++) {
            var entry = ico.AsSpan(6 + (16 * index), 16);
            entry[0] = entries[index].Width;
            entry[1] = entries[index].Width;
            BinaryPrimitives.WriteUInt16LittleEndian(entry[4..], 1);
            BinaryPrimitives.WriteUInt16LittleEndian(entry[6..], 32);
            BinaryPrimitives.WriteUInt32LittleEndian(entry[8..], (uint)entries[index].Length);
            BinaryPrimitives.WriteUInt32LittleEndian(entry[12..], (uint)offset);
            offset += entries[index].Length;
        }

        return ico;
    }
}
