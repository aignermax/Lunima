using CAP_Core.Components.Core;

namespace CAP_Core.Analysis.LogicAnalysis;

/// <summary>
/// Structural validation half of <see cref="LogicNetworkBuilder"/>: every gate
/// instance is checked against its group and model before any wiring is derived,
/// so an inconsistent input never reaches network assembly.
/// </summary>
public sealed partial class LogicNetworkBuilder
{
    /// <summary>The wiring role of one external pin of a gate group.</summary>
    private enum PinRole
    {
        Input,
        Output,
        Bias,
    }

    /// <summary>One resolved connection endpoint: a gate pin together with its role.</summary>
    private readonly record struct Endpoint(LogicPinRef Pin, PinRole Role);

    /// <summary>
    /// Rejects a network input name that equals an output tap name: input names merge
    /// pins, output names rename taps, and a name shared across the two roles reads as
    /// the same wire in the Logic panel. Checking against every tap name (not only
    /// signal-named ones) also catches an input signal named like a raw
    /// <c>&lt;gate&gt;.&lt;pin&gt;</c> tap.
    /// </summary>
    private static void ThrowOnInputOutputNameCollision(
        IReadOnlyDictionary<string, List<string>> inputMembers,
        IReadOnlyDictionary<string, LogicPinRef> outputTaps)
    {
        var collision = inputMembers.Keys.FirstOrDefault(outputTaps.ContainsKey);
        if (collision == null)
            return;
        throw new ArgumentException(
            $"Signal name '{collision}' is used by input pins ({string.Join(", ", inputMembers[collision])}) " +
            $"and by output pin {collision} — rename one of them.");
    }

    /// <summary>One gate group with its prevalidated logic interface.</summary>
    private sealed class GateContext
    {
        private GateContext(ComponentGroup group, GateRoleAssignment roles, string gateId, string label)
        {
            Group = group;
            Roles = roles;
            GateId = gateId;
            Label = label;
            InputPinNames = roles.InputPinNames;
            OutputPinNames = roles.OutputPinNames;
        }

        public GateRoleAssignment Roles { get; }
        public IReadOnlyList<string> InputPinNames { get; private set; }
        public IReadOnlyList<string> OutputPinNames { get; private set; }

        /// <summary>The network-local gate id — the identity every wire and tap refers to.</summary>
        public string GateId { get; }

        /// <summary>The gate's display label: tap names, input names and messages use it.</summary>
        public string Label { get; }

        /// <summary>The placed gate group.</summary>
        public ComponentGroup Group { get; }

        /// <summary>Validates one gate instance and wraps it as a context.</summary>
        /// <exception cref="ArgumentException">The instance is incomplete or inconsistent.</exception>
        public static GateContext Create(LogicGateInstance? instance, string gateId, string label)
        {
            if (instance == null)
                throw new ArgumentException("A gate instance is null.", nameof(instance));
            if (instance.Group == null)
                throw new ArgumentException("A gate instance has no group.", nameof(instance));
            if (instance.Model == null)
                throw new ArgumentException($"Gate '{instance.Group.GroupName}' has no logic model.", nameof(instance));
            if (instance.Roles == null)
                throw new ArgumentException($"Gate '{instance.Group.GroupName}' has no role assignment.", nameof(instance));

            var context = new GateContext(instance.Group, instance.Roles, gateId, label);
            // A caller-supplied model may order the same role set differently.
            context.InputPinNames = instance.Model.InputPinNames;
            context.OutputPinNames = instance.Model.OutputPinNames;
            context.ThrowOnDuplicateRolePins();
            context.ThrowOnOverlappingRoles();
            context.ThrowOnRoleModelMismatch(instance.Model);
            context.ThrowOnUnknownRolePins();
            context.ThrowOnInvalidSignalNames(
                instance.Roles.InputSignalNames, instance.Roles.InputPinNames, "input");
            context.ThrowOnInvalidSignalNames(
                instance.Roles.OutputSignalNames, instance.Roles.OutputPinNames, "output");
            return context;
        }

        internal static GateContext Create(LogicGateTopologyInput gate)
        {
            var context = new GateContext(gate.Group, gate.Roles, gate.GateId, gate.Label);
            context.ThrowOnDuplicateRolePins();
            context.ThrowOnOverlappingRoles();
            context.ThrowOnUnknownRolePins();
            context.ThrowOnInvalidSignalNames(gate.Roles.InputSignalNames, gate.Roles.InputPinNames, "input");
            context.ThrowOnInvalidSignalNames(gate.Roles.OutputSignalNames, gate.Roles.OutputPinNames, "output");
            return context;
        }

        /// <summary>The wiring role of one external pin name, or null when the pin has no role.</summary>
        public PinRole? RoleOf(string pinName)
        {
            if (Roles.InputPinNames.Contains(pinName)) return PinRole.Input;
            if (Roles.OutputPinNames.Contains(pinName)) return PinRole.Output;
            if (Roles.BiasPinNames.Contains(pinName)) return PinRole.Bias;
            return null;
        }

