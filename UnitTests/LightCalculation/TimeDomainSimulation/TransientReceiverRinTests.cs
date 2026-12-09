using System.Numerics;
using CAP_Core.LightCalculation.TimeDomainSimulation;
using CAP_Core.LightCalculation.TimeDomainSimulation.PhaseNoise;
using Shouldly;
using Xunit;

namespace UnitTests.LightCalculation.TimeDomainSimulation;

public class TransientReceiverRinTests
{
    [Theory]
    [InlineData(false, -119.8296666070122)]
    [InlineData(true, -140)]
    public void CoherentDestructiveInterferenceUsesSignedIntensityResponses(bool sameLaser, double expectedDb)
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var output = Guid.NewGuid();
        var laser = Guid.NewGuid();
        var phase = new PhaseNoiseSettings();
        phase.AddSource(first, new PhaseNoiseSource(1000, "locked"));
        phase.AddSource(second, new PhaseNoiseSource(1000, "locked", Math.PI));
        var excitation = new TransientExcitationSnapshot(new[]
        {
            new TransientSource(first, 1, RinDbPerHz: -140, LaserId: laser),
            new TransientSource(second, 1, RinDbPerHz: sameLaser ? -140 : -120,
                LaserId: sameLaser ? laser : Guid.NewGuid())
        }, phase, new[] { output }, -90);
        var time = new TimeSignalDefinition(1e9, 64);
        var responses = new[]
        {
            new ImpulseResponse(first, output, new[] { Complex.One }, time.TimeStepSeconds),
            new ImpulseResponse(second, output, new[] { new Complex(0.5, 0) }, time.TimeStepSeconds)
        };
        var inputs = new Dictionary<Guid, double[]>
        {
            [first] = Enumerable.Repeat(1.0, 64).ToArray(),
            [second] = Enumerable.Repeat(1.0, 64).ToArray()
        };
        // E = 1 - 0.5, P = 0.25, dP/dx1 = 0.5 and dP/dx2 = -0.25.
        var powers = new Dictionary<Guid, double[]> { [output] = Enumerable.Repeat(0.25, 64).ToArray() };

        var result = TransientReceiverRin.Calculate(responses, inputs, time, excitation, powers, default);

        result[output].ShouldBe(expectedDb, 1e-9);
    }
}
