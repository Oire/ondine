using AwesomeAssertions;
using Oire.Ondine.Services;

namespace Oire.Ondine.Tests.Services;

/// <summary><see cref="InputParser"/>: what counts as a torrent to add in arguments, text and file lists.</summary>
public sealed class InputParserTests {
    private const string BaseFolder = @"C:\Users\Test\Downloads";
    private const string V1Link = "magnet:?xt=urn:btih:0123456789abcdef0123456789abcdef01234567&dn=Example";
    private const string V2Link =
        "magnet:?xt=urn:btmh:1220caf1e1c30e81cb361b9ee167c4aa64228a7fa4fa9f6105232b28ad099f3a302e&dn=Two";

    [Fact]
    public void ParseText_OneMagnetLink_GivesOneRequest() {
        var input = InputParser.ParseText(V1Link);

        input.Requests.Should().Equal(AddRequest.Magnet(V1Link));
        input.IgnoredCount.Should().Be(0);
        input.StartMinimized.Should().BeFalse();
    }

    [Fact]
    public void ParseText_SeveralLinksOnTheirOwnLines_GivesEachInOrder() {
        var input = InputParser.ParseText($"{V1Link}\r\n\r\n  {V2Link}  \n\"{V1Link}&tr=udp://tracker\"\n");

        input.Requests.Should().Equal(
            AddRequest.Magnet(V1Link),
            AddRequest.Magnet(V2Link),
            AddRequest.Magnet($"{V1Link}&tr=udp://tracker")
        );
        input.IgnoredCount.Should().Be(0, "blank lines aren't items");
    }

    [Fact]
    public void ParseText_WithNoMagnetLink_AddsNothingAndCountsEachLine() {
        var input = InputParser.ParseText("Here is the link I promised\nhttps://example.org/file.torrent\n");

        input.Requests.Should().BeEmpty();
        input.IgnoredCount.Should().Be(2);
        input.IsEmpty.Should().BeFalse();
    }

