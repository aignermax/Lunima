using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;

namespace CAP.Browser;

/// <summary>
/// The web app's file picker. The editor reads and writes files by path, so an opened file is
/// copied into the page's in-memory file system and its path returned; a file saved under a
/// chosen name is written there and handed to the user as a download (see
/// <see cref="BrowserDownloads"/>). Saving an opened design again downloads the new version.
/// </summary>
internal sealed class BrowserFileBridge(Func<TopLevel?> topLevel, IInputDialogService input, BrowserDownloads downloads)
    : IFileDialogService
{
    private const string DefaultFileName = "lunima-design";
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "lunima-files");

    /// <inheritdoc />
    public async Task<string?> ShowOpenFileDialogAsync(string title, string filters)
    {
        if (topLevel()?.StorageProvider is not { CanOpen: true } storage)
            return null;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = FileDialogService.ParseFilters(filters, null),
        });
        if (files.Count == 0)
            return null;
        var path = PathFor(files[0].Name);
        await using (var source = await files[0].OpenReadAsync())
        await using (var target = File.Create(path))
            await source.CopyToAsync(target);
        downloads.TrackWrites(path);
        return path;
    }

    /// <inheritdoc />
    public async Task<string?> ShowSaveFileDialogAsync(string title, string defaultExtension, string filters)
    {
        var extension = "." + defaultExtension.TrimStart('.');
        var prompt = LocalizationService.Instance.Translate("Web.SaveAs.FileName");
        var name = await input.ShowInputDialogAsync(title, prompt, DefaultFileName + extension);
        if (string.IsNullOrWhiteSpace(name))
            return null;
        name = Path.GetFileName(name.Trim());
        if (!Path.HasExtension(name))
            name += extension;
        var path = PathFor(name);
        downloads.TrackWrites(path);
        return path;
    }

    private static string PathFor(string fileName)
    {
        Directory.CreateDirectory(Folder);
        return Path.Combine(Folder, Path.GetFileName(fileName));
    }
}
