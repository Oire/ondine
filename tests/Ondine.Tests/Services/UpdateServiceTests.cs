using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using AwesomeAssertions;
using NetSparkleUpdater;
using Oire.Ondine.Engine.Binding;
using Oire.Ondine.Services;
using App = Oire.Ondine.Utils.Constants.App;
using UpdateInfo = Oire.Ondine.Services.UpdateInfo;

namespace Oire.Ondine.Tests.Services;

/// <summary>
/// <see cref="UpdateService"/> over a local appcast and a fake installer, signed with a key pair made for each test
/// (<see cref="LocalAppcast"/>): an update found, none, a failed check, and signatures that don't match. Run on the
/// runner's thread, each with its own timeout; the installer's script is swapped for a harmless command before it
/// starts, so no installer ever runs.
/// </summary>
public sealed class UpdateServiceTests: IDisposable {
    /// <summary>How many bytes of a body <see cref="AcceptAndSendPartOfAsync"/> sends.</summary>
    private const int PartSent = 10;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly LocalAppcast _appcast = new();
    private readonly List<string> _scripts = [];

    public void Dispose() {
        foreach (var script in _scripts) {
            try {
                File.Delete(script);
            } catch (IOException) {
                // Still open by the harmless command; the temporary folder is cleaned up some other time.
            }
        }

        _appcast.Dispose();
    }

    /// <summary>Lets the installer's script be read, then starts a command that does nothing in its place.</summary>
    private bool StartNothing(Process process, string downloadPath) {
        _scripts.Add(process.StartInfo.FileName);
        process.StartInfo.FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        process.StartInfo.Arguments = "/c exit 0";
        return true;
    }

    [Fact]
    public async Task Check_WithANewerVersion_FindsIt() {
        _appcast.Publish("1.1.0.4", "## What's new\n\n- **Faster** starts\n- See [the site](https://ondine.oire.dev)");
        using var service = _appcast.CreateService();

        var result = await service.CheckAsync().WaitAsync(Timeout, TestContext.Current.CancellationToken);

        result.Outcome.Should().Be(UpdateCheckOutcome.Available);
        var update = result.Update!;
        update.Version.Should().Be("1.1.0.4");
        update.Size.Should().Be(_appcast.Installer.Length);
        update.ReleaseNotes.Should().Be("What's new\n\n- Faster starts\n- See the site");
    }

    [Theory]
    [InlineData(LocalAppcast.InstalledVersion)]
    [InlineData("1.0.0.12")]
    public async Task Check_WithNothingNewer_IsUpToDate(string offered) {
        _appcast.Publish(offered);
        using var service = _appcast.CreateService();

        var result = await service.CheckAsync().WaitAsync(Timeout, TestContext.Current.CancellationToken);

        result.Should().Be(UpdateCheckResult.UpToDate);
    }

    [Fact]
    public async Task Check_WithABadAppcastSignature_RefusesTheAppcast() {
        _appcast.Publish("1.1.0.4", badAppcastSignature: true);
        using var service = _appcast.CreateService();

        var result = await service.CheckAsync().WaitAsync(Timeout, TestContext.Current.CancellationToken);

        result.Should().Be(UpdateCheckResult.Failed, "an appcast not signed with Ondine's key is never believed");
    }

    [Fact]
    public async Task Check_SignedWithAnotherKey_RefusesTheAppcast() {
        _appcast.Publish("1.1.0.4");
        using var other = new LocalAppcast();
        using var service = _appcast.CreateService(other.PublicKey);

        var result = await service.CheckAsync().WaitAsync(Timeout, TestContext.Current.CancellationToken);

        result.Should().Be(UpdateCheckResult.Failed);
    }

    [Fact]
    public async Task Check_WhenTheAppcastCantBeRead_Fails() {
        // Nothing published: as when the server can't be reached.
        using var service = _appcast.CreateService();

        var result = await service.CheckAsync().WaitAsync(Timeout, TestContext.Current.CancellationToken);

        result.Should().Be(UpdateCheckResult.Failed);
    }

    [Fact]
    public async Task Check_WithAPublicKeyThatIsntOne_ChecksNothing() {
        _appcast.Publish("1.1.0.4");
        using var service = _appcast.CreateService("not a key");

        var result = await service.CheckAsync().WaitAsync(Timeout, TestContext.Current.CancellationToken);

        result.Should().Be(UpdateCheckResult.Failed);
    }

