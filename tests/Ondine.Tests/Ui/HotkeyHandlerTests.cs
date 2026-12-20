using AwesomeAssertions;
using Oire.Ondine.Ui;
using Oire.Ondine.Utils;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// <see cref="HotkeyHandler"/>: the show/hide key from the settings, said to be taken when it is, and what pressing
/// it does to the main window. A fake registers nothing with Windows.
/// </summary>
public sealed class HotkeyHandlerTests: IDisposable {
    private readonly MainWindowFixture _fixture = new();
    private readonly FakeHotkeyRegistrar _registrar = new();
    private bool _closeToTray;

    public void Dispose() => _fixture.Dispose();

    /// <summary>Runs <paramref name="body"/> with a host's window, not shown, and a handler; then destroys both.</summary>
    private Task WithHandler(Action<HotkeyHandler, MainWindow> body) => Gui.Run(async () => {
        var host = _fixture.CreateHost();
        var window = host.Create();
        window.TorrentList.StopUpdating();
        var handler = new HotkeyHandler(_registrar, host, () => _closeToTray);
        try {
            body(handler, window);
        } finally {
            handler.Dispose();
            window.Dispose();
        }

        await Gui.WaitUntil(() => window.IsDisposed);
    });

    [Fact]
    public Task TheDefaultKey_IsRegistered() => WithHandler((handler, window) => {
        handler.Apply("Ctrl+Alt+Shift+O").Should().BeTrue();

        _registrar.Requests.Should().Equal(Hotkey.Parse("Ctrl+Alt+Shift+O"));
        window.Announcer.LastMessage.Should().BeNull();
        handler.LastApplyFailed.Should().BeFalse();
    });

    [Fact]
    public Task AKeyAnotherProgramHas_IsAnnounced() => WithHandler((handler, window) => {
        _registrar.Taken.Add(Hotkey.Parse("Ctrl+Alt+Shift+O")!);

        handler.Apply("ctrl+alt+shift+o").Should().BeFalse();

        window.Announcer.LastMessage.Should().Be("Ctrl+Alt+Shift+O is taken by another program.");
        handler.LastApplyFailed.Should().BeTrue("the Settings dialog tries it again");

        _registrar.Taken.Clear();
        handler.Apply("Ctrl+Alt+Shift+O").Should().BeTrue();

        handler.LastApplyFailed.Should().BeFalse();
    });

    [Fact]
    public Task NoKey_RegistersNone() => WithHandler((handler, window) => {
        handler.Apply("Ctrl+Alt+Shift+O");

        handler.Apply("").Should().BeTrue();

        _registrar.Requests.Should().Equal(Hotkey.Parse("Ctrl+Alt+Shift+O"), null);
        _registrar.Current.Should().BeNull();
    });

    [Fact]
    public Task ASettingThatIsntAKey_RegistersNone_Quietly() => WithHandler((handler, window) => {
        handler.Apply("Shift+O").Should().BeFalse();

        _registrar.Requests.Should().Equal([null]);
        window.Announcer.LastMessage.Should().BeNull();
        handler.LastApplyFailed.Should().BeFalse("trying it again wouldn't make it a key");
    });

    [Fact]
    public Task TheKey_ShowsAHiddenWindow_WithTheFocusInTheList() => WithHandler((handler, window) => {
        window.IsShown.Should().BeFalse();

        _registrar.Press();

        window.IsShown.Should().BeTrue();
        window.IsMinimized.Should().BeFalse();
    });

    [Fact]
    public Task TheKey_RestoresAMinimizedWindow() => WithHandler((handler, window) => {
        window.Show();
        window.IsMinimized = true;

        _registrar.Press();

        window.IsMinimized.Should().BeFalse();
    });

    [Fact]
    public Task TheKey_HidesAWindowInFront_InTheTray_WithCloseToTrayOn() => WithHandler((handler, window) => {
        _closeToTray = true;
        window.Show();
        handler.IsInFront = static _ => true;

        _registrar.Press();

        window.IsShown.Should().BeFalse();
        window.IsDisposed.Should().BeFalse();
    });

    [Fact]
    public Task TheKey_MinimizesAWindowInFront_WithCloseToTrayOff() => WithHandler((handler, window) => {
        window.Show();
        handler.IsInFront = static _ => true;

        _registrar.Press();

        window.IsMinimized.Should().BeTrue();
    });

    [Fact]
    public Task TheKey_BringsAWindowBehindOthers_ToTheFront() => WithHandler((handler, window) => {
        _closeToTray = true;
        window.Show();
        handler.IsInFront = static _ => false;

        _registrar.Press();

        window.IsShown.Should().BeTrue();
        window.IsMinimized.Should().BeFalse();
    });

    [Fact]
    public Task Disposing_FreesTheKey_AndStopsListening() => WithHandler((handler, window) => {
        handler.Dispose();

        _registrar.IsDisposed.Should().BeTrue();
        _registrar.Press();
        window.IsShown.Should().BeFalse("the key does nothing any more");
    });
}
