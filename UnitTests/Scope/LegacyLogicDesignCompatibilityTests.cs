using System.Globalization;
using System.Text.Json.Nodes;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Panels.NativeDesign;
using CAP.Avalonia.ViewModels.Workspaces;
using CAP_Core.Components.Core;
using CAP_DataAccess.Persistence.NativeDesign;
using Shouldly;
using UnitTests.Helpers;
using UnitTests.Integration;
using Xunit;
using UnitTests.Helpers.SyntheticRouting;

namespace UnitTests.Scope;

/// <summary>
/// Designs saved by versions with optical logic still open: gate metadata on a group is
/// ignored with one explicit warning, the group loads as an ordinary linear group, the next
/// save does not write the metadata back, and a stored "Logic" workspace opens in Layout.
/// </summary>
[Collection("LocalizationSingleton")]
public sealed class LegacyLogicDesignCompatibilityTests : IDisposable
{
    private readonly List<string> _tempFiles = new();

    public void Dispose()
    {
        foreach (var path in _tempFiles.Where(File.Exists))
            File.Delete(path);
    }

    [Fact]
    public async Task GateMetadata_LoadsAsLinearGroup_WithOneWarning_AndIsNotSavedBack()
    {
        var legacy = await WriteLegacyDesign(workspace: null);

        var (canvas, fileOps, console) = await MziFringeAnalysis.LoadDesignFromPath(legacy);
        await fileOps.PostLoadRouting;

        var group = canvas.Components.Select(c => c.Component).OfType<ComponentGroup>().ShouldHaveSingleItem();
        group.ChildComponents.ShouldNotBeEmpty("the group's parts load as ordinary linear components");
        console.Entries.Count(entry => entry.Message == ExpectedWarning(1)).ShouldBe(1);

        var resaved = TempPath();
        await MziFringeAnalysis.SaveToFileAsync(fileOps, resaved);
        File.ReadAllText(resaved).ShouldNotContain(DesignGroupData.LegacyGateMetadataPropertyName);

        var (_, reopenedOps, reopenedConsole) = await MziFringeAnalysis.LoadDesignFromPath(resaved);
        await reopenedOps.PostLoadRouting;
        reopenedConsole.Entries.ShouldNotContain(entry => entry.Message == ExpectedWarning(1));
    }

    [Fact]
    public async Task DesignWithoutGateMetadata_LoadsWithoutTheWarning()
    {
        var (_, fileOps, console) = await MziFringeAnalysis.LoadDesignFromPath(
            await RoutingFixtures.PathAsync(RoutingFixture.SingleMziCell));
        await fileOps.PostLoadRouting;

        console.Entries.ShouldNotContain(entry => entry.Message == ExpectedWarning(1));
    }

    [Fact]
    public async Task StoredLogicWorkspace_OpensInLayout()
    {
        var legacy = await WriteLegacyDesign(workspace: WorkspaceViewModel.RetiredLogicWorkspaceName);
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        vm.WorkspaceSwitch.Current = Workspace.System;

        (await vm.FileOperations.LoadDesignFromPathAsync(legacy)).ShouldBeTrue();
        await vm.FileOperations.PostLoadRouting;

        vm.WorkspaceSwitch.Current.ShouldBe(Workspace.Layout);
    }

    private static string ExpectedWarning(int count) => string.Format(
        CultureInfo.InvariantCulture,
        LocalizationService.Instance.Translate(NativeLoadDiagnostics.DroppedLogicMetadataKey),
        count);

    /// <summary>The single-cell fixture with gate metadata as older versions stored it on the group.</summary>
    private async Task<string> WriteLegacyDesign(string? workspace)
    {
        var design = JsonNode.Parse(File.ReadAllText(await RoutingFixtures.PathAsync(RoutingFixture.SingleMziCell)))!;
        design["Groups"]![0]![DesignGroupData.LegacyGateMetadataPropertyName] = JsonNode.Parse(
            """{"InputPinNames":["A","B"],"OutputPinNames":["Y"],"BiasPinNames":["AUX"],"Threshold":0.125}""");
        if (workspace != null)
            design["Workspace"] = workspace;
        var path = TempPath();
        File.WriteAllText(path, design.ToJsonString());
        return path;
    }

    private string TempPath()
    {
        var path = Path.Combine(Path.GetTempPath(), $"legacy-logic-{Guid.NewGuid():N}.lun");
        _tempFiles.Add(path);
        return path;
    }
}
