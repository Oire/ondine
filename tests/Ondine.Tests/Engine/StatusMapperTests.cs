using AwesomeAssertions;
using MonoTorrent.Client;
using Oire.Ondine.Engine;

namespace Oire.Ondine.Tests.Engine;

/// <summary>
/// <see cref="StatusMapper"/> knows every MonoTorrent state, and computes the time left and the ratio
/// at their edges.
/// </summary>
public sealed class StatusMapperTests {
    [Fact]
    public void Map_KnowsEveryTorrentState() {
        // A state added by a MonoTorrent update must fail here, not show up as a crash in the list.
        foreach (var state in Enum.GetValues<TorrentState>()) {
            var map = () => StatusMapper.Map(state, TorrentHolds.None);

            map.Should().NotThrow($"{state} needs a status");
        }
    }

    [Theory]
    [InlineData(TorrentState.Metadata, nameof(TorrentStatus.FetchingDetails))]
    [InlineData(TorrentState.FetchingHashes, nameof(TorrentStatus.FetchingDetails))]
    [InlineData(TorrentState.Hashing, nameof(TorrentStatus.Checking))]
    [InlineData(TorrentState.HashingPaused, nameof(TorrentStatus.Checking))]
    [InlineData(TorrentState.Starting, nameof(TorrentStatus.Downloading))]
    [InlineData(TorrentState.Downloading, nameof(TorrentStatus.Downloading))]
    [InlineData(TorrentState.Seeding, nameof(TorrentStatus.Seeding))]
    [InlineData(TorrentState.Stopped, nameof(TorrentStatus.Paused))]
    [InlineData(TorrentState.Stopping, nameof(TorrentStatus.Paused))]
    [InlineData(TorrentState.Paused, nameof(TorrentStatus.Paused))]
    [InlineData(TorrentState.Error, nameof(TorrentStatus.Error))]
    public void Map_FollowsTheStatusTable(TorrentState state, string expected) =>
        StatusMapper.Map(state, TorrentHolds.None).Should().Be(Enum.Parse<TorrentStatus>(expected));

    [Theory]
    [InlineData(TorrentState.Stopped)]
    [InlineData(TorrentState.Stopping)]
    [InlineData(TorrentState.Paused)]
    public void Map_AStoppedTorrentHeldForSpace_IsAnError(TorrentState state) =>
        StatusMapper.Map(state, TorrentHolds.NoSpace).Should().Be(TorrentStatus.Error);

    [Theory]
    [InlineData(TorrentState.Stopped)]
    [InlineData(TorrentState.Stopping)]
    [InlineData(TorrentState.Paused)]
    public void Map_AStoppedTorrentInTheBlockSet_IsBlockedByVpn(TorrentState state) =>
        StatusMapper.Map(state, TorrentHolds.Vpn).Should().Be(TorrentStatus.BlockedByVpn);

    [Fact]
    public void Map_TheSpaceErrorComesBeforeTheBlock() =>
        StatusMapper.Map(TorrentState.Stopped, TorrentHolds.NoSpace | TorrentHolds.Vpn).Should().Be(TorrentStatus.Error);

    [Theory]
    [InlineData(TorrentState.Seeding, "Seeding")]
    [InlineData(TorrentState.Downloading, "Downloading")]
    [InlineData(TorrentState.Metadata, "FetchingDetails")]
    public void Map_TheBlockDoesNotHideARunningState(TorrentState state, string expected) =>
        StatusMapper.Map(state, TorrentHolds.Vpn).Should().Be(Enum.Parse<TorrentStatus>(expected));

    [Fact]
    public void Map_TheSpaceHoldDoesNotHideARunningState() =>
        StatusMapper.Map(TorrentState.Downloading, TorrentHolds.NoSpace).Should().Be(TorrentStatus.Downloading);

    [Theory]
    [InlineData(TorrentState.Stopped)]
    [InlineData(TorrentState.Stopping)]
    [InlineData(TorrentState.Paused)]
    public void Map_AStoppedTorrentTheMeteredNetworkHolds_IsPausedMetered(TorrentState state) =>
        StatusMapper.Map(state, TorrentHolds.Metered).Should().Be(TorrentStatus.PausedMetered);

    [Theory]
    [InlineData(TorrentState.Stopped)]
    [InlineData(TorrentState.Stopping)]
    [InlineData(TorrentState.Paused)]
    public void Map_AStoppedTorrentThePlanQueued_IsQueued(TorrentState state) =>
        StatusMapper.Map(state, TorrentHolds.None, queued: true).Should().Be(TorrentStatus.Queued);

    [Theory]
    [InlineData((int)(TorrentHolds.NoSpace | TorrentHolds.Vpn | TorrentHolds.Metered | TorrentHolds.User), "Error")]
    [InlineData((int)(TorrentHolds.Vpn | TorrentHolds.Metered | TorrentHolds.User), "BlockedByVpn")]
    [InlineData((int)(TorrentHolds.Metered | TorrentHolds.User), "PausedMetered")]
    [InlineData((int)TorrentHolds.User, "Paused")]
    public void Map_TheHoldsComeInTheOrderOfTheStatusTable_BeforeTheQueue(int holds, string expected) =>
        StatusMapper.Map(TorrentState.Stopped, (TorrentHolds)holds, queued: true)
            .Should().Be(Enum.Parse<TorrentStatus>(expected));

