using AwesomeAssertions;
using Oire.Ondine.Engine;
using Oire.Ondine.Services.Configuration;
using Oire.Ondine.Ui;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// The row above the list: the Show box, which filters the list as View, then Show does, and the Add torrent file
/// button, which does what File, then Open torrent file does.
/// </summary>
public sealed class MainWindowShowBoxTests: IDisposable {
    private MainWindowFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    private void UseSettings(AppSettings settings) {
        _fixture.Dispose();
        _fixture = new MainWindowFixture(settings);
    }

    /// <summary>Builds and shows a window, runs <paramref name="body"/>, then destroys the window.</summary>
    private Task WithWindow(Func<MainWindow, Task> body) => Gui.Run(async () => {
        var window = _fixture.Create();
        try {
            window.TorrentList.StopUpdating();
            window.Show();
            await body(window);
        } finally {
            window.Dispose();
        }

        await Gui.WaitUntil(() => window.IsDisposed);
    });

    private Task WithWindow(Action<MainWindow> body) => WithWindow(window => {
        body(window);
        return Task.CompletedTask;
    });

    private static void Pick(MainWindow window, int index) {
        window.FilterChoice.Selection = index;
        WindowMessages.ChangeChoice(window.FilterChoice.Parent!.NativeHandle, window.FilterChoice.Id,
            window.FilterChoice.NativeHandle);
    }

    private static string ShowItem(MainWindow window, ListFilter filter) =>
        window.MenuItemsOf("View, Show")[(int)filter].Label;

    [Fact]
    public Task TheShowBox_IsAComboBoxNamedAfterItsLabel_WithTheFiltersOfViewShow() => WithWindow(window => {
        var info = AccessibilityInfo.Of(window.FilterChoice);

        info.Role.Should().Be(AccessibleRole.ComboBox, info.ToString());
        info.Name.Should().Be("Show:", info.ToString());
        window.ShowLabel.Should().Be("&Show:");
        window.FilterChoice.Strings.Should().Equal("All", "Downloading", "Seeding", "Paused", "With errors");
        window.FilterChoice.Strings.Should().Equal(window.MenuItemsOf("View, Show")
            .Select(static item => item.Label.Replace("&", "", StringComparison.Ordinal)));
        window.FilterChoice.Selection.Should().Be(0);
    });

    [Fact]
    public Task TheAddButton_IsAButtonNamedAddTorrentFile() => WithWindow(window => {
        var info = AccessibilityInfo.Of(window.AddButton);

        info.Role.Should().Be(AccessibleRole.PushButton, info.ToString());
        info.Name.Should().Be("Add torrent file...", info.ToString());
        window.AddButton.Label.Should().Be("&Add torrent file...");
    });

    [Fact]
    public Task TheList_KeepsItsLabelAndName_AfterTheNewRow() => WithWindow(window => {
        var children = WindowTree.Visible(window).Where(static control => control is not StatusBar).ToList();
        var list = children.IndexOf(window.TorrentList);

        children[list - 1].Should().BeOfType<StaticText>().Which.Label.Should().Be("T&orrents");
        AccessibilityInfo.Of(window.TorrentList).Name.Should().Be("Torrents");
    });

    [Fact]
    public Task TheTabOrder_IsTheShowBox_TheAddButton_ThenTheList() => WithWindow(window => {
        var focusable = WindowTree.Visible(window)
            .Where(static control => control is Choice or Button or ListCtrl).ToList();

        focusable.Should().Equal(window.FilterChoice, window.AddButton, window.TorrentList);
    });

    [Fact]
    public Task Tab_MovesFromTheShowBox_ToTheAddButton_ThenToTheList() => WithWindow(async window => {
        window.Raise();
        window.FilterChoice.SetFocus();
        await Gui.WaitUntil(() => Window.FindFocus() is not null);
        Window.FindFocus().Should().BeSameAs(window.FilterChoice);

        WindowMessages.PostKeyDown(window.FilterChoice.NativeHandle, WindowMessages.Tab);
        await Gui.WaitUntil(() => !ReferenceEquals(Window.FindFocus(), window.FilterChoice));
        Window.FindFocus().Should().BeSameAs(window.AddButton);

        WindowMessages.PostKeyDown(window.AddButton.NativeHandle, WindowMessages.Tab);
        await Gui.WaitUntil(() => !ReferenceEquals(Window.FindFocus(), window.AddButton));
        Window.FindFocus().Should().BeSameAs(window.TorrentList);
    });

    [Fact]
    public Task TheWindow_OpensWithTheFocusInTheList() => Gui.Run(async () => {
        _fixture.Service.Snapshot = Torrents.Many("a", "b");
        var window = _fixture.Create();
        try {
            window.TorrentList.StopUpdating();
            window.Show();
            window.Raise();
            await Gui.WaitUntil(() => window.IsShownOnScreen);
            await Task.Delay(200);

            Window.FindFocus().Should().BeSameAs(window.TorrentList);
        } finally {
            window.Dispose();
        }

        await Gui.WaitUntil(() => window.IsDisposed);
    });

