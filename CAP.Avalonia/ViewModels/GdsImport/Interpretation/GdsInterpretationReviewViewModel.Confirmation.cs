namespace CAP.Avalonia.ViewModels.GdsImport.Interpretation;

/// <summary>
/// Step confirmations of the review: which steps an edit sends back for review, and
/// where "Apply" lands when a step still needs the user's confirmation.
/// </summary>
public sealed partial class GdsInterpretationReviewViewModel
{
    private const int LayoutStage = 0;
    private const int LayersStage = 1;
    private const int ComponentsStage = 2;
    private const int ConnectionsStage = 3;
    private const int ModelsStage = 4;
    private const int SummaryStage = 5;
    private const int StageCount = 6;

    /// <summary>
    /// The step whose decision a row property records, or null when the property is
    /// derived, detected or a selection helper rather than a user decision.
    /// </summary>
    private static int? EditedStage(object? sender, string? property) => sender switch
    {
        GdsLayerReviewRow => property == nameof(GdsLayerReviewRow.Role) ? LayersStage : null,
        GdsCellReviewRow => property switch
        {
            nameof(GdsCellReviewRow.DisplayName) or nameof(GdsCellReviewRow.ExpandChildren) => ComponentsStage,
            // GeometryOnly is only ever cleared as a consequence of choosing a model (the
            // GeometryOnly command sets it while restoring), so the model change is the one edit.
            nameof(GdsCellReviewRow.SelectedModel) => ModelsStage,
            _ => null
        },
        GdsPortReviewRow => property switch
        {
            nameof(GdsPortReviewRow.ModelPortName) => ModelsStage,
            nameof(GdsPortReviewRow.Name) or nameof(GdsPortReviewRow.XUm) or nameof(GdsPortReviewRow.YUm)
                or nameof(GdsPortReviewRow.AngleDegrees) or nameof(GdsPortReviewRow.WidthUm)
                or nameof(GdsPortReviewRow.Kind) => ConnectionsStage,
            _ => null
        },
        _ => null
    };

    /// <summary>
    /// Later steps build on earlier ones, never the other way round: an edit reopens its
    /// own step and every later one, and leaves the earlier confirmations alone.
    /// </summary>
    private void InvalidateFrom(int stage) => Array.Fill(_confirmed, false, stage, StageCount - stage);

    /// <summary>The earliest step before the summary that is not confirmed, or -1 when all are.</summary>
    private int FirstUnconfirmedStage() => Array.FindIndex(_confirmed, 0, SummaryStage, confirmed => !confirmed);

    /// <summary>Takes the user to the step that still needs confirmation and names it.</summary>
    private void ShowUnconfirmedStage(int stage)
    {
        StageIndex = stage;
        Message = string.Format(Text("ConfirmStep"), stage + 1, Text("Step" + stage));
    }
}
