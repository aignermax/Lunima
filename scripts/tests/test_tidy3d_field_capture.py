"""Synthetic modeler/web boundary only: never imports a cloud client or spends credits."""
import base64
import importlib.util
import json
from pathlib import Path
import sys
from types import SimpleNamespace as NS, ModuleType
import unittest
from unittest.mock import patch

import numpy as np
import xarray as xr

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import fdtd_setup
import tidy3d_field_capture as capture
import tidy3d_sparams as bridge

FIXTURE = Path(__file__).resolve().parents[2] / "UnitTests/Solvers/Fdtd/FieldView/tidy3d-field.json"
SETUP = {"cell": "stub"}


class Simulation(NS):
    def updated_copy(self, **kwargs):
        return Simulation(**(vars(self) | kwargs))


def modeler_fixture():
    wavelengths = np.array([1.5, 1.6])
    frequencies = capture.C_UM_PER_S / wavelengths
    sim = Simulation(center=(2, 1, .2), size=(4, 2, 2.4), monitors=(), run_time=20e-12, tmesh=np.linspace(0, 20e-12, 10001),
                     grid=NS(boundaries=NS(x=np.arange(1000), y=np.arange(500))))
    ports = [NS(name="in", direction="+"), NS(name="out", direction="-")]
    modeler = NS(ports=ports, freqs=frequencies, simulation=sim,
                 get_task_name=lambda port, mode_index: port.name,
                 sim_dict={"in": sim, "out": sim})
    values = np.array([[[1, 2, 3], [2, 3, 4], [3, 4, 5]],
                       [[5, 4, 3], [4, 3, 2], [3, 2, 1]]], dtype=complex)
    data = xr.DataArray(values[:, None], dims=("f", "z", "y", "x"),
                        coords=dict(f=frequencies[::-1], z=[.2], y=[-1, 0, 3], x=[0, 2, 4]))
    def mode(forward, backward):
        return NS(amps=xr.DataArray(np.array([[forward]*2, [backward]*2])[:, :, None],
                                   dims=("direction", "f", "mode_index"),
                                   coords=dict(direction=["+", "-"], f=frequencies, mode_index=[0])))
    sim_data = {capture.MONITOR_NAME: NS(Ex=data.transpose("x", "y", "z", "f"), Ey=data*0, Ez=data*0),
                "in": mode(2j, .7), "out": mode(1j, .4)}
    matrix = xr.DataArray(np.full((2, 1, 2, 1, 2), .5+0j),
                         dims=("port_in", "mode_index_in", "port_out", "mode_index_out", "f"),
                         coords=dict(port_in=["in", "out"], mode_index_in=[0],
                                     port_out=["in", "out"], mode_index_out=[0], f=frequencies))
    return modeler, wavelengths, sim_data, matrix


def converted_result(fail=False):
    modeler, wavelengths, data, matrix = modeler_fixture()
    if fail:
        data.pop(capture.MONITOR_NAME)
    def run(_, simulations, captured):
        captured["data"] = data
        return matrix
    with patch.object(bridge, "_import_tidy3d", return_value=NS(FieldMonitor=lambda **kw: NS(**kw), FieldTimeMonitor=lambda **kw: NS(**kw))), \
            patch.object(bridge, "_build_modeler", return_value=(modeler, wavelengths)), \
            patch.object(bridge, "_run_modeler", side_effect=run), patch.object(bridge, "_emit") as emit, \
            patch.object(fdtd_setup, "tidy3d_setup", return_value=SETUP):
        bridge.solve({"capture_field": True})
        return emit.call_args.args[0]


