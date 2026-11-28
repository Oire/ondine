using System.ComponentModel;
using Oire.Ondine.Engine;
using Oire.Ondine.Engine.Binding;
using Oire.Ondine.KillSwitch;
using Oire.Ondine.Services;
using Oire.Ondine.Ui;
using Oire.Ondine.Ui.SettingsPages;
using Oire.Ondine.Utils;
using Serilog;
using Serilog.Formatting.Compact;
using WxKit;
using App = Oire.Ondine.Utils.Constants.App;
using ExitCode = Oire.Ondine.Utils.Constants.ExitCode;
using LogConstants = Oire.Ondine.Utils.Constants.Logging;
using LogLevel = Serilog.Events.LogEventLevel;

namespace Oire.Ondine;

internal static class Program {
    /// <summary>The size a log file grows to before the next one is started.</summary>
    internal const long LogFileSizeLimit = 10 * 1024 * 1024;

    /// <summary>How many files of each log are kept.</summary>
    internal const int RetainedLogFileCount = 10;

    /// <summary>How long after the start the quiet update check waits, so it doesn't slow the start down.</summary>
    internal static readonly TimeSpan UpdateCheckDelay = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The main entry point for the application.
    /// </summary>
    [STAThread]
    private static int Main(string[] args) {
        // First of all: a second copy hands its arguments to the one that runs and exits, without building an
        // engine, touching torrents.json or opening the log files the first copy writes.
        SingleInstanceService? instance;
        try {
            instance = SingleInstanceService.Claim(App.AppUserModelId, args, Environment.CurrentDirectory);
        } catch (Exception ex) {
            ConfigureLogging();
            Log.Fatal(ex, "App startup: another copy of Ondine is running but couldn't be reached");
            Log.CloseAndFlush();

            return ExitCode.Error;
        }

        if (instance is null) {
            return ExitCode.Success;
        }

        using (instance) {
            return Run(instance);
        }
    }

    /// <summary>Runs Ondine as the one running copy.</summary>
    private static int Run(SingleInstanceService instance) {
        ConfigureLogging();

        // Exceptions on a background thread or in a dropped Task do not reach the try/catch
        // below; without these two handlers they vanish and the app dies with no log entry.
        AppDomain.CurrentDomain.UnhandledException += (_, e) => {
            if (e.ExceptionObject is Exception ex) {
                Log.Fatal(ex, "Unhandled exception on a background thread");
            }

            // The process ends after this: no dead icon left in the system tray.
            if (e.IsTerminating) {
                NotifyIconService.RemoveAll();
            }
        };

        TaskScheduler.UnobservedTaskException += (_, e) => {
            Log.Error(e.Exception, "Unobserved task exception");
            e.SetObserved();
        };

        // An exception thrown by an event handler on the GUI thread (a menu command, an awaited
        // continuation) is logged and the event loop goes on, rather than taking the app down.
        Application.UnhandledException += (_, e) => {
            Log.Error(e.Exception, "Unhandled exception on the GUI thread");
            e.Handled = true;
        };

        // Engine/ doesn't reference wxKit, so its few interface strings are looked up through this.
        EngineText.UseTranslator(Gettext._);

        try {
            Log.Information(
                "App startup: version={Version} dataFolder={Folder}",
                typeof(Program).Assembly.GetName().Version, App.DataFolder
            );

            var settingsService = new SettingsService();
            var settings = settingsService.Load();

            // Before any window is made: a window takes its text and direction when it's created.
            InterfaceLanguage.Apply(settings.General.Language);

            // Keeps the Run entry pointing at this copy, as after Ondine was installed in another folder.
            var autostart = new AutostartService();
            autostart.Apply(settings.General.StartWithWindows);
            if (instance.InitialRequests.Count > 0) {
                Log.Information("App startup: started with {Count} torrent(s) to add", instance.InitialRequests.Count);
            }

            var storage = new TorrentStorageService(App.DataFolder);

            // With the kill switch on, the engine is built blocked: nothing listens or sends until the
            // kill switch finds the adapter.
            using var builder = new EngineBuilder(BindAddress.CreateFor(settings.Vpn.Enabled), storage.CacheDirectory);
            var torrents = new TorrentService(
                builder,
                SettingsMapper.ToEngineOptions(settings),
                new DriveFreeSpaceSource(),
                storage
            );
            torrents.SetSeedingGoal(SettingsMapper.ToSeedingGoal(settings.Connection));
            using var costs = new WindowsConnectionCostSource();
            var metered = new MeteredNetworkService(
                costs,
                torrents,
                SettingsMapper.ToPauseOnMetered(settings.Connection)
            );
            using var network = new WindowsNetworkSource();
            var killSwitch = new KillSwitchService(network, torrents, SettingsMapper.ToKillSwitchOptions(settings.Vpn));

            // Nothing starts until the kill switch's first check says the engine may run.
            var restore = RestoreTorrentsAsync(torrents, SettingsMapper.ToRunLimits(settings.Connection));
            var startup = StartTorrentsAsync(restore, metered, killSwitch);
            // One for every main window, so a rebuilt one doesn't add what Ondine was started with again.
            var adds = new AddFlow(torrents, instance.InitialInput);

            // The applier rebuilds the window for a language change, and every window opens Settings through it.
            SettingsApplier? applier = null;
            UpdateService? updates = null;
            var host = new MainWindowHost(() => new MainWindow(torrents, killSwitch, metered, settingsService, adds,
                applier, network.GetAdapters, updates));
            applier = new SettingsApplier(settingsService, torrents, killSwitch, metered, autostart, host);
            updates = new UpdateService(new UpdateReporter(host), AboutInfo.VersionOf(typeof(Program).Assembly));
            int exitCode;

            try {
                exitCode = Application.Run(() => {
                    var mainWindow = host.Create();
                    instance.ActivationRequested += (_, _) => host.Current?.BringToFront();

                    // Torrents opened from another program, which handed them to a copy of Ondine started for it.
                    instance.ArgumentsReceived += (_, e) => Application.Post(() => _ = host.Current?.AddAsync(e.Input));
                    _ = SortWhenRestoredAsync(restore, host);
                    StartBackground(host, torrents, killSwitch, metered, settingsService, applier);

                    // Started by the Run entry: hidden in the tray with close to tray on, else minimized before it's
                    // shown, so it doesn't flash up first.
                    if (!instance.StartMinimized) {
                        mainWindow.Show();

                        // Once the event loop runs; started minimized, it waits for a start the user sees.
                        Application.Post(() => host.Current?.OfferVpnProtection());
                    } else if (!settingsService.Current.General.CloseToTray) {
                        mainWindow.Iconize();
                        mainWindow.Show();
                    }

                    // Copies started before this point have waited; their arguments arrive now.
                    instance.Listen();
                    _ = AddInitialRequestsWhenStartedAsync(startup, host);
                    if (settingsService.Current.General.CheckForUpdatesOnStartup) {
                        _ = CheckForUpdatesLaterAsync(host);
                    }
                });
            } finally {
                // Normally gone with the main window already; not when the event loop ended with an exception.
                NotifyIconService.RemoveAll();
                updates.Dispose();

                // Saves the list with this session's totals, so ratio and seeding time survive the restart.
                ShutDownTorrentsAsync(torrents, metered, killSwitch, startup).GetAwaiter().GetResult();
            }

            Log.Information("App shutdown: exit code {ExitCode}", exitCode);

            return exitCode;
        } catch (Exception ex) {
            Log.Fatal(ex, "App startup: unable to initialize the application");

            return ExitCode.Error;
        } finally {
            Log.CloseAndFlush();
        }
    }

