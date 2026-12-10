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
DATA = ROOT / "docs" / "benchmarks" / "bend-reference-3d"
sys.path.insert(0, str(SOURCE))
import analyze  # noqa: E402
import plan  # noqa: E402

_SPEC = importlib.util.spec_from_file_location("bend_run_sweep", SOURCE / "run_sweep.py")
run_sweep = importlib.util.module_from_spec(_SPEC)
_SPEC.loader.exec_module(run_sweep)
CONFIG = json.loads((SOURCE / "experiment.json").read_text())
WIDTH, RADIUS = 0.5, 2.0
PADDING = CONFIG["lateral_padding_um"]


def _material(layout, x, y, z=0.0):
    return plan.material_at(layout["primitives"], x, y, z)


def _point(kind, resolution=32, radius=RADIUS):
    return dict(width_um=WIDTH, radius_um=radius, resolution=resolution, kind=kind,
                padding_um=PADDING)


def _run(kind, output_forward, resolution=32):
    point = _point(kind, resolution)
    powers = [dict(wavelength_nm=w, input_forward=1.0, input_backward=0.0,
                   output_forward=output_forward, output_backward=0.0)
              for w in CONFIG["wavelengths_nm"]]
    return dict(point, reference_length_um=plan.reference_length(CONFIG, RADIUS), powers=powers,
                provenance=dict(version=CONFIG["meep_module_version"],
                                recipe_sha256=plan.recipe_sha256(CONFIG, point),
                                script_sha256=analyze.collector_sha256()))


def _key(kind, resolution=32):
    return (WIDTH, RADIUS, resolution, PADDING, kind)


