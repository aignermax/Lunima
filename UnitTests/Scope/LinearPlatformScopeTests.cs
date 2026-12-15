using System.Reflection;
using System.Text.RegularExpressions;
using CAP.Avalonia;
using CAP.Avalonia.Services.AgentBridge.Tools;
using CAP.Avalonia.ViewModels.Panels;
using CAP.Avalonia.ViewModels.Workspaces;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using UnitTests.Regression;
using Xunit;

namespace UnitTests.Scope;

/// <summary>
/// The application shell offers only the linear photonic workspaces and tools: no Logic
/// workspace or switcher segment, no gate entries in the canvas context menu, no logic or
/// fab-check dock tabs, no ISA playground or logic services in the container, and no
/// agent-bridge tool for logic.
/// </summary>
public class LinearPlatformScopeTests
{
    private static readonly Regex RetiredFeatureName = new(
        @"Logic(?!al)|GateView|MakeGate|EditGate|TruthTable|IsaPlayground|\bIsa[A-Z]|FabCheck|CascadeCheck",
        RegexOptions.CultureInvariant);

    [Fact]
    public void WorkspaceEnum_HasLayoutOpticsAndSystemOnly()
    {
        Enum.GetNames<Workspace>().ShouldBe(new[] { "Layout", "Optics", "System" }, ignoreOrder: true);
    }

    [Fact]
    public void WorkspaceSwitcher_HasNoLogicSegment()
    {
        var toolbar = ReadSource("CAP.Avalonia", "Views", "Shell", "MainToolbarView.axaml");

        toolbar.ShouldContain("Workspace.Layout");
        toolbar.ShouldContain("Workspace.Optics");
        toolbar.ShouldContain("Workspace.System");
        toolbar.ShouldNotContain("Workspace.Logic");
    }

    [Fact]
    public void AnalysisDock_HasNoLogicOrFabCheckTab()
    {
        Enum.GetNames<AnalysisDockTab>().ShouldNotContain(name => RetiredFeatureName.IsMatch(name));
    }

    [Fact]
    public void CanvasContextMenu_HasNoGateEntries()
    {
        var shell = ReadSource("CAP.Avalonia", "Views", "Shell", "MainShellView.axaml");
        var menus = Regex.Matches(shell, "<ContextMenu>.*?</ContextMenu>", RegexOptions.Singleline);

        menus.Count.ShouldBeGreaterThan(0);
        var keys = menus.SelectMany(menu => Regex.Matches(menu.Value, @"Localize ([\w.]+)").Select(m => m.Groups[1].Value)).ToList();
        keys.ShouldContain("Context.CreateGroup");
        keys.ShouldNotContain(key => RetiredFeatureName.IsMatch(key) || key.Contains("ShowInLayout", StringComparison.Ordinal));
    }

    [Fact]
    public void ServiceContainer_RegistersNoLogicOrIsaService()
    {
        var services = new ServiceCollection();
        App.ConfigureServices(services);

        var names = services
            .SelectMany(d => new[] { d.ServiceType, d.ImplementationType })
            .Where(type => type != null)
            .Select(type => type!.FullName ?? type.Name)
            .ToList();
        names.ShouldNotBeEmpty();
        names.ShouldNotContain(name => RetiredFeatureName.IsMatch(name));
    }

    [Fact]
    public void ProductionAssemblies_ContainNoLogicTypes()
    {
        var assemblies = new[]
        {
            typeof(App).Assembly,
            typeof(CAP_Core.Components.Core.Component).Assembly,
            typeof(CAP_DataAccess.Persistence.NativeDesign.DesignGroupData).Assembly,
        };

        var offending = assemblies.SelectMany(SafeTypes)
            .Select(type => type.FullName ?? type.Name)
            .Where(name => RetiredFeatureName.IsMatch(name))
            .ToList();
        offending.ShouldBeEmpty();
    }

    [Fact]
    public void AgentBridge_OffersNoLogicTool()
    {
        var tools = typeof(App).Assembly.GetTypes()
            .Where(type => typeof(IAgentBridgeTool).IsAssignableFrom(type) && type is { IsAbstract: false, IsInterface: false })
            .ToList();

        tools.ShouldNotBeEmpty();
        tools.ShouldNotContain(type => RetiredFeatureName.IsMatch(type.FullName!));
    }

    private static IEnumerable<Type> SafeTypes(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch (ReflectionTypeLoadException ex) { return ex.Types.Where(type => type != null)!; }
    }

    private static string ReadSource(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { GoldenManifest.LocateRepositoryRoot() }.Concat(parts).ToArray()));
}
