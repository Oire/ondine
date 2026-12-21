using AwesomeAssertions;
using Oire.Ondine.Engine;
using Oire.Ondine.KillSwitch;
using Oire.Ondine.Services.Configuration;
using Oire.Ondine.Tests.KillSwitch;
using Oire.Ondine.Ui;
using Oire.Ondine.Ui.SettingsPages;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// <see cref="SettingsDialog"/> and its four pages: labels and names, the tabs, the values shown and collected, the
/// checks on OK and Apply, and Escape.
/// </summary>
public sealed class SettingsDialogTests: IDisposable {
    private readonly MainWindowFixture _fixture = new();
    private readonly FakeKillSwitchState _killSwitch = new();
    private readonly List<AdapterInfo> _adapters = [
        FakeNetworkSource.Adapter("WireGuard", "10.0.0.2"),
        FakeNetworkSource.Adapter("Ethernet", "192.168.1.10"),
        new() {
            Name = "Loopback Pseudo-Interface 1",
            Id = "{lo}",
            Kind = System.Net.NetworkInformation.NetworkInterfaceType.Loopback,
        },
    ];

    public void Dispose() => _fixture.Dispose();

    private SettingsDialog Create(Window parent, AppSettings? settings = null, SettingsPage page = SettingsPage.General) =>
        new(parent, settings ?? new AppSettings(), _killSwitch, () => _adapters, page);

    private Task WithDialog(Action<SettingsDialog> body, AppSettings? settings = null) => Gui.WithFrame(frame => {
        using var dialog = Create(frame, settings);
        body(dialog);
    });

    private static IEnumerable<Window> PagesOf(SettingsDialog dialog) =>
        [dialog.General, dialog.Connection, dialog.Vpn, dialog.Notifications];

    /// <summary>Every control on a page, those in a group box included, in the order they were made.</summary>
    private static List<Window> Controls(Window page) =>
        [.. page.Children.SelectMany(static child => child is StaticBox box ? [child, .. box.Children] : new[] { child })];

    [Fact]
    public Task TheTabs_AreGeneralConnectionVpnProtectionAndNotifications() => WithDialog(dialog => {
        Enumerable.Range(0, dialog.Pages.Pages.Count).Select(dialog.Pages.GetPageText)
            .Should().Equal("General", "Connection", "VPN protection", "Notifications");
        dialog.Title.Should().Be("Settings");
        dialog.Pages.SelectedIndex.Should().Be((int)SettingsPage.General);
    });

    [Fact]
    public Task EveryInput_HasTheLabelMadeJustBeforeIt_AndAnAccessibleName() => WithDialog(dialog => {
        var inputs = 0;
        foreach (var page in PagesOf(dialog)) {
            var controls = Controls(page);
            for (var index = 0; index < controls.Count; index++) {
                switch (controls[index]) {
                    case TextCtrl or Choice:
                        var label = controls[index - 1].Should().BeOfType<StaticText>(
                            "the label is made just before the field it names").Subject;
                        label.Label.Should().Contain("&");
                        var field = AccessibilityInfo.Of(controls[index]);
                        field.Name.Should().Be(label.Label.Replace("&", "", StringComparison.Ordinal), field.ToString());
                        inputs++;
                        break;
                    case CheckBox or Button:
                        var control = AccessibilityInfo.Of(controls[index]);
                        control.Name.Should().Be(controls[index].Label.Replace("&", "", StringComparison.Ordinal),
                            control.ToString());
                        controls[index].Label.Should().Contain("&");
                        inputs++;
                        break;
                }
            }
        }

        inputs.Should().Be(32, "every field, check box and button on the four pages was checked");
        AccessibilityInfo.Of(dialog.General.HotkeyField).Name.Should().Be("Show or hide Ondine from anywhere:");
        AccessibilityInfo.Of(dialog.Connection.Port).Name.Should().Be("Incoming port (0 picks one at random):");
        AccessibilityInfo.Of(dialog.Vpn.Adapter).Role.Should().Be(AccessibleRole.ComboBox);
        AccessibilityInfo.Of(dialog.Vpn.State).Name.Should().Be("Current state:");
    });

