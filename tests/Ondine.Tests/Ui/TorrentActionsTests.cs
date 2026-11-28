using AwesomeAssertions;
using Oire.Ondine.Engine;
using Oire.Ondine.Ui;

namespace Oire.Ondine.Tests.Ui;

public class TorrentActionsTests {
    private static TorrentInfo T(string name, TorrentStatus status = TorrentStatus.Downloading) =>
        Torrents.Make(name.ToLowerInvariant(), status, name);

    [Fact]
    public void AllPaused_AreResumed() =>
        TorrentActions.Toggle([T("A", TorrentStatus.Paused), T("B", TorrentStatus.Paused)])
            .Should().Be(ToggleAction.Resume);

    [Fact]
    public void AMixOfPausedAndRunning_IsPaused() =>
        TorrentActions.Toggle([T("A", TorrentStatus.Paused), T("B", TorrentStatus.Seeding)])
            .Should().Be(ToggleAction.Pause);

    [Fact]
    public void HeldAndQueuedTorrents_CountAsPaused() {
        foreach (var status in new[] {
            TorrentStatus.Paused, TorrentStatus.PausedMetered, TorrentStatus.BlockedByVpn, TorrentStatus.Error,
            TorrentStatus.Queued,
        }) {
            TorrentActions.IsStopped(T("A", status)).Should().BeTrue(status.ToString());
            TorrentActions.Toggle([T("A", status), T("B", TorrentStatus.Paused)])
                .Should().Be(ToggleAction.Resume, status.ToString());
        }
    }

    [Fact]
    public void RunningTorrents_ArePaused() {
        foreach (var status in new[] {
            TorrentStatus.FetchingDetails, TorrentStatus.Checking, TorrentStatus.Downloading, TorrentStatus.Seeding,
        }) {
            TorrentActions.IsStopped(T("A", status)).Should().BeFalse(status.ToString());
            TorrentActions.Toggle([T("A", status)]).Should().Be(ToggleAction.Pause, status.ToString());
        }
    }

    [Fact]
    public void EveryStatus_IsEitherStoppedOrRunning() =>
        Enum.GetValues<TorrentStatus>().Should().HaveCount(9, "a new status has to be placed in IsStopped");

    [Fact]
    public void ASingleTorrent_IsNamed() {
        TorrentActions.Paused([T("Ubuntu 24.04")]).Should().Be("Paused Ubuntu 24.04");
        TorrentActions.Resumed([T("Ubuntu 24.04")]).Should().Be("Resumed Ubuntu 24.04");
    }

    [Fact]
    public void SeveralTorrents_AreCounted() {
        TorrentActions.Paused([T("A"), T("B"), T("C")]).Should().Be("Paused 3 torrents");
        TorrentActions.Resumed([T("A"), T("B")]).Should().Be("Resumed 2 torrents");
    }

    [Fact]
    public void ATorrentWithNoNameYet_IsATorrent() =>
        TorrentActions.Paused([Torrents.Make("a", name: "")]).Should().Be("Paused a torrent");

    [Fact]
    public void AResumeRefusedWhileBlocked_SaysTheVpnIsOff() {
        TorrentActions.ResumeReport([(T("A"), ResumeResult.BlockedByVpn)])
            .Should().Be("Resume blocked, your VPN is off");
        TorrentActions.ResumeBlocked.Should().Be("Resume blocked, your VPN is off");
    }

    [Fact]
    public void AResumeReport_NamesWhatResumed_ThenWhatDidNotFit() {
        TorrentActions.ResumeReport([(T("A"), ResumeResult.Resumed), (T("B"), ResumeResult.Resumed)])
            .Should().Be("Resumed 2 torrents");
        TorrentActions.ResumeReport([(T("A"), ResumeResult.Resumed), (T("Debian"), ResumeResult.NotEnoughSpace)])
            .Should().Be("Resumed A. Can't resume Debian: not enough disk space");
        TorrentActions.ResumeReport([(T("A"), ResumeResult.NotEnoughSpace), (T("B"), ResumeResult.NotEnoughSpace)])
            .Should().Be("Can't resume 2 torrents: not enough disk space");
    }

    [Fact]
    public void AResumeReport_LeavesOutTorrentsThatWentAway() =>
        TorrentActions.ResumeReport([(T("A"), ResumeResult.NotFound), (T("B"), ResumeResult.Resumed)])
            .Should().Be("Resumed B");

    [Fact]
    public void Removing_SaysWhetherTheFilesWentToo() {
        TorrentActions.Removed([T("Ubuntu 24.04")], deleteFiles: false).Should().Be("Removed Ubuntu 24.04");
        TorrentActions.Removed([T("Ubuntu 24.04")], deleteFiles: true)
            .Should().Be("Removed Ubuntu 24.04 and its files");
        TorrentActions.Removed([T("A"), T("B"), T("C")], deleteFiles: false).Should().Be("Removed 3 torrents");
        TorrentActions.Removed([T("A"), T("B"), T("C")], deleteFiles: true)
            .Should().Be("Removed 3 torrents and their files");
    }

    [Fact]
    public void Failures_NameTheTorrents() {
        TorrentActions.RemoveFailed([T("A")]).Should().Be("Can't remove A.");
        TorrentActions.RemoveFailed([T("A"), T("B")]).Should().Be("2 torrents couldn't be removed:\nA\nB");
        TorrentActions.PauseFailed([T("A")]).Should().Be("Can't pause A.");
        TorrentActions.ResumeFailed([T("A"), T("B")]).Should().Be("2 torrents couldn't be resumed:\nA\nB");
    }

    [Fact]
    public void TheFolderMessages_NameTheFolder() {
        TorrentActions.FolderMissing(@"D:\Gone").Should().Be(@"The folder D:\Gone doesn't exist.");
        TorrentActions.FolderNotOpened(@"D:\Here").Should().Be(@"Can't open the folder D:\Here.");
    }

    [Fact]
    public void TheDetailsMessages_NameTheTorrent() {
        TorrentActions.DetailsFailed(Torrents.Make("a", name: "Ubuntu")).Should().Be("Can't show the details of Ubuntu.");
        TorrentActions.Gone(Torrents.Make("a", name: "Ubuntu")).Should().Be("Ubuntu is no longer in the list.");
        TorrentActions.Gone(Torrents.Make("a", name: "")).Should().Be("That torrent is no longer in the list.");
    }
}
