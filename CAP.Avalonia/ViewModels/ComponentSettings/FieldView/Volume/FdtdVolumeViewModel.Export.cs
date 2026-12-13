using System.Globalization;
using CAP_Core.Solvers.Fdtd.FieldView.Volume;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.ComponentSettings.FieldView.Volume;

/// <summary>Exports of the 3D field view: the current slice as PNG, the whole volume as NumPy .npz.</summary>
public partial class FdtdVolumeViewModel
{
    /// <summary>Saves the slice shown (with the waveguide cross-section) as a PNG image.</summary>
    [RelayCommand]
    private async Task ExportSlicePng()
    {
        if (CurrentSlice is not { } slice || SliceImage is not { } image)
            return;
        var path = await AskPathAsync("FieldView.Volume.ExportPngTitle", "png", "PNG Images|*.png|All Files|*.*");
        if (path == null)
            return;
        await WriteAsync(path, stream =>
        {
            var export = FdtdVolumeImages.ForExport(image, slice);
            FdtdPngWriter.WriteBgra(stream, export.Width, export.Height, export.Bgra);
        });
    }

    /// <summary>Saves the raw volume (all components, coordinates in µm) as a NumPy .npz archive.</summary>
    [RelayCommand]
    private async Task ExportRawData()
    {
        if (Volume is not { } volume)
            return;
        var path = await AskPathAsync("FieldView.Volume.ExportRawTitle", "npz", "NumPy Archives|*.npz|All Files|*.*");
        if (path == null)
            return;
        await WriteAsync(path, stream => FdtdFieldNpzWriter.Write(stream, volume));
    }

    private async Task<string?> AskPathAsync(string titleKey, string extension, string filters)
    {
        if (FileDialogService is not { } dialog)
            return null;
        var path = await dialog.ShowSaveFileDialogAsync(Translate(titleKey), extension, filters);
        if (path == null)
            ExportStatus = Translate("Analysis.Common.ExportCancelled");
        return path;
    }

    /// <summary>Encodes and writes on a worker thread; a failed write is reported, never thrown.</summary>
    private async Task WriteAsync(string path, Action<Stream> write)
    {
        try
        {
            await Task.Run(() =>
            {
                using var stream = File.Create(path);
                write(stream);
            });
            ExportStatus = string.Format(CultureInfo.CurrentCulture, Translate("Analysis.Common.ExportedTo"), Path.GetFileName(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ExportStatus = string.Format(CultureInfo.CurrentCulture, Translate("Analysis.Common.ExportFailed"), ex.Message);
        }
    }
}
