using System.IO.Compression;
using System.Text;
using CAP_Core.Solvers.Fdtd.FieldView;
using Shouldly;
using Xunit;

namespace UnitTests.Solvers.Fdtd.FieldView;

/// <summary>Store eviction and deletion, and damaged files that must read as "no field", never crash.</summary>
public class FdtdFieldStoreRobustnessTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lunima-field-robust-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Save_EvictsTheLeastRecentlyUsedFieldsBeyondTheCap()
    {
        var oneField = FdtdFieldCodec.Encode(SyntheticFieldFactory.Bend()).Length;
        var store = new FdtdFieldStore(_dir, maxTotalBytes: oneField * 2 + oneField / 2);
        store.Save("a", SyntheticFieldFactory.Bend());
        store.Save("b", SyntheticFieldFactory.Bend());
        File.SetLastWriteTimeUtc(store.PathFor("a"), DateTime.UtcNow.AddHours(-2));
        File.SetLastWriteTimeUtc(store.PathFor("b"), DateTime.UtcNow.AddHours(-3));
        store.TryLoad("b", out _).ShouldNotBeNull(); // using b makes a the oldest

        store.Save("c", SyntheticFieldFactory.Bend());

        File.Exists(store.PathFor("a")).ShouldBeFalse();
        File.Exists(store.PathFor("b")).ShouldBeTrue();
        File.Exists(store.PathFor("c")).ShouldBeTrue();
    }

    [Fact]
    public void Save_NeverEvictsTheFieldItJustWrote()
    {
        var store = new FdtdFieldStore(_dir, maxTotalBytes: 1);

        store.Save("only", SyntheticFieldFactory.Bend());

        File.Exists(store.PathFor("only")).ShouldBeTrue();
    }

    [Fact]
    public void Delete_RemovesTheFieldOnce()
    {
        var store = new FdtdFieldStore(_dir);
        store.Save("x", SyntheticFieldFactory.Bend());

        store.Delete("x").ShouldBeTrue();
        store.Delete("x").ShouldBeFalse();
        store.TryLoad("x", out _).ShouldBeNull();
    }

    [Theory]
    [InlineData("{\"Width\":4,\"Height\":4,\"Wavelengths\":null}")]
    [InlineData("{\"Width\":-1,\"Height\":4}")]
    [InlineData("{\"Width\":100000,\"Height\":100000}")]
    [InlineData("{\"Outline\":[{\"Layer\":1,\"Xy\":null}],\"Width\":1,\"Height\":1}")]
    [InlineData("not json at all")]
    public void Decode_DamagedHeader_IsInvalidData(string header)
    {
        Should.Throw<InvalidDataException>(() => FdtdFieldCodec.Decode(FileWithHeader(header)));
    }

    [Theory]
    [InlineData(-5)]
    [InlineData(int.MaxValue)]
    public void Decode_ImpossibleHeaderLength_IsInvalidData(int length)
    {
        Should.Throw<InvalidDataException>(() => FdtdFieldCodec.Decode(FileWithHeader("{}", length)));
    }

    [Fact]
    public void TryLoad_DamagedHeader_ReportsAndReturnsNull()
    {
        var store = new FdtdFieldStore(_dir);
        Directory.CreateDirectory(_dir);
        File.WriteAllBytes(store.PathFor("bad"), FileWithHeader("{\"Width\":2,\"Height\":2,\"FrameTimes\":null}"));

        store.TryLoad("bad", out var error).ShouldBeNull();

        error.ShouldNotBeNull();
    }

    /// <summary>A field file whose preamble is valid but whose header is <paramref name="json"/>.</summary>
    private static byte[] FileWithHeader(string json, int? declaredLength = null)
    {
        using var output = new MemoryStream();
        output.Write("LFLD"u8);
        output.WriteByte(1);
        using (var deflate = new DeflateStream(output, CompressionLevel.Fastest, leaveOpen: true))
        using (var writer = new BinaryWriter(deflate, Encoding.UTF8, leaveOpen: true))
        {
            var header = Encoding.UTF8.GetBytes(json);
            writer.Write(declaredLength ?? header.Length);
            writer.Write(header);
        }
        return output.ToArray();
    }
}
