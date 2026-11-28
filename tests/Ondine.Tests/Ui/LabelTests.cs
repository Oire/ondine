using AwesomeAssertions;
using Oire.Ondine.Utils;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// Every text field, choice, spin control and list in every window, and every button and check box, has a name a
/// screen reader reads: from the label made just before it, from its own label, or, for a list, from
/// <see cref="Window.SetAccessibleName"/>.
/// </summary>
public sealed class LabelTests {
    public static TheoryData<string> Windows() => WindowCatalog.Names();

    [Theory]
    [MemberData(nameof(Windows))]
    public Task EveryInput_HasAnAccessibleName(string window) =>
        WindowCatalog.Run(window, LanguageList.English, show: false, (entry, built) => {
            var inputs = WindowTree.Visible(built).Where(static control => control is TextCtrl or Choice or ComboBox
                or SpinCtrl or SpinCtrlDouble or ListBox or ListCtrl or Slider or SearchCtrl or DataViewCtrl or TreeCtrl
                or Button or CheckBox or RadioButton).ToList();

            inputs.Should().NotBeEmpty();
            inputs.Where(static control => String.IsNullOrWhiteSpace(AccessibilityInfo.Of(control).Name))
                .Select(static control => $"{control.GetType().Name} ({AccessibilityInfo.Of(control)})")
                .Should().BeEmpty($"a screen reader names every control of {entry.Name}");
        });
}
