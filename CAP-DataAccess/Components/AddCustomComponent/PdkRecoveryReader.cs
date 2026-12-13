using CAP_DataAccess.Components.ComponentDraftMapper;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;

namespace CAP_DataAccess.Components.AddCustomComponent;

/// <summary>Reads recovery metadata without executing code or producing a writable tolerant draft.</summary>
internal static class PdkRecoveryReader
{
    internal static PdkComponentRecovery? Read(PdkLoader loader, string path)
    {
        var pdk = loader.LoadFromFileUnvalidated(path);
        if (pdk.Process is null && !pdk.ProcessAgnostic) return null;
        var components = pdk.Components;
        PdkComponentRecovery? recovery = null;
        foreach (var component in components)
        {
            pdk.Components = new() { component };
            try { loader.ValidateForEditing(pdk); }
            catch (PdkValidationException error)
            {
                if (recovery != null || string.IsNullOrWhiteSpace(component.RawCode)
                    || component.RawCodeBackend is not ("gdsfactory" or "nazca")
                    || components.Count(c => string.Equals(c.Name, component.Name, StringComparison.OrdinalIgnoreCase)) != 1)
                    return null;
                var failures = error.Errors.Select(PdkPinBoundsFailure.Parse).ToArray();
                if (failures.Any(f => f is null)) return null;
                recovery = new(new(pdk.Name, path, pdk.Process), component, failures.Select(f => f!).ToArray());
            }
        }
        return recovery;
    }
}
