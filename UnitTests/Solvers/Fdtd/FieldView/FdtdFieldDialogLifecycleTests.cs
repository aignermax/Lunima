using Avalonia.Headless.XUnit;
using CAP.Avalonia.ViewModels.ComponentSettings;
using CAP.Avalonia.ViewModels.ComponentSettings.FdtdRun;
using CAP_Core.Solvers.Fdtd.FieldView;
using CAP_DataAccess.Persistence.PIR;
using Shouldly;
using Xunit;
using static UnitTests.Architecture.SParameterImportBoundaryFixture;
using static UnitTests.Solvers.Fdtd.FieldView.FieldDialogTestFactory;

namespace UnitTests.Solvers.Fdtd.FieldView;

/// <summary>
/// The dialog keeps the light field only while it describes the S-matrix shown next to it:
/// stored after a run with a field, shown again on reopen, and forgotten (screen and disk)
/// as soon as a different S-matrix replaces it.
/// </summary>
[Collection("LocalizationSingleton")]
public class FdtdFieldDialogLifecycleTests
{
    [AvaloniaFact]
    public async Task RunWithField_StoresItAndShowsItAgainWhenReopened()
    {
        var dir = TempStoreDirectory();
        try
        {
            var store = new FdtdFieldStore(dir);
            var first = Create(store, ResultWithField());

            await first.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);

            first.FdtdRun.FieldView.HasField.ShouldBeTrue();
            first.FdtdRun.FieldView.PowerCheckAgrees.ShouldBeTrue();
            first.FdtdRun.FieldView.SourceText.ShouldContain("kB");
            File.Exists(store.PathFor("comp")).ShouldBeTrue();

            var reopened = Create(store, ResultWithField());
            await WaitUntil(() => reopened.FdtdRun.FieldView.HasField);
            reopened.FdtdRun.FieldView.PowerCheckAgrees.ShouldBeTrue();
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData("get_dft_array failed")]
    public async Task RunWithoutField_ForgetsTheOldFieldOnScreenAndOnDisk(string? fieldError)
    {
        var dir = TempStoreDirectory();
        try
        {
            var store = new FdtdFieldStore(dir);
            var vm = Create(store, ResultWithField(), ResultWithoutField(fieldError));
            await vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);
            vm.FdtdRun.FieldView.HasField.ShouldBeTrue();

            await vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);

            vm.FdtdRun.FieldView.HasField.ShouldBeFalse();
            vm.FdtdRun.FieldView.HasPowerCheck.ShouldBeFalse();
            File.Exists(store.PathFor("comp")).ShouldBeFalse();
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [AvaloniaFact]
    public async Task DeletingEveryEntry_ForgetsTheField()
    {
        var dir = TempStoreDirectory();
        try
        {
            var store = new FdtdFieldStore(dir);
            var vm = Create(store, ResultWithField());
            await vm.FdtdRun.RecalculateSMatrixCommand.ExecuteAsync(null);
            vm.FdtdRun.FieldView.HasField.ShouldBeTrue();

            foreach (var entry in vm.SMatrixEntries.ToList())
                vm.DeleteEntryCommand.Execute(entry);

            await WaitUntil(() => !vm.FdtdRun.FieldView.HasField);
            File.Exists(store.PathFor("comp")).ShouldBeFalse();
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [AvaloniaFact]
    public async Task ImportingAnSMatrixFile_ForgetsTheField()
    {
        var dir = TempStoreDirectory();
        try
        {
            var store = new FdtdFieldStore(dir);
            store.Save("matrix", SyntheticFieldFactory.Bend());
            var parser = new HeldImporter();
            parser.Finish.SetResult(Model());
            await using var vm = new ComponentSettingsDialogViewModel(new Catalog(parser), Picker("virtual.sparam"),
                createFdtdRun: host => new FdtdRunViewModel(host, fieldStore: store));
            vm.Configure("component", "matrix", "Imported component", new Dictionary<string, ComponentSMatrixData>());
            await WaitUntil(() => vm.FdtdRun.FieldView.HasField);

            await vm.LoadFromFileCommand.ExecuteAsync(null);

            vm.FdtdRun.FieldView.HasField.ShouldBeFalse();
            File.Exists(store.PathFor("matrix")).ShouldBeFalse();
        }
        finally
        {
            Cleanup(dir);
        }
    }
}
