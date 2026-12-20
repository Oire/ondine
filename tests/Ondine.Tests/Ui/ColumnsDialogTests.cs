using AwesomeAssertions;
using Oire.Ondine.Ui;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

public class ColumnsDialogTests {
    private static readonly ColumnId[] Default = Enum.GetValues<ColumnId>();

    /// <summary>The mnemonic of a label: the character after its single ampersand, or null.</summary>
    internal static char? Mnemonic(string label) {
        var text = label.Split('\t')[0].Replace("&&", "", StringComparison.Ordinal);
        var index = text.IndexOf('&', StringComparison.Ordinal);
        return index >= 0 && index < text.Length - 1 ? Char.ToUpperInvariant(text[index + 1]) : null;
    }

    [Fact]
    public Task TheList_IsNamedColumns_AndShowsEveryColumnWithItsState() => Gui.WithFrame(frame => {
        using var dialog = new ColumnsDialog(frame, [ColumnId.Name, ColumnId.Ratio]);

        var info = AccessibilityInfo.Of(dialog.ColumnList);

        info.Name.Should().Be("Columns to show", "the name holds the visible label, " + info);
        info.Role.Should().Be(AccessibleRole.List, info.ToString());
        dialog.ColumnList.ItemCount.Should().Be(Default.Length);
        dialog.ColumnList.GetItemText(0).Should().Be("Name");
        dialog.ColumnList.GetItemText(1).Should().Be("Ratio");
        dialog.ColumnList.IsItemChecked(0).Should().BeTrue();
        dialog.ColumnList.IsItemChecked(1).Should().BeTrue();
        dialog.ColumnList.IsItemChecked(2).Should().BeFalse();
        dialog.VisibleColumns.Should().Equal(ColumnId.Name, ColumnId.Ratio);
    });

    [Fact]
    public Task TheButtons_HaveTheirOwnMnemonics() => Gui.WithFrame(frame => {
        using var dialog = new ColumnsDialog(frame, Default);

        var labels = dialog.Children.OfType<Button>().Select(static button => button.Label).ToList();

        labels.Should().Contain(["Move &up", "Move &down"]);
        var mnemonics = labels.Select(Mnemonic).OfType<char>().ToList();
        mnemonics.Should().OnlyHaveUniqueItems();
        mnemonics.Should().Contain(['U', 'D']);
    });

    [Fact]
    public Task MovingAColumn_KeepsTheFocusOnIt_AndAnnouncesItsPosition() => Gui.WithFrame(frame => {
        using var dialog = new ColumnsDialog(frame, Default);
        dialog.ColumnList.FocusedItem = 9;

        dialog.MoveUp();

        dialog.ColumnList.FocusedItem.Should().Be(8);
        dialog.ColumnList.IsSelected(8).Should().BeTrue();
        dialog.ColumnList.GetItemText(8).Should().Be("Ratio");
        dialog.ColumnList.GetItemText(9).Should().Be("Time left");
        dialog.Announcer.LastMessage.Should().Be("Ratio moved to position 9");
        dialog.VisibleColumns[8].Should().Be(ColumnId.Ratio);

        dialog.MoveDown();

        dialog.ColumnList.FocusedItem.Should().Be(9);
        dialog.Announcer.LastMessage.Should().Be("Ratio moved to position 10");
    });

    [Fact]
    public Task MovingPastTheEnds_SaysSo() => Gui.WithFrame(frame => {
        using var dialog = new ColumnsDialog(frame, Default);

        dialog.ColumnList.FocusedItem = 9;
        dialog.MoveDown();
        dialog.Announcer.LastMessage.Should().Be("Ratio is already at the bottom");

        dialog.ColumnList.FocusedItem = 1;
        dialog.MoveUp();
        dialog.Announcer.LastMessage.Should().Be("Status is already at the top");

        dialog.ColumnList.FocusedItem = 0;
        dialog.MoveDown();
        dialog.Announcer.LastMessage.Should().Be("Name always comes first");
        dialog.Items.Select(static item => item.Id).Should().Equal(Default);
    });

    [Fact]
    public Task UncheckingAColumn_HidesIt_ButNameStaysChecked() => Gui.WithFrame(frame => {
        using var dialog = new ColumnsDialog(frame, Default);

        dialog.ColumnList.CheckItem(3, false);
        dialog.VisibleColumns.Should().NotContain(ColumnId.Size);

        dialog.ColumnList.CheckItem(0, false);
        dialog.ColumnList.IsItemChecked(0).Should().BeTrue();
        dialog.VisibleColumns.Should().StartWith(ColumnId.Name);
        dialog.Announcer.LastMessage.Should().Be("Name can't be hidden");
    });

    [Fact]
    public Task Escape_IsCancel() => Gui.WithFrame(frame => {
        using var dialog = new ColumnsDialog(frame, Default);

        // A dialog with a Cancel button closes with its id on Escape.
        dialog.FindWindow(StandardId.Cancel).Should().NotBeNull();
        dialog.EscapeId.Should().BeOneOf(StandardId.Any, StandardId.Cancel);
    });
}
