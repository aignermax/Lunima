using CAP.Avalonia.ViewModels.Process.CutAway.Editing;
using Shouldly;
using Xunit;

namespace UnitTests.ViewModels.ProcessCutAway;

/// <summary>The undo history of the process editor.</summary>
public class ProcessEditHistoryTests
{
    private static readonly ProcessValueRef Thickness = new(ProcessValueField.CoreThicknessNm, null);

    [Fact]
    public void Record_IgnoresEditsThatChangeNothing()
    {
        var history = new ProcessEditHistory();

        history.Record(new ProcessEditEntry(Thickness, 300, 300));

        history.CanUndo.ShouldBeFalse();
    }

    [Fact]
    public void NewEdit_AfterUndo_DropsTheRedoBranch()
    {
        var history = new ProcessEditHistory();
        history.Record(new ProcessEditEntry(Thickness, 300, 320));
        history.TakeUndo();
        history.CanRedo.ShouldBeTrue();

        history.Record(new ProcessEditEntry(Thickness, 300, 340));

        history.CanRedo.ShouldBeFalse();
        history.TakeUndo()!.After.ShouldBe(340);
    }

    [Fact]
    public void Changed_IsRaised_ForRecordUndoRedoAndClear()
    {
        var history = new ProcessEditHistory();
        var raised = 0;
        history.Changed += (_, _) => raised++;

        history.Record(new ProcessEditEntry(Thickness, 300, 320));
        history.TakeUndo();
        history.TakeRedo();
        history.Clear();

        raised.ShouldBe(4);
        history.CanUndo.ShouldBeFalse();
        history.TakeUndo().ShouldBeNull();
    }
}
