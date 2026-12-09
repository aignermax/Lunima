using System.Numerics;
using CAP_Core.Components.Core;
using CAP_Core.LightCalculation;
using CAP_Core.LightCalculation.Amplification;
using Shouldly;
using Xunit;

namespace UnitTests.LightCalculation.Amplification;

/// <summary>
/// Declared gain elements pass the passivity checks up to their declared gain and fail above
/// it; undeclared components keep the strict passive behaviour.
/// </summary>
public class DeclaredGainPassivityTests
{
    private static readonly SoaDescription Soa20Db = new(20, 10, 7, 1550, "generic", "Test amplifier");

    private static SMatrix Matrix(IReadOnlyList<Guid> pins, params (Guid From, Guid To, Complex Value)[] transfers)
    {
        var matrix = new SMatrix(pins.ToList(), new());
        matrix.SetValues(transfers.ToDictionary(t => (t.From, t.To), t => t.Value));
        return matrix;
    }

    private static TransitiveClosureContext Context(Guid instance, Guid[] pins, double? declaredFieldGain,
        IReadOnlyCollection<Guid>? observable = null) => new()
    {
        PinOwnerNames = pins.ToDictionary(p => p, _ => "SOA"),
        PinOwnerInstanceIds = pins.ToDictionary(p => p, _ => instance),
        DeclaredFieldGainByInstance = declaredFieldGain is { } g ? new Dictionary<Guid, double> { [instance] = g } : null,
        ExternallyObservablePinIds = observable,
        WavelengthNm = 1550,
    };

    [Fact]
    public void DeclaredAmplifierAtItsGain_Passes()
    {
        var (pIn, pOut, soa) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var matrix = Matrix(new[] { pIn, pOut }, (pIn, pOut, new Complex(10, 0)));
        var closure = TransitiveSMatrixCalculator.Compute(matrix,
            Context(soa, new[] { pIn, pOut }, Soa20Db.MaxFieldGain, new[] { pIn, pOut }));
        closure.GetNonNullValues()[(pIn, pOut)].Magnitude.ShouldBe(10, 1e-9);
    }

    [Fact]
    public void DeclaredAmplifierAboveItsGain_FailsNamingTheDeclaration()
    {
        var (pIn, pOut, soa) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var matrix = Matrix(new[] { pIn, pOut }, (pIn, pOut, new Complex(12, 0)));
        var ex = Should.Throw<NonConvergentCircuitException>(() =>
            TransitiveSMatrixCalculator.Compute(matrix, Context(soa, new[] { pIn, pOut }, Soa20Db.MaxFieldGain)));
        ex.Kind.ShouldBe(NonConvergentCircuitKind.NonPassiveComponent);
        ex.ComponentName.ShouldBe("SOA");
        ex.Message.ShouldContain("declared amplifier gain");
        ex.ExcessPercent!.Value.ShouldBe(20, 1e-6);
    }

    [Fact]
    public void UndeclaredComponentWithGain_FailsExactlyAsBefore()
    {
        var (pIn, pOut, instance) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var matrix = Matrix(new[] { pIn, pOut }, (pIn, pOut, new Complex(10, 0)));
        var ex = Should.Throw<NonConvergentCircuitException>(() =>
            TransitiveSMatrixCalculator.Compute(matrix, Context(instance, new[] { pIn, pOut }, null)));
        ex.Kind.ShouldBe(NonConvergentCircuitKind.NonPassiveComponent);
        ex.Message.ShouldContain("exceeds passivity by 900.0%");
        ex.Message.ShouldNotContain("declared");
    }

    [Fact]
    public void DeclarationOfAnotherInstance_DoesNotExemptThisOne()
    {
        var (pIn, pOut, instance) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var matrix = Matrix(new[] { pIn, pOut }, (pIn, pOut, new Complex(10, 0)));
        var context = Context(instance, new[] { pIn, pOut }, null) with
        {
            DeclaredFieldGainByInstance = new Dictionary<Guid, double> { [Guid.NewGuid()] = 10 },
        };
        Should.Throw<NonConvergentCircuitException>(() => TransitiveSMatrixCalculator.Compute(matrix, context))
            .Message.ShouldContain("exceeds passivity");
    }

