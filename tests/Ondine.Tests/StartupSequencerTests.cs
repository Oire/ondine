using AwesomeAssertions;
using Oire.Ondine.Engine.Binding;
using Oire.Ondine.KillSwitch;
using Oire.Ondine.Services;
using Oire.Ondine.Tests.KillSwitch;
using Oire.Ondine.Tests.Services;

namespace Oire.Ondine.Tests;

/// <summary>
/// <see cref="StartupSequencer"/>: the restore, then the metered-network watch, then the kill switch, and the torrents
/// Ondine was started with only after all three, whatever fails on the way.
/// </summary>
public sealed class StartupSequencerTests {
    private readonly List<string> _steps = [];

    private Func<Task> Step(string name, Exception? failure = null) => () => {
        lock (_steps) {
            _steps.Add(name);
        }

        return failure is null ? Task.CompletedTask : Task.FromException(failure);
    };

    [Fact]
    public async Task Start_WaitsForTheRestore_ThenTheMeteredWatch_ThenTheKillSwitch() {
        TaskCompletionSource restored = new(TaskCreationOptions.RunContinuationsAsynchronously);

        var start = StartupSequencer.StartAsync(restored.Task, Step("metered"), Step("kill switch"));
        await Task.Delay(100, TestContext.Current.CancellationToken);

        _steps.Should().BeEmpty("nothing may hold, release or start a torrent before they're all back");

        restored.SetResult();
        await start.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        _steps.Should().Equal("metered", "kill switch");
    }

    [Fact]
    public async Task Start_AfterAFailedMeteredWatch_StillLetsTheKillSwitchDecide() {
        await StartupSequencer.StartAsync(
            Task.CompletedTask,
            Step("metered", new InvalidOperationException("Windows can't say.")),
            Step("kill switch")
        );

        _steps.Should().Equal("metered", "kill switch");
    }

    [Fact]
    public async Task Restore_SetsTheLimitsFirst_AndAFailureIsOnlyLogged() {
        var restored = await StartupSequencer.RestoreAsync(
            Step("limits"), Step("restore", new IOException("The list is locked.")));

        _steps.Should().Equal("limits", "restore");
        restored.Should().BeFalse("the user is told when the list couldn't be read");
    }

    [Fact]
    public async Task Restore_SaysWhenItWorked() {
        (await StartupSequencer.RestoreAsync(Step("limits"), Step("restore"))).Should().BeTrue();
    }

    [Fact]
    public async Task TheInitialAdds_WaitForTheStart() {
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var added = 0;

        var adding = StartupSequencer.AddWhenStartedAsync(started.Task, () => {
            added++;
            return Task.CompletedTask;
        });
        await Task.Delay(100, TestContext.Current.CancellationToken);

        added.Should().Be(0, "with the kill switch on, they wait for its first check, as Blocked by VPN then");

        started.SetResult();
        await adding.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        added.Should().Be(1);
    }

    [Fact]
    public async Task WithTheRealServices_AMeteredNetworkHoldsTheTorrents_BeforeTheKillSwitchStartsThem() {
        var costs = new FakeConnectionCostSource();
        costs.Set(FakeConnectionCostSource.MeteredWifi());
        var metered = new RecordingMeteredControl();
        await using var watch = new MeteredNetworkService(costs, metered, pauseOnMetered: true);
        var engine = new RecordingEngineControl(killSwitchEnabled: false);
        await using var killSwitch = new KillSwitchService(new FakeNetworkSource(), engine, KillSwitchOptions.Off,
            interval: Timeout.InfiniteTimeSpan);
        IReadOnlyList<string>? heldBeforeTheStart = null;

        await StartupSequencer.StartAsync(Task.CompletedTask, watch.StartAsync, async () => {
            heldBeforeTheStart = metered.Calls;
            await killSwitch.StartWatchingAsync();
        });

        heldBeforeTheStart.Should().Equal(["Hold"], "nothing starts on a metered network only to pause a moment later");
        engine.Calls.Should().Equal("Start");
        engine.BindAddress.Mode.Should().Be(BindMode.Any);
    }
}
