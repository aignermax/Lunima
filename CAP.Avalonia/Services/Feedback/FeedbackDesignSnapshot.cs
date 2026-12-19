using System.Text.Json;
using System.Text.Json.Serialization;
using CAP_Core.Feedback;
using CAP.Avalonia.ViewModels;

namespace CAP.Avalonia.Services.Feedback;

/// <summary>
/// A copy of the open design as Save would write it, for a reproducible bug report. Reads the
/// design only: the current file, its path and the unsaved-changes state stay exactly as they were.
/// </summary>
public sealed class FeedbackDesignSnapshot
{
    /// <summary>File name of the design attachment.</summary>
    public const string FileName = "design.lun";

    private static readonly JsonSerializerOptions SaveOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly Func<MainViewModel?> _main;

    /// <summary>Creates the snapshot source for the editor returned by <paramref name="main"/>.</summary>
    public FeedbackDesignSnapshot(Func<MainViewModel?> main) => _main = main;

    /// <summary>
    /// Captures the design on the UI thread and serializes it off the UI thread. Throws
    /// <see cref="InvalidOperationException"/> when no design is open or the copy is too large.
    /// </summary>
    public async Task<FeedbackAttachment> CaptureAsync(CancellationToken cancellationToken)
    {
        var main = _main() ?? throw new InvalidOperationException("No design is open.");
        var data = main.FileOperations.CaptureDesign();
        var bytes = await Task.Run(() => JsonSerializer.SerializeToUtf8Bytes(data, SaveOptions), cancellationToken);
        if (bytes.Length > FeedbackLimits.MaxAttachmentBytes)
            throw new InvalidOperationException(
                $"The design copy is {FeedbackPayloadBuilder.FormatSize(bytes.Length)}, above the {FeedbackPayloadBuilder.FormatSize(FeedbackLimits.MaxAttachmentBytes)} limit.");
        return new FeedbackAttachment(FileName, "application/json", bytes);
    }
}
