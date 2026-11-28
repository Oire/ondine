namespace Oire.Ondine.KillSwitch;

/// <summary>Where the kill switch stands.</summary>
internal enum KillSwitchState {
    /// <summary>The kill switch is off: torrents use any connection.</summary>
    Off,

    /// <summary>The VPN adapter is connected and every socket is bound to its addresses.</summary>
    Protected,

    /// <summary>The kill switch is on and the VPN isn't usable: nothing listens, nothing is sent.</summary>
    Blocked,
}