class GeometryPlanTests(unittest.TestCase):
    def setUp(self):
        self.bends = [plan.layout(CONFIG, WIDTH, RADIUS, kind) for kind in plan.BEND_KINDS]
        self.bend = self.bends[0]
        self.straight = plan.layout(CONFIG, WIDTH, RADIUS, "straight")

    def test_default_bend_is_one_seamless_prism(self):
        self.assertEqual(["prism"], [p["shape"] for p in self.bend["primitives"]])

    def test_bend_centreline_is_core_along_the_whole_quarter_turn(self):
        for layout in self.bends:
            for degrees in range(0, 91, 5):
                angle = math.radians(degrees)
                x, y = RADIUS * math.sin(angle), RADIUS - RADIUS * math.cos(angle)
                with self.subTest(kind=layout["kind"], degrees=degrees):
                    self.assertEqual("core", _material(layout, x, y))

    def test_bend_is_confined_to_its_quadrant(self):
        for layout in self.bends:
            with self.subTest(kind=layout["kind"]):
                self.assertEqual("cladding", _material(layout, -RADIUS, RADIUS))
                self.assertEqual("cladding", _material(layout, 0, 2 * RADIUS))
                self.assertEqual("cladding", _material(layout, RADIUS / 2, RADIUS))

    def test_prism_and_csg_describe_the_same_guide_away_from_the_edges(self):
        prism, csg = self.bends
        sx, sy, _ = prism["cell_size"]
        cx, cy, _ = prism["cell_center"]
        cells = 80
        differing = 0
        for i in range(cells):
            for j in range(cells):
                x = cx - sx / 2 + (i + 0.5) * sx / cells
                y = cy - sy / 2 + (j + 0.5) * sy / cells
                differing += _material(prism, x, y) != _material(csg, x, y)
        self.assertEqual(0, differing)

    def test_arc_facets_stay_far_below_one_grid_cell(self):
        sections = CONFIG["arc_sections"]
        outer = max(CONFIG["radii_um"]) + max(CONFIG["widths_um"]) / 2
        sagitta = outer * (1 - math.cos(math.pi / 4 / sections))
        finest = max(CONFIG["convergence_probe"]["resolutions_px_per_um"])
        self.assertLess(sagitta, 0.01 / finest)

    def test_core_has_the_stack_height_and_width(self):
        half = CONFIG["core_height_um"] / 2
        self.assertEqual("core", _material(self.bend, -1, 0, 0.99 * half))
        self.assertEqual("cladding", _material(self.bend, -1, 0, 1.01 * half))
        self.assertEqual("core", _material(self.straight, 1, 0.99 * WIDTH / 2))
        self.assertEqual("cladding", _material(self.straight, 1, 1.01 * WIDTH / 2))

    def test_arms_are_tangent_and_reach_the_cell_boundary(self):
        for layout in self.bends:
            sx, sy, _ = layout["cell_size"]
            cx, cy, _ = layout["cell_center"]
            self.assertEqual("core", _material(layout, cx - 0.999 * sx / 2, 0))
            self.assertEqual("core", _material(layout, RADIUS, cy + 0.999 * sy / 2))
        self.assertEqual("core", _material(self.straight, self.straight["cell_center"][0]
                                           + 0.999 * self.straight["cell_size"][0] / 2, 0))

    def test_primitives_are_finite_so_meep_containment_stays_defined(self):
        for layout in self.bends + [self.straight]:
            for primitive in layout["primitives"]:
                values = list(primitive.get("size", (primitive.get("radius", 0),)))
                values += [c for vertex in primitive.get("vertices", []) for c in vertex]
                self.assertTrue(all(math.isfinite(v) for v in values))

    def test_monitors_bound_an_equal_centreline_length(self):
        for offset in (1.0, 2.5):
            config = dict(CONFIG, output_offset_um=offset)
            bend = plan.layout(config, WIDTH, RADIUS, "bend")
            straight = plan.layout(config, WIDTH, RADIUS, "straight")
            bend_in, bend_out = bend["input"]["center"], bend["output"]["center"]
            arc = -bend_in[0] + math.pi * RADIUS / 2 + (bend_out[1] - RADIUS)
            flat = straight["output"]["center"][0] - straight["input"]["center"][0]
            with self.subTest(offset=offset):
                self.assertAlmostEqual(offset, bend_out[1] - RADIUS, places=12)
                self.assertAlmostEqual(plan.reference_length(config, RADIUS), arc, places=12)
                self.assertAlmostEqual(plan.reference_length(config, RADIUS), flat, places=12)

    def test_source_and_monitors_stay_outside_the_pml(self):
        for config in (CONFIG, dict(CONFIG, output_offset_um=3.0)):
            for kind in plan.KINDS:
                layout = plan.layout(config, WIDTH, RADIUS, kind)
                sx, sy, _ = layout["cell_size"]
                cx, cy, _ = layout["cell_center"]
                pml = layout["pml_um"]
                for key in ("source", "input", "output"):
                    x, y = layout[key]["center"]
                    with self.subTest(kind=kind, key=key):
                        # At least the source gap (0.5 µm) of guide before the PML.
                        self.assertLessEqual(abs(x - cx), sx / 2 - pml - 0.5 + 1e-12)
                        self.assertLess(abs(y - cy), sy / 2 - pml)
                self.assertLessEqual(layout["mode_window"][1], layout["cell_size"][2] - 2 * pml)

    def test_invalid_geometry_is_rejected(self):
        with self.assertRaises(ValueError):
            plan.layout(CONFIG, WIDTH, WIDTH / 4, "bend")
        with self.assertRaises(ValueError):
            plan.layout(CONFIG, WIDTH, RADIUS, "spiral")
        with self.assertRaises(ValueError):
            plan.layout(dict(CONFIG, mode_window_lateral_um=10), WIDTH, RADIUS, "bend")

    def test_sweep_covers_every_width_radius_resolution_and_kind_once(self):
        points = plan.sweep_points(CONFIG)
        expected = (len(CONFIG["widths_um"]) * len(CONFIG["radii_um"])
                    * len(CONFIG["resolutions_px_per_um"]) * 2)
        stems = {run_sweep.stem(p) for p in points}
        self.assertEqual(expected, len(stems))
        self.assertIn("bend-w450-r1.5-n40-pad1", stems)
        self.assertNotIn(10, CONFIG["radii_um"])

    def test_convergence_set_has_the_prism_ladder_and_a_csg_comparison(self):
        points = plan.convergence_points(CONFIG)
        ladder = CONFIG["convergence_probe"]["resolutions_px_per_um"]
        self.assertEqual(ladder, sorted({p["resolution"] for p in points if p["kind"] == "bend"}))
        self.assertEqual(ladder, sorted({p["resolution"] for p in points
                                         if p["kind"] == "straight"}))
        self.assertEqual([32], [p["resolution"] for p in points if p["kind"] == "bend-csg"])

    def test_voxel_estimate_uses_the_z_mirror(self):
        sx, sy, sz = self.bend["cell_size"]
        self.assertEqual(math.ceil(sx * 10) * math.ceil(sy * 10) * math.ceil(sz * 5),
                         plan.voxel_estimate(CONFIG, _point("bend", 10)))

    def test_recipe_tracks_physics_but_not_bookkeeping(self):
        point = _point("bend")
        base = plan.recipe_sha256(CONFIG, point)
        self.assertEqual(base, plan.recipe_sha256(dict(CONFIG, anchors=[], radii_um=[1]), point))
        self.assertNotEqual(base, plan.recipe_sha256(dict(CONFIG, core_index=3.48), point))
        self.assertNotEqual(base, plan.recipe_sha256(dict(CONFIG, output_offset_um=2), point))
        self.assertNotEqual(base, plan.recipe_sha256(CONFIG, _point("bend-csg")))


