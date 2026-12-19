using System.Globalization;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.Services.PinGeometry;
using CAP_Core.DesignText;
using CAP_Core.Preferences;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Threading;

namespace CAP.Avalonia.ViewModels.DesignText;

/// <summary>
/// The code pane beside the canvas: an editable design-text (YAML) tab that applies to the
/// canvas as one undo step, and read-only gdsfactory and Nazca tabs regenerated (debounced)
/// from the existing exporters. Canvas edits rewrite the text unless the user has
/// unapplied edits; then a "design changed" bar offers to reload.
/// </summary>
public partial class DesignTextPaneViewModel : ObservableObject, IDisposable
{
    /// <summary>Tab index of the editable design text.</summary>
    public const int YamlTab = 0;
    /// <summary>Tab index of the read-only gdsfactory script.</summary>
    public const int GdsFactoryTab = 1;
    /// <summary>Tab index of the read-only Nazca script.</summary>
    public const int NazcaTab = 2;

    private readonly DesignTextApplier _applier;
    private readonly IDesignTextPanePreferences? _preferences;
    private readonly Debouncer _checkDebounce = new();
    private string _lastGeneratedYaml = "";
    private string? _appliedText;
    private bool _settingFromDesign;

    /// <summary>Pause after the last keystroke before the text is checked (and auto-applied).</summary>
    public TimeSpan TypingDelay { get; set; } = TimeSpan.FromMilliseconds(500);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDocked), nameof(CanEnterFullScreen), nameof(CanOpenWindow))]
    private bool _isOpen;
    [ObservableProperty] private double _paneWidth = DefaultPaneWidth;
    [ObservableProperty] private int _selectedTabIndex;
    [ObservableProperty] private string _yamlText = "";
    [ObservableProperty] private bool _hasUnappliedEdits;
    [ObservableProperty] private bool _isDesignChangedBannerVisible;
    [ObservableProperty] private bool _autoApply;
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private IReadOnlyList<EditorDiagnostic> _diagnostics = Array.Empty<EditorDiagnostic>();

    /// <summary>Creates the pane.</summary>
    /// <param name="applier">Generates and applies the design text.</param>
    /// <param name="generators">Read-only code generators (gdsfactory, Nazca).</param>
    /// <param name="preferences">Persists open state and width; null keeps them in memory.</param>
    public DesignTextPaneViewModel(DesignTextApplier applier, DesignTextGenerators generators,
        IDesignTextPanePreferences? preferences = null)
    {
        _applier = applier;
        _generators = generators;
        _preferences = preferences;
        if (preferences != null)
        {
            _paneWidth = preferences.GetDesignTextPaneWidth();
            _isOpen = preferences.GetDesignTextPaneOpen();
        }
    }

    /// <summary>Called after the design changed; refreshes the open pane once changes pause.</summary>
    public void NotifyDesignChanged()
    {
        // The refresh reads the live design, so it is scheduled from (and runs on) the UI thread.
        // The queued call holds the pane only weakly, so a disposed shell is not kept alive by it.
        if (!Dispatcher.UIThread.CheckAccess())
        {
            var pane = new WeakReference<DesignTextPaneViewModel>(this);
            Dispatcher.UIThread.Post(() =>
            {
                if (pane.TryGetTarget(out var target))
                    target.NotifyDesignChanged();
            });
            return;
        }
        if (IsOpen)
            _ = ScheduleDesignRefresh();
    }

    /// <summary>Opens or closes the pane (toolbar button, Ctrl+Shift+Y).</summary>
    [RelayCommand]
    private void Toggle() => IsOpen = !IsOpen;

    /// <summary>Closes the pane.</summary>
    [RelayCommand]
    private void Close() => IsOpen = false;

    /// <summary>Applies the edited design text to the canvas as one undo step (Ctrl+Enter).</summary>
    [RelayCommand]
    public void Apply() => Apply(keepText: false);

    /// <summary>
    /// Applies the text. A manual apply shows the design's own text afterwards; an auto-apply
    /// keeps what the user typed (comments, layout) and only marks it as in sync.
    /// </summary>
    private void Apply(bool keepText)
    {
        _checkDebounce.Cancel();
        var typed = YamlText;
        var result = _applier.Apply(typed);
        if (result.HasErrors)
        {
            ShowDiagnostics(result.Diagnostics);
            StatusText = Format("DesignText.Status.NotApplied", result.Diagnostics.Count(d => d.IsError));
            return;
        }
        if (!result.Applied)
        {
            StatusText = Translate("DesignText.Status.NothingToApply");
            return;
        }
        if (keepText)
            MarkInSync(typed);
        else
            ReloadFromDesign();
        ShowDiagnostics(result.Diagnostics);
        StatusText = Format("DesignText.Status.Applied", result.EditCount);
        _ = CheckDesignAfterApplyAsync();
    }

    /// <summary>Discards unapplied edits and shows the design as it is now.</summary>
    [RelayCommand]
    private void ReloadText()
    {
        ReloadFromDesign();
        ShowDiagnostics(Array.Empty<DesignTextDiagnostic>());
        StatusText = "";
    }

    /// <summary>Hides the "design changed" bar and keeps the user's edits.</summary>
    [RelayCommand]
    private void KeepEditing() => IsDesignChangedBannerVisible = false;

    partial void OnIsOpenChanged(bool value)
    {
        _preferences?.SetDesignTextPaneOpen(value);
        if (value)
        {
            RefreshYamlFromDesign();
            _ = RegenerateCodeAsync(CancellationToken.None);
            return;
        }
        IsFullScreen = false;
        IsDetached = false;
        _checkDebounce.Cancel();
        _designDebounce.Cancel();
    }

    partial void OnPaneWidthChanged(double value) => _preferences?.SetDesignTextPaneWidth(value);

    partial void OnSelectedTabIndexChanged(int value) => _ = RegenerateCodeAsync(CancellationToken.None);

    partial void OnYamlTextChanged(string value)
    {
        if (_settingFromDesign)
            return;
        HasUnappliedEdits = value != _lastGeneratedYaml && value != _appliedText;
        _ = _checkDebounce.Schedule(TypingDelay, _ => { CheckTyped(); return Task.CompletedTask; });
    }

    /// <summary>Checks the typed text without applying; with auto-apply on, applies a valid edit.</summary>
    private void CheckTyped()
    {
        var result = _applier.Check(YamlText);
        ShowDiagnostics(result.Diagnostics);
        if (result.HasErrors)
            StatusText = Format("DesignText.Status.Problems", result.Diagnostics.Count);
        else if (result.EditCount == 0)
            StatusText = Translate("DesignText.Status.InSync");
        else if (AutoApply)
            Apply(keepText: true);
        else
            StatusText = Format("DesignText.Status.Pending", result.EditCount);
    }

    /// <summary>Regenerates the design text; keeps the user's unapplied edits and raises the bar instead.</summary>
    private void RefreshYamlFromDesign()
    {
        var text = _applier.Generate();
        if (text == _lastGeneratedYaml)
            return;
        _appliedText = null;
        if (HasUnappliedEdits)
        {
            IsDesignChangedBannerVisible = true;
            return;
        }
        SetYamlFromDesign(text);
    }

    private void ReloadFromDesign() => SetYamlFromDesign(_applier.Generate());

    /// <summary>The typed text now describes the design: remember both without replacing the text.</summary>
    private void MarkInSync(string typed)
    {
        _lastGeneratedYaml = _applier.Generate();
        _appliedText = typed;
        HasUnappliedEdits = YamlText != typed && YamlText != _lastGeneratedYaml;
        IsDesignChangedBannerVisible = false;
    }

    private void SetYamlFromDesign(string text)
    {
        _settingFromDesign = true;
        try
        {
            _lastGeneratedYaml = text;
            _appliedText = null;
            YamlText = text;
            HasUnappliedEdits = false;
            IsDesignChangedBannerVisible = false;
        }
        finally
        {
            _settingFromDesign = false;
        }
    }

    private void ShowDiagnostics(IEnumerable<DesignTextDiagnostic> diagnostics) =>
        Diagnostics = diagnostics
            .Select(d => new EditorDiagnostic(Describe(d), d.IsError && d.Line > 0 ? d.Line : null, d.IsError))
            .ToList();

    private static string Describe(DesignTextDiagnostic diagnostic)
    {
        var message = diagnostic.Format(Translate(diagnostic.MessageKey));
        return diagnostic.Line > 0 && diagnostic.IsError ? Format("DesignText.LinePrefix", diagnostic.Line, message) : message;
    }

    private static string Translate(string key) => LocalizationService.Instance.Translate(key);

    private static string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Translate(key), args);

    /// <inheritdoc/>
    public void Dispose()
    {
        _checkDebounce.Dispose();
        _designDebounce.Dispose();
    }
}