    [Fact]
    public void EnergyGuard_ToleratedPassiveNoise_StillAbortsWithAnUnrelatedAmplifierPresent()
    {
        // Two measured couplers inside the noise band (σ = 1.0045 each) in series: |H| ≈ 1.009 at
        // the ports. An unconnected, declared SOA elsewhere must not relax this transfer's bound.
        var (aIn, aOut, bIn, bOut, sIn, sOut) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var (a, b, soa) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var matrix = Matrix(new[] { aIn, aOut, bIn, bOut, sIn, sOut },
            (aIn, aOut, new Complex(1.0045, 0)), (aOut, bIn, new Complex(1, 0)), (bIn, bOut, new Complex(1.0045, 0)),
            (sIn, sOut, new Complex(10, 0)));
        var context = new TransitiveClosureContext
        {
            PinOwnerNames = new Dictionary<Guid, string> { [aIn] = "DC1", [aOut] = "DC1", [bIn] = "DC2", [bOut] = "DC2", [sIn] = "SOA", [sOut] = "SOA" },
            PinOwnerInstanceIds = new Dictionary<Guid, Guid> { [aIn] = a, [aOut] = a, [bIn] = b, [bOut] = b, [sIn] = soa, [sOut] = soa },
            DeclaredFieldGainByInstance = new Dictionary<Guid, double> { [soa] = 10 },
            ExternallyObservablePinIds = new[] { aIn, bOut, sIn, sOut },
            PassivityWarningSink = _ => { },
        };
        var ex = Should.Throw<NonConvergentCircuitException>(() => TransitiveSMatrixCalculator.Compute(matrix, context));
        ex.Kind.ShouldBe(NonConvergentCircuitKind.EnergyFabricated);
        ex.Message.ShouldContain("passive circuit cannot output more light");
    }

    [Fact]
    public void EnergyGuard_TransferThroughTheAmplifier_IsBoundedByItsGainOnly()
    {
        // Passive part with tolerated noise downstream of the SOA: 10 · 1.0045 exceeds the SOA's own
        // gain, so the noise still cannot surface as a result, now with the amplifier message.
        var (sIn, sOut, aIn, aOut, soa, a) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var matrix = Matrix(new[] { sIn, sOut, aIn, aOut },
            (sIn, sOut, new Complex(10, 0)), (sOut, aIn, new Complex(1, 0)), (aIn, aOut, new Complex(1.0045, 0)));
        var context = new TransitiveClosureContext
        {
            PinOwnerNames = new Dictionary<Guid, string> { [sIn] = "SOA", [sOut] = "SOA", [aIn] = "DC", [aOut] = "DC" },
            PinOwnerInstanceIds = new Dictionary<Guid, Guid> { [sIn] = soa, [sOut] = soa, [aIn] = a, [aOut] = a },
            DeclaredFieldGainByInstance = new Dictionary<Guid, double> { [soa] = 10 },
            ExternallyObservablePinIds = new[] { sIn, aOut },
            PassivityWarningSink = _ => { },
        };
        var ex = Should.Throw<NonConvergentCircuitException>(() => TransitiveSMatrixCalculator.Compute(matrix, context));
        ex.Kind.ShouldBe(NonConvergentCircuitKind.EnergyFabricated);
        ex.Message.ShouldContain("declared amplifiers on its paths");
    }

    [Fact]
    public void SelfConnectionIntoADeclaredBlock_CannotAmplify()
    {
        // SOA output wired back into its own input with |t| = 1.2: the block SVD (bound 10) would
        // accept it, the connection rule must not.
        var (aIn, aOut, soa) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var matrix = Matrix(new[] { aIn, aOut }, (aIn, aOut, new Complex(10, 0)), (aOut, aIn, new Complex(1.2, 0)));
        var context = new TransitiveClosureContext
        {
            PinOwnerNames = new Dictionary<Guid, string> { [aIn] = "SOA", [aOut] = "SOA" },
            PinOwnerInstanceIds = new Dictionary<Guid, Guid> { [aIn] = soa, [aOut] = soa },
            DeclaredFieldGainByInstance = new Dictionary<Guid, double> { [soa] = 10 },
            InFlowPinIds = new[] { aIn },
        };
        Should.Throw<NonConvergentCircuitException>(() => TransitiveSMatrixCalculator.Compute(matrix, context))
            .Kind.ShouldBe(NonConvergentCircuitKind.ConnectionGain);
    }