    [Fact]
    public async Task DownloadAndInstall_WithAGoodSignature_DownloadsTheInstaller_AndStartsItsScript() {
        _appcast.Publish("1.1.0.4");
        using var service = _appcast.CreateService();
        string? downloaded = null;
        service.InstallerStarting = (process, path) => {
            downloaded = path;
            return StartNothing(process, path);
        };
        var update = (await service.CheckAsync().WaitAsync(Timeout, TestContext.Current.CancellationToken)).Update;
        List<double> progress = [];

        var started = await service.DownloadAndInstallAsync(update!, new SynchronousProgress(progress.Add),
            TestContext.Current.CancellationToken).WaitAsync(Timeout, TestContext.Current.CancellationToken);

        started.Should().BeTrue();
        downloaded.Should().NotBeNull();
        Path.GetDirectoryName(downloaded).Should().Be(_appcast.DownloadFolder);
        Path.GetFileName(downloaded).Should().StartWith(UpdateService.DownloadNamePrefix).And.EndWith(".exe");
        File.ReadAllBytes(downloaded!).Should().Equal(_appcast.Installer);
        progress.Should().NotBeEmpty().And.BeInAscendingOrder();
        progress[^1].Should().Be(1);

        // NetSparkle's script waits for Ondine's process to end, then runs the installer: Ondine closes itself.
        var script = File.ReadAllText(_scripts.Should().ContainSingle().Subject);
        script.Should().Contain(downloaded).And.Contain(Environment.ProcessId.ToString(
            System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task DownloadAndInstall_WithABadInstallerSignature_StartsNothing_AndDeletesTheDownload() {
        _appcast.Publish("1.1.0.4", badInstallerSignature: true);
        using var service = _appcast.CreateService();
        var asked = false;
        service.InstallerStarting = (process, path) => asked = true;
        var update = (await service.CheckAsync().WaitAsync(Timeout, TestContext.Current.CancellationToken)).Update;

        var started = await service.DownloadAndInstallAsync(update!, new SynchronousProgress(_ => { }),
            TestContext.Current.CancellationToken).WaitAsync(Timeout, TestContext.Current.CancellationToken);

        started.Should().BeFalse("an installer not signed with Ondine's key is never started");
        asked.Should().BeFalse();
        _appcast.Downloads().Should().BeEmpty("the file that failed its signature check is deleted");
    }

    [Fact]
    public async Task DownloadAndInstall_WhenCanceled_Throws_AndStartsNothing() {
        _appcast.Publish("1.1.0.4");
        using var service = _appcast.CreateService();
        var asked = false;
        service.InstallerStarting = (process, path) => asked = true;
        var update = (await service.CheckAsync().WaitAsync(Timeout, TestContext.Current.CancellationToken)).Update;
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();

        var install = () => service.DownloadAndInstallAsync(update!, new SynchronousProgress(_ => { }),
            canceled.Token).WaitAsync(Timeout, TestContext.Current.CancellationToken);

        await install.Should().ThrowAsync<OperationCanceledException>();
        asked.Should().BeFalse();
    }

    [Fact]
    public async Task DownloadAndInstall_WhenTheScriptIsntStarted_ReportsFailure_AndLeavesNothingBehind() {
        _appcast.Publish("1.1.0.4");
        using var service = _appcast.CreateService();
        string? script = null;
        service.InstallerStarting = (process, path) => {
            script = process.StartInfo.FileName;
            _scripts.Add(script);
            return false;
        };
        var update = (await service.CheckAsync().WaitAsync(Timeout, TestContext.Current.CancellationToken)).Update;

        var started = await service.DownloadAndInstallAsync(update!, new SynchronousProgress(_ => { }),
            TestContext.Current.CancellationToken).WaitAsync(Timeout, TestContext.Current.CancellationToken);

        started.Should().BeFalse();
        _appcast.Downloads().Should().BeEmpty();
        script.Should().NotBeNull();
        File.Exists(script).Should().BeFalse("the script NetSparkle wrote is deleted when it isn't started");
    }

    [Fact]
    public async Task DownloadAndInstall_DeletesTheInstallersEarlierDownloadsLeft() {
        _appcast.Publish("1.1.0.4");
        Directory.CreateDirectory(_appcast.DownloadFolder);
        var old = Path.Combine(_appcast.DownloadFolder, UpdateService.DownloadNamePrefix + "old.exe");
        var unrelated = Path.Combine(_appcast.DownloadFolder, "keep.txt");
        File.WriteAllText(old, "old");
        File.WriteAllText(unrelated, "keep");
        using var service = _appcast.CreateService();
        service.InstallerStarting = StartNothing;
        var update = (await service.CheckAsync().WaitAsync(Timeout, TestContext.Current.CancellationToken)).Update;

        await service.DownloadAndInstallAsync(update!, new SynchronousProgress(_ => { }), TestContext.Current.CancellationToken)
            .WaitAsync(Timeout, TestContext.Current.CancellationToken);

        File.Exists(old).Should().BeFalse();
        File.Exists(unrelated).Should().BeTrue();
    }

    [Fact]
    public async Task DownloadAndInstall_OfAnUpdateWithNoDownload_ReportsFailure() {
        using var service = _appcast.CreateService();

        var started = await service.DownloadAndInstallAsync(
            new UpdateInfo { Version = "1.1.0.4", ReleaseNotes = "" }, new SynchronousProgress(_ => { }),
            TestContext.Current.CancellationToken).WaitAsync(Timeout, TestContext.Current.CancellationToken);

        started.Should().BeFalse();
    }

    [Theory]
    [InlineData("z7ItqWQmjPRtQV8nUNNL+u7eegU/cM4rYUmQzh37x/Q=", true)]
    [InlineData(" z7ItqWQmjPRtQV8nUNNL+u7eegU/cM4rYUmQzh37x/Q=\n", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("not base64!", false)]
    [InlineData("AAAA", false)]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", false)]
    public void IsValidPublicKey_AcceptsBase64OfExactly32Bytes(string? key, bool valid) {
        UpdateService.IsValidPublicKey(key).Should().Be(valid);
    }

    [Fact]
    public void TheAppsPublicKey_IsAnEd25519Key() {
        UpdateService.IsValidPublicKey(App.UpdatePublicKey).Should().BeTrue(
            "otherwise every update check is off");
    }

    [Fact]
    public void ToUpdateInfo_PrefersTheShortVersion_AndTurnsTheNotesIntoPlainText() {
        var item = new AppCastItem {
            Version = "1.1.0.4",
            ShortVersion = "1.1",
            Description = "# Ondine 1.1\n\n* One\n* Two",
            UpdateSize = 1234,
        };

        var update = UpdateService.ToUpdateInfo(item);

        update.Version.Should().Be("1.1");
        update.ReleaseNotes.Should().Be("Ondine 1.1\n\n- One\n- Two");
        update.Size.Should().Be(1234);
        update.Item.Should().BeSameAs(item);
        UpdateService.ToUpdateInfo(new AppCastItem { Version = "1.1.0.4" }).Version.Should().Be("1.1.0.4");
    }

    [Fact]
    public async Task TheBoundDownloaders_ConnectFromTheBindAddress_AndNotAtAllWhileBlocked() {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var url = $"http://127.0.0.1:{port}/appcast.xml";
        var bindAddress = BindAddress.CreateFor(killSwitchEnabled: true);
        using var connections = new UpdateConnectionTracker(bindAddress);
        var appcast = new BoundAppCastDownloader(connections);

        await ReadQuietlyAsync(appcast.DownloadAndGetAppCastDataAsync(url));

        listener.Pending().Should().BeFalse("nothing connects while VPN protection blocks");

        // Bound to another loopback address than the server's, so the source address shows the binding.
        var bound = IPAddress.Parse("127.0.0.2");
        bindAddress.SetBound(bound, null);
        var reading = ReadQuietlyAsync(appcast.DownloadAndGetAppCastDataAsync(url));
        using (var timeout = new CancellationTokenSource(Timeout))
        using (var client = await listener.AcceptTcpClientAsync(timeout.Token)) {
            ((IPEndPoint)client.Client.RemoteEndPoint!).Address.Should().Be(bound);
        }

        await reading.WaitAsync(Timeout, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ADownloadUnderWay_IsCutWhenVpnProtectionTurnsOn() {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var bindAddress = BindAddress.CreateFor(killSwitchEnabled: false);
        using var connections = new UpdateConnectionTracker(bindAddress);
        using var downloader = new BoundFileDownloader(connections);
        var path = Path.Combine(Path.GetTempPath(), $"ondine-test-{Guid.NewGuid():N}.exe");
        Exception? error = null;
        downloader.DownloadFileCompleted += (_, e) => error = e.Error;
        using var timeout = new CancellationTokenSource(Timeout);

        try {
            var downloading = downloader.DownloadFile(new Uri($"http://127.0.0.1:{port}/ondine.exe"), path);
            using var server = await AcceptAndSendPartOfAsync(listener, timeout.Token);
            await WaitUntilAsync(() => connections.OpenCount == 1, timeout.Token);

            // The kill switch turns on and the VPN isn't up yet: nothing may go on over the old connection.
            bindAddress.SetBlocked();

            await downloading.WaitAsync(timeout.Token);
            error.Should().NotBeNull("the download was cut, not finished");
            await WaitForCloseAsync(server, timeout.Token);
            connections.OpenCount.Should().Be(0);
        } finally {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task AfterTheBindAddressChanges_TheSameClientConnectsFromTheNewOne() {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/ondine.exe";
        var bindAddress = BindAddress.CreateFor(killSwitchEnabled: false);
        using var connections = new UpdateConnectionTracker(bindAddress);
        using var timeout = new CancellationTokenSource(Timeout);
        var client = connections.CreateClient();
        var bound = IPAddress.Parse("127.0.0.2");

        var sending = client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        using (var first = await AcceptAndSendPartOfAsync(listener, timeout.Token)) {
            using var response = await sending;
            await using var body = await response.Content.ReadAsStreamAsync(timeout.Token);
            await body.ReadExactlyAsync(new byte[PartSent], timeout.Token);

            bindAddress.SetBound(bound, null);

            var reading = async () => await body.ReadExactlyAsync(new byte[1], timeout.Token);
            var thrown = (await reading.Should().ThrowAsync<Exception>()).Which;
            (thrown is IOException or ObjectDisposedException).Should().BeTrue(thrown.ToString());
            await WaitForCloseAsync(first, timeout.Token);
        }

        var again = client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        using (var second = await AcceptAndSendPartOfAsync(listener, timeout.Token)) {
            ((IPEndPoint)second.Client.RemoteEndPoint!).Address.Should().Be(bound);
            using var response = await again;
            response.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        client.Dispose();
        await WaitUntilAsync(() => connections.OpenCount == 0, timeout.Token);
    }

    [Fact]
    public void ADisposedTracker_MakesNoMoreClients() {
        var connections = new UpdateConnectionTracker(BindAddress.CreateFor(killSwitchEnabled: false));

        connections.Dispose();
        var creating = connections.CreateClient;

        creating.Should().Throw<ObjectDisposedException>();
    }

    /// <summary>
    /// Accepts one connection, reads its request, and answers with the headers of a 1,000-byte body and only
    /// <see cref="PartSent"/> bytes of it, as a download under way.
    /// </summary>
    private static async Task<TcpClient> AcceptAndSendPartOfAsync(TcpListener listener, CancellationToken token) {
        var client = await listener.AcceptTcpClientAsync(token);
        var stream = client.GetStream();
        var request = new StringBuilder();
        var buffer = new byte[1024];

        while (!request.ToString().Contains("\r\n\r\n", StringComparison.Ordinal)) {
            var read = await stream.ReadAsync(buffer, token);
            if (read == 0) {
                break;
            }

            request.Append(Encoding.ASCII.GetString(buffer, 0, read));
        }

        await stream.WriteAsync(Encoding.ASCII.GetBytes(
            "HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Length: 1000\r\n\r\n"), token);
        await stream.WriteAsync(new byte[PartSent], token);
        return client;
    }

    /// <summary>Returns once the other side has closed <paramref name="client"/>'s connection.</summary>
    private static async Task WaitForCloseAsync(TcpClient client, CancellationToken token) {
        var buffer = new byte[1024];
        try {
            while (await client.GetStream().ReadAsync(buffer, token) > 0) {
            }
        } catch (IOException) {
            // Reset rather than closed: closed all the same.
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition, CancellationToken token) {
        while (!condition()) {
            await Task.Delay(10, token);
        }
    }

    /// <summary>Waits for a read that may fail, as one whose connection is refused or cut.</summary>
    private static async Task ReadQuietlyAsync(Task read) {
        try {
            await read.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        } catch (Exception ex) when (ex is HttpRequestException or IOException or BindingUnavailableException
                                         or InvalidOperationException) {
            // Refused or cut, as the test meant.
        }
    }

    [Fact]
    public void TheDownloadFolder_IsOndinesUnderTheTemporaryFolder() {
        UpdateService.DefaultDownloadFolder.Should().Be(Path.Combine(Path.GetTempPath(), "Oire", "Ondine"));
    }

    [Theory]
    [InlineData("Checking {0}", new object[] { "appcast" }, "Checking appcast")]
    [InlineData("No arguments {0}", new object[0], "No arguments {0}")]
    [InlineData("Braces {x} as text", new object[] { 1 }, "Braces {x} as text 1")]
    public void SparkleLogWriter_FormatsNetSparklesMessages(string message, object[] arguments, string expected) {
        SparkleLogWriter.Format(message, arguments).Should().Be(expected);
    }
}
