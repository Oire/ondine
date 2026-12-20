using AwesomeAssertions;
using Oire.Ondine.Utils;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// Every enabled control the user reads or changes, in every window, is in the Tab order. wxWidgets leaves a
/// read-only single-line text field out of it on Windows, so a screen reader user would meet its value only by
/// reviewing the screen, as if it were a static text.
/// </summary>
public sealed class KeyboardFocusTests {
    public static TheoryData<string> Windows() => WindowCatalog.Names();

    [Theory]
    [MemberData(nameof(Windows))]
    public Task EveryEnabledInput_IsReachedWithTab(string window) =>
        WindowCatalog.Run(window, LanguageList.English, show: false, (entry, built) => {
            var inputs = WindowTree.Visible(built).Where(static control => control.IsEnabled && control is TextCtrl
                or Choice or ComboBox or SpinCtrl or SpinCtrlDouble or ListBox or ListCtrl or Slider or SearchCtrl
                or DataViewCtrl or TreeCtrl or Button or CheckBox or RadioButton).ToList();

            inputs.Should().NotBeEmpty();
            inputs.Where(static control => !control.CanAcceptFocusFromKeyboard)
                .Select(WindowTree.Describe)
                .Should().BeEmpty($"Tab reaches every control of {entry.Name}");
        });
}
