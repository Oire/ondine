namespace Oire.Ondine.Services;

/// <summary>
/// Checks for a newer Ondine and installs it: what the interface asks of <see cref="UpdateService"/>, so its tests
/// can use a fake.
/// </summary>
internal interface IUpdateService {
    /// <summary>
    /// Reads the appcast once and says what it found: the update it offers, none, or a failure, which is logged.
    /// Never throws.
    /// </summary>
    Task<UpdateCheckResult> CheckAsync();

    /// <summary>
    /// Downloads the installer of <paramref name="update"/>, checks its Ed25519 signature, and starts it, waiting for
    /// Ondine to close. True means it started, and the caller closes Ondine through the normal exit path; false means
    /// it failed (logged), and nothing was started.
    /// </summary>
    /// <param name="update">An update <see cref="CheckAsync"/> found.</param>
    /// <param name="progress">How much of the installer has arrived, from 0 to 1.</param>
    /// <param name="cancellationToken">Stops the download; nothing is started then.</param>
    /// <exception cref="OperationCanceledException">The download was canceled.</exception>
    Task<bool> DownloadAndInstallAsync(UpdateInfo update, IProgress<double> progress,
        CancellationToken cancellationToken);
}
