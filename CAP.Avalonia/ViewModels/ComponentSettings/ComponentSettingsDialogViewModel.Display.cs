using System.Linq;
using CAP.Avalonia.Services.Localization;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Solvers.Fdtd.RunPlanning;
using CAP_DataAccess.Persistence.PIR;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.ComponentSettings;

/// <summary>
/// S-matrix list display half of the dialog: rebuilds the stored-entry list and the
/// "currently effective S-matrix" list (with per-wavelength override tags) from the
/// override store and the live component's resolved matrices.
/// </summary>
public partial class ComponentSettingsDialogViewModel
{
    /// <summary>Provenance line under the effective section ("Source: FDTD Tidy3D Cloud 2D"); empty for plain PDK originals.</summary>
    [ObservableProperty]
    private string _effectiveProvenanceText = string.Empty;

    /// <summary>True when the shown draft matrix is user-sourced and a bundled original can be restored.</summary>
    [ObservableProperty]
    private bool _canResetToPdkOriginal;

    /// <summary>Chip naming the effective matrix's source (PDK default, imported, FDTD 2D/3D).</summary>
    [ObservableProperty]
    private EffectiveSourceBadge _effectiveSource = EffectiveSourceBadge.Describe(null, null);

    /// <summary>Describes the effective matrix's source layer, including definition-level results.</summary>
    [ObservableProperty]
    private string _sourceSummary = string.Empty;

    private void RefreshEntries(bool notifyChanged)
    {
        SMatrixEntries.Clear();

        if (_storedSMatrices == null || !_storedSMatrices.TryGetValue(_smatrixKey, out var data))
        {
            HasSMatrices = false;
            if (notifyChanged)
            {
                RefreshEffectiveEntries();
                _onChanged?.Invoke();
            }
            return;
        }

        var dimensionality = FdtdDimensionalityTag.Resolve(data.Dimensionality, data.SourceNote);
        foreach (var kvp in data.Wavelengths.OrderBy(k => k.Key))
            SMatrixEntries.Add(new SMatrixEntryViewModel(kvp.Key, kvp.Value, data.SourceNote, dimensionality));

        HasSMatrices = SMatrixEntries.Count > 0;
        if (notifyChanged)
        {
            RefreshEffectiveEntries();
            _onChanged?.Invoke();
        }
    }

    private void RefreshEffectiveEntries()
    {
        EffectiveEntries.Clear();
        ComponentSMatrixData? overrideData = null;
        _storedSMatrices?.TryGetValue(_smatrixKey, out overrideData);
        var resolved = EffectiveSMatrixResolution.Resolve(_liveComponent, _effectiveSMatrices,
            _effectivePins, _availablePinNames, overrideData);
        var hasOverrides = resolved.OverriddenWavelengths.Count > 0;
        var provenance = hasOverrides ? overrideData!.SourceNote : _draftSourceNote;
        var key = hasOverrides ? "CompSettings.SourceOverride"
            : !string.IsNullOrWhiteSpace(_draftSourceNote) ? "CompSettings.SourceDefinition"
            : "CompSettings.SourcePdk";
        SourceSummary = string.Format(LocalizationService.Instance.Translate(key), provenance ?? "").TrimEnd(' ', '—');
        EffectiveSource = EffectiveSourceBadge.Describe(
            hasOverrides ? overrideData!.Dimensionality : _draftDimensionality, provenance);
        ExportSMatrixCommand.NotifyCanExecuteChanged();
        if (_effectiveSMatrices == null || _effectivePins == null)
        {
            HasEffectiveEntries = false;
            ExportSMatrixCommand.NotifyCanExecuteChanged();
            EffectiveProvenanceText = string.Empty;
            CanResetToPdkOriginal = false;
            return;
        }

        foreach (var kvp in resolved.Matrices.OrderBy(k => k.Key))
        {
            bool isOverridden = resolved.OverriddenWavelengths.Contains(kvp.Key);
            EffectiveEntries.Add(new EffectiveSMatrixEntryViewModel(kvp.Key, kvp.Value, _effectivePins,
                isOverridden, isOverridden ? overrideData!.SourceNote : _draftSourceNote));
        }

        HasEffectiveEntries = EffectiveEntries.Count > 0;
        ExportSMatrixCommand.NotifyCanExecuteChanged();

        // The matrix is user-sourced when an override store entry carries a note
        // (per-instance/template override) or the underlying draft does (computed/
        // imported into a user PDK) — a bundled original has no note to show.
        EffectiveProvenanceText = HasEffectiveEntries && !string.IsNullOrWhiteSpace(provenance)
            ? string.Format(LocalizationService.Instance.Translate("CompSettings.EffectiveSource"), provenance)
            : string.Empty;
        CanResetToPdkOriginal = _resetToPdkOriginal != null && _draftSourceNote != null;
    }

    /// <summary>
    /// Restores the bundled foundry definition behind a user-PDK draft (same
    /// mechanism as the library's per-component restore) and refreshes the
    /// effective view from the restored template.
    /// </summary>
    [RelayCommand]
    private async Task ResetToPdkOriginal()
    {
        if (!HasCurrentConfiguration || _resetToPdkOriginal == null)
            return;
        var fresh = await _resetToPdkOriginal();
        if (!HasCurrentConfiguration || fresh == null)
            return;

        _draftSourceNote = fresh.SourceDraft?.SMatrix?.SourceNote;
        _draftDimensionality = fresh.SourceDraft?.SMatrix?.Dimensionality;
        var tempInstance = ComponentTemplates.CreateFromTemplate(fresh, 0, 0);
        _effectiveSMatrices = tempInstance.WaveLengthToSMatrixMap;
        _effectivePins = tempInstance.PhysicalPins
            .Where(pp => pp.LogicalPin != null)
            .Select(pp => pp.LogicalPin!)
            .ToList();
        StatusText = LocalizationService.Instance.Translate("CompSettings.ResetToPdkOriginalDone");
        RefreshEntries(notifyChanged: true);
    }
}