    [Fact]
    public void EnergyGuard_ConnectionCannotAmplifyEvenWithDeclaredGainElsewhere()
    {
        // SOA (declared, ×10) followed by a connection weight > 1: the connection check stays strict.
        var (aIn, aOut, bIn, soa, sink) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var matrix = Matrix(new[] { aIn, aOut, bIn }, (aIn, aOut, new Complex(10, 0)), (aOut, bIn, new Complex(1.2, 0)));
        var context = new TransitiveClosureContext
        {
            PinOwnerNames = new Dictionary<Guid, string> { [aIn] = "SOA", [aOut] = "SOA", [bIn] = "Sink" },
            PinOwnerInstanceIds = new Dictionary<Guid, Guid> { [aIn] = soa, [aOut] = soa, [bIn] = sink },
            DeclaredFieldGainByInstance = new Dictionary<Guid, double> { [soa] = 10 },
        };
        Should.Throw<NonConvergentCircuitException>(() => TransitiveSMatrixCalculator.Compute(matrix, context))
            .Kind.ShouldBe(NonConvergentCircuitKind.ConnectionGain);
    }

    [Fact]
    public void FeedForwardChain_WithAmplifierAndLoss_ComputesTheProduct()
    {
        var (aIn, aOut, bIn, bOut, soa, att) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var matrix = Matrix(new[] { aIn, aOut, bIn, bOut },
            (aIn, aOut, new Complex(10, 0)), (aOut, bIn, new Complex(0.9, 0)), (bIn, bOut, new Complex(0.5, 0)));
        var context = new TransitiveClosureContext
        {
            PinOwnerNames = new Dictionary<Guid, string> { [aIn] = "SOA", [aOut] = "SOA", [bIn] = "Att", [bOut] = "Att" },
            PinOwnerInstanceIds = new Dictionary<Guid, Guid> { [aIn] = soa, [aOut] = soa, [bIn] = att, [bOut] = att },
            DeclaredFieldGainByInstance = new Dictionary<Guid, double> { [soa] = 10 },
            ExternallyObservablePinIds = new[] { aIn, bOut },
        };
        TransitiveSMatrixCalculator.Compute(matrix, context).GetNonNullValues()[(aIn, bOut)].Magnitude
            .ShouldBe(4.5, 1e-9);
    }

    [Fact]
    public void LoopAboveLasingThreshold_IsRejectedNamingTheLoopAndItsSpectralRadius()
    {
        // SOA ×10 feeding back to its own input through 0.2: round trip 2, spectral radius sqrt(2).
        var (aIn, aOut, soa) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var matrix = Matrix(new[] { aIn, aOut }, (aIn, aOut, new Complex(10, 0)), (aOut, aIn, new Complex(0.2, 0)));
        var context = new TransitiveClosureContext
        {
            PinOwnerNames = new Dictionary<Guid, string> { [aIn] = "SOA", [aOut] = "SOA" },
            PinOwnerInstanceIds = new Dictionary<Guid, Guid> { [aIn] = soa, [aOut] = soa },
            DeclaredFieldGainByInstance = new Dictionary<Guid, double> { [soa] = 10 },
            InFlowPinIds = new[] { aIn },
            WavelengthNm = 1550,
        };
        var ex = Should.Throw<NonConvergentCircuitException>(() => TransitiveSMatrixCalculator.Compute(matrix, context));
        ex.Kind.ShouldBe(NonConvergentCircuitKind.ResonantLoop);
        ex.Message.ShouldContain("through 'SOA'");
        ex.Message.ShouldContain("spectral radius");
        ex.Message.ShouldContain("1.414");
    }

    [Fact]
    public void LoopBelowLasingThreshold_IsSolvedAndItsResonantEnhancementIsAllowedAtThePorts()
    {
        var (aIn, aOut, soa) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var matrix = Matrix(new[] { aIn, aOut }, (aIn, aOut, new Complex(10, 0)), (aOut, aIn, new Complex(0.05, 0)));
        var context = new TransitiveClosureContext
        {
            PinOwnerNames = new Dictionary<Guid, string> { [aIn] = "SOA", [aOut] = "SOA" },
            PinOwnerInstanceIds = new Dictionary<Guid, Guid> { [aIn] = soa, [aOut] = soa },
            DeclaredFieldGainByInstance = new Dictionary<Guid, double> { [soa] = 10 },
            InFlowPinIds = new[] { aIn },
            ExternallyObservablePinIds = new[] { aIn, aOut },
        };
        // Σ (10·0.05)^k: transfer aIn→aOut = 10 / (1 − 0.5) = 20, above the gain product 10.
        TransitiveSMatrixCalculator.Compute(matrix, context).GetNonNullValues()[(aIn, aOut)].Magnitude
            .ShouldBe(20, 1e-9);
    }

