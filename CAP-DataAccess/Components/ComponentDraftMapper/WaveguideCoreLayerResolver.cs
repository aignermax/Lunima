using CAP_Core.Components.Process;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;

namespace CAP_DataAccess.Components.ComponentDraftMapper
{
    /// <summary>
    /// Resolves the GDS layer the active process draws its optical waveguide core on, so exporters
    /// that must name a layer for an unstamped route take it from the PDK process model instead of
    /// a hard-coded default. The core layer is the first layer of the first optical cross-section;
    /// a process that declares no optical cross-section (e.g. a demo PDK listing only its metal
    /// line) falls back to its layer named WAVEGUIDE, WG or CORE. Null when nothing matches.
    /// Mirrors <see cref="MetalRoutingSpecFactory"/>'s active-process lookup.
    /// </summary>
    public static class WaveguideCoreLayerResolver
    {
        private static readonly string[] CoreLayerNames = { "WAVEGUIDE", "WG", "CORE" };

        /// <summary>The core layer of the active process' member PDKs, or null.</summary>
        /// <param name="active">The design's active process selection, or null when unset.</param>
        /// <param name="loadedPdks">All currently loaded PDK drafts.</param>
        /// <param name="effectiveMemberPdkNames">Live member set replacing the snapshot's member names, or null.</param>
        public static (int Layer, int DataType)? FromActiveProcess(
            ActiveProcessSelection? active, IReadOnlyList<PdkDraft>? loadedPdks,
            IReadOnlyCollection<string>? effectiveMemberPdkNames = null)
        {
            if (active == null || active.IsPlayground || loadedPdks == null)
                return null;
            var memberNames = effectiveMemberPdkNames ?? (IEnumerable<string>)active.MemberPdkNames;
            return memberNames
                .Select(name => loadedPdks.FirstOrDefault(
                    d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase))?.Process)
                .Select(FromDefinition)
                .FirstOrDefault(layer => layer != null);
        }

        /// <summary>The core layer of one process definition, or null.</summary>
        public static (int Layer, int DataType)? FromDefinition(ProcessDefinition? process)
        {
            if (process == null)
                return null;
            var optical = process.Xsections.FirstOrDefault(x => x.Kind == XsectionKind.Optical && x.Layers.Count > 0);
            var layer = optical != null
                ? process.Layers.FirstOrDefault(l => string.Equals(l.Name, optical.Layers[0], StringComparison.OrdinalIgnoreCase))
                : CoreLayerNames
                    .Select(name => process.Layers.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)))
                    .FirstOrDefault(l => l != null);
            return layer == null ? null : (layer.Layer, layer.Datatype);
        }
    }
}
