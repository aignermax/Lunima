using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CAP.Avalonia.ViewModels.Process.CutAway.Editing;
using CAP.Avalonia.ViewModels.Process.CutAway.Inspector;
using CAP.Avalonia.ViewModels.Process.CutAway.Rows;
using CAP.Avalonia.ViewModels.Process.CutAway.Scene;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.Process.CutAway;

/// <summary>
/// The process as a tangible object: the cut-away drawing, the parts list beside it and the
/// inspector share one hover and one selection, and every drag, typed value and undo goes through
/// one <see cref="ProcessValueEditor"/>. The scene is rebuilt from the editor's process data on
/// every change, so the drawing, the list, the inspector and the tables never disagree.
/// </summary>
public sealed partial class ProcessCutAwayViewModel : ObservableObject
{
    private readonly Func<ProcessDefinition> _snapshot;
    private readonly ObservableCollection<ProcessXsectionRowViewModel> _xsections;
    private readonly ObservableCollection<ProcessCompanionLayerRowViewModel> _bands;
    private readonly InspectorFieldFactory _fields;
    private ProcessIdentity _loadedIdentity = new(null, null, null);
    private bool _syncingSelection;

    /// <summary>Creates the cut-away over the process editor's data.</summary>
    /// <param name="snapshot">Builds the current process from the editor.</param>
    /// <param name="values">The editor's process-wide values.</param>
    /// <param name="xsections">The editor's cross-section rows.</param>
    /// <param name="bands">The editor's companion band rows.</param>
    public ProcessCutAwayViewModel(Func<ProcessDefinition> snapshot, IProcessLevelValues values,
        ObservableCollection<ProcessXsectionRowViewModel> xsections,
        ObservableCollection<ProcessCompanionLayerRowViewModel> bands)
    {
        _snapshot = snapshot;
        _xsections = xsections;
        _bands = bands;
        Editor = new ProcessValueEditor(values, new ProcessEditHistory());
        Editor.History.Changed += (_, _) =>
        {
            UndoCommand.NotifyCanExecuteChanged();
            RedoCommand.NotifyCanExecuteChanged();
        };
        _fields = new InspectorFieldFactory(Editor);
    }

    /// <summary>Applies drags and typed values, and keeps the undo history.</summary>
    public ProcessValueEditor Editor { get; }

    /// <summary>The inspector of the selected part.</summary>
    public ProcessInspectorViewModel Inspector { get; } = new();

    /// <summary>All parts, top of the stack first, other layers last.</summary>
    public ObservableCollection<StackPartViewModel> Parts { get; } = new();

    /// <summary>The optical cross-sections the drawing can show.</summary>
    public ObservableCollection<ProcessXsectionRowViewModel> OpticalXsections { get; } = new();

    /// <summary>True when the process declares at least one optical cross-section.</summary>
    public bool HasOpticalXsections => OpticalXsections.Count > 0;

    /// <summary>What the drawing shows.</summary>
    [ObservableProperty]
    private ProcessStackScene _scene = ProcessStackScene.Empty;

    /// <summary>The optical cross-section drawn as the waveguide.</summary>
    [ObservableProperty]
    private ProcessXsectionRowViewModel? _selectedXsection;

    /// <summary>The part under the pointer, in the drawing or in the list.</summary>
    [ObservableProperty]
    private string? _hoveredPartId;

    /// <summary>The selected part's id.</summary>
    [ObservableProperty]
    private string? _selectedPartId;

    /// <summary>The selected list row; mirrors <see cref="SelectedPartId"/>.</summary>
    [ObservableProperty]
    private StackPartViewModel? _selectedPart;

    /// <summary>The value being dragged, for the live readout; null when no drag is in progress.</summary>
    [ObservableProperty]
    private ProcessValueField? _draggingField;

    /// <summary>Set when edits made a different process out of the loaded one.</summary>
    [ObservableProperty]
    private string? _identityWarning;

