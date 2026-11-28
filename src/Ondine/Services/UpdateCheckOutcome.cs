namespace Oire.Ondine.Services;

/// <summary>How a check for updates ended.</summary>
internal enum UpdateCheckOutcome {
    /// <summary>The appcast offers a newer version.</summary>
    Available,

    /// <summary>The check worked, and this is the latest version of Ondine.</summary>
    UpToDate,

    /// <summary>
    /// The check didn't work: no network, the server couldn't be reached, VPN protection is blocking, or the appcast
    /// wasn't signed with Ondine's key. The log has the details.
    /// </summary>
    Failed,
}
