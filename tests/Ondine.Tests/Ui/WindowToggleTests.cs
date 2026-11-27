using AwesomeAssertions;
using Oire.Ondine.Ui;

namespace Oire.Ondine.Tests.Ui;

/// <summary><see cref="WindowToggle"/>: what the global show/hide key does to the main window.</summary>
public sealed class WindowToggleTests {
    [Theory]
    // Hidden, in the tray or not.
    [InlineData(false, false, false, true)]
    [InlineData(false, false, false, false)]
    // Minimized, even when Windows still counts it as the foreground window.
    [InlineData(true, true, false, true)]
    [InlineData(true, true, true, false)]
    // Behind another program's window.
    [InlineData(true, false, false, true)]
    [InlineData(true, false, false, false)]
    public void AWindowThatIsntInFront_IsShown(bool isVisible, bool isMinimized, bool isForeground, bool closeToTray) {
        WindowToggle.Decide(isVisible, isMinimized, isForeground, closeToTray).Should().Be(WindowToggleAction.Show);
    }

    [Fact]
    public void AWindowInFront_GoesToTheTray_WithCloseToTrayOn() {
        WindowToggle.Decide(true, false, true, closeToTray: true).Should().Be(WindowToggleAction.HideToTray);
    }

    [Fact]
    public void AWindowInFront_IsMinimized_WithCloseToTrayOff() {
        WindowToggle.Decide(true, false, true, closeToTray: false).Should().Be(WindowToggleAction.Minimize);
    }
}
