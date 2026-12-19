using CAP_Core.Components.Core;
using CAP_Core.Components.FormulaReading;
using CAP_Core.Grid.FormulaReading;
using CAP_Core.Components.Parametric;
using CAP_DataAccess.Components.ComponentDraftMapper;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;
using CAP.Avalonia.Services;
using CAP.Avalonia.ViewModels.Library;
using Shouldly;
using Xunit;

namespace UnitTests.Scope;

/// <summary>
/// S-matrix formulas are linear: a formula that reads the optical field at a pin
/// (<c>PIN&lt;n&gt;</c>) is rejected with a readable error, while slider formulas
/// (tunable phase or coupling) keep working.
/// </summary>
public class FormulaScopeTests
{
    private const double Tolerance = 1e-12;

    [Theory]
    [InlineData("PIN1 * 0.5")]
    [InlineData("Mul(SLIDER0, PIN2)")]
    public void PinFieldFormula_IsRejected_WithAReadableError(string formula)
    {
        var slider = new Slider(Guid.NewGuid(), 0, 0.5, 1, 0);

        var error = Should.Throw<FieldDependentFormulaException>(
            () => MathExpressionReader.ConvertToDelegate(formula, new List<Slider> { slider }));

        error.Message.ShouldContain("not supported");
        error.Message.ShouldContain(error.PinParameter);
    }

    [Fact]
    public void PdkFormula_ReadingAPinField_IsRejected()
    {
        var draft = Draft(magnitudeFormula: "PIN1");

        Should.Throw<InvalidOperationException>(() => PdkTemplateConverter.ConvertToTemplate(draft, "Test PDK", null));
    }

    [Fact]
    public void SliderFormula_DrivesTheSMatrixEntry()
    {
        var template = PdkTemplateConverter.ConvertToTemplate(Draft(magnitudeFormula: "1.0"), "Test PDK", null);
        var component = ComponentTemplates.CreateFromTemplate(template, 0, 0);
        var connection = component.WaveLengthToSMatrixMap[1550].FormulaConnections.First().Value;

        var weight = connection.CalcConnectionWeightAsync(new List<object> { 90.0 });

        weight.Magnitude.ShouldBe(1.0, Tolerance);
        weight.Phase.ShouldBe(Math.PI / 2, Tolerance);
    }

    private static PdkComponentDraft Draft(string magnitudeFormula) => new()
    {
        Name = "Tunable Phase",
        Category = "Modulators",
        NazcaFunction = "demo.eopm_dc",
        WidthMicrometers = 500,
        HeightMicrometers = 60,
        NazcaOriginOffsetY = 30,
        Pins = new List<PhysicalPinDraft>
        {
            new() { Name = "in", OffsetXMicrometers = 0, OffsetYMicrometers = 30, AngleDegrees = 180 },
            new() { Name = "out", OffsetXMicrometers = 500, OffsetYMicrometers = 30, AngleDegrees = 0 },
        },
        Sliders = new List<SliderDraft> { new() { SliderNumber = 0, MinVal = 0, MaxVal = 360 } },
        SMatrix = new PdkSMatrixDraft
        {
            WavelengthNm = 1550,
            Parameters = new List<ParameterDefinitionDraft>
            {
                new() { Name = "phase_shift", SliderNumber = 0, DefaultValue = 0, MinValue = 0, MaxValue = 360 },
            },
            Connections = new List<SMatrixConnection>
            {
                new() { FromPin = "in", ToPin = "out", MagnitudeFormula = magnitudeFormula, PhaseDegreesFormula = "phase_shift" },
            },
        },
    };
}
