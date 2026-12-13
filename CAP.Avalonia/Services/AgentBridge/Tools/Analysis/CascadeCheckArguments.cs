using System.Numerics;
using System.Text.Json;
using CAP_Core.Analysis.LogicAnalysis;
using CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Analysis;

internal sealed record CascadeCheckArguments(int WavelengthNm, double InputMw, double BiasMw,
    double ReferenceMw, IReadOnlyDictionary<LogicPinRef, double> Overrides)
{
    internal const int MaximumCombinations = 64;
    internal static object Schema => new
    {
        type = "object", additionalProperties = false,
        properties = new
        {
            wavelength_nm = new { type = "integer", minimum = 1, @default = 1550 },
            input_power_mw = new { type = "number", minimum = 0, description = "High power per physical primary input; default 1 mW. Low is 0; phase is 0." },
            bias_power_mw = new { type = "number", minimum = 0, @default = 1 },
            reference_power_mw = new { type = "number", exclusiveMinimum = 0, @default = 1 },
            primary_inputs = new
            {
                type = "array", maxItems = 512, description = "Optional per-port high-power overrides in mW; unspecified ports use input_power_mw.",
                items = new
                {
                    type = "object", additionalProperties = false, required = new[] { "gate_id", "pin_name", "power_mw" },
                    properties = new { gate_id = new { type = "string" }, pin_name = new { type = "string" }, power_mw = new { type = "number", minimum = 0 } }
                }
            }
        }
    };

    internal ReportValue<double> Reference => new(ReferenceMw, "Explicit generic threshold reference in mW; default 1, not receiver sensitivity.");
    internal ReportValue<Complex> Bias => Field(BiasMw, "Independent coherent bias; zero phase, configured mW (default 1).");

    internal Dictionary<LogicPinRef, PassiveLogicLaunch> Launches(PassiveLogicReportSnapshot snapshot)
    {
        if (Overrides.Keys.Any(pin => !snapshot.PrimarySignals.ContainsKey(pin)))
            throw new ArgumentException("primary_inputs contains an unknown or non-primary gate/pin.");
        return snapshot.PrimarySignals.Keys.ToDictionary(pin => pin, pin => new PassiveLogicLaunch(
            Field(0, "Ideal dark low launch: 0 mW."),
            Field(Overrides.GetValueOrDefault(pin, InputMw), "Independent coherent high launch; zero phase, configured mW (default 1).")));
    }

    internal static CascadeCheckArguments Parse(JsonElement arguments)
    {
        CheckKeys(arguments, ["wavelength_nm", "input_power_mw", "bias_power_mw", "reference_power_mw", "primary_inputs"]);
        var wavelength = Number(arguments, "wavelength_nm", 1550);
        if (wavelength < 1 || wavelength > int.MaxValue || wavelength != Math.Truncate(wavelength))
            throw new ArgumentException("wavelength_nm must be a positive integer.");
        var reference = Number(arguments, "reference_power_mw", 1);
        if (reference == 0) throw new ArgumentException("reference_power_mw must be positive.");
        var overrides = new Dictionary<LogicPinRef, double>();
        if (arguments.TryGetProperty("primary_inputs", out var inputs))
        {
            if (inputs.ValueKind != JsonValueKind.Array || inputs.GetArrayLength() > 512)
                throw new ArgumentException("primary_inputs must be an array of at most 512 ports.");
            foreach (var input in inputs.EnumerateArray())
            {
                CheckKeys(input, ["gate_id", "pin_name", "power_mw"]);
                var pin = new LogicPinRef(RequiredString(input, "gate_id"), RequiredString(input, "pin_name"));
                if (!input.TryGetProperty("power_mw", out _) || !overrides.TryAdd(pin, Number(input, "power_mw", 1)))
                    throw new ArgumentException("Every override requires power_mw and a unique gate/pin.");
            }
        }
        return new((int)wavelength, Number(arguments, "input_power_mw", 1), Number(arguments, "bias_power_mw", 1), reference, overrides);
    }

    private static ReportValue<Complex> Field(double power, string assumption) => new(new(Math.Sqrt(power), 0), assumption);
    private static string RequiredString(JsonElement input, string name) =>
        input.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()! : throw new ArgumentException($"{name} must be a nonempty string.");

    private static double Number(JsonElement input, string name, double fallback)
    {
        if (!input.TryGetProperty(name, out var value)) return fallback;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out var number) || !double.IsFinite(number) || number < 0)
            throw new ArgumentException($"{name} must be a finite nonnegative number.");
        return number;
    }

    private static void CheckKeys(JsonElement input, string[] allowed)
    {
        if (input.ValueKind != JsonValueKind.Object) throw new ArgumentException("Arguments must be an object.");
        var keys = input.EnumerateObject().Select(p => p.Name).ToArray();
        if (keys.Except(allowed).Any() || keys.Distinct().Count() != keys.Length)
            throw new ArgumentException("Unknown or duplicate argument; see cascade_check input schema.");
    }
}
