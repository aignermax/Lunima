using System.Globalization;
using System.Text.Json;
using Avalonia.Threading;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Analysis.FabCheck;
using CAP.Avalonia.Services.Lifetime;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport;
using CAP_Core.Components.Core;
using CAP_Core.Documents;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.Analysis.FabCheck;

/// <summary>
/// Runs and exports the revision-bound cascade check: whether 0 and 1 stay distinguishable at every
/// gate output of a passive logic design, presented as a plain-language verdict, a margin-over-depth
/// chart and exact per-output values.
/// </summary>
public partial class FabCheckViewModel : ObservableObject, IAsyncDisposable
{
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(ExportCommand))] private IFileDialogService? _fileDialogService;
    private readonly IFabCheckRunner _runner;
    private readonly ShellWorkScope _work = new();
    private DesignCanvasViewModel? _canvas;
    private CancellationTokenSource? _active;
    private long _version;
    private FabCheckResult? _result;
    private DocumentRevisionStamp? _revision;
    private string _statusKey = "Ready";
    private string _statusDetail = "";
    private string? _exportStatusKey;

    [ObservableProperty] private string _wavelength = "1550";
    [ObservableProperty] private string _inputPower = "1";
    [ObservableProperty] private string _biasPower = "1";
    [ObservableProperty] private string _referencePower = "1";
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(RunCommand))] private bool _isBusy;
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(ExportCommand))] private bool _hasResult;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _exportStatus = "";
    [ObservableProperty] private bool _isProblem;
    [ObservableProperty] private FabCheckVerdict? _verdict;
    [ObservableProperty] private MarginDepthChartModel? _chart;
    [ObservableProperty] private FabCheckMarginRow? _selectedRow;
    [ObservableProperty] private string _assumptions = "";
    [ObservableProperty] private IReadOnlyList<FabCheckMarginRow> _rows = [];

    /// <summary>Creates the dock model with substitutable computation and file selection.</summary>
    public FabCheckViewModel(IFileDialogService? files = null, IFabCheckRunner? runner = null,
        ApplicationWorkCoordinator? applicationWork = null)
    {
        _fileDialogService = files;
        _runner = runner ?? new FabCheckRunner();
        _work.RegisterWith(applicationWork, StopAsync);
        LocalizationService.Instance.PropertyChanged += LanguageChanged;
        SetStatus("Ready");
    }

    /// <summary>The complete current JSON, identical to the tool payload.</summary>
    public string? ReportJson => IsCurrent ? _result?.Json : null;
    private bool IsCurrent => _revision is { } revision && _canvas?.Document.IsCurrentRevision(revision) == true;
    private static string Text(string key) => LocalizationService.Instance.Translate("FabCheck." + key);

    /// <summary>Rebinds the dock to the active editor and retires old results.</summary>
    public void Configure(DesignCanvasViewModel canvas)
    {
        if (_canvas != null) _canvas.Document.RevisionChanged -= DocumentChanged;
        Invalidate();
        _canvas = canvas;
        canvas.Document.RevisionChanged += DocumentChanged;
        RunCommand.NotifyCanExecuteChanged();
    }

    private void DocumentChanged(object? sender, EventArgs args)
    {
        if (Dispatcher.UIThread.CheckAccess()) Invalidate();
        else Dispatcher.UIThread.Post(() => { if (ReferenceEquals(sender, _canvas?.Document)) Invalidate(); });
    }

    partial void OnWavelengthChanged(string value) => Invalidate();
    partial void OnInputPowerChanged(string value) => Invalidate();
    partial void OnBiasPowerChanged(string value) => Invalidate();
    partial void OnReferencePowerChanged(string value) => Invalidate();

    private void Invalidate()
    {
        _version++;
        _active?.Cancel();
        _result = null;
        _revision = null;
        HasResult = false;
        Verdict = null;
        Chart = null;
        Assumptions = "";
        ExportStatus = "";
        _exportStatusKey = null;
        SelectedRow = null;
        Rows = [];
        SetStatus("Ready");
        OnPropertyChanged(nameof(ReportJson));
    }

    private bool CanRun() => _canvas != null && !IsBusy && !_work.IsStopping;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task Run() => _work.RunAsync(RunAsync);

    private async Task RunAsync(CancellationToken stop)
    {
        if (_canvas is not { } canvas) return;
        Invalidate();
        var version = _version;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(stop);
        _active = cancellation;
        IsBusy = true;
        SetStatus("Busy");
        try
        {
            JsonElement arguments;
            int wavelength;
            try
            {
                arguments = Arguments();
                wavelength = FabCheckRunner.Validate(arguments);
            }
            catch (ArgumentException) { SetStatus("Invalid"); return; }
            await using var operation = canvas.Document.CaptureOperation(cancellation.Token);
            var revision = canvas.Document.CaptureRevision();
            var snapshot = PassiveLogicReportSnapshot.Capture(canvas.Components.Select(c => c.Component).ToArray(),
                canvas.ConnectionManager.Connections.ToArray(), wavelength, operation.CancellationToken);
            var result = await _runner.RunAsync(snapshot, arguments, operation.CancellationToken);
            if (version != _version || _work.IsStopping) return;
            operation.TryPublish(() => Publish(result, revision));
        }
        catch (OperationCanceledException) { if (version == _version) SetStatus("Cancelled"); }
        catch (ArgumentException ex) { if (version == _version) SetStatus("DesignInvalid", ex.Message); }
        catch (NotSupportedException ex)
        {
            if (version == _version) SetStatus(ex.Message.Contains("Registers", StringComparison.OrdinalIgnoreCase)
                ? "Registers" : ex.Message.Contains("nonlinear", StringComparison.OrdinalIgnoreCase) ? "Nonlinear" : "Unsupported");
        }
        catch (Exception ex)
        {
            if (version == _version) SetStatus("Failed", ex.Message);
        }
        finally
        {
            if (ReferenceEquals(_active, cancellation)) _active = null;
            IsBusy = false;
        }
    }

    private JsonElement Arguments()
    {
        double Number(string value)
        {
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out var number)
                || !double.IsFinite(number)) throw new ArgumentException();
            return number;
        }
        return JsonSerializer.SerializeToElement(new
        {
            wavelength_nm = Number(Wavelength), input_power_mw = Number(InputPower),
            bias_power_mw = Number(BiasPower), reference_power_mw = Number(ReferencePower)
        });
    }

    private void Publish(FabCheckResult result, DocumentRevisionStamp revision)
    {
        _result = result;
        _revision = revision;
        var report = result.Report;
        SetStatus(report.FirstFailureDepth == null ? "Pass" : "Fail");
        Verdict = FabCheckVerdict.From(report);
        Chart = MarginDepthChartModel.From(report);
        Assumptions = FabCheckPresentation.Assumptions(result.Json);
        Rows = report.Outputs.Select(FabCheckMarginRow.From).OrderBy(row => row.Depth).ToArray();
        HasResult = true;
        OnPropertyChanged(nameof(ReportJson));
    }

    partial void OnSelectedRowChanged(FabCheckMarginRow? value)
    {
        if (value == null || _canvas is not { } canvas) return;
        var topLevelGroup = value.GateId.Split('/')[0];
        var gate = canvas.Components.FirstOrDefault(c => c.Component is ComponentGroup group && group.GroupName == topLevelGroup);
        if (gate != null) canvas.SelectedComponent = gate;
    }

    [RelayCommand]
    private void SelectOutput(string output) => SelectedRow = Rows.FirstOrDefault(row => row.Output == output);

    [RelayCommand]
    private void Cancel()
    {
        Invalidate();
        SetStatus("Cancelled");
    }

    private bool CanExport() => HasResult && IsCurrent && FileDialogService != null;

    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task Export() => _work.RunAsync(async stop =>
    {
        var version = _version;
        var json = ReportJson;
        if (json == null || FileDialogService is not { } files) return;
        try
        {
            var path = await files.ShowSaveFileDialogAsync(Text("Export"), "json", "JSON|*.json");
            if (path == null || version != _version || !IsCurrent || stop.IsCancellationRequested) return;
            await File.WriteAllTextAsync(path, json, stop);
            if (version == _version && IsCurrent) ExportStatus = Text(_exportStatusKey = "Exported");
        }
        catch (OperationCanceledException) { }
        catch (Exception) { if (version == _version) ExportStatus = Text(_exportStatusKey = "ExportFailed"); }
    });

    private void SetStatus(string key, string detail = "")
    {
        _statusKey = key;
        _statusDetail = detail;
        IsProblem = key is "Invalid" or "DesignInvalid" or "Unsupported" or "Registers" or "Nonlinear" or "Failed";
        Status = Text(key) + (detail.Length == 0 ? "" : "\n" + detail);
    }

    private void LanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName != nameof(LocalizationService.ActiveLanguageCode)) return;
        var key = _statusKey;
        var detail = _statusDetail;
        if (_result is { } result && _revision is { } revision && IsCurrent) Publish(result, revision);
        SetStatus(key, detail);
        if (_exportStatusKey != null) ExportStatus = Text(_exportStatusKey);
    }

    /// <summary>Stops owned work and detaches the document observer.</summary>
    public Task StopAsync()
    {
        LocalizationService.Instance.PropertyChanged -= LanguageChanged;
        if (_canvas != null) _canvas.Document.RevisionChanged -= DocumentChanged;
        Invalidate();
        return _work.StopAsync();
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => new(StopAsync());
}