    [Fact]
    public Task TheNotes_AreTheDescriptionsOfTheControlsTheyExplain() => WithDialog(dialog => {
        static string? DescriptionOf(Window control) =>
            control.Accessible.Should().BeOfType<DescriptionProvider>().Subject.Description;

        DescriptionOf(dialog.General.HotkeyField).Should().Be(
            "To change the key, press the new one in the field, with Ctrl or Alt. Backspace turns it off.");
        DescriptionOf(dialog.Connection.MaxActiveDownloads).Should().Be("Torrents over these limits wait as Queued.");
        DescriptionOf(dialog.Connection.MaxActiveSeeds).Should().Be("Torrents over these limits wait as Queued.");
        DescriptionOf(dialog.Connection.PauseOnMetered).Should().Be("You can still resume a paused torrent by hand.");
        DescriptionOf(dialog.Connection.SeedingGoal).Should().Be(
            "When a torrent reaches its goal, it stops seeding and shows as Paused.");
        DescriptionOf(dialog.Vpn.UseProtection).Should().StartWith("With VPN protection on, torrents connect only");
        DescriptionOf(dialog.Vpn.Adapter).Should().StartWith("Proxy-based tools, such as Xray");

        // The names still come from the labels, and the key field isn't said to be read-only.
        AccessibilityInfo.Of(dialog.General.HotkeyField).Name.Should().Be("Show or hide Ondine from anywhere:");
        AccessibilityInfo.Of(dialog.Connection.MaxActiveSeeds).Name
            .Should().Be("Maximum active seeds (0 for no limit):");
        AccessibilityInfo.Of(dialog.Vpn.UseProtection).Name.Should().Be("Use VPN protection (the kill switch)");
        var hotkey = (DescriptionProvider)dialog.General.HotkeyField.Accessible!;
        hotkey.State.Should().NotBeNull();
        hotkey.State!.Value.HasFlag(AccessibleStates.ReadOnly).Should().BeFalse();
        ((DescriptionProvider)dialog.Connection.MaxActiveSeeds.Accessible!).State.Should().BeNull(
            "every other control keeps its standard state");
    });

    [Fact]
    public Task TheMnemonics_DifferOnEachPage_FromEachOtherAndFromTheButtons() => WithDialog(dialog => {
        var buttons = new[] { dialog.OkButton, dialog.CancelButton, dialog.ApplyButton }
            .Select(static button => button.Label).ToList();

        foreach (var page in PagesOf(dialog)) {
            var labels = Controls(page)
                .Where(static control => control is StaticText or CheckBox or Button)
                .Select(static control => control.Label)
                .Where(static label => label.Contains('&', StringComparison.Ordinal))
                .Concat(buttons)
                .ToList();
            var mnemonics = labels.Select(ColumnsDialogTests.Mnemonic).OfType<char>().ToList();

            mnemonics.Should().OnlyHaveUniqueItems(String.Join(", ", labels));
        }
    });

