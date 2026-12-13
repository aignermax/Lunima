using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CAP.Avalonia.Controls.ProcessCutAway;
using CAP.Avalonia.Controls.ProcessCutAway.TopView;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels;
using CAP.Avalonia.Views;
using CAP_DataAccess.Components.AddCustomComponent;
using CAP_DataAccess.Components.ComponentDraftMapper;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using Moq;
using Shouldly;

namespace UnitTests.UI.ProcessCutAway;

/// <summary>
/// Opens the process window headlessly on a bundled PDK, with the cut-away animation frozen so
/// shots and pointer positions are deterministic.
/// </summary>
internal sealed class ProcessWindowHarness : IDisposable
{
    internal const string CornerstoneFile = "cornerstone-sin-pdk.json";
    internal const string SiepicFile = "siepic-ebeam-pdk.json";
    internal const string DemoFile = "demo-pdk.json";
    private const double FrozenGlowPhase = 0.35;

    private ProcessWindowHarness(ProcessManagementWindow window, ProcessManagementViewModel vm, PdkDraft draft)
    {
        Window = window;
        Vm = vm;
        Draft = draft;
    }

    internal ProcessManagementWindow Window { get; }
    internal ProcessManagementViewModel Vm { get; }
    internal PdkDraft Draft { get; }
    internal ProcessCutAwayCanvas Canvas => Find<ProcessCutAwayCanvas>();
    internal BendRadiusInset Bend => Find<BendRadiusInset>();
    internal WaveguideGapInset Gap => Find<WaveguideGapInset>();

    /// <summary>The bundled PDK file <paramref name="fileName"/>, loaded for editing.</summary>
    internal static PdkDraft LoadBundled(string fileName)
    {
        var directory = BundledPdkPaths.ResolveBundledPdkDirectory(AppContext.BaseDirectory);
        directory.ShouldNotBeNull("bundled PDKs not found");
        return new PdkLoader().LoadFromFile(Path.Combine(directory!, fileName));
    }

    /// <summary>The bundled PDK file path of <paramref name="fileName"/>.</summary>
    internal static string BundledPath(string fileName) =>
        Path.Combine(BundledPdkPaths.ResolveBundledPdkDirectory(AppContext.BaseDirectory)!, fileName);

    /// <summary>Opens the window on <paramref name="fileName"/> at the given size and language.</summary>
    internal static ProcessWindowHarness Open(string fileName, double width = 1180, double height = 840,
        string language = "en", IUserPdkLibrary? store = null)
    {
        LocalizationService.Instance.SetLanguage(language);
        var vm = new ProcessManagementViewModel(new BundledPdkCatalog(AppContext.BaseDirectory),
            Mock.Of<IFileDialogService>(), Array.Empty<IProcessImporter>(), new PdkJsonSaver(), userPdkStore: store);
        var draft = LoadBundled(fileName);
        vm.LoadForSinglePdkEdit(draft);
        var window = new ProcessManagementWindow { DataContext = vm, Width = width, Height = height };
        window.Show();
        var harness = new ProcessWindowHarness(window, vm, draft);
        harness.Freeze();
        return harness;
    }

    /// <summary>Runs pending jobs and render ticks so layout and bitmaps settle.</summary>
    internal static void Pump()
    {
        for (var i = 0; i < 6; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    /// <summary>Moves the headless pointer to <paramref name="point"/> in <paramref name="control"/>'s coordinates.</summary>
    internal void MoveTo(Visual control, Point point)
    {
        Window.MouseMove(control.TranslatePoint(point, Window)!.Value);
        Pump();
    }

    /// <summary>Moves to <paramref name="point"/> in <paramref name="control"/>'s coordinates and clicks there.</summary>
    internal void Click(Visual control, Point point)
    {
        MoveTo(control, point);
        var at = control.TranslatePoint(point, Window)!.Value;
        Window.MouseDown(at, MouseButton.Left);
        Window.MouseUp(at, MouseButton.Left);
        Pump();
    }

    /// <summary>A point inside the face of <paramref name="partId"/>, in canvas coordinates.</summary>
    internal Point PointOn(string partId)
    {
        Pump();
        var geometry = Canvas.Geometry;
        geometry.ShouldNotBeNull();
        var face = geometry!.Faces.Last(f => f.PartId == partId && f.Kind == CutAwayFaceKind.Front);
        var center = new Point(face.Points.Average(p => p.X), face.Points.Average(p => p.Y));
        geometry.HitTest(center).ShouldBe(partId, $"centre of {partId} is covered by another part");
        return center;
    }

    /// <summary>The first descendant of type <typeparamref name="T"/>.</summary>
    internal T Find<T>(string? name = null) where T : Control =>
        Window.GetVisualDescendants().OfType<T>().First(c => name == null || c.Name == name);

    private void Freeze()
    {
        Pump();
        Canvas.AutoPlay = false;
        Canvas.BuildProgress = 1;
        Canvas.GlowPhase = FrozenGlowPhase;
        Pump();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Window.Close();
        Dispatcher.UIThread.RunJobs();
        LocalizationService.Instance.SetLanguage("en");
    }
}
