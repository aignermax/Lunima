"""Solver-free tests of the 3D bend reference: geometry plan, normalization, resume and manifest."""
import copy
import hashlib
import importlib.util
import json
import math
from pathlib import Path
import sys
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "scripts" / "bend_reference_3d"
sys.path.insert(0, str(SOURCE))
import analyze  # noqa: E402
import plan  # noqa: E402

_SPEC = importlib.util.spec_from_file_location("bend_run_sweep", SOURCE / "run_sweep.py")
run_sweep = importlib.util.module_from_spec(_SPEC)
_SPEC.loader.exec_module(run_sweep)
CONFIG = json.loads((SOURCE / "experiment.json").read_text())
WIDTH, RADIUS = 0.5, 2.0


def _material(layout, x, y, z=0.0):
    return plan.material_at(layout["primitives"], x, y, z)


def _run(kind, output_forward, hashes, radius=RADIUS):
    powers = [dict(wavelength_nm=w, input_forward=1.0, input_backward=0.0,
                   output_forward=output_forward, output_backward=0.0)
              for w in CONFIG["wavelengths_nm"]]
    return dict(width_um=WIDTH, radius_um=radius, resolution=32, kind=kind, padding_um=CONFIG["lateral_padding_um"],
                reference_length_um=plan.reference_length(CONFIG, radius), powers=powers,
                provenance=dict(version=CONFIG["meep_module_version"],
                                experiment_sha256=hashes["experiment.json"],
                                script_sha256=hashes["collect.py"],
                                plan_sha256=hashes["plan.py"]))


