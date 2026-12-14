using System.Text.Json;
using Avalonia;
using CAP.Avalonia.Services.AgentBridge.Tools.Session;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Analysis;
using CAP_Core.Components.Core;
using Shouldly;
using UnitTests.UI;

namespace UnitTests.Routing;

/// <summary>
/// Checks that the design-check findings stay unchanged across a group-edit journey and, only
/// when <c>CAP_UPDATE_PR_MEDIA=1</c>, writes a screenshot and a JSON report per stage to
/// <c>docs/pr-media/issue-1806</c>. Ordinary runs write no files.
/// </summary>
internal sealed class GroupEditJourneyEvidence(DesignCanvasViewModel canvas)
{
    private static readonly bool WriteMedia =
        Environment.GetEnvironmentVariable(ScreenshotArtifacts.UpdatePrMediaVariable) == "1";
    private readonly string _directory = ScreenshotArtifacts.ResolvePrMediaDirectory("issue-1806");
    private readonly Rect _region = ScreenshotTool.DesignRegion(canvas);
    private string[]? _baselineIssues;

    internal void Capture(string stage)
    {
        SaveImage(stage, _region);
        var components = canvas.Components.Select(c => c.Component).ToArray();
        var issues = new DesignValidator().Validate(canvas.ConnectionManager.Connections,
            components.OfType<ComponentGroup>(), components.Where(c => c is not ComponentGroup));
        var issueKeys = issues.Select(i => $"{i.Type}/{i.Connection?.Id}/" +
            (i.Type == DesignIssueType.UnconnectedPin ? i.Description.Split(" at (")[0] : i.Description))
            .Order().ToArray();
        _baselineIssues ??= issueKeys;
        issueKeys.ShouldBe(_baselineIssues, $"DRC findings after {stage}");
        if (!WriteMedia) return;
        var report = new
        {
            Stage = stage,
            Groups = components.OfType<ComponentGroup>().Select(g => new
                { g.Id, g.GroupName, g.PhysicalX, g.PhysicalY }).ToArray(),
            Routes = canvas.ConnectionManager.Connections.Select(c => new
            {
                c.Id, Style = c.Type.ToString(), c.IsRouteFrozen,
                MatchesPins = c.FrozenPathStillMatchesPins(),
                ComponentCollision = c.RoutedPath != null && canvas.Router.IsPathBlockedByComponents(
                    c.RoutedPath.Segments, new[] { c.StartPin, c.EndPin })
            }).ToArray(),
            Blocked = canvas.ConnectionManager.Connections.Where(c => c.IsBlockedFallback)
                .Select(c => new { c.Id, Reason = c.FailureReason.ToString() }).ToArray(),
            Issues = issues.Select(i => new { Type = i.Type.ToString(), Wire = i.Connection?.Id, i.X, i.Y, i.Description }).ToArray(),
            Geometry = GroupEditGeometrySnapshot.Capture(canvas)
        };
        ScreenshotArtifacts.WriteText(Path.Combine(_directory, stage + ".json"),
            JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    }

    internal void CaptureCorridor(Guid id)
    {
        var wire = canvas.ConnectionManager.Connections.Single(c => c.Id == id);
        var a = wire.StartPin.GetAbsolutePosition();
        var b = wire.EndPin.GetAbsolutePosition();
        SaveImage("straight-corridor", new Rect(Math.Min(a.x, b.x) - 40, Math.Min(a.y, b.y) - 60,
            Math.Abs(a.x - b.x) + 80, Math.Abs(a.y - b.y) + 120));
    }

    private void SaveImage(string name, Rect region)
    {
        if (!WriteMedia) return;
        Directory.CreateDirectory(_directory);
        var (png, _, _) = new CanvasSnapshotRenderer(() => null).Render(canvas, region, 2000);
        ScreenshotArtifacts.WriteBytes(Path.Combine(_directory, name + ".png"), png);
    }
}
