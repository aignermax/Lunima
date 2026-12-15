using UnitTests.Helpers;
using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Core;
using Moq;
using Shouldly;
using Xunit;
using UnitTests.Helpers.SyntheticRouting;

namespace UnitTests.Integration;

/// <summary>
/// Regression for a load path defect:
/// two groups sharing one identifier saved on one canvas came back from
/// <c>LoadDesignFromPathAsync</c> as two copies of the first — the topological sort in
/// the loader keyed its bookkeeping by the identifier string. Group identifiers are not
/// unique (library instances keep them until a copy/paste regenerates), so a file with
/// a duplicate merges silently.
/// </summary>
public class DuplicateIdentifierGroupLoadTests : IDisposable
{
    private readonly List<string> _tempFiles = new();

    public void Dispose()
    {
        foreach (var path in _tempFiles.Where(File.Exists))
            File.Delete(path);
    }

    [Fact]
    public async Task SaveLoadReload_TwoGroupsSharingOneIdentifier_KeepTheirDistinctNames()
    {
        var first = SingleGroup(await ExampleCanvasLoader.LoadCanvas(await CellPath()));
        first.GroupName = "DUP1";
        var second = SingleGroup(await ExampleCanvasLoader.LoadCanvas(await CellPath()));
        second.GroupName = "DUP2";
        second.Identifier.ShouldBe(first.Identifier,
            "this fixture needs two genuinely identifier-sharing groups");

        var canvas = new DesignCanvasViewModel();
        canvas.AddComponent(first);
        canvas.AddComponent(second);
        var savedPath = await Save(canvas);
        var reloaded = await ExampleCanvasLoader.LoadCanvas(savedPath);

        ExampleCanvasLoader.GroupsOf(reloaded)
            .Select(g => g.GroupName).ShouldBe(new[] { "DUP1", "DUP2" }, ignoreOrder: true,
                "duplicate identifiers must not merge two groups into copies of the first on load");
    }

    [Fact]
    public async Task SaveLoadReload_NestedGroupSharingIdentifierWithEarlierTopLevelGroup_BindsItsActualChild()
    {
        var decoy = SingleGroup(await ExampleCanvasLoader.LoadCanvas(await CellPath()));
        decoy.GroupName = "DECOY";
        var parent = SingleGroup(await ExampleCanvasLoader.LoadCanvas(await CellPath()));
        parent.GroupName = "PARENT";
        parent.Identifier = "PARENT-ID";
        var inner = SingleGroup(await ExampleCanvasLoader.LoadCanvas(await CellPath()));
        inner.GroupName = "INNER";
        var leaf = SingleGroup(await ExampleCanvasLoader.LoadCanvas(await CellPath()));
        leaf.GroupName = "LEAF";
        leaf.Identifier = "LEAF-ID";

        inner.Identifier.ShouldBe(decoy.Identifier,
            "this fixture needs the nested group and the top-level decoy to share one identifier");

        inner.AddChild(leaf);
        parent.AddChild(inner);

        // Decoy first so it precedes the nested child in the file's group list.
        var canvas = new DesignCanvasViewModel();
        canvas.AddComponent(decoy);
        canvas.AddComponent(parent);
        var savedPath = await Save(canvas);
        var reloaded = await ExampleCanvasLoader.LoadCanvas(savedPath);

        var reloadedParent = ExampleCanvasLoader.GroupsOf(reloaded)
            .Single(g => g.GroupName == "PARENT");
        reloadedParent.ChildComponents.OfType<ComponentGroup>().Single().GroupName.ShouldBe("INNER",
            "the parent must bind its actual nested child, not the earlier top-level group sharing its identifier");
    }

    private static Task<string> CellPath() => RoutingFixtures.PathAsync(RoutingFixture.SingleMziCell);

    private static ComponentGroup SingleGroup(DesignCanvasViewModel canvas) =>
        (ComponentGroup)canvas.Components.Single(c => c.Component is ComponentGroup).Component;

    private async Task<string> Save(DesignCanvasViewModel canvas)
    {
        var path = Path.Combine(Path.GetTempPath(), $"duplicate-identifier-{Guid.NewGuid():N}.lun");
        _tempFiles.Add(path);
        var saveVm = ExampleCanvasLoader.CreateFileOperations(canvas);
        var dialog = new Mock<IFileDialogService>();
        dialog.Setup(f => f.ShowSaveFileDialogAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(path);
        saveVm.FileDialogService = dialog.Object;
        await saveVm.SaveDesignAsCommand.ExecuteAsync(null);
        File.Exists(path).ShouldBeTrue("the real save path must write the temp .lun");
        return path;
    }
}
