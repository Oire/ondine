using AwesomeAssertions;
using Oire.Ondine.Services.Configuration;
using Oire.Ondine.Utils;

namespace Oire.Ondine.Tests.Utils;

/// <summary><see cref="Hotkey"/>: reading and writing combinations such as Ctrl+Alt+Shift+O.</summary>
public sealed class HotkeyTests {
    [Fact]
    public void TheDefault_IsCtrlAltShiftO() {
        var hotkey = Hotkey.Parse(GeneralSettings.DefaultHotkey);

        hotkey.Should().Be(new Hotkey(HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Shift, 'O'));
        hotkey!.ToString().Should().Be("Ctrl+Alt+Shift+O");
    }

    [Theory]
    [InlineData("ctrl+alt+o", "Ctrl+Alt+O")]
    [InlineData(" Shift + Control + o ", "Ctrl+Shift+O")]
    [InlineData("Alt+Shift+Ctrl+Win+7", "Ctrl+Alt+Shift+Win+7")]
    [InlineData("Alt+F12", "Alt+F12")]
    [InlineData("Ctrl+Alt+f1", "Ctrl+Alt+F1")]
    [InlineData("Ctrl+Alt+F24", "Ctrl+Alt+F24")]
    [InlineData("Windows+Alt+PageDown", "Alt+Win+PageDown")]
    [InlineData("Ctrl+Alt+space", "Ctrl+Alt+Space")]
    [InlineData("Ctrl+Delete", "Ctrl+Delete")]
    public void ACombination_IsReadAndWrittenInTheUsualOrder(string text, string written) {
        Hotkey.TryParse(text, out var hotkey).Should().BeTrue();

        hotkey!.ToString().Should().Be(written);
        Hotkey.Parse(written).Should().Be(hotkey, "what's written reads back the same");
    }

    [Fact]
    public void TheVirtualKeys_AreWindowsOwn() {
        Hotkey.Parse("Ctrl+F1")!.VirtualKey.Should().Be(0x70);
        Hotkey.Parse("Ctrl+F24")!.VirtualKey.Should().Be(0x87);
        Hotkey.Parse("Ctrl+5")!.VirtualKey.Should().Be(0x35);
        Hotkey.Parse("Ctrl+Insert")!.VirtualKey.Should().Be(0x2D);
        Hotkey.Parse("Win+Alt+A")!.Modifiers.Should().Be(HotkeyModifiers.Alt | HotkeyModifiers.Win);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void NoText_IsNoHotkey(string? text) {
        Hotkey.TryParse(text, out var hotkey).Should().BeTrue();

        hotkey.Should().BeNull();
        Hotkey.Parse(text).Should().BeNull();
    }

    [Theory]
    [InlineData("O")]
    [InlineData("Shift+O")]
    [InlineData("Win+O")]
    [InlineData("Shift+Win+F5")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+Ctrl+O")]
    [InlineData("Ctrl+Alt+OO")]
    [InlineData("Ctrl+Alt+F25")]
    [InlineData("Ctrl+Alt+F0")]
    [InlineData("Ctrl++O")]
    [InlineData("Ctrl+Alt+")]
    [InlineData("Hyper+O")]
    [InlineData("Ctrl+Alt+É")]
    public void ACombination_WithoutCtrlOrAlt_OrNotOneKnownKey_IsRefused(string text) {
        Hotkey.TryParse(text, out var hotkey).Should().BeFalse();

        hotkey.Should().BeNull();
        var parsing = () => Hotkey.Parse(text);
        parsing.Should().Throw<FormatException>();
    }
}
