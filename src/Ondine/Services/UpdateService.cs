using System.Diagnostics;
using NetSparkleUpdater;
using NetSparkleUpdater.Configurations;
using NetSparkleUpdater.Enums;
using NetSparkleUpdater.Events;
using NetSparkleUpdater.Interfaces;
using NetSparkleUpdater.SignatureVerifiers;
using Serilog;
using App = Oire.Ondine.Utils.Constants.App;
using ILogger = Serilog.ILogger;

namespace Oire.Ondine.Services;

/// <summary>
/// Update checks and installs through NetSparkle's core, with no interface of its own: Ondine's dialogs show what it
/// finds. The appcast at <see cref="App.AppcastUrl"/> and every installer it offers must carry an Ed25519 signature
/// made with the key whose public half is <see cref="App.UpdatePublicKey"/> (<see cref="SecurityMode.Strict"/>);
/// anything else is refused.
/// </summary>
/// <remarks>
/// <para>
/// A check never throws: a failure is logged at Warning and, when the user asked, reported through the
/// <see cref="IUpdateReporter"/>. Nothing is written to the registry: NetSparkle's own configuration would keep the
/// last check time and a skipped version there, and Ondine has neither.
/// </para>
/// <para>
/// Installing goes NetSparkle's way: a small script in the temporary folder waits for Ondine's process to end (up to
/// 90 seconds), then runs the installer. The caller closes Ondine through its normal exit path once
/// <see cref="DownloadAndInstallAsync"/> says the script has started; nothing here kills the process.
/// </para>
/// </remarks>
internal sealed class UpdateService: IUpdateService, IDisposable {
    /// <summary>How downloaded installers start; old ones are deleted before the next download.</summary>
    internal const string DownloadNamePrefix = "ondine-update-";

    private static readonly ILogger Logger = Log.ForContext<UpdateService>();

    private readonly SparkleUpdater? _sparkle;
    private readonly IUpdateReporter _reporter;
    private readonly string _downloadFolder;

    // One check at a time: NetSparkle keeps the last result in the updater itself.
    private readonly SemaphoreSlim _checking = new(1, 1);
    private bool _installing;
    private bool _disposed;

    /// <summary>The service for <see cref="App.AppcastUrl"/>, verified with <see cref="App.UpdatePublicKey"/>.</summary>
    /// <param name="reporter">Tells the user how a check they asked for ended.</param>
    /// <param name="installedVersion">This copy's version, the one the About box shows.</param>
    public UpdateService(IUpdateReporter reporter, string installedVersion)
        : this(reporter, installedVersion, App.AppcastUrl, App.UpdatePublicKey, DefaultDownloadFolder) {
    }

