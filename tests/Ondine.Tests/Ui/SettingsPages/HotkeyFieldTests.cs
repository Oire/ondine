using AwesomeAssertions;
using Oire.Ondine.Tests.Ui;
using Oire.Ondine.Ui.SettingsPages;
using Oire.Ondine.Utils;
using WxKit;

namespace Oire.Ondine.Tests.Ui.SettingsPages;

/// <summary>
/// <see cref="HotkeyField"/>: the keys pressed in it, as <see cref="HotkeyField.HandleKey"/> takes them; real typing
/// reaches it through CharHook, which a test can't raise.
/// </summary>
public class HotkeyFieldTests {
    private const KeyModifiers CtrlAltShift = KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift;

    private readonly FakeAnnouncer _announcer = new();

    private Task WithField(Action<HotkeyField> body, string? hotkey = "Ctrl+Alt+Shift+O") => Gui.WithFrame(frame => {
        var field = new HotkeyField(frame, Hotkey.Parse(hotkey), _announcer);
        body(field);
    });

    [Fact]
    public Task ItShowsTheKeyItStartsWith_InWords() => WithField(field => {
        field.Value.Should().Be("Ctrl+Alt+Shift+O");
        field.Setting.Should().Be("Ctrl+Alt+Shift+O");
        field.IsEditable.Should().BeFalse("the field records keys; it isn't typed in");

        var info = AccessibilityInfo.Of(field);
        info.Role.Should().Be(AccessibleRole.Text, info.ToString());
    });

    [Fact]
    public Task NoKey_ShowsNone() => WithField(field => {
        field.Value.Should().Be("None");
        field.Hotkey.Should().BeNull();
        field.Setting.Should().BeEmpty();
    }, hotkey: "");

    [Fact]
    public Task ACombinationWithCtrlOrAlt_IsRecorded_AndSaid() => WithField(field => {
        field.HandleKey((KeyCode)'P', CtrlAltShift).Should().BeTrue();

        field.Hotkey.Should().Be(Hotkey.Parse("Ctrl+Alt+Shift+P"));
        field.Value.Should().Be("Ctrl+Alt+Shift+P");
        field.Setting.Should().Be("Ctrl+Alt+Shift+P");
        _announcer.Announced.Should().Equal(("Ctrl+Alt+Shift+P", AnnouncementPriority.Medium));

        field.HandleKey(KeyCode.F12, KeyModifiers.Alt).Should().BeTrue();
        field.Value.Should().Be("Alt+F12");

        field.HandleKey(KeyCode.PageDown, KeyModifiers.Control | KeyModifiers.Meta).Should().BeTrue();
        field.Value.Should().Be("Ctrl+Win+PageDown");
    });

    [Fact]
    public Task Backspace_ClearsIt_MeaningNoKey() => WithField(field => {
        field.HandleKey(KeyCode.Back, KeyModifiers.None).Should().BeTrue();

        field.Hotkey.Should().BeNull();
        field.Value.Should().Be("None");
        field.Setting.Should().BeEmpty();
        _announcer.Announced.Should().Equal(("None", AnnouncementPriority.Medium));
    });

    [Theory]
    [InlineData('O', KeyModifiers.None)]
    [InlineData('O', KeyModifiers.Shift)]
    [InlineData('5', KeyModifiers.None)]
    [InlineData((int)KeyCode.F5, KeyModifiers.None)]
    [InlineData((int)KeyCode.Space, KeyModifiers.None)]
    [InlineData((int)KeyCode.Delete, KeyModifiers.Meta)]
    public Task AKeyWithoutCtrlOrAlt_IsRefused_AndTheFieldSaysWhy(int key, KeyModifiers modifiers) =>
        WithField(field => {
            field.HandleKey((KeyCode)key, modifiers).Should().BeTrue("the key is taken, so it does nothing else");

            field.Value.Should().Be("Ctrl+Alt+Shift+O");
            field.Hotkey.Should().Be(Hotkey.Parse("Ctrl+Alt+Shift+O"));
            _announcer.Announced.Should().Equal(("Press the key together with Ctrl or Alt.",
                AnnouncementPriority.Medium));
        });

    [Theory]
    [InlineData((int)KeyCode.Tab, KeyModifiers.None)]
    [InlineData((int)KeyCode.Tab, KeyModifiers.Shift)]
    [InlineData((int)KeyCode.Tab, KeyModifiers.Control)]
    [InlineData((int)KeyCode.Escape, KeyModifiers.None)]
    [InlineData((int)KeyCode.Return, KeyModifiers.None)]
    [InlineData((int)KeyCode.Left, KeyModifiers.None)]
    [InlineData((int)KeyCode.Home, KeyModifiers.Shift)]
    [InlineData((int)KeyCode.Insert, KeyModifiers.None)]
    [InlineData((int)KeyCode.Control, KeyModifiers.Control)]
    [InlineData((int)KeyCode.Alt, KeyModifiers.Alt)]
    [InlineData((int)KeyCode.Shift, KeyModifiers.Shift)]
    [InlineData((int)KeyCode.F4, KeyModifiers.Alt)]
    [InlineData((int)KeyCode.Back, KeyModifiers.Control)]
    public Task NavigationKeysAndModifiersAlone_GoOn(int key, KeyModifiers modifiers) => WithField(field => {
        field.HandleKey((KeyCode)key, modifiers).Should().BeFalse("Tab, Escape, Enter, the arrows and Alt+F4 still work");

        field.Value.Should().Be("Ctrl+Alt+Shift+O");
        _announcer.Announced.Should().BeEmpty();
    });

    [Theory]
    [InlineData('A', "Ctrl+A")]
    [InlineData('Z', "Ctrl+Z")]
    [InlineData('0', "Ctrl+0")]
    [InlineData((int)KeyCode.F1, "Ctrl+F1")]
    [InlineData((int)KeyCode.F24, "Ctrl+F24")]
    [InlineData((int)KeyCode.Space, "Ctrl+Space")]
    [InlineData((int)KeyCode.PageUp, "Ctrl+PageUp")]
    [InlineData((int)KeyCode.Down, "Ctrl+Down")]
    [InlineData((int)KeyCode.Insert, "Ctrl+Insert")]
    [InlineData((int)KeyCode.Delete, "Ctrl+Delete")]
    public void EveryKeyTheFieldTakes_IsAKeyTheSettingsCanWrite(int key, string expected) {
        var virtualKey = HotkeyField.VirtualKeyOf((KeyCode)key);

        virtualKey.Should().NotBeNull();
        var hotkey = new Hotkey(HotkeyModifiers.Ctrl, virtualKey!.Value);
        hotkey.ToString().Should().Be(expected);
        Hotkey.Parse(expected).Should().Be(hotkey);
    }
}
