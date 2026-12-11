using System.Globalization;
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
        var hasOverrides = overrideData?.Wavelengths.Count > 0;
        var provenance = hasOverrides ? overrideData!.SourceNote : _draftSourceNote;
        var key = hasOverrides ? "CompSettings.SourceOverride"
            : !string.IsNullOrWhiteSpace(_draftSourceNote) ? "CompSettings.SourceDefinition"
            : "CompSettings.SourcePdk";
        SourceSummary = string.Format(LocalizationService.Instance.Translate(key), provenance ?? "").TrimEnd(' ', '—');
        ExportSMatrixCommand.NotifyCanExecuteChanged();
        if (_effectiveSMatrices == null || _effectivePins == null)
        {
            HasEffectiveEntries = false;
            ExportSMatrixCommand.NotifyCanExecuteChanged();
            EffectiveProvenanceText = string.Empty;
            CanResetToPdkOriginal = false;
            return;
        }

        foreach (var kvp in _effectiveSMatrices.OrderBy(k => k.Key))
        {
            // A wavelength is "overridden" iff the active store has an entry
            // with the same wavelength key — a wavelength present in the
            // PDK default but not in the override is still PDK-driven.
            bool isOverridden =
                overrideData != null &&
                overrideData.Wavelengths.ContainsKey(kvp.Key.ToString(CultureInfo.InvariantCulture));

            EffectiveEntries.Add(isOverridden
                ? new EffectiveSMatrixEntryViewModel(kvp.Key, overrideData!.Wavelengths[kvp.Key.ToString(CultureInfo.InvariantCulture)], overrideData.SourceNote)
                : new EffectiveSMatrixEntryViewModel(kvp.Key, kvp.Value, _effectivePins, false, _draftSourceNote));
        }
        if (overrideData != null)
            foreach (var (wavelength, entry) in overrideData.Wavelengths)
                if (int.TryParse(wavelength, NumberStyles.None, CultureInfo.InvariantCulture, out var nm)
                    && !_effectiveSMatrices.ContainsKey(nm))
                    EffectiveEntries.Add(new EffectiveSMatrixEntryViewModel(nm, entry, overrideData.SourceNote));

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