    /// <summary>The service for any appcast and key, read and downloaded the way the downloaders say.</summary>
    /// <param name="reporter">Tells the user how a check they asked for ended.</param>
    /// <param name="installedVersion">This copy's version.</param>
    /// <param name="appcastUrl">The appcast; its signature is read from the same address plus <c>.signature</c>.</param>
    /// <param name="publicKey">The Ed25519 public key, base64 of 32 bytes.</param>
    /// <param name="downloadFolder">Where installers are downloaded to.</param>
    /// <param name="appcastDownloader">Reads the appcast; null reads it over HTTPS.</param>
    /// <param name="updateDownloader">Downloads installers; null downloads them over HTTPS.</param>
    internal UpdateService(IUpdateReporter reporter, string installedVersion, string appcastUrl, string publicKey,
        string downloadFolder, IAppCastDataDownloader? appcastDownloader = null,
        IUpdateDownloader? updateDownloader = null) {
        _reporter = reporter ?? throw new ArgumentNullException(nameof(reporter));
        ArgumentException.ThrowIfNullOrWhiteSpace(installedVersion);
        ArgumentException.ThrowIfNullOrWhiteSpace(appcastUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(downloadFolder);
        _downloadFolder = downloadFolder;

        // NetSparkle's checker takes any string without complaint, and every check would then fail on the signature:
        // a fork that hasn't made its own key pair gets no checks, and the log says why.
        if (!IsValidPublicKey(publicKey)) {
            Logger.Warning("Update checks are off: the update public key isn't base64 of a 32-byte Ed25519 key");
            return;
        }

        var log = new SparkleLogWriter();
        _sparkle = new SparkleUpdater(appcastUrl, new Ed25519Checker(SecurityMode.Strict, publicKey.Trim())) {
            UIFactory = null,
            LogWriter = log,
            Configuration = new DefaultConfiguration(new UpdateVersionAccessor(installedVersion)),
            RelaunchAfterUpdate = false,

            // The name is Ondine's own, so the server isn't asked for one.
            CheckServerFileName = false,
            TmpDownloadFilePath = downloadFolder,
        };

        if (appcastDownloader is not null) {
            _sparkle.AppCastDataDownloader = appcastDownloader;
        }

        if (updateDownloader is not null) {
            _sparkle.UpdateDownloader = updateDownloader;
        }

        Logger.Information("Update checks read {Url}; this is version {Version}", appcastUrl, installedVersion);
    }

    /// <summary>Where installers are downloaded to: <c>%TEMP%\Oire\Ondine</c>.</summary>
    internal static string DefaultDownloadFolder =>
        Path.Combine(Path.GetTempPath(), App.ManufacturerNameShort, App.Name);

    /// <summary>
    /// Called just before the installer's script starts, with the script's process and the downloaded installer;
    /// false keeps it from starting. Tests replace it, so no installer runs.
    /// </summary>
    internal Func<Process, string, bool> InstallerStarting { get; set; } = static (_, _) => true;

    /// <summary>
    /// True when <paramref name="key"/> has the shape of an Ed25519 public key as
    /// <c>netsparkle-generate-appcast</c> writes it: base64 of exactly 32 bytes.
    /// </summary>
    internal static bool IsValidPublicKey(string? key) {
        if (String.IsNullOrWhiteSpace(key)) {
            return false;
        }

        // Room for more than 32 bytes, so a longer key is read whole and refused for its length.
        Span<byte> bytes = stackalloc byte[64];
        return Convert.TryFromBase64String(key.Trim(), bytes, out var written) && written == 32;
    }

    /// <inheritdoc/>
    public async Task<UpdateInfo?> CheckAsync(bool userAsked) {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_sparkle is null) {
            Logger.Warning("Update check skipped: update checks are off");
            Fail(userAsked);
            return null;
        }

        await _checking.WaitAsync().ConfigureAwait(true);
        try {
            Logger.Information("Checking for updates (asked by the user: {UserAsked})", userAsked);
            NetSparkleUpdater.UpdateInfo result;
            try {
                result = await _sparkle.CheckForUpdatesQuietly(ignoreSkippedVersions: true).ConfigureAwait(true);
            } catch (Exception ex) {
                // Most often the network. Never fatal.
                Logger.Warning(ex, "Update check failed");
                Fail(userAsked);
                return null;
            }

            switch (result.Status) {
                case UpdateStatus.UpdateAvailable when result.Updates is [var item, ..]:
                    var update = ToUpdateInfo(item);
                    Logger.Information("Update available: {Version}, {Size} bytes", update.Version, update.Size);
                    return update;
                case UpdateStatus.UpdateNotAvailable:
                    Logger.Information("Ondine is up to date");
                    if (userAsked) {
                        _reporter.ReportUpToDate();
                    }

                    return null;
                default:
                    // A 404, no network without an exception, or an appcast whose signature doesn't match.
                    Logger.Warning("Update check result: {Status}", result.Status);
                    Fail(userAsked);
                    return null;
            }
        } finally {
            _checking.Release();
        }
    }

    /// <inheritdoc/>
    public async Task<bool> DownloadAndInstallAsync(UpdateInfo update, IProgress<double> progress,
        CancellationToken cancellationToken) {
        ArgumentNullException.ThrowIfNull(update);
        ArgumentNullException.ThrowIfNull(progress);
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();

        if (_sparkle is null || update.Item is not { } item || String.IsNullOrWhiteSpace(item.DownloadLink)) {
            Logger.Warning("Update {Version} can't be installed: it has no download", update.Version);
            return false;
        }

        if (_installing) {
            throw new InvalidOperationException("An update is already being downloaded.");
        }

        _installing = true;
        try {
            var path = await DownloadAsync(_sparkle, item, progress, cancellationToken).ConfigureAwait(true);
            if (path is null) {
                return false;
            }

            if (cancellationToken.IsCancellationRequested) {
                TryDelete(path);
                cancellationToken.ThrowIfCancellationRequested();
            }

            return await InstallAsync(_sparkle, item, path).ConfigureAwait(true);
        } finally {
            _installing = false;
        }
    }

    public void Dispose() {
        if (_disposed) {
            return;
        }

        _disposed = true;
        _sparkle?.Dispose();
        _checking.Dispose();
    }

    /// <summary>The dialog's view of an appcast item.</summary>
    internal static UpdateInfo ToUpdateInfo(AppCastItem item) {
        ArgumentNullException.ThrowIfNull(item);
        return new UpdateInfo {
            Version = String.IsNullOrWhiteSpace(item.ShortVersion) ? item.Version ?? String.Empty : item.ShortVersion,
            ReleaseNotes = ReleaseNotesFormatter.ToPlainText(item.Description),
            Size = Math.Max(0, item.UpdateSize),
            Item = item,
        };
    }

