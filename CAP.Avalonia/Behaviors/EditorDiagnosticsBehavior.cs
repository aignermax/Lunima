using Avalonia;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using CAP.Avalonia.Services.PinGeometry;
using CAP.Avalonia.Controls.Rendering;

namespace CAP.Avalonia.Behaviors;

/// <summary>Draws source diagnostics without modifying the user's document.</summary>
public static class EditorDiagnosticsBehavior
{
    /// <summary>Diagnostics for the current document revision.</summary>
    public static readonly AttachedProperty<IReadOnlyList<EditorDiagnostic>?> DiagnosticsProperty =
        AvaloniaProperty.RegisterAttached<TextEditor, IReadOnlyList<EditorDiagnostic>?>(
            "Diagnostics", typeof(EditorDiagnosticsBehavior));

    /// <summary>Gets the document diagnostics.</summary>
    public static IReadOnlyList<EditorDiagnostic>? GetDiagnostics(AvaloniaObject target) => target.GetValue(DiagnosticsProperty);
    /// <summary>Sets the document diagnostics.</summary>
    public static void SetDiagnostics(AvaloniaObject target, IReadOnlyList<EditorDiagnostic>? value) => target.SetValue(DiagnosticsProperty, value);

    static EditorDiagnosticsBehavior() => DiagnosticsProperty.Changed.AddClassHandler<TextEditor>((editor, _) =>
    {
        var view = editor.TextArea.TextView;
        foreach (var old in view.BackgroundRenderers.OfType<DiagnosticRenderer>().ToArray())
            view.BackgroundRenderers.Remove(old);
        view.BackgroundRenderers.Add(new DiagnosticRenderer(editor));
        view.InvalidateLayer(KnownLayer.Selection);
    });

    private sealed class DiagnosticRenderer(TextEditor editor) : IBackgroundRenderer
    {
        public KnownLayer Layer => KnownLayer.Selection;

        public void Draw(TextView textView, DrawingContext drawingContext)
        {
            if (!textView.VisualLinesValid) return;
            foreach (var diagnostic in GetDiagnostics(editor) ?? [])
            {
                if (diagnostic.Line is not { } number || number < 1 || number > editor.Document.LineCount) continue;
                var line = editor.Document.GetLineByNumber(number);
                var pen = new Pen(diagnostic.IsError ? CanvasPalette.DangerBrush : CanvasPalette.WarningBrush, 1.5);
                foreach (var rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, new SimpleSegment(line.Offset, line.Length)))
                    drawingContext.DrawLine(pen, new Point(rect.Left, rect.Bottom - 1), new Point(rect.Right, rect.Bottom - 1));
            }
        }
    }
}