    [Fact]
    public Task ThePages_ShowTheSettings() {
        var settings = new AppSettings {
            General = new GeneralSettings {
                Language = "fr",
                StartWithWindows = true,
                DownloadFolder = @"D:\Torrents",
                ShowHideHotkey = "Ctrl+Alt+F9",
            },
            Connection = new ConnectionSettings {
                Port = 6881,
                DownloadLimitKBps = 500,
                PauseOnMetered = false,
                SeedingGoal = new SeedingGoalSettings { Kind = SeedingGoalKind.Ratio, Ratio = 1.5 },
            },
            Vpn = new VpnSettings { Enabled = true, AdapterName = "WireGuard", AutoResume = true },
            Notifications = new NotificationSettings { VpnBack = false, Sounds = false },
        };

        return WithDialog(dialog => {
            dialog.General.Language.SelectedItem.Should().Be("Français");
            dialog.General.StartWithWindows.IsChecked.Should().BeTrue();
            dialog.General.CloseToTray.IsChecked.Should().BeFalse();
            dialog.General.ReserveDiskSpace.IsChecked.Should().BeTrue();
            dialog.General.DownloadFolder.Value.Should().Be(@"D:\Torrents");
            dialog.General.HotkeyField.Value.Should().Be("Ctrl+Alt+F9");

            dialog.Connection.Port.Value.Should().Be("6881");
            dialog.Connection.MaxConnections.Value.Should().Be("200");
            dialog.Connection.DownloadLimit.Value.Should().Be("500");
            dialog.Connection.PauseOnMetered.IsChecked.Should().BeFalse();
            dialog.Connection.GoalKind.Should().Be(SeedingGoalKind.Ratio);
            dialog.Connection.Ratio.Value.Should().Be("1.5");
            dialog.Connection.Ratio.IsEnabled.Should().BeTrue();
            dialog.Connection.Hours.IsEnabled.Should().BeFalse("only the chosen goal's field can be changed");

            dialog.Vpn.UseProtection.IsChecked.Should().BeTrue();
            dialog.Vpn.Adapter.SelectedItem.Should().Be("WireGuard (WireGuard adapter)");
            dialog.Vpn.AutoResume.IsChecked.Should().BeTrue();

            dialog.Notifications.Finished.IsChecked.Should().BeTrue();
            dialog.Notifications.VpnBack.IsChecked.Should().BeFalse();
            dialog.Notifications.Sounds.IsChecked.Should().BeFalse();
            dialog.Notifications.Toasts.IsChecked.Should().BeTrue();
        }, settings);
    }

    [Fact]
    public Task TheLanguageChoice_ListsSystemFirst_ThenEachLanguageInItself() => WithDialog(dialog => {
        dialog.General.Language.Items.Should().Equal(
            "System", "English", "Русский", "Українська", "Français", "עברית", "Deutsch");
        dialog.General.Language.SelectedIndex.Should().Be(0);
        dialog.General.LanguageSetting.Should().Be("System");

        dialog.General.Language.SelectedIndex = 5;
        dialog.General.LanguageSetting.Should().Be("he");
    });

    [Fact]
    public Task Collect_TakesWhatEveryPageShows() => WithDialog(dialog => {
        dialog.General.Language.SelectedIndex = 3;
        dialog.General.CloseToTray.IsChecked = true;
        dialog.General.DownloadFolder.Value = @"  E:\Downloads  ";
        dialog.General.HotkeyField.HandleKey(KeyCode.F11, KeyModifiers.Control | KeyModifiers.Alt);
        dialog.Connection.Port.Value = "51413";
        dialog.Connection.UploadLimit.Value = "100";
        dialog.Connection.MaxActiveSeeds.Value = "3";
        dialog.Connection.SeedingGoal.SelectedIndex = 2;
        dialog.Connection.Hours.Value = "48";
        dialog.Vpn.UseProtection.IsChecked = true;
        dialog.Vpn.Adapter.SelectedIndex = 1;
        dialog.Notifications.Errors.IsChecked = false;

        var settings = dialog.Collect();

        settings.Should().NotBeNull();
        settings!.General.Language.Should().Be("uk");
        settings.General.CloseToTray.Should().BeTrue();
        settings.General.DownloadFolder.Should().Be(@"E:\Downloads");
        settings.General.ShowHideHotkey.Should().Be("Ctrl+Alt+F11");
        settings.Connection.Port.Should().Be(51413);
        settings.Connection.UploadLimitKBps.Should().Be(100);
        settings.Connection.MaxActiveSeeds.Should().Be(3);
        settings.Connection.SeedingGoal.Should().Be(new SeedingGoalSettings { Kind = SeedingGoalKind.SeedingTime, Hours = 48 });
        settings.Vpn.Enabled.Should().BeTrue();
        settings.Vpn.AdapterName.Should().Be("Ethernet");
        settings.Vpn.AdapterId.Should().Be("{Ethernet}");
        settings.Notifications.Errors.Should().BeFalse();
        settings.View.Should().Be(new AppSettings().View, "the view isn't on any page");
    });

