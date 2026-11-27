namespace Oire.Ondine.Engine.Binding;

/// <summary>Which addresses the engine's sockets may use.</summary>
internal enum BindMode {
    /// <summary>The kill switch is off: sockets use any address, as the system routes them.</summary>
    Any,

    /// <summary>Every socket is bound to the VPN adapter's addresses.</summary>
    Bound,

    /// <summary>The kill switch is on and the VPN is not usable: no socket may be opened at all.</summary>
    Blocked,
}
