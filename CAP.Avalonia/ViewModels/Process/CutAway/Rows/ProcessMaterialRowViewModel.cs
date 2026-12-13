using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CAP.Avalonia.ViewModels.Process.CutAway.Rows;

/// <summary>
/// One material of the process editor, editing its <see cref="ProcessMaterial"/> in place and
/// announcing every change: the core and cladding roles decide how the drawing colours the stack.
/// </summary>
public sealed class ProcessMaterialRowViewModel : ObservableObject
{
    /// <summary>Creates a row editing <paramref name="model"/> in place.</summary>
    public ProcessMaterialRowViewModel(ProcessMaterial model) => Model = model;

    /// <summary>The DTO this row edits (written to the PDK JSON on save).</summary>
    public ProcessMaterial Model { get; }

    /// <summary>Material name.</summary>
    public string Name
    {
        get => Model.Name;
        set => SetProperty(Model.Name, value, Model, (m, v) => m.Name = v);
    }

    /// <summary>Role hint ("core" / "cladding" / …).</summary>
    public string? Role
    {
        get => Model.Role;
        set => SetProperty(Model.Role, value, Model, (m, v) => m.Role = string.IsNullOrWhiteSpace(v) ? null : v);
    }
}
