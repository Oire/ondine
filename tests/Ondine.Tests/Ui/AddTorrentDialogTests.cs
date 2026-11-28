using AwesomeAssertions;
using Oire.Ondine.Engine;
using Oire.Ondine.Services;
using Oire.Ondine.Ui;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

public class AddTorrentDialogTests {
    private const string Folder = @"C:\Downloads";
    private const string Magnet = "magnet:?xt=urn:btih:0123456789abcdef0123456789abcdef01234567&dn=Ubuntu";

    private static readonly TorrentFileEntry[] Files = [
        new(0, @"Fedora\fedora.iso", 3L * 1024 * 1024 * 1024),
        new(1, @"Fedora\CHECKSUM", 1024),
        new(2, @"Fedora\README.txt", 2048),
    ];

    private static AddPrompt FilePrompt(int position = 1, int count = 1) =>
        new(AddRequest.TorrentFile(@"C:\fedora.torrent"), "Fedora 41", Files, position, count, Folder);

    private static AddPrompt MagnetPrompt(int position = 1, int count = 1) =>
        new(AddRequest.Magnet(Magnet), "Ubuntu", null, position, count, Folder);

    [Fact]
    public Task EveryField_HasALabelAndAnAccessibleName() => Gui.WithFrame(frame => {
        using var dialog = new AddTorrentDialog(frame, FilePrompt());

        var labels = dialog.Children.OfType<StaticText>().Select(static label => label.Label).ToList();
        labels.Should().Contain(["&Save in:", "&Files to download:"]);

        var folder = AccessibilityInfo.Of(dialog.FolderField);
        folder.Name.Should().Be("Save in:", folder.ToString());
        folder.Role.Should().Be(AccessibleRole.Text, folder.ToString());
        dialog.FolderField.Value.Should().Be(Folder);

        var files = AccessibilityInfo.Of(dialog.FileList!);
        files.Name.Should().Be("Files to download", files.ToString());
        files.Role.Should().Be(AccessibleRole.List, files.ToString());

        var browse = AccessibilityInfo.Of(dialog.BrowseButton);
        browse.Name.Should().Be("Browse...", browse.ToString());

        // The label just before each field is the one that names it.
        var children = dialog.Children.ToList();
        children[children.IndexOf(dialog.FolderField) - 1].Should().BeOfType<StaticText>()
            .Which.Label.Should().Be("&Save in:");
        children[children.IndexOf(dialog.FileList!) - 1].Should().BeOfType<StaticText>()
            .Which.Label.Should().Be("&Files to download:");
    });

    [Fact]
    public Task TheMnemonics_DifferFromEachOther() => Gui.WithFrame(frame => {
        using var dialog = new AddTorrentDialog(frame, FilePrompt());

        var labels = dialog.Children.OfType<StaticText>().Select(static label => label.Label)
            .Concat(dialog.Children.OfType<Button>().Select(static button => button.Label))
            .ToList();
        var mnemonics = labels.Select(ColumnsDialogTests.Mnemonic).OfType<char>().ToList();

        mnemonics.Should().Contain(['S', 'B', 'F']);
        mnemonics.Should().OnlyHaveUniqueItems(String.Join(", ", labels));
    });

    [Fact]
    public Task TheFiles_AreListedWithTheirSizes_AllChecked() => Gui.WithFrame(frame => {
        using var dialog = new AddTorrentDialog(frame, FilePrompt());
        var list = dialog.FileList!;

        list.ItemCount.Should().Be(3);
        list.GetItemText(0).Should().Be(@"Fedora\fedora.iso");
        list.GetItemText(0, 1).Should().Be("3 GB");
        list.GetItemText(1, 1).Should().Be("1 KB");
        Enumerable.Range(0, 3).Should().OnlyContain(row => list.IsItemChecked(row));
        dialog.SkippedFiles.Should().BeNull("every file is downloaded");
        dialog.Choice.Should().Be(new AddChoice(Folder));
    });

    [Fact]
    public Task NoColumn_IsWiderThanItsTextNeeds() => Gui.WithFrame(frame => {
        using var dialog = new AddTorrentDialog(frame, FilePrompt());
        var list = dialog.FileList!;

        // "Fit the heading" stretches a column over the rest of the list while it's the last one.
        var path = Files.Max(file => list.GetTextExtent(file.Path).Width);
        list.GetColumnWidth(0).Should().BeInRange(path, path + list.FromDip(64));
        var size = Math.Max(list.GetTextExtent("Size").Width, list.GetTextExtent("3 GB").Width);
        list.GetColumnWidth(1).Should().BeInRange(size, size + list.FromDip(48));
    });

