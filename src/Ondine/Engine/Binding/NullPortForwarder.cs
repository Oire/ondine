using MonoTorrent.PortForwarding;

namespace Oire.Ondine.Engine.Binding;

/// <summary>
/// A port forwarder that does nothing. Ondine never opens router ports (no UPnP, no NAT-PMP), and
/// MonoTorrent creates its port forwarder whatever the settings say, so this one is always registered.
/// </summary>
internal sealed class NullPortForwarder: IPortForwarder {
    public event EventHandler MappingsChanged {
        add { }
        remove { }
    }

    public bool Active => false;

    public Mappings Mappings => Mappings.Empty;

    public Task RegisterMappingAsync(Mapping mapping) => Task.CompletedTask;

    public Task UnregisterMappingAsync(Mapping mapping, CancellationToken token) => Task.CompletedTask;

    public Task StartAsync(CancellationToken token) => Task.CompletedTask;

    public Task StopAsync(CancellationToken token) => Task.CompletedTask;

    public Task StopAsync(bool removeExistingMappings, CancellationToken token) => Task.CompletedTask;
}
