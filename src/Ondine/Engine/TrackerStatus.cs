namespace Oire.Ondine.Engine;

/// <summary>How a tracker's last announce went, in Ondine's own words for MonoTorrent's.</summary>
internal enum TrackerStatus {
    /// <summary>Nothing has been sent to it yet.</summary>
    NotContacted,

    /// <summary>A request is on its way.</summary>
    Connecting,

    /// <summary>The last request succeeded.</summary>
    Working,

    /// <summary>The tracker couldn't be reached.</summary>
    Offline,

    /// <summary>The tracker answered, but not with anything Ondine could read.</summary>
    InvalidResponse,
}