    /// <summary>
    /// Downloads <paramref name="item"/>'s installer, which NetSparkle checks against its signature, and returns its
    /// path, or null when the download or the signature failed (a file that failed is deleted).
    /// </summary>
    private async Task<string?> DownloadAsync(SparkleUpdater sparkle, AppCastItem item, IProgress<double> progress,
        CancellationToken cancellationToken) {
        DeleteOldDownloads();
        sparkle.TmpDownloadFileNameWithExtension = $"{DownloadNamePrefix}{Guid.NewGuid():N}.exe";
        var done = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);

        // NetSparkle raises these on the downloader's threads.
        void OnProgress(object sender, AppCastItem _, ItemDownloadProgressEventArgs e) {
            var total = e.TotalBytesToReceive > 0 ? e.TotalBytesToReceive : item.UpdateSize;
            if (total > 0) {
                progress.Report(Math.Clamp((double)e.BytesReceived / total, 0, 1));
            }
        }

        void OnFinished(AppCastItem _, string path) => done.TrySetResult(path);

        void OnError(AppCastItem _, string? path, Exception exception) {
            Logger.Warning(exception, "Downloading update {Version} failed", item.Version);

            // NetSparkle leaves a file whose signature didn't match where it was downloaded.
            TryDelete(path);
            done.TrySetResult(null);
        }

        void OnCanceled(AppCastItem _, string path) => done.TrySetCanceled(cancellationToken);

        sparkle.DownloadMadeProgress += OnProgress;
        sparkle.DownloadFinished += OnFinished;
        sparkle.DownloadHadError += OnError;
        sparkle.DownloadCanceled += OnCanceled;
        try {
            using var registration = cancellationToken.Register(() => {
                sparkle.CancelFileDownload();
                done.TrySetCanceled(cancellationToken);
            });

            Logger.Information("Downloading update {Version} from {Link}", item.Version, item.DownloadLink);
            await sparkle.InitAndBeginDownload(item).ConfigureAwait(true);
            var path = await done.Task.ConfigureAwait(true);
            if (path is not null) {
                Logger.Information("Update {Version} downloaded and its signature checked", item.Version);
            }

            return path;
        } finally {
            sparkle.DownloadMadeProgress -= OnProgress;
            sparkle.DownloadFinished -= OnFinished;
            sparkle.DownloadHadError -= OnError;
            sparkle.DownloadCanceled -= OnCanceled;
        }
    }

    /// <summary>
    /// Starts the script that runs the installer at <paramref name="path"/> once Ondine has closed; NetSparkle checks
    /// the signature again first. True once it has started.
    /// </summary>
    private async Task<bool> InstallAsync(SparkleUpdater sparkle, AppCastItem item, string path) {
        var started = false;
        var failed = false;
        string? script = null;

        bool OnAboutToStart(Process process, string downloadPath) {
            script = process.StartInfo.FileName;
            var go = InstallerStarting(process, downloadPath);
            Logger.Information("Starting the installer of update {Version}: {Go}", item.Version, go);
            return go;
        }

        bool OnFailed(InstallUpdateFailureReason reason, string? installPath) {
            Logger.Warning("Installing update {Version} failed: {Reason}", item.Version, reason);
            failed = true;
            return true;
        }

        // NetSparkle's way of asking the app to close; the caller closes Ondine through its exit path instead.
        Task OnClose() {
            started = true;
            return Task.CompletedTask;
        }

        sparkle.InstallerProcessAboutToStart += OnAboutToStart;
        sparkle.InstallUpdateFailed += OnFailed;
        sparkle.CloseApplicationAsync += OnClose;
        try {
            await sparkle.InstallUpdate(item, path).ConfigureAwait(true);
        } catch (Exception ex) {
            Logger.Error(ex, "Starting the installer of update {Version} failed", item.Version);
            failed = true;
        } finally {
            sparkle.InstallerProcessAboutToStart -= OnAboutToStart;
            sparkle.InstallUpdateFailed -= OnFailed;
            sparkle.CloseApplicationAsync -= OnClose;
        }

        if (failed || !started) {
            // NetSparkle leaves the script it wrote when it doesn't start it.
            TryDelete(path);
            TryDelete(script);
            return false;
        }

        Logger.Information("The installer of update {Version} waits for Ondine to close", item.Version);
        return true;
    }

    /// <summary>Deletes the installers earlier downloads left; one still running stays.</summary>
    private void DeleteOldDownloads() {
        try {
            if (!Directory.Exists(_downloadFolder)) {
                return;
            }

            foreach (var file in Directory.EnumerateFiles(_downloadFolder, DownloadNamePrefix + "*.exe")) {
                TryDelete(file);
            }
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            Logger.Debug(ex, "Old update downloads couldn't be listed");
        }
    }

    private static void TryDelete(string? path) {
        if (String.IsNullOrEmpty(path)) {
            return;
        }

        try {
            File.Delete(path);
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            Logger.Debug(ex, "{Path} couldn't be deleted", path);
        }
    }

    private void Fail(bool userAsked) {
        if (userAsked) {
            _reporter.ReportCheckFailed();
        }
    }
}
