using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.DesignText;

/// <summary>
/// Read-only code generators of the pane. Each runs on the UI thread: the exporters walk the live
/// design view models, which only the UI thread may read consistently while it also edits them.
/// </summary>
/// <param name="GdsFactory">Exports the design as a gdsfactory script.</param>
/// <param name="Nazca">Exports the design as a Nazca script.</param>
/// <param name="CheckDesignAsync">Design checks after an apply (waits for routing); null skips them.</param>
/// <param name="DesignSize">Parts plus wires of the design; null treats every design as small.</param>
public sealed record DesignTextGenerators(
    Func<string> GdsFactory,
    Func<string> Nazca,
    Func<Task<IReadOnlyList<string>>>? CheckDesignAsync = null,
    Func<int>? DesignSize = null);

public partial class DesignTextPaneViewModel
{
    /// <summary>UI-thread budget of one automatic export.</summary>
    public static readonly TimeSpan ExportBudget = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Consecutive exports over budget that pause a tab. One is not enough: the first export of
    /// a session also pays for loading and compiling the exporter.
    /// </summary>
    public const int OverrunsToPause = 2;

    /// <summary>Parts plus wires above which the tabs are not exported automatically at all.</summary>
    public const int AutoExportSizeLimit = 1500;

    private readonly DesignTextGenerators _generators;
    private readonly Debouncer _designDebounce = new();
    private int _gdsFactoryOverruns;
    private int _nazcaOverruns;

    /// <summary>Pause after the last design change before the pane regenerates.</summary>
    public TimeSpan DesignChangeDelay { get; set; } = TimeSpan.FromMilliseconds(300);

    [ObservableProperty] private string _gdsFactoryText = "";
    [ObservableProperty] private string _nazcaText = "";

    /// <summary>True while the selected generated tab only updates on Refresh (large design).</summary>
    [ObservableProperty] private bool _isExportPaused;

    /// <summary>Regenerates the selected read-only tab now (no debounce, also when paused); completes when it is shown.</summary>
    public Task RegenerateCodeNowAsync()
    {
        RefreshCode();
        return Task.CompletedTask;
    }

    /// <summary>Exports the selected generated tab now, also while automatic export is paused.</summary>
    [RelayCommand]
    private void RefreshCode()
    {
        if (IsOpen && SelectedTabIndex != YamlTab)
            Export(SelectedTabIndex);
    }

    private Task ScheduleDesignRefresh() => _designDebounce.Schedule(DesignChangeDelay, token =>
    {
        RefreshYamlFromDesign();
        return RegenerateCodeAsync(token);
    });

    /// <summary>
    /// Exports the selected read-only tab on the UI thread, where the design cannot change
    /// mid-read. Design changes are debounced, so a burst of edits costs one export; only the
    /// visible tab is exported. A design above <see cref="AutoExportSizeLimit"/>, or a tab whose
    /// exports keep overrunning <see cref="ExportBudget"/>, is left to the Refresh button instead.
    /// </summary>
    private Task RegenerateCodeAsync(CancellationToken token)
    {
        if (!IsOpen || SelectedTabIndex == YamlTab || token.IsCancellationRequested)
            return Task.CompletedTask;
        UpdateExportPaused();
        if (!IsExportPaused)
            Export(SelectedTabIndex);
        return Task.CompletedTask;
    }

    private void Export(int tab)
    {
        var clock = Stopwatch.StartNew();
        if (tab == GdsFactoryTab)
            GdsFactoryText = RunExport(_generators.GdsFactory);
        else
            NazcaText = RunExport(_generators.Nazca);
        var overran = clock.Elapsed > ExportBudget;
        if (tab == GdsFactoryTab)
            _gdsFactoryOverruns = overran ? _gdsFactoryOverruns + 1 : 0;
        else
            _nazcaOverruns = overran ? _nazcaOverruns + 1 : 0;
        UpdateExportPaused();
    }

    private void UpdateExportPaused()
    {
        var overruns = SelectedTabIndex == GdsFactoryTab ? _gdsFactoryOverruns : SelectedTabIndex == NazcaTab ? _nazcaOverruns : 0;
        var slowTab = overruns >= OverrunsToPause;
        IsExportPaused = SelectedTabIndex != YamlTab
            && (slowTab || (_generators.DesignSize?.Invoke() ?? 0) > AutoExportSizeLimit);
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
