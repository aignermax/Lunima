using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CAP.Avalonia.Services.AddCustomComponent;
using CAP.Avalonia.Services.Localization;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using CAP_DataAccess.Persistence.PIR;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.Components.AddCustomComponent;

public partial class NewComponentViewModel
{
    private ComponentSMatrixData? _computedModel;

    private bool CanSave => !_work.IsStopping && !IsBusy && !IsAwaitingCloudConfirmation && SelectedCustomPdk is not null;

    partial void OnIsBusyChanged(bool value)
    {
        SaveCommand.NotifyCanExecuteChanged();
        FdtdRun.RefreshCommandStates();
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task Save() => _work.RunAsync(stop => SaveCoreAsync(stop));

    /// <summary>Saves through editor validation with revocable automation commit permission.</summary>
    public Task SaveSourceAsync(CAP_Contracts.ICommitPermission permission, CancellationToken cancellationToken) =>
        _work.RunAsync(async stop =>
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop, cancellationToken);
            await SaveCoreAsync(linked.Token, permission);
        });

    private async Task SaveCoreAsync(CancellationToken stop, CAP_Contracts.ICommitPermission? permission = null)
    {
        if (_work.IsStopping || IsBusy) return;
        var name = ComponentName?.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            StatusText = LocalizationService.Instance.Translate("NewComp.EnterNameBeforeSaving");
            return;
        }
        var pdk = SelectedCustomPdk;
        if (IsRecovery && (name != _editingOriginalName || !PathsEqual(pdk?.FilePath, _editOriginalPdkFilePath)))
        {
            StatusText = LocalizationService.Instance.Translate("PdkRecovery.KeepIdentity");
            return;
        }
        if (pdk is null)
        {
            StatusText = LocalizationService.Instance.Translate("NewComp.SelectPdkBeforeSaving");
            return;
        }

        MigratedFromPdkName = null;
        RenamedAwayComponentName = null;
        // While a bundled fork is pending, the "original" is the read-only built-in PDK — a save
        // into a different PDK is a copy-out, never a migration that would remove the original.
        var isMigration = IsEditMode
            && !HasPendingBundledFork
            && _editOriginalPdkFilePath is not null
            && !PathsEqual(_editOriginalPdkFilePath, pdk.FilePath);
        if (isMigration &&
            !string.Equals(_editOriginalProcessName, SelectedProcess?.Name, StringComparison.OrdinalIgnoreCase))
        {
            StatusText = string.Format(
                LocalizationService.Instance.Translate("NewComp.CannotMoveDifferentProcess"),
                name, pdk.Name, SelectedProcess?.Name, _editOriginalProcessName);
            return;
        }

        IsBusy = true;
        try
        {
            if (!await EnsurePreviewAsync(stop) || _lastPreview is not { Success: true } preview)
            {
                return;
            }

            _work.ThrowIfStopping();

            var reference = BuildReference();
            // A fresh compute/import wins; otherwise an unchanged-geometry same-PDK edit keeps
            // the stored matrix verbatim (never silently wiped) provided it still resolves
            // against the rendered pins. Everything else saves a black box — no invented physics.
            var keepStored = _computedModel is null
                && CanKeepLoadedSMatrix
                && LoadedSMatrixResolvesAgainstPins(preview.Pins.Select(p => p.Name));
            var sMatrix = _computedModel is not null
                ? FdtdSMatrixToDraftConverter.FromFdtd(_computedModel)
                : keepStored
                    ? _loadedSMatrixDraft
                    : FdtdSMatrixToDraftConverter.BlackBox();
            var droppedStoredSMatrix = _computedModel is null && !keepStored && _loadedSMatrixDraft is not null;
            var backend = SelectedBackend == GeometryBackend.GdsFactory ? "gdsfactory" : "nazca";
            var draft = CustomComponentDraftFactory.Build(name, reference, preview, sMatrix, Code, backend);

            var isSelfEdit = IsEditMode && !isMigration &&
                string.Equals(name, _editingOriginalName, StringComparison.OrdinalIgnoreCase);
            // The deferred fork-on-save: the target file does not exist until now, so probe
            // name collisions against the bundled source the fork will be copied from.
            var executesPendingFork = HasPendingBundledFork
                && _pendingForkTargetPath is not null
                && PathsEqual(pdk.FilePath, _pendingForkTargetPath);
            var collisionProbePath = executesPendingFork ? _pendingForkSourcePath! : pdk.FilePath;
            if (!isSelfEdit && _store.ComponentExistsInFile(collisionProbePath, name) && !await ConfirmCollision(name, pdk.Name))
            {
                return;
            }
            _work.ThrowIfStopping();
            stop.ThrowIfCancellationRequested();
            void CommitSave()
            {
                if (executesPendingFork)
                {
                    _store.ForkBundledPdk(_pendingForkSourcePath!, pdk.Name);
                }
                SavedFilePath = _store.AppendToExistingPdk(pdk.FilePath, draft);
                SavedDraft = draft;
                // Only a save that actually executed the deferred fork may shadow the bundled
                // PDK in the library — a mere name match must not.
                SavedViaPendingBundledFork = executesPendingFork;
                if (executesPendingFork)
                {
                    // From here on this session edits the user's copy directly.
                    _pendingForkSourcePath = null;
                    _pendingForkTargetPath = null;
                }

                if (isMigration && TryRemoveFromOriginalPdk(_editingOriginalName ?? name))
                {
                    MigratedFromPdkName = _editOriginalPdkName;
                    MigratedFromComponentName = _editingOriginalName ?? name;
                    _editOriginalPdkFilePath = pdk.FilePath;
                    _editOriginalPdkName = pdk.Name;
                    _editOriginalProcessName = SelectedProcess?.Name;
                    _editingOriginalName = name;
                }
                else if (!isMigration && IsEditMode && _editingOriginalName is not null
                         && !string.Equals(name, _editingOriginalName, StringComparison.OrdinalIgnoreCase))
                {
                    // Same-PDK rename: AppendToExistingPdk keyed on the NEW name, so the old-named
                    // entry would orphan in the file (and library) without this removal.
                    TryRemoveRenamedOriginal(pdk.FilePath, _editingOriginalName);
                    RenamedAwayComponentName = _editingOriginalName;
                    _editingOriginalName = name;
                }

                // A migration whose removal threw already set an explanatory StatusText (the component
                // now lives in both PDKs) — don't overwrite it with a plain save-success message.
                if (!isMigration || MigratedFromPdkName != null)
                {
                    var dropNote = droppedStoredSMatrix
                        ? LocalizationService.Instance.Translate("NewComp.DroppedSMatrixNote")
                        : "";
                    StatusText = MigratedFromPdkName != null
                        ? string.Format(LocalizationService.Instance.Translate("NewComp.Moved"), name, pdk.Name, dropNote)
                        : _computedModel is not null
                            ? LocalizationService.Instance.Translate("NewComp.SavedWithFdtd")
                            : sMatrix is not null
                                ? LocalizationService.Instance.Translate("NewComp.SavedKeptStored")
                                : string.Format(
                                    LocalizationService.Instance.Translate("NewComp.SavedBlackBox"), dropNote, StatusText).Trim();
                }
                Saved?.Invoke(this, EventArgs.Empty);
            }
            if (permission is null) CommitSave(); else permission.Commit(CommitSave);
        }
        catch (OperationCanceledException) when (_work.IsStopping || stop.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (_work.IsStopping) return;
            // Without this catch the AsyncRelayCommand swallows the fault and Save looks like it
            // did nothing — e.g. when the fork file was trashed underneath an open editor.
            StatusText = string.Format(LocalizationService.Instance.Translate("NewComp.SaveFailed"), ex.Message);
            _errorConsole?.LogError($"Saving component '{name}' to PDK '{pdk.Name}' failed", ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static bool PathsEqual(string? a, string? b) =>
        a != null && b != null &&
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    private bool TryRemoveFromOriginalPdk(string name)
    {
        try
        {
            _store.RemoveComponent(_editOriginalPdkFilePath!, name);
            return true;
        }
        catch (Exception ex)
        {
            StatusText = string.Format(
                LocalizationService.Instance.Translate("NewComp.SavedButOriginalRemoveFailed"),
                SelectedCustomPdk?.Name, _editOriginalPdkName, ex.Message);
            return false;
        }
    }

    private void TryRemoveRenamedOriginal(string filePath, string originalName)
    {
        try
        {
            _store.RemoveComponent(filePath, originalName);
        }
        catch (Exception ex)
        {
            _errorConsole?.LogError(
                $"Renamed component saved, but removing the old entry '{originalName}' failed: {ex.Message}", ex);
        }
    }

    private async Task<bool> ConfirmCollision(string componentName, string targetName)
    {
        if (ConfirmOverwrite is null)
        {
            StatusText = string.Format(
                LocalizationService.Instance.Translate("NewComp.AlreadyExists"), componentName, targetName);
            return false;
        }
        var approved = await ConfirmOverwrite(componentName, targetName);
        _work.ThrowIfStopping();
        if (!approved)
        {
            StatusText = LocalizationService.Instance.Translate("NewComp.SaveCancelled");
            return false;
        }
        return true;
    }
}
