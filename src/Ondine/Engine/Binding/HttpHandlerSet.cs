namespace Oire.Ondine.Engine.Binding;

/// <summary>
/// One generation of <see cref="HttpHandlerHolder"/>'s handlers: one for any address family and one
/// for each family, replaced and disposed of together.
/// </summary>
internal sealed record HttpHandlerSet(SocketsHttpHandler Any, SocketsHttpHandler IPv4, SocketsHttpHandler IPv6)
    : IDisposable {
    public void Dispose() {
        Any.Dispose();
        IPv4.Dispose();
        IPv6.Dispose();
    }
}
