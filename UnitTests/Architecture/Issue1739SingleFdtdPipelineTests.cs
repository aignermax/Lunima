using System.Text.RegularExpressions;
using Shouldly;
using Xunit;

namespace UnitTests.Architecture;

/// <summary>Prevents the editor and settings run pipelines from diverging again.</summary>
public class Issue1739SingleFdtdPipelineTests
{
    [Fact]
    public void ComponentWindowsHaveOneSolveAndProgressImplementation()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "CAP.Avalonia", "ViewModels")))
            root = root.Parent;
        root.ShouldNotBeNull();
        var vmRoot = Path.Combine(root!.FullName, "CAP.Avalonia", "ViewModels");
        var sources = new[] { "ComponentSettings", Path.Combine("Components", "AddCustomComponent") }
            .SelectMany(folder => Directory.GetFiles(Path.Combine(vmRoot, folder), "*.cs", SearchOption.AllDirectories))
            .Select(path => (path, text: File.ReadAllText(path))).ToList();
        var solves = sources.Where(s => Regex.IsMatch(s.text, @"\.SolveAsync\s*\(")).ToList();
        solves.Count.ShouldBe(1, "both component windows must use the same solver pipeline");
        Regex.Matches(solves.Single().text, @"\.SolveAsync\s*\(").Count.ShouldBe(1);
        sources.Count(s => s.text.Contains("new Progress<string>")).ShouldBe(1);
        sources.Count(s => s.text.Contains("new DispatcherTimer")).ShouldBe(0, "the run heartbeat goes through IUiTicker");
        sources.Count(s => Regex.IsMatch(s.text, @"ticker\.Start\s*\(")).ShouldBe(1);
        foreach (var window in new[] { "NewComponentWindow", "ComponentSettingsDialog" })
        {
            var xaml = File.ReadAllText(Path.Combine(root.FullName, "CAP.Avalonia", "Views", window + ".axaml"));
            xaml.ShouldContain("<run:FdtdSimulationCard");
            xaml.ShouldContain("<run:FdtdResultsViewer");
            xaml.ShouldContain("<run:FdtdRunActionBar");
            xaml.ShouldNotContain("CancelRunCommand");
            xaml.ShouldNotContain("ModeIndex");
        }
    }
}
