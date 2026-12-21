using AwesomeAssertions;
using Oire.Ondine.Engine;
using Oire.Ondine.KillSwitch;
using Oire.Ondine.Services.Configuration;
using Oire.Ondine.Ui;
using Oire.Ondine.Tests.Ui;
using Oire.Ondine.Ui.SettingsPages;
using Oire.Ondine.Utils;
using WxKit;

namespace Oire.Ondine.Tests.Ui.SettingsPages;

/// <summary>
/// <see cref="SettingsApplier"/> over fakes: each page's change saved, then handed to the part that owns it, and
/// only what changed; Cancel in the dialog reaches none of them.
/// </summary>
public sealed class SettingsApplierTests: IDisposable {
    private readonly MainWindowFixture _fixture = new();
    private readonly FakeHotkeyRegistrar _registrar = new();

    public void Dispose() => _fixture.Dispose();

    private AppSettings Current => _fixture.Settings.Service.Current;

    /// <summary>
    /// Runs <paramref name="body"/> on the GUI thread with an applier over the fakes, a host of fake-backed windows
    /// (none made), the hotkey over <see cref="_registrar"/>, and, with <paramref name="tray"/>, a tray icon, which
    /// is taken out of the tray afterwards.
    /// </summary>
    private Task WithApplier(Func<SettingsApplier, Task> body, bool tray = false) => Gui.Run(async () => {
        var host = _fixture.CreateHost();
        var applier = _fixture.Applier!;
        using var hotkeys = new HotkeyHandler(_registrar, host, static () => false);
        applier.Hotkeys = hotkeys;
        var icon = tray
            ? new TrayIcon(host, _fixture.Service, _fixture.KillSwitch,
                () => _fixture.Settings.Service.Current.General.CloseToTray, new Services.FakeTrayShell())
            : null;
        applier.Tray = icon;
        try {
            await body(applier);
        } finally {
            icon?.Dispose();
        }
    });

    private void NothingWasHandedOver() {
        _fixture.Service.OptionsApplied.Should().BeEmpty();
        _fixture.Service.GoalsSet.Should().BeEmpty();
        _fixture.Service.LimitsSet.Should().BeEmpty();
        _fixture.Metered.Configured.Should().BeEmpty();
        _fixture.KillSwitch.Configured.Should().BeEmpty();
        _fixture.Autostart.Requests.Should().BeEmpty();
        _registrar.Requests.Should().BeEmpty();
    }

    [Fact]
    public Task TheSameSettings_ChangeNothing() => WithApplier(async applier => {
        var result = await applier.ApplyAsync(Current);

        result.Should().BeEquivalentTo(new SettingsApplyResult(true, false, []));
        NothingWasHandedOver();
    });

    [Fact]
    public Task TheChanges_AreSaved_AndTheViewStaysAsItIs() => WithApplier(async applier => {
        var edited = Current with {
            General = Current.General with { DownloadFolder = @"D:\Torrents", AskBeforeAdding = true },
            Notifications = Current.Notifications with { Sounds = false, VpnLost = false },
            View = new ViewSettings { Filter = ListFilter.Paused },
        };
        _fixture.Settings.Service.Update(Current with { View = Current.View with { Filter = ListFilter.Seeding } });

        var result = await applier.ApplyAsync(edited);

        result.Saved.Should().BeTrue();
        var saved = _fixture.Settings.ReadBack();
        saved.General.DownloadFolder.Should().Be(@"D:\Torrents");
        saved.General.AskBeforeAdding.Should().BeTrue();
        saved.Notifications.Sounds.Should().BeFalse("the notifier reads them for each event, the sounds included");
        saved.Notifications.VpnLost.Should().BeFalse();
        saved.View.Filter.Should().Be(ListFilter.Seeding, "the view isn't one of the pages");
        NothingWasHandedOver();
    });

    [Fact]
    public Task StartingWithWindows_GoesToAutostart() => WithApplier(async applier => {
        await applier.ApplyAsync(Current with { General = Current.General with { StartWithWindows = true } });

        _fixture.Autostart.Requests.Should().Equal(true);
        _fixture.Autostart.IsEnabled.Should().BeTrue();
    });

    [Fact]
    public Task AutostartRefused_IsAProblem() => WithApplier(async applier => {
        _fixture.Autostart.Refuses = true;

        var result = await applier.ApplyAsync(Current with { General = Current.General with { StartWithWindows = true } });

        result.Problems.Should().Equal("Windows didn't let Ondine start when you sign in.");
        _fixture.Settings.ReadBack().General.StartWithWindows.Should().BeTrue("the setting is saved all the same");
    });