    /// <summary>
    /// Starts what works while the window is hidden: the tray icon, the notifications with their sounds, and the
    /// global show/hide key. All of it goes, on the GUI thread, when the main window really closes; the tray icon
    /// first of all, so no icon is left in the tray.
    /// </summary>
    private static void StartBackground(
        MainWindowHost host,
        TorrentService torrents,
        KillSwitchService killSwitch,
        MeteredNetworkService metered,
        SettingsService settings,
        SettingsApplier applier
    ) {
        var general = settings.Current.General;
        var tray = new TrayIcon(host, torrents, killSwitch, general.CloseToTray);
        applier.Tray = tray;

        // Once, with the installer's shortcut in full: wxWidgets makes a missing one, pointing at this exe.
        ToastSink.UseToasts(ToastShortcut.Resolve());
        var toasts = new ToastSink();
        var notifier = new Notifier(
            torrents,
            killSwitch,
            metered,
            () => settings.Current.Notifications,
            toasts,
            new SoundPlayer(),
            () => host.Current is { IsInFront: true } window ? window.Announcer : null
        );

        HotkeyHandler? hotkeys = null;
        try {
            hotkeys = new HotkeyHandler(new HotkeyService(), host, () => tray.CloseToTray);
            hotkeys.Apply(general.ShowHideHotkey);
        } catch (Win32Exception ex) {
            Log.Error(ex, "App startup: the show/hide key's window couldn't be made");
        }

        applier.Hotkeys = hotkeys;
        host.Exiting += (_, _) => {
            applier.Tray = null;
            applier.Hotkeys = null;
            tray.Dispose();
            hotkeys?.Dispose();
            notifier.Dispose();
            toasts.Dispose();
        };
    }

    /// <summary>
    /// Sets the active-torrent limits and adds the torrents of the last session. A failed restore is logged and
    /// Ondine starts without them.
    /// </summary>
    private static async Task RestoreTorrentsAsync(TorrentService torrents, RunLimits limits) {
        try {
            await torrents.SetRunLimitsAsync(limits).ConfigureAwait(false);
            await torrents.RestoreAsync().ConfigureAwait(false);
        } catch (Exception ex) {
            Log.Error(ex, "App startup: the torrents of the last session couldn't be restored");
        }
    }

