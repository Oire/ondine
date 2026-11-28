using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;

namespace Oire.Ondine.Tests.Engine.Binding;

/// <summary>
/// Three small servers that record the source address of everything that reaches them: a TCP listener,
/// a TCP listener that answers a minimal HTTP response, and a UDP socket. None needs admin rights,
/// which <see cref="HttpListener"/> would.
/// </summary>
internal sealed class LoopbackServers: IAsyncDisposable {
    private static readonly byte[] HttpResponse =
        Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");

    private readonly TcpListener _tcp;
    private readonly TcpListener _http;
    private readonly UdpClient _udp;
    private readonly CancellationTokenSource _stop = new();
    private readonly Channel<IPEndPoint> _tcpSources = Channel.CreateUnbounded<IPEndPoint>();
    private readonly Channel<IPEndPoint> _httpSources = Channel.CreateUnbounded<IPEndPoint>();
    private readonly Channel<IPEndPoint> _udpSources = Channel.CreateUnbounded<IPEndPoint>();
    private readonly List<Task> _loops = [];

    private LoopbackServers(IPAddress address) {
        _tcp = new TcpListener(address, 0);
        _http = new TcpListener(address, 0);
        _udp = new UdpClient(new IPEndPoint(address, 0));
        _tcp.Start();
        _http.Start();
        TcpPort = ((IPEndPoint)_tcp.LocalEndpoint).Port;
        HttpPort = ((IPEndPoint)_http.LocalEndpoint).Port;
        UdpPort = ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;
        _loops.Add(AcceptAsync(_tcp, _tcpSources.Writer, answerHttp: false));
        _loops.Add(AcceptAsync(_http, _httpSources.Writer, answerHttp: true));
        _loops.Add(ReceiveAsync());
    }

    public int TcpPort { get; }

    public int HttpPort { get; }

    public int UdpPort { get; }

    /// <summary>Starts the three servers on <paramref name="address"/>, each on a port of its own.</summary>
    public static LoopbackServers Start(IPAddress address) => new(address);

    /// <summary>The source address of the next TCP connection.</summary>
    public ValueTask<IPEndPoint> NextTcpSourceAsync(CancellationToken token) => _tcpSources.Reader.ReadAsync(token);

    /// <summary>The source address of the next HTTP connection.</summary>
    public ValueTask<IPEndPoint> NextHttpSourceAsync(CancellationToken token) => _httpSources.Reader.ReadAsync(token);

    /// <summary>The source address of the next UDP datagram.</summary>
    public ValueTask<IPEndPoint> NextUdpSourceAsync(CancellationToken token) => _udpSources.Reader.ReadAsync(token);

    /// <summary>Whether anything at all has reached any of the servers.</summary>
    public bool AnythingArrived =>
        _tcpSources.Reader.Count > 0 || _httpSources.Reader.Count > 0 || _udpSources.Reader.Count > 0;

    /// <summary>Whether a datagram arrives within <paramref name="wait"/>.</summary>
    public async Task<bool> UdpArrivesWithinAsync(TimeSpan wait) {
        using var timeout = new CancellationTokenSource(wait);

        try {
            await _udpSources.Reader.WaitToReadAsync(timeout.Token);
            return true;
        } catch (OperationCanceledException) {
            return false;
        }
    }

    public async ValueTask DisposeAsync() {
        await _stop.CancelAsync();
        _tcp.Stop();
        _http.Stop();
        _udp.Dispose();

        try {
            await Task.WhenAll(_loops);
        } catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException) {
            // The servers stop by having their sockets closed under them.
        }

        _stop.Dispose();
    }

    private async Task AcceptAsync(TcpListener listener, ChannelWriter<IPEndPoint> sources, bool answerHttp) {
        while (!_stop.IsCancellationRequested) {
            using var client = await listener.AcceptTcpClientAsync(_stop.Token);
            sources.TryWrite((IPEndPoint)client.Client.RemoteEndPoint!);

            if (answerHttp) {
                await AnswerHttpAsync(client.GetStream());
            }
        }
    }

    private async Task AnswerHttpAsync(NetworkStream stream) {
        var buffer = new byte[4096];
        var request = new StringBuilder();

        try {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));

            while (!request.ToString().Contains("\r\n\r\n", StringComparison.Ordinal)) {
                var read = await stream.ReadAsync(buffer, timeout.Token);

                if (read == 0) {
                    return;
                }

                request.Append(Encoding.ASCII.GetString(buffer, 0, read));
            }

            await stream.WriteAsync(HttpResponse, timeout.Token);
        } catch (Exception ex) when (ex is IOException or OperationCanceledException) {
            // The client went away or never finished its request; its source is already recorded.
        }
    }

    private async Task ReceiveAsync() {
        while (!_stop.IsCancellationRequested) {
            var received = await _udp.ReceiveAsync(_stop.Token);
            _udpSources.Writer.TryWrite(received.RemoteEndPoint);
        }
    }
}