    [Fact]
    public Task UncheckedFiles_AreSkipped() => Gui.WithFrame(frame => {
        using var dialog = new AddTorrentDialog(frame, FilePrompt());

        dialog.FileList!.CheckItem(1, false);
        dialog.FileList.CheckItem(2, false);

        dialog.SkippedFiles.Should().BeEquivalentTo([1, 2]);
        dialog.TryAccept().Should().BeTrue();
    });

    [Fact]
    public Task OkWithNoFileChecked_SaysSo_AndStaysOpen() => Gui.WithFrame(frame => {
        using var dialog = new AddTorrentDialog(frame, FilePrompt());
        for (var row = 0; row < 3; row++) {
            dialog.FileList!.CheckItem(row, false);
        }

        var shown = CaptureMessages(dialog);

        dialog.TryAccept().Should().BeFalse();
        shown.Should().Equal(new ShownMessage("Choose at least one file to download.",
            MessageDialogStyle.Ok | MessageDialogStyle.IconWarning | MessageDialogStyle.Center));
    });

    [Fact]
    public Task OkWithNoFolder_SaysSo_AndStaysOpen() => Gui.WithFrame(frame => {
        using var dialog = new AddTorrentDialog(frame, MagnetPrompt());
        dialog.FolderField.Value = "  ";
        var shown = CaptureMessages(dialog);

        dialog.TryAccept().Should().BeFalse();
        shown.Should().ContainSingle().Which.Message.Should().Be("Choose a folder to save in.",
            "a sighted keyboard user sees why OK did nothing");
    });

    /// <summary>The message boxes the dialog shows, each closed with OK.</summary>
    private static List<ShownMessage> CaptureMessages(AddTorrentDialog dialog) {
        List<ShownMessage> shown = [];
        dialog.ShowModalDialog = box => {
            var message = box.Should().BeOfType<MessageDialog>().Subject;
            shown.Add(new ShownMessage(message.Message, message.MessageDialogStyle));
            return StandardId.Ok;
        };
        return shown;
    }

    [Fact]
    public Task AMagnetLink_ShowsOnlyTheFolder() => Gui.WithFrame(frame => {
        using var dialog = new AddTorrentDialog(frame, MagnetPrompt());

        dialog.FileList.Should().BeNull();
        dialog.Children.OfType<ListView>().Should().BeEmpty();
        dialog.SkippedFiles.Should().BeNull();
        dialog.TryAccept().Should().BeTrue();
    });

    [Fact]
    public Task TheTitle_NamesTheTorrent_AndItsPositionWhenSeveralAreAdded() => Gui.WithFrame(frame => {
        using (var one = new AddTorrentDialog(frame, MagnetPrompt())) {
            one.Title.Should().Be("Add torrent: Ubuntu");
        }

        using var second = new AddTorrentDialog(frame, FilePrompt(position: 2, count: 3));
        second.Title.Should().Be("Add torrent 2 of 3: Fedora 41");
        AccessibilityInfo.Of(second).Name.Should().Be("Add torrent 2 of 3: Fedora 41");
    });

    [Fact]
    public Task Escape_IsCancel() => Gui.WithFrame(frame => {
        using var dialog = new AddTorrentDialog(frame, FilePrompt());

        // A dialog with a Cancel button closes with its id on Escape.
        dialog.FindWindow(StandardId.Cancel).Should().NotBeNull();
        dialog.EscapeId.Should().BeOneOf(StandardId.Any, StandardId.Cancel);
    });

    [Fact]
    public Task Browse_PutsThePickedFolderInTheField_AndCancelLeavesItAlone() => Gui.WithFrame(frame => {
        using var dialog = new AddTorrentDialog(frame, MagnetPrompt());
        string? offered = null;

        dialog.ShowModalDialog = picker => {
            offered = ((DirDialog)picker).Path;
            return StandardId.Cancel;
        };
        dialog.Browse();
        offered.Should().Be(Folder);
        dialog.Folder.Should().Be(Folder);

        dialog.ShowModalDialog = static picker => {
            ((DirDialog)picker).Path = @"D:\Linux";
            return StandardId.Ok;
        };
        dialog.Browse();
        dialog.Folder.Should().Be(@"D:\Linux");
        dialog.Choice.Should().Be(new AddChoice(@"D:\Linux"));
    });
}
