// Adapted from MonoTorrent's UdpTrackerConnection.cs at tag release-v3.9.0-alpha-0000
// (https://github.com/alanmcgovern/monotorrent, src/MonoTorrent.Trackers/MonoTorrent.Connections.Tracker/).
// Ondine's changes: every request's UdpClient is bound to the address BindAddress gives at that moment,
// the host name is resolved asynchronously, the caller's cancellation token is honored, and a missing
// binding is reported as a failed announce or scrape without opening a socket.
//
// Authors:
//   Alan McGovern alan.mcgovern@gmail.com
//
// Copyright (C) 2007 Eric Butler
//
// Permission is hereby granted, free of charge, to any person obtaining
// a copy of this software and associated documentation files (the
// "Software"), to deal in the Software without restriction, including
// without limitation the rights to use, copy, modify, merge, publish,
// distribute, sublicense, and/or sell copies of the Software, and to
// permit persons to whom the Software is furnished to do so, subject to
// the following conditions:
//
// The above copyright notice and this permission notice shall be
// included in all copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
// EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
// MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
// NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE
// LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION
// OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION
// WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using MonoTorrent;
using MonoTorrent.Connections.Tracker;
using MonoTorrent.Messages.UdpTracker;
using MonoTorrent.Trackers;
using ReusableTasks;
using static Oire.Ondine.Engine.EngineText;

namespace Oire.Ondine.Engine.Binding;

/// <summary>
/// A UDP tracker connection whose every request is sent from the address <see cref="BindAddress"/>
/// gives at that moment. MonoTorrent's own <c>UdpTrackerConnection</c> creates an unbound
/// <see cref="UdpClient"/>, so Ondine registers this copy for the <c>udp</c> scheme instead.
/// </summary>
[DebuggerDisplay("{" + nameof(Uri) + "}")]
internal sealed class BoundUdpTrackerConnection: ITrackerConnection {
    private const int MaxRetries = 3;
    private static readonly TimeSpan ConnectionIdLifetime = TimeSpan.FromMinutes(1);

    private readonly BindAddress _bindAddress;
    private readonly Stopwatch _lastConnected = new();
    private Task<long>? _connectionIdTask;

    public BoundUdpTrackerConnection(Uri announceUri, AddressFamily addressFamily, BindAddress bindAddress) {
        Uri = announceUri ?? throw new ArgumentNullException(nameof(announceUri));
        AddressFamily = addressFamily;
        _bindAddress = bindAddress ?? throw new ArgumentNullException(nameof(bindAddress));
    }

    public bool CanScrape => true;

    public AddressFamily AddressFamily { get; }

    public Uri Uri { get; }

    /// <summary>How long to wait before sending a request again; it is sent at most three times.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(15);

    public async ReusableTask<AnnounceResponse> AnnounceAsync(AnnounceRequest requestParameters, CancellationToken token) {
        ArgumentNullException.ThrowIfNull(requestParameters);

        try {
            var connectionId = await GetConnectionIdAsync(token).ConfigureAwait(false);

            // IPv6 overrides are unsupported by the UDP tracker protocol: the IP address field stays
            // 32 bits wide, so it is always 0.
            var port = requestParameters.GetReportedAddress(
                AddressFamily == AddressFamily.InterNetwork ? "ipv4" : "ipv6").port;
            AnnounceResponse? announceResponse = null;

            foreach (var infoHash in new[] { requestParameters.InfoHashes.V1, requestParameters.InfoHashes.V2 }) {
                if (infoHash is null) {
                    continue;
                }

                var message = new AnnounceMessage(
                    DateTime.Now.GetHashCode(), connectionId, requestParameters, infoHash, port);
                var (response, errorString) = await SendAndReceiveAsync(message, token).ConfigureAwait(false);

                if (errorString is not null) {
                    _connectionIdTask = null;
                    return new AnnounceResponse(TrackerState.InvalidResponse, failureMessage: errorString);
                }

                if (response is not AnnounceResponseMessage announce) {
                    throw new NotSupportedException(
                        $"There was no error and no {nameof(AnnounceResponseMessage)} was received");
                }

                if (announceResponse is null) {
                    var peers = new Dictionary<InfoHash, IList<PeerInfo>> { { infoHash, announce.Peers } };
                    announceResponse = new AnnounceResponse(
                        TrackerState.Ok, peers, minUpdateInterval: announce.Interval);
                } else {
                    announceResponse.Peers[infoHash] = announce.Peers;
                }
            }

            return announceResponse
                ?? throw new InvalidOperationException("There should have been at least one infohash to announce with");
        } catch (BindingUnavailableException ex) {
            _connectionIdTask = null;
            return new AnnounceResponse(TrackerState.Offline, failureMessage: ex.Message);
        } catch (OperationCanceledException) {
            _connectionIdTask = null;
            return new AnnounceResponse(
                TrackerState.Offline, failureMessage: _("The announce couldn't be completed"));
        } catch (Exception) {
            _connectionIdTask = null;
            return new AnnounceResponse(
                TrackerState.InvalidResponse, failureMessage: _("The announce couldn't be completed"));
        }
    }

