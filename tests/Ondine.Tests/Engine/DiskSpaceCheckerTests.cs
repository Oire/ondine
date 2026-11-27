using AwesomeAssertions;
using MonoTorrent.PieceWriter;
using Oire.Ondine.Engine;
using Oire.Ondine.Engine.Binding;

namespace Oire.Ondine.Tests.Engine;

/// <summary>
/// <see cref="DiskSpaceChecker"/>'s arithmetic and message, and the file creation mode
/// <see cref="EngineBuilder"/> picks. The rules as torrents are added and resumed are in
/// <see cref="TorrentServiceTests"/>.
/// </summary>
public sealed class DiskSpaceCheckerTests {
    private const long Megabyte = 1024 * 1024;
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "OndineTests", "downloads");

    [Fact]
    public void Check_ATorrentThatFits_IsNull() {
        var checker = new DiskSpaceChecker(new FakeFreeSpaceSource(10 * Megabyte), enabled: true);

        checker.Check(Folder, bytesNeeded: 10 * Megabyte).Should().BeNull("exactly the free space fits");
    }

    [Fact]
    public void Check_ATorrentThatDoesNotFit_GivesBothSizesAndTheDrive() {
        var checker = new DiskSpaceChecker(new FakeFreeSpaceSource(7 * Megabyte), enabled: true);

        var shortage = checker.Check(Folder, bytesNeeded: 18 * Megabyte);

        shortage.Should().Be(new DiskSpaceShortage(18 * Megabyte, 7 * Megabyte, DiskSpaceChecker.DriveOf(Folder)));
        shortage!.Describe().Should().Be($"Not enough disk space: needs 18 MB, 7 MB free on {DiskSpaceChecker.DriveOf(Folder)}");
    }

    [Fact]
    public void Check_CountsWhatOtherTorrentsStillNeed() {
        var checker = new DiskSpaceChecker(new FakeFreeSpaceSource(100 * Megabyte), enabled: true);

        checker.Check(Folder, bytesNeeded: 60 * Megabyte, bytesReserved: 0).Should().BeNull();
        var second = checker.Check(Folder, bytesNeeded: 60 * Megabyte, bytesReserved: 60 * Megabyte);

        second.Should().NotBeNull("two torrents that fit alone don't fit together");
        second!.BytesFree.Should().Be(40 * Megabyte);
    }

    [Fact]
    public void Check_WhenOthersNeedMoreThanIsFree_LeavesNothingFree() {
        var checker = new DiskSpaceChecker(new FakeFreeSpaceSource(10 * Megabyte), enabled: true);

        checker.Check(Folder, bytesNeeded: 1, bytesReserved: 20 * Megabyte)!.BytesFree.Should().Be(0);
    }

    [Fact]
    public void Check_WithTheSettingOff_ChecksNothing() {
        var freeSpace = new FakeFreeSpaceSource(0);
        var checker = new DiskSpaceChecker(freeSpace, enabled: false);

        checker.Check(Folder, bytesNeeded: 18 * Megabyte).Should().BeNull();
        freeSpace.Asked.Should().BeEmpty("with the setting off the drive isn't even asked");
    }

    [Fact]
    public void Check_WhenTheFreeSpaceIsUnknown_LetsTheTorrentIn() =>
        new DiskSpaceChecker(new FakeFreeSpaceSource(null), enabled: true)
            .Check(Folder, bytesNeeded: 18 * Megabyte).Should().BeNull();

    [Fact]
    public void Check_NothingLeftToDownload_AlwaysFits() =>
        new DiskSpaceChecker(new FakeFreeSpaceSource(0), enabled: true).Check(Folder, bytesNeeded: 0).Should().BeNull();

    [Fact]
    public void Enabled_CanBeTurnedOffAndOn() {
        var checker = new DiskSpaceChecker(new FakeFreeSpaceSource(0), enabled: true);

        checker.Enabled = false;
        checker.Check(Folder, 1).Should().BeNull();
        checker.Enabled = true;
        checker.Check(Folder, 1).Should().NotBeNull();
    }

    [Fact]
    public void BytesStillNeeded_SubtractsWhatIsAlreadyOnDisk() =>
        DiskSpaceChecker.BytesStillNeeded([(1000, 0), (1000, 400), (1000, 1000), (1000, 5000), (0, 0)])
            .Should().Be(1600, "a file already full size, or bigger, needs nothing more");

    [Fact]
    public void DriveOf_IsTheDriveLetterWithItsColon() =>
        DiskSpaceChecker.DriveOf(@"D:\Downloads\Films").Should().Be("D:");

    [Theory]
    [InlineData(0, "0 bytes")]
    [InlineData(1023, "1023 bytes")]
    [InlineData(1024, "1 KB")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(10 * 1024 * 1024 + 512 * 1024, "10.5 MB")]
    [InlineData(18L * 1024 * 1024 * 1024, "18 GB")]
    [InlineData(150L * 1024 * 1024 * 1024, "150 GB")]
    public void Size_Uses1024BasedUnits(long bytes, string expected) {
        using var culture = new CultureScope("en-US");

        EngineText.Size(bytes).Should().Be(expected);
    }

    [Fact]
    public void Size_FollowsTheCulture() {
        using var culture = new CultureScope("fr-FR");

        EngineText.Size(1536).Should().Be("1,5 KB");
    }

    [Fact]
    public void EngineText_UsesTheTranslatorItIsGiven() {
        try {
            // Only the terabyte string changes, which no other test reads, as tests run in parallel.
            EngineText.UseTranslator(text => text == "{0} TB" ? "{0} To" : text);

            EngineText.Size(2L * 1024 * 1024 * 1024 * 1024).Should().Be("2 To");
        } finally {
            EngineText.ResetTranslator();
        }
    }

    [Theory]
    [InlineData(true, FileCreationOptions.PreferPreallocation)]
    [InlineData(false, FileCreationOptions.PreferSparse)]
    public void EngineBuilder_PreallocatesOnlyWithTheSettingOn(bool reserve, FileCreationOptions expected) {
        var cache = Path.Combine(Path.GetTempPath(), "OndineTests", Guid.NewGuid().ToString("N"));
        using var builder = new EngineBuilder(BindAddress.CreateFor(killSwitchEnabled: true), cache);

        builder.CreateSettings(new EngineOptions { ReserveDiskSpace = reserve }).FileCreationOptions.Should().Be(expected);
    }
}
