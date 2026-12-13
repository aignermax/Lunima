namespace CAP_Core.Export.PythonEnvironmentManager;

/// <summary>What a selected interpreter outside Lunima's managed directory can do.</summary>
public enum ExternalInterpreterState
{
    /// <summary>The interpreter file no longer exists or no longer starts (stale preference).</summary>
    Missing,

    /// <summary>The interpreter starts but cannot import Nazca or gdsfactory.</summary>
    LacksPackages,

    /// <summary>The interpreter imports Nazca and gdsfactory.</summary>
    Usable,

    /// <summary>The check could not finish (for example a probe timeout); nothing is concluded.</summary>
    Unknown,
}

/// <summary>What the first-start Python setup does.</summary>
public enum PythonStartupAction
{
    /// <summary>Reuse or provision a managed environment and activate it.</summary>
    ProvisionAndActivate,

    /// <summary>Provision a managed environment but leave the user's interpreter selected.</summary>
    ProvisionKeepSelection,

    /// <summary>Leave everything as it is: the selected interpreter already works.</summary>
    KeepExternal,
}

/// <summary>
/// Startup decision for the managed Python environment. A missing or incomplete interpreter must
/// never block setup silently; a working one the user selected is never replaced.
/// </summary>
public static class PythonStartupPlanner
{
    /// <summary>Decides the startup action for the current interpreter preference.</summary>
    /// <param name="preferredPath">The persisted interpreter preference, or null/empty for none.</param>
    /// <param name="preferredIsManaged">True when the preference is a Lunima-managed environment.</param>
    /// <param name="external">State of a preferred interpreter outside the managed directory.</param>
    public static PythonStartupAction Decide(string? preferredPath, bool preferredIsManaged,
        ExternalInterpreterState external)
    {
        if (string.IsNullOrWhiteSpace(preferredPath) || preferredIsManaged)
            return PythonStartupAction.ProvisionAndActivate;
        return external switch
        {
            ExternalInterpreterState.Missing => PythonStartupAction.ProvisionAndActivate,
            ExternalInterpreterState.LacksPackages => PythonStartupAction.ProvisionKeepSelection,
            _ => PythonStartupAction.KeepExternal,
        };
    }
}
