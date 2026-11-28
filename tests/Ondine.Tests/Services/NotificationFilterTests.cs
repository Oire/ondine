using AwesomeAssertions;
using Oire.Ondine.Services;
using Oire.Ondine.Services.Configuration;

namespace Oire.Ondine.Tests.Services;

/// <summary><see cref="NotificationFilter"/>: what each background event does with the Notifications settings.</summary>
public sealed class NotificationFilterTests {
    /// <summary>Every background event, by number: <see cref="SoundEvent"/> is internal.</summary>
    public static TheoryData<int> Events => [.. Enum.GetValues<SoundEvent>().Select(static kind => (int)kind)];

    /// <summary>The settings with <paramref name="kind"/> alone turned off.</summary>
    private static NotificationSettings WithOff(SoundEvent kind) => kind switch {
        SoundEvent.Finished => new NotificationSettings { Finished = false },
        SoundEvent.VpnLost => new NotificationSettings { VpnLost = false },
        SoundEvent.VpnBack => new NotificationSettings { VpnBack = false },
        SoundEvent.Error => new NotificationSettings { Errors = false },
        _ => new NotificationSettings { Metered = false },
    };

    [Theory]
    [MemberData(nameof(Events))]
    public void WithTheDefaults_EveryEventNotifiesAndPlaysItsSound(int kind) {
        NotificationFilter.Decide(new NotificationSettings(), (SoundEvent)kind)
            .Should().Be(new NotificationDecision(true, true, true));
    }

    [Theory]
    [MemberData(nameof(Events))]
    public void WithNotificationsOff_TheSoundStillPlays(int kind) {
        var decision = NotificationFilter.Decide(new NotificationSettings { Toasts = false }, (SoundEvent)kind);

        decision.Should().Be(new NotificationDecision(IsEnabled: true, ShowNotification: false, PlaySound: true));
    }

    [Theory]
    [MemberData(nameof(Events))]
    public void WithSoundsOff_TheNotificationStillShows(int kind) {
        var decision = NotificationFilter.Decide(new NotificationSettings { Sounds = false }, (SoundEvent)kind);

        decision.Should().Be(new NotificationDecision(IsEnabled: true, ShowNotification: true, PlaySound: false));
    }

    [Theory]
    [MemberData(nameof(Events))]
    public void WithBothOff_TheEventIsStillOn_ForTheWindowToAnnounce(int kind) {
        var settings = new NotificationSettings { Toasts = false, Sounds = false };

        NotificationFilter.Decide(settings, (SoundEvent)kind)
            .Should().Be(new NotificationDecision(IsEnabled: true, ShowNotification: false, PlaySound: false));
    }

    [Theory]
    [MemberData(nameof(Events))]
    public void AnEventTurnedOff_DoesNothing_AndTheOthersGoOn(int kind) {
        var off = (SoundEvent)kind;
        var settings = WithOff(off);

        NotificationFilter.Decide(settings, off).Should().Be(new NotificationDecision(false, false, false));
        foreach (var other in Enum.GetValues<SoundEvent>().Where(other => other != off)) {
            NotificationFilter.Decide(settings, other)
                .Should().Be(new NotificationDecision(true, true, true), $"{other} stays on");
        }
    }

    [Fact]
    public void AnUnknownEvent_IsRefused() {
        var deciding = () => NotificationFilter.Decide(new NotificationSettings(), (SoundEvent)99);

        deciding.Should().Throw<ArgumentOutOfRangeException>();
    }
}
