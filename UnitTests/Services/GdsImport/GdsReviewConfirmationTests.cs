using CAP.Avalonia.Services.GdsImport;
using CAP.Avalonia.ViewModels.GdsImport.Interpretation;
using CAP_DataAccess.Import.Gds;
using Shouldly;
using Xunit;

namespace UnitTests.Services.GdsImport;

/// <summary>
/// An edit on one review step must only ask for the steps that depend on it again.
/// Before, a port or model edit also dropped the Components confirmation, and Undo
/// dropped every confirmation, so "Apply" bounced the user back to an earlier step
/// and the whole review had to be walked a second time.
/// </summary>
[Collection("LocalizationSingleton")]
public sealed class GdsReviewConfirmationTests : IDisposable
{
    private const int LayersStage = 1;
    private const int ComponentsStage = 2;
    private const int ConnectionsStage = 3;
    private const int ModelsStage = 4;
    private const int SummaryStage = 5;
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "gds-review-confirm-" + Guid.NewGuid());

    public void Dispose() { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }

    [Fact]
    public async Task ConfirmingSignalTypeOnConnectionsStep_AppliesOnFirstPress()
    {
        var (vm, applied) = await CreateAt(ConnectionsStage);
        var port = vm.SelectedCell!.Ports.First(p => p.NeedsKindReview);
        vm.SelectedPort = port;
        vm.ConfirmPortKindCommand.Execute(null);

        await WalkToSummaryAndApply(vm);

        applied().ShouldBe(1, vm.Message);
        vm.StageIndex.ShouldBe(SummaryStage);
    }

    [Fact]
    public async Task EditingAPortOnConnectionsStep_AppliesOnFirstPress()
    {
        var (vm, applied) = await CreateAt(ConnectionsStage);
        vm.SelectedCell!.Ports[0].Name = "renamed_input";

        await WalkToSummaryAndApply(vm);

        applied().ShouldBe(1, vm.Message);
    }

    [Fact]
    public async Task ShapeOnlyDecisionOnModelsStep_AppliesOnFirstPress()
    {
        var (vm, applied) = await CreateAt(ModelsStage);
        vm.GeometryOnlyCommand.Execute(null);

        await WalkToSummaryAndApply(vm);

        applied().ShouldBe(1, vm.Message);
    }

    [Fact]
    public async Task UndoOfAPortEditOnSummary_OnlyReopensTheConnectionsStep()
    {
        var (vm, applied) = await CreateAt(ConnectionsStage);
        vm.SelectedCell!.Ports[0].Name = "renamed_input";
        await vm.NextCommand.ExecuteAsync(null);
        await vm.NextCommand.ExecuteAsync(null);
        vm.StageIndex.ShouldBe(SummaryStage);

        vm.UndoCommand.Execute(null);
        vm.LayersConfirmed.ShouldBeTrue("undoing a port edit does not touch the layer decisions");
        await vm.NextCommand.ExecuteAsync(null);

        applied().ShouldBe(0);
        vm.StageIndex.ShouldBe(ConnectionsStage, "Apply lands on the step whose decision was undone");
        vm.Message.ShouldContain(Text("Step3"));
        await WalkToSummaryAndApply(vm);
        applied().ShouldBe(1, vm.Message);
    }

    [Fact]
    public async Task SkippedStep_ApplyLandsThereAndNamesIt()
    {
        var (vm, applied) = await CreateAt(ComponentsStage);
        vm.ChooseStepCommand.Execute(vm.Steps[SummaryStage]);

        await vm.NextCommand.ExecuteAsync(null);

        applied().ShouldBe(0);
        vm.StageIndex.ShouldBe(ComponentsStage);
        vm.Message.ShouldContain(Text("Step2"));
    }

    [Fact]
    public async Task EditingAComponentName_StillAsksForTheLaterStepsAgain()
    {
        var (vm, _) = await CreateAt(ModelsStage);
        vm.SelectedCell!.DisplayName = "Renamed component";
        vm.StageIndex = SummaryStage;

        await vm.NextCommand.ExecuteAsync(null);

        vm.StageIndex.ShouldBe(ComponentsStage);
    }

    [Fact]
    public async Task PortEditFromSummary_LandsOnConnections_KeepingEarlierStepsConfirmed()
    {
        var (vm, applied) = await CreateAt(SummaryStage);
        vm.SelectedCell!.Ports[0].Name = "renamed_input";

        await vm.NextCommand.ExecuteAsync(null);

        applied().ShouldBe(0);
        vm.StageIndex.ShouldBe(ConnectionsStage);
        vm.LayersConfirmed.ShouldBeTrue();
        await WalkToSummaryAndApply(vm);
        applied().ShouldBe(1, "Components stayed confirmed, so Apply needs no detour through it");
    }

    [Fact]
    public async Task LayerRoleChangeFromSummary_ReopensFromLayers()
    {
        var (vm, applied) = await CreateAt(SummaryStage);
        vm.Layers.Single(x => x.Layer == 1).Role = GdsLayerRole.Auxiliary;

        await vm.NextCommand.ExecuteAsync(null);

        applied().ShouldBe(0);
        vm.StageIndex.ShouldBe(LayersStage);
        vm.LayersConfirmed.ShouldBeFalse();
    }

    [Fact]
    public async Task RedetectedPortsAfterSkippingAhead_ReopenConnectionsAndModels()
    {
        var vm = await Create();
        var applied = 0;
        vm.ApplyRequested = () => applied++;
        await vm.NextCommand.ExecuteAsync(null);
        vm.ChooseStepCommand.Execute(vm.Steps[ConnectionsStage]);
        vm.SelectedCell!.Ports.ShouldBeEmpty("ports are detected when Layers or Components are confirmed");
        await vm.NextCommand.ExecuteAsync(null);
        await vm.NextCommand.ExecuteAsync(null);
        vm.ChooseStepCommand.Execute(vm.Steps[LayersStage]);
        await vm.NextCommand.ExecuteAsync(null);
        await vm.NextCommand.ExecuteAsync(null);
        vm.SelectedCell!.Ports.ShouldNotBeEmpty();
        vm.ChooseStepCommand.Execute(vm.Steps[SummaryStage]);

        await vm.NextCommand.ExecuteAsync(null);

        applied.ShouldBe(0, "Connections and Models were confirmed against ports the user never saw");
        vm.StageIndex.ShouldBe(ConnectionsStage);
        vm.Message.ShouldContain(Text("Step3"));
    }

    [Fact]
    public async Task ChoosingAModelForAShapeOnlyCell_IsOneUndoStep()
    {
        var (vm, _) = await CreateAt(ModelsStage);
        vm.GeometryOnlyCommand.Execute(null);
        var cell = vm.SelectedCell!;
        var names = cell.Ports.Select(p => p.Name).ToArray();
        cell.SelectedModel = new GdsModelCandidate("models", "straight", names);
        cell.IsShapeOnly.ShouldBeFalse();

        vm.UndoCommand.Execute(null);

        cell.SelectedModel.ShouldBeNull();
        cell.IsShapeOnly.ShouldBeTrue("one undo takes back the whole model choice");
    }

    [Fact]
    public async Task PinEvidenceIsNotAnEdit()
    {
        var vm = await Create();
        vm.Layers[0].SuggestedPinCount = 7;
        vm.UndoCommand.CanExecute(null).ShouldBeFalse();
    }

    private static string Text(string key) =>
        CAP.Avalonia.Services.Localization.LocalizationService.Instance.Translate("GdsReview." + key);

    private async Task<(GdsInterpretationReviewViewModel Vm, Func<int> Applied)> CreateAt(int stage)
    {
        var vm = await Create();
        var applied = 0;
        vm.ApplyRequested = () => applied++;
        while (vm.StageIndex < stage) await vm.NextCommand.ExecuteAsync(null);
        vm.StageIndex.ShouldBe(stage, vm.Message);
        return (vm, () => applied);
    }

    private static async Task WalkToSummaryAndApply(GdsInterpretationReviewViewModel vm)
    {
        while (vm.StageIndex < SummaryStage)
        {
            var before = vm.StageIndex;
            await vm.NextCommand.ExecuteAsync(null);
            vm.StageIndex.ShouldBe(before + 1, vm.Message);
        }
        await vm.NextCommand.ExecuteAsync(null);
    }

    private async Task<GdsInterpretationReviewViewModel> Create()
    {
        var library = new GdsLibrary();
        var leaf = new GdsCell { Name = "leaf" };
        leaf.Elements.Add(new GdsPolygon { Layer = 1, Points = [new(0, 0), new(20, 0), new(20, 4), new(0, 4)] });
        leaf.Elements.Add(new GdsText { Layer = 56, Text = "o1", Position = new(0, 2) });
        leaf.Elements.Add(new GdsText { Layer = 56, Text = "o2", Position = new(20, 2) });
        library.Cells.Add(leaf.Name, leaf);
        var top = new GdsCell { Name = "TOP" };
        top.Elements.Add(new GdsReference { CellName = "leaf" });
        library.Cells.Add(top.Name, top);
        return await GdsInterpretationReviewViewModel.CreateAsync(library, "TOP", "hash",
            [new(1, 0, GdsLayerRole.OpticalCore), new(56, 0, GdsLayerRole.PortLabel)], [],
            new GdsLayerProfileStore(Path.Combine(_directory, "profiles.json")));
    }
}
