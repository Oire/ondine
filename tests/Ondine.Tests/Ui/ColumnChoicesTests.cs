using AwesomeAssertions;
using Oire.Ondine.Ui;

namespace Oire.Ondine.Tests.Ui;

public class ColumnChoicesTests {
    private static IEnumerable<ColumnId> Order(ColumnChoices choices) => choices.Items.Select(static item => item.Id);

    [Fact]
    public void TheShownColumns_ComeFirst_ThenTheHiddenOnesInTheDefaultOrder() {
        var choices = new ColumnChoices([ColumnId.Name, ColumnId.Ratio, ColumnId.Status]);

        Order(choices).Should().Equal(
            ColumnId.Name, ColumnId.Ratio, ColumnId.Status,
            ColumnId.Progress, ColumnId.Size, ColumnId.DownloadSpeed, ColumnId.UploadSpeed,
            ColumnId.Seeds, ColumnId.Peers, ColumnId.TimeLeft
        );
        choices.Items.Take(3).Should().OnlyContain(static item => item.IsVisible);
        choices.Items.Skip(3).Should().OnlyContain(static item => !item.IsVisible);
        choices.VisibleColumns.Should().Equal(ColumnId.Name, ColumnId.Ratio, ColumnId.Status);
    }

    [Fact]
    public void Name_IsPutFirst_WhereverTheSettingsHadIt() {
        var choices = new ColumnChoices([ColumnId.Status, ColumnId.Name, ColumnId.Status]);

        choices.VisibleColumns.Should().Equal(ColumnId.Name, ColumnId.Status);
    }

    [Fact]
    public void Toggle_HidesAndShowsAColumn() {
        var choices = new ColumnChoices(Enum.GetValues<ColumnId>());

        choices.Toggle(2).Should().BeTrue();
        choices.VisibleColumns.Should().NotContain(ColumnId.Progress);

        choices.Toggle(2).Should().BeTrue();
        choices.VisibleColumns.Should().Contain(ColumnId.Progress);
    }

    [Fact]
    public void Name_CantBeHidden() {
        var choices = new ColumnChoices(Enum.GetValues<ColumnId>());

        choices.Toggle(0).Should().BeFalse();
        choices.SetVisible(0, false).Should().BeFalse();

        choices.VisibleColumns.Should().StartWith(ColumnId.Name);
    }

    [Fact]
    public void Name_CantBeMoved_AndNothingMovesAboveIt() {
        var choices = new ColumnChoices(Enum.GetValues<ColumnId>());

        choices.MoveDown(0).Should().Be(0);
        choices.MoveUp(0).Should().Be(0);
        choices.MoveUp(1).Should().Be(1, "Status is just below Name");

        Order(choices).Should().Equal(Enum.GetValues<ColumnId>());
    }

    [Fact]
    public void MoveUp_AndMoveDown_SwapNeighbors() {
        var choices = new ColumnChoices(Enum.GetValues<ColumnId>());

        choices.MoveUp(9).Should().Be(8);
        Order(choices).TakeLast(2).Should().Equal(ColumnId.Ratio, ColumnId.TimeLeft);

        choices.MoveDown(8).Should().Be(9);
        Order(choices).Should().Equal(Enum.GetValues<ColumnId>());
    }

    [Fact]
    public void MoveDown_AtTheBottom_StaysPut() {
        var choices = new ColumnChoices(Enum.GetValues<ColumnId>());

        choices.MoveDown(9).Should().Be(9);

        Order(choices).Should().Equal(Enum.GetValues<ColumnId>());
    }

    [Fact]
    public void OutOfRangeIndexes_ChangeNothing() {
        var choices = new ColumnChoices(Enum.GetValues<ColumnId>());

        choices.Toggle(-1).Should().BeFalse();
        choices.Toggle(10).Should().BeFalse();
        choices.MoveUp(10).Should().Be(10);
        choices.MoveDown(-1).Should().Be(-1);

        Order(choices).Should().Equal(Enum.GetValues<ColumnId>());
    }

    [Fact]
    public void AMovedHiddenColumn_TakesItsPlaceWhenShown() {
        var choices = new ColumnChoices([ColumnId.Name, ColumnId.Status]);

        // Ratio is last; it moves up to just below Status, then is shown.
        var index = choices.Items.Count - 1;
        while (index > 2) {
            index = choices.MoveUp(index);
        }

        choices.SetVisible(index, true).Should().BeTrue();

        choices.VisibleColumns.Should().Equal(ColumnId.Name, ColumnId.Status, ColumnId.Ratio);
    }
}