    [Theory]
    [InlineData(TorrentState.Seeding, "Seeding")]
    [InlineData(TorrentState.Downloading, "Downloading")]
    [InlineData(TorrentState.Hashing, "Checking")]
    public void Map_NeitherTheMeteredHoldNorTheQueueHideARunningState(TorrentState state, string expected) {
        StatusMapper.Map(state, TorrentHolds.Metered).Should().Be(Enum.Parse<TorrentStatus>(expected));
        StatusMapper.Map(state, TorrentHolds.None, queued: true).Should().Be(Enum.Parse<TorrentStatus>(expected));
    }

    [Fact]
    public void ErrorText_IsNullUnlessTheStatusIsAnError() =>
        StatusMapper.ErrorText(TorrentStatus.Paused, new Error(Reason.WriteFailure, new IOException("x")), null)
            .Should().BeNull();

    [Fact]
    public void ErrorText_PrefersTheSpaceHoldText() =>
        StatusMapper.ErrorText(TorrentStatus.Error, null, "Not enough disk space: needs 1 GB, 2 MB free on D:")
            .Should().Be("Not enough disk space: needs 1 GB, 2 MB free on D:");

    [Fact]
    public void Describe_RecognizesAFullDisk() {
        var full = new IOException("There is not enough space on the disk.", unchecked((int)0x80070070));

        StatusMapper.Describe(Reason.WriteFailure, full).Should().Be("Disk full");
        StatusMapper.Describe(Reason.WriteFailure, new InvalidOperationException("wrapped", full))
            .Should().Be("Disk full", "the full disk may sit inside another exception");
    }

    [Fact]
    public void Describe_RecognizesAMissingFolder() {
        StatusMapper.Describe(Reason.WriteFailure, new DirectoryNotFoundException("Could not find a part of the path."))
            .Should().Be("Folder not found");
        StatusMapper.Describe(Reason.ReadFailure, new DriveNotFoundException("No drive Q:"))
            .Should().Be("Folder not found");
    }

    [Fact]
    public void Describe_OtherFailuresSayWhetherReadingOrWritingFailed() {
        StatusMapper.Describe(Reason.ReadFailure, new IOException("The device is not ready."))
            .Should().Be("Can't read the files: The device is not ready.");
        StatusMapper.Describe(Reason.WriteFailure, new UnauthorizedAccessException("Access denied."))
            .Should().Be("Can't write the files: Access denied.");
    }

    [Fact]
    public void ErrorText_WithAnErrorStateAndNoErrorObject_SaysUnknown() =>
        StatusMapper.ErrorText(TorrentStatus.Error, null, null).Should().Be("Unknown error");

    [Fact]
    public void TimeLeft_IsUnknownWithAZeroRate() =>
        StatusMapper.TimeLeft(remainingBytes: 1024, downloadRate: 0).Should().BeNull();

    [Fact]
    public void TimeLeft_IsZeroWhenNothingRemains() {
        StatusMapper.TimeLeft(remainingBytes: 0, downloadRate: 0).Should().Be(TimeSpan.Zero);
        StatusMapper.TimeLeft(remainingBytes: 0, downloadRate: 5000).Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void TimeLeft_IsTheRemainingBytesOverTheRate() {
        StatusMapper.TimeLeft(remainingBytes: 10_000, downloadRate: 1_000).Should().Be(TimeSpan.FromSeconds(10));
        StatusMapper.TimeLeft(remainingBytes: 10_001, downloadRate: 1_000)
            .Should().Be(TimeSpan.FromSeconds(11), "a part of a second left still shows as a second");
    }

    [Fact]
    public void Ratio_IsUploadedOverDownloaded() =>
        StatusMapper.Ratio(uploaded: 3000, downloaded: 1500, size: 1500, complete: true).Should().Be(2);

    [Fact]
    public void Ratio_IsZeroWithNothingUploaded() =>
        StatusMapper.Ratio(uploaded: 0, downloaded: 1500, size: 1500, complete: false).Should().Be(0);

    [Fact]
    public void Ratio_OfAFinishedTorrentThatDownloadedNothing_CountsAgainstItsSize() =>
        StatusMapper.Ratio(uploaded: 500, downloaded: 0, size: 1000, complete: true).Should().Be(0.5);

    [Fact]
    public void Ratio_WithAZeroSizeAndNothingDownloaded_IsZero() {
        StatusMapper.Ratio(uploaded: 500, downloaded: 0, size: 0, complete: true).Should().Be(0);
        StatusMapper.Ratio(uploaded: 500, downloaded: 0, size: 1000, complete: false).Should().Be(0);
    }

    [Theory]
    [InlineData(TorrentState.Downloading, TorrentState.Seeding, true)]
    [InlineData(TorrentState.Hashing, TorrentState.Seeding, false)]
    [InlineData(TorrentState.Starting, TorrentState.Seeding, false)]
    [InlineData(TorrentState.Stopped, TorrentState.Seeding, false)]
    [InlineData(TorrentState.Seeding, TorrentState.Downloading, false)]
    public void IsFinish_OnlyDownloadingToSeeding(TorrentState oldState, TorrentState newState, bool expected) =>
        StatusMapper.IsFinish(oldState, newState).Should().Be(expected);
}
