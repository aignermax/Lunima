using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;
using CAP.Avalonia.Controls.Canvas.ComponentPreview;
using CAP.Avalonia.Services.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.Library;

/// <summary>Offers recovery actions without repeating diagnostics from the error console.</summary>
public partial class PreviewFailureHintViewModel : ObservableObject, IDisposable
{
    private readonly GdsPreviewRenderService _previews;
    private readonly Func<IEnumerable<ComponentTemplate>> _templates;
    private readonly Func<ComponentTemplate, bool> _canEdit;
    private readonly Action<ComponentTemplate> _edit;
    private readonly Action _openConsole;
    private readonly Func<Task> _openPython;
    private readonly IDisposable _localization;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    private int _count;

    [ObservableProperty]
    private bool _showPythonEnvironments;

    [ObservableProperty]
    private IReadOnlyList<ComponentTemplate> _editableComponents = Array.Empty<ComponentTemplate>();

    /// <summary>Localized count of failed render identities.</summary>
    public string Summary => string.Format(CultureInfo.CurrentCulture,
        LocalizationService.Instance.Translate("Preview.UnavailableCount"), Count);

    /// <summary>Connects preview state to the existing console, settings and component editor.</summary>
    public PreviewFailureHintViewModel(GdsPreviewRenderService previews,
        Func<IEnumerable<ComponentTemplate>> templates, Func<ComponentTemplate, bool> canEdit,
        Action<ComponentTemplate> edit, Action openConsole, Func<Task> openPython)
    {
        _previews = previews;
        _templates = templates;
        _canEdit = canEdit;
        _edit = edit;
        _openConsole = openConsole;
        _openPython = openPython;
        _previews.PropertyChanged += OnPreviewChanged;
        _localization = LocalizationWeakSubscription.Subscribe(this,
            static (self, _) => self.OnPropertyChanged(nameof(Summary)));
        Refresh();
    }

    private void OnPreviewChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(GdsPreviewRenderService.PreviewFailures)) Refresh();
    }

    private void Refresh()
    {
        Count = _previews.PreviewFailures.Count;
        ShowPythonEnvironments = _previews.PreviewFailures.Values.Any(IsEnvironmentFailure);
        EditableComponents = _previews.PreviewFailures
            .Where(pair => !IsEnvironmentFailure(pair.Value) && IsDefinitionFailure(pair.Value))
            .Select(pair => Resolve(pair.Key)).OfType<ComponentTemplate>().Distinct().ToArray();
    }

    private ComponentTemplate? Resolve(GdsPreviewKey key)
    {
        var matches = _templates().Where(t => TemplateKey(t) == key && _canEdit(t)).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private static GdsPreviewKey TemplateKey(ComponentTemplate template) =>
        GdsPreviewKey.IsGdsFactoryNative(template.GdsFactoryFunction)
            ? new(template.NazcaModuleName, null, null) { GdsFactoryFunction = template.GdsFactoryFunction }
            : new(template.NazcaModuleName, template.NazcaFunctionName, template.NazcaParameters);

    private static bool IsEnvironmentFailure(string error) =>
        error.StartsWith("Could not start Python '", StringComparison.OrdinalIgnoreCase) ||
        error.Equals("Python not found", StringComparison.OrdinalIgnoreCase) ||
        error.Equals("Nazca not installed", StringComparison.OrdinalIgnoreCase) ||
        Regex.IsMatch(error, @"No module named ['""](nazca|gdsfactory)['""]", RegexOptions.IgnoreCase);

    private static bool IsDefinitionFailure(string error) =>
        error.Contains("has no attribute", StringComparison.Ordinal) ||
        Regex.IsMatch(error, @"name '.+' is not defined") ||
        error.Contains("Raw Nazca code must define", StringComparison.Ordinal) ||
        error.Contains("No gdsfactory Component found", StringComparison.Ordinal) ||
        error.Contains("SyntaxError", StringComparison.Ordinal) ||
        error.Contains("invalid syntax", StringComparison.Ordinal) ||
        error.Contains("unexpected indent", StringComparison.Ordinal) ||
        Regex.IsMatch(error, @"[Ff]unction .+ not found");

    [RelayCommand]
    private void OpenConsole() => _openConsole();

    [RelayCommand]
    private Task OpenPythonEnvironments() => _openPython();

    [RelayCommand]
    private void EditComponent(ComponentTemplate template)
    {
        var current = Resolve(TemplateKey(template));
        if (current != null) _edit(current);
        else _openConsole();
    }

    /// <summary>Releases subscriptions when the shell is retired.</summary>
    public void Dispose()
    {
        _previews.PropertyChanged -= OnPreviewChanged;
        _localization.Dispose();
    }
}
