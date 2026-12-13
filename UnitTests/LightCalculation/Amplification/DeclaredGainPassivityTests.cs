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
        // A passive ring whose measured data sits inside the tolerated noise band (|t| = 1.003, so
        // ρ = 1.003 > 1) and a separate SOA: only loops containing an amplifier are examined, so
        // this solves without a lasing verdict (the passive checks own this ring).
        var (r1, r2, sIn, sOut, ring, soa) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var matrix = Matrix(new[] { r1, r2, sIn, sOut },
            (r1, r2, new Complex(1.003, 0)), (r2, r1, new Complex(1.003, 0)), (sIn, sOut, new Complex(10, 0)));
        var context = new TransitiveClosureContext
        {
            PinOwnerNames = new Dictionary<Guid, string> { [r1] = "Ring", [r2] = "Ring", [sIn] = "SOA", [sOut] = "SOA" },
            PinOwnerInstanceIds = new Dictionary<Guid, Guid> { [r1] = ring, [r2] = ring, [sIn] = soa, [sOut] = soa },
            DeclaredFieldGainByInstance = new Dictionary<Guid, double> { [soa] = 10 },
            ExternallyObservablePinIds = new[] { sIn, sOut },
            PassivityWarningSink = _ => { },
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
    /// <summary>
    /// A ring of <paramref name="hops"/> nodes with one strong hop (×10) and the rest equal,
    /// scaled so its spectral radius is exactly <paramref name="radius"/>; the uneven hops make
    /// the norm oscillate with period <paramref name="hops"/>.
    /// </summary>
    private static (int Row, int Col, Complex Value)[] UnevenRing(int hops, double radius)
    {
        double scale = radius / Math.Pow(10, 1.0 / hops);
        return Enumerable.Range(0, hops)
            .Select(i => ((i + 1) % hops, i, Complex.FromPolarCoordinates((i == 0 ? 10 : 1) * scale, 0.3 * i)))
            .ToArray();
    }

    [Theory]
    [InlineData(3, 1 - 1e-4)]
    [InlineData(3, 1 + 1e-4)]
    [InlineData(10, 1 - 1e-4)]
    [InlineData(10, 1 + 1e-4)]
    [InlineData(10, 0.9995)]
    [InlineData(3, 1.0005)]
    public void SmallLoops_AreDecidedExactlyNearTheThreshold(int hops, double radius)
    {
        var estimator = new LoopGainEstimator(hops, UnevenRing(hops, radius));
        var loop = estimator.Loops().ShouldHaveSingleItem();
        estimator.SpectralRadius(loop, out bool exact).ShouldBe(radius, 1e-9);
        exact.ShouldBeTrue();
    }

    [Theory]
    [InlineData(3, 1 - 1e-4, false)]
    [InlineData(3, 1 + 1e-4, true)]
    [InlineData(10, 1 - 1e-4, false)]
    [InlineData(10, 1 + 1e-4, true)]
    public void AmplifierRingNearThreshold_IsRejectedExactlyWhenAboveOne(int hops, double radius, bool lases)
    {
        var entries = UnevenRing(hops, radius);
        var pins = Enumerable.Range(0, hops).Select(_ => Guid.NewGuid()).ToArray();
        var soa = Guid.NewGuid();
        var matrix = Matrix(pins, entries.Select(e => (pins[e.Col], pins[e.Row], e.Value)).ToArray());
        // The strong hop 0 → 1 is the amplifier (declared); the others are separate passive parts.
        var instances = pins.Select((p, i) => (p, i <= 1 ? soa : Guid.NewGuid())).ToDictionary(x => x.p, x => x.Item2);
        var context = new TransitiveClosureContext
        {
            PinOwnerNames = pins.ToDictionary(p => p, p => instances[p] == soa ? "SOA" : "Ring"),
            PinOwnerInstanceIds = instances,
            DeclaredFieldGainByInstance = new Dictionary<Guid, double> { [soa] = 10 },
        };
        if (lases)
            Should.Throw<NonConvergentCircuitException>(() => TransitiveSMatrixCalculator.Compute(matrix, context))
                .Kind.ShouldBe(NonConvergentCircuitKind.ResonantLoop);
        else
            Should.NotThrow(() => TransitiveSMatrixCalculator.Compute(matrix, context));
    }

    [Theory]
    [InlineData(1 - 1e-3)]
    [InlineData(1 + 1e-3)]
    [InlineData(1 - 1e-5)]
    public void LargeLoops_UseTheSparseEstimateWithItsUncertaintyBand(double radius)
    {
        const int hops = LoopGainEstimator.DenseLimit + 72;
        var estimator = new LoopGainEstimator(hops, UnevenRing(hops, radius));
        var estimate = estimator.SpectralRadius(estimator.Loops().ShouldHaveSingleItem(), out bool exact);
        exact.ShouldBeFalse();
        estimate.ShouldBe(radius, LoopGainEstimator.SparseUncertainty / 10);
    }

    [Fact]
    public void LargeAmplifierLoopWithinTheUncertaintyBand_IsRejectedAsUndecidable()
    {
        const int hops = LoopGainEstimator.DenseLimit + 72;
        var entries = UnevenRing(hops, 1 - 1e-5);
        var pins = Enumerable.Range(0, hops).Select(_ => Guid.NewGuid()).ToArray();
        var soa = Guid.NewGuid();
        var matrix = Matrix(pins, entries.Select(e => (pins[e.Col], pins[e.Row], e.Value)).ToArray());
        var instances = pins.Select((p, i) => (p, i <= 1 ? soa : Guid.NewGuid())).ToDictionary(x => x.p, x => x.Item2);
        var context = new TransitiveClosureContext
        {
            PinOwnerNames = pins.ToDictionary(p => p, p => instances[p] == soa ? "SOA" : "Ring"),
            PinOwnerInstanceIds = instances,
            DeclaredFieldGainByInstance = new Dictionary<Guid, double> { [soa] = 10 },
        };
        var ex = Should.Throw<NonConvergentCircuitException>(() => TransitiveSMatrixCalculator.Compute(matrix, context));
        ex.Message.ShouldContain("too close to 1 to decide");
    }

    [Fact]
    public void LoopGainEstimator_FindsOnlyLoopsAndMeasuresTheirSpectralRadius()
    {
        // Feed-forward entries: no loop at all.
        var feedForward = new LoopGainEstimator(3, new[] { (1, 0, new Complex(10, 0)), (2, 1, new Complex(0.5, 0)) });
        feedForward.Loops().ShouldBeEmpty();

        // Two-node loop 10 · 0.2: ρ = sqrt(2).
        var loop = new LoopGainEstimator(2, new[] { (1, 0, new Complex(10, 0)), (0, 1, new Complex(0.2, 0)) });
        loop.SpectralRadius(loop.Loops().ShouldHaveSingleItem(), out _).ShouldBe(Math.Sqrt(2), 1e-9);

        // Three-node ring with phases plus a feed-forward tail: ρ = (0.9·0.8·0.5)^(1/3).
        var ring = new LoopGainEstimator(4, new[]
        {
            (1, 0, Complex.FromPolarCoordinates(0.9, 0.3)), (2, 1, new Complex(0.8, 0)),
            (0, 2, Complex.FromPolarCoordinates(0.5, -1.1)), (3, 2, new Complex(0.4, 0)),
        });
        var ringLoop = ring.Loops().ShouldHaveSingleItem();
        ringLoop.Count.ShouldBe(3);
        ring.SpectralRadius(ringLoop, out _).ShouldBe(Math.Pow(0.9 * 0.8 * 0.5, 1.0 / 3), 1e-9);
    }
}