    [Theory]
    [InlineData("70000")]
    [InlineData("-1")]
    [InlineData("port")]
    [InlineData("")]
    public Task AnOutOfRangePort_IsRefused_NamingTheFieldAndItsRange(string port) => WithDialog(dialog => {
        List<ShownMessage> shown = [];
        dialog.ShowModalDialog = box => {
            var message = (MessageDialog)box;
            shown.Add(new ShownMessage(message.Message, message.Style));
            return StandardId.Ok;
        };
        var applied = 0;
        dialog.Apply = _ => {
            applied++;
            return Task.FromResult(new SettingsApplyResult(true, false, []));
        };
        dialog.Connection.Port.Value = port;

        dialog.Collect().Should().BeNull();

        shown.Should().ContainSingle().Which.Message.Should().Be("The port must be a whole number from 0 to 65535.");
        shown[0].Style.Should().HaveFlag(MessageDialogStyle.IconWarning);
        dialog.Pages.SelectedIndex.Should().Be((int)SettingsPage.Connection, "the page with the field is shown");
        applied.Should().Be(0);
    });

    [Fact]
    public Task OkAndApply_WithAFieldOutOfRange_PutNothingInForce() => WithDialog(dialog => {
        dialog.ShowModalDialog = static _ => StandardId.Ok;
        var applied = 0;
        dialog.Apply = _ => {
            applied++;
            return Task.FromResult(new SettingsApplyResult(true, false, []));
        };
        dialog.Connection.MaxConnections.Value = "0";

        dialog.AcceptAsync().IsCompleted.Should().BeTrue();
        dialog.ApplyAsync().IsCompleted.Should().BeTrue();

        applied.Should().Be(0);
    });

