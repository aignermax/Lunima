using System.Globalization;
using System.Text.RegularExpressions;
using CAP_DataAccess.Components.AddCustomComponent;

namespace CAP_DataAccess.Components.ComponentDraftMapper.DTOs;

/// <summary>Original stored definition and diagnostics for a single recoverable component.</summary>
public sealed record PdkComponentRecovery(UserPdkInfo Pdk, PdkComponentDraft Component,
    IReadOnlyList<PdkPinBoundsFailure> Failures);

/// <summary>A pin coordinate rejected by the normal PDK validator, in micrometers.</summary>
public sealed record PdkPinBoundsFailure(string Pin, string Axis, double Position, double Limit)
{
    internal static PdkPinBoundsFailure? Parse(string error)
    {
        var match = Regex.Match(error, @"Pin '(.*)' ([XY])=(\S+) outside bounds \[0, (\S+)\] µm \(component (?:width|height)\)$");
        return match.Success
            && double.TryParse(match.Groups[3].Value, CultureInfo.InvariantCulture, out var position)
            && double.TryParse(match.Groups[4].Value, CultureInfo.InvariantCulture, out var limit)
            ? new(match.Groups[1].Value, match.Groups[2].Value, position, limit) : null;
    }
}
