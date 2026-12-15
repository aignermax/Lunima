using UnitTests.Helpers;
using CAP.Avalonia.Services;
using Shouldly;
using UnitTests.Integration;
using Xunit;

namespace UnitTests.Export.OpenEbl;

/// <summary>
/// openEBL (SiEPICfab EBeam) readiness spike (#1299): exports the shipped
/// Mach-Zehnder Interferometer example through the real nazca path and runs the
/// vendored headless port of openEBL's automated submission checks
/// (<c>scripts/openebl/openebl_submission_check.py</c>, ported from
/// <c>run_submission_checks.py</c> in the openEBL-2026-10 repository:
/// single top cell, floorplan bounding box 605 x 410 µm on layers (1,0)+(4,0),
/// black-box cell census, PDK layer conformity) against the produced GDS.
/// <para>
/// The assertions pin the CURRENT gap set on purpose: the MZI example is a
/// Demo-PDK teaching design, so its export uses demofab geometry and nazca's
/// default interconnect layer — none of which exist in the SiEPIC EBeam PDK
/// layer map, and the export carries neither a (99,0) floorplan nor (10,0)
/// <c>opt_in</c> measurement labels. When an EBeam layer map / floorplan /
/// label convention lands, this test is updated to expect zero errors.
/// </para>
/// <para>
/// Gating: needs a Python with nazca + klayout + siepic_ebeam_pdk (installed on
/// the CI runner by the "Install Nazca + KLayout + SiEPIC PDK" step); skips
/// cleanly elsewhere. Setting LUNIMA_OPENEBL_ARTIFACT_DIR copies the script,
/// GDS and checker output there for inspection (used by the readiness report).
/// </para>
/// </summary>
[Trait("Category", "Slow")]
public class OpenEblMziReadinessTests
{
    private const string ExampleFileName = "Mach-Zehnder Interferometer.lun";

