namespace Oire.Ondine.Engine.Binding;

/// <summary>
/// Thrown when a socket would have to be opened but <see cref="BindAddress"/> has no address for it:
/// the kill switch is blocking, or the VPN adapter has no address of that family. Nothing is opened
/// when this is thrown.
/// </summary>
internal sealed class BindingUnavailableException: Exception {
    public BindingUnavailableException() : this("No address is available to bind to.") {
    }

    public BindingUnavailableException(string message) : base(message) {
    }

    public BindingUnavailableException(string message, Exception innerException) : base(message, innerException) {
    }
}
