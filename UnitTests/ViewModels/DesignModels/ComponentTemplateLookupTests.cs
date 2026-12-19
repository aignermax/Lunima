using CAP.Avalonia.ViewModels.Library;
using CAP.Avalonia.ViewModels.Panels.DesignModels;
using CAP_Core.Components.Core;
using Shouldly;
using UnitTests.Helpers;
using UnitTests.Integration;
using Xunit;

namespace UnitTests.ViewModels.DesignModels;

/// <summary>
/// The capture-time lookup answers exactly like <see cref="ComponentTemplateResolver"/>: on every
/// component of real designs (gates nested in groups included), and on the first-match and
/// fallback rules of its linear searches.
/// </summary>
[Collection("LocalizationSingleton")]
public class ComponentTemplateLookupTests
{
    [Theory]
    [InlineData("Length Matching - Fiber Array Fan-In.lun")]
    [InlineData("Mach-Zehnder Interferometer.lun")]
    [InlineData("Two Chiplets - Edge-Coupler Link.lun")]
    public async Task Snapshot_OnExampleDesign_MatchesTheResolverForEveryComponent(string example)
    {
        var vm = MainViewModelTestHelper.CreateMainViewModel();
        (await vm.FileOperations.OpenDesignAsCopyAsync(Path.Combine(ExampleDesignFilesTests.ExamplesDirectory(), example))).ShouldBeTrue();
        var resolver = new ComponentTemplateResolver(
            () => vm.Canvas.Groups.RootComponents.Concat(vm.Canvas.Components), vm.LeftPanel.AllTemplates);

        var lookup = resolver.Snapshot();

        var components = vm.Canvas.Groups.RootComponents.SelectMany(view => WithDescendants(view.Component)).ToList();
        components.ShouldNotBeEmpty();
        foreach (var component in components)
        {
            lookup.Name(component).ShouldBe(resolver.Name(component), component.Identifier);
            lookup.PdkSource(component).ShouldBe(resolver.PdkSource(component), component.Identifier);
        }
    }

    [Fact]
    public void Snapshot_DuplicateNazcaFunction_FirstTemplateWins_LikeTheLinearSearch()
    {
        var library = new[]
        {
            new ComponentTemplate { Name = "Coupler A", NazcaFunctionName = "nazca_shared", PdkSource = "PDK A" },
            new ComponentTemplate { Name = "Coupler B", NazcaFunctionName = "nazca_shared", PdkSource = "PDK B" },
        };
        var component = TestComponentFactory.CreateStraightWaveGuide();
        component.NazcaFunctionName = "nazca_shared";
        var resolver = new ComponentTemplateResolver([], library);

        var lookup = resolver.Snapshot();

        lookup.Name(component).ShouldBe("Coupler A");
        lookup.PdkSource(component).ShouldBe("PDK A");
        resolver.Name(component).ShouldBe("Coupler A");
        resolver.PdkSource(component).ShouldBe("PDK A");
    }

    [Fact]
    public void Snapshot_DerivedNazcaFunctionAndGdsFactory_MatchTheResolver()
    {
        var library = new[]
        {
            new ComponentTemplate { Name = "Ring Filter", PdkSource = "Derived PDK" },
            new ComponentTemplate { Name = "MMI", NazcaFunctionName = "nazca_mmi", GdsFactoryFunction = "pdk_a.mmi", PdkSource = "GF A" },
            new ComponentTemplate { Name = "MMI", NazcaFunctionName = "nazca_mmi", GdsFactoryFunction = "pdk_b.mmi", PdkSource = "GF B" },
        };
        var derived = TestComponentFactory.CreateStraightWaveGuide();
        derived.NazcaFunctionName = "nazca_ring_filter";
        var gdsFactory = TestComponentFactory.CreateStraightWaveGuide();
        gdsFactory.NazcaFunctionName = "nazca_mmi";
        gdsFactory.GdsFactoryFunction = "pdk_b.mmi";
        var unknown = TestComponentFactory.CreateStraightWaveGuide();
        unknown.NazcaFunctionName = "nazca_unknown";
        var resolver = new ComponentTemplateResolver([], library);

        var lookup = resolver.Snapshot();

        foreach (var component in new[] { derived, gdsFactory, unknown })
        {
            lookup.Name(component).ShouldBe(resolver.Name(component));
            lookup.PdkSource(component).ShouldBe(resolver.PdkSource(component));
        }
        lookup.PdkSource(derived).ShouldBe("Derived PDK");
        lookup.PdkSource(gdsFactory).ShouldBe("GF B");
        lookup.PdkSource(unknown).ShouldBeNull();
        lookup.Name(unknown).ShouldBe(unknown.Identifier);
    }

    private static IEnumerable<Component> WithDescendants(Component component)
    {
        yield return component;
        if (component is not ComponentGroup group)
            yield break;
        foreach (var child in group.ChildComponents.SelectMany(WithDescendants))
            yield return child;
    }
}