    [Fact]
    public void PassiveLoop_IsNotExaminedForLasing_WhenTheAmplifierIsElsewhere()
    {
        // A passive ring (round trip 0.81) and a separate SOA: solves without a lasing verdict.
        var (r1, r2, sIn, sOut, ring, soa) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var matrix = Matrix(new[] { r1, r2, sIn, sOut },
            (r1, r2, new Complex(0.9, 0)), (r2, r1, new Complex(0.9, 0)), (sIn, sOut, new Complex(10, 0)));
        var context = new TransitiveClosureContext
        {
            PinOwnerNames = new Dictionary<Guid, string> { [r1] = "Ring", [r2] = "Ring", [sIn] = "SOA", [sOut] = "SOA" },
            PinOwnerInstanceIds = new Dictionary<Guid, Guid> { [r1] = ring, [r2] = ring, [sIn] = soa, [sOut] = soa },
            DeclaredFieldGainByInstance = new Dictionary<Guid, double> { [soa] = 10 },
            ExternallyObservablePinIds = new[] { sIn, sOut },
        };
        TransitiveSMatrixCalculator.Compute(matrix, context).GetNonNullValues()[(sIn, sOut)].Magnitude.ShouldBe(10, 1e-9);
    }

    [Fact]
    public void Collector_DeclaresAmplifiersAndGroupProducts_AndNothingForPassiveParts()
    {
        var amplifier = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        amplifier.Amplifier = Soa20Db;
        var passive = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        var second = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        second.Amplifier = new SoaDescription(10, 10, 7, 1550, "generic", "Second");
        var group = new ComponentGroup("Amplified");
        group.AddChild(amplifier);
        group.AddChild(passive);
        group.AddChild(second);
        var passiveGroup = new ComponentGroup("Passive");
        passiveGroup.AddChild(TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins());

        DeclaredGainCollector.DeclaredFieldGain(amplifier)!.Value.ShouldBe(10, 1e-12);
        DeclaredGainCollector.DeclaredFieldGain(passive).ShouldBeNull();
        DeclaredGainCollector.DeclaredFieldGain(group)!.Value.ShouldBe(10 * Math.Sqrt(10), 1e-9);
        DeclaredGainCollector.DeclaredFieldGain(passiveGroup).ShouldBeNull();
        var declared = new Dictionary<Guid, double>();
        DeclaredGainCollector.Add(passive, declared);
        DeclaredGainCollector.Add(group, declared);
        declared.Keys.ShouldBe(new[] { group.Id });
    }
    [Fact]
    public void LoopGainEstimator_FindsOnlyLoopsAndMeasuresTheirSpectralRadius()
    {
        // Feed-forward entries: no loop at all.
        var feedForward = new LoopGainEstimator(3, new[] { (1, 0, new Complex(10, 0)), (2, 1, new Complex(0.5, 0)) });
        feedForward.Loops().ShouldBeEmpty();

        // Two-node loop 10 · 0.2: ρ = sqrt(2).
        var loop = new LoopGainEstimator(2, new[] { (1, 0, new Complex(10, 0)), (0, 1, new Complex(0.2, 0)) });
        var found = loop.Loops().ShouldHaveSingleItem();
        loop.SpectralRadius(found).ShouldBe(Math.Sqrt(2), 1e-6);

        // Three-node ring with phases plus a feed-forward tail: ρ = (0.9·0.8·0.5)^(1/3) ≤ 1,
        // decided by the cheap norm bound (returned bound ≥ ρ, ≤ 1).
        var ring = new LoopGainEstimator(4, new[]
        {
            (1, 0, Complex.FromPolarCoordinates(0.9, 0.3)), (2, 1, new Complex(0.8, 0)),
            (0, 2, Complex.FromPolarCoordinates(0.5, -1.1)), (3, 2, new Complex(0.4, 0)),
        });
        var ringLoop = ring.Loops().ShouldHaveSingleItem();
        ringLoop.Count.ShouldBe(3);
        ring.SpectralRadius(ringLoop).ShouldBeLessThanOrEqualTo(1);

        // Amplified three-node ring: ρ = (4·0.8·0.5)^(1/3) > 1 by power iteration.
        var amplified = new LoopGainEstimator(3, new[]
        {
            (1, 0, Complex.FromPolarCoordinates(4, 0.3)), (2, 1, new Complex(0.8, 0)), (0, 2, new Complex(0.5, 0)),
        });
        amplified.SpectralRadius(amplified.Loops().Single()).ShouldBe(Math.Pow(1.6, 1.0 / 3), 1e-3);
    }
}
