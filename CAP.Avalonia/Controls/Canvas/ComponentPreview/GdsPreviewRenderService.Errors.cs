using Avalonia.Threading;

namespace CAP.Avalonia.Controls.Canvas.ComponentPreview;

public sealed partial class GdsPreviewRenderService
{
    private readonly Dictionary<GdsPreviewKey, string> _previewFailures = new();

    /// <summary>Failures for distinct render identities in the current preview generation.</summary>
    public IReadOnlyDictionary<GdsPreviewKey, string> PreviewFailures => _previewFailures;
    /// <summary>Whether previews failed in the currently selected Python environment.</summary>
    public bool HasUnavailablePreviews => _previewFailures.Count > 0;
    /// <summary>Optional diagnostic sink; failures are reported once per attempted geometry.</summary>
    public Action<string>? ReportPreviewFailure { get; set; }

    private void PublishPreviewFailure(string? detail, int generation, GdsPreviewKey key = default)
    {
        void Publish()
        {
            if (generation != Volatile.Read(ref _environmentGeneration)) return;
            if (detail == null) _previewFailures.Clear();
            else if (!_previewFailures.TryAdd(key, detail)) return;
            OnPropertyChanged(nameof(PreviewFailures));
            OnPropertyChanged(nameof(HasUnavailablePreviews));
            if (detail != null) ReportPreviewFailure?.Invoke(detail);
        }
        if (Dispatcher.UIThread.CheckAccess()) Publish();
        else Dispatcher.UIThread.Post(Publish);
    }
}
