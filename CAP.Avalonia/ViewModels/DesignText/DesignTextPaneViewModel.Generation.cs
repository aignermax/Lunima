using CommunityToolkit.Mvvm.ComponentModel;

namespace CAP.Avalonia.ViewModels.DesignText;

/// <summary>
/// Read-only code generators of the pane. Each <c>Prepare*</c> runs on the UI thread and captures
/// what the exporter needs (library snapshot, process settings); the returned function does the
/// actual export and runs on a thread-pool thread.
/// </summary>
/// <param name="PrepareGdsFactory">Prepares a gdsfactory export of the design.</param>
/// <param name="PrepareNazca">Prepares a Nazca export of the design.</param>
/// <param name="CheckDesignAsync">Design checks after an apply (waits for routing); null skips them.</param>
public sealed record DesignTextGenerators(
    Func<Func<string>> PrepareGdsFactory,
    Func<Func<string>> PrepareNazca,
    Func<Task<IReadOnlyList<string>>>? CheckDesignAsync = null);

public partial class DesignTextPaneViewModel
{
    /// <summary>Attempts per export: the exporters read the live design, which may change mid-read.</summary>
    private const int GenerationAttempts = 3;

    private readonly DesignTextGenerators _generators;
    private readonly Debouncer _designDebounce = new();
    private CancellationTokenSource? _generation;

    /// <summary>Pause after the last design change before the pane regenerates.</summary>
    public TimeSpan DesignChangeDelay { get; set; } = TimeSpan.FromMilliseconds(300);

    [ObservableProperty] private string _gdsFactoryText = "";
    [ObservableProperty] private string _nazcaText = "";
    [ObservableProperty] private bool _isGenerating;

    /// <summary>Regenerates the selected read-only tab now (no debounce); completes when it is shown.</summary>
    public Task RegenerateCodeNowAsync() => RegenerateCodeAsync(CancellationToken.None);

    private Task ScheduleDesignRefresh() => _designDebounce.Schedule(DesignChangeDelay, token =>
    {
        RefreshYamlFromDesign();
        return RegenerateCodeAsync(token);
    });

    /// <summary>
    /// Exports the selected read-only tab off the UI thread. A newer request cancels this one;
    /// a cancelled run never overwrites the text a newer run produced.
    /// </summary>
    private async Task RegenerateCodeAsync(CancellationToken outer)
    {
        if (!IsOpen || SelectedTabIndex == YamlTab)
            return;
        _generation?.Cancel();
        var source = CancellationTokenSource.CreateLinkedTokenSource(outer);
        _generation = source;
        var tab = SelectedTabIndex;
        var job = tab == GdsFactoryTab ? _generators.PrepareGdsFactory() : _generators.PrepareNazca();
        IsGenerating = true;
        try
        {
            var text = await Task.Run(() => RunExport(job, source.Token), source.Token);
            if (source.IsCancellationRequested)
                return;
            if (tab == GdsFactoryTab)
                GdsFactoryText = text;
            else
                NazcaText = text;
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer design change or tab switch.
        }
        finally
        {
            if (ReferenceEquals(_generation, source))
                IsGenerating = false;
        }
    }

    private static string RunExport(Func<string> job, CancellationToken token)
    {
        for (var attempt = 1; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                return job();
            }
            catch (InvalidOperationException) when (attempt < GenerationAttempts)
            {
                // The design changed while the exporter enumerated it; read it again.
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return "# " + Translate("DesignText.GenerationFailed") + "\n# " + ex.Message.Replace('\n', ' ') + "\n";
            }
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
