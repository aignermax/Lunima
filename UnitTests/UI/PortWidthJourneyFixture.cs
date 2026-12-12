using System.Text.Json;
using CAP.Avalonia.Services.Solvers;
using CAP_Core.Export;
using Moq;
using UnitTests.Solvers;

namespace UnitTests.UI;

/// <summary>Serialized geometry and a local subprocess response, without solver packages or network access.</summary>
internal static class PortWidthJourneyFixture
{
    internal static Mock<IPdkGeometryRenderer> Renderer(bool missingWidth, bool declaredWidths)
    {
        var json = JsonSerializer.Serialize(new
        {
            success = true,
            bbox = new { xmin = -1, ymin = -0.6, xmax = 20, ymax = 0.6 },
            polygons = new[] { new { layer = 1, vertices = new[]
                { new[] { 0.0, -0.4 }, new[] { 20.0, -0.6 }, new[] { 20.0, 0.6 }, new[] { 0.0, 0.4 } } } },
            pins = new[]
            {
                new { name = "a0", x = missingWidth ? -1 : 0, y = 0, angle = 180,
                    width = declaredWidths ? (double?)0.8 : null },
                new { name = "b0", x = 20, y = 0, angle = 0, width = declaredWidths ? (double?)1.2 : null },
            },
        });
        var renderer = new Mock<IPdkGeometryRenderer>(MockBehavior.Strict);
        renderer.Setup(r => r.RenderAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => NazcaComponentPreviewService.ParseOutput(json));
        return renderer;
    }

    internal static Task<ControlledSolverProcess> SolverAsync() => ControlledSolverProcess.CreateAsync("""
        import json
        from pathlib import Path
        raw = sys.stdin.read()
        request = json.loads(raw)
        mode = request['mode']
        Path(__file__).with_name(mode + '.json').write_text(raw, encoding='utf-8')
        if mode == 'check':
            response = {'success': True, 'tidy3d_version': 'fixture'}
        elif mode == 'estimate':
            response = {'success': True, 'estimated_credits': 0, 'simulation_count': 2}
        else:
            response = {'success': True, 'is_3d': True, 'ports': ['port 2', 'port 1'],
                'wavelengths': [1.55], 's': {
                    'port 1@0,port 1@0': [[0.01, 0.02]],
                    'port 2@0,port 1@0': [[0.3, -0.4]],
                    'port 1@0,port 2@0': [[0.5, 0.2]],
                    'port 2@0,port 2@0': [[-0.02, 0.01]]}}
        print(json.dumps(response), flush=True)
        os._exit(0)
        """);

    internal static string RequestPath(ControlledSolverProcess process, string mode) =>
        Path.Combine(Path.GetDirectoryName(process.ScriptPath)!, mode + ".json");

    internal static Tidy3dSMatrixService Service(ControlledSolverProcess process) =>
        new(process.PythonExecutable, process.ScriptPath, () => "fixture-only",
            timeout: TimeSpan.FromSeconds(15));
}