    [Theory]
    [InlineData(nameof(ConnectionPage.MaxConnections), "0", "Maximum connections must be a whole number from 1 to 10000.")]
    [InlineData(nameof(ConnectionPage.DownloadLimit), "1000001",
        "The download limit must be a whole number of KB/s from 0 to 1000000.")]
    [InlineData(nameof(ConnectionPage.UploadLimit), "-5", "The upload limit must be a whole number of KB/s from 0 to 1000000.")]
    [InlineData(nameof(ConnectionPage.MaxActiveDownloads), "1001",
        "Maximum active downloads must be a whole number from 0 to 1000.")]
    [InlineData(nameof(ConnectionPage.MaxActiveSeeds), "2.5", "Maximum active seeds must be a whole number from 0 to 1000.")]
    public Task EachNumber_IsChecked(string field, string value, string message) => WithDialog(dialog => {
        var text = (TextCtrl)typeof(ConnectionPage).GetProperty(field,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(dialog.Connection)!;
        text.Value = value;

        dialog.Connection.Check().Should().Be(new FieldError(text, message));
    });

    [Fact]
    public Task TheRatioAndTheHours_AreCheckedOnlyForTheGoalChosen() => WithDialog(dialog => {
        var page = dialog.Connection;
        page.Ratio.Value = "0";
        page.Hours.Value = "0";
        page.Check().Should().BeNull("Keep seeding uses neither");

        page.SeedingGoal.SelectedIndex = 1;
        page.Check()!.Message.Should().Be("The ratio must be a number from 0.1 to 100.");

        page.SeedingGoal.SelectedIndex = 2;
        page.Check()!.Message.Should().Be("The hours must be a number from 1 to 10000.");

        page.Hours.Value = "12.5";
        page.Check().Should().BeNull();
        page.WriteTo(new ConnectionSettings()).SeedingGoal.Should().Be(
            new SeedingGoalSettings { Kind = SeedingGoalKind.SeedingTime, Hours = 12.5 },
            "a ratio out of range for a goal not chosen keeps the one before");
    });

    [Fact]
    public Task VpnProtectionOn_WithNoAdapter_IsRefused() {
        _adapters.Clear();

        return WithDialog(dialog => {
            dialog.Vpn.Adapter.Items.Count.Should().Be(0);
            dialog.Vpn.Check().Should().BeNull("with protection off, no adapter is needed");

            dialog.Vpn.UseProtection.IsChecked = true;

            dialog.Vpn.Check()!.Message.Should().Be("Choose the VPN's network adapter, or turn VPN protection off.");
            dialog.Vpn.Check()!.Field.Should().BeSameAs(dialog.Vpn.Adapter);
        });
    }

    [Fact]
    public Task TheAdapters_LeaveOutLoopback_AndKeepAChosenOneThatIsGone() {
        var settings = new AppSettings {
            Vpn = new VpnSettings { Enabled = true, AdapterName = "AmneziaWG", AdapterId = "{amnezia}" },
        };

        return WithDialog(dialog => {
            dialog.Vpn.Adapter.Items.Should().Equal(
                "AmneziaWG (not connected)", "WireGuard (WireGuard adapter)", "Ethernet (Ethernet adapter)");
            dialog.Vpn.Adapter.SelectedIndex.Should().Be(0);
            dialog.Vpn.WriteTo(settings.Vpn).Should().Be(settings.Vpn);
        }, settings);
    }

    [Fact]
    public Task Refresh_ReadsTheAdaptersAndTheStateAgain_KeepingTheChoice() => WithDialog(dialog => {
        dialog.Vpn.Adapter.SelectedIndex = 1;
        dialog.Vpn.State.Value.Should().Be("Off");

        _adapters.Insert(0, FakeNetworkSource.Adapter("OpenVPN", "10.8.0.2"));
        _killSwitch.Change(KillSwitchState.Blocked, "WireGuard is not connected");
        dialog.Vpn.Refresh();

        dialog.Vpn.Adapter.Items.Should().HaveCount(3);
        dialog.Vpn.Adapter.SelectedItem.Should().Be("Ethernet (Ethernet adapter)");
        dialog.Vpn.State.Value.Should().Be("Blocked: WireGuard is not connected");
        dialog.Announcer.LastMessage.Should().Be("Refreshed, 3 adapters");
    });

    /// <summary>Adapters as a laptop has them: filter drivers, WAN miniports, a VPN, Wi-Fi and a cable unplugged.</summary>
    private void UseLaptopAdapters() {
        _adapters.Clear();
        _adapters.AddRange([
            new() { Name = "Ethernet", Id = "{eth}", Description = "Intel(R) Ethernet Connection",
                Kind = System.Net.NetworkInformation.NetworkInterfaceType.Ethernet },
            new() { Name = "Wi-Fi", Id = "{wifi}", Description = "Intel(R) Wi-Fi 6E AX211 160MHz", IsUp = true,
                Kind = System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211 },
            new() { Name = "Wi-Fi-QoS Packet Scheduler-0000", Id = "{qos}",
                Description = "Intel(R) Wi-Fi 6E AX211 160MHz-QoS Packet Scheduler-0000" },
            new() { Name = "Local Area Connection* 2", Id = "{ikev2}", Description = "WAN Miniport (IKEv2)",
                Kind = System.Net.NetworkInformation.NetworkInterfaceType.Tunnel },
            new() { Name = "BlancVPN", Id = "{blanc}", Description = "BlancVPN WireGuard", IsUp = true },
            new() { Name = "Loopback Pseudo-Interface 1", Id = "{lo}", IsUp = true,
                Kind = System.Net.NetworkInformation.NetworkInterfaceType.Loopback },
        ]);
    }

    private static void ClickShowAll(SettingsDialog dialog) =>
        WindowMessages.ClickButton(dialog.Vpn.NativeHandle, dialog.Vpn.ShowAll.Id, dialog.Vpn.ShowAll.NativeHandle);

    [Fact]
    public Task ShowAllAdapters_IsACheckBox_OffAtFirst() => WithDialog(dialog => {
        var info = AccessibilityInfo.Of(dialog.Vpn.ShowAll);

        info.Role.Should().Be(AccessibleRole.CheckButton, info.ToString());
        info.Name.Should().Be("Show all adapters", info.ToString());
        dialog.Vpn.ShowAll.Label.Should().Be("Show a&ll adapters");
        dialog.Vpn.ShowAll.IsChecked.Should().BeFalse();
    });

    [Fact]
    public Task TheAdapters_ListTheVpnFirst_ThenTheConnectedOnes_AndHideTheNoise() {
        UseLaptopAdapters();

        return WithDialog(dialog => {
            dialog.Vpn.Adapter.Items.Should().Equal(
                "BlancVPN (BlancVPN WireGuard)", "Wi-Fi (Intel(R) Wi-Fi 6E AX211 160MHz)");
            dialog.Vpn.Adapter.SelectedIndex.Should().Be(-1, "no adapter was chosen yet");
        });
    }

    [Fact]
    public Task ShowAllAdapters_ListsEveryOneButLoopback_KeepingTheChoice_AndBackAgain() {
        UseLaptopAdapters();

        return WithDialog(dialog => {
            dialog.Vpn.Adapter.SelectedIndex = 1;

            ClickShowAll(dialog);

            dialog.Vpn.ShowAll.IsChecked.Should().BeTrue();
            dialog.Vpn.Adapter.Items.Should().Equal(
                "BlancVPN (BlancVPN WireGuard)",
                "Wi-Fi (Intel(R) Wi-Fi 6E AX211 160MHz)",
                "Ethernet (Intel(R) Ethernet Connection)",
                "Wi-Fi-QoS Packet Scheduler-0000 (Intel(R) Wi-Fi 6E AX211 160MHz-QoS Packet Scheduler-0000)",
                "Local Area Connection* 2 (WAN Miniport (IKEv2))");
            dialog.Vpn.ChosenAdapter.Should().Be(("Wi-Fi", "{wifi}"));

            dialog.Vpn.Refresh();
            dialog.Announcer.LastMessage.Should().Be("Refreshed, 5 adapters");

            ClickShowAll(dialog);

            dialog.Vpn.Adapter.Items.Should().HaveCount(2);
            dialog.Vpn.ChosenAdapter.Should().Be(("Wi-Fi", "{wifi}"));
            dialog.Vpn.Refresh();
            dialog.Announcer.LastMessage.Should().Be("Refreshed, 2 adapters");
        });
    }

    [Fact]
    public Task TheChosenAdapter_IsListed_EvenWhenItIsHiddenOrDown() {
        UseLaptopAdapters();
        var settings = new AppSettings {
            Vpn = new VpnSettings { Enabled = true, AdapterName = "Ethernet", AdapterId = "{eth}" },
        };

        return WithDialog(dialog => {
            dialog.Vpn.Adapter.Items.Should().Equal(
                "BlancVPN (BlancVPN WireGuard)",
                "Wi-Fi (Intel(R) Wi-Fi 6E AX211 160MHz)",
                "Ethernet (Intel(R) Ethernet Connection)");
            dialog.Vpn.Adapter.SelectedItem.Should().Be("Ethernet (Intel(R) Ethernet Connection)");
            dialog.Vpn.WriteTo(settings.Vpn).Should().Be(settings.Vpn);
        }, settings);
    }

    [Fact]
    public Task ShowAllAdapters_IsNotSaved() {
        UseLaptopAdapters();
        var settings = new AppSettings {
            Vpn = new VpnSettings { Enabled = true, AdapterName = "BlancVPN", AdapterId = "{blanc}" },
        };

        return WithDialog(dialog => {
            ClickShowAll(dialog);

            dialog.Vpn.WriteTo(settings.Vpn).Should().Be(settings.Vpn);
        }, settings);
    }

    [Fact]
    public Task AdaptersThatCannotBeRead_ListNothing_WithShowAllToo() => Gui.WithFrame(frame => {
        using var dialog = new SettingsDialog(frame, new AppSettings(), _killSwitch,
            static () => throw new InvalidOperationException("No adapters"), SettingsPage.Vpn);

        dialog.Vpn.Adapter.Items.Count.Should().Be(0);
        ClickShowAll(dialog);
        dialog.Vpn.Adapter.Items.Count.Should().Be(0);
        dialog.Vpn.Refresh();
        dialog.Announcer.LastMessage.Should().Be("Refreshed, 0 adapters");
    });

    [Fact]
    public void TheState_IsSaidInWords() {
        VpnPage.StateText(KillSwitchState.Off, null).Should().Be("Off");
        VpnPage.StateText(KillSwitchState.Protected, null).Should().Be("Protected by the VPN");
        VpnPage.StateText(KillSwitchState.Blocked, null).Should().Be("Blocked, the VPN is off");
        VpnPage.StateText(KillSwitchState.Blocked, "WireGuard is not connected")
            .Should().Be("Blocked: WireGuard is not connected");
    }

    [Fact]
    public Task OpenedOnAPage_ShowsThatPage() => Gui.WithFrame(frame => {
        using var dialog = Create(frame, page: SettingsPage.Vpn);

        dialog.Pages.SelectedIndex.Should().Be((int)SettingsPage.Vpn);
    });

    [Fact]
    public Task Apply_HandsTheSettingsOver_AndShowsWhatCouldNotBeApplied() => Gui.WithFrame(async frame => {
        using var dialog = Create(frame);
        List<ShownMessage> shown = [];
        dialog.ShowModalDialog = box => {
            var message = (MessageDialog)box;
            shown.Add(new ShownMessage(message.Message, message.Style));
            return StandardId.Ok;
        };
        List<AppSettings> applied = [];
        dialog.Apply = settings => {
            applied.Add(settings);
            return Task.FromResult(new SettingsApplyResult(true, false, ["One.", "Two."]));
        };
        dialog.Connection.Port.Value = "6881";

        await dialog.ApplyAsync();

        applied.Should().ContainSingle().Which.Connection.Port.Should().Be(6881);
        shown.Should().ContainSingle().Which.Should().Be(new ShownMessage("One.\nTwo.",
            MessageDialogStyle.Ok | MessageDialogStyle.IconError | MessageDialogStyle.Center));
        dialog.LanguageChanged.Should().BeFalse();
        dialog.Announcer.LastMessage.Should().BeNull("the problems are what's said");
    });

    [Fact]
    public Task Apply_ThatPutsEverythingInForce_SaysSo() => Gui.WithFrame(async frame => {
        using var dialog = Create(frame);
        dialog.ShowModalDialog = static _ => StandardId.Ok;
        dialog.Apply = static _ => Task.FromResult(new SettingsApplyResult(true, false, []));

        await dialog.ApplyAsync();

        dialog.Announcer.LastMessage.Should().Be("Settings applied");
    });

    [Fact]
    public Task ANewLanguage_IsReportedToTheMainWindow() => Gui.WithFrame(async frame => {
        using var dialog = Create(frame);
        dialog.Apply = _ => Task.FromResult(new SettingsApplyResult(true, true, []));

        await dialog.ApplyAsync();

        dialog.LanguageChanged.Should().BeTrue();
    });

    [Fact]
    public Task Escape_ClosesTheDialog_WithoutSavingOrApplyingAnything() => Gui.Run(async () => {
        var host = _fixture.CreateHost();
        var window = host.Create();
        window.TorrentList.StopUpdating();
        var before = _fixture.Settings.ReadBack();
        int? closedWith = null;
        window.ShowModalDialog = dialog => {
            if (dialog is not SettingsDialog settings) {
                return dialog.ShowModal();
            }

            settings.Connection.Port.Value = "6881";
            settings.General.StartWithWindows.IsChecked = true;
            settings.Vpn.UseProtection.IsChecked = true;

            // Escape, once the dialog's own loop runs, to the field that has the focus.
            Application.Post(async () => {
                await Gui.WaitUntil(() => settings.IsModal);
                WindowMessages.PostKeyDown(Window.FindFocus()?.NativeHandle ?? settings.NativeHandle, WindowMessages.Escape);
            });
            Gui.EndModalLater(settings, StandardId.Close);
            closedWith = settings.ShowModal();
            return closedWith.Value;
        };

        try {
            window.ShowSettings();

            closedWith.Should().Be(StandardId.Cancel);
            _fixture.Settings.ReadBack().Should().BeEquivalentTo(before);
            _fixture.Service.OptionsApplied.Should().BeEmpty();
            _fixture.KillSwitch.Configured.Should().BeEmpty();
            _fixture.Autostart.Requests.Should().BeEmpty();
        } finally {
            window.Dispose();
        }

        await Gui.WaitUntil(() => window.IsDisposed);
    });
}
