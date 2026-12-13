using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.Process.CutAway.Editing;
using CAP.Avalonia.ViewModels.Process.CutAway.Scene;
using CAP_DataAccess.Components.ComponentDraftMapper;
using Moq;
using Shouldly;
using UnitTests.UI.ProcessCutAway;
using Xunit;

namespace UnitTests.ViewModels.ProcessCutAway;

/// <summary>
/// The cut-away view model inside the process editor: hover and selection shared by drawing and
/// list, the inspector's fields, edits from either side and the process-identity warning.
/// </summary>
public class ProcessCutAwayViewModelTests
{
    private readonly ProcessManagementViewModel _vm;

    public ProcessCutAwayViewModelTests()
    {
        LocalizationService.Instance.SetLanguage("en");
        _vm = new ProcessManagementViewModel(new BundledPdkCatalog(AppContext.BaseDirectory), Mock.Of<IFileDialogService>());
        _vm.LoadForSinglePdkEdit(ProcessWindowHarness.LoadBundled(ProcessWindowHarness.CornerstoneFile));
    }

    private double? Field(ProcessValueField field) => _vm.CutAway.ValueOf(field);

    [Fact]
    public void Load_SelectsTheCore_AndShowsItsExactValues()
    {
        _vm.CutAway.SelectedPartId.ShouldBe(StackPartIds.Waveguide);
        _vm.CutAway.Inspector.Title.ShouldBe("Waveguide core");
        _vm.CutAway.Inspector.Fields.Select(f => (f.Ref.Field, f.Text)).ShouldBe(new[]
        {
            (ProcessValueField.CoreThicknessNm, "300"), (ProcessValueField.WidthUm, "1.20"),
            (ProcessValueField.MinWidthUm, "0.25"), (ProcessValueField.MinRadiusUm, "30"),
            (ProcessValueField.RecommendedRadiusUm, "30"),
        });
        _vm.CutAway.IdentityWarning.ShouldBeNull();
        _vm.CutAway.UndoCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public void Hover_LightsTheSamePartInTheList()
    {
        _vm.CutAway.HoveredPartId = StackPartIds.UpperCladding;

        _vm.CutAway.Parts.Where(p => p.IsHovered).Select(p => p.Id).ShouldBe(new[] { StackPartIds.UpperCladding });

        _vm.CutAway.HoveredPartId = null;
        _vm.CutAway.Parts.ShouldNotContain(p => p.IsHovered);
    }

    [Fact]
    public void Selection_IsSharedBetweenDrawingAndList()
    {
        _vm.CutAway.SelectedPartId = StackPartIds.Rules;
        _vm.CutAway.SelectedPart!.Id.ShouldBe(StackPartIds.Rules);
        _vm.CutAway.Inspector.Fields.Select(f => f.Ref.Field).ShouldBe(new[]
        {
            ProcessValueField.MinSpacingUm, ProcessValueField.WidthToleranceNm, ProcessValueField.ThicknessToleranceNm,
        });

        _vm.CutAway.SelectedPart = _vm.CutAway.Parts.First(p => p.Part.Kind == StackPartKind.Metal);
        _vm.CutAway.SelectedPartId.ShouldBe(StackPartIds.Metal("heater_metal"));
        _vm.CutAway.Inspector.Title.ShouldBe("Heater");
        _vm.CutAway.Inspector.Fields.Single().Text.ShouldBe("4.00");
    }

    [Fact]
    public void TypedValue_UpdatesDrawingAndTables_RefusedValueKeepsTheOldOne()
    {
        var width = _vm.CutAway.Inspector.Fields.Single(f => f.Ref.Field == ProcessValueField.WidthUm);

        width.Text = "1.4";
        _vm.CutAway.Scene.Waveguide.WidthUm.ShouldBe(1.4);
        _vm.XsectionRows[0].WidthUm.ShouldBe(1.4);
        width.Error.ShouldBeNull();

        width.Text = "0.1";
        width.Error.ShouldBe("At least 0.25 µm");
        _vm.CutAway.Scene.Waveguide.WidthUm.ShouldBe(1.4);
    }

    [Fact]
    public void TableEdit_RedrawsTheScene_AndRefreshesTheInspector()
    {
        _vm.XsectionRows[0].RecommendedRadiusUm = 80;

        _vm.CutAway.Scene.Waveguide.RecommendedRadiusUm.ShouldBe(80);
        _vm.CutAway.Inspector.Fields.Single(f => f.Ref.Field == ProcessValueField.RecommendedRadiusUm).Text.ShouldBe("80");
    }

    [Fact]
    public void ChoosingAnotherCrossSection_DrawsAndEditsThatOne()
    {
        _vm.CutAway.SelectedXsection = _vm.CutAway.OpticalXsections.Single(x => x.Name == "xs_no");

        Field(ProcessValueField.WidthUm).ShouldBe(0.95);
        _vm.CutAway.Nudge(ProcessValueField.WidthUm, 1, fine: true);
        _vm.XsectionRows.Single(r => r.Name == "xs_no").WidthUm.ShouldBe(0.96);
        _vm.XsectionRows.Single(r => r.Name == "xs_nc").WidthUm.ShouldBe(1.2);
    }

    [Fact]
    public void ThicknessChange_BeyondFiveNanometres_WarnsThatItIsAnotherProcess()
    {
        _vm.CutAway.Nudge(ProcessValueField.CoreThicknessNm, 1, fine: true);
        _vm.CoreThicknessNm.ShouldBe(301);
        _vm.CutAway.IdentityWarning.ShouldBeNull("within the 5 nm compatibility tolerance");

        _vm.CutAway.Nudge(ProcessValueField.CoreThicknessNm, 1, fine: false);
        _vm.CoreThicknessNm.ShouldBe(310, "a coarse step lands on the 10 nm grid");
        _vm.CutAway.IdentityWarning.ShouldNotBeNull();
        _vm.CutAway.IdentityWarning.ShouldContain("Si3N4 · 310 nm · SiO2");
        _vm.CutAway.IdentityWarning.ShouldContain("Si3N4 · 300 nm · SiO2");

        _vm.CutAway.UndoCommand.Execute(null);
        _vm.CutAway.UndoCommand.Execute(null);
        _vm.CoreThicknessNm.ShouldBe(300);
        _vm.CutAway.IdentityWarning.ShouldBeNull();
        _vm.CutAway.RedoCommand.CanExecute(null).ShouldBeTrue();
    }

    [Fact]
    public void IdentityWarning_WaitsUntilTheDragEnds_SoTheLayoutDoesNotShiftUnderThePointer()
    {
        _vm.CutAway.BeginDrag(ProcessValueField.CoreThicknessNm);
        _vm.CutAway.DragTo(400, fine: false);
        _vm.CutAway.IdentityWarning.ShouldBeNull();

        _vm.CutAway.EndDrag();

        _vm.CutAway.IdentityWarning.ShouldNotBeNull();
    }

    [Fact]
    public void CladdingMaterialChange_WarnsToo()
    {
        _vm.MaterialRows.Single(m => m.Role == "cladding").Name = "Air";

        _vm.CutAway.IdentityWarning.ShouldNotBeNull();
        _vm.CutAway.Scene.CladdingMaterial.ShouldBe("Air");
    }

    [Fact]
    public void Drag_IsOneUndoStep_AndCancelLeavesNoTrace()
    {
        _vm.CutAway.BeginDrag(ProcessValueField.MinRadiusUm).ShouldBeTrue();
        _vm.CutAway.DraggingField.ShouldBe(ProcessValueField.MinRadiusUm);
        _vm.CutAway.DragTo(24, fine: false);
        _vm.CutAway.DragTo(20, fine: false);
        _vm.CutAway.EndDrag();
        Field(ProcessValueField.MinRadiusUm).ShouldBe(20);

        _vm.CutAway.BeginDrag(ProcessValueField.MinRadiusUm);
        _vm.CutAway.DragTo(5, fine: false);
        _vm.CutAway.CancelDrag();
        Field(ProcessValueField.MinRadiusUm).ShouldBe(20);

        _vm.CutAway.UndoCommand.Execute(null);
        Field(ProcessValueField.MinRadiusUm).ShouldBe(30);
        _vm.CutAway.UndoCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public void LoadingAnotherPdk_ForgetsTheHistory()
    {
        _vm.CutAway.Nudge(ProcessValueField.CoreThicknessNm, 1, fine: false);

        _vm.LoadForSinglePdkEdit(ProcessWindowHarness.LoadBundled(ProcessWindowHarness.SiepicFile));

        _vm.CutAway.UndoCommand.CanExecute(null).ShouldBeFalse();
        _vm.CutAway.IdentityWarning.ShouldBeNull();
        Field(ProcessValueField.CoreThicknessNm).ShouldBe(220);
    }

    [Fact]
    public void BandOffset_IsEditedOnTheCompanionRow()
    {
        _vm.LoadForSinglePdkEdit(ProcessWindowHarness.LoadBundled(ProcessWindowHarness.DemoFile));
        var band = _vm.CutAway.Parts.Single(p => p.Part.Kind == StackPartKind.Band);

        _vm.CutAway.SelectedPartId = band.Id;
        var offset = _vm.CutAway.Inspector.Fields.Single();
        offset.Text = "6.5";

        _vm.CompanionLayers.Single().Model.OffsetUm.ShouldBe(6.5);
        _vm.CutAway.Scene.Bands.Single().OffsetUm.ShouldBe(6.5);
    }
}
