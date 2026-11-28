namespace Oire.Ondine.Services;

/// <summary>
/// Tells the user how an update check they asked for ended when there's no update to offer. A quiet check, the one
/// on startup, never reports anything; an available update is shown by the caller of
/// <see cref="IUpdateService.CheckAsync"/>.
/// </summary>
internal interface IUpdateReporter {
    /// <summary>The check worked, and this is the latest version of Ondine.</summary>
    void ReportUpToDate();

    /// <summary>
    /// The check didn't work: no network, the server couldn't be reached, or the appcast wasn't signed with Ondine's
    /// key. The log has the details.
    /// </summary>
    void ReportCheckFailed();
}
