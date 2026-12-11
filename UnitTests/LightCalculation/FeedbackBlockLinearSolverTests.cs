using System.Numerics;
using CAP_Core.LightCalculation;
using MathNet.Numerics.LinearAlgebra;
using Shouldly;

namespace UnitTests.LightCalculation;

/// <summary>Block substitution must retain dense-LU results and the closure's physical rejection guards.</summary>
public sealed class FeedbackBlockLinearSolverTests
{
    /// <summary>Permuted feedback blocks, reconvergence and isolated nodes must solve the same complex system.</summary>
    [Theory]
    [InlineData(31)]
    [InlineData(89)]
    public void BlockSolutionMatchesDenseLu(int seed)
    {
        const int size = 300;
        var random = new Random(seed);
        var order = Enumerable.Range(0, size).OrderBy(_ => random.Next()).ToArray();
        var matrix = Matrix<Complex>.Build.SparseIdentity(size);
        for (var i = 0; i < size - 4; i++)
        {
            matrix[order[i], order[i]] -= new Complex(0.05, 0.02);
            if (i > 0) matrix[order[i], order[i - 1]] = new Complex(-0.2, 0.1);
            if (i > 2) matrix[order[i], order[i - 3]] = new Complex(0.07, -0.03);
            if (i % 5 == 0) matrix[order[i], order[i + 2]] = new Complex(-0.1, 0.04);
        }
        var rhs = Matrix<Complex>.Build.Dense(size, 3, (_, _) => new Complex(random.NextDouble(), random.NextDouble()));
        var expected = Matrix<Complex>.Build.DenseOfMatrix(matrix).LU().Solve(rhs);
        var actual = FeedbackBlockLinearSolver.Solve(matrix, rhs);
        (actual - expected).Enumerate().Max(v => v.Magnitude).ShouldBeLessThan(1e-12);
        (matrix * actual - rhs).Enumerate().Max(v => v.Magnitude).ShouldBeLessThan(1e-12);
    }

    /// <summary>Eliminated fields and internal launches must match dense LU through a complex feedback loop.</summary>
    [Fact]
    public void UnitDiagonalSubstitutionMatchesDenseLu()
    {
        const int size = 300;
        var matrix = Matrix<Complex>.Build.SparseIdentity(size);
        for (var i = 1; i < size; i++) matrix[i, i - 1] = new Complex(-0.9, 0.02);
        matrix[5, 270] = new Complex(0.1, 0.03);
        matrix[50, 25] = new Complex(-0.03, 0.02);
        var rhs = Matrix<Complex>.Build.Dense(size, 3, (row, column) => new Complex((row % 7) * 0.1, column * 0.2));
        var expected = Matrix<Complex>.Build.DenseOfMatrix(matrix).LU().Solve(rhs);
        var actual = FeedbackBlockLinearSolver.Solve(matrix, rhs);
        (actual - expected).Enumerate().Max(v => v.Magnitude).ShouldBeLessThan(1e-12);
        (matrix * actual - rhs).Enumerate().Max(v => v.Magnitude).ShouldBeLessThan(1e-12);
    }

    /// <summary>Resonant and energy-fabricating loops remain rejected with block and equation reduction.</summary>
    [Theory]
    [InlineData(1.0, NonConvergentCircuitKind.ResonantLoop, false)]
    [InlineData(0.99, NonConvergentCircuitKind.EnergyFabricated, false)]
    [InlineData(1.0, NonConvergentCircuitKind.ResonantLoop, true)]
    [InlineData(0.99, NonConvergentCircuitKind.EnergyFabricated, true)]
    public void BlockClosureRetainsRejectionGuards(double feedback, NonConvergentCircuitKind expected, bool largeLoop)
    {
        var pins = Enumerable.Range(0, 300).Select(_ => Guid.NewGuid()).ToList();
        var matrix = new SMatrix(pins, new());
        var loopSize = largeLoop ? pins.Count : 2;
        var transfers = Enumerable.Range(1, loopSize - 1).ToDictionary(i => (pins[i - 1], pins[i]), _ => Complex.One);
        transfers[(pins[loopSize - 1], pins[0])] = new(feedback, 0);
        matrix.SetValues(transfers);
        var error = Should.Throw<NonConvergentCircuitException>(() => TransitiveSMatrixCalculator.Compute(matrix));
        error.Kind.ShouldBe(expected);
    }
}
