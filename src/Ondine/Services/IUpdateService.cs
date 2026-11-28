namespace Oire.Ondine.Services;

/// <summary>
/// Checks for a newer Ondine and installs it: what the interface asks of <see cref="UpdateService"/>, so its tests
/// can use a fake.
/// </summary>
internal interface IUpdateService {
    /// <summary>
    /// Reads the appcast once and returns the update it offers, or null when there's none or the check failed.
    /// Never throws. A failure is logged; when <paramref name="userAsked"/> is set, "up to date" and a failure are
    /// also reported to the user.
    /// </summary>
    /// <param name="userAsked">Help, then Check for updates; false for the quiet check on startup.</param>
    Task<UpdateInfo?> CheckAsync(bool userAsked);

    /// <summary>
    /// Downloads the installer of <paramref name="update"/>, checks its Ed25519 signature, and starts it, waiting for
    /// Ondine to close. True means it started, and the caller closes Ondine through the normal exit path; false means
    /// it failed (logged), and nothing was started.
    /// </summary>
    /// <param name="update">An update <see cref="CheckAsync"/> returned.</param>
    /// <param name="progress">How much of the installer has arrived, from 0 to 1.</param>
    /// <param name="cancellationToken">Stops the download; nothing is started then.</param>
    /// <exception cref="OperationCanceledException">The download was canceled.</exception>
    Task<bool> DownloadAndInstallAsync(UpdateInfo update, IProgress<double> progress,
        CancellationToken cancellationToken);
}
