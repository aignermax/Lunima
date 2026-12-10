using CAP.Avalonia.Services.Solvers;
using CAP_Core.Solvers.Fdtd.RunPlanning;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.RunPlanning;

/// <summary>Memory limit of FDTD runs: Docker's VM memory where it exists, host RAM otherwise.</summary>
public class FdtdMemoryBudgetTests
{
    private const long Gigabyte = 1L << 30;

    [Fact]
    public async Task EngineMemory_ReplacesHostRamOnceKnown()
    {
        var budget = new FdtdMemoryBudget(_ => Task.FromResult<long?>(8 * Gigabyte), () => 64 * Gigabyte);

        budget.AvailableBytes.ShouldBe(64 * Gigabyte, "host RAM until Docker answered");
        (await budget.ResolveAsync()).ShouldBe(8 * Gigabyte);
        budget.AvailableBytes.ShouldBe(8 * Gigabyte);
        budget.IsEngineLimit.ShouldBeTrue();
    }

    [Fact]
    public async Task FailingOrSilentEngine_FallsBackToHostRam()
    {
        var failing = new FdtdMemoryBudget(_ => throw new InvalidOperationException("no docker"), () => 16 * Gigabyte);
        var silent = new FdtdMemoryBudget(_ => Task.FromResult<long?>(null), () => 16 * Gigabyte);

        (await failing.ResolveAsync()).ShouldBe(16 * Gigabyte);
        (await silent.ResolveAsync()).ShouldBe(16 * Gigabyte);
        failing.IsEngineLimit.ShouldBeFalse();
    }

    [Fact]
    public async Task NoEngine_UsesHostRam()
    {
        var budget = new FdtdMemoryBudget(null, () => 32 * Gigabyte);

        (await budget.ResolveAsync()).ShouldBe(32 * Gigabyte);
    }

    [Fact]
    public async Task Engine_IsAskedOnlyOnce()
    {
        var calls = 0;
        var budget = new FdtdMemoryBudget(_ => { calls++; return Task.FromResult<long?>(Gigabyte); }, () => 2 * Gigabyte);

        await Task.WhenAll(budget.ResolveAsync(), budget.ResolveAsync());
        await budget.ResolveAsync();

        calls.ShouldBe(1);
    }

    [Theory]
    [InlineData("8233689088\n", 8233689088L)]
    [InlineData("  16777216000 ", 16777216000L)]
    [InlineData("", null)]
    [InlineData("0", null)]
    [InlineData("Cannot connect to the Docker daemon", null)]
    public void DockerInfoOutput_IsParsedToBytes(string stdout, long? expected)
    {
        DockerMemoryProbe.Parse(stdout).ShouldBe(expected);
    }
}