class NormalizationTests(unittest.TestCase):
    def test_excess_loss_divides_out_the_equal_length_straight(self):
        straight = 0.97
        runs = {_key("straight"): _run("straight", straight),
                _key("bend"): _run("bend", straight * 10 ** (-0.013 / 10)),
                _key("bend-csg"): _run("bend-csg", straight * 10 ** (-0.02 / 10))}
        losses = analyze.excess_losses(runs)
        self.assertEqual(6, len(losses))
        self.assertAlmostEqual(0.013, losses[_key("bend") + (1550,)], places=12)
        self.assertAlmostEqual(0.02, losses[_key("bend-csg") + (1550,)], places=12)

    def test_bend_without_straight_reference_yields_no_loss(self):
        self.assertEqual({}, analyze.excess_losses({_key("bend"): _run("bend", 0.9)}))

    def test_anchor_check_puts_grid_spread_before_agreement(self):
        anchor = dict(loss_db_per_90=0.013, cladding=CONFIG["cladding"])
        self.assertEqual((0.01, "inconclusive"), analyze.anchor_status(0.013, 0.006, anchor, CONFIG))
        self.assertEqual("agree", analyze.anchor_status(0.02, 0.001, anchor, CONFIG)[1])
        self.assertEqual("diverge", analyze.anchor_status(0.13, 0.001, anchor, CONFIG)[1])

    def test_anchor_with_other_cladding_is_never_agreement_or_divergence(self):
        for anchor in CONFIG["anchors"]:
            status = analyze.anchor_status(anchor["loss_db_per_90"], 0, anchor, CONFIG)[1]
            self.assertTrue(status.startswith("not comparable"), status)

    def test_anchor_uses_nearest_width_and_two_finest_resolutions(self):
        config = dict(CONFIG, anchors=[dict(CONFIG["anchors"][1], cladding=CONFIG["cladding"])])
        losses = {(w, 2, n, PADDING, "bend", 1550): value for w, n, value in [
            (0.5, 24, 0.5), (0.45, 24, 0.9), (0.45, 32, 0.016), (0.45, 48, 0.014)]}
        losses[(0.45, 2, 56, PADDING, "bend-csg", 1550)] = 5.0
        rows = analyze.anchor_rows(losses, config)
        self.assertEqual((0.45, 48, "agree"), (rows[0]["simulated_width_um"],
                                               rows[0]["resolution"], rows[0]["status"]))
        self.assertAlmostEqual(0.002, rows[0]["uncertainty"], places=12)

    def test_marginal_radii_are_labelled(self):
        losses = {(WIDTH, r, n, PADDING, "bend", w): 0.001 for r in (2, 5)
                  for n in CONFIG["resolutions_px_per_um"] for w in CONFIG["wavelengths_nm"]}
        rows = analyze.sweep_rows(losses, CONFIG)
        self.assertEqual({2: False, 5: True}, {row["radius_um"]: row["marginal"] for row in rows})

    def test_runs_from_another_recipe_or_with_bad_paths_are_rejected(self):
        mutations = [lambda run: run["provenance"].update(recipe_sha256="stale"),
                     lambda run: run["provenance"].update(script_sha256="stale"),
                     lambda run: run["provenance"].update(version="0"),
                     lambda run: run.update(resolution=40),
                     lambda run: run.update(reference_length_um=1),
                     lambda run: run["powers"].pop()]
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory)
            for mutation in mutations:
                run = _run("bend", 0.9)
                mutation(run)
                (path / "point.json").write_text(json.dumps(run))
                with self.assertRaises(ValueError):
                    analyze.load_runs(path, CONFIG)
            for name in ("point.json", "copy.json"):
                (path / name).write_text(json.dumps(_run("bend", 0.9)))
            with self.assertRaisesRegex(ValueError, "Duplicate"):
                analyze.load_runs(path, CONFIG)


