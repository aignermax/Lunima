using CAP.Avalonia.ViewModels.Process.CutAway.Scene;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CAP.Avalonia.ViewModels.Process.CutAway;

/// <summary>One row of the parts list beside the cut-away; hover and selection mirror the drawing.</summary>
public sealed partial class StackPartViewModel : ObservableObject
{
    /// <summary>Creates the row for <paramref name="part"/>.</summary>
    public StackPartViewModel(StackPart part, StackPartText text)
    {
        Id = part.Id;
        _part = part;
        _title = text.Title;
        _summary = text.Summary;
    }

    /// <summary>Stable part id.</summary>
    public string Id { get; }

    /// <summary>The part as last built.</summary>
    [ObservableProperty]
    private StackPart _part;

    /// <summary>Plain name.</summary>
    [ObservableProperty]
    private string _title;

    /// <summary>Key value.</summary>
    [ObservableProperty]
    private string _summary;

    /// <summary>True while the pointer is over the part, in the drawing or in the list.</summary>
    [ObservableProperty]
    private bool _isHovered;

    /// <summary>True for the first row of the "other layers" group, which carries the group heading.</summary>
    [ObservableProperty]
    private bool _startsOtherLayers;

    /// <summary>Updates the texts after the process changed.</summary>
    public void Update(StackPart part, StackPartText text)
    {
        Part = part;
        Title = text.Title;
        Summary = text.Summary;
    }
}
