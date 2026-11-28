using AwesomeAssertions;
using Oire.Ondine.Services;
using WxKit;

namespace Oire.Ondine.Tests.Services;

/// <summary>
/// <see cref="SingleInstanceService"/>, each test with an instance name of its own, so it never meets a running
/// Ondine or another test. The later copy is a second claim in this process: on Windows, wxWidgets' named mutex
/// tells a claim that another one holds the name even in the same process.
/// </summary>
public sealed class SingleInstanceServiceTests {
    private const string FirstFolder = @"C:\Users\Test\Downloads";
    private const string LaterFolder = @"D:\Shared";
    private const string Link = "magnet:?xt=urn:btih:0123456789abcdef0123456789abcdef01234567&dn=Example";

    [Fact]
    public Task ASecondClaim_ForwardsItsArguments_AndTheFirstRaisesBothEvents() => Gui.Run(async () => {
        var name = UniqueName();
        using var first = SingleInstanceService.Claim(name, [], FirstFolder);
        first.Should().NotBeNull();
        TaskCompletionSource<(ArgumentsReceivedEventArgs Args, bool OnGuiThread)> received = new();
        TaskCompletionSource<bool> activated = new();
        first.ArgumentsReceived += (_, e) => received.TrySetResult((e, Application.IsGuiThread));
        first.ActivationRequested += (_, _) => activated.TrySetResult(Application.IsGuiThread);
        first.Listen();

        var later = await ClaimLaterAsync(name, Link, "one.torrent", "notes.txt");

        later.Should().BeNull("the first copy took the arguments");
        (await activated.Task).Should().BeTrue("ActivationRequested comes on the GUI thread");
        var (args, onGuiThread) = await received.Task;
        onGuiThread.Should().BeTrue("ArgumentsReceived comes on the GUI thread");
        args.Requests.Should().Equal(
            AddRequest.Magnet(Link),
            AddRequest.TorrentFile(@"D:\Shared\one.torrent")
        );
        args.IgnoredCount.Should().Be(1);
    });

    [Fact]
    public Task TheFirstCopysOwnArguments_LandInInitialRequests() => Gui.Run(() => {
        using var first = SingleInstanceService.Claim(
            UniqueName(),
            ["--minimized", "one.torrent", Link, "readme.txt"],
            FirstFolder
        );

        first.Should().NotBeNull();
        first.InitialRequests.Should().Equal(
            AddRequest.TorrentFile(@"C:\Users\Test\Downloads\one.torrent"),
            AddRequest.Magnet(Link)
        );
        first.InitialInput.IgnoredCount.Should().Be(1);
        first.StartMinimized.Should().BeTrue();
    });

    [Fact]
    public Task AFirstCopyWithNoArguments_HasNoInitialRequests() => Gui.Run(() => {
        using var first = SingleInstanceService.Claim(UniqueName(), [], FirstFolder);

        first!.InitialRequests.Should().BeEmpty();
        first.StartMinimized.Should().BeFalse();
    });

    [Fact]
    public Task ArgumentsThatComeBeforeListen_WaitForIt() => Gui.Run(async () => {
        var name = UniqueName();
        using var first = SingleInstanceService.Claim(name, [], FirstFolder);
        List<ArgumentsReceivedEventArgs> received = [];
        TaskCompletionSource both = new();
        first!.ArgumentsReceived += (_, e) => {
            received.Add(e);
            if (received.Count == 2) {
                both.TrySetResult();
            }
        };

        (await ClaimLaterAsync(name, Link)).Should().BeNull();
        (await ClaimLaterAsync(name, @"C:\two.torrent")).Should().BeNull();
        await Task.Delay(200);
        received.Should().BeEmpty("nothing is raised before Listen");

        first.Listen();
        await both.Task;

        received.Select(e => e.Requests.Single()).Should().Equal(
            AddRequest.Magnet(Link),
            AddRequest.TorrentFile(@"C:\two.torrent")
        );
    });

    [Fact]
    public Task ACopyStartedWithNothing_OnlyAsksToComeToTheFront_AndOneStartedMinimizedAsksForNothing() =>
        Gui.Run(async () => {
            var name = UniqueName();
            using var first = SingleInstanceService.Claim(name, [], FirstFolder);
            var activations = 0;
            var arguments = 0;
            TaskCompletionSource activated = new();
            first!.ActivationRequested += (_, _) => {
                activations++;
                activated.TrySetResult();
            };
            first.ArgumentsReceived += (_, _) => arguments++;
            first.Listen();

            // Messages are raised in the order they came, so once the empty one's activation is in, the
            // minimized one has been handled too.
            (await ClaimLaterAsync(name, "--minimized")).Should().BeNull();
            (await ClaimLaterAsync(name)).Should().BeNull();
            await activated.Task;

            activations.Should().Be(1);
            arguments.Should().Be(0);
        });

    [Fact]
    public Task Listen_Twice_RaisesEachMessageOnce() => Gui.Run(async () => {
        var name = UniqueName();
        using var first = SingleInstanceService.Claim(name, [], FirstFolder);
        var activations = 0;
        TaskCompletionSource activated = new();
        first!.ActivationRequested += (_, _) => {
            activations++;
            activated.TrySetResult();
        };
        first.Listen();
        first.Listen();

        (await ClaimLaterAsync(name, Link)).Should().BeNull();
        await activated.Task;
        await Task.Delay(200);

        activations.Should().Be(1);
    });

    [Fact]
    public Task OnceDisposed_TheNextCopyIsTheFirst() => Gui.Run(async () => {
        var name = UniqueName();
        var first = SingleInstanceService.Claim(name, [], FirstFolder);
        first.Should().NotBeNull();

        first.Dispose();

        using var next = await Task.Run(() => SingleInstanceService.Claim(name, [], FirstFolder));
        next.Should().NotBeNull();
    });

    // Off the GUI thread, as a copy of its own would be: the claim waits for the first copy's answer.
    private static Task<SingleInstanceService?> ClaimLaterAsync(string name, params string[] arguments) =>
        Task.Run(() => SingleInstanceService.Claim(name, arguments, LaterFolder));

    private static string UniqueName() => $"Oire.Ondine.Tests-{Guid.NewGuid():N}";
}
