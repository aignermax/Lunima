using System.Text.Json;
using CAP.Avalonia.Services.AgentBridge.Tools.Analysis;
using CAP_Core.Analysis.LogicAnalysis.PassiveLogicReport;

namespace CAP.Avalonia.Services.Analysis.FabCheck;

/// <summary>The core verdict and its lossless cascade_check representation.</summary>
public sealed record FabCheckResult(PassiveLogicReport Report, string Json);

/// <summary>Evaluates an owner-captured snapshot without blocking the editor.</summary>
public interface IFabCheckRunner
{
    /// <summary>Runs the same bounded experiment and formatter as the MCP tool.</summary>
    Task<FabCheckResult> RunAsync(PassiveLogicReportSnapshot snapshot, JsonElement arguments, CancellationToken token);
}

/// <summary>Desktop adapter for the existing passive report contract.</summary>
public sealed class FabCheckRunner : IFabCheckRunner
{
    /// <summary>Validates all inputs using the MCP contract and returns its wavelength.</summary>
    public static int Validate(JsonElement arguments) => CascadeCheckArguments.Parse(arguments).WavelengthNm;

    /// <inheritdoc/>
    public Task<FabCheckResult> RunAsync(PassiveLogicReportSnapshot snapshot, JsonElement arguments, CancellationToken token) =>
        Task.Run(async () =>
        {
            var options = CascadeCheckArguments.Parse(arguments);
            var report = await snapshot.EvaluateAsync(snapshot.AllCombinations(CascadeCheckArguments.MaximumCombinations),
                options.Launches(snapshot), snapshot.BiasInputs.ToDictionary(pin => pin, _ => options.Bias), options.Reference, token);
            token.ThrowIfCancellationRequested();
            var result = CascadeCheckFormatter.Format(report);
            if (result.IsError) throw new InvalidOperationException(result.Content[0].Text);
            return new FabCheckResult(report, result.Content[0].Text!);
        }, token);
}
