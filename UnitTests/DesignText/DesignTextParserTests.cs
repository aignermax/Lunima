using CAP_Core.DesignText;
using Shouldly;
using Xunit;

namespace UnitTests.DesignText;

/// <summary>Strict parsing of the design-text YAML: values, round trip with the writer, errors with lines.</summary>
public class DesignTextParserTests
{
    private const string Valid = """
        instances:
          splitter:
            component: "1x2 MMI Splitter"
            pdk: "Demo PDK"
            settings: {slider_0: 0.3, slider_1: 50}
          detector:
            component: Photodetector
        placements:
          splitter: {x: 260, y: 472.5, rotation: 90}
          detector: {x: -10.25, y: 0}
        routes:
          - from: splitter,out1
            to: detector,in
            bend_radius: 25
        """;

    [Fact]
    public void Parse_ValidText_ReadsInstancesPlacementsAndRoutes()
    {
        var result = DesignTextParser.Parse(Valid);

        result.Errors.ShouldBeEmpty();
        var document = result.Document!;
        document.Instances.Count.ShouldBe(2);
        var splitter = document.Instances[0];
        splitter.Name.ShouldBe("splitter");
        splitter.Component.ShouldBe("1x2 MMI Splitter");
        splitter.Pdk.ShouldBe("Demo PDK");
        (splitter.X, splitter.Y, splitter.Rotation).ShouldBe((260, 472.5, 90));
        splitter.Settings[0].ShouldBe(0.3);
        splitter.Settings[1].ShouldBe(50);
        document.Instances[1].Rotation.ShouldBe(0, "rotation defaults to 0");
        var route = document.Connections.ShouldHaveSingleItem();
        route.From.ShouldBe(new DesignTextPort("splitter", "out1"));
        route.To.ShouldBe(new DesignTextPort("detector", "in"));
        route.BendRadius.ShouldBe(25);
        route.Line.ShouldBe(12);
    }

    [Fact]
    public void WriteThenParse_ReproducesTheDocument()
    {
        var original = DesignTextParser.Parse(Valid).Document!;
        var frozen = new DesignTextConnection(new("detector", "out"), new("splitter", "in"), 10, Frozen: true,
            new List<(double, double)> { (1.5, 2), (30, 2) });
        var document = original with { Connections = original.Connections.Append(frozen).ToList() };

        var reparsed = DesignTextParser.Parse(DesignTextWriter.Write(document, new[] { "a note" }));

        reparsed.Errors.ShouldBeEmpty();
        DesignTextDiff.Compute(document, reparsed.Document!).IsEmpty.ShouldBeTrue();
        reparsed.Document!.Connections[1].Waypoints.ShouldBe(new List<(double, double)> { (1.5, 2), (30, 2) });
    }

    [Fact]
    public void Write_UsesInvariantNumbersAndQuotesNames()
    {
        var instance = new DesignTextInstance("wg", "Straight Waveguide 100µm", "Demo PDK", 1234.5, -0.0000001, 0,
            new Dictionary<int, double>());

        var text = DesignTextWriter.Write(new DesignTextDocument(new[] { instance }, Array.Empty<DesignTextConnection>()));

        text.ShouldContain("component: \"Straight Waveguide 100µm\"");
        text.ShouldContain("wg: {x: 1234.5, y: 0, rotation: 0}");
    }