    [Fact]
    public void ParseText_KeepsTheLinksAndCountsTheRest() {
        var input = InputParser.ParseText($"Two links:\n{V1Link}\nmagnet:?dn=NoHash\n{V2Link}");

        input.Requests.Should().Equal(AddRequest.Magnet(V1Link), AddRequest.Magnet(V2Link));
        input.IgnoredCount.Should().Be(2);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \r\n\t")]
    public void ParseText_AnEmptyClipboard_IsEmpty(string? text) {
        var input = InputParser.ParseText(text);

        input.Should().BeSameAs(ParsedInput.Empty);
        input.Requests.Should().BeEmpty();
        input.IgnoredCount.Should().Be(0);
        input.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void ParsePaths_AnEmptyFileList_IsEmpty() {
        InputParser.ParsePaths([]).IsEmpty.Should().BeTrue();
        InputParser.ParsePaths(null).IsEmpty.Should().BeTrue();
    }

    [Theory]
    [InlineData(V1Link)]
    [InlineData(V2Link)]
    [InlineData("MAGNET:?XT=URN:BTIH:0123456789ABCDEF0123456789ABCDEF01234567")]
    [InlineData("magnet:?dn=Name&xt=urn:btih:0123456789abcdef0123456789abcdef01234567")]
    [InlineData("magnet:?xt.1=urn:btih:0123456789abcdef0123456789abcdef01234567")]
    [InlineData("magnet:?xt=urn%3Abtih%3A0123456789abcdef0123456789abcdef01234567")]
    public void IsMagnetLink_AcceptsBitTorrentHashes(string link) =>
        InputParser.IsMagnetLink(link).Should().BeTrue();

    [Theory]
    [InlineData("magnet:?dn=NoHash")]
    [InlineData("magnet:?xt=urn:btih:")]
    [InlineData("magnet:?xt=urn:ed2k:31D6CFE0D16AE931B73C59D7E0C089C0")]
    [InlineData("magnet:xt=urn:btih:0123456789abcdef0123456789abcdef01234567")]
    [InlineData("https://example.org/?xt=urn:btih:0123456789abcdef0123456789abcdef01234567")]
    [InlineData("")]
    public void IsMagnetLink_RefusesEverythingElse(string text) =>
        InputParser.IsMagnetLink(text).Should().BeFalse();

    [Fact]
    public void ParsePaths_AMixedFileList_KeepsOnlyTheTorrents() {
        var input = InputParser.ParsePaths([
            @"C:\Downloads\one.torrent",
            @"C:\Downloads\notes.txt",
            @"C:\Downloads\Folder",
            @"C:\Downloads\two.torrent",
            @"C:\Downloads\archive.torrent.zip",
        ]);

        input.Requests.Should().Equal(
            AddRequest.TorrentFile(@"C:\Downloads\one.torrent"),
            AddRequest.TorrentFile(@"C:\Downloads\two.torrent")
        );
        input.IgnoredCount.Should().Be(3);
    }

    [Fact]
    public void ParsePaths_TorrentNamesInUpperCase_AreTorrents() {
        var input = InputParser.ParsePaths([@"C:\Downloads\ONE.TORRENT", @"C:\Downloads\Two.Torrent"]);

        input.Requests.Should().Equal(
            AddRequest.TorrentFile(@"C:\Downloads\ONE.TORRENT"),
            AddRequest.TorrentFile(@"C:\Downloads\Two.Torrent")
        );
        input.IgnoredCount.Should().Be(0);
    }

    [Fact]
    public void ParsePaths_AFileCalledOnlyDotTorrent_IsIgnored() =>
        InputParser.ParsePaths([@"C:\Downloads\.torrent"]).IgnoredCount.Should().Be(1);

    [Fact]
    public void ParseArguments_MagnetLinksAndFiles_GiveRequestsWithFullPaths() {
        var input = InputParser.ParseArguments(
            [V1Link, "one.torrent", @"..\Other\TWO.TORRENT", @"D:\Shared\three.torrent", "readme.txt"],
            BaseFolder
        );

        input.Requests.Should().Equal(
            AddRequest.Magnet(V1Link),
            AddRequest.TorrentFile(@"C:\Users\Test\Downloads\one.torrent"),
            AddRequest.TorrentFile(@"C:\Users\Test\Other\TWO.TORRENT"),
            AddRequest.TorrentFile(@"D:\Shared\three.torrent")
        );
        input.IgnoredCount.Should().Be(1);
    }

    [Theory]
    [InlineData("--minimized")]
    [InlineData("--MINIMIZED")]
    public void ParseArguments_Minimized_IsNeitherAddedNorCounted(string minimized) {
        var input = InputParser.ParseArguments([minimized], BaseFolder);

        input.StartMinimized.Should().BeTrue();
        input.Requests.Should().BeEmpty();
        input.IgnoredCount.Should().Be(0);
        input.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void ParseArguments_MinimizedBesideATorrent_KeepsTheTorrent() {
        var input = InputParser.ParseArguments(["--minimized", @"C:\a.torrent", "--unknown"], BaseFolder);

        input.StartMinimized.Should().BeTrue();
        input.Requests.Should().Equal(AddRequest.TorrentFile(@"C:\a.torrent"));
        input.IgnoredCount.Should().Be(1, "only Ondine's own switches are taken out");
    }

    [Fact]
    public void ParseArguments_None_IsEmpty() {
        var input = InputParser.ParseArguments([], BaseFolder);

        input.IsEmpty.Should().BeTrue();
        input.StartMinimized.Should().BeFalse();
    }

    [Fact]
    public void ParseArguments_APathWindowsCannotHave_IsIgnored() =>
        InputParser.ParseArguments(["bad\0name.torrent"], BaseFolder).IgnoredCount.Should().Be(1);

    [Fact]
    public void WithFullPaths_MakesRelativePathsFull_AndLeavesSwitchesAndLinksAlone() =>
        InputParser.WithFullPaths(["--minimized", V1Link, "one.torrent", @"D:\two.torrent", ""], BaseFolder)
            .Should().Equal("--minimized", V1Link, @"C:\Users\Test\Downloads\one.torrent", @"D:\two.torrent", "");

    [Theory]
    [InlineData(V1Link, "Example")]
    [InlineData("magnet:?xt=urn:btih:0123456789abcdef0123456789abcdef01234567&dn=Ubuntu+24.04%20LTS", "Ubuntu 24.04 LTS")]
    [InlineData("MAGNET:?DN=Upper&xt=urn:btih:0123456789abcdef0123456789abcdef01234567", "Upper")]
    public void MagnetName_IsTheDnParameter_Unescaped(string link, string name) =>
        InputParser.MagnetName(link).Should().Be(name);

    [Theory]
    [InlineData("magnet:?xt=urn:btih:0123456789abcdef0123456789abcdef01234567")]
    [InlineData("magnet:?xt=urn:btih:0123456789abcdef0123456789abcdef01234567&dn=")]
    [InlineData("https://example.com/?dn=Example")]
    public void MagnetName_IsNull_WithoutAName(string link) => InputParser.MagnetName(link).Should().BeNull();
}
