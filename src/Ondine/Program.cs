using Oire.Ondine.Engine;
using Oire.Ondine.Ui;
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

    /// <summary>
    /// The main entry point for the application.
    /// </summary>
    [STAThread]
    private static int Main() {
        ConfigureLogging();

        // Exceptions on a background thread or in a dropped Task do not reach the try/catch
        // below; without these two handlers they vanish and the app dies with no log entry.
        AppDomain.CurrentDomain.UnhandledException += (_, e) => {
            if (e.ExceptionObject is Exception ex) {
                Log.Fatal(ex, "Unhandled exception on a background thread");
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

            var exitCode = Application.Run(() => {
                var mainWindow = new MainWindow();
                mainWindow.Show();
            });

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
