using System.Collections.ObjectModel;
using CAP.Avalonia.Commands;
using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Export;
using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.ViewModels.Panels;
using CAP_Core.Components.Core;
using CAP_Core.Export;
using Shouldly;

namespace UnitTests.Helpers;

/// <summary>
/// Loads a .lun design onto a fresh canvas through the real file-operations load path, the
/// way the app opens a shipped example, for tests that assert on the loaded canvas.
/// </summary>
public static class ExampleCanvasLoader
{
    /// <summary>Loads <paramref name="path"/> onto a new canvas; fails the test when the load fails.</summary>
    public static async Task<DesignCanvasViewModel> LoadCanvas(string path)
    {
        var canvas = new DesignCanvasViewModel();
        var fileOps = CreateFileOperations(canvas);
        (await fileOps.LoadDesignFromPathAsync(path)).ShouldBeTrue(
            $"'{Path.GetFileName(path)}' must load through the real load path");
        return canvas;
    }

    /// <summary>The canvas's top-level groups, in file order.</summary>
    public static List<ComponentGroup> GroupsOf(DesignCanvasViewModel canvas) =>
        canvas.Components.Select(c => c.Component).OfType<ComponentGroup>().ToList();

    /// <summary>Applies a loaded design's chip size to the canvas and its routing grid.</summary>
    public static void ApplyChipSize(DesignCanvasViewModel canvas, double widthUm, double heightUm)
    {
        if (widthUm <= 0 || heightUm <= 0)
            return;
        canvas.ChipMinX = 0;
        canvas.ChipMinY = 0;
        canvas.ChipMaxX = widthUm;
        canvas.ChipMaxY = heightUm;
        canvas.InitializeAStarRouting(0, 0, widthUm, heightUm);
    }

    /// <summary>File operations over <paramref name="canvas"/> with the bundled PDK library.</summary>
    public static FileOperationsViewModel CreateFileOperations(DesignCanvasViewModel canvas)
    {
        var library = new ObservableCollection<ComponentTemplate>(TestPdkLoader.LoadAllTemplates());
        return new FileOperationsViewModel(Moq.Mock.Of<IUrlLauncher>(),
            new CAP_DataAccess.Persistence.NativeDesign.NativeDesignFileStore(),
            canvas,
            new CommandManager(),
            new SimpleNazcaExporter(),
            new SaxExporter(),
            library,
            new GdsExportViewModel(new GdsExportService(), new PythonDiscoveryService()),
            new PhotonTorchExportViewModel(Moq.Mock.Of<IUrlLauncher>(), new PhotonTorchExporter(), canvas),
            null!);
    }
}
