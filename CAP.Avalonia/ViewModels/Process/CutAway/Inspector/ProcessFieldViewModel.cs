using CAP.Avalonia.ViewModels.Process.CutAway.Editing;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CAP.Avalonia.ViewModels.Process.CutAway.Inspector;

/// <summary>
/// One exact-number field of the inspector. The text is committed when the field loses focus or
/// Enter is pressed; a refused value keeps the typed text and says why, and the process value stays
/// unchanged. Values changed elsewhere (a drag, undo) are shown at once.
/// </summary>
public sealed partial class ProcessFieldViewModel : ObservableObject
{
    private readonly ProcessValueEditor _editor;
    private bool _refreshing;

    /// <summary>Creates the field for <paramref name="value"/>.</summary>
    public ProcessFieldViewModel(ProcessValueRef value, ProcessValueEditor editor, string label, string hint)
    {
        Ref = value;
        _editor = editor;
        Label = label;
        Hint = hint;
        Unit = ProcessValueSpecs.Of(value.Field).Unit;
        Refresh();
    }

    /// <summary>The value this field edits.</summary>
    public ProcessValueRef Ref { get; }

    /// <summary>Plain label, e.g. "Tightest bend".</summary>
    public string Label { get; }

    /// <summary>One sentence on what the value means.</summary>
    public string Hint { get; }

    /// <summary>Unit shown after the box.</summary>
    public string Unit { get; }

    /// <summary>The exact value as text.</summary>
    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>Why the typed text was refused, or null.</summary>
    [ObservableProperty]
    private string? _error;

    /// <summary>False when the PDK does not declare this value.</summary>
    [ObservableProperty]
    private bool _isDeclared;

    /// <summary>Shows the current value, discarding a refused entry.</summary>
    public void Refresh()
    {
        _refreshing = true;
        var value = _editor.Get(Ref);
        Text = ProcessValueEditor.Format(Ref.Field, value);
        IsDeclared = value != null;
        Error = null;
        _refreshing = false;
    }

    partial void OnTextChanged(string value)
    {
        if (_refreshing)
            return;
        var result = _editor.TrySetText(Ref, value);
        Error = result == ProcessValueError.None ? null : Describe(result);
    }

    private string Describe(ProcessValueError error)
    {
        var range = _editor.RangeOf(Ref);
        return error switch
        {
            ProcessValueError.NotANumber => StackPartTexts.T("Error.NotANumber"),
            ProcessValueError.Required => StackPartTexts.T("Error.Required"),
            ProcessValueError.TooSmall => StackPartTexts.F("Error.TooSmall", ProcessValueEditor.Format(Ref.Field, range.Min), Unit),
            _ => StackPartTexts.F("Error.TooLarge", ProcessValueEditor.Format(Ref.Field, range.Max), Unit),
        };
    }
}
