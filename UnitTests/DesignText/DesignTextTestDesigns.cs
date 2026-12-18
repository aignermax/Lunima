using CAP.Avalonia.ViewModels;
using CAP.Avalonia.ViewModels.DesignText;
using CAP_Core.DesignText;
using Shouldly;
using UnitTests.Helpers;
using UnitTests.Integration;

namespace UnitTests.DesignText;

/// <summary>Shared fixtures: the shipped MZI example in a fully wired view model, plus text helpers.</summary>
internal static class DesignTextTestDesigns
{
    /// <summary>The shipped example the round-trip and apply tests use.</summary>
    public const string ExampleFile = "Mach-Zehnder Interferometer.lun";

    /// <summary>A fresh main view model with the MZI example loaded.</summary>
    public static async Task<MainViewModel> LoadExampleAsync()
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        var path = Path.Combine(ExampleDesignFilesTests.ExamplesDirectory(), ExampleFile);
        (await vm.FileOperations.LoadDesignFromPathAsync(path)).ShouldBeTrue();
        return vm;
    }

    /// <summary>An applier wired exactly like the pane's.</summary>
    public static DesignTextApplier ApplierOf(MainViewModel vm) =>
        new(vm.Canvas, vm.CommandManager, () => vm.LeftPanel.AllTemplates.ToList(), () => vm.CanvasInteraction.PlacementContext);

    /// <summary>The design text of the visible design, parsed.</summary>
    public static DesignTextDocument Document(MainViewModel vm) => DesignTextCanvasReader.Read(vm.Canvas).Document;

    /// <summary>Writes the document with one instance replaced.</summary>
    public static string With(DesignTextDocument document, string name, Func<DesignTextInstance, DesignTextInstance> edit) =>
        DesignTextWriter.Write(document with
        {
            Instances = document.Instances.Select(i => i.Name == name ? edit(i) : i).ToList(),
        });

    /// <summary>True when the canvas shows the same design as <paramref name="expected"/> (as text).</summary>
    public static void ShouldMatch(this MainViewModel vm, DesignTextDocument expected, string because)
    {
        var changes = DesignTextDiff.Compute(Document(vm), expected);
        changes.IsEmpty.ShouldBeTrue($"{because}: {changes.Count} difference(s) — " + string.Join(", ",
            changes.ChangedInstances.Select(c => c.Desired.Name).Concat(changes.AddedInstances.Select(i => "+" + i.Name))
                .Concat(changes.RemovedInstances.Select(i => "-" + i.Name))
                .Concat(changes.AddedConnections.Select(c => "+" + c.From)).Concat(changes.RemovedConnections.Select(c => "-" + c.From))
                .Concat(changes.ChangedBendRadii.Select(c => "r" + c.From))));
    }
}
