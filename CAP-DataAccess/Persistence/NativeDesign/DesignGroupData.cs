using CAP_DataAccess.Persistence.PIR;

namespace CAP_DataAccess.Persistence.NativeDesign;

/// <summary>
/// DTO for a ComponentGroup in the design file.
/// Bridges the UI-layer (TemplateName-based) and core-layer (ComponentGroupDto) serialization.
/// </summary>
public class DesignGroupData
{
    /// <summary>
    /// Group metadata serialized via ComponentGroupSerializer.
    /// </summary>
    public CAP_DataAccess.Persistence.DTOs.ComponentGroupDto GroupDto { get; set; } = new();

    /// <summary>
    /// Child component data with template names for recreation from the component library.
    /// Maps child Identifier to TemplateName.
    /// </summary>
    public List<ChildComponentData> ChildComponents { get; set; } = new();

    /// <summary>
    /// Canvas X position of the group ViewModel.
    /// </summary>
    public double CanvasX { get; set; }

    /// <summary>
    /// Canvas Y position of the group ViewModel.
    /// </summary>
    public double CanvasY { get; set; }

    /// <summary>
    /// Per-chiplet process binding of a top-level group (issue #938): the fabrication
    /// process the chiplet's contents belong to. Null for unbound groups, nested groups
    /// (their scope is the top-level chiplet's), and files saved before per-chiplet
    /// bindings existed — the design-level <see cref="DesignFileData.ActiveProcess"/>
    /// remains the default for those and for ungrouped components.
    /// </summary>
    public ActiveProcessData? ProcessBinding { get; set; }

    /// <summary>
    /// Read-only marker for optical-logic gate metadata that older Lunima versions stored on
    /// a group. The metadata is no longer supported: the loader only checks its presence to
    /// warn the user that it was dropped, and the saver never writes it — the group itself
    /// loads as an ordinary linear photonic group.
    /// </summary>
    [System.Text.Json.Serialization.JsonPropertyName(LegacyGateMetadataPropertyName)]
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public System.Text.Json.JsonElement? LegacyGateMetadata { get; set; }

    /// <summary>JSON property name under which older versions stored the gate metadata.</summary>
    public const string LegacyGateMetadataPropertyName = "TruthTablePinAssignment";

    /// <summary>
    /// Die definition of a top-level group that is a die of a multi-die assembly
    /// (outline, edge zone, enabled PDKs). Null for ordinary groups and single-die designs.
    /// </summary>
    public DieData? Die { get; set; }
}
