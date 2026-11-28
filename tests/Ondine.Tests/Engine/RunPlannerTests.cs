using AwesomeAssertions;
using Oire.Ondine.Engine;

namespace Oire.Ondine.Tests.Engine;

/// <summary>
/// <see cref="RunPlanner"/>: which torrents run and which wait as Queued, from their holds and the limits.
/// </summary>
public sealed class RunPlannerTests {
    private static readonly RunLimits TwoDownloads = new() { MaximumActiveDownloads = 2 };

    [Fact]
    public void NoLimits_RunEverythingNothingHolds() {
        var plan = RunPlanner.Plan(
            [Download("a", 0), Download("b", 1), Seed("c", 2), Seed("d", 3)],
            RunLimits.None
        );

        plan.Running.Should().Equal("a", "b", "c", "d");
        plan.Queued.Should().BeEmpty();
    }

    [Fact]
    public void ADownloadLimit_QueuesTheLaterDownloadsInAddedOrder() {
        var plan = RunPlanner.Plan([Download("c", 2), Download("a", 0), Download("b", 1), Download("d", 3)], TwoDownloads);

        plan.Running.Should().Equal("a", "b");
        plan.Queued.Should().Equal("c", "d");
        plan.DecisionFor("c").Should().Be(RunDecision.Queued);
    }

    [Fact]
    public void ADownloadLimit_LeavesTheSeedsAlone() {
        var plan = RunPlanner.Plan(
            [Download("a", 0), Download("b", 1), Download("c", 2), Seed("s1", 3), Seed("s2", 4)],
            new RunLimits { MaximumActiveDownloads = 1 }
        );

        plan.Running.Should().Equal("a", "s1", "s2");
        plan.Queued.Should().Equal("b", "c");
    }

    [Fact]
    public void ASeedLimit_QueuesTheLaterSeedsAndLeavesTheDownloadsAlone() {
        var plan = RunPlanner.Plan(
            [Seed("s1", 0), Download("a", 1), Seed("s2", 2), Seed("s3", 3), Download("b", 4)],
            new RunLimits { MaximumActiveSeeds = 1 }
        );

        plan.Running.Should().Equal("a", "b", "s1");
        plan.Queued.Should().Equal("s2", "s3");
    }

    [Fact]
    public void BothLimitsAtOnce_ApplyToTheirOwnGroups() {
        var plan = RunPlanner.Plan(
            [Download("a", 0), Download("b", 1), Download("c", 2), Seed("s1", 3), Seed("s2", 4), Seed("s3", 5)],
            new RunLimits { MaximumActiveDownloads = 2, MaximumActiveSeeds = 2 }
        );

        plan.Running.Should().Equal("a", "b", "s1", "s2");
        plan.Queued.Should().Equal("c", "s3");
    }

    [Theory]
    [InlineData((int)TorrentHolds.User)]
    [InlineData((int)TorrentHolds.Vpn)]
    [InlineData((int)TorrentHolds.Metered)]
    [InlineData((int)TorrentHolds.NoSpace)]
    [InlineData((int)(TorrentHolds.Vpn | TorrentHolds.Metered))]
    public void AHeldTorrent_IsHeld_AndDoesNotCountAgainstTheLimit(int hold) {
        var plan = RunPlanner.Plan(
            [Download("held", 0, (TorrentHolds)hold), Download("a", 1), Download("b", 2), Download("c", 3)],
            TwoDownloads
        );

        plan.DecisionFor("held").Should().Be(RunDecision.Held);
        plan.Running.Should().Equal("a", "b");
        plan.Queued.Should().Equal("c");
    }

    [Fact]
    public void AFailedTorrent_IsHeld_AndDoesNotCountAgainstTheLimit() {
        var plan = RunPlanner.Plan(
            [new RunCandidate("failed", TorrentHolds.None, false, 0, HasFailed: true), Download("a", 1), Download("b", 2)],
            TwoDownloads
        );

        plan.DecisionFor("failed").Should().Be(RunDecision.Held);
        plan.Running.Should().Equal("a", "b");
    }

