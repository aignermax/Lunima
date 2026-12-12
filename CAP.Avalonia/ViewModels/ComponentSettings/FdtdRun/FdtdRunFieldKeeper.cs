using CAP.Avalonia.ViewModels.ComponentSettings.FieldView;
using CAP_Core;
using CAP_Core.Solvers.Fdtd;
using CAP_Core.Solvers.Fdtd.FieldView;

namespace CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;

/// <summary>
/// Keeps the light field of the last FDTD run next to its S-matrix. A run's field is
/// budget-checked and stored per user (never inside the design); reopening a host shows
/// the stored field of its S-matrix scope again.
/// </summary>
internal sealed class FdtdRunFieldKeeper(FdtdFieldViewModel view, FdtdFieldStore? store, ErrorConsoleService? errorConsole)
{
    /// <summary>Shows the field stored for <paramref name="scopeKey"/>, if any.</summary>
    public Task LoadStoredAsync(string scopeKey)
    {
        if (store == null || string.IsNullOrEmpty(scopeKey))
            return view.ShowAsync(null, null);

        var field = store.TryLoad(scopeKey, out var error);
        if (error != null)
            errorConsole?.LogWarning(error);
        return view.ShowAsync(field, FdtdFieldPowerCheck.EvaluateStored(field?.PortPower));
    }

    /// <summary>
    /// Stamps the run's |S21|² onto the field, stores it within the size budget and shows
    /// it. A field that cannot be stored is still shown for this session, never dropped silently.
    /// </summary>
    public async Task ShowRunFieldAsync(FdtdSMatrixResult result, string scopeKey, string displayName)
    {
        if (result.SetupError != null)
            errorConsole?.LogWarning($"FDTD setup for '{displayName}' failed: {result.SetupError}");
        if (result.FieldError != null)
            errorConsole?.LogWarning($"FDTD field capture for '{displayName}' failed: {result.FieldError}");
        if (result.Field is not { } field)
        {
            await DiscardAsync(scopeKey, displayName);
            view.IsUnavailable = result.FieldError != null;
            return;
        }

        var check = FdtdFieldPowerCheck.Evaluate(field.PortPower, result);
        var stamped = StampSMatrix(field, check);
        int? bytes = null;
        if (store != null && !string.IsNullOrEmpty(scopeKey))
        {
            try
            {
                (stamped, var size) = await Task.Run(() => store.Save(scopeKey, stamped));
                bytes = size;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                errorConsole?.LogWarning($"FDTD field for '{displayName}' was not stored: {ex.Message}");
            }
        }
        await view.ShowAsync(stamped, check, bytes);
    }

    /// <summary>
    /// Forgets the shown and stored field once the S-matrix it explained is replaced
    /// (a run without field, an imported file, all entries deleted): an old field with an
    /// "agrees" check next to a different S-matrix would be misleading.
    /// </summary>
    public async Task DiscardAsync(string scopeKey, string displayName)
    {
        if (store != null && !string.IsNullOrEmpty(scopeKey))
        {
            try
            {
                await Task.Run(() => store.Delete(scopeKey));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                errorConsole?.LogWarning($"Outdated FDTD field for '{displayName}' could not be removed: {ex.Message}");
            }
        }
        await view.ShowAsync(null, null);
    }

    private static FdtdFieldData StampSMatrix(FdtdFieldData field, FdtdFieldPowerCheckResult? check)
    {
        if (check == null || field.PortPower == null)
            return field;
        return field with { PortPower = field.PortPower with { SMatrixTransmission = check.SMatrixTransmission } };
    }
}
