using CommunityToolkit.Mvvm.ComponentModel;

namespace CAP.Avalonia.ViewModels.DesignText;

/// <summary>
/// Read-only code generators of the pane. Each runs on the UI thread: the exporters walk the live
/// design view models, which only the UI thread may read consistently while it also edits them.
/// </summary>
/// <param name="GdsFactory">Exports the design as a gdsfactory script.</param>
/// <param name="Nazca">Exports the design as a Nazca script.</param>
/// <param name="CheckDesignAsync">Design checks after an apply (waits for routing); null skips them.</param>
public sealed record DesignTextGenerators(
    Func<string> GdsFactory,
    Func<string> Nazca,
    Func<Task<IReadOnlyList<string>>>? CheckDesignAsync = null);

public partial class DesignTextPaneViewModel
{
    private readonly DesignTextGenerators _generators;
    private readonly Debouncer _designDebounce = new();

    /// <summary>Pause after the last design change before the pane regenerates.</summary>
    public TimeSpan DesignChangeDelay { get; set; } = TimeSpan.FromMilliseconds(300);

    [ObservableProperty] private string _gdsFactoryText = "";
    [ObservableProperty] private string _nazcaText = "";

    /// <summary>Regenerates the selected read-only tab now (no debounce); completes when it is shown.</summary>
    public Task RegenerateCodeNowAsync() => RegenerateCodeAsync(CancellationToken.None);

    private Task ScheduleDesignRefresh() => _designDebounce.Schedule(DesignChangeDelay, token =>
    {
        RefreshYamlFromDesign();
        return RegenerateCodeAsync(token);
    });

    /// <summary>
    /// Exports the selected read-only tab on the UI thread, where the design cannot change
    /// mid-read. Design changes are debounced, so a burst of edits costs one export; only the
    /// visible tab is exported.
    /// </summary>
    private Task RegenerateCodeAsync(CancellationToken token)
    {
        if (!IsOpen || SelectedTabIndex == YamlTab || token.IsCancellationRequested)
            return Task.CompletedTask;
        if (SelectedTabIndex == GdsFactoryTab)
            GdsFactoryText = RunExport(_generators.GdsFactory);
        else
            NazcaText = RunExport(_generators.Nazca);
        return Task.CompletedTask;
    }

    /// <summary>An exporter that fails (unsupported part, missing PDK data) shows why as a comment.</summary>
    private static string RunExport(Func<string> export)
    {
        try
        {
            return export();
        }
        catch (Exception ex)
        {
            return "# " + Translate("DesignText.GenerationFailed") + "\n# " + ex.Message.Replace('\n', ' ') + "\n";
        }
    }

    /// <summary>Runs the design checks once routing settled and lists the findings as warnings.</summary>
    private async Task CheckDesignAfterApplyAsync()
    {
        if (_generators.CheckDesignAsync is not { } check)
            return;
        var findings = await check();
        if (findings.Count == 0)
            return;
        Diagnostics = Diagnostics
            .Concat(findings.Select(f => new Services.PinGeometry.EditorDiagnostic(
                Format("DesignText.Warning.DesignCheck", f), null, false)))
            .ToList();
        StatusText = Format("DesignText.Status.AppliedWithFindings", findings.Count);
    }
}