    [Fact]
    public Task CloseToTray_ReachesTheTrayIconThroughTheSettings() => WithApplier(async applier => {
        await applier.ApplyAsync(Current with { General = Current.General with { CloseToTray = true } });

        applier.Tray!.CloseToTray.Should().BeTrue();

        await applier.ApplyAsync(Current with { General = Current.General with { CloseToTray = false } });

        applier.Tray.CloseToTray.Should().BeFalse();
    }, tray: true);

    [Fact]
    public Task TheHotkey_IsRegistered() => WithApplier(async applier => {
        var result = await applier.ApplyAsync(Current with { General = Current.General with { ShowHideHotkey = "Ctrl+Alt+F9" } });

        _registrar.Requests.Should().Equal(Hotkey.Parse("Ctrl+Alt+F9"));
        result.Problems.Should().BeEmpty();

        await applier.ApplyAsync(Current with { General = Current.General with { ShowHideHotkey = "" } });

        _registrar.Requests.Should().Equal(Hotkey.Parse("Ctrl+Alt+F9"), null);
    });

    [Fact]
    public Task AHotkeyAnotherProgramHas_IsAProblem() => WithApplier(async applier => {
        _registrar.Taken.Add(Hotkey.Parse("Ctrl+Alt+F9")!);

        var result = await applier.ApplyAsync(Current with { General = Current.General with { ShowHideHotkey = "Ctrl+Alt+F9" } });

        result.Problems.Should().Equal("Ctrl+Alt+F9 is taken by another program.");
    });

    [Fact]
    public Task AHotkeyTheOtherProgramLetGo_IsRegisteredOnTheNextApply_ThoughNothingChanged() => WithApplier(async applier => {
        var key = Hotkey.Parse("Ctrl+Alt+F9")!;
        _registrar.Taken.Add(key);
        var edited = Current with { General = Current.General with { ShowHideHotkey = "Ctrl+Alt+F9" } };
        await applier.ApplyAsync(edited);

        var stillTaken = await applier.ApplyAsync(edited);

        stillTaken.Problems.Should().Equal("Ctrl+Alt+F9 is taken by another program.");

        _registrar.Taken.Remove(key);
        var result = await applier.ApplyAsync(edited);

        result.Problems.Should().BeEmpty();
        _registrar.Requests.Should().Equal(key, key, key);
        _registrar.Current.Should().Be(key);

        await applier.ApplyAsync(edited);

        _registrar.Requests.Should().HaveCount(3, "once it's registered, the same settings change nothing");
    });

    [Fact]
    public Task AHotkeyTakenAtStartup_IsTriedAgainOnApply() => WithApplier(async applier => {
        var key = Hotkey.Parse(Current.General.ShowHideHotkey)!;
        _registrar.Taken.Add(key);
        applier.Hotkeys!.Apply(Current.General.ShowHideHotkey, announce: false).Should().BeFalse();
        _registrar.Taken.Remove(key);

        var result = await applier.ApplyAsync(Current);

        result.Problems.Should().BeEmpty();
        _registrar.Current.Should().Be(key);
    });

    [Fact]
    public Task WhatFailedToApply_IsTriedAgainOnTheNextApply_ThoughNothingChanged() => WithApplier(async applier => {
        _fixture.Autostart.Refuses = true;
        _fixture.Service.ApplyOptionsFailure = new InvalidOperationException("The port is in use.");
        _fixture.Service.RunLimitsFailure = new InvalidOperationException("Not now.");
        _fixture.Metered.ConfigureFailure = new InvalidOperationException("Not now.");
        _fixture.KillSwitch.ConfigureFailure = new InvalidOperationException("Not now.");
        var edited = Current with {
            General = Current.General with { StartWithWindows = true },
            Connection = Current.Connection with { Port = 6881, MaxActiveSeeds = 1, PauseOnMetered = false },
            Vpn = Current.Vpn with { AutoResume = true },
        };
        var failed = await applier.ApplyAsync(edited);
        failed.Problems.Should().HaveCount(5);

        var stillFailing = await applier.ApplyAsync(edited);

        stillFailing.Problems.Should().BeEquivalentTo(failed.Problems);

        _fixture.Autostart.Refuses = false;
        _fixture.Service.ApplyOptionsFailure = null;
        _fixture.Service.RunLimitsFailure = null;
        _fixture.Metered.ConfigureFailure = null;
        _fixture.KillSwitch.ConfigureFailure = null;
        var result = await applier.ApplyAsync(edited);

        result.Problems.Should().BeEmpty();
        _fixture.Autostart.Requests.Should().Equal(true, true, true);
        _fixture.Autostart.IsEnabled.Should().BeTrue();
        _fixture.Service.OptionsApplied.Should().HaveCount(3).And.AllSatisfy(options => options.Port.Should().Be(6881));
        _fixture.Service.LimitsSet.Should().HaveCount(3);
        _fixture.Metered.Configured.Should().Equal(false, false, false);
        _fixture.KillSwitch.Configured.Should().HaveCount(3);

        await applier.ApplyAsync(edited);

        _fixture.Autostart.Requests.Should().HaveCount(3, "once applied, the same settings change nothing");
        _fixture.Service.OptionsApplied.Should().HaveCount(3);
        _fixture.Service.LimitsSet.Should().HaveCount(3);
        _fixture.Metered.Configured.Should().HaveCount(3);
        _fixture.KillSwitch.Configured.Should().HaveCount(3);
    });

