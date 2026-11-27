using AwesomeAssertions;
using Oire.Ondine.Engine;
using Oire.Ondine.KillSwitch;
using Oire.Ondine.Services;
using Oire.Ondine.Services.Configuration;

namespace Oire.Ondine.Tests.Services;

/// <summary><see cref="SettingsMapper"/>: the user's settings onto the engine's own records.</summary>
public sealed class SettingsMapperTests {
    [Fact]
    public void ToEngineOptions_TheDefaults_GiveTheEngineDefaults() {
        var options = SettingsMapper.ToEngineOptions(new AppSettings());

        options.Should().Be(new EngineOptions());
        options.MaximumDownloadRate.Should().Be(0, "0 means unlimited");
        options.MaximumUploadRate.Should().Be(0, "0 means unlimited");
        options.ReserveDiskSpace.Should().BeTrue();
        options.EnableDht.Should().BeTrue();
    }

    [Fact]
    public void ToEngineOptions_MapsTheConnectionPageAndReserveDiskSpace() {
        var settings = new AppSettings {
            General = new GeneralSettings { ReserveDiskSpace = false },
            Connection = new ConnectionSettings {
                Port = 51413,
                MaxConnections = 40,
                DownloadLimitKBps = 500,
                UploadLimitKBps = 64,
            },
        };

        var options = SettingsMapper.ToEngineOptions(settings);

        options.Should().Be(new EngineOptions {
            Port = 51413,
            MaximumConnections = 40,
            MaximumDownloadRate = 500 * 1024,
            MaximumUploadRate = 64 * 1024,
            ReserveDiskSpace = false,
        });
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1024)]
    [InlineData(2_097_151, 2_147_482_624)]
    [InlineData(2_097_152, Int32.MaxValue)]
    [InlineData(Int32.MaxValue, Int32.MaxValue)]
    public void ToBytesPerSecond_KeepsUnlimitedAndStopsAtTheMost(int kilobytes, int bytes) =>
        SettingsMapper.ToBytesPerSecond(kilobytes).Should().Be(bytes);

    [Fact]
    public void ToSeedingGoal_Never_SeedsOn() {
        var goal = SettingsMapper.ToSeedingGoal(new ConnectionSettings());

        goal.Should().Be(SeedingGoal.Never);
        goal.IsReachedBy(1000, TimeSpan.FromDays(365)).Should().BeFalse();
    }

    [Fact]
    public void ToSeedingGoal_Ratio_StopsAtTheRatio() {
        var goal = SettingsMapper.ToSeedingGoal(new ConnectionSettings {
            SeedingGoal = new SeedingGoalSettings { Kind = SeedingGoalKind.Ratio, Ratio = 1.5, Hours = 3 },
        });

        goal.Kind.Should().Be(SeedingGoalKind.Ratio);
        goal.Ratio.Should().Be(1.5);
        goal.IsReachedBy(1.5, TimeSpan.Zero).Should().BeTrue();
        goal.IsReachedBy(1.49, TimeSpan.FromDays(10)).Should().BeFalse("the hours don't count for a ratio goal");
    }

    [Fact]
    public void ToSeedingGoal_SeedingTime_StopsAfterTheHours() {
        var goal = SettingsMapper.ToSeedingGoal(new ConnectionSettings {
            SeedingGoal = new SeedingGoalSettings { Kind = SeedingGoalKind.SeedingTime, Ratio = 0.5, Hours = 1.5 },
        });

        goal.Kind.Should().Be(SeedingGoalKind.SeedingTime);
        goal.SeedingTime.Should().Be(TimeSpan.FromMinutes(90));
        goal.IsReachedBy(0, TimeSpan.FromMinutes(90)).Should().BeTrue();
        goal.IsReachedBy(100, TimeSpan.FromMinutes(89)).Should().BeFalse("the ratio doesn't count for a time goal");
    }

    [Fact]
    public void ToRunLimits_TheDefaults_AreNoLimits() =>
        SettingsMapper.ToRunLimits(new ConnectionSettings()).Should().Be(RunLimits.None);

    [Fact]
    public void ToRunLimits_MapsTheConnectionPage() =>
        SettingsMapper.ToRunLimits(new ConnectionSettings { MaxActiveDownloads = 3, MaxActiveSeeds = 5 })
            .Should().Be(new RunLimits { MaximumActiveDownloads = 3, MaximumActiveSeeds = 5 });

    [Fact]
    public void ToRunLimits_ANegativeLimitIsNoLimit() =>
        SettingsMapper.ToRunLimits(new ConnectionSettings { MaxActiveDownloads = -1, MaxActiveSeeds = -2 })
            .Should().Be(RunLimits.None);

    [Fact]
    public void ToPauseOnMetered_IsOnByDefault_AndFollowsTheSetting() {
        SettingsMapper.ToPauseOnMetered(new ConnectionSettings()).Should().BeTrue();
        SettingsMapper.ToPauseOnMetered(new ConnectionSettings { PauseOnMetered = false }).Should().BeFalse();
    }

    [Fact]
    public void ToKillSwitchOptions_TheDefaults_AreOff() {
        SettingsMapper.ToKillSwitchOptions(new VpnSettings()).Should().Be(KillSwitchOptions.Off);
    }

    [Fact]
    public void ToKillSwitchOptions_MapsTheVpnPage() {
        var options = SettingsMapper.ToKillSwitchOptions(new VpnSettings {
            Enabled = true,
            AdapterName = "wg0",
            AdapterId = "{22222222-2222-2222-2222-222222222222}",
            AutoResume = true,
            FirstRunPromptShown = true,
        });

        options.Should().Be(new KillSwitchOptions {
            Enabled = true,
            AdapterName = "wg0",
            AdapterId = "{22222222-2222-2222-2222-222222222222}",
            AutoResume = true,
        });
    }
}
