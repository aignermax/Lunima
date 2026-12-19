using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Shouldly;
using Xunit;

namespace UnitTests.Architecture;

/// <summary>
/// Enforces the vertical-slice convention documented in AGENTS.md §1.1.
/// Each feature's code should only reference its own namespace or the shared kernel.
/// Prevents feature A from reaching into feature B's internals as the codebase grows.
/// </summary>
public class VerticalSliceConventionTests
{
    /// <summary>
    /// Folders belonging to each feature, relative to the repository root.
    /// Add the feature's folder paths across all layers (Core, ViewModels, Tests).
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string[]> FeatureFolders =
        new Dictionary<string, string[]>
        {
            ["Analysis"] = new[]
            {
                Path.Combine("Connect-A-Pic-Core", "Analysis"),
                Path.Combine("CAP.Avalonia", "ViewModels", "Analysis"),
                Path.Combine("UnitTests", "Analysis"),
            },
            ["Export"] = new[]
            {
                Path.Combine("Connect-A-Pic-Core", "Export"),
                Path.Combine("CAP.Avalonia", "ViewModels", "Export"),
                Path.Combine("UnitTests", "Export"),
            },
            ["ComponentRegistry"] = new[]
            {
                Path.Combine("Connect-A-Pic-Core", "ComponentRegistry"),
                Path.Combine("CAP.Avalonia", "ViewModels", "ComponentRegistry"),
                Path.Combine("UnitTests", "ComponentRegistry"),
            },
            ["NativeGds"] = new[]
            {
                Path.Combine("Connect-A-Pic-Core", "Export", "NativeGds"),
                Path.Combine("CAP-DataAccess", "Export", "NativeGds"),
                Path.Combine("CAP.Avalonia", "Services", "NativeGdsExport"),
                Path.Combine("CAP.Avalonia", "ViewModels", "Export", "NativeGds"),
                Path.Combine("UnitTests", "Export", "NativeGds"),
            },
            ["LayoutPlan"] = new[]
            {
                Path.Combine("Connect-A-Pic-Core", "Export", "LayoutPlan"),
                Path.Combine("CAP.Avalonia", "Services", "LayoutPlan"),
                Path.Combine("UnitTests", "Export", "LayoutPlan"),
            },
            ["AgentBridge"] = new[]
            {
                Path.Combine("CAP.Avalonia", "Services", "AgentBridge"),
                Path.Combine("CAP.Avalonia", "ViewModels", "Settings", "AgentBridge"),
                Path.Combine("UnitTests", "AgentBridge"),
            },
        };

    /// <summary>
    /// Namespace prefixes of each feature. Files inside a feature folder must not
    /// import the namespace of a <em>sibling</em> feature (any entry other than their own).
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string[]> FeatureNamespaces =
        new Dictionary<string, string[]>
        {
            ["Analysis"] = new[] { "CAP_Core.Analysis", "CAP.Avalonia.ViewModels.Analysis" },
            ["Export"]   = new[] { "CAP_Core.Export",   "CAP.Avalonia.ViewModels.Export"   },
            ["ComponentRegistry"] = new[]
            {
                "CAP_Core.ComponentRegistry",
                "CAP.Avalonia.ViewModels.ComponentRegistry",
            },
            ["NativeGds"] = new[]
            {
                "CAP_Core.Export.NativeGds",
                "CAP_DataAccess.Export.NativeGds",
                "CAP.Avalonia.Services.NativeGdsExport",
                "CAP.Avalonia.ViewModels.Export.NativeGds",
            },
            ["LayoutPlan"] = new[]
            {
                "CAP_Core.Export.LayoutPlan",
                "CAP.Avalonia.Services.LayoutPlan",
            },
            ["AgentBridge"] = new[]
            {
                "CAP.Avalonia.Services.AgentBridge",
                "CAP.Avalonia.ViewModels.Settings.AgentBridge",
            },
        };

