using System.Numerics;
using CAP_Core.LightCalculation;
using CAP_Core.LightCalculation.AbsolutePower;
using Shouldly;
using Xunit;
using Vector = MathNet.Numerics.LinearAlgebra.Vector<System.Numerics.Complex>;

namespace UnitTests.LightCalculation.AbsolutePower;

/// <summary>Fixed-matrix propagation used for absolute power with mixed laser powers.</summary>
public class FrozenMatrixPropagatorTests
{
    private readonly Guid _input = Guid.NewGuid();
    private readonly Guid _loopA = Guid.NewGuid();
    private readonly Guid _loopB = Guid.NewGuid();
    private readonly Guid _output = Guid.NewGuid();

    /// <summary>Input → a ⇄ b feedback loop (ring-like) → output; every entry linear.</summary>
    private SMatrix CreateLinearRing()
    {
        var matrix = new SMatrix(new List<Guid> { _input, _loopA, _loopB, _output }, new());
        matrix.SetValues(new Dictionary<(Guid, Guid), Complex>
        {
            [(_input, _loopA)] = new Complex(0.9, 0),
            [(_loopA, _loopB)] = Complex.FromPolarCoordinates(0.7, 0.4),
            [(_loopB, _loopA)] = Complex.FromPolarCoordinates(0.6, -1.1),
            [(_loopA, _output)] = new Complex(0.5, 0),
        });
        return matrix;
    }

    private Vector InputVector(SMatrix matrix, Complex field)
    {
        var input = Vector.Build.Dense(matrix.SMat.RowCount);
        input[matrix.PinReference[_input]] = field;
        return input;
    }

    [Fact]
    public async Task LinearCircuit_MatchesTheRegularSolve()
    {
        var input = new Complex(Math.Sqrt(2.0), 0);
        var solved = await CreateLinearRing().CalcFieldAtPinsAfterStepsAsync(
            InputVector(CreateLinearRing(), input), SMatrix.DefaultMaxIterations, new CancellationTokenSource());
        var ring = CreateLinearRing();

        var frozen = FrozenMatrixPropagator.Propagate(ring, InputVector(ring, input), CancellationToken.None);

        frozen.Keys.ShouldBe(solved.Keys, ignoreOrder: true);
        foreach (var (id, field) in solved)
            (frozen[id] - field).Magnitude.ShouldBeLessThan(1e-12, $"field mismatch at {id}");
        frozen[_output].Magnitude.ShouldBeGreaterThan(0.1, "light reaches the output through the loop");
    }

    [Fact]
    public void Propagate_LeavesTheMatrixUntouched()
    {
        var ring = CreateLinearRing();
        var before = ring.SMat.Clone();

        FrozenMatrixPropagator.Propagate(ring, InputVector(ring, Complex.One), CancellationToken.None);

        ring.SMat.Equals(before).ShouldBeTrue();
    }

    [Fact]
    public void Propagate_HonoursCancellation()
    {
        var ring = CreateLinearRing();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Should.Throw<OperationCanceledException>(() =>
            FrozenMatrixPropagator.Propagate(ring, InputVector(ring, Complex.One), cancelled.Token));
    }
}
