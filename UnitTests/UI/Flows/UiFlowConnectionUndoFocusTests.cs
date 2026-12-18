using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using CAP.Avalonia.ViewModels.Canvas;
using CAP_Core.Components.Connections;
using CAP_Core.Routing;
using CommunityToolkit.Mvvm.Input;
using Shouldly;
using UnitTests.Helpers;
using Xunit;

namespace UnitTests.UI.Flows;

/// <summary>
/// User story: restyle a selected connection in the properties panel, then press Ctrl+Z while
/// focus is still in the panel — on the style dropdown or in a text field with nothing of its
/// own to undo. The design edit must be undone, and the dropdown must show the restored style.
/// </summary>
[Trait("Category", "UiFlows")]
// Boots the real MainWindow through the input pipeline — too heavy for local default runs.
[Trait("Category", "Slow")]
[Collection("LocalizationSingleton")]
public class UiFlowConnectionUndoFocusTests
{
    private static readonly TimeSpan CompletionTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Keyboard history restores the selected style and geometry without editing other content.</summary>
    [AvaloniaFact]
    public async Task CtrlZ_WithStyleDropdownFocused_UndoesAndRefreshesTheDropdown()
    {
        using var host = new UiFlowTestHost();
        var unrelated = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        unrelated.PhysicalY = 800;
        host.Vm.Canvas.AddComponent(unrelated);
        var connection = AddSelectedConnection(host);
        await host.Vm.Canvas.RecalculateRoutesAsync().WaitAsync(CompletionTimeout);
        var originalRoute = RoutePoints(connection);
        var components = host.Vm.Canvas.Components.Select(c =>
            (c.Component, c.Component.PhysicalX, c.Component.PhysicalY)).ToArray();
        var connections = host.Vm.Canvas.Connections.ToArray();
        var combo = StyleComboBox(host);
        combo.Focus().ShouldBeTrue();

        combo.SelectedItem = WaveguideType.Bend;
        UiInput.RunJobs();
        connection.Connection.Type.ShouldBe(WaveguideType.Bend);
        combo.IsFocused.ShouldBeTrue();

        await PressHistoryAsync(host, Key.Z, host.Vm.UndoCommand);

        connection.Connection.Type.ShouldBe(WaveguideType.Auto);
        host.Vm.BottomPanel.ConnectionRouting.SelectedStyle.ShouldBe(WaveguideType.Auto,
            "a stale dropdown entry makes re-picking that style a silent no-op");
        combo.SelectedItem.ShouldBe(WaveguideType.Auto);
        RoutePoints(connection).ShouldBe(originalRoute);
        AssertUnrelatedContent();

        await PressHistoryAsync(host, Key.Y, host.Vm.RedoCommand);
        connection.Connection.Type.ShouldBe(WaveguideType.Bend);
        combo.SelectedItem.ShouldBe(WaveguideType.Bend);
        host.Vm.BottomPanel.ConnectionRouting.SelectedStyle.ShouldBe(WaveguideType.Bend);
        var editedRoute = RoutePoints(connection);
        AssertUnrelatedContent();

        await PressHistoryAsync(host, Key.Z, host.Vm.UndoCommand);
        connection.Connection.Type.ShouldBe(WaveguideType.Auto);
        combo.SelectedItem.ShouldBe(WaveguideType.Auto);
        RoutePoints(connection).ShouldBe(originalRoute);
        combo.SelectedItem = WaveguideType.Bend;
        UiInput.RunJobs();
        connection.Connection.Type.ShouldBe(WaveguideType.Bend, "re-picking the undone style applies it again");
        await host.Vm.Canvas.Routing.DrainPendingWorkAsync().WaitAsync(CompletionTimeout);
        RoutePoints(connection).ShouldBe(editedRoute);
        AssertUnrelatedContent();

        void AssertUnrelatedContent()
        {
            combo.IsFocused.ShouldBeTrue();
            host.Vm.Canvas.Components.Select(c =>
                (c.Component, c.Component.PhysicalX, c.Component.PhysicalY)).ShouldBe(components);
            host.Vm.Canvas.Connections.ShouldBe(connections);
        }
    }

    /// <summary>An untouched text field forwards keyboard history to the design.</summary>
    [AvaloniaFact]
    public async Task CtrlZ_WithUntouchedTextFieldFocused_UndoesTheDesignEdit()
    {
        using var host = new UiFlowTestHost();
        var connection = AddSelectedConnection(host);
        host.Vm.BottomPanel.ConnectionRouting.SelectedStyle = WaveguideType.Cobra;
        var textBox = UiInput.Descendants<TextBox>(host.Window).First(t => t.IsEffectivelyVisible);
        textBox.Focus().ShouldBeTrue();
        UiInput.RunJobs();
        textBox.CanUndo.ShouldBeFalse();

        await PressHistoryAsync(host, Key.Z, host.Vm.UndoCommand);

        connection.Connection.Type.ShouldBe(WaveguideType.Auto);
        await PressHistoryAsync(host, Key.Y, host.Vm.RedoCommand);
        connection.Connection.Type.ShouldBe(WaveguideType.Cobra);
    }

    private static async Task PressHistoryAsync(UiFlowTestHost host, Key key, IAsyncRelayCommand command)
    {
        command.CanExecute(null).ShouldBeTrue();
        UiInput.PressKey(host.Window, key, RawInputModifiers.Control);
        var execution = command.ExecutionTask;
        execution.ShouldNotBeNull("the real key event must dispatch the history command");
        // History drains background routing before mutation; pumping queued UI jobs alone cannot await it.
        await execution.WaitAsync(CompletionTimeout);
        await host.Vm.Canvas.Routing.DrainPendingWorkAsync().WaitAsync(CompletionTimeout);
        UiInput.RunJobs();
    }

    private static (Type Kind, (double X, double Y) Start, (double X, double Y) End,
        double StartAngle, double EndAngle, double Length)[] RoutePoints(WaveguideConnectionViewModel connection)
    {
        var path = connection.Connection.RoutedPath;
        path.ShouldNotBeNull();
        path.Segments.ShouldNotBeEmpty();
        path.IsBlockedFallback.ShouldBeFalse();
        return path.Segments.Select(s => (s.GetType(), s.StartPoint, s.EndPoint,
            s.StartAngleDegrees, s.EndAngleDegrees, s.LengthMicrometers)).ToArray();
    }

    private static WaveguideConnectionViewModel AddSelectedConnection(UiFlowTestHost host)
    {
        var vm = host.Vm;
        var start = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        var end = TestComponentFactory.CreateStraightWaveGuideWithPhysicalPins();
        end.PhysicalX = 400;
        vm.Canvas.AddComponent(start);
        vm.Canvas.AddComponent(end);
        var startPin = start.PhysicalPins.First(p => p.Name == "out");
        var endPin = end.PhysicalPins.First(p => p.Name == "in");
        var (sx, sy) = startPin.GetAbsolutePosition();
        var (ex, ey) = endPin.GetAbsolutePosition();
        var path = new RoutedPath();
        path.Segments.Add(new StraightSegment(sx, sy, ex, ey, 0));
        var connection = vm.Canvas.ConnectPinsWithCachedRoute(startPin, endPin, path)!;
        connection.IsSelected = true;
        vm.CanvasInteraction.SelectedWaveguideConnection = connection;
        UiInput.RunJobs();
        return connection;
    }

    private static ComboBox StyleComboBox(UiFlowTestHost host) =>
        UiInput.Descendants<ComboBox>(host.Window)
            .Single(c => ReferenceEquals(c.ItemsSource, host.Vm.BottomPanel.ConnectionRouting.RoutingStyles));
}
