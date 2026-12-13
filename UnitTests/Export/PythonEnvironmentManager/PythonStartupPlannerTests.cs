using CAP_Core.Export.PythonEnvironmentManager;
using Shouldly;

namespace UnitTests.Export.PythonEnvironmentManager;

public class PythonStartupPlannerTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NoPreference_ProvisionsAndActivates(string? preferred) =>
        PythonStartupPlanner.Decide(preferred, false, ExternalInterpreterState.Unknown)
            .ShouldBe(PythonStartupAction.ProvisionAndActivate);

    [Theory]
    [InlineData(ExternalInterpreterState.Missing)]
    [InlineData(ExternalInterpreterState.LacksPackages)]
    [InlineData(ExternalInterpreterState.Usable)]
    [InlineData(ExternalInterpreterState.Unknown)]
    public void ManagedPreference_IsRepairedAndActivated(ExternalInterpreterState state) =>
        PythonStartupPlanner.Decide("/envs/nazca/bin/python", true, state)
            .ShouldBe(PythonStartupAction.ProvisionAndActivate);

    [Fact]
    public void StaleExternalPreference_NoLongerBlocksSetup() =>
        PythonStartupPlanner.Decide("/gone/bin/python3", false, ExternalInterpreterState.Missing)
            .ShouldBe(PythonStartupAction.ProvisionAndActivate);

    [Fact]
    public void IncompleteExternalInterpreter_GetsManagedAlternativeButStaysSelected() =>
        PythonStartupPlanner.Decide("/usr/bin/python3", false, ExternalInterpreterState.LacksPackages)
            .ShouldBe(PythonStartupAction.ProvisionKeepSelection);

    [Theory]
    [InlineData(ExternalInterpreterState.Usable)]
    [InlineData(ExternalInterpreterState.Unknown)]
    public void WorkingOrUncheckedExternalInterpreter_IsKept(ExternalInterpreterState state) =>
        PythonStartupPlanner.Decide("/usr/bin/python3", false, state).ShouldBe(PythonStartupAction.KeepExternal);
}