class CommittedDataTests(unittest.TestCase):
    PROBE = DATA / "probe"

    def test_frozen_probe_matches_its_manifest(self):
        manifest = json.loads((self.PROBE / "manifest.json").read_text())
        self.assertEqual(16, len(manifest["sha256"]))
        for name, expected in manifest["sha256"].items():
            digest = hashlib.sha256((self.PROBE / name).read_bytes()).hexdigest()
            self.assertEqual(expected, digest, name)

    def test_frozen_probe_is_accepted_only_under_its_recorded_recipe(self):
        runs = analyze.load_runs(self.PROBE, CONFIG)
        self.assertEqual(8, len(runs))
        self.assertEqual(12, len(analyze.excess_losses(runs)))
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory)
            frozen = json.loads((self.PROBE / "provenance.json").read_text())
            (path / "provenance.json").write_text(json.dumps(dict(frozen, plan_sha256="other")))
            (path / "a.json").write_text((self.PROBE / "bend-w500-r2-n32-pad2.json").read_text())
            with self.assertRaises(ValueError):
                analyze.load_runs(path, CONFIG)

    def test_padding_evidence_matches_its_manifest(self):
        evidence = DATA / "padding-evidence"
        manifest = json.loads((evidence / "manifest.json").read_text())
        for name, expected in manifest["sha256"].items():
            digest = hashlib.sha256((evidence / name).read_bytes()).hexdigest()
            self.assertEqual(expected, digest, name)


    def test_convergence_probe_and_sweep_match_their_manifests(self):
        for folder, points in (("probe-convergence", 9), ("raw", 40)):
            data = DATA / folder
            manifest = json.loads((data / "manifest.json").read_text())
            self.assertEqual(2 * points, len(manifest["sha256"]), folder)
            for name, expected in manifest["sha256"].items():
                digest = hashlib.sha256((data / name).read_bytes()).hexdigest()
                self.assertEqual(expected, digest, f"{folder}/{name}")


class ResumeAndManifestTests(unittest.TestCase):
    def test_only_current_results_are_skipped(self):
        points = [_point("bend"), _point("straight"), _point("bend-csg")]
        with tempfile.TemporaryDirectory() as directory:
            output = Path(directory)
            (output / f"{run_sweep.stem(points[0])}.json").write_text(
                json.dumps(_run("bend", 0.9)))
            stale = copy.deepcopy(_run("straight", 0.9))
            stale["provenance"]["script_sha256"] = "old"
            (output / f"{run_sweep.stem(points[1])}.json").write_text(json.dumps(stale))
            self.assertEqual(points[1:], run_sweep.pending(points, output, CONFIG))

    def test_manifest_hashes_only_finished_points(self):
        with tempfile.TemporaryDirectory() as directory:
            output = Path(directory)
            (output / "a.json").write_text("{}")
            (output / "a.log").write_text("log")
            (output / "running.log").write_text("still writing")
            (output / "a.tmp").write_text("partial")
            run_sweep.write_manifest(output, b"config")
            manifest = json.loads((output / "manifest.json").read_text())
            self.assertEqual({"a.json", "a.log"}, set(manifest["sha256"]))
            self.assertEqual(hashlib.sha256(b"log").hexdigest(), manifest["sha256"]["a.log"])
            self.assertEqual(hashlib.sha256(b"config").hexdigest(), manifest["experiment_sha256"])

    def test_timeout_grows_with_point_cost(self):
        small = run_sweep.timeout_seconds(CONFIG, _point("bend", 32, 1))
        large = run_sweep.timeout_seconds(CONFIG, _point("bend", 56, 5))
        model = CONFIG["runtime_model"]
        self.assertGreaterEqual(small, model["minimum_timeout_s"])
        self.assertGreater(large, 4 * small)
        self.assertAlmostEqual(model["timeout_factor"] * plan.estimated_seconds(
            CONFIG, _point("bend", 56, 5)), large)

    def test_cost_model_reproduces_the_committed_probe_within_a_factor_two(self):
        run = json.loads((DATA / "probe" / "bend-w500-r2-n40-pad2.json").read_text())
        point = dict(_point("bend-csg", 40), padding_um=2.0)
        estimate = plan.estimated_seconds(dict(CONFIG, lateral_padding_um=2.0), point)
        self.assertLess(abs(math.log(estimate / run["wall_seconds"])), math.log(2))


if __name__ == "__main__":
    unittest.main()