class Tidy3dFieldCaptureTests(unittest.TestCase):
    def test_actual_conversion_matches_shared_fixture(self):
        result = converted_result()
        # The setup geometry has its own tests; here it only has to travel next to the field.
        self.assertEqual(SETUP, result.pop("setup"))
        self.assertIsNone(result.pop("setup_error"))
        self.assertEqual(json.loads(FIXTURE.read_text()), result)
        field = result["field"]
        self.assertEqual([1.5, 1.6], field["wavelengths"])
        self.assertEqual((3, 3, 0, 4, -1, 3, .2), tuple(field[k] for k in
                         ("width", "height", "x_min", "x_max", "y_min", "y_max", "slice_z")))
        maps = [np.frombuffer(base64.b64decode(m), dtype="<f2") for m in field["intensity_f16"]]
        self.assertEqual(1, maps[0][0])
        self.assertEqual(1, maps[1][-1])
        # Bilinear samples on the nonuniform y axis distinguish x/y transposition.
        self.assertAlmostEqual(34 / 49.3333333333, float(maps[0][1]), places=3)
        self.assertAlmostEqual(34.6666666667 / 49.3333333333, float(maps[0][3]), places=3)
        self.assertEqual(4, field["port_power"]["input_mode_power"])
        self.assertEqual(1, field["port_power"]["output_mode_power"])
        self.assertIsNone(field["port_power"]["input_flux"])
        self.assertEqual([], field["frames_f16"])

    def test_extraction_failure_preserves_sparameters(self):
        good, bad = converted_result(), converted_result(True)
        self.assertEqual(good["s"], bad["s"])
        self.assertTrue(bad["success"])
        self.assertNotIn("field", bad)
        self.assertIn("field_error", bad)

    def test_invalid_coordinates_and_nonfinite_data_are_rejected(self):
        for invalid in ("nan", "axis", "z", "component_z", "dimension", "power"):
            with self.subTest(invalid=invalid):
                modeler, waves, data, _ = modeler_fixture()
                field = data[capture.MONITOR_NAME]
                if invalid == "nan":
                    field.Ex.values.flat[0] = np.nan
                elif invalid == "axis":
                    field.Ex = field.Ex.assign_coords(x=[0, 0, 4])
                elif invalid == "z":
                    field.Ex = field.Ex.assign_coords(z=[0])
                elif invalid == "component_z":
                    field.Ey = field.Ey.assign_coords(z=[0])
                elif invalid == "dimension":
                    field.Ey = field.Ey.isel(x=[0, 1])
                else:
                    data["in"].amps.values[:] = 0
                with self.assertRaises(ValueError):
                    capture.field_payload(data, modeler, waves, {"out@0,in@0": [[.5, 0]]*2})

    def test_budget_overflow_rejected_before_upload(self):
        modeler, _, _, _ = modeler_fixture()
        modeler.freqs = [1] * 10000
        with self.assertRaisesRegex(ValueError, "budget"):
            capture.monitor_simulations(NS(), modeler)

    def test_large_maps_are_resampled_within_output_budget(self):
        modeler, waves, data, _ = modeler_fixture()
        values = xr.DataArray(np.ones((2, 1, 200, 300)), dims=("f", "z", "y", "x"),
                             coords=dict(f=modeler.freqs, z=[.2], y=np.linspace(-1, 3, 200),
                                         x=np.linspace(0, 4, 300)))
        data[capture.MONITOR_NAME] = NS(Ex=values, Ey=values*0, Ez=values*0)
        with patch.object(capture, "MAX_FIELD_BYTES", 160*160*2):
            field = capture.field_payload(data, modeler, waves, {"out@0,in@0": [[.5, 0]]*2})
        self.assertEqual((80, 80), (field["width"], field["height"]))
        self.assertEqual((0, 4, -1, 3), tuple(field[k] for k in ("x_min", "x_max", "y_min", "y_max")))
        self.assertTrue(all(v == 1 for v in np.frombuffer(base64.b64decode(field["intensity_f16"][0]), dtype="<f2")))

    def test_estimate_solve_monitor_parity_one_batch_no_extra_solve(self):
        modeler, waves, data, matrix = modeler_fixture()
        uploaded, batches = [], []
        class Batch:
            def __init__(self, simulations, verbose):
                batches.append(simulations)
                self.jobs = {}
            def run(self, path_dir):
                return {"in": data}
        td = ModuleType("tidy3d")
        td.FieldMonitor = td.FieldTimeMonitor = lambda **kw: NS(**kw)
        td.web = NS(Batch=Batch, upload=lambda sim, **kw: uploaded.append(sim) or str(len(uploaded)),
                    estimate_cost=lambda task, **kw: 3 if task == "1" else 2, delete=lambda task: None)
        run = ModuleType("tidy3d.plugins.smatrix.run")
        run.compose_modeler_data_from_batch_data = lambda **kw: NS(smatrix=lambda: matrix)
        with patch.dict(sys.modules, {"tidy3d": td, "tidy3d.plugins.smatrix.run": run}), \
                patch.object(bridge, "_import_tidy3d", return_value=td), \
                patch.object(bridge, "_build_modeler", return_value=(modeler, waves)), \
                patch.object(bridge, "_emit") as emit:
            bridge.estimate({})
            self.assertEqual(5, emit.call_args.args[0]["estimated_credits"])
            bridge.solve({})
        self.assertEqual(1, len(batches))
        self.assertEqual(2, len(batches[0]))
        self.assertEqual(2, len(uploaded))
        first = batches[0]["in"].monitors[0]
        self.assertEqual(vars(uploaded[0].monitors[0]), vars(first))
        self.assertEqual((11, 6, 1), first.interval_space)
        self.assertEqual(2, len(batches[0]["in"].monitors))
        time = batches[0]["in"].monitors[1]
        self.assertEqual(vars(uploaded[0].monitors[1]), vars(time))
        self.assertEqual(("Hz",), time.fields)
        self.assertLessEqual(len(modeler.simulation.tmesh[::time.interval]), capture.MAX_FRAMES)
        self.assertEqual((2, 1, .2), first.center)
        self.assertEqual((), batches[0]["out"].monitors)
        self.assertEqual((), uploaded[1].monitors)

    def test_batch_setup_failure_does_not_submit_an_unestimated_fallback(self):
        modeler, _, _, _ = modeler_fixture()
        modeler.run = unittest.mock.Mock()
        td = ModuleType("tidy3d")
        td.web = NS(Batch=unittest.mock.Mock(side_effect=RuntimeError("fixture API failure")))
        run = ModuleType("tidy3d.plugins.smatrix.run")
        run.compose_modeler_data_from_batch_data = unittest.mock.Mock()
        with patch.dict(sys.modules, {"tidy3d": td, "tidy3d.plugins.smatrix.run": run}):
            with self.assertRaisesRegex(RuntimeError, "fixture API failure"):
                bridge._run_modeler(modeler, modeler.sim_dict, {})
        modeler.run.assert_not_called()

    @unittest.skipUnless(importlib.util.find_spec("tidy3d"), "optional offline SDK check requires tidy3d")
    def test_real_sdk_accepts_core_plane_and_bounded_monitor_without_web_calls(self):
        import tidy3d as td
        spec = dict(polygons=[dict(points=[[0, -.25], [4, -.25], [4, .25], [0, .25]])],
                    ports=[dict(name="in", x=0, y=0, width=.5, orientation=180),
                           dict(name="out", x=4, y=0, width=.5, orientation=0)], wavelength_points=2)
        with patch("tidy3d.web.upload", side_effect=AssertionError("No live upload")), \
                patch("tidy3d.web.Batch", side_effect=AssertionError("No live batch")):
            modeler, _ = bridge._build_modeler(td, spec)
            sims = capture.monitor_simulations(td, modeler)
            key = modeler.get_task_name(port=modeler.ports[0], mode_index=0)
            monitor = next(m for m in sims[key].monitors if m.name == capture.MONITOR_NAME)
            self.assertEqual(0, monitor.size[2])
            self.assertEqual(modeler.simulation.center[2], monitor.center[2])
            grid = sims[key].discretize_monitor(monitor)
            np.testing.assert_allclose(grid.boundaries.z, monitor.center[2])
            self.assertEqual(1, sum(any(m.name == capture.MONITOR_NAME for m in sim.monitors)
                                    for sim in sims.values()))


if __name__ == "__main__":
    if "--write-fixture" in sys.argv:
        FIXTURE.write_text(json.dumps(converted_result(), indent=2) + "\n")
    else:
        unittest.main()
