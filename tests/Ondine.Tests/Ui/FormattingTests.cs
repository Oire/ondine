using System.Globalization;
using AwesomeAssertions;
using Oire.Ondine.Engine;
using Oire.Ondine.Ui;

namespace Oire.Ondine.Tests.Ui;

public class FormattingTests {
    [Theory]
    [InlineData(0, "0 bytes")]
    [InlineData(512, "512 bytes")]
    [InlineData(1024, "1 KB")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(10 * 1024 * 1024, "10 MB")]
    [InlineData(5L * 1024 * 1024 * 1024, "5 GB")]
    public void Size_Uses1024BasedUnits(long bytes, string expected) {
        using var culture = new CultureScope("en-US");

        Formatting.Size(bytes).Should().Be(expected);
    }

    [Theory]
    [InlineData(0, "0 KB/s")]
    [InlineData(512, "0.5 KB/s")]
    [InlineData(1024, "1 KB/s")]
    [InlineData(300 * 1024, "300 KB/s")]
    [InlineData(1536 * 1024, "1.5 MB/s")]
    [InlineData(2L * 1024 * 1024 * 1024, "2 GB/s")]
    [InlineData(-5, "0 KB/s")]
    public void Speed_IsInKilobytesPerSecondAndUp(long bytesPerSecond, string expected) {
        using var culture = new CultureScope("en-US");

        Formatting.Speed(bytesPerSecond).Should().Be(expected);
    }

    [Theory]
    [InlineData(0, "0%")]
    [InlineData(0.453, "45.3%")]
    [InlineData(1, "100%")]
    [InlineData(1.5, "100%")]
    [InlineData(Double.NaN, "0%")]
    public void Percent_ShowsOneDecimalBetweenTheEnds(double fraction, string expected) {
        using var culture = new CultureScope("en-US");

        Formatting.Percent(fraction).Should().Be(expected);
    }

    [Fact]
    public void TimeLeft_IsUnknown_WhenItCantBeTold() {
        Formatting.TimeLeft(null).Should().Be("Unknown");
    }

    [Theory]
    [InlineData(0, "0 seconds")]
    [InlineData(1, "1 second")]
    [InlineData(45, "45 seconds")]
    [InlineData(60, "1 minute")]
    [InlineData(125, "2 minutes 5 seconds")]
    [InlineData(3600, "1 hour")]
    [InlineData(7500, "2 hours 5 minutes")]
    [InlineData(90000, "1 day 1 hour")]
    [InlineData(3 * 86400, "3 days")]
    public void TimeLeft_ShowsItsTwoLargestUnits(int seconds, string expected) {
        Formatting.TimeLeft(TimeSpan.FromSeconds(seconds)).Should().Be(expected);
    }

    [Theory]
    [InlineData(0, "0.00")]
    [InlineData(1.256, "1.26")]
    [InlineData(-1, "0.00")]
    [InlineData(Double.PositiveInfinity, "0.00")]
    public void Ratio_HasTwoDecimals(double ratio, string expected) {
        using var culture = new CultureScope("en-US");

        Formatting.Ratio(ratio).Should().Be(expected);
    }

    [Fact]
    public void Numbers_FollowTheFrenchCulture() {
        using var culture = new CultureScope("fr-FR");

        Formatting.Size(1536).Should().Be("1,5 KB");
        Formatting.Speed(1536 * 1024).Should().Be("1,5 MB/s");
        Formatting.Ratio(1.5).Should().Be("1,50");
        // French puts a (narrow) non-breaking space before the percent sign.
        Formatting.Percent(0.453).Should().MatchRegex(@"^45,3\s?%$");
        Formatting.Count(12345).Should().MatchRegex(@"^12\s345$");
    }

    [Fact]
    public void Numbers_FollowTheHebrewCulture() {
        using var culture = new CultureScope("he-IL");

        Formatting.Size(1536).Should().Be("1.5 KB");
        Formatting.Ratio(2).Should().Be("2.00");
        Formatting.Percent(0.5).Should().Contain("50").And.Contain("%");
    }

