using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CAP.Avalonia.ViewModels.Process.CutAway.Rows;

/// <summary>
/// One cross-section of the process editor, editing its <see cref="ProcessXsection"/> in place and
/// announcing every change, so the cut-away drawing, the inspector and the tables show the same
/// value while a handle is dragged.
/// </summary>
public sealed class ProcessXsectionRowViewModel : ObservableObject
{
    /// <summary>Creates a row editing <paramref name="model"/> in place.</summary>
    public ProcessXsectionRowViewModel(ProcessXsection model) => Model = model;

    /// <summary>The DTO this row edits (written to the PDK JSON on save).</summary>
    public ProcessXsection Model { get; }

    /// <summary>Cross-section name.</summary>
    public string Name
    {
        get => Model.Name;
        set => SetProperty(Model.Name, value, Model, (m, v) => m.Name = v);
    }

    /// <summary>Optical waveguide or metal line.</summary>
    public XsectionKind Kind
    {
        get => Model.Kind;
        set => SetProperty(Model.Kind, value, Model, (m, v) => m.Kind = v);
    }

    /// <summary>Design width in µm.</summary>
    public double WidthUm
    {
        get => Model.WidthUm;
        set => SetProperty(Model.WidthUm, value, Model, (m, v) => m.WidthUm = v);
    }

    /// <summary>Fab minimum width in µm; null when the PDK does not declare one.</summary>
    public double? MinWidthUm
    {
        get => Model.MinWidthUm;
        set => SetProperty(Model.MinWidthUm, value, Model, (m, v) => m.MinWidthUm = v);
    }

    /// <summary>Tightest allowed bend radius in µm.</summary>
    public double MinRadiusUm
    {
        get => Model.MinRadiusUm;
        set => SetProperty(Model.MinRadiusUm, value, Model, (m, v) => m.MinRadiusUm = v);
    }

    /// <summary>Foundry-recommended bend radius in µm.</summary>
    public double RecommendedRadiusUm
    {
        get => Model.RecommendedRadiusUm;
        set => SetProperty(Model.RecommendedRadiusUm, value, Model, (m, v) => m.RecommendedRadiusUm = v);
    }

    /// <summary>Human-readable description.</summary>
    public string? Description
    {
        get => Model.Description;
        set => SetProperty(Model.Description, value, Model, (m, v) => m.Description = v);
    }
}
