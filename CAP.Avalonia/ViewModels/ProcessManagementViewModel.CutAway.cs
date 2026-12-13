using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Collections.Specialized;
using System.ComponentModel;
using CAP.Avalonia.ViewModels.Process.CutAway;
using CAP.Avalonia.ViewModels.Process.CutAway.Editing;
using CAP.Avalonia.ViewModels.Process.CutAway.Rows;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CAP.Avalonia.ViewModels;

/// <summary>
/// The process editor's link to the visual cut-away: the process-wide values the drawing edits
/// (core thickness, minimum gap, tolerances), notifying rows over the DTO collections, and one
/// change signal that rebuilds the drawing whenever any of them changes.
/// </summary>
public partial class ProcessManagementViewModel : IProcessLevelValues
{
    private bool _loading;
    private readonly HashSet<ProcessCompanionLayerRowViewModel> _subscribedCompanionRows = new();
    private ObservableRowMirror<ProcessXsection, ProcessXsectionRowViewModel> _xsectionMirror = null!;
    private ObservableRowMirror<ProcessLayer, ProcessLayerRowViewModel> _layerMirror = null!;
    private ObservableRowMirror<ProcessMaterial, ProcessMaterialRowViewModel> _materialMirror = null!;

    /// <summary>The cut-away drawing, parts list and inspector of this process.</summary>
    public ProcessCutAwayViewModel CutAway { get; }

    /// <summary>Notifying rows over <see cref="ProcessManagementViewModel.Xsections"/>, for the tables and the drawing.</summary>
    public ObservableCollection<ProcessXsectionRowViewModel> XsectionRows => _xsectionMirror.Rows;

    /// <summary>Notifying rows over <see cref="ProcessManagementViewModel.Layers"/>, for the GDS mapping table.</summary>
    public ObservableCollection<ProcessLayerRowViewModel> LayerRows => _layerMirror.Rows;

    /// <summary>Notifying rows over <see cref="ProcessManagementViewModel.Materials"/>, for the materials table.</summary>
    public ObservableCollection<ProcessMaterialRowViewModel> MaterialRows => _materialMirror.Rows;

    /// <summary>Core thickness in nm; null when the PDK does not declare it.</summary>
    [ObservableProperty]
    private double? _coreThicknessNm;

    /// <summary>Minimum edge-to-edge waveguide gap in µm; null when the PDK does not declare it.</summary>
    [ObservableProperty]
    private double? _minWaveguideSpacingUm;

    /// <summary>1-sigma core width deviation in nm; null when the PDK does not declare it.</summary>
    [ObservableProperty]
    private double? _widthToleranceNm;

    /// <summary>1-sigma core thickness deviation in nm; null when the PDK does not declare it.</summary>
    [ObservableProperty]
    private double? _thicknessToleranceNm;

    private ProcessCutAwayViewModel CreateCutAway()
    {
        _xsectionMirror = new(Xsections, model => new ProcessXsectionRowViewModel(model));
        _layerMirror = new(Layers, model => new ProcessLayerRowViewModel(model));
        _materialMirror = new(Materials, model => new ProcessMaterialRowViewModel(model));
        _xsectionMirror.Changed += (_, _) => OnProcessContentChanged();
        _layerMirror.Changed += (_, _) => OnProcessContentChanged();
        _materialMirror.Changed += (_, _) => OnProcessContentChanged();
        CompanionLayers.CollectionChanged += OnCompanionLayersChanged;
        return new ProcessCutAwayViewModel(ToProcess, this, XsectionRows, CompanionLayers);
    }

    private void LoadProcessLevelValues(ProcessDefinition process)
    {
        CoreThicknessNm = process.CoreThicknessNm;
        MinWaveguideSpacingUm = process.MinWaveguideSpacingUm;
        WidthToleranceNm = process.WidthToleranceNm;
        ThicknessToleranceNm = process.ThicknessToleranceNm;
    }

    /// <summary>A merged process only fills values the editor does not have yet, like every other merged field.</summary>
    private void MergeProcessLevelValues(ProcessDefinition process)
    {
        CoreThicknessNm ??= process.CoreThicknessNm;
        MinWaveguideSpacingUm ??= process.MinWaveguideSpacingUm;
        WidthToleranceNm ??= process.WidthToleranceNm;
        ThicknessToleranceNm ??= process.ThicknessToleranceNm;
    }

    private void WriteProcessLevelValues(ProcessDefinition process)
    {
        process.CoreThicknessNm = CoreThicknessNm;
        process.MinWaveguideSpacingUm = MinWaveguideSpacingUm;
        process.WidthToleranceNm = WidthToleranceNm;
        process.ThicknessToleranceNm = ThicknessToleranceNm;
    }

    /// <summary>Clear() raises Reset without old items, so subscriptions are reconciled against the collection.</summary>
    private void OnCompanionLayersChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var row in _subscribedCompanionRows.Where(r => !CompanionLayers.Contains(r)).ToList())
        {
            row.PropertyChanged -= OnCompanionRowChanged;
            _subscribedCompanionRows.Remove(row);
        }
        foreach (var row in CompanionLayers.Where(_subscribedCompanionRows.Add))
            row.PropertyChanged += OnCompanionRowChanged;
        OnProcessContentChanged();
    }

    private void OnCompanionRowChanged(object? sender, PropertyChangedEventArgs e) => OnProcessContentChanged();

    private void OnProcessContentChanged()
    {
        if (!_loading)
            CutAway?.Refresh();
    }

    partial void OnCoreThicknessNmChanged(double? value) => OnProcessContentChanged();

    partial void OnMinWaveguideSpacingUmChanged(double? value) => OnProcessContentChanged();

    partial void OnWidthToleranceNmChanged(double? value) => OnProcessContentChanged();

    partial void OnThicknessToleranceNmChanged(double? value) => OnProcessContentChanged();

    partial void OnProcessNameChanged(string value) => OnProcessContentChanged();
}
