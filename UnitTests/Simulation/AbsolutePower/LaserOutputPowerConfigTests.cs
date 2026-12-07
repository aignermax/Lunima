using System.Numerics;
using CAP.Avalonia.Commands;
using CAP.Avalonia.ViewModels.Canvas;
using CAP.Avalonia.ViewModels.Simulation;
using Shouldly;
using Xunit;
using static UnitTests.Simulation.Snapshots.SnapshotPhysicsOracle;

namespace UnitTests.Simulation.AbsolutePower;

/// <summary>The laser output power in mW on the light-source configuration and its core component.</summary>
public class LaserOutputPowerConfigTests
{
    [Fact]
    public void Default_IsOneMilliwatt_EmittingZeroDbm()
    {
        var laser = new LaserConfig();

        laser.OutputPowerMw.ShouldBe(1.0);
        laser.EmittedPowerMw.ShouldBe(1.0);
        laser.EmittedPowerDbm.ShouldBe(0.0, 1e-12);
        CreateComponent(2).LaserOutputPowerMw.ShouldBe(1.0);
    }

    [Fact]
    public void OutputPower_LivesOnTheCoreComponent_AndSurvivesViewModelRecreation()
    {
        var component = CreateComponent(2);
        new LaserConfig(component).OutputPowerMw = 2.5;

        component.LaserOutputPowerMw.ShouldBe(2.5);
        new LaserConfig(component).OutputPowerMw.ShouldBe(2.5);
    }

    [Fact]
    public void ClonedComponent_KeepsItsLaserPower()
    {
        var component = CreateComponent(2, (0, 1, Complex.One));
        component.LaserOutputPowerMw = 7.5;

        var clone = (CAP_Core.Components.Core.Component)component.Clone();

        clone.LaserOutputPowerMw.ShouldBe(7.5);
    }

    [Fact]
    public void EmittedPower_IsNormalizedInputPowerTimesLaserPower()
    {
        var laser = new LaserConfig { OutputPowerMw = 4.0, InputPower = 0.5 };

        laser.EmittedPowerMw.ShouldBe(2.0, 1e-12);
        laser.EmittedPowerDbm.ShouldBe(10 * Math.Log10(2.0), 1e-12);
    }

    /// <summary>Switching the laser off and on updates both power displays without losing its settings.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TogglingLaser_UpdatesEmittedPowerAndNotifiesBothDisplays(bool componentBacked)
    {
        var laser = new LaserConfig(componentBacked ? CreateComponent(2) : null)
        {
            OutputPowerMw = 4.0, InputPower = 0.5,
        };
        var changed = new List<string?>();
        laser.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        laser.IsEnabled = false;

        laser.EmittedPower.Milliwatts.ShouldBe(0.0);
        laser.EmittedPowerMw.ShouldBe(0.0);
        laser.EmittedPowerDbm.ShouldBe(double.NegativeInfinity);
        changed.ShouldContain(nameof(LaserConfig.EmittedPowerMw));
        changed.ShouldContain(nameof(LaserConfig.EmittedPowerDbm));
        laser.OutputPowerMw.ShouldBe(4.0);
        laser.InputPower.ShouldBe(0.5);
        changed.Clear();

        laser.IsEnabled = true;

        laser.EmittedPowerMw.ShouldBe(2.0);
        laser.EmittedPowerDbm.ShouldBe(10 * Math.Log10(2.0), 1e-12);
        changed.ShouldContain(nameof(LaserConfig.EmittedPowerMw));
        changed.ShouldContain(nameof(LaserConfig.EmittedPowerDbm));
    }

    [Fact]
    public void ChangingEitherPower_NotifiesTheEmittedPower()
    {
        var laser = new LaserConfig();
        var changed = new List<string?>();
        laser.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        laser.OutputPowerMw = 3.0;
        laser.InputPower = 0.5;

        changed.ShouldBe(new[]
        {
            nameof(LaserConfig.OutputPowerMw), nameof(LaserConfig.EmittedPowerMw), nameof(LaserConfig.EmittedPowerDbm),
            nameof(LaserConfig.EmittedPowerMw), nameof(LaserConfig.EmittedPowerDbm), nameof(LaserConfig.InputPower),
        }, ignoreOrder: true);
    }

    [Theory]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void UnphysicalPower_IsRejected_AndLeavesTheComponentUnchanged(double milliwatts)
    {
        var component = CreateComponent(2);
        var laser = new LaserConfig(component);

        Should.Throw<ArgumentOutOfRangeException>(() => laser.OutputPowerMw = milliwatts);
        Should.Throw<ArgumentOutOfRangeException>(() => component.LaserOutputPowerMw = milliwatts);
        component.LaserOutputPowerMw.ShouldBe(1.0);
    }

    [Theory]
    [InlineData(nameof(LaserConfig.InputPower), true)]
    [InlineData(nameof(LaserConfig.OutputPowerMw), true)]
    [InlineData(nameof(LaserConfig.EmittedPowerMw), true)]
    [InlineData(nameof(LaserConfig.EmittedPowerDbm), true)]
    [InlineData(nameof(LaserConfig.WavelengthNm), false)]
    [InlineData(nameof(LaserConfig.IsEnabled), false)]
    [InlineData(null, false)]
    public void PowerOnlyProperties_SkipTheNormalizedOverlayResimulation(string? property, bool powerOnly)
    {
        LaserConfig.IsPowerOnlyProperty(property).ShouldBe(powerOnly);
    }

    [Fact]
    public void ConfigureLightSourceCommand_SetsAndUndoesTheLaserPower()
    {
        var component = CreateComponent(2, (0, 1, Complex.One));
        component.IsUserMarkedLightSource = true;
        var source = new ComponentViewModel(component);
        var command = new ConfigureLightSourceCommand(source, null, null, null, outputPowerMw: 5.0);

        command.Execute();
        source.LaserConfig!.OutputPowerMw.ShouldBe(5.0);
        command.Undo();
        source.LaserConfig.OutputPowerMw.ShouldBe(1.0);
    }
}
