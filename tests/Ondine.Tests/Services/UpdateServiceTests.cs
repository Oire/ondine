using System.Diagnostics;
using AwesomeAssertions;
using NetSparkleUpdater;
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
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly LocalAppcast _appcast = new();
    private readonly FakeUpdateReporter _reporter = new();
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Check_WithANewerVersion_ReturnsIt_AndReportsNothing(bool userAsked) {
        _appcast.Publish("1.1.0.4", "## What's new\n\n- **Faster** starts\n- See [the site](https://ondine.oire.dev)");
        using var service = _appcast.CreateService(_reporter);

        var update = await service.CheckAsync(userAsked).WaitAsync(Timeout, TestContext.Current.CancellationToken);

        update.Should().NotBeNull();
        update!.Version.Should().Be("1.1.0.4");
        update.Size.Should().Be(_appcast.Installer.Length);
        update.ReleaseNotes.Should().Be("What's new\n\n- Faster starts\n- See the site");
        _reporter.UpToDate.Should().Be(0);
        _reporter.Failed.Should().Be(0);
    }

    [Theory]
    [InlineData(LocalAppcast.InstalledVersion, true)]
    [InlineData(LocalAppcast.InstalledVersion, false)]
    [InlineData("1.0.0.12", true)]
    [InlineData("1.0.0.12", false)]
    public async Task Check_WithNothingNewer_ReturnsNone_AndSaysUpToDateOnlyWhenTheUserAsked(string offered,
        bool userAsked) {
        _appcast.Publish(offered);
        using var service = _appcast.CreateService(_reporter);

        var update = await service.CheckAsync(userAsked).WaitAsync(Timeout, TestContext.Current.CancellationToken);

        update.Should().BeNull();
        _reporter.UpToDate.Should().Be(userAsked ? 1 : 0, "\"Ondine is up to date\" is shown only when asked");
        _reporter.Failed.Should().Be(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Check_WithABadAppcastSignature_RefusesTheAppcast_AndReportsItOnlyWhenTheUserAsked(
        bool userAsked) {
        _appcast.Publish("1.1.0.4", badAppcastSignature: true);
        using var service = _appcast.CreateService(_reporter);

        var update = await service.CheckAsync(userAsked).WaitAsync(Timeout, TestContext.Current.CancellationToken);

        update.Should().BeNull("an appcast not signed with Ondine's key is never believed");
        _reporter.Failed.Should().Be(userAsked ? 1 : 0);
        _reporter.UpToDate.Should().Be(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Check_SignedWithAnotherKey_RefusesTheAppcast(bool userAsked) {
        _appcast.Publish("1.1.0.4");
        using var other = new LocalAppcast();
        using var service = _appcast.CreateService(_reporter, other.PublicKey);

        var update = await service.CheckAsync(userAsked).WaitAsync(Timeout, TestContext.Current.CancellationToken);

        update.Should().BeNull();
        _reporter.Failed.Should().Be(userAsked ? 1 : 0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Check_WhenTheAppcastCantBeRead_FailsQuietly_UnlessTheUserAsked(bool userAsked) {
        // Nothing published: as when the server can't be reached.
        using var service = _appcast.CreateService(_reporter);

        var update = await service.CheckAsync(userAsked).WaitAsync(Timeout, TestContext.Current.CancellationToken);

        update.Should().BeNull();
        _reporter.Failed.Should().Be(userAsked ? 1 : 0, "a failed check is shown only when the user asked");
        _reporter.UpToDate.Should().Be(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Check_WithAPublicKeyThatIsntOne_ChecksNothing(bool userAsked) {
        _appcast.Publish("1.1.0.4");
        using var service = _appcast.CreateService(_reporter, "not a key");

        var update = await service.CheckAsync(userAsked).WaitAsync(Timeout, TestContext.Current.CancellationToken);

        update.Should().BeNull();
        _reporter.Failed.Should().Be(userAsked ? 1 : 0);
    }

    [Fact]
    public async Task DownloadAndInstall_WithAGoodSignature_DownloadsTheInstaller_AndStartsItsScript() {
        _appcast.Publish("1.1.0.4");
        using var service = _appcast.CreateService(_reporter);
        string? downloaded = null;
        service.InstallerStarting = (process, path) => {
            downloaded = path;
            return StartNothing(process, path);
        };
        var update = await service.CheckAsync(userAsked: true).WaitAsync(Timeout, TestContext.Current.CancellationToken);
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
        using var service = _appcast.CreateService(_reporter);
        var asked = false;
        service.InstallerStarting = (process, path) => asked = true;
        var update = await service.CheckAsync(userAsked: true).WaitAsync(Timeout, TestContext.Current.CancellationToken);

        var started = await service.DownloadAndInstallAsync(update!, new SynchronousProgress(_ => { }),
            TestContext.Current.CancellationToken).WaitAsync(Timeout, TestContext.Current.CancellationToken);

        started.Should().BeFalse("an installer not signed with Ondine's key is never started");
        asked.Should().BeFalse();
        _appcast.Downloads().Should().BeEmpty("the file that failed its signature check is deleted");
    }

    [Fact]
    public async Task DownloadAndInstall_WhenCanceled_Throws_AndStartsNothing() {
        _appcast.Publish("1.1.0.4");
        using var service = _appcast.CreateService(_reporter);
        var asked = false;
        service.InstallerStarting = (process, path) => asked = true;
        var update = await service.CheckAsync(userAsked: true).WaitAsync(Timeout, TestContext.Current.CancellationToken);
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
        using var service = _appcast.CreateService(_reporter);
        string? script = null;
        service.InstallerStarting = (process, path) => {
            script = process.StartInfo.FileName;
            _scripts.Add(script);
            return false;
        };
        var update = await service.CheckAsync(userAsked: true).WaitAsync(Timeout, TestContext.Current.CancellationToken);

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
        using var service = _appcast.CreateService(_reporter);
        service.InstallerStarting = StartNothing;
        var update = await service.CheckAsync(userAsked: true).WaitAsync(Timeout, TestContext.Current.CancellationToken);

        await service.DownloadAndInstallAsync(update!, new SynchronousProgress(_ => { }), TestContext.Current.CancellationToken)
            .WaitAsync(Timeout, TestContext.Current.CancellationToken);

        File.Exists(old).Should().BeFalse();
        File.Exists(unrelated).Should().BeTrue();
    }

    [Fact]
    public async Task DownloadAndInstall_OfAnUpdateWithNoDownload_ReportsFailure() {
        using var service = _appcast.CreateService(_reporter);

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
