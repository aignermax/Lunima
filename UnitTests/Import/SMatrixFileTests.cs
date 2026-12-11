using System.Text.Json;
using CAP_DataAccess.Import;
using CAP_DataAccess.Persistence.PIR;
using Shouldly;
using Xunit;

namespace UnitTests.Import;

public sealed class SMatrixFileTests
{
    [Theory]
    [InlineData("rows")]
    [InlineData("values")]
    [InlineData("ports")]
    [InlineData("wavelength")]
    public async Task InvalidInputIsRejectedWithoutReplacingExistingFile(string corruption)
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + SMatrixFile.Extension);
        var entry = new SMatrixWavelengthEntry { Rows = 1, Cols = 1, Real = [0.5], Imag = [-0.2], PortNames = ["o1"] };
        var data = new ComponentSMatrixData { Wavelengths = new() { ["1550"] = entry } };
        if (corruption == "rows") entry.Cols = 2;
        if (corruption == "values") entry.Imag.Clear();
        if (corruption == "ports") entry.PortNames.Clear();
        if (corruption == "wavelength") data.Wavelengths = new() { ["-1"] = entry };
        try
        {
            await File.WriteAllTextAsync(path, "keep existing file");
            await Should.ThrowAsync<SParameterImportException>(() => new SMatrixFile().SaveAsync(path, data));
            (await File.ReadAllTextAsync(path)).ShouldBe("keep existing file");
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(data));
            await Should.ThrowAsync<SParameterImportException>(() => new SMatrixFile().ImportAsync(path));
        }
        finally { File.Delete(path); }
    }
}
