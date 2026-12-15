using System.Collections.Specialized;
using System.Diagnostics;
using System.Text.Json.Nodes;
using Xunit.Abstractions;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.ViewModels.Workspaces;
using Shouldly;
using UnitTests.Helpers;
using UnitTests.Integration;
using Xunit;

namespace UnitTests.Workspaces;

[Collection("LocalizationSingleton")]
public class RepeatedExampleLoadTests(ITestOutputHelper output)
{
    private const int LargeDesignPartCount = 600;
    private const double PartPitchMicrometers = 150;
    private const int PartsPerRow = 30;

    [AvaloniaFact]
    [Trait("Category", "Slow")]
    public async Task ReplacingLargeDesign_RebuildsHierarchyOnlyAtBoundaries_AndSwitchesKeepIt()
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        var window = UnitTests.UI.Showcase.ShowcaseCircuit.BootMainWindow(vm);
        var path = WriteLargeLinearDesign();
        int resets = 0;
        vm.LeftPanel.HierarchyPanel.RootNodes.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Reset) resets++;
        };
        try
        {
            for (int iteration = 0; iteration < 5; iteration++)
            {
                vm.FileOperations.MessageBoxService = null;
                resets = 0;
                var elapsed = Stopwatch.StartNew();
                (await vm.FileOperations.LoadDesignFromPathAsync(path)).ShouldBeTrue();
                await vm.FileOperations.PostLoadRouting;
                await vm.Canvas.Dies.PendingGridRebuild;
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();

                // One reset clears the old design, the final rebuild refreshes load metadata.
                resets.ShouldBeLessThanOrEqualTo(2,
                    "loading each of hundreds of parts must not rebuild every previous subtree");
                output.WriteLine($"Load {iteration + 1}: {elapsed.Elapsed.TotalSeconds:F3}s; hierarchy resets={resets}");
                var roots = vm.LeftPanel.HierarchyPanel.RootNodes.ToArray();
                roots.Length.ShouldBe(vm.Canvas.Components.Count);
                roots.Length.ShouldBeGreaterThan(500, "exercise a design with hundreds of parts");
                resets = 0;
                elapsed.Restart();
                for (int i = 0; i < 3; i++)
                {
                    vm.WorkspaceSwitch.Current = Workspace.System;
                    window.UpdateLayout();
                    Dispatcher.UIThread.RunJobs();
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                    vm.WorkspaceSwitch.Current = Workspace.Optics;
                    window.UpdateLayout();
                    Dispatcher.UIThread.RunJobs();
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                }
                output.WriteLine($"Three System/Optics round trips: {elapsed.Elapsed.TotalSeconds:F3}s; hierarchy resets={resets}");
                resets.ShouldBe(0);
                vm.LeftPanel.HierarchyPanel.RootNodes.ShouldBe(roots);
            }
        }
        finally
        {
            vm.FileOperations.HasUnsavedChanges = false;
            window.Close();
            Dispatcher.UIThread.RunJobs();
            File.Delete(path);
        }
    }

    /// <summary>
    /// Writes a design with hundreds of unconnected parts, cloned from a part of the shipped
    /// fan-in example so every part resolves against the bundled PDK on load.
    /// </summary>
    private static string WriteLargeLinearDesign()
    {
        var source = Path.Combine(ExampleDesignFilesTests.ExamplesDirectory(), "Length Matching - Fiber Array Fan-In.lun");
        var design = JsonNode.Parse(File.ReadAllText(source))!.AsObject();
        var prototype = design["Components"]!.AsArray()
            .First(c => !c!.AsObject().ContainsKey("LaserWavelengthNm"))!;
        var parts = new JsonArray();
        for (int i = 0; i < LargeDesignPartCount; i++)
        {
            var part = prototype.DeepClone().AsObject();
            part["Identifier"] = $"Part_{i}";
            part["X"] = (i % PartsPerRow) * PartPitchMicrometers;
            part["Y"] = (i / PartsPerRow) * PartPitchMicrometers;
            parts.Add(part);
        }
        design["Components"] = parts;
        design["Connections"] = new JsonArray();
        design["ChipWidthMicrometers"] = PartsPerRow * PartPitchMicrometers + PartPitchMicrometers;
        design["ChipHeightMicrometers"] = (LargeDesignPartCount / PartsPerRow + 1) * PartPitchMicrometers;
        var path = Path.Combine(Path.GetTempPath(), $"lunima-large-design-{Guid.NewGuid():N}.lun");
        File.WriteAllText(path, design.ToJsonString());
        return path;
    }
}
