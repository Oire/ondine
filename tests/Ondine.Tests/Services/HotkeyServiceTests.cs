using System.Runtime.InteropServices;
using AwesomeAssertions;
using Oire.Ondine.Services;
using Oire.Ondine.Utils;

namespace Oire.Ondine.Tests.Services;

/// <summary>
/// <see cref="HotkeyService"/>, on the GUI thread, with combinations nobody uses (Ctrl+Alt+Shift+Win and F22 to
/// F24), each freed before the test ends.
/// </summary>
public sealed class HotkeyServiceTests {
    private const uint WmHotkey = 0x0312;

    private static readonly Hotkey Unusual = Hotkey.Parse("Ctrl+Alt+Shift+Win+F24")!;
    private static readonly Hotkey Other = Hotkey.Parse("Ctrl+Alt+Shift+Win+F23")!;

    [Fact]
    public Task AnUnusualCombination_IsRegistered_AndFreedOnDispose() => Gui.Run(() => {
        using (var service = new HotkeyService()) {
            service.Register(Unusual).Should().BeTrue();
            service.Current.Should().Be(Unusual);

            using var rival = new HotkeyService();
            rival.Register(Unusual).Should().BeFalse("one program has it already");
            rival.Current.Should().BeNull();
        }

        using var after = new HotkeyService();
        after.Register(Unusual).Should().BeTrue("disposing of the first freed it");
    });

    [Fact]
    public Task Replacing_FreesTheOldKey() => Gui.Run(() => {
        using var service = new HotkeyService();
        service.Register(Unusual).Should().BeTrue();

        service.Register(Other).Should().BeTrue();

        service.Current.Should().Be(Other);
        using var rival = new HotkeyService();
        rival.Register(Unusual).Should().BeTrue("the old key was freed");
        rival.Register(Other).Should().BeFalse("the new one is taken");
    });

    [Fact]
    public Task NoHotkey_RegistersNothing_AndFreesTheOldOne() => Gui.Run(() => {
        using var service = new HotkeyService();
        service.Register(null).Should().BeTrue();
        service.Current.Should().BeNull();

        service.Register(Unusual).Should().BeTrue();
        service.Register(null).Should().BeTrue();

        service.Current.Should().BeNull();
        using var rival = new HotkeyService();
        rival.Register(Unusual).Should().BeTrue();
    });

    [Fact]
    public Task WmHotkey_RaisesPressed_OnTheGuiThread() => Gui.Run(() => {
        using var service = new HotkeyService();
        service.Register(Unusual).Should().BeTrue();
        List<bool> pressed = [];
        service.Pressed += (_, _) => pressed.Add(WxKit.Application.IsGuiThread);

        // What Windows posts the window when the key is pressed; another message goes to the old procedure.
        SendMessage(service.WindowHandle, WmHotkey, 1, 0);
        SendMessage(service.WindowHandle, WmHotkey, 2, 0);

        pressed.Should().Equal(true);
    });

    [Fact]
    public Task AfterDispose_ItRefusesToRegister() => Gui.Run(() => {
        var service = new HotkeyService();
        service.Dispose();
        service.Dispose();

        var registering = () => service.Register(Unusual);

        registering.Should().Throw<ObjectDisposedException>();
        service.WindowHandle.Should().Be(0);
    });

    [Fact]
    public async Task ItCantBeMadeOffTheGuiThread() {
        var making = () => new HotkeyService();

        await Task.Run(() => making.Should().Throw<InvalidOperationException>());
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);
}