class GeometryPlanTests(unittest.TestCase):
    def setUp(self):
        self.bend = plan.layout(CONFIG, WIDTH, RADIUS, "bend")
        self.straight = plan.layout(CONFIG, WIDTH, RADIUS, "straight")

    def test_bend_centreline_is_core_along_the_whole_quarter_turn(self):
        for degrees in range(0, 91, 5):
            angle = math.radians(degrees)
            x, y = RADIUS * math.sin(angle), RADIUS - RADIUS * math.cos(angle)
            with self.subTest(degrees=degrees):
                self.assertEqual("core", _material(self.bend, x, y))

    def test_bend_ring_is_masked_outside_its_quadrant(self):
        self.assertEqual("cladding", _material(self.bend, -RADIUS, RADIUS))
        self.assertEqual("cladding", _material(self.bend, 0, 2 * RADIUS))
        self.assertEqual("cladding", _material(self.bend, RADIUS / 2, RADIUS))

    def test_core_has_the_stack_height_and_width(self):
        half = CONFIG["core_height_um"] / 2
        self.assertEqual("core", _material(self.bend, -1, 0, 0.99 * half))
        self.assertEqual("cladding", _material(self.bend, -1, 0, 1.01 * half))
        self.assertEqual("core", _material(self.straight, 1, 0.99 * WIDTH / 2))
        self.assertEqual("cladding", _material(self.straight, 1, 1.01 * WIDTH / 2))

    def test_arms_are_tangent_and_reach_the_cell_boundary(self):
        sx, sy, _ = self.bend["cell_size"]
        cx, cy, _ = self.bend["cell_center"]
        self.assertEqual("core", _material(self.bend, cx - 0.999 * sx / 2, 0))
        self.assertEqual("core", _material(self.bend, RADIUS, cy + 0.999 * sy / 2))
        self.assertEqual("core", _material(self.straight, self.straight["cell_center"][0]
                                           + 0.999 * self.straight["cell_size"][0] / 2, 0))

    def test_straight_core_is_finite_so_meep_containment_stays_defined(self):
        for primitive in self.straight["primitives"] + self.bend["primitives"]:
            values = primitive.get("size", (primitive.get("radius", 0),))
            self.assertTrue(all(math.isfinite(v) for v in values))

    def test_monitors_bound_an_equal_centreline_length(self):
        bend_in, bend_out = self.bend["input"]["center"], self.bend["output"]["center"]
        self.assertEqual((RADIUS, bend_in[1]), (bend_out[0], 0))
        arc = -bend_in[0] + math.pi * RADIUS / 2 + (bend_out[1] - RADIUS)
        straight = self.straight["output"]["center"][0] - self.straight["input"]["center"][0]
        self.assertAlmostEqual(plan.reference_length(CONFIG, RADIUS), arc, places=12)
        self.assertAlmostEqual(plan.reference_length(CONFIG, RADIUS), straight, places=12)
        self.assertEqual("y", self.bend["output"]["direction"])

    def test_source_and_monitors_stay_outside_the_pml(self):
        for layout in (self.bend, self.straight):
            sx, sy, _ = layout["cell_size"]
            cx, cy, _ = layout["cell_center"]
            pml = layout["pml_um"]
            for key in ("source", "input", "output"):
                x, y = layout[key]["center"]
                with self.subTest(kind=layout["kind"], key=key):
                    self.assertLess(abs(x - cx), sx / 2 - pml)
                    self.assertLess(abs(y - cy), sy / 2 - pml)
            self.assertLessEqual(layout["mode_window"][1], layout["cell_size"][2] - 2 * pml)

    def test_invalid_geometry_is_rejected(self):
        with self.assertRaises(ValueError):
            plan.layout(CONFIG, WIDTH, WIDTH / 4, "bend")
        with self.assertRaises(ValueError):
            plan.layout(CONFIG, WIDTH, RADIUS, "spiral")
        narrow = dict(CONFIG, mode_window_lateral_um=10)
        with self.assertRaises(ValueError):
            plan.layout(narrow, WIDTH, RADIUS, "bend")

    def test_matrix_covers_every_width_radius_resolution_and_kind_once(self):
        points = plan.sweep_points(CONFIG)
        expected = (len(CONFIG["widths_um"]) * len(CONFIG["radii_um"])
                    * len(CONFIG["resolutions_px_per_um"]) * 2)
        stems = {plan.point_stem(p["width_um"], p["radius_um"], p["resolution"], p["kind"],
                                 p["padding_um"]) for p in points}
        self.assertEqual(expected, len(points))
        self.assertEqual(expected, len(stems))
        self.assertIn("bend-w450-r1.5-n40-pad2", stems)

    def test_probe_repeats_one_resolution_with_a_more_distant_pml(self):
        points = plan.probe_points(CONFIG)
        thick = [p for p in points if p["padding_um"] > CONFIG["lateral_padding_um"]]
        self.assertEqual(2, len(thick))
        self.assertEqual({"bend", "straight"}, {p["kind"] for p in thick})

    def test_voxel_estimate_uses_the_z_mirror(self):
        point = dict(width_um=WIDTH, radius_um=RADIUS, resolution=10, kind="bend", padding_um=2.0)
        sx, sy, sz = self.bend["cell_size"]
        self.assertEqual(math.ceil(sx * 10) * math.ceil(sy * 10) * math.ceil(sz * 5),
                         plan.voxel_estimate(CONFIG, point))