    /// <summary>
    /// Starts over after a process was loaded: forgets the undo history, takes the loaded values as
    /// the process identity to compare against, and selects the waveguide core.
    /// </summary>
    public void ResetForLoad()
    {
        Editor.History.Clear();
        SyncOpticalXsections();
        SelectedXsection = OpticalXsections.FirstOrDefault();
        _loadedIdentity = IdentityOf(_snapshot());
        Refresh();
        SelectedPartId = StackPartIds.Waveguide;
        ShowSelected();
    }

    /// <summary>Rebuilds the scene after any change of the process data.</summary>
    public void Refresh()
    {
        SyncOpticalXsections();
        var process = _snapshot();
        var scene = ProcessStackSceneBuilder.Build(process, SelectedXsection?.Name);
        SyncParts(scene);
        Scene = scene;
        Inspector.RefreshValues();
        // The warning banner changes the window layout; showing it mid-drag would move the
        // drawing under the pointer, so it waits until the drag ends.
        if (!Editor.IsDragging)
            UpdateIdentityWarning(process);
    }

    /// <summary>The value a handle edits: process-wide, or of the drawn cross-section.</summary>
    public ProcessValueRef? RefFor(ProcessValueField field) => field switch
    {
        ProcessValueField.WidthUm or ProcessValueField.MinWidthUm or ProcessValueField.MinRadiusUm
            or ProcessValueField.RecommendedRadiusUm => SelectedXsection == null ? null : new ProcessValueRef(field, SelectedXsection),
        ProcessValueField.BandOffsetUm => null,
        _ => new ProcessValueRef(field, null),
    };

    /// <summary>The current value of <paramref name="field"/>, or null when undeclared or not drawable.</summary>
    public double? ValueOf(ProcessValueField field) => RefFor(field) is { } value ? Editor.Get(value) : null;

    /// <summary>The allowed range of <paramref name="field"/>, or null when it cannot be edited.</summary>
    public ProcessValueRange? RangeOf(ProcessValueField field) => RefFor(field) is { } value ? Editor.RangeOf(value) : null;

    /// <summary>Starts dragging a handle and selects the part the value belongs to.</summary>
    public bool BeginDrag(ProcessValueField field)
    {
        if (RefFor(field) is not { } value)
            return false;
        SelectedPartId = field == ProcessValueField.MinSpacingUm ? StackPartIds.Rules : StackPartIds.Waveguide;
        Editor.BeginDrag(value);
        DraggingField = field;
        return true;
    }

    /// <summary>Moves the dragged value; returns the value applied after snapping and limits.</summary>
    public double? DragTo(double raw, bool fine) => Editor.IsDragging ? Editor.DragTo(raw, fine) : null;

    /// <summary>Finishes the drag as one undoable edit.</summary>
    public void EndDrag()
    {
        Editor.EndDrag();
        DraggingField = null;
        UpdateIdentityWarning(_snapshot());
    }

    /// <summary>Abandons the drag and restores the value it started from.</summary>
    public void CancelDrag()
    {
        Editor.CancelDrag();
        UpdateIdentityWarning(_snapshot());
        DraggingField = null;
    }

