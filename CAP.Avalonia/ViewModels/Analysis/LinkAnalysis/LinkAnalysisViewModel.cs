using System.Collections.ObjectModel;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Lifetime;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Analysis.LinkAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.Analysis.LinkAnalysis;

/// <summary>
/// Link tab of the analysis dock: does the optical interconnect close, at what BER, with
/// which launch power and at how many pJ/bit? Runs the CW simulation and the analytic link
/// evaluation off the UI thread with a busy state; the run is cancellable.
/// </summary>
public partial class LinkAnalysisViewModel : ObservableObject, IAsyncDisposable
{
    private const double BitsPerGigabit = 1e9;
    private const double PercentPerUnit = 100;
    private const double JoulesPerPicojoule = 1e-12;
    private const double WattsPerMilliwatt = 1e-3;
    private const double RelativeTolerance = 1e-9;
    private const string CustomSource = "custom";

    [ObservableProperty] private double _bitRateGbps = LinkAssumptions.DefaultBitRateHz / BitsPerGigabit;
    [ObservableProperty] private int _targetBerExponent = (int)Math.Round(Math.Log10(LinkAssumptions.DefaultTargetBer));
    [ObservableProperty] private double _requiredMarginDb = LinkAssumptions.DefaultRequiredMarginDb;
    [ObservableProperty] private double _wallPlugEfficiencyPercent = LinkAssumptions.DefaultLaserWallPlugEfficiency * PercentPerUnit;
    [ObservableProperty] private double _modulatorEnergyPj = LinkAssumptions.DefaultModulatorDriveEnergyPerBitJoules / JoulesPerPicojoule;
    [ObservableProperty] private double _receiverPowerMw = LinkAssumptions.DefaultReceiverPowerWatts / WattsPerMilliwatt;
    [ObservableProperty] private double _extinctionRatioDb = LinkAssumptions.DefaultExtinctionRatioDb;
    [ObservableProperty] private string _extinctionText = "";
    [ObservableProperty] private bool _isRunning;
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private string _summaryText = "";
    [ObservableProperty] private string _verdictText = "";
    [ObservableProperty] private bool _isPassing;
    [ObservableProperty] private string _requiredLaunchText = "";
    [ObservableProperty] private string _laserText = "";
    [ObservableProperty] private string _eyeText = "";
    [ObservableProperty] private string _notesText = "";

    /// <summary>One row per receiver.</summary>
    public ObservableCollection<LinkReceiverRow> Rows { get; } = new();

    /// <summary>Energy-per-bit contributions of the weakest link.</summary>
    public ObservableCollection<LinkEnergyLine> EnergyLines { get; } = new();

    /// <summary>The last completed report (null before the first run).</summary>
    public LinkAnalysisReport? LastReport { get; private set; }

    /// <summary>True once a completed report is shown.</summary>
    public bool HasResult => LastReport != null;

    /// <summary>Supplies the last transient eye result (Eye/BER tab), combined when its bit rate matches.</summary>
    public Func<MeasuredEye?>? EyeProvider { get; set; }

    private readonly LinkAnalysisRunner _runner;
    private readonly CAP_Core.ErrorConsoleService? _errorConsole;
    private readonly TransientPanelLifetime _lifetime = new();
    private Task? _retirement;

    /// <summary>Creates the tab view model.</summary>
    /// <param name="simulation">Simulation service; a private instance when null (tests).</param>
    /// <param name="errorConsole">Optional error log.</param>
    /// <param name="applicationWork">Optional application shutdown coordinator.</param>
    public LinkAnalysisViewModel(SimulationService? simulation = null, CAP_Core.ErrorConsoleService? errorConsole = null,
        ApplicationWorkCoordinator? applicationWork = null)
    {
        _runner = new LinkAnalysisRunner(simulation ?? new SimulationService());
        _errorConsole = errorConsole;
        _lifetime.RegisterWith(applicationWork, StopAsync);
    }

    /// <summary>Attaches the tab to the active design canvas and clears stale results.</summary>
    public void Configure(DesignCanvasViewModel? canvas)
    {
        if (_lifetime.IsStopping) return;
        _lifetime.Configure(canvas);
        Publish(null);
        StatusText = "";
    }

    /// <summary>Stops running work before the application closes.</summary>
    public Task StopAsync() => _retirement ??= RetireAsync();

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => new(StopAsync());

    private async Task RetireAsync()
    {
        try { await _lifetime.StopAsync(); }
        finally { EyeProvider = null; }
    }

