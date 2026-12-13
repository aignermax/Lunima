using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CAP.Avalonia.ViewModels.Process.CutAway.Rows;

/// <summary>
/// One GDS layer of the process editor, editing its <see cref="ProcessLayer"/> in place and
/// announcing every change, so a renamed layer or new GDS number shows up in the drawing at once.
/// </summary>
public sealed class ProcessLayerRowViewModel : ObservableObject
{
    /// <summary>Creates a row editing <paramref name="model"/> in place.</summary>
    public ProcessLayerRowViewModel(ProcessLayer model) => Model = model;

    /// <summary>The DTO this row edits (written to the PDK JSON on save).</summary>
    public ProcessLayer Model { get; }

    /// <summary>Layer name.</summary>
    public string Name
    {
        get => Model.Name;
        set => SetProperty(Model.Name, value, Model, (m, v) => m.Name = v);
    }

    /// <summary>GDS layer number.</summary>
    public int Layer
    {
        get => Model.Layer;
        set => SetProperty(Model.Layer, value, Model, (m, v) => m.Layer = v);
    }

    /// <summary>GDS datatype.</summary>
    public int Datatype
    {
        get => Model.Datatype;
        set => SetProperty(Model.Datatype, value, Model, (m, v) => m.Datatype = v);
    }

    /// <summary>Mask polarity ("Light" / "Dark").</summary>
    public string? Field
    {
        get => Model.Field;
        set => SetProperty(Model.Field, value, Model, (m, v) => m.Field = string.IsNullOrWhiteSpace(v) ? null : v);
    }

    /// <summary>Human-readable description.</summary>
    public string? Description
    {
        get => Model.Description;
        set => SetProperty(Model.Description, value, Model, (m, v) => m.Description = v);
    }
}