    public async ReusableTask<ScrapeResponse> ScrapeAsync(ScrapeRequest requestParameters, CancellationToken token) {
        ArgumentNullException.ThrowIfNull(requestParameters);

        try {
            var connectionId = await GetConnectionIdAsync(token).ConfigureAwait(false);
            var infoHashes = new List<InfoHash>(2);

            if (requestParameters.InfoHashes.V1 is not null) {
                infoHashes.Add(requestParameters.InfoHashes.V1);
            }

            if (requestParameters.InfoHashes.V2 is not null) {
                infoHashes.Add(requestParameters.InfoHashes.V2);
            }

            var message = new ScrapeMessage(DateTime.Now.GetHashCode(), connectionId, infoHashes);
            var (rawResponse, errorString) = await SendAndReceiveAsync(message, token).ConfigureAwait(false);

            if (errorString is not null) {
                _connectionIdTask = null;
                return new ScrapeResponse(TrackerState.InvalidResponse, failureMessage: errorString);
            }

            if (rawResponse is not ScrapeResponseMessage response) {
                throw new InvalidOperationException(
                    $"There was no error and no {nameof(ScrapeResponseMessage)} was received");
            }

            var scrapeInfo = new Dictionary<InfoHash, ScrapeInfo>();

            for (var i = 0; i < response.Scrapes.Count; i++) {
                var info = new ScrapeInfo(
                    complete: response.Scrapes[i].Seeds,
                    downloaded: response.Scrapes[i].Complete,
                    incomplete: response.Scrapes[i].Leeches);
                scrapeInfo.Add(infoHashes[i], info);
            }

            return new ScrapeResponse(TrackerState.Ok, scrapeInfo);
        } catch (BindingUnavailableException ex) {
            _connectionIdTask = null;
            return new ScrapeResponse(TrackerState.Offline, failureMessage: ex.Message);
        } catch (OperationCanceledException) {
            _connectionIdTask = null;
            return new ScrapeResponse(
                TrackerState.Offline, failureMessage: _("The scrape couldn't be completed"));
        } catch (Exception) {
            _connectionIdTask = null;
            return new ScrapeResponse(
                TrackerState.InvalidResponse, failureMessage: _("The scrape couldn't be completed"));
        }
    }

    /// <summary>
    /// A UDP client bound to the current address of this connection's family, created before any name
    /// lookup or datagram.
    /// </summary>
    /// <exception cref="BindingUnavailableException">There is no address to bind to.</exception>
    internal UdpClient CreateClient() => new(new IPEndPoint(_bindAddress.For(AddressFamily), 0));

    private Task<long> GetConnectionIdAsync(CancellationToken token) {
        if (_connectionIdTask is null || _lastConnected.Elapsed > ConnectionIdLifetime) {
            _connectionIdTask = ConnectAsync(token);
        }

        return _connectionIdTask;
    }

    private async Task<long> ConnectAsync(CancellationToken token) {
        var message = new ConnectMessage();
        // Restarted before sending so two connect requests don't go out at once. It's an optimization:
        // concurrent requests are fine.
        _lastConnected.Restart();

        var (rawResponse, errorString) = await SendAndReceiveAsync(message, token).ConfigureAwait(false);

        if (errorString is not null) {
            _connectionIdTask = null;
            throw new TrackerException(errorString);
        }

        if (rawResponse is not ConnectResponseMessage response) {
            throw new InvalidOperationException(
                $"There was no error and no {nameof(ConnectResponseMessage)} was received");
        }

        // Restarted after the response too, to make the most of the time the connection id is valid.
        _lastConnected.Restart();
        return response.ConnectionId;
    }

    private async Task<(UdpTrackerMessage?, string?)> SendAndReceiveAsync(
        UdpTrackerMessage message, CancellationToken token) {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(RetryDelay * MaxRetries);

        try {
            using var udpClient = CreateClient();
            var remote = await ResolveAsync(timeout.Token).ConfigureAwait(false);
            udpClient.Connect(remote);

            using (timeout.Token.Register(udpClient.Dispose)) {
                SendAsync(udpClient, message, timeout.Token);
                return await ReceiveAsync(udpClient, message.TransactionId, timeout.Token).ConfigureAwait(false);
            }
        } catch (BindingUnavailableException) {
            throw;
        } catch {
            timeout.Token.ThrowIfCancellationRequested();
            throw;
        }
    }

    private async Task<IPEndPoint> ResolveAsync(CancellationToken token) {
        if (IPAddress.TryParse(Uri.Host, out var literal)) {
            return new IPEndPoint(literal, Uri.Port);
        }

        var addresses = await Dns.GetHostAddressesAsync(Uri.DnsSafeHost, AddressFamily, token).ConfigureAwait(false);
        return addresses.Length > 0
            ? new IPEndPoint(addresses[0], Uri.Port)
            : throw new SocketException((int)SocketError.HostNotFound);
    }

    private static async Task<(UdpTrackerMessage?, string?)> ReceiveAsync(
        UdpClient client, int transactionId, CancellationToken token) {
        while (!token.IsCancellationRequested) {
            UdpReceiveResult received;

            try {
                received = await client.ReceiveAsync(token).ConfigureAwait(false);
            } catch (SocketException) {
                token.ThrowIfCancellationRequested();
                // No response at all: assume the tracker is offline.
                throw new OperationCanceledException();
            } catch (ObjectDisposedException) {
                token.ThrowIfCancellationRequested();
                throw;
            }

            var response = UdpTrackerMessage.DecodeMessage(
                received.Buffer.AsSpan(0, received.Buffer.Length),
                MessageType.Response,
                received.RemoteEndPoint.AddressFamily);

            if (transactionId == response.TransactionId) {
                return response is ErrorMessage error
                    ? (null, error.Error ?? _("The tracker returned an error"))
                    : (response, null);
            }
        }

        token.ThrowIfCancellationRequested();
        throw new OperationCanceledException("The tracker did not respond.");
    }

    private async void SendAsync(UdpClient client, UdpTrackerMessage message, CancellationToken token) {
        var buffer = message.Encode();

        try {
            do {
                client.Send(buffer.Span);
                await Task.Delay(RetryDelay, token).ConfigureAwait(false);
            } while (!token.IsCancellationRequested);
        } catch {
            // The client was disposed of or the request was canceled: nothing more to send.
        }
    }
}