    /// <summary>
    /// Builds the assumptions from the tab's inputs; edited energy values and an edited
    /// extinction ratio are labelled <c>custom</c>, untouched defaults stay <c>generic</c>.
    /// </summary>
    public LinkAssumptions BuildAssumptions()
    {
        var defaults = new LinkAssumptions();
        var assumptions = new LinkAssumptions(BitRateGbps * BitsPerGigabit, Math.Pow(10, TargetBerExponent),
            RequiredMarginDb, WallPlugEfficiencyPercent / PercentPerUnit, ModulatorEnergyPj * JoulesPerPicojoule,
            ReceiverPowerMw * WattsPerMilliwatt, LinkAssumptions.GenericSource, ExtinctionRatioDb);
        bool edited = !IsClose(assumptions.LaserWallPlugEfficiency, defaults.LaserWallPlugEfficiency)
            || !IsClose(assumptions.ModulatorDriveEnergyPerBitJoules, defaults.ModulatorDriveEnergyPerBitJoules)
            || !IsClose(assumptions.ReceiverPowerWatts, defaults.ReceiverPowerWatts);
        if (edited) assumptions = assumptions with { EnergySource = CustomSource };
        return IsClose(ExtinctionRatioDb, defaults.ExtinctionRatioDb) ? assumptions
            : assumptions with { ExtinctionRatioSource = CustomSource };
    }

    private static bool IsClose(double a, double b) => Math.Abs(a - b) <= RelativeTolerance * Math.Abs(b);

    /// <summary>Runs the link analysis on the current design.</summary>
    [RelayCommand]
    private Task RunLinkAnalysis() => _lifetime.RunAsync(RunCoreAsync);

    /// <summary>Cancels a running link analysis.</summary>
    [RelayCommand]
    private void CancelLinkAnalysis()
    {
        if (_lifetime.Cancel()) StatusText = Text("LinkAnalysis.Cancelled");
    }

    private async Task RunCoreAsync(CancellationToken stop)
    {
        var canvas = _lifetime.Canvas;
        if (canvas == null || canvas.Components.Count == 0)
        {
            StatusText = Text("Analysis.Common.NoCircuit");
            return;
        }
        if (IsRunning || !TryBuildAssumptions(out var assumptions)) return;
        AnalysisSweepOperation? operation = null;
        try
        {
            operation = _lifetime.Begin(stop);
            IsRunning = true;
            StatusText = Text("LinkAnalysis.Running");
            var outcome = await _runner.RunAsync(canvas, assumptions, EyeProvider?.Invoke(), operation, operation.Token);
            operation.ThrowIfObsolete();
            Publish(outcome.Report);
            StatusText = outcome.Error ?? Text("LinkAnalysis.Done");
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            if (operation?.CanPublish != true) return;
            _errorConsole?.LogError($"Link analysis failed: {error.Message}", error);
            StatusText = string.Format(Text("Analysis.Common.Failed"), error.Message);
        }
        finally
        {
            try { IsRunning = false; }
            finally { await _lifetime.EndAsync(operation); }
        }
    }

    private bool TryBuildAssumptions(out LinkAssumptions assumptions)
    {
        assumptions = BuildAssumptions();
        try
        {
            assumptions.Validate();
            return true;
        }
        catch (ArgumentException error)
        {
            StatusText = string.Format(Text("Analysis.Common.Failed"), error.Message);
            return false;
        }
    }

    private void Publish(LinkAnalysisReport? report)
    {
        LastReport = report;
        Rows.Clear();
        EnergyLines.Clear();
        if (report != null)
        {
            foreach (var row in LinkReportFormatter.Rows(report)) Rows.Add(row);
            foreach (var line in LinkReportFormatter.Energy(report)) EnergyLines.Add(line);
        }
        SummaryText = report == null ? "" : LinkReportFormatter.Summary(report);
        VerdictText = report == null ? "" : LinkReportFormatter.Verdict(report);
        IsPassing = report?.Passes == true;
        RequiredLaunchText = report == null ? "" : LinkReportFormatter.RequiredLaunch(report);
        ExtinctionText = report == null ? "" : LinkReportFormatter.Extinction(report);
        LaserText = report == null ? "" : LinkReportFormatter.Lasers(report);
        EyeText = report == null ? "" : LinkReportFormatter.Eye(report);
        NotesText = report == null ? "" : LinkReportFormatter.Notes(report);
        OnPropertyChanged(nameof(HasResult));
    }

    private static string Text(string key) => LocalizationService.Instance.Translate(key);
}