    [Fact]
    public Task ReservingDiskSpace_GoesOnlyThroughApplyOptions() => WithApplier(async applier => {
        await applier.ApplyAsync(Current with { General = Current.General with { ReserveDiskSpace = false } });

        _fixture.Service.OptionsApplied.Should().ContainSingle().Which.ReserveDiskSpace.Should().BeFalse();
        _fixture.Service.GoalsSet.Should().BeEmpty();
        _fixture.Service.LimitsSet.Should().BeEmpty();
    });

    [Fact]
    public Task ANewLanguage_IsReported_AndNotAppliedYet() => WithApplier(async applier => {
        var result = await applier.ApplyAsync(Current with { General = Current.General with { Language = "he" } });

        result.LanguageChanged.Should().BeTrue();
        Application.LayoutDirection.Should().NotBe(LayoutDirection.RightToLeft, "the dialog closes first");
        NothingWasHandedOver();
    });

    [Fact]
    public Task TheConnectionPage_GoesToTheEngineThroughApplyOptions() => WithApplier(async applier => {
        var connection = Current.Connection with {
            Port = 6881,
            MaxConnections = 50,
            DownloadLimitKBps = 100,
            UploadLimitKBps = 20,
        };

        await applier.ApplyAsync(Current with { Connection = connection });

        _fixture.Service.OptionsApplied.Should().ContainSingle().Which.Should().Be(new EngineOptions {
            Port = 6881,
            MaximumConnections = 50,
            MaximumDownloadRate = 100 * 1024,
            MaximumUploadRate = 20 * 1024,
            ReserveDiskSpace = true,
        });
        _fixture.Service.GoalsSet.Should().BeEmpty();
        _fixture.Service.LimitsSet.Should().BeEmpty();
        _fixture.Metered.Configured.Should().BeEmpty();
    });

    [Fact]
    public Task TheSeedingGoal_TheLimits_AndPausingOnMeteredNetworks_ReachTheirOwners() => WithApplier(async applier => {
        var connection = Current.Connection with {
            MaxActiveDownloads = 2,
            MaxActiveSeeds = 4,
            PauseOnMetered = false,
            SeedingGoal = new SeedingGoalSettings { Kind = SeedingGoalKind.Ratio, Ratio = 1.5 },
        };

        await applier.ApplyAsync(Current with { Connection = connection });

        _fixture.Service.GoalsSet.Should().Equal(SeedingGoal.AtRatio(1.5));
        _fixture.Service.LimitsSet.Should().Equal(new RunLimits { MaximumActiveDownloads = 2, MaximumActiveSeeds = 4 });
        _fixture.Metered.Configured.Should().Equal(false);
        _fixture.Service.OptionsApplied.Should().BeEmpty("the engine's own options didn't change");
    });

    [Fact]
    public Task TheVpnPage_GoesToTheKillSwitch() => WithApplier(async applier => {
        var vpn = Current.Vpn with { Enabled = true, AdapterName = "WireGuard", AdapterId = "{wg}", AutoResume = true };

        await applier.ApplyAsync(Current with { Vpn = vpn });

        _fixture.KillSwitch.Configured.Should().Equal(new KillSwitchOptions {
            Enabled = true,
            AdapterName = "WireGuard",
            AdapterId = "{wg}",
            AutoResume = true,
        });
        _fixture.Service.OptionsApplied.Should().BeEmpty("the kill switch rebinds the engine itself");
    });

    [Fact]
    public Task TheFirstRunAnswer_IsKept() => WithApplier(async applier => {
        _fixture.Settings.Service.Update(Current with { Vpn = Current.Vpn with { FirstRunPromptShown = true } });

        await applier.ApplyAsync(new AppSettings());

        _fixture.Settings.ReadBack().Vpn.FirstRunPromptShown.Should().BeTrue();
    });

