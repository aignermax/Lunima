using System.Numerics;
using CAP_Core.LightCalculation;
using Shouldly;

namespace UnitTests.LightCalculation;

/// <summary>Bulk matrix construction must preserve SetValues reset and unknown-pin semantics.</summary>
public sealed class SMatrixBulkResetTests
{
    /// <summary>Reset replaces old entries while retaining complex values, direction and pin filtering.</summary>
    [Fact]
    public void BulkResetMatchesIncrementalConstruction()
    {
        var pins = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToList();
        var bulk = new SMatrix(pins, new());
        bulk.SetValues(new() { [(pins[0], pins[1])] = Complex.One });
        var values = new Dictionary<(Guid, Guid), Complex>
        {
            [(pins[2], pins[0])] = new(0.3, -0.4),
            [(pins[1], pins[3])] = new(-0.2, 0.1),
            [(pins[0], pins[2])] = Complex.Zero,
            [(Guid.NewGuid(), pins[1])] = Complex.One,
            [(pins[2], Guid.NewGuid())] = Complex.One
        };
        var incremental = new SMatrix(pins, new());
        incremental.SetValues(values);
        bulk.SetValues(values, reset: true);
        bulk.SMat.ShouldBe(incremental.SMat);
        bulk.SetValues(new(), reset: true);
        bulk.SMat.Enumerate().ShouldAllBe(value => value == Complex.Zero);
    }
}