    /// <summary>Steps <paramref name="field"/> by one snap step up or down, as one undoable edit.</summary>
    public void Nudge(ProcessValueField field, int direction, bool fine)
    {
        if (ValueOf(field) is not { } current || !BeginDrag(field))
            return;
        var spec = ProcessValueSpecs.Of(field);
        DragTo(current + direction * (fine ? spec.FineStep : spec.Step), fine);
        EndDrag();
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo() => Editor.Undo();

    private bool CanUndo() => Editor.History.CanUndo;

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo() => Editor.Redo();

    private bool CanRedo() => Editor.History.CanRedo;

    partial void OnSelectedXsectionChanged(ProcessXsectionRowViewModel? value)
    {
        Refresh();
        ShowSelected();
    }

    partial void OnHoveredPartIdChanged(string? value)
    {
        foreach (var part in Parts)
            part.IsHovered = part.Id == value;
    }

    partial void OnSelectedPartIdChanged(string? value)
    {
        if (_syncingSelection)
            return;
        _syncingSelection = true;
        SelectedPart = Parts.FirstOrDefault(p => p.Id == value);
        _syncingSelection = false;
        ShowSelected();
    }

    partial void OnSelectedPartChanged(StackPartViewModel? value)
    {
        if (_syncingSelection || value == null)
            return;
        SelectedPartId = value.Id;
    }

    private void ShowSelected()
    {
        var part = Scene.Parts.FirstOrDefault(p => p.Id == SelectedPartId);
        if (part == null)
        {
            Inspector.Show(null, null, Array.Empty<ProcessFieldViewModel>(), null);
            return;
        }
        Inspector.Show(part, StackPartTexts.For(part, Scene),
            _fields.For(part, SelectedXsection, _xsections, _bands), NoteFor(part));
    }

    private string? NoteFor(StackPart part) => part.Kind switch
    {
        StackPartKind.Waveguide when SelectedXsection == null => StackPartTexts.T("Inspector.NoOpticalXsection"),
        StackPartKind.Metal => StackPartTexts.T("Inspector.MetalNote"),
        StackPartKind.Band when _bands.FirstOrDefault(b => StackPartIds.Band(b.Name) == part.Id)?.Model.WidthUm != null
            => StackPartTexts.T("Inspector.BandWidthNote"),
        StackPartKind.OtherLayer => StackPartTexts.T("Inspector.OtherLayerNote"),
        _ when part.IsSchematic && part.Kind != StackPartKind.Rules => StackPartTexts.T("Inspector.SchematicNote"),
        _ => null,
    };

    private void SyncParts(ProcessStackScene scene)
    {
        var sameShape = Parts.Select(p => p.Id).SequenceEqual(scene.Parts.Select(p => p.Id));
        if (sameShape)
        {
            for (var i = 0; i < Parts.Count; i++)
                Parts[i].Update(scene.Parts[i], StackPartTexts.For(scene.Parts[i], scene));
            return;
        }

        _syncingSelection = true;
        Parts.Clear();
        var firstOther = true;
        foreach (var part in scene.Parts)
        {
            var row = new StackPartViewModel(part, StackPartTexts.For(part, scene)) { IsHovered = part.Id == HoveredPartId };
            row.StartsOtherLayers = part.Kind == StackPartKind.OtherLayer && firstOther;
            firstOther &= part.Kind != StackPartKind.OtherLayer;
            Parts.Add(row);
        }
        SelectedPart = Parts.FirstOrDefault(p => p.Id == SelectedPartId);
        _syncingSelection = false;
    }

    private void SyncOpticalXsections()
    {
        var optical = _xsections.Where(x => x.Kind == XsectionKind.Optical).ToList();
        if (OpticalXsections.SequenceEqual(optical))
            return;
        OpticalXsections.Clear();
        foreach (var row in optical)
            OpticalXsections.Add(row);
        OnPropertyChanged(nameof(HasOpticalXsections));
        if (SelectedXsection == null || !optical.Contains(SelectedXsection))
            SelectedXsection = optical.FirstOrDefault();
    }

    private void UpdateIdentityWarning(ProcessDefinition process)
    {
        var current = IdentityOf(process);
        IdentityWarning = ProcessIdentityCheck.ChangedValues(_loadedIdentity, current).Count == 0
            ? null
            : StackPartTexts.F("Identity.Changed", Describe(current), Describe(_loadedIdentity));
    }

    private static ProcessIdentity IdentityOf(ProcessDefinition process) => new(
        process.Materials.FirstOrDefault(m => string.Equals(m.Role, "core", StringComparison.OrdinalIgnoreCase))?.Name,
        process.CoreThicknessNm,
        process.Materials.FirstOrDefault(m => string.Equals(m.Role, "cladding", StringComparison.OrdinalIgnoreCase))?.Name);

    private static string Describe(ProcessIdentity identity)
    {
        var parts = new List<string>
        {
            identity.CoreMaterial ?? "?",
            identity.CoreThicknessNm is { } t ? ProcessValueEditor.Format(ProcessValueField.CoreThicknessNm, t) + " nm" : "? nm",
            identity.CladdingMaterial ?? "?",
        };
        return string.Join(" · ", parts);
    }
}
