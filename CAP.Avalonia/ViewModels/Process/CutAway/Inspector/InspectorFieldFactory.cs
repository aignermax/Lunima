using System.Collections.Generic;
using System.Linq;
using CAP.Avalonia.ViewModels.Process.CutAway.Editing;
using CAP.Avalonia.ViewModels.Process.CutAway.Rows;
using CAP.Avalonia.ViewModels.Process.CutAway.Scene;

namespace CAP.Avalonia.ViewModels.Process.CutAway.Inspector;

/// <summary>Decides which exact values the inspector offers for a part.</summary>
public sealed class InspectorFieldFactory
{
    private readonly ProcessValueEditor _editor;

    /// <summary>Creates the factory writing through <paramref name="editor"/>.</summary>
    public InspectorFieldFactory(ProcessValueEditor editor) => _editor = editor;

    /// <summary>
    /// Returns the fields of <paramref name="part"/>: core thickness and the selected waveguide's
    /// width and bend radii for the core, line width for metal, band reach for a band, and the gap
    /// and tolerances for the design rules. Parts the PDK gives no size for have no fields.
    /// </summary>
    public IReadOnlyList<ProcessFieldViewModel> For(
        StackPart part, ProcessXsectionRowViewModel? waveguide,
        IEnumerable<ProcessXsectionRowViewModel> xsections, IEnumerable<ProcessCompanionLayerRowViewModel> bands) =>
        part.Kind switch
        {
            StackPartKind.Waveguide => Waveguide(waveguide),
            StackPartKind.Metal => xsections.FirstOrDefault(x => StackPartIds.Metal(x.Name) == part.Id) is { } metal
                ? new[] { Field(ProcessValueField.WidthUm, metal, "Field.LineWidth", "Hint.LineWidth") }
                : Empty,
            StackPartKind.Band => bands.FirstOrDefault(b => StackPartIds.Band(b.Name) == part.Id) is { Model.WidthUm: null } band
                ? new[] { Field(ProcessValueField.BandOffsetUm, band, "Field.BandOffset", "Hint.BandOffset") }
                : Empty,
            StackPartKind.Rules => new[]
            {
                Field(ProcessValueField.MinSpacingUm, null, "Field.MinSpacing", "Hint.MinSpacing"),
                Field(ProcessValueField.WidthToleranceNm, null, "Field.WidthTolerance", "Hint.WidthTolerance"),
                Field(ProcessValueField.ThicknessToleranceNm, null, "Field.ThicknessTolerance", "Hint.ThicknessTolerance"),
            },
            _ => Empty,
        };

    private static readonly IReadOnlyList<ProcessFieldViewModel> Empty = new List<ProcessFieldViewModel>();

    private IReadOnlyList<ProcessFieldViewModel> Waveguide(ProcessXsectionRowViewModel? row)
    {
        var fields = new List<ProcessFieldViewModel>
        {
            Field(ProcessValueField.CoreThicknessNm, null, "Field.CoreThickness", "Hint.CoreThickness"),
        };
        if (row == null)
            return fields;
        fields.Add(Field(ProcessValueField.WidthUm, row, "Field.Width", "Hint.Width"));
        fields.Add(Field(ProcessValueField.MinWidthUm, row, "Field.MinWidth", "Hint.MinWidth"));
        fields.Add(Field(ProcessValueField.MinRadiusUm, row, "Field.MinRadius", "Hint.MinRadius"));
        fields.Add(Field(ProcessValueField.RecommendedRadiusUm, row, "Field.RecRadius", "Hint.RecRadius"));
        return fields;
    }

    private ProcessFieldViewModel Field(ProcessValueField field, object? target, string label, string hint) =>
        new(new ProcessValueRef(field, target), _editor, StackPartTexts.T(label), StackPartTexts.T(hint));
}
