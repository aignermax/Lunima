using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CAP.Avalonia.Controls.Canvas.ComponentPreview;
using CAP.Avalonia.ViewModels.Library;
using CAP_Core.Export;
using CAP_Core.Export.Contracts;
using Moq;
using Shouldly;
using Xunit;

namespace UnitTests.Canvas.ComponentPreview;

public class PreviewFailureHintViewModelTests
{
    [AvaloniaTheory]
    [InlineData("No module named 'nazca'", true, false)]
    [InlineData("No module named 'gdsfactory'", true, false)]
    [InlineData("Could not start Python 'python': missing executable", true, false)]
    [InlineData("module 'nazca' has no attribute 'wrong_name'", false, true)]
    [InlineData("name 'wrong_name' is not defined", false, true)]
    [InlineData("Raw Nazca code must define a 'component()' function returning a Nazca cell", false, true)]
    [InlineData("invalid syntax (<string>, line 2)", false, true)]
    [InlineData("No gdsfactory Component found. Assign your component to a variable named 'component'", false, true)]
    [InlineData("Preview script timed out after 30s.", false, false)]
    [InlineData("Preview script not found: /scripts/preview.py", false, false)]
    [InlineData("No module named 'custom_pdk'", false, false)]
    public async Task FailureOffersOnlyApplicableRecovery(string error, bool python, bool edit)
    {
        await using var fixture = new Fixture(error);
        await fixture.Fail("broken");
        fixture.Hint.Count.ShouldBe(1);
        fixture.Hint.ShowPythonEnvironments.ShouldBe(python);
        fixture.Hint.EditableComponents.Count.ShouldBe(edit ? 1 : 0);
        fixture.Hint.Summary.ShouldNotContain(error);
        fixture.Reports.ShouldBe(new[] { error });
        fixture.Hint.OpenConsoleCommand.Execute(null);
        fixture.ConsoleOpened.ShouldBeTrue();
        if (edit)
        {
            fixture.Hint.EditComponentCommand.Execute(fixture.Hint.EditableComponents.Single());
            fixture.Edited.ShouldBeSameAs(fixture.Templates[0]);
        }
        if (python)
        {
            await fixture.Hint.OpenPythonEnvironmentsCommand.ExecuteAsync(null);
            fixture.PythonOpened.ShouldBeTrue();
        }
    }

    [AvaloniaFact]
    public async Task CountDeduplicatesGeometryAndResetsAfterCodeChangeAndRetry()
    {
        await using var fixture = new Fixture("name 'missing' is not defined");
        await fixture.Fail("broken");
        await fixture.Fail("broken");
        await fixture.Fail("second");
        fixture.Hint.Count.ShouldBe(2);
        fixture.Hint.EditableComponents.Count.ShouldBe(2);
        fixture.Reports.Count.ShouldBe(2);
        fixture.Service.InvalidatePdkPreviews();
        fixture.Hint.Count.ShouldBe(0);
        fixture.Hint.EditableComponents.ShouldBeEmpty();
        fixture.Service.HasUnavailablePreviews.ShouldBeFalse();
        await fixture.Fail("broken");
        fixture.Service.RetryFailedPreviews();
        fixture.Hint.Count.ShouldBe(0);
    }

    [AvaloniaFact]
    public async Task AmbiguousDefinitionsOfferConsoleOnly()
    {
        await using var fixture = new Fixture("name 'missing' is not defined");
        fixture.Templates.Add(new() { Name = "Duplicate", NazcaFunctionName = "broken" });
        await fixture.Fail("broken");
        fixture.Hint.EditableComponents.ShouldBeEmpty();
        fixture.Hint.ShowPythonEnvironments.ShouldBeFalse();
    }

    [AvaloniaFact]
    public async Task UneditableDefinitionsAndRemovedTargetsNeverOpenAnUnrelatedEditor()
    {
        await using var fixture = new Fixture("name 'missing' is not defined");
        await fixture.Fail("broken");
        var target = fixture.Hint.EditableComponents.Single();
        fixture.Templates.Clear();
        fixture.Hint.EditComponentCommand.Execute(target);
        fixture.Edited.ShouldBeNull();
        fixture.ConsoleOpened.ShouldBeTrue();
        fixture.Service.RetryFailedPreviews();
        await fixture.Fail("broken");
        fixture.Hint.Count.ShouldBe(1);
        fixture.Hint.EditableComponents.ShouldBeEmpty();
    }

    private sealed class Fixture : IAsyncDisposable
    {
        public GdsPreviewRenderService Service { get; }
        public PreviewFailureHintViewModel Hint { get; }
        public List<ComponentTemplate> Templates { get; } = new()
        {
            new() { Name = "Broken", NazcaFunctionName = "broken" },
            new() { Name = "Second", NazcaFunctionName = "second" }
        };
        public List<string> Reports { get; } = new();
        public bool ConsoleOpened { get; private set; }
        public bool PythonOpened { get; private set; }
        public ComponentTemplate? Edited { get; private set; }

        public Fixture(string error)
        {
            var backend = new Mock<IPdkPreviewBackend>();
            backend.SetupGet(x => x.EnvironmentIdentity).Returns("test");
            backend.Setup(x => x.RenderAsync(It.IsAny<string?>(), It.IsAny<string>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(NazcaPreviewResult.Fail(error));
            Service = new(backend.Object, Mock.Of<IGdsPreviewCache>());
            Service.ReportPreviewFailure = Reports.Add;
            Hint = new(Service, () => Templates, _ => true, t => Edited = t,
                () => ConsoleOpened = true, () => { PythonOpened = true; return Task.CompletedTask; });
        }

        public async Task Fail(string function)
        {
            Service.TryGetGeometry(new(null, function, null));
            await Service.WaitForPendingAsync();
            Dispatcher.UIThread.RunJobs();
        }

        public async ValueTask DisposeAsync()
        {
            Hint.Dispose();
            await Service.DisposeAsync();
        }
    }
}