class NormalizationTests(unittest.TestCase):
    def setUp(self):
        self.hashes = analyze.source_hashes()

    def test_excess_loss_divides_out_the_equal_length_straight(self):
        straight = 0.97
        bend = straight * 10 ** (-0.013 / 10)
        runs = {(WIDTH, RADIUS, 32, 2.0, "straight"): _run("straight", straight, self.hashes),
                (WIDTH, RADIUS, 32, 2.0, "bend"): _run("bend", bend, self.hashes)}
        losses = analyze.excess_losses(runs)
        self.assertEqual(3, len(losses))
        for value in losses.values():
            self.assertAlmostEqual(0.013, value, places=12)

    def test_bend_without_straight_reference_yields_no_loss(self):
        runs = {(WIDTH, RADIUS, 32, 2.0, "bend"): _run("bend", 0.9, self.hashes)}
        self.assertEqual({}, analyze.excess_losses(runs))

    def test_anchor_check_puts_grid_spread_before_agreement(self):
        anchor = dict(loss_db_per_90=0.013)
        tolerance, status = analyze.anchor_status(0.013, 0.006, anchor, CONFIG)
        self.assertEqual((0.01, "inconclusive"), (tolerance, status))
        self.assertEqual("agree", analyze.anchor_status(0.02, 0.001, anchor, CONFIG)[1])
        self.assertEqual("diverge", analyze.anchor_status(0.13, 0.001, anchor, CONFIG)[1])
        self.assertEqual(0.3 * 0.086, analyze.anchor_status(0.086, 0, dict(loss_db_per_90=0.086),
                                                            CONFIG)[0])

    def test_anchor_uses_nearest_width_and_two_finest_resolutions(self):
        losses = {(w, 2, n, 2.0, 1550): value for w, n, value in [
            (0.5, 24, 0.5), (0.45, 24, 0.9), (0.45, 32, 0.016), (0.45, 48, 0.014)]}
        rows = analyze.anchor_rows(losses, CONFIG)
        self.assertEqual(1, len(rows))
        self.assertEqual((0.45, 48, "agree"), (rows[0]["simulated_width_um"],
                                               rows[0]["resolution"], rows[0]["status"]))
        self.assertAlmostEqual(0.002, rows[0]["uncertainty"], places=12)

    def test_runs_from_another_recipe_or_with_bad_paths_are_rejected(self):
        mutations = [lambda run: run["provenance"].update(plan_sha256="stale"),
                     lambda run: run["provenance"].update(version="0"),
                     lambda run: run.update(reference_length_um=1),
                     lambda run: run["powers"].pop()]
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory)
            for mutation in mutations:
                run = _run("bend", 0.9, self.hashes)
                mutation(run)
                (path / "point.json").write_text(json.dumps(run))
                with self.assertRaises(ValueError):
                    analyze.load_runs(path, CONFIG, self.hashes)
            for name in ("point.json", "copy.json"):
                (path / name).write_text(json.dumps(_run("bend", 0.9, self.hashes)))
            with self.assertRaisesRegex(ValueError, "Duplicate"):
                analyze.load_runs(path, CONFIG, self.hashes)


class CommittedProbeTests(unittest.TestCase):
    PROBE = ROOT / "docs" / "benchmarks" / "bend-reference-3d" / "probe"

    def test_probe_artifacts_match_their_manifest(self):
        manifest = json.loads((self.PROBE / "manifest.json").read_text())
        self.assertEqual(2 * len(plan.probe_points(CONFIG)), len(manifest["sha256"]))
        for name, expected in manifest["sha256"].items():
            self.assertEqual(expected, hashlib.sha256((self.PROBE / name).read_bytes()).hexdigest(),
                             name)

    def test_probe_was_produced_by_the_checked_in_recipe(self):
        runs = analyze.load_runs(self.PROBE, CONFIG)
        self.assertEqual(len(plan.probe_points(CONFIG)), len(runs))
        losses = analyze.excess_losses(runs)
        self.assertEqual(3 * len(plan.probe_points(CONFIG)) // 2, len(losses))


class ResumeAndManifestTests(unittest.TestCase):
    def test_only_current_results_are_skipped(self):
        hashes = analyze.source_hashes()
        points = plan.probe_points(CONFIG)[:3]
        stems = [plan.point_stem(**run_sweep._stem_args(p)) for p in points]
        with tempfile.TemporaryDirectory() as directory:
            output = Path(directory)
            (output / f"{stems[0]}.json").write_text(json.dumps(_run("bend", 0.9, hashes)))
            stale = copy.deepcopy(_run("bend", 0.9, hashes))
            stale["provenance"]["script_sha256"] = "old"
            (output / f"{stems[1]}.json").write_text(json.dumps(stale))
            self.assertEqual(points[1:], run_sweep.pending(points, output, hashes))

    def test_manifest_hashes_every_raw_artifact(self):
        with tempfile.TemporaryDirectory() as directory:
            output = Path(directory)
            (output / "a.json").write_text("{}")
            (output / "a.log").write_text("log")
            (output / "a.tmp").write_text("partial")
            run_sweep.write_manifest(output, b"config")
            manifest = json.loads((output / "manifest.json").read_text())
            self.assertEqual({"a.json", "a.log"}, set(manifest["sha256"]))
            self.assertEqual(hashlib.sha256(b"log").hexdigest(), manifest["sha256"]["a.log"])
            self.assertEqual(hashlib.sha256(b"config").hexdigest(), manifest["experiment_sha256"])


if __name__ == "__main__":
    unittest.main()