    [Theory]
    [InlineData(nameof(TorrentStatus.FetchingDetails), "Fetching details")]
    [InlineData(nameof(TorrentStatus.Checking), "Checking")]
    [InlineData(nameof(TorrentStatus.Queued), "Queued")]
    [InlineData(nameof(TorrentStatus.Downloading), "Downloading")]
    [InlineData(nameof(TorrentStatus.Seeding), "Seeding")]
    [InlineData(nameof(TorrentStatus.Paused), "Paused")]
    [InlineData(nameof(TorrentStatus.PausedMetered), "Paused (metered network)")]
    [InlineData(nameof(TorrentStatus.BlockedByVpn), "Blocked by VPN")]
    [InlineData(nameof(TorrentStatus.Error), "Error")]
    public void Status_UsesTheOndineWebWords(string status, string expected) {
        Formatting.Status(Enum.Parse<TorrentStatus>(status)).Should().Be(expected);
    }

    [Fact]
    public void EveryStatus_HasAWordOfItsOwn() {
        var words = Enum.GetValues<TorrentStatus>().Select(Formatting.Status).ToList();

        words.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void AnError_SaysWhy() {
        var torrent = Torrents.Make("a", TorrentStatus.Error) with { ErrorText = "Disk full" };

        Formatting.Status(torrent).Should().Be("Error: Disk full");
        Formatting.Status(Torrents.Make("b", TorrentStatus.Error)).Should().Be("Error");
    }

    [Theory]
    [InlineData(nameof(ListFilter.All), "All")]
    [InlineData(nameof(ListFilter.Downloading), "Downloading")]
    [InlineData(nameof(ListFilter.Seeding), "Seeding")]
    [InlineData(nameof(ListFilter.Paused), "Paused")]
    [InlineData(nameof(ListFilter.WithErrors), "With errors")]
    public void FilterName_NamesEachFilter(string filter, string expected) {
        Formatting.FilterName(Enum.Parse<ListFilter>(filter)).Should().Be(expected);
    }

    [Theory]
    [InlineData(nameof(TrackerStatus.NotContacted), "Not contacted yet")]
    [InlineData(nameof(TrackerStatus.Connecting), "Connecting")]
    [InlineData(nameof(TrackerStatus.Working), "Working")]
    [InlineData(nameof(TrackerStatus.Offline), "Offline")]
    [InlineData(nameof(TrackerStatus.InvalidResponse), "Invalid response")]
    public void EveryTrackerStatus_HasItsWord(string status, string expected) {
        Formatting.Status(Enum.Parse<TrackerStatus>(status)).Should().Be(expected);
    }

    [Fact]
    public void ATracker_IsItsAddressAndStatus_ThenItsOwnMessage() {
        Formatting.Tracker(new TrackerDetails("udp://t.example.org:1337/announce", TrackerStatus.Working))
            .Should().Be("udp://t.example.org:1337/announce: Working");
        Formatting.Tracker(new TrackerDetails("https://t.example.net/announce", TrackerStatus.Offline, "Refused"))
            .Should().Be("https://t.example.net/announce: Offline (Refused)");
    }

    [Fact]
    public void ADate_IsInTheCulture_AndTheLocalTimeZone() {
        using var culture = new CultureScope("fr-FR");
        var time = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

        Formatting.Date(time).Should().Be(time.ToLocalTime().ToString("f", CultureInfo.GetCultureInfo("fr-FR")));
        Formatting.Date(time).Should().Contain("novembre");
    }

    [Fact]
    public void TheDirectionAndYesNo_HaveTheirWords() {
        Formatting.Direction(PeerDirection.Incoming).Should().Be("Incoming");
        Formatting.Direction(PeerDirection.Outgoing).Should().Be("Outgoing");
        Formatting.YesNo(true).Should().Be("Yes");
        Formatting.YesNo(false).Should().Be("No");
    }
}