    [Fact]
    public Task PickingInTheShowBox_FiltersTheList_ChecksViewShow_SavesIt_AndAnnouncesIt() {
        _fixture.Service.Snapshot = [Torrents.Make("a"), Torrents.Make("b", TorrentStatus.Paused)];

        return WithWindow(window => {
            Pick(window, (int)ListFilter.Paused);

            window.TorrentList.Model.Filter.Should().Be(ListFilter.Paused);
            window.TorrentList.ItemCount.Should().Be(1);
            window.MenuItemsOf("View, Show")[(int)ListFilter.Paused].IsChecked.Should().BeTrue();
            window.ListLabel.Should().Be("T&orrents: Paused");
            AccessibilityInfo.Of(window.TorrentList).Name.Should().Be("Torrents: Paused");
            _fixture.Settings.ReadBack().View.Filter.Should().Be(ListFilter.Paused);
            window.Announcer.LastMessage.Should().Be("Showing Paused, 1 torrent");
            ShowItem(window, ListFilter.Paused).Should().Be("&Paused");
        });
    }

    [Fact]
    public Task DownInTheShowBox_ShowsTheNextFilter() {
        _fixture.Service.Snapshot = [Torrents.Make("a"), Torrents.Make("b", TorrentStatus.Paused)];

        return WithWindow(window => {
            WindowMessages.PressKey(window.FilterChoice.NativeHandle, WindowMessages.Down);

            window.FilterChoice.StringSelection.Should().Be("Downloading");
            window.TorrentList.Model.Filter.Should().Be(ListFilter.Downloading);
            window.MenuItemsOf("View, Show")[(int)ListFilter.Downloading].IsChecked.Should().BeTrue();
            window.Announcer.LastMessage.Should().Be("Showing Downloading, 1 torrent");
        });
    }

    [Fact]
    public Task ViewShow_MovesTheShowBox() {
        _fixture.Service.Snapshot = [Torrents.Make("a"), Torrents.Make("b", TorrentStatus.Seeding, isComplete: true)];

        return WithWindow(window => {
            window.SetFilter(ListFilter.Seeding);
            window.FilterChoice.Selection.Should().Be((int)ListFilter.Seeding);
            window.FilterChoice.StringSelection.Should().Be("Seeding");

            window.SetFilter(ListFilter.WithErrors);
            window.FilterChoice.StringSelection.Should().Be("With errors");
        });
    }

    [Fact]
    public Task AddingATorrentTheFilterHides_PutsTheShowBoxBackToAll() {
        UseSettings(new AppSettings { View = new ViewSettings { Filter = ListFilter.Seeding } });

        return WithWindow(async window => {
            window.FilterChoice.StringSelection.Should().Be("Seeding");

            await window.AddDroppedFilesAsync([@"C:\Linux.torrent"]);

            window.TorrentList.Model.Filter.Should().Be(ListFilter.All);
            window.FilterChoice.StringSelection.Should().Be("All");
        });
    }

    [Fact]
    public Task TheSavedFilter_IsChosenInTheShowBox_WhenTheWindowOpens() {
        UseSettings(new AppSettings { View = new ViewSettings { Filter = ListFilter.WithErrors } });

        return WithWindow(window => {
            window.FilterChoice.StringSelection.Should().Be("With errors");
            window.MenuItemsOf("View, Show")[(int)ListFilter.WithErrors].IsChecked.Should().BeTrue();
        });
    }

    [Fact]
    public Task PickingTheFilterAlreadyShown_OrNothing_ChangesNothingAndSaysNothing() => WithWindow(window => {
        window.ChooseFilterAt(0);
        window.ChooseFilterAt(-1);
        window.ChooseFilterAt(99);

        window.TorrentList.Model.Filter.Should().Be(ListFilter.All);
        window.Announcer.LastMessage.Should().BeNull();
    });

    [Fact]
    public Task ClickingTheAddButton_OpensTheTorrentFileDialog_AsFileOpenDoes() => WithWindow(async window => {
        string? title = null;
        string? wildcard = null;
        window.ShowModalDialog = dialog => {
            var opened = dialog.Should().BeOfType<FileDialog>().Subject;
            title = opened.Message;
            wildcard = opened.Wildcard;
            return StandardId.Cancel;
        };

        WindowMessages.ClickButton(window.AddButton.Parent!.NativeHandle, window.AddButton.Id,
            window.AddButton.NativeHandle);
        await Gui.WaitUntil(() => wildcard is not null);

        title.Should().Be("Open torrent files");
        wildcard.Should().Be(MainWindow.TorrentFileWildcard);
        _fixture.Service.AddCalls.Should().BeEmpty("the dialog was canceled");
    });
}
