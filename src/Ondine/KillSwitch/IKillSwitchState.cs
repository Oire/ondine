namespace Oire.Ondine.KillSwitch;

/// <summary>
/// The kill switch's state, for the interface: the status bar, the tray tooltip and the notifications. <c>Ui/</c>
/// tests use a fake of it.
/// </summary>
/// <remarks>
/// <see cref="StateChanged"/> is raised on a thread-pool thread, so every interface handler goes through
/// <c>Application.Post</c>.
/// </remarks>
internal interface IKillSwitchState {
    /// <summary>Raised after <see cref="State"/> or <see cref="Reason"/> changed.</summary>
    event EventHandler? StateChanged;

    /// <summary>Off, Protected or Blocked.</summary>
    KillSwitchState State { get; }

    /// <summary>Why it's blocked, in plain words ("WireGuard is not connected"); null unless it's blocked.</summary>
    string? Reason { get; }
}