    /// <summary>
    /// Namespace prefixes that every feature is allowed to import — the shared kernel.
    /// Platform and framework namespaces are implicitly allowed via the "System.", "Avalonia." etc.
    /// entries. Add domain-level shared types here as the codebase grows.
    /// </summary>
    /// <summary>
    /// Deliberate one-way feature dependencies. The agent bridge is the facade that exposes the
    /// application's features to external agents (simulation, sweeps, design checks, exports),
    /// so it may call into them; those features must never depend back on the bridge.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string[]> AllowedFeatureDependencies =
        new Dictionary<string, string[]>
        {
            ["AgentBridge"] = new[] { "Analysis", "Export", "NativeGds" },
            // The native GDS export reuses the Export feature's coordinate mapper and menu contract,
            // and draws exactly what the shared layout export plan decides.
            ["NativeGds"] = new[] { "Export", "LayoutPlan" },
            // The layout plan carries the Export feature's styled-curve and as-drawn geometry records.
            ["LayoutPlan"] = new[] { "Export" },
        };

    private static readonly string[] SharedKernelPrefixes = new[]
    {
        // Framework / tooling
        "System.", "Microsoft.", "Avalonia.", "CommunityToolkit.", "Moq.", "Xunit.", "Shouldly.",
        // Domain shared kernel
        "CAP_Core.Components",
        "CAP_Core.Helpers",
        "CAP_Core.Grid",
        "CAP_Core.Tiles",
        "CAP_Core.ExternalPorts",
        "CAP_Core.Routing",
        "CAP_Core.Resources",
        "CAP_Core.LightCalculation",
        "CAP_Contracts",
        // Bare root namespaces (ErrorConsoleService, SimulationService, etc.)
        "CAP_Core;",
        // UI shared infrastructure
        "CAP.Avalonia.Services",
        "CAP.Avalonia.ViewModels.Canvas",
        "CAP.Avalonia.ViewModels.Panels",
        "CAP.Avalonia.ViewModels.Converters",
        "CAP.Avalonia.Commands",
        "CAP.Avalonia;",
        // Data access layer (not feature-specific)
        "CAP_DataAccess",
    };