    [Fact]
    public Task AnEngineThatRefusesTheOptions_IsAProblem_AndTheRestIsStillApplied() => WithApplier(async applier => {
        _fixture.Service.ApplyOptionsFailure = new InvalidOperationException("The port is in use.");
        var edited = Current with {
            Connection = Current.Connection with { Port = 6881, MaxActiveSeeds = 1 },
            Vpn = Current.Vpn with { AutoResume = true },
        };

        var result = await applier.ApplyAsync(edited);

        result.Problems.Should().Equal(["The connection settings couldn't be applied."],
            "the exception's own text stays in the log");
        _fixture.Service.LimitsSet.Should().ContainSingle();
        _fixture.KillSwitch.Configured.Should().ContainSingle();
        _fixture.Settings.ReadBack().Connection.Port.Should().Be(6881);
    });

    [Fact]
    public Task LimitsThatCantBeApplied_AreAProblem_AndTheRestIsStillApplied() => WithApplier(async applier => {
        _fixture.Service.RunLimitsFailure = new InvalidOperationException("Object reference not set.");

        var result = await applier.ApplyAsync(Current with {
            Connection = Current.Connection with { MaxActiveSeeds = 1, PauseOnMetered = false },
            Vpn = Current.Vpn with { AutoResume = true },
        });

        result.Problems.Should().Equal("The limits on active torrents couldn't be applied.");
        _fixture.Metered.Configured.Should().Equal(false);
        _fixture.KillSwitch.Configured.Should().ContainSingle();
    });

    [Fact]
    public Task AMeteredWatchThatCantBeChanged_IsAProblem_AndTheRestIsStillApplied() => WithApplier(async applier => {
        _fixture.Metered.ConfigureFailure = new InvalidOperationException("Object reference not set.");

        var result = await applier.ApplyAsync(Current with {
            Connection = Current.Connection with { PauseOnMetered = false },
            Vpn = Current.Vpn with { AutoResume = true },
        });

        result.Problems.Should().Equal("Pausing on metered networks couldn't be changed.");
        _fixture.KillSwitch.Configured.Should().ContainSingle();
    });

    [Fact]
    public Task AKillSwitchThatCantBeChanged_IsAProblem() => WithApplier(async applier => {
        _fixture.KillSwitch.ConfigureFailure = new InvalidOperationException("Object reference not set.");

        var result = await applier.ApplyAsync(Current with { Vpn = Current.Vpn with { AutoResume = true } });

        result.Problems.Should().Equal("VPN protection couldn't be changed.");
        result.Saved.Should().BeTrue();
        _fixture.Settings.ReadBack().Vpn.AutoResume.Should().BeTrue("the setting is saved all the same");
    });

    [Fact]
    public Task SettingsThatCantBeSaved_AreAProblem_AndAreStillApplied() => WithApplier(async applier => {
        var folder = Path.GetDirectoryName(_fixture.Settings.Service.FilePath)!;
        SettingsApplyResult result;

        using (Services.FolderWriteDenial.Apply(folder)) {
            result = await applier.ApplyAsync(Current with {
                Connection = Current.Connection with { MaxActiveSeeds = 1 },
                Vpn = Current.Vpn with { AutoResume = true },
            });
        }

        result.Saved.Should().BeFalse();
        result.Problems.Should().Equal("The settings couldn't be saved, so they last only until Ondine closes.");
        _fixture.Service.LimitsSet.Should().ContainSingle();
        _fixture.KillSwitch.Configured.Should().ContainSingle();
        Current.Vpn.AutoResume.Should().BeTrue("they're in force though they weren't saved");
    });

    [Fact]
    public Task CancelInTheDialog_ReachesNone() => Gui.Run(async () => {
        var host = _fixture.CreateHost();
        var window = host.Create();
        window.TorrentList.StopUpdating();
        window.ShowModalDialog = dialog => {
            if (dialog is SettingsDialog settings) {
                settings.General.StartWithWindows.IsChecked = true;
                settings.General.Language.SelectedIndex = 5;
                settings.Connection.Port.Value = "6881";
                settings.Connection.MaxActiveSeeds.Value = "2";
                settings.Connection.PauseOnMetered.IsChecked = false;
                settings.Vpn.AutoResume.IsChecked = true;
                settings.Notifications.Sounds.IsChecked = false;
            }

            return StandardId.Cancel;
        };
        var before = _fixture.Settings.ReadBack();

        try {
            window.ShowSettings();

            _fixture.Settings.ReadBack().Should().BeEquivalentTo(before);
            NothingWasHandedOver();
            host.Current.Should().BeSameAs(window, "the language didn't change");
        } finally {
            window.Dispose();
        }

        await Gui.WaitUntil(() => window.IsDisposed);
    });
}