    /// <summary>
    /// Once the torrents of the last session are back, sorts the list by the saved column: it took them in the
    /// order they came. Started on the GUI thread, so it goes on there; after the event loop, nothing runs.
    /// </summary>
    private static async Task SortWhenRestoredAsync(Task restore, MainWindowHost host) {
        await restore.ConfigureAwait(true);
        host.Current?.SortAsSaved();
    }

    /// <summary>
    /// Adds what Ondine was started with, once the window is shown and the kill switch has made its first check, so
    /// with the kill switch on and the VPN down they wait as Blocked by VPN. Started on the GUI thread, so it goes
    /// on there; after the event loop, nothing runs.
    /// </summary>
    private static async Task AddInitialRequestsWhenStartedAsync(Task startup, MainWindowHost host) {
        await startup.ConfigureAwait(true);
        if (host.Current is { } window) {
            await window.AddInitialRequestsAsync().ConfigureAwait(true);
        }
    }

    /// <summary>
    /// The quiet update check, <see cref="UpdateCheckDelay"/> after the start: it shows only an update, when the
    /// window is shown and free. Started on the GUI thread, so it goes on there; after the event loop, nothing runs.
    /// </summary>
    private static async Task CheckForUpdatesLaterAsync(MainWindowHost host) {
        await Task.Delay(UpdateCheckDelay).ConfigureAwait(true);
        if (host.Current is { } window) {
            await window.CheckForUpdatesAsync(userAsked: false).ConfigureAwait(true);
        }
    }

    /// <summary>
    /// After the restore, holds or releases the torrents for a metered network, then lets the kill switch start
    /// the engine when it may run.
    /// </summary>
    private static async Task StartTorrentsAsync(
        Task restore,
        MeteredNetworkService metered,
        KillSwitchService killSwitch
    ) {
        await restore.ConfigureAwait(false);

        // Before the first start, so nothing starts on a metered network only to pause a moment later.
        try {
            await metered.StartAsync().ConfigureAwait(false);
        } catch (Exception ex) {
            Log.Error(ex, "App startup: watching for metered networks didn't start");
        }

        try {
            await killSwitch.StartWatchingAsync().ConfigureAwait(false);
        } catch (Exception ex) {
            Log.Error(ex, "App startup: the kill switch didn't start");
        }
    }

    /// <summary>
    /// Waits for the startup to end, stops the kill switch and the metered-network watch, then stops the torrents
    /// and saves them.
    /// </summary>
    private static async Task ShutDownTorrentsAsync(
        TorrentService torrents,
        MeteredNetworkService metered,
        KillSwitchService killSwitch,
        Task startup
    ) {
        await startup.ConfigureAwait(false);

        try {
            await killSwitch.DisposeAsync().ConfigureAwait(false);
        } catch (Exception ex) {
            Log.Error(ex, "App shutdown: the kill switch didn't stop cleanly");
        }

        try {
            await metered.DisposeAsync().ConfigureAwait(false);
        } catch (Exception ex) {
            Log.Error(ex, "App shutdown: watching for metered networks didn't stop cleanly");
        }

        try {
            await torrents.DisposeAsync().ConfigureAwait(false);
        } catch (Exception ex) {
            Log.Error(ex, "App shutdown: the torrents didn't stop cleanly");
        }
    }

    /// <summary>
    /// Five sinks, three audiences: the full logs for a developer, the "-short" pair a user can
    /// paste into a bug report, and a compact-JSON telemetry file for machine analysis. A Debug
    /// build logs at Debug level; a Release build from Information up.
    /// </summary>
    private static void ConfigureLogging() {
        Log.Logger = new LoggerConfiguration()
#if DEBUG
            .MinimumLevel.Debug()
#else
            .MinimumLevel.Information()
#endif
            .WriteTo.File(
                LogConstants.GenericFile,
                fileSizeLimitBytes: LogFileSizeLimit,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: RetainedLogFileCount
            )
            .WriteTo.File(
                LogConstants.GenericFileShort,
                fileSizeLimitBytes: LogFileSizeLimit,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: RetainedLogFileCount,
                outputTemplate: LogConstants.OutputTemplateShort
            )
            .WriteTo.File(
                LogConstants.ErrorsFile,
                fileSizeLimitBytes: LogFileSizeLimit,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: RetainedLogFileCount,
                restrictedToMinimumLevel: LogLevel.Warning
            )
            .WriteTo.File(
                LogConstants.ErrorsFileShort,
                fileSizeLimitBytes: LogFileSizeLimit,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: RetainedLogFileCount,
                restrictedToMinimumLevel: LogLevel.Warning,
                outputTemplate: LogConstants.OutputTemplateShort
            )
            .WriteTo.File(
                new CompactJsonFormatter(),
                LogConstants.TelemetryFile,
                fileSizeLimitBytes: LogFileSizeLimit,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: RetainedLogFileCount,
                restrictedToMinimumLevel: LogLevel.Information
            )
            .CreateLogger();
    }
}