    [SkippableFact]
    [Trait("Category", "Heavy")]
    public async Task MziExample_OpenEblSubmissionChecks_PinCurrentGaps()
    {
        var python = await FindOpenEblCheckPythonAsync();
        Skip.If(python == null, "No Python with nazca + klayout + siepic_ebeam_pdk (expected on CI).");

        // ── 1. Load the shipped example through the real load path ──
        var examplePath = Path.Combine(ExampleDesignFilesTests.ExamplesDirectory(), ExampleFileName);
        var canvas = await ExampleCanvasLoader.LoadCanvas(examplePath);
        canvas.Components.Count.ShouldBe(7);
        canvas.Connections.Count.ShouldBe(7);

        // ── 2. Export with the app's own exporter; nothing may be skipped ──
        var skippedConnections = new List<string>();
        var exportWarnings = new List<string>();
        var script = new SimpleNazcaExporter().Export(
            canvas, skippedConnections: skippedConnections, exportWarnings: exportWarnings);
        skippedConnections.ShouldBeEmpty("every MZI route must be real, exportable geometry");
        exportWarnings.ShouldBeEmpty();

        // ── 3. Run the export under real nazca ──
        var dir = Path.Combine(Path.GetTempPath(), "lunima-openebl-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            var scriptPath = Path.Combine(dir, "mzi.py");
            await File.WriteAllTextAsync(scriptPath, script);
            var run = await SiepicRealGeometryExportTests.RunPythonAsync(python, dir, scriptPath);
            run.ExitCode.ShouldBe(0, $"nazca export script failed:\n{run.StdOut}\n{run.StdErr}");
            var gdsPath = Path.ChangeExtension(scriptPath, ".gds");
            File.Exists(gdsPath).ShouldBeTrue($"script did not write {gdsPath}:\n{run.StdOut}");

            // ── 4. Run the vendored headless port of openEBL's submission checks ──
            var checkerPath = OpenEblScriptFiles.SubmissionCheckScriptPath;
            var check = await SiepicRealGeometryExportTests.RunPythonAsync(python, dir, checkerPath, gdsPath);
            check.ExitCode.ShouldBe(0, $"submission-check port crashed:\n{check.StdOut}\n{check.StdErr}");
            var output = check.StdOut;
            var errorCount = int.Parse(output.TrimEnd().Split('\n').Last().Trim());

            CopyArtifacts(dir, scriptPath, gdsPath, checkerPath, output);

            // ── 5. Pin the current readiness state ──
            output.ShouldContain("Top cell: ConnectAPIC_Design");
            output.ShouldNotContain("does not have 1 top cell");
            // Today's demofab export is ~620 µm wide on the checked layers — over
            // the 605 µm openEBL die width even before any re-layout for EBeam.
            output.ShouldContain("exceeds allowed size 605.000 um x 410.000 um");
            output.ShouldContain("Number of unreplaced BB cells: 0");

            // The gaps the readiness report lists, pinned one by one: the
            // representative non-PDK layers (nazca's default interconnect, the
            // demofab waveguide/pin layers, the parametric-straight bb_body frame),
            // the missing floorplan, the missing measurement labels, and the exact
            // current error count (15 layer errors + 1 floorplan-size error).
            output.ShouldContain("Error: the layer 1111/0 in the design is not defined in the PDK.");
            output.ShouldContain("Error: the layer 1/20 in the design is not defined in the PDK.");
            output.ShouldContain("Error: the layer 1003/0 in the design is not defined in the PDK.");
            output.ShouldContain("Error: the layer 501/1 in the design is not defined in the PDK.");
            output.ShouldContain("Floorplan (99/0) shapes: 0");
            output.ShouldContain("opt_in labels (10/0): 0");
            errorCount.ShouldBe(16,
                "the MZI export is NOT openEBL-ready today — this pin flips when the gap list is closed");
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* temp cleanup best effort */ }
        }
    }

    /// <summary>
    /// When LUNIMA_OPENEBL_ARTIFACT_DIR is set, copies the export script, the GDS,
    /// the checker and its raw output there (the readiness report quotes them).
    /// </summary>
    internal static void CopyArtifacts(
        string workDir, string scriptPath, string gdsPath, string checkerPath, string checkerOutput)
    {
        var artifactDir = Environment.GetEnvironmentVariable("LUNIMA_OPENEBL_ARTIFACT_DIR");
        if (string.IsNullOrEmpty(artifactDir))
            return;
        Directory.CreateDirectory(artifactDir);
        File.Copy(scriptPath, Path.Combine(artifactDir, Path.GetFileName(scriptPath)), overwrite: true);
        File.Copy(gdsPath, Path.Combine(artifactDir, Path.GetFileName(gdsPath)), overwrite: true);
        File.Copy(checkerPath, Path.Combine(artifactDir, Path.GetFileName(checkerPath)), overwrite: true);
        File.WriteAllText(Path.Combine(artifactDir, "openebl_check_output.txt"), checkerOutput);
    }

    /// <summary>
    /// Locates a Python with nazca + klayout + siepic_ebeam_pdk: first a Lunima
    /// managed env (%LOCALAPPDATA%/Lunima/envs/*), then python/python3 on PATH.
    /// Same probe order as <see cref="SiepicRealGeometryExportTests"/>, but without
    /// gdsfactory — the openEBL check port does not need it, and the CI runner
    /// installs exactly these three packages.
    /// </summary>
    internal static Task<string?> FindOpenEblCheckPythonAsync() =>
        FindPythonWithImportsAsync("import klayout.db, siepic_ebeam_pdk, nazca");

    /// <summary>
    /// Same probe as <see cref="FindOpenEblCheckPythonAsync"/>, additionally requiring
    /// SiEPIC-Tools — the functional-verification port (<c>layout_check</c>) imports it.
    /// </summary>
    internal static Task<string?> FindOpenEblVerificationPythonAsync() =>
        FindPythonWithImportsAsync("import klayout.db, siepic_ebeam_pdk, nazca, SiEPIC");

    /// <summary>
    /// One probe per import statement and test process: importing klayout + siepic_ebeam_pdk
    /// takes seconds, and the interpreters cannot change while the tests run.
    /// </summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<Task<string?>>> ProbedPythons = new();

    private static Task<string?> FindPythonWithImportsAsync(string importStatement) =>
        ProbedPythons.GetOrAdd(importStatement,
            statement => new Lazy<Task<string?>>(() => FindPythonWithImportsUncachedAsync(statement))).Value;

    private static async Task<string?> FindPythonWithImportsUncachedAsync(string importStatement)
    {
        var envs = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lunima", "envs");
        if (Directory.Exists(envs))
        {
            foreach (var root in Directory.GetDirectories(envs))
            {
                foreach (var rel in new[] { Path.Combine("Scripts", "python.exe"), Path.Combine("bin", "python") })
                {
                    var py = Path.Combine(root, rel);
                    if (File.Exists(py) && await Probe(py, importStatement))
                        return py;
                }
            }
        }

        foreach (var candidate in new[] { "python", "python3" })
        {
            if (await Probe(candidate, importStatement))
                return candidate;
        }
        return null;
    }

    private static async Task<bool> Probe(string python, string importStatement)
    {
        try
        {
            var probe = await SiepicRealGeometryExportTests.RunPythonAsync(
                python, Path.GetTempPath(), "-c", importStatement);
            return probe.ExitCode == 0;
        }
        catch
        {
            return false;   // not on PATH at all
        }
    }

}
