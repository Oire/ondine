using AwesomeAssertions;
using Oire.Ondine.Engine;
using Oire.Ondine.Ui;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

public class RemoveConfirmationTests {
    private static List<TorrentInfo> Named(int count) =>
        [.. Enumerable.Range(1, count).Select(static number => Torrents.Make($"t{number}", name: $"Torrent {number}"))];

    [Fact]
    public void OneTorrent_IsAskedAboutByName() =>
        RemoveConfirmation.Message([Torrents.Make("a", name: "Ubuntu 24.04")])
            .Should().Be("Do you really want to remove Ubuntu 24.04?");

    [Fact]
    public void SeveralTorrents_AreCounted_AndListedOnePerLine() =>
        RemoveConfirmation.Message(Named(3)).Should().Be(
            "Do you really want to remove these 3 torrents?\nTorrent 1\nTorrent 2\nTorrent 3");

    [Fact]
    public void MoreThanTen_ListsTheFirstTen_ThenHowManyMore() {
        var lines = RemoveConfirmation.Message(Named(14)).Split('\n');

        lines[0].Should().Be("Do you really want to remove these 14 torrents?");
        lines[1..11].Should().Equal(Enumerable.Range(1, 10).Select(static number => $"Torrent {number}"));
        lines[^1].Should().Be("and 4 more");
        lines.Should().HaveCount(12);
    }

    [Fact]
    public void ExactlyTen_HasNoMoreLine() =>
        RemoveConfirmation.Message(Named(10)).Split('\n').Should().HaveCount(11);

    [Fact]
    public void NothingToRemove_IsAMistake() {
        var asking = () => RemoveConfirmation.Message([]);

        asking.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void TheButtonIds_MapToKeepDeleteAndCancel() {
        RemoveConfirmation.ChoiceFor(StandardId.Yes).Should().Be(RemoveChoice.Keep);
        RemoveConfirmation.ChoiceFor(StandardId.No).Should().Be(RemoveChoice.Delete);
        RemoveConfirmation.ChoiceFor(StandardId.Cancel).Should().Be(RemoveChoice.Cancel);
        RemoveConfirmation.ChoiceFor(StandardId.Close).Should().Be(RemoveChoice.Cancel);
    }

    [Fact]
    public Task TheDialog_HasTheLabels_AndCancelSoEscapeMeansCancel() => Gui.WithFrame(frame => {
        using var dialog = RemoveConfirmation.Create(frame, [Torrents.Make("a", name: "Ubuntu 24.04")]);

        dialog.Message.Should().Be("Do you really want to remove Ubuntu 24.04?");
        dialog.Caption.Should().Be("Remove torrent");
        dialog.HasCustomLabels.Should().BeTrue();
        dialog.YesLabel.Should().Be("&Remove, keep files");
        dialog.NoLabel.Should().Be("Remove and &delete files");
        dialog.CancelLabel.Should().Be("Cancel");

        // With Cancel in the style, Escape and the close button return the Cancel id.
        dialog.MessageDialogStyle.Should().HaveFlag(MessageDialogStyle.Cancel);
        dialog.MessageDialogStyle.Should().HaveFlag(MessageDialogStyle.YesNo);

        // Yes, the button that keeps the files, is the default.
        dialog.MessageDialogStyle.Should().NotHaveFlag(MessageDialogStyle.NoDefault);
        dialog.MessageDialogStyle.Should().NotHaveFlag(MessageDialogStyle.CancelDefault);
    });

    [Fact]
    public Task TheDialogForSeveral_SaysTorrents() => Gui.WithFrame(frame => {
        using var dialog = RemoveConfirmation.Create(frame, Named(2));

        dialog.Caption.Should().Be("Remove torrents");
        dialog.Message.Should().StartWith("Do you really want to remove these 2 torrents?");
    });
}
