using AwesomeAssertions;
using Oire.Ondine.Ui;
using WxKit;
using App = Oire.Ondine.Utils.Constants.App;

namespace Oire.Ondine.Tests.Ui;

public class MainWindowTests {
    [Fact]
    public Task MainWindow_BuildsOnTheGuiThread_AndScreenReadersCallItOndine() => Gui.Run(async () => {
        var window = new MainWindow();
        try {
            window.Show();

            var info = AccessibilityInfo.Of(window);

            info.Name.Should().Be(App.Name, info.ToString());
        } finally {
            window.Destroy();
        }

        // wxWidgets destroys a top-level window when it next goes idle.
        await Gui.WaitUntil(() => window.IsDestroyed);
    });

    [Fact]
    public Task MainWindow_IsDestroyedWithoutAnUnhandledException() => Gui.Run(async () => {
        var window = new MainWindow();
        window.Show();

        window.Destroy();
        await Gui.WaitUntil(() => window.IsDestroyed);

        // Gui.Run fails the test too, but saying it here keeps the point of the test visible.
        Gui.TakeUnhandled().Should().BeEmpty();
        Gui.TakeAssertions().Should().BeEmpty();
    });

    [Fact]
    public Task BringToFront_ShowsAndRestoresAMinimizedWindow() => Gui.Run(async () => {
        var window = new MainWindow();
        try {
            window.Iconize();
            window.Show();
            window.IsIconized.Should().BeTrue("a copy started with --minimized opens minimized");

            window.BringToFront();

            window.IsShown.Should().BeTrue();
            window.IsIconized.Should().BeFalse();
        } finally {
            window.Destroy();
        }

        await Gui.WaitUntil(() => window.IsDestroyed);
    });

    [Fact]
    public Task BringToFront_ShowsAHiddenWindow() => Gui.Run(async () => {
        var window = new MainWindow();
        try {
            window.IsShown.Should().BeFalse();

            window.BringToFront();

            window.IsShown.Should().BeTrue();
        } finally {
            window.Destroy();
        }

        await Gui.WaitUntil(() => window.IsDestroyed);
    });

    [Fact]
    public async Task MainWindow_CannotBeBuiltOffTheGuiThread() {
        var building = () => new MainWindow();

        // The xunit runner's own thread is not the GUI thread, and wxKit refuses it.
        await Task.Run(() => building.Should().Throw<InvalidOperationException>());
    }
}
