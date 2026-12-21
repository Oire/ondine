using AwesomeAssertions;
using Oire.Ondine.Engine;
using Oire.Ondine.Services.Configuration;
using Oire.Ondine.Ui;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>The Torrent menu: pause or resume, remove, open the folder, pause all, resume all, and the context menu.</summary>
public sealed class MainWindowActionsTests: IDisposable {
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "ondine-actions-" + Guid.NewGuid().ToString("N"));
    private readonly MainWindowFixture _fixture;

    public MainWindowActionsTests() {
        Directory.CreateDirectory(_folder);
        _fixture = new MainWindowFixture(new AppSettings { General = new GeneralSettings { DownloadFolder = _folder } });
    }

    public void Dispose() {
        _fixture.Dispose();
        Directory.Delete(_folder, recursive: true);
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

    /// <summary>Selects the rows of the torrents with <paramref name="ids"/>, the first one focused.</summary>
    private static void Choose(MainWindow window, params string[] ids) {
        var list = window.TorrentList;
        window.TorrentList.FocusTorrent(ids[0]);
        foreach (var id in ids.Skip(1)) {
            var row = list.Model.Rows.ToList().FindIndex(torrent => torrent.Id == id);
            list.Select(row, select: true);
        }
    }

    /// <summary>Answers every dialog with <paramref name="id"/>, keeping what each one said.</summary>
    private static List<ShownMessage> Answer(MainWindow window, int id) {
        List<ShownMessage> shown = [];
        window.ShowModalDialog = dialog => {
            var box = dialog.Should().BeOfType<MessageDialog>().Subject;
            shown.Add(new ShownMessage(box.Message, box.Style));
            return id;
        };
        return shown;
    }

    [Fact]
    public Task PauseOrResume_PausesARunningTorrent_AndSaysSo() {
        _fixture.Service.Snapshot = [Torrents.Make("a", name: "Ubuntu 24.04"), Torrents.Make("b")];

        return WithWindow(async window => {
            Choose(window, "a");

            await window.PauseOrResumeAsync();

            _fixture.Service.Actions.Should().Equal("pause a");
            window.Announcer.LastMessage.Should().Be("Paused Ubuntu 24.04");
            window.TorrentList.CellText(0, ColumnId.Status).Should().Be("Paused", "the list shows the change at once");
            window.TorrentList.FocusedTorrent!.Id.Should().Be("a");
        });
    }

    [Fact]
    public Task PauseOrResume_ResumesWhenEveryChosenTorrentIsStopped() {
        _fixture.Service.Snapshot = [
            Torrents.Make("a", TorrentStatus.Paused),
            Torrents.Make("b", TorrentStatus.Queued),
            Torrents.Make("c", TorrentStatus.BlockedByVpn),
        ];

        return WithWindow(async window => {
            Choose(window, "a", "b", "c");

            await window.PauseOrResumeAsync();

            _fixture.Service.Actions.Should().Equal("resume a", "resume b", "resume c");
            window.Announcer.LastMessage.Should().Be("Resumed 3 torrents");
        });
    }

    [Fact]
    public Task PauseOrResume_PausesThemAll_WhenAnyChosenTorrentRuns() {
        _fixture.Service.Snapshot = [Torrents.Make("a", TorrentStatus.Paused), Torrents.Make("b", TorrentStatus.Seeding)];

        return WithWindow(async window => {
            Choose(window, "a", "b");

            await window.PauseOrResumeAsync();

            _fixture.Service.Actions.Should().Equal("pause a", "pause b");
            window.Announcer.LastMessage.Should().Be("Paused 2 torrents");
        });
    }

    [Fact]
    public Task Resuming_WhileTheKillSwitchBlocks_IsRefused_AndSaysTheVpnIsOff() {
        _fixture.Service.Snapshot = [Torrents.Make("a", TorrentStatus.BlockedByVpn), Torrents.Make("b", TorrentStatus.Paused)];
        _fixture.Service.OnResume = static _ => ResumeResult.BlockedByVpn;

        return WithWindow(async window => {
            Choose(window, "a", "b");

            await window.PauseOrResumeAsync();

            _fixture.Service.Actions.Should().Equal(["resume a"], "the first refusal ends it: none may start");
            window.Announcer.LastMessage.Should().Be("Resume blocked, your VPN is off");
        });
    }

    [Fact]
    public Task Resuming_ATorrentThatStillDoesNotFit_SaysSo() {
        _fixture.Service.Snapshot = [Torrents.Make("a", TorrentStatus.Error, name: "Debian")];
        _fixture.Service.OnResume = static _ => ResumeResult.NotEnoughSpace;

        return WithWindow(async window => {
            Choose(window, "a");

            await window.PauseOrResumeAsync();

            window.Announcer.LastMessage.Should().Be("Can't resume Debian: not enough disk space");
        });
    }

    [Fact]
    public Task PauseOrResume_WithNothingChosen_SaysSo() => WithWindow(async window => {
        await window.PauseOrResumeAsync();

        _fixture.Service.Actions.Should().BeEmpty();
        window.Announcer.LastMessage.Should().Be("No torrent is selected.");
    });

    [Fact]
    public Task APauseThatFails_IsShownBeforeTheRestIsAnnounced() {
        _fixture.Service.Snapshot = [Torrents.Make("a", name: "A"), Torrents.Make("b", name: "B")];
        _fixture.Service.BeforeAction = static id => {
            if (id == "b") {
                throw new IOException("Busy.");
            }
        };

        return WithWindow(async window => {
            Choose(window, "a", "b");
            List<string?> announcedWhenShown = [];
            var shown = new List<string>();
            window.ShowModalDialog = dialog => {
                shown.Add(((MessageDialog)dialog).Message);
                announcedWhenShown.Add(window.Announcer.LastMessage);
                return StandardId.Ok;
            };

            await window.PauseOrResumeAsync();

            shown.Should().Equal("Can't pause B.");
            announcedWhenShown.Should().Equal([null], "the announcement comes after the dialog, or it'd be cut off");
            window.Announcer.LastMessage.Should().Be("Paused A");
        });
    }

    [Fact]
    public Task Remove_AsksFirst_AndKeepTheFiles_RemovesOnlyTheTorrent() {
        _fixture.Service.Snapshot = [Torrents.Make("a", name: "Ubuntu 24.04"), Torrents.Make("b", name: "Debian")];

        return WithWindow(async window => {
            Choose(window, "a");
            var shown = Answer(window, StandardId.Yes);

            await window.RemoveChosenAsync();

            shown.Should().ContainSingle().Which.Message.Should().Be("Do you really want to remove Ubuntu 24.04?");
            _fixture.Service.Actions.Should().Equal("remove a");
            window.Announcer.LastMessage.Should().Be("Removed Ubuntu 24.04");
            window.TorrentList.ItemCount.Should().Be(1);
            window.TorrentList.FocusedTorrent!.Id.Should().Be("b", "the focus moves to the next row");
        });
    }

    [Fact]
    public Task Remove_AndDeleteTheFiles_DeletesThemToo() {
        _fixture.Service.Snapshot = [Torrents.Make("a", name: "A"), Torrents.Make("b", name: "B"), Torrents.Make("c")];

        return WithWindow(async window => {
            Choose(window, "a", "b");
            var shown = Answer(window, StandardId.No);

            await window.RemoveChosenAsync();

            shown.Single().Message.Should().Be("Do you really want to remove these 2 torrents?\nA\nB");
            _fixture.Service.Actions.Should().Equal("remove a with files", "remove b with files");
            window.Announcer.LastMessage.Should().Be("Removed 2 torrents and their files");
        });
    }

    [Fact]
    public Task Remove_WithFilesInUse_SaysTheTorrentsWentAndHowManyFilesStayed() {
        _fixture.Service.Snapshot = [Torrents.Make("a", name: "A"), Torrents.Make("b", name: "B")];
        _fixture.Service.FilesLeftOnRemove = 1;

        return WithWindow(async window => {
            Choose(window, "a", "b");
            List<string> errors = [];
            window.ShowModalDialog = dialog => {
                var box = (MessageDialog)dialog;
                if (box.Style.HasFlag(MessageDialogStyle.IconError)) {
                    errors.Add(box.Message);
                    return StandardId.Ok;
                }

                return StandardId.No;
            };

            await window.RemoveChosenAsync();

            errors.Should().Equal("2 files couldn't be deleted. Another program may be using them; close it, then "
                + "delete the files yourself.");
            window.Announcer.LastMessage.Should().Be("Removed 2 torrents and their files");
            window.TorrentList.ItemCount.Should().Be(0);
        });
    }

    [Fact]
    public Task Remove_ThenCancel_RemovesNothing() {
        _fixture.Service.Snapshot = [Torrents.Make("a")];

        return WithWindow(async window => {
            Choose(window, "a");
            Answer(window, StandardId.Cancel);

            await window.RemoveChosenAsync();

            _fixture.Service.Actions.Should().BeEmpty();
            window.Announcer.LastMessage.Should().BeNull();
            window.TorrentList.ItemCount.Should().Be(1);
        });
    }

    [Fact]
    public Task ARemovalThatFails_IsShownBeforeTheRestIsAnnounced() {
        _fixture.Service.Snapshot = [Torrents.Make("a", name: "A"), Torrents.Make("b", name: "B")];
        _fixture.Service.BeforeAction = static id => {
            if (id == "a") {
                throw new UnauthorizedAccessException("No.");
            }
        };

        return WithWindow(async window => {
            Choose(window, "a", "b");
            List<string> messages = [];
            string? announcedAtTheError = "unset";
            window.ShowModalDialog = dialog => {
                var box = (MessageDialog)dialog;
                messages.Add(box.Message);
                if (box.Style.HasFlag(MessageDialogStyle.IconError)) {
                    announcedAtTheError = window.Announcer.LastMessage;
                    return StandardId.Ok;
                }

                return StandardId.Yes;
            };

            await window.RemoveChosenAsync();

            messages[^1].Should().Be("Can't remove A.");
            announcedAtTheError.Should().BeNull();
            window.Announcer.LastMessage.Should().Be("Removed B");
        });
    }

    [Fact]
    public Task Remove_WithNothingChosen_AsksNothing() => WithWindow(async window => {
        var shown = Answer(window, StandardId.Yes);

        await window.RemoveChosenAsync();

        shown.Should().BeEmpty();
        window.Announcer.LastMessage.Should().Be("No torrent is selected.");
    });

    [Fact]
    public Task OpenDownloadFolder_OpensTheFocusedTorrentsFolder() {
        var saved = Directory.CreateDirectory(Path.Combine(_folder, "Saved")).FullName;
        _fixture.Service.Snapshot = [Torrents.Make("a"), Torrents.Make("b") with { SavePath = saved }];

        return WithWindow(window => {
            Choose(window, "b");
            List<string> opened = [];
            window.OpenFolder = folder => {
                opened.Add(folder);
                return true;
            };
            var shown = Answer(window, StandardId.Ok);

            window.OpenDownloadFolder();

            opened.Should().Equal(saved);
            shown.Should().BeEmpty();
        });
    }

    [Fact]
    public Task OpenDownloadFolder_WithNoTorrent_OpensTheDefaultFolder() => WithWindow(window => {
        List<string> opened = [];
        window.OpenFolder = folder => {
            opened.Add(folder);
            return true;
        };

        window.OpenDownloadFolder();

        opened.Should().Equal(_folder);
    });

    [Fact]
    public Task OpenDownloadFolder_ShowsAnErrorForAMissingFolder() {
        var gone = Path.Combine(_folder, "Gone");
        _fixture.Service.Snapshot = [Torrents.Make("a") with { SavePath = gone }];

        return WithWindow(window => {
            Choose(window, "a");
            var opened = false;
            window.OpenFolder = _ => opened = true;
            var shown = Answer(window, StandardId.Ok);

            window.OpenDownloadFolder();

            opened.Should().BeFalse();
            shown.Should().ContainSingle().Which.Message.Should().Be($"The folder {gone} doesn't exist.");
            shown[0].Style.Should().HaveFlag(MessageDialogStyle.IconError);
        });
    }

    [Fact]
    public Task OpenDownloadFolder_ShowsAnErrorWhenWindowsCannotOpenIt() => WithWindow(window => {
        window.OpenFolder = static _ => false;
        var shown = Answer(window, StandardId.Ok);

        window.OpenDownloadFolder();

        shown.Should().ContainSingle().Which.Message.Should().Be($"Can't open the folder {_folder}.");
    });

    [Fact]
    public Task PauseAll_AndResumeAll_AnnounceTheSameWay() {
        _fixture.Service.Snapshot = [Torrents.Make("a"), Torrents.Make("b"), Torrents.Make("c")];

        return WithWindow(async window => {
            await window.PauseAllAsync();
            window.Announcer.LastMessage.Should().Be("Paused 3 torrents");

            await window.ResumeAllAsync();
            window.Announcer.LastMessage.Should().Be("Resumed 3 torrents");

            _fixture.Service.Actions.Should().Equal("pause all", "resume all");
        });
    }

    [Fact]
    public Task PauseAll_WithOneTorrent_NamesIt() {
        _fixture.Service.Snapshot = [Torrents.Make("a", name: "Ubuntu 24.04")];

        return WithWindow(async window => {
            await window.PauseAllAsync();

            window.Announcer.LastMessage.Should().Be("Paused Ubuntu 24.04");
        });
    }

    [Fact]
    public Task ResumeAll_WhileTheKillSwitchBlocks_SaysTheVpnIsOff() {
        _fixture.Service.Snapshot = [Torrents.Make("a", TorrentStatus.BlockedByVpn)];
        _fixture.Service.OnResumeAll = static () => ResumeResult.BlockedByVpn;

        return WithWindow(async window => {
            await window.ResumeAllAsync();

            window.Announcer.LastMessage.Should().Be("Resume blocked, your VPN is off");
        });
    }

    [Fact]
    public Task ResumeAll_NamesTheTorrentsThatStillDoNotFit() {
        _fixture.Service.Snapshot = [Torrents.Make("a", TorrentStatus.Paused), Torrents.Make("b", TorrentStatus.Paused, "B")];
        _fixture.Service.OnResumeAll = () => {
            // As the engine does: the one that doesn't fit stays stopped with the lack-of-space error.
            _fixture.Service.Snapshot = [
                Torrents.Make("a", TorrentStatus.Downloading),
                Torrents.Make("b", TorrentStatus.Error, "B"),
            ];
            return ResumeResult.NotEnoughSpace;
        };

        return WithWindow(async window => {
            await window.ResumeAllAsync();

            window.Announcer.LastMessage.Should().Be("Resumed a. Can't resume B: not enough disk space");
        });
    }

    [Fact]
    public void CtrlShiftP_IsThePauseOrResumeAllKey_AndNothingElse() {
        MainWindow.IsPauseOrResumeAllKey((KeyCode)'P', KeyModifiers.Control | KeyModifiers.Shift).Should().BeTrue();
        MainWindow.IsPauseOrResumeAllKey((KeyCode)'P', KeyModifiers.Control).Should().BeFalse("Ctrl+P is the menu's");
        MainWindow.IsPauseOrResumeAllKey((KeyCode)'P', KeyModifiers.Shift).Should().BeFalse();
        MainWindow.IsPauseOrResumeAllKey((KeyCode)'P', KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Alt)
            .Should().BeFalse();
        MainWindow.IsPauseOrResumeAllKey((KeyCode)'V', KeyModifiers.Control | KeyModifiers.Shift).Should().BeFalse();
        MainWindow.IsPasteKey((KeyCode)'P', KeyModifiers.Control | KeyModifiers.Shift).Should().BeFalse();
    }

    [Fact]
    public Task CtrlShiftP_IsNoMenuShortcut_SoTheMenusKeepTheirItems() => WithWindow(window => {
        var labels = window.MenuLevels.SelectMany(static level => level.Labels).ToList();

        labels.Should().NotContain(static label => label.Contains("Ctrl+Shift+P", StringComparison.OrdinalIgnoreCase));
        window.MenuItemsOf("Torrent").Select(static item => item.Label).Should().Contain(["P&ause all", "Resu&me all"]);
    });

    [Fact]
    public Task PauseOrResumeAll_PausesEveryTorrent_WhenAnyRuns_EvenOneTheFilterHides() {
        _fixture.Service.Snapshot = [
            Torrents.Make("a", TorrentStatus.Paused),
            Torrents.Make("b", TorrentStatus.Seeding, isComplete: true),
            Torrents.Make("c", TorrentStatus.Queued),
        ];

        return WithWindow(async window => {
            window.SetFilter(ListFilter.Paused);

            await window.PauseOrResumeAllAsync();

            _fixture.Service.Actions.Should().Equal("pause all");
            window.Announcer.LastMessage.Should().Be("Paused 3 torrents");
        });
    }

    [Fact]
    public Task PauseOrResumeAll_ResumesEveryTorrent_WhenNoneRuns() {
        _fixture.Service.Snapshot = [
            Torrents.Make("a", TorrentStatus.Paused),
            Torrents.Make("b", TorrentStatus.Queued),
            Torrents.Make("c", TorrentStatus.Error),
        ];

        return WithWindow(async window => {
            await window.PauseOrResumeAllAsync();

            _fixture.Service.Actions.Should().Equal("resume all");
            window.Announcer.LastMessage.Should().Be("Resumed 3 torrents");
        });
    }

    [Fact]
    public Task PauseOrResumeAll_TwiceInARow_PausesThenResumes() {
        _fixture.Service.Snapshot = [Torrents.Make("a"), Torrents.Make("b", TorrentStatus.Paused)];

        return WithWindow(async window => {
            await window.PauseOrResumeAllAsync();
            window.Announcer.LastMessage.Should().Be("Paused 2 torrents");

            await window.PauseOrResumeAllAsync();
            window.Announcer.LastMessage.Should().Be("Resumed 2 torrents");

            _fixture.Service.Actions.Should().Equal("pause all", "resume all");
        });
    }

    [Fact]
    public Task PauseOrResumeAll_WhileTheKillSwitchBlocks_SaysTheVpnIsOff() {
        _fixture.Service.Snapshot = [Torrents.Make("a", TorrentStatus.BlockedByVpn)];
        _fixture.Service.OnResumeAll = static () => ResumeResult.BlockedByVpn;

        return WithWindow(async window => {
            await window.PauseOrResumeAllAsync();

            window.Announcer.LastMessage.Should().Be("Resume blocked, your VPN is off");
        });
    }

    [Fact]
    public Task PauseOrResumeAll_ThatFails_ShowsResumeAllsError() {
        _fixture.Service.Snapshot = [Torrents.Make("a", TorrentStatus.Paused, "Ubuntu")];
        _fixture.Service.OnResumeAll = static () => throw new IOException("The disk went away.");

        return WithWindow(async window => {
            var shown = Answer(window, StandardId.Ok);

            await window.PauseOrResumeAllAsync();

            shown.Should().ContainSingle().Which.Message.Should().Be("Can't resume Ubuntu.");
            shown[0].Style.Should().HaveFlag(MessageDialogStyle.IconError);
        });
    }

    [Fact]
    public Task PauseOrResumeAll_WithNoTorrents_SaysSo() => WithWindow(async window => {
        await window.PauseOrResumeAllAsync();

        window.Announcer.LastMessage.Should().Be("There are no torrents.");
        _fixture.Service.Actions.Should().BeEmpty();
    });

    [Fact]
    public Task PauseAll_AndResumeAll_WithNoTorrents_SaySo() => WithWindow(async window => {
        await window.PauseAllAsync();
        window.Announcer.LastMessage.Should().Be("There are no torrents.");

        await window.ResumeAllAsync();
        window.Announcer.LastMessage.Should().Be("There are no torrents.");

        _fixture.Service.Actions.Should().BeEmpty();
    });

    [Fact]
    public Task TheTorrentMenu_IsWired() => WithWindow(window => {
        var torrent = window.MenuItemsOf("Torrent");

        torrent.Select(static item => item.Label).Should().Equal(
            "&Pause or resume\tCtrl+P",
            "&Remove...\tDelete",
            "&Details...",
            "Open download &folder\tCtrl+E",
            "P&ause all",
            "Resu&me all"
        );
        torrent.Should().OnlyContain(static item => item.IsEnabled);
        window.MenuItemsOf("Context menu").Should().OnlyContain(static item => item.IsEnabled);
    });

    [Fact]
    public Task TheContextMenu_HasTheTorrentMenusItems_AtTheFocusedRow() {
        _fixture.Service.Snapshot = Torrents.Many("a", "b", "c");

        return WithWindow(window => {
            Choose(window, "b");
            List<(Menu Menu, Point Position)> popups = [];
            window.ShowPopupMenu = (menu, position) => {
                popups.Add((menu, position));
                return true;
            };

            window.ShowContextMenu();

            popups.Should().ContainSingle();
            var found = window.TorrentList.GetItemRect(1);
            found.Should().NotBeNull();
            var row = found!.Value;
            popups[0].Position.Should().Be(new Point(row.X, row.Y + row.Height), "it opens under the focused row");

            var labels = window.MenuItemsOf("Context menu").Select(static item => item.Label);
            labels.Should().Equal(window.MenuItemsOf("Torrent").Select(static item => item.Label));
            window.MenuItemsOf("Context menu").Should().OnlyContain(item => item.Menu == popups[0].Menu);
        });
    }

    [Fact]
    public Task TheContextMenu_OnAnEmptyList_OpensAtItsTopLeft() => WithWindow(window => {
        Point? shownAt = null;
        window.ShowPopupMenu = (_, position) => {
            shownAt = position;
            return true;
        };

        window.ShowContextMenu();

        shownAt.Should().Be(new Point(0, 0));
    });

    [Fact]
    public Task TheContextMenuKey_OnTheList_OpensTheContextMenu() {
        _fixture.Service.Snapshot = Torrents.Many("a");

        return WithWindow(window => {
            var popups = 0;
            window.ShowPopupMenu = (_, _) => {
                popups++;
                return true;
            };

            WindowMessages.PressContextMenuKey(window.TorrentList.NativeHandle);

            popups.Should().Be(1);
        });
    }

    [Fact]
    public Task ChoosingTheMenuItems_RunsTheirActions() {
        _fixture.Service.Snapshot = [Torrents.Make("a", name: "Ubuntu 24.04")];

        return WithWindow(window => {
            Choose(window, "a");
            Answer(window, StandardId.Yes);
            var items = window.MenuItemsOf("Torrent").ToDictionary(static item => item.Label.Split('	')[0]);

            WindowMessages.ChooseMenuItem(window.NativeHandle, items["&Pause or resume"].Id);
            window.Announcer.LastMessage.Should().Be("Paused Ubuntu 24.04");

            WindowMessages.ChooseMenuItem(window.NativeHandle, items["Resu&me all"].Id);
            WindowMessages.ChooseMenuItem(window.NativeHandle, items["P&ause all"].Id);
            WindowMessages.ChooseMenuItem(window.NativeHandle, items["&Remove..."].Id);

            _fixture.Service.Actions.Should().Equal("pause a", "resume all", "pause all", "remove a");
            window.Announcer.LastMessage.Should().Be("Removed Ubuntu 24.04");
        });
    }
}
