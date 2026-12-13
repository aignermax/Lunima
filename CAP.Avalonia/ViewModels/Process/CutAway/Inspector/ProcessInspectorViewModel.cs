using System.Collections.Generic;
using System.Collections.ObjectModel;
using CAP.Avalonia.ViewModels.Process.CutAway.Scene;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CAP.Avalonia.ViewModels.Process.CutAway.Inspector;

/// <summary>
/// The inspector beside the cut-away: what the selected part is, in plain words, and its exact
/// values. GDS numbers are shown as secondary information only.
/// </summary>
public sealed partial class ProcessInspectorViewModel : ObservableObject
{
    /// <summary>True when a part is selected.</summary>
    [ObservableProperty]
    private bool _hasSelection;

    /// <summary>Plain name of the selected part.</summary>
    [ObservableProperty]
    private string _title = string.Empty;

    /// <summary>One sentence on what the part does.</summary>
    [ObservableProperty]
    private string _what = string.Empty;

    /// <summary>Material of the part, or null when it has none.</summary>
    [ObservableProperty]
    private string? _material;

    /// <summary>The process's own name and GDS layer, e.g. "NITRIDE · GDS 203/0".</summary>
    [ObservableProperty]
    private string? _identifier;

    /// <summary>A note shown under the values, e.g. that the part is drawn schematically.</summary>
    [ObservableProperty]
    private string? _note;

    /// <summary>The exact-number fields of the part.</summary>
    public ObservableCollection<ProcessFieldViewModel> Fields { get; } = new();

    /// <summary>True when the part has editable values.</summary>
    public bool HasFields => Fields.Count > 0;

    /// <summary>Shows <paramref name="part"/>, or the empty hint when null.</summary>
    public void Show(StackPart? part, StackPartText? text, IReadOnlyList<ProcessFieldViewModel> fields, string? note)
    {
        HasSelection = part != null && text != null;
        Title = text?.Title ?? StackPartTexts.T("Inspector.EmptyTitle");
        What = text?.What ?? StackPartTexts.T("Inspector.EmptyBody");
        Material = part?.Material == null ? null : StackPartTexts.MaterialDisplay(part.Material);
        Identifier = part == null ? null : IdentifierOf(part);
        Note = note;
        Fields.Clear();
        foreach (var field in fields)
            Fields.Add(field);
        OnPropertyChanged(nameof(HasFields));
    }

    /// <summary>Shows values changed by a drag or an undo.</summary>
    public void RefreshValues()
    {
        foreach (var field in Fields)
            field.Refresh();
    }

    private static string? IdentifierOf(StackPart part)
    {
        if (part.Gds != null)
            return part.Name == part.Gds.LayerName || string.IsNullOrEmpty(part.Name)
                ? $"{part.Gds.LayerName} · {StackPartTexts.Gds(part.Gds)}"
                : $"{part.Name} · {part.Gds.LayerName} · {StackPartTexts.Gds(part.Gds)}";
        return part.Kind is StackPartKind.Waveguide or StackPartKind.Metal && !string.IsNullOrEmpty(part.Name)
            ? part.Name
            : null;
    }
}
