namespace Oire.Ondine.Services;

/// <summary>
/// The background events Ondine tells the user about with a notification and a sound of its own, each in
/// <c>sounds\&lt;event&gt;.wav</c> next to ondine.exe. The user's own actions are announced in the window instead.
/// </summary>
internal enum SoundEvent {
    /// <summary>A download finished.</summary>
    Finished,

    /// <summary>The kill switch lost the VPN and stopped the torrents.</summary>
    VpnLost,

    /// <summary>The kill switch found the VPN again.</summary>
    VpnBack,

    /// <summary>A torrent stopped with an error.</summary>
    Error,

    /// <summary>Torrents paused for a metered network, or resumed once it isn't metered.</summary>
    Metered,
}
