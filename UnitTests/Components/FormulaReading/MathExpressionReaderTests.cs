using System.Numerics;
using CAP_Core.Components.FormulaReading;
using CAP_Core.Grid.FormulaReading;
using Shouldly;
using Xunit;

namespace UnitTests.Components.FormulaReading;

public class MathExpressionReaderTests
{
    private static ConnectionFunction Convert(string expression, Dictionary<string, Guid>? sliderMap = null) =>
        MathExpressionReader.ConvertToDelegate(expression, sliderMap ?? new Dictionary<string, Guid>());

    [Fact]
    public void ConvertToDelegate_SliderFormula_ListsTheSliderAndEvaluates()
    {
        var sliderId = Guid.NewGuid();

        var fn = Convert("ToComplex(SLIDER1, 0)", new() { ["SLIDER1"] = sliderId });

        fn.UsedParameterGuids.ShouldBe(new[] { sliderId });
        fn.CalcConnectionWeightAsync(new List<object> { 0.3 }).ShouldBe(new Complex(0.3, 0));
    }

    [Fact]
    public void ConvertToDelegate_ConstantExpression_UsesNoParameters()
    {
        var fn = Convert("0.707");

        fn.UsedParameterGuids.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("PIN1 * 2")]
    [InlineData("Mul(PIN1, SLIDER1)")]
    [InlineData("SLIDER1 * pin2")]
    public void ConvertToDelegate_PinFieldFormula_IsRejected(string expression)
    {
        var error = Should.Throw<FieldDependentFormulaException>(() =>
            Convert(expression, new() { ["SLIDER1"] = Guid.NewGuid() }));

        error.Message.ShouldContain("not supported");
        error.PinParameter.ShouldStartWith("PIN");
    }

    [Fact]
    public void ConvertToDelegate_UnknownSlider_IsRejected()
    {
        Should.Throw<InvalidOperationException>(() => Convert("SLIDER9 * 2"));
    }
}
