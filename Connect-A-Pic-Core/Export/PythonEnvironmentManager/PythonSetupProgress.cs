namespace CAP_Core.Export.PythonEnvironmentManager;

/// <summary>
/// Completion of a managed Python setup in percent (0–100). A provisioner reports it in addition
/// to its text messages when the progress sink passed to
/// <see cref="IManagedPythonProvisioner.ProvisionAsync"/> also implements
/// <see cref="IProgress{T}"/> of this type.
/// </summary>
/// <param name="Percent">Completed share of the setup, 0–100.</param>
public readonly record struct PythonSetupProgress(int Percent);