    [Fact]
    public void AHeldTorrentWithoutALimit_IsStillHeld() {
        var plan = RunPlanner.Plan([Seed("held", 0, TorrentHolds.User), Seed("a", 1)], RunLimits.None);

        plan.DecisionFor("held").Should().Be(RunDecision.Held);
        plan.Running.Should().Equal("a");
    }

    [Fact]
    public void AHandResumedTorrent_JumpsTheQueue_AndTheLastStartedOneIsQueuedInstead() {
        var plan = RunPlanner.Plan(
            [Download("a", 0), Download("b", 1), Download("c", 2, resumed: 1)],
            TwoDownloads
        );

        plan.Running.Should().Equal("c", "a");
        plan.Queued.Should().Equal("b");
    }

    [Fact]
    public void TheMostRecentHandResume_GoesFirst() {
        var plan = RunPlanner.Plan(
            [Download("a", 0), Download("b", 1, resumed: 1), Download("c", 2, resumed: 2)],
            new RunLimits { MaximumActiveDownloads = 1 }
        );

        plan.Running.Should().Equal("c");
        plan.Queued.Should().Equal("b", "a");
    }

    [Fact]
    public void AHandResume_MovesATorrentToTheFrontOfItsOwnGroupOnly() {
        var plan = RunPlanner.Plan(
            [Seed("s1", 0), Seed("s2", 1), Download("a", 2), Download("b", 3, resumed: 1)],
            new RunLimits { MaximumActiveDownloads = 1, MaximumActiveSeeds = 1 }
        );

        plan.Running.Should().Equal("b", "s1");
        plan.Queued.Should().Equal("a", "s2");
    }

    [Fact]
    public void AFinishedDownload_MovesToTheSeedGroup_AndFreesItsDownloadSlot() {
        var limits = new RunLimits { MaximumActiveDownloads = 1, MaximumActiveSeeds = 1 };
        var before = RunPlanner.Plan([Download("a", 0), Download("b", 1), Seed("s1", 2)], limits);

        before.Running.Should().Equal("a", "s1");
        before.Queued.Should().Equal("b");

        var after = RunPlanner.Plan([Seed("a", 0), Download("b", 1), Seed("s1", 2)], limits);

        after.Running.Should().Equal("b", "a");
        after.Queued.Should().Equal(["s1"], "the seed group runs in added order, and the finished one came first");
    }

    [Fact]
    public void ARemovedTorrent_FreesASlot() {
        var before = RunPlanner.Plan([Download("a", 0), Download("b", 1), Download("c", 2)], TwoDownloads);

        before.Queued.Should().Equal("c");

        var after = RunPlanner.Plan([Download("b", 1), Download("c", 2)], TwoDownloads);

        after.Running.Should().Equal("b", "c");
        after.Queued.Should().BeEmpty();
        after.DecisionFor("a").Should().Be(RunDecision.Held, "a torrent the plan doesn't know is never started");
    }

    [Fact]
    public void ANegativeLimit_IsNoLimit() {
        var plan = RunPlanner.Plan(
            [Download("a", 0), Download("b", 1), Seed("s1", 2)],
            new RunLimits { MaximumActiveDownloads = -1, MaximumActiveSeeds = -5 }
        );

        plan.Running.Should().Equal("a", "b", "s1");
    }

    [Fact]
    public void NoTorrents_GiveAnEmptyPlan() {
        var plan = RunPlanner.Plan([], TwoDownloads);

        plan.Order.Should().BeEmpty();
        plan.Running.Should().BeEmpty();
    }

    [Fact]
    public void EveryTorrentHasExactlyOneDecision() {
        var plan = RunPlanner.Plan(
            [Download("a", 0), Download("b", 1, TorrentHolds.User), Download("c", 2), Download("d", 3), Seed("e", 4)],
            TwoDownloads
        );

        plan.Order.Should().BeEquivalentTo(["a", "b", "c", "d", "e"]);
        plan.Order.Should().OnlyHaveUniqueItems();
    }

    private static RunCandidate Download(string id, int added, TorrentHolds holds = TorrentHolds.None, long? resumed = null) =>
        new(id, holds, IsComplete: false, added, resumed);

    private static RunCandidate Seed(string id, int added, TorrentHolds holds = TorrentHolds.None, long? resumed = null) =>
        new(id, holds, IsComplete: true, added, resumed);
}
