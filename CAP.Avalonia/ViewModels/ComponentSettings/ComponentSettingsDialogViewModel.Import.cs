using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CAP_DataAccess.Import;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.ComponentSettings;

public partial class ComponentSettingsDialogViewModel
{
    private bool CanExportSMatrix => _matrixWriter != null && _fileDialogService != null && HasCurrentConfiguration && HasEffectiveEntries;

    [RelayCommand(CanExecute = nameof(CanExportSMatrix))]
    private Task ExportSMatrix() => _work.RunAsync(async stop =>
    {
        if (!CanExportSMatrix || _fileDialogService == null) return;
        using var operation = new ComponentSettingsOperation(_work, _document, _documentIdentity, stop);
        try
        {
            CAP_DataAccess.Persistence.PIR.ComponentSMatrixData? overrides = null;
            _storedSMatrices?.TryGetValue(_smatrixKey, out overrides);
            var resolved = EffectiveSMatrixResolution.Resolve(_liveComponent, _effectiveSMatrices,
                _effectivePins, _availablePinNames, overrides);
            var hasOverrides = resolved.OverriddenWavelengths.Count > 0;
            if (resolved.Matrices.Values.Any(matrix =>
                    matrix.NonLinearConnections.Values.Any(c => c.IsInnerLoopFunction)))
            {
                StatusText = LocalizationService.Instance.Translate("CompSettings.ExportFieldDependent");
                return;
            }
            var snapshot = EffectiveSMatrixSnapshot.Capture(resolved.Matrices, _effectivePins, _availablePinNames,
                hasOverrides ? overrides!.SourceNote : _draftSourceNote,
                hasOverrides ? overrides!.Dimensionality : _draftDimensionality);
            var path = await _fileDialogService.ShowSaveFileDialogAsync(
                LocalizationService.Instance.Translate("CompSettings.Export"), ISMatrixFileWriter.Extension,
                "Lunima S-Matrix|*.smatrix");
            operation.ThrowIfObsolete(stop);
            if (path == null) return;
            await Task.Run(() => _matrixWriter!.SaveAsync(path, snapshot, operation.Token), operation.Token);
            operation.ThrowIfObsolete(stop);
            StatusText = LocalizationService.Instance.Translate("CompSettings.Exported");
        }
        catch (OperationCanceledException) when (!operation.CanPublish(stop)) { }
        catch (Exception ex)
        {
            if (!operation.CanPublish(stop)) return;
            _errorConsole?.LogError("S-matrix export failed", ex);
            StatusText = string.Format(LocalizationService.Instance.Translate("CompSettings.ExportFailed"), ex.Message);
        }
    });

    private async Task<ImportedSParameters?> ReconcilePortNamesAsync(ImportedSParameters imported,
        ComponentSettingsOperation operation, CancellationToken caller)
    {
        if (_availablePinNames == null || _availablePinNames.Count == 0)
            return imported;

        if (PortNameMapping.NamesAlignWithComponent(imported.PortNames, _availablePinNames))
            return imported;

        if (imported.PortNames.Count != _availablePinNames.Count)
        {
            StatusText = string.Format(
                LocalizationService.Instance.Translate("CompSettings.CannotImportPortCount"),
                imported.PortNames.Count, _displayName, _availablePinNames.Count);
            return null;
        }

        if (_portMappingDialog == null)
        {
            StatusText = string.Format(
                LocalizationService.Instance.Translate("CompSettings.NoPortMappingDialog"), _displayName);
            return null;
        }

        var mapping = await _portMappingDialog.ShowAsync(_displayName, imported.PortNames, _availablePinNames);
        operation.ThrowIfObsolete(caller);
        if (mapping == null)
        {
            StatusText = LocalizationService.Instance.Translate("CompSettings.ImportCancelledNoMapping");
            return null;
        }

        return PortNameMapping.Remap(imported, mapping);
    }

    private static string BuildImportStatus(
        string path,
        ImportedSParameters imported,
        ApplyResult? applyResult)
    {
        var fileName = Path.GetFileName(path);
        var portInfo = string.Format(
            LocalizationService.Instance.Translate("CompSettings.PortInfo"),
            imported.PortCount, imported.SMatricesByWavelengthNm.Count);

        if (applyResult == null)
            return string.Format(LocalizationService.Instance.Translate("CompSettings.Imported"), portInfo, fileName);

        if (applyResult.IsTotalFailure)
            return string.Format(
                LocalizationService.Instance.Translate("CompSettings.ImportedNoneApplied"), portInfo, fileName);

        if (applyResult.IsPartial)
            return string.Format(
                LocalizationService.Instance.Translate("CompSettings.ImportedPartial"),
                portInfo, applyResult.Applied, applyResult.Applied + applyResult.Skipped.Count, applyResult.Skipped.Count);

        var replacedNote = applyResult.Replaced > 0
            ? string.Format(LocalizationService.Instance.Translate("CompSettings.ReplacedNote"), applyResult.Replaced)
            : "";
        return string.Format(
            LocalizationService.Instance.Translate("CompSettings.ImportedApplied"),
            portInfo, fileName, applyResult.Applied, replacedNote);
    }

}