        /// <summary>
        /// The network-signal name assigned to one input pin (issue #1025), or null
        /// when the pin carries none and keeps its own <c>&lt;gate&gt;.&lt;pin&gt;</c>
        /// name as its network input.
        /// </summary>
        public string? SignalNameOf(string pinName) =>
            SignalNameOf(Roles.InputSignalNames, pinName);

        /// <summary>
        /// The signal name assigned to one output pin, or null when the pin carries
        /// none and its network tap keeps the raw <c>&lt;gate&gt;.&lt;pin&gt;</c> name.
        /// </summary>
        public string? OutputSignalNameOf(string pinName) =>
            SignalNameOf(Roles.OutputSignalNames, pinName);

        /// <summary>Looks up one pin's signal name in an optional name map.</summary>
        private static string? SignalNameOf(IReadOnlyDictionary<string, string>? names, string pinName) =>
            names != null && names.TryGetValue(pinName, out var signalName)
                ? signalName
                : null;

        /// <summary>Rejects pins listed twice within one role list.</summary>
        private void ThrowOnDuplicateRolePins()
        {
            var duplicate = Roles.InputPinNames
                .Concat(Roles.OutputPinNames)
                .Concat(Roles.BiasPinNames)
                .GroupBy(name => name).FirstOrDefault(g => g.Count() > 1)?.Key;
            if (duplicate != null)
                throw new ArgumentException(
                    $"Gate '{Label}' lists pin '{duplicate}' more than once in its role assignment.",
                    "Instance");
        }

        /// <summary>Rejects pins claimed for two roles — a pin is exactly one of input, output, or bias.</summary>
        private void ThrowOnOverlappingRoles()
        {
            var roles = Roles;
            var overlap = roles.InputPinNames.Intersect(roles.OutputPinNames)
                .Concat(roles.InputPinNames.Intersect(roles.BiasPinNames))
                .Concat(roles.BiasPinNames.Intersect(roles.OutputPinNames))
                .FirstOrDefault();
            if (overlap != null)
                throw new ArgumentException(
                    $"Gate '{Label}' assigns pin '{overlap}' two roles — a pin is exactly one of input, output, or bias.",
                    "Instance");
        }

        /// <summary>Rejects a role assignment that does not match the gate model's interface.</summary>
        private void ThrowOnRoleModelMismatch(LogicGateModel model)
        {
            ThrowOnSetMismatch("input", Roles.InputPinNames, model.InputPinNames);
            ThrowOnSetMismatch("output", Roles.OutputPinNames, model.OutputPinNames);
        }

        /// <summary>Compares one role list against the model's pin list, ignoring order.</summary>
        private void ThrowOnSetMismatch(string role, IReadOnlyList<string> rolePins, IReadOnlyList<string> modelPins)
        {
            if (rolePins.ToHashSet().SetEquals(modelPins))
                return;
            throw new ArgumentException(
                $"Gate '{Label}' assigns {role} pins [{string.Join(", ", rolePins)}] but its logic model " +
                $"declares [{string.Join(", ", modelPins)}] — the roles must match the extraction the model came from.",
                "Instance");
        }

        /// <summary>
        /// Rejects role pins the group does not expose. External pins without a role are
        /// fine — a group read as a smaller gate (the NOT reading of the NOT/NAND example
        /// leaves pin B unused) simply keeps them out of the logic network.
        /// </summary>
        private void ThrowOnUnknownRolePins()
        {
            var externalNames = Group.ExternalPins.Select(p => p.Name).ToList();
            var unknown = Roles.InputPinNames
                .Concat(Roles.OutputPinNames)
                .Concat(Roles.BiasPinNames)
                .FirstOrDefault(name => !externalNames.Contains(name));
            if (unknown != null)
                throw new ArgumentException(
                    $"Gate '{Label}' assigns a role to pin '{unknown}', which the group does not expose. " +
                    $"Available pins: {string.Join(", ", externalNames)}.",
                    "Instance");
        }

        /// <summary>
        /// Rejects empty signal names and signal names on pins that do not play the
        /// matching role — a signal name the network cannot honor would silently
        /// never merge (inputs) or never rename a tap (outputs).
        /// </summary>
        private void ThrowOnInvalidSignalNames(
            IReadOnlyDictionary<string, string>? signalNames,
            IReadOnlyList<string> rolePins,
            string role)
        {
            if (signalNames == null)
                return;
            foreach (var (pinName, signalName) in signalNames)
            {
                if (string.IsNullOrWhiteSpace(signalName))
                    throw new ArgumentException(
                        $"Gate '{Label}' assigns pin '{pinName}' an empty signal name — " +
                        "a signal name must be a non-empty string.",
                        "Instance");
                if (!rolePins.Contains(pinName))
                    throw new ArgumentException(
                        $"Gate '{Label}' assigns pin '{pinName}' the signal name '{signalName}', " +
                        $"but '{pinName}' is not one of its {role} pins ({string.Join(", ", rolePins)}). " +
                        $"Only an {role} pin can carry a signal name.",
                        "Instance");
            }
        }
    }
}
