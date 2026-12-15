using CAP.Avalonia.ViewModels.Process.CutAway.Editing;
using CAP.Avalonia.ViewModels.Process.CutAway.Rows;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using Shouldly;
using Xunit;

namespace UnitTests.ViewModels.ProcessCutAway;

/// <summary>Every edit of a process value, typed or dragged, goes through the editor's limits and history.</summary>
public class ProcessValueEditorTests
{
    private sealed class Values : IProcessLevelValues
    {
        public double? CoreThicknessNm { get; set; } = 300;
        public double? MinWaveguideSpacingUm { get; set; } = 0.25;
        public double? WidthToleranceNm { get; set; }
        public double? ThicknessToleranceNm { get; set; }
    }

    private readonly Values _values = new();
    private readonly ProcessXsectionRowViewModel _strip = new(new ProcessXsection
    {
        Name = "xs_nc", Kind = XsectionKind.Optical, WidthUm = 1.2, MinWidthUm = 0.25, MinRadiusUm = 30, RecommendedRadiusUm = 50,
    });
    private readonly ProcessValueEditor _editor;

    public ProcessValueEditorTests() => _editor = new ProcessValueEditor(_values, new ProcessEditHistory());

    private ProcessValueRef Thickness => new(ProcessValueField.CoreThicknessNm, null);
    private ProcessValueRef Width => new(ProcessValueField.WidthUm, _strip);
    private ProcessValueRef MinWidth => new(ProcessValueField.MinWidthUm, _strip);
    private ProcessValueRef MinRadius => new(ProcessValueField.MinRadiusUm, _strip);
    private ProcessValueRef RecRadius => new(ProcessValueField.RecommendedRadiusUm, _strip);

    [Theory]
    [InlineData("350", ProcessValueError.None, 350.0)]
    [InlineData("312,5", ProcessValueError.None, 312.5)]
    [InlineData(" 280 ", ProcessValueError.None, 280.0)]
    [InlineData("abc", ProcessValueError.NotANumber, 300.0)]
    [InlineData("NaN", ProcessValueError.NotANumber, 300.0)]
    [InlineData("0", ProcessValueError.TooSmall, 300.0)]
    [InlineData("20000", ProcessValueError.TooLarge, 300.0)]
    public void TrySetText_Thickness(string text, ProcessValueError expected, double after)
    {
        _editor.TrySetText(Thickness, text).ShouldBe(expected);
        _values.CoreThicknessNm.ShouldBe(after);
    }

    [Fact]
    public void TrySetText_Empty_ClearsOptionalValue_ButRefusesRequiredOne()
    {
        _editor.TrySetText(Thickness, "").ShouldBe(ProcessValueError.None);
        _values.CoreThicknessNm.ShouldBeNull();

        _editor.TrySetText(Width, " ").ShouldBe(ProcessValueError.Required);
        _strip.WidthUm.ShouldBe(1.2);
    }

    [Fact]
    public void CrossConstraints_WidthAboveFabMinimum_MinimumRadiusBelowRecommended()
    {
        _editor.TrySetText(Width, "0.2").ShouldBe(ProcessValueError.TooSmall);
        _editor.TrySetText(MinWidth, "1.5").ShouldBe(ProcessValueError.TooLarge);
        _editor.TrySetText(MinRadius, "60").ShouldBe(ProcessValueError.TooLarge);
        _editor.TrySetText(RecRadius, "20").ShouldBe(ProcessValueError.TooSmall);

        _editor.RangeOf(Width).Min.ShouldBe(0.25);
        _editor.RangeOf(MinRadius).Max.ShouldBe(50);
        _editor.RangeOf(RecRadius).Min.ShouldBe(30);
    }

    [Fact]
    public void Drag_SnapsAndClamps_AndRecordsOneUndoStep()
    {
        _editor.BeginDrag(Width);
        _editor.DragTo(1.234, fine: false).ShouldBe(1.25);
        _editor.DragTo(1.234, fine: true).ShouldBe(1.23);
        _editor.DragTo(0.01, fine: false).ShouldBe(0.25, "clamped at the fab minimum width");
        _editor.DragTo(1.5, fine: false);
        _editor.EndDrag();

        _strip.WidthUm.ShouldBe(1.5);
        _editor.Undo();
        _strip.WidthUm.ShouldBe(1.2);
        _editor.History.CanUndo.ShouldBeFalse();
        _editor.Redo();
        _strip.WidthUm.ShouldBe(1.5);
    }

    [Fact]
    public void CancelDrag_RestoresTheStartValue_WithoutHistory()
    {
        _editor.BeginDrag(Thickness);
        _editor.DragTo(420, fine: false);
        _values.CoreThicknessNm.ShouldBe(420);

        _editor.CancelDrag();

        _values.CoreThicknessNm.ShouldBe(300);
        _editor.History.CanUndo.ShouldBeFalse();
        _editor.IsDragging.ShouldBeFalse();
    }

    [Fact]
    public void Drag_OfUndeclaredValue_UndoesBackToUndeclared()
    {
        _values.MinWaveguideSpacingUm = null;
        var gap = new ProcessValueRef(ProcessValueField.MinSpacingUm, null);

        _editor.BeginDrag(gap);
        _editor.DragTo(0.8, fine: false);
        _editor.EndDrag();
        _values.MinWaveguideSpacingUm.ShouldBe(0.8);

        _editor.Undo();
        _values.MinWaveguideSpacingUm.ShouldBeNull();
    }

    [Fact]
    public void TypedEdits_AreUndoneInReverseOrder()
    {
        _editor.TrySetText(Thickness, "320");
        _editor.TrySetText(Thickness, "340");

        _editor.Undo();
        _values.CoreThicknessNm.ShouldBe(320);
        _editor.Undo();
        _values.CoreThicknessNm.ShouldBe(300);
    }

    [Theory]
    [InlineData(ProcessValueField.CoreThicknessNm, 300.0, "300")]
    [InlineData(ProcessValueField.CoreThicknessNm, 312.5, "312.5")]
    [InlineData(ProcessValueField.WidthUm, 1.2, "1.20")]
    [InlineData(ProcessValueField.MinSpacingUm, 0.255, "0.255")]
    public void Format_IsCultureInvariant(ProcessValueField field, double value, string expected)
    {
        var culture = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
        try
        {
            ProcessValueEditor.Format(field, value).ShouldBe(expected);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = culture;
        }
    }

    [Fact]
    public void AfterDrag_MovesOneStepPerPixel_OrOneFineStepWithShift()
    {
        var spec = ProcessValueSpecs.Of(ProcessValueField.CoreThicknessNm);

        spec.AfterDrag(300, 10, fine: false).ShouldBe(400);
        spec.AfterDrag(300, -3, fine: true).ShouldBe(297);
    }
}
