using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using CAP.Avalonia.Commands;
using CAP.Avalonia.Services.GdsImport;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.GdsImport;
using CAP.Avalonia.ViewModels.GdsImport.Interpretation;
using CAP.Avalonia.Views.Dialogs;
using CAP_DataAccess.Import.Gds;
using Shouldly;
using UnitTests.Import.Gds;
using UnitTests.Services.GdsImport;
using Xunit;

namespace UnitTests.UI.Flows;

/// <summary>
/// User story: import a large, hierarchical GDS through the review dialog — walk all six
/// steps with the "Confirm and continue" button, make the edits a real chip needs on the
/// way (open an assembly, signal type of a port, a shape-only decision), press "Apply" once — and the dialog
/// closes once with the design on the canvas, never restarting the review.
/// </summary>
[Trait("Category", "UiFlows")]
[Collection("LocalizationSingleton")]
public sealed class UiFlowGdsImportReviewFinishTests : IDisposable
{
    private const int BlockCount = 6;
    private const int DeviceTypes = 12;
    private const int DevicesPerBlock = 8;
    private const int SummaryStage = 5;
    private static readonly TimeSpan StepTimeout = TimeSpan.FromSeconds(60);
    private readonly GdsDesignScopeTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [AvaloniaFact]
    public async Task ApplyOnLastStep_ClosesOnceAndImports_WithoutRestartingTheReview()
    {
        var (dialog, vm, canvas) = Open(LargeHierarchicalChip());
        var closes = 0;
        dialog.Closed += (_, _) => closes++;
        dialog.Show();
        await Until(() => vm.Review != null && !vm.IsBusy && !vm.Review.IsWorking);
        vm.HasError.ShouldBeFalse(vm.ErrorText);
        var review = vm.Review.ShouldNotBeNull();
        var visited = new List<int>();
        review.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(review.StageIndex)) visited.Add(review.StageIndex);
        };

        await ConfirmStep(dialog, review);                       // Layout
        AssignRole(dialog, review, 1, 0, GdsLayerRole.OpticalCore);   // Layers
        AssignRole(dialog, review, 1, 10, GdsLayerRole.PortLabel);
        await ConfirmStep(dialog, review);
        Press(dialog, "GdsReviewOpenAssembly");                  // Components: open one block
        review.SelectedCell!.CellName.ShouldStartWith("device");
        await ConfirmStep(dialog, review);
        EditSignalType(dialog, review);                          // Connections: a real port edit
        await ConfirmStep(dialog, review);
        UiInput.Click(dialog, UiInput.Named<Button>(dialog, "GdsReviewGeometryOnly")!); // Models
        review.SelectedCell!.IsShapeOnly.ShouldBeTrue();
        await ConfirmStep(dialog, review);
        review.StageIndex.ShouldBe(SummaryStage, review.Message);

        Press(dialog, "GdsReviewNext");
        await Until(() => (closes > 0 && !vm.IsBusy) || review.StageIndex != SummaryStage);

        closes.ShouldBe(1, "Apply must finish the import, not reopen the review");
        visited.ShouldBe([1, 2, 3, 4, 5], "the review never jumps back to an earlier step");
        vm.Review.ShouldBeSameAs(review, "no second review is started");
        vm.HasError.ShouldBeFalse(vm.ErrorText);
        vm.ImportCompleted.ShouldBeTrue();
        canvas.Components.ShouldNotBeEmpty();
        _host.Scope.Sets.ShouldHaveSingleItem();
    }

    private (GdsImportDialog Dialog, GdsImportDialogViewModel Vm, DesignCanvasViewModel Canvas) Open(byte[] bytes)
    {
        Directory.CreateDirectory(_host.GdsCacheDirectory);
        var path = Path.Combine(_host.GdsCacheDirectory, "large-hierarchical-chip.gds");
        File.WriteAllBytes(path, bytes);
        var canvas = new DesignCanvasViewModel();
        var executor = new GdsPlacementExecutor(canvas, new CommandManager(), () => _host.Templates.ToList());
        var vm = new GdsImportDialogViewModel(path, _host.CreateService(), executor)
        {
            ReviewProfileStore = new GdsLayerProfileStore(Path.Combine(_host.GdsCacheDirectory, "profiles.json")),
        };
        return (new GdsImportDialog { DataContext = vm, Width = 1300, Height = 900 }, vm, canvas);
    }

    private static async Task ConfirmStep(Window dialog, GdsInterpretationReviewViewModel review)
    {
        var before = review.StageIndex;
        Press(dialog, "GdsReviewNext");
        await Until(() => !review.IsWorking);
        review.StageIndex.ShouldBe(before + 1, review.Message);
    }

    private static void AssignRole(Window dialog, GdsInterpretationReviewViewModel review, int layer, int datatype, GdsLayerRole role)
    {
        var row = review.Layers.Single(l => l.Layer == layer && l.Datatype == datatype);
        ClickItem(dialog, UiInput.Named<ListBox>(dialog, "GdsReviewLayerList")!, row);
        review.SelectedLayer.ShouldBeSameAs(row);
        ClickItem(dialog, UiInput.Named<ListBox>(dialog, "GdsReviewRole")!, row.Choices.Single(c => c.Role == role));
        row.Role.ShouldBe(role);
    }

    /// <summary>Changes the selected port's signal type with the arrow keys on the focused picker.</summary>
    private static void EditSignalType(Window dialog, GdsInterpretationReviewViewModel review)
    {
        const string Target = "vertical_te";
        var port = review.SelectedPort.ShouldNotBeNull("detected ports are listed on the Connections step");
        var kind = UiInput.Named<ComboBox>(dialog, "GdsReviewPortKind")!;
        kind.BringIntoView();
        dialog.UpdateLayout();
        kind.Focus().ShouldBeTrue();
        var kinds = GdsPortReviewRow.Kinds.ToList();
        for (var i = 0; i < kinds.Count && port.Kind != Target; i++)
            UiInput.PressKey(dialog, kinds.IndexOf(port.Kind) < kinds.IndexOf(Target) ? Key.Down : Key.Up);
        port.Kind.ShouldBe(Target);
    }

    private static void ClickItem(Window dialog, ListBox list, object item)
    {
        list.ScrollIntoView(item);
        dialog.UpdateLayout();
        UiInput.RunJobs();
        var container = list.ContainerFromItem(item).ShouldNotBeNull();
        container.BringIntoView();
        dialog.UpdateLayout();
        UiInput.RunJobs();
        UiInput.Click(dialog, container);
    }

    private static void Press(Window dialog, string name)
    {
        dialog.UpdateLayout();
        UiInput.RunJobs();
        var button = UiInput.Named<Button>(dialog, name).ShouldNotBeNull();
        button.IsEffectivelyEnabled.ShouldBeTrue($"{name} must be clickable");
        UiInput.Click(dialog, button);
    }

    private static async Task Until(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + StepTimeout;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("the review did not settle");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// Three hierarchy levels: TOP places <see cref="BlockCount"/> blocks, each block places
    /// <see cref="DevicesPerBlock"/> devices of <see cref="DeviceTypes"/> labelled device cells.
    /// </summary>
    private static byte[] LargeHierarchicalChip()
    {
        const int DeviceLength = 10000;
        const int DevicePitch = 6000;
        const int BlockPitch = 60000;
        var writer = GdsTestWriter.Create().StandardPrologue().BeginCell("TOP");
        for (var b = 0; b < BlockCount; b++) writer.SRef($"block{b}", 0, b * BlockPitch);
        writer.EndCell();
        for (var b = 0; b < BlockCount; b++)
        {
            writer.BeginCell($"block{b}");
            for (var d = 0; d < DevicesPerBlock; d++)
                writer.SRef($"device{(b + d) % DeviceTypes}", (d % 2) * 2 * DeviceLength, d * DevicePitch);
            writer.EndCell();
        }
        for (var t = 0; t < DeviceTypes; t++)
            writer.BeginCell($"device{t}")
                .Boundary(1, 0, (0, 1750), (DeviceLength, 1750), (DeviceLength, 2250), (0, 2250), (0, 1750))
                .Boundary(111, 0, (0, 0), (DeviceLength, 0), (DeviceLength, 4000), (0, 4000), (0, 0))
                .Text(1, 10, "in", 0, 2000).Text(1, 10, "out", DeviceLength, 2000)
                .EndCell();
        return writer.EndLibrary().ToArray();
    }
}