    /// <summary>
    /// For each enumerated feature, verifies that no source file inside the feature's
    /// folders contains a <c>using</c> directive that points to a sibling feature's namespace.
    /// Cross-feature reach-ins break the vertical-slice convention and make refactoring harder.
    /// </summary>
    [Theory]
    [InlineData("Analysis")]
    [InlineData("Export")]
    [InlineData("ComponentRegistry")]
    [InlineData("NativeGds")]
    [InlineData("LayoutPlan")]
    [InlineData("AgentBridge")]
    public void Feature_OnlyReferencesItsOwnNamespaceOrSharedKernel(string featureName)
    {
        var repoRoot = FindRepoRoot();
        var allowed = AllowedFeatureDependencies.TryGetValue(featureName, out var dependencies)
            ? dependencies
            : Array.Empty<string>();
        var siblingNamespaces = FeatureNamespaces
            .Where(kv => kv.Key != featureName && !allowed.Contains(kv.Key))
            .SelectMany(kv => kv.Value)
            .ToArray();

        var violations = new List<string>();

        foreach (var relativeFolder in FeatureFolders[featureName])
        {
            var absoluteFolder = Path.Combine(repoRoot, relativeFolder);
            if (!Directory.Exists(absoluteFolder))
                continue;

            foreach (var file in Directory.GetFiles(absoluteFolder, "*.cs", SearchOption.AllDirectories))
            {
                if (!BelongsToNestedFeature(featureName, relativeFolder, Path.GetRelativePath(repoRoot, file)))
                    CollectViolations(file, repoRoot, siblingNamespaces, violations);
            }
        }

        violations.ShouldBeEmpty(
            $"\nFeature '{featureName}' has cross-feature reach-ins into sibling feature namespaces.\n\n" +
            string.Join("\n", violations.Select(v => $"  ✗ {v}")) +
            "\n\nEach feature should only reference its own namespace or the shared kernel.\n" +
            "See AGENTS.md §1.1 for the vertical-slice convention and shared-kernel allow-list.");
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    /// <summary>
    /// A file inside a more specific feature folder nested in this one (NativeGds inside Export)
    /// is checked as part of that feature, not of the enclosing one.
    /// </summary>
    private static bool BelongsToNestedFeature(string featureName, string folder, string relativeFile) =>
        FeatureFolders.Where(kv => kv.Key != featureName).SelectMany(kv => kv.Value)
            .Any(other => other.Length > folder.Length
                && other.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && relativeFile.StartsWith(other + Path.DirectorySeparatorChar, StringComparison.Ordinal));

    private static void CollectViolations(
        string filePath,
        string repoRoot,
        string[] siblingNamespaces,
        List<string> violations)
    {
        var lines = File.ReadAllLines(filePath);
        var relativePath = Path.GetRelativePath(repoRoot, filePath);

        foreach (var line in lines)
        {
            var trimmed = line.TrimStart();
            if (!trimmed.StartsWith("using "))
                continue;

            var afterUsing = trimmed[6..].TrimEnd(';', ' ');

            // Skip global using and static using modifiers
            if (afterUsing.StartsWith("global ") || afterUsing.StartsWith("static "))
                continue;

            if (IsSiblingImport(relativePath, afterUsing, siblingNamespaces))
            {
                violations.Add($"{relativePath}: `using {afterUsing}`");
            }
        }
    }

    // These process owners live in a legacy Export namespace, but are shared infrastructure
    // in RepositoryModelNamespaces/RepositoryTypeOwnership. Permit only registration
    // infrastructure and its fixtures, never presentation or the whole Export namespace.
    private static bool IsSiblingImport(string relativePath, string import, string[] siblingNamespaces)
    {
        var path = relativePath.Replace('\\', '/');
        var agentBridge = path.StartsWith("CAP.Avalonia/Services/AgentBridge/", StringComparison.Ordinal)
            || path.StartsWith("CAP.Avalonia/ViewModels/Settings/AgentBridge/", StringComparison.Ordinal)
            || path.StartsWith("UnitTests/AgentBridge/", StringComparison.Ordinal);
        var alias = import.IndexOf(" = ", StringComparison.Ordinal);
        if (alias >= 0)
        {
            // Preserve the older scanner outside this reconciled slice. The semantic
            // architecture analyzer checks aliases and all type references repository-wide.
            if (!agentBridge) return false;
            import = import[(alias + 3)..].Trim();
        }

        var processConsumer = path.StartsWith("CAP.Avalonia/Services/AgentBridge/Registration/", StringComparison.Ordinal)
            || path.StartsWith("UnitTests/AgentBridge/", StringComparison.Ordinal);
        if (processConsumer && (import == "CAP_Core.Export.Processes"
                || import == "CAP_Core.Export.ProcessLaunchFactory"))
            return false;

        return siblingNamespaces.Any(ns => import == ns || import.StartsWith(ns + ".", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("CAP.Avalonia/Services/AgentBridge/Registration/CliProcessRunner.cs", "CAP_Core.Export.Processes", false)]
    [InlineData("UnitTests/AgentBridge/Fixture.cs", "Factory = CAP_Core.Export.ProcessLaunchFactory", false)]
    [InlineData("CAP.Avalonia/Services/AgentBridge/Registration/Registrar.cs", "CAP_Core.Export", true)]
    [InlineData("CAP.Avalonia/Services/AgentBridge/Registration/Registrar.cs", "Export = CAP_Core.Export.GdsExportService", true)]
    [InlineData("CAP.Avalonia/ViewModels/Settings/AgentBridge/Settings.cs", "CAP_Core.Export.Processes", true)]
    [InlineData("CAP.Avalonia/ViewModels/Settings/AgentBridge/Settings.cs", "Factory = CAP_Core.Export.ProcessLaunchFactory", true)]
    [InlineData("CAP.Avalonia/Services/AgentBridge/Tools/Tool.cs", "CAP_Core.Export.Processes", true)]
    [InlineData("UnitTests/AgentBridge/Fixture.cs", "CAP_Core.Export.ProcessesExtra", true)]
    public void SharedProcessImports_KeepExportAndPresentationBoundaries(string path, string import, bool forbidden)
        => IsSiblingImport(path, import, new[] { "CAP_Core.Export" }).ShouldBe(forbidden);

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var gitPath = Path.Combine(dir.FullName, ".git");
            // In a normal clone .git is a directory; in a git worktree it is a file.
            if (Directory.Exists(gitPath) || File.Exists(gitPath))
                return dir.FullName;
            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate repository root (.git directory or file).");
    }
}
