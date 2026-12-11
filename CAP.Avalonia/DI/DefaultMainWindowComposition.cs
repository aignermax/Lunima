using CAP.Avalonia.Views.Shell;
using CAP_DataAccess.Import;

namespace CAP.Avalonia.DI;

/// <summary>Basic settings composition retained by the public parameterless MainWindow constructor.</summary>
internal static class DefaultMainWindowComposition
{
    internal static ComponentEditorHostFactory CreateEditorHosts()
    {
        return new ComponentEditorHostFactory((owner, errors) =>
        {
            var imports = new SParameterImportCatalog(
                [new LumericalSParameterImporter(), new TouchstoneImporter(), new SMatrixFile()], errors);
            return new ComponentSettingsDialogFactory(
                imports, owner, errors, null, null, null, null, null, null, null, null,
                matrixWriter: new SMatrixFile());
        });
    }

    /// <summary>Desktop defaults for a shell created without composition (designer, tests).</summary>
    internal static Views.Shell.Hosting.ShellHostContext CreateHostContext()
    {
        var dialogs = new Views.Shell.Hosting.ShellDialogHost();
        return new Views.Shell.Hosting.ShellHostContext(dialogs,
            new Services.PlatformShellLauncher(CAP_Core.Export.ProcessLaunchFactory.CreateDefault()),
            new Services.InputDialogService(dialogs));
    }
}
