using System.Runtime.CompilerServices;
using CAP.Avalonia.Services.PinGeometry;

namespace CAP.Avalonia.Services.AgentBridge.Tools.Source;

/// <summary>Last source-edit diagnostics for this bridge session, including rejected attempts.</summary>
public sealed class ComponentSourceDiagnostics
{
    private readonly Dictionary<(string, string), SourceAttempt> _definitions = new();
    private readonly ConditionalWeakTable<object, SourceAttempt> _instances = new();

    internal SourceAttempt? Get(ComponentSourceTarget target) => target.Instance is { } instance
        ? _instances.TryGetValue(instance.Component, out var attempt) ? attempt : null
        : _definitions.GetValueOrDefault((target.Template.PdkSource, target.Template.Name));

    internal void Set(ComponentSourceTarget target, string attemptedCode, bool accepted, string message,
        IReadOnlyList<EditorDiagnostic> findings)
    {
        var value = new SourceAttempt(attemptedCode, accepted, message, findings.ToArray());
        if (target.Instance is { } instance)
        {
            _instances.Remove(instance.Component);
            _instances.Add(instance.Component, value);
        }
        else _definitions[(target.Template.PdkSource, target.Template.Name)] = value;
    }
}

internal sealed record SourceAttempt(string AttemptedCode, bool Accepted, string Message,
    IReadOnlyList<EditorDiagnostic> Findings);