    [Fact]
    public void Parse_EmptyText_IsAnEmptyDocument()
    {
        var result = DesignTextParser.Parse("");

        result.IsValid.ShouldBeTrue();
        result.Document!.Instances.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("instances:\n  a:\n    component: X\n  - broken", 4, DesignTextMessages.Syntax)]
    [InlineData("instancez: {}", 1, DesignTextMessages.UnknownKey)]
    [InlineData("instances:\n  a: {component: X}\nplacements:\n  a: {x: 1,5, y: 2}", 4, DesignTextMessages.UnknownKey)]
    [InlineData("instances:\n  a: {component: X}\nplacements:\n  a: {x: abc, y: 2}", 4, DesignTextMessages.NotANumber)]
    [InlineData("instances:\n  a: {component: X}", 2, DesignTextMessages.Missing)]
    [InlineData("placements:\n  ghost: {x: 1, y: 2}", 2, DesignTextMessages.PlacementWithoutInstance)]
    [InlineData("instances:\n  a: {component: X, colour: red}\nplacements:\n  a: {x: 1, y: 2}", 2, DesignTextMessages.UnknownKey)]
    [InlineData("instances:\n  a: {component: X, settings: {gain: 1}}\nplacements:\n  a: {x: 1, y: 2}", 2, DesignTextMessages.BadSetting)]
    public void Parse_InvalidText_ReportsTheLine(string text, int line, string key)
    {
        var result = DesignTextParser.Parse(text);

        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.Line == line && e.MessageKey == key,
            string.Join("; ", result.Errors.Select(e => $"{e.Line}:{e.MessageKey}")));
    }

    [Fact]
    public void Writer_StampsTheFormatVersion_AndTheParserAcceptsIt()
    {
        var text = DesignTextWriter.Write(new DesignTextDocument(Array.Empty<DesignTextInstance>(), Array.Empty<DesignTextConnection>()));

        text.ShouldContain($"\n{DesignTextWriter.VersionKey}: {DesignTextWriter.FormatVersion}\n");
        DesignTextParser.Parse(text).IsValid.ShouldBeTrue();
        DesignTextParser.Parse("instances: {}").IsValid.ShouldBeTrue("a text without the version is version 1");
    }

    [Theory]
    [InlineData("2", DesignTextMessages.UnsupportedVersion)]
    [InlineData("1.5", DesignTextMessages.UnsupportedVersion)]
    [InlineData("next", DesignTextMessages.NotANumber)]
    [InlineData("", DesignTextMessages.NotANumber)]
    public void Parse_UnknownOrNonNumericFormatVersion_IsAnErrorOnItsLine(string version, string key)
    {
        var result = DesignTextParser.Parse($"# header\nlunima: {version}\ninstances: {{}}");

        var error = result.Errors.ShouldHaveSingleItem();
        error.MessageKey.ShouldBe(key);
        error.Line.ShouldBe(2);
    }

    [Fact]
    public void Parse_VersionWrittenAsNumber_IsAccepted() =>
        DesignTextParser.Parse("lunima: 1.0\ninstances: {}").IsValid.ShouldBeTrue();

    [Fact]
    public void Parse_RepeatedTopLevelKey_IsADuplicateKey_NotADuplicateInstance()
    {
        var result = DesignTextParser.Parse("lunima: 1\nlunima: 1\ninstances: {}");

        var error = result.Errors.ShouldHaveSingleItem();
        error.MessageKey.ShouldBe(DesignTextMessages.DuplicateKey);
        error.Line.ShouldBe(2);
        error.Args.ShouldBe(new object[] { "lunima" });
    }

    [Fact]
    public void Parse_DuplicateInstanceName_IsAFriendlyErrorOnItsLine()
    {
        var result = DesignTextParser.Parse("instances:\n  a: {component: X}\n  a: {component: Y}\nplacements:\n  a: {x: 0, y: 0}");

        var error = result.Errors.ShouldHaveSingleItem();
        error.MessageKey.ShouldBe(DesignTextMessages.DuplicateInstance);
        error.Line.ShouldBe(3);
        error.Args.ShouldBe(new object[] { "a" });
    }

    [Fact]
    public void Parse_BadNumber_IsOneError_NotACascade()
    {
        var result = DesignTextParser.Parse("instances:\n  a: {component: X}\nplacements:\n  a: {x: oops, y: 2}");

        result.Errors.ShouldHaveSingleItem().MessageKey.ShouldBe(DesignTextMessages.NotANumber);
    }

    [Fact]
    public void Parse_RouteToUnknownInstanceOrReusedPort_IsAnError()
    {
        const string text = """
            instances:
              a: {component: X}
            placements:
              a: {x: 0, y: 0}
            routes:
              - {from: "a,o1", to: "b,o1"}
              - {from: "a,o2", to: "a,o3"}
              - {from: "a,o2", to: "a,o4"}
            """;

        var result = DesignTextParser.Parse(text);

        result.Errors.ShouldContain(e => e.MessageKey == DesignTextMessages.UnknownInstance && e.Line == 6);
        result.Errors.ShouldContain(e => e.MessageKey == DesignTextMessages.PortUsedTwice && e.Line == 8);
    }

    [Theory]
    [InlineData("from: a", DesignTextMessages.Missing)]
    [InlineData("{from: a, to: \"a,o1\"}", DesignTextMessages.BadPort)]
    [InlineData("{from: \"a,o1\", to: \"a,o2\", bend_radius: -3}", DesignTextMessages.BadBendRadius)]
    public void Parse_MalformedRoute_IsAnError(string entry, string key)
    {
        var text = $"instances:\n  a: {{component: X}}\nplacements:\n  a: {{x: 0, y: 0}}\nroutes:\n  - {entry}";

        DesignTextParser.Parse(text).Errors.ShouldContain(e => e.MessageKey == key && e.Line == 6);
    }

    [Fact]
    public void Naming_IsReadableUniqueAndStable()
    {
        var names = DesignTextNaming.Assign(new[] { "1x2 MMI Splitter_3", "mzi_splitter", "a-b", "a b", null, "" });

        names.ShouldBe(new[] { "1x2_MMI_Splitter_3", "mzi_splitter", "a_b", "a_b_2", "instance", "instance_2" });
        DesignTextNaming.IsValidName("mzi_splitter").ShouldBeTrue();
        DesignTextNaming.IsValidName("has space").ShouldBeFalse();
    }
}
