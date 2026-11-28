namespace Oire.Ondine.Services;

/// <summary>
/// Whether Windows reports the connection as metered, for the interface: the status bar and the notifications.
/// <c>Ui/</c> tests use a fake of it.
/// </summary>
/// <remarks>
/// <see cref="Changed"/> is raised on a thread-pool thread, so every interface handler goes through
/// <c>Application.Post</c>.
/// </remarks>
internal interface IMeteredState {
    /// <summary>Raised after <see cref="IsMetered"/> changed.</summary>
    event EventHandler? Changed;

    /// <summary>Whether the connection is metered now, whether or not torrents pause for it.</summary>
    bool IsMetered { get; }
}
