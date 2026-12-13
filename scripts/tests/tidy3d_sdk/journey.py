"""Required real-SDK contract. Run explicitly with requirements.txt; never skips."""
import io
import json
from pathlib import Path
import socket
import sys
import unittest
from unittest.mock import patch

import numpy as np
import tidy3d as td
from tidy3d import web

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from test_tidy3d_field_capture import FIXTURE, modeler_fixture
import tidy3d_sparams as bridge
import tidy3d_field_capture as capture


def request(vertical=False):
    spec = json.loads(Path(__file__).with_name("request.json").read_text())
    if vertical:
        for polygon in spec["polygons"]:
            polygon["points"] = [[y, x] for x, y in polygon["points"]]
        for port in spec["ports"]:
            port["x"], port["y"] = port["y"], port["x"]
            port["orientation"] = (90 - port["orientation"]) % 360
    return spec


def batch_results(simulations):
    """Existing synthetic static field plus normalized synthetic mode amplitudes."""
    _, _, fixture, _ = modeler_fixture()
    results = {}
    for key, sim in simulations.items():
        data = []
        for monitor in sim.monitors:
            if isinstance(monitor, td.ModeMonitor):
                incoming = "+" if monitor.name == "in" else "-"
                amps = np.full((2, len(monitor.freqs), 1), 1j)
                amps[["+", "-"].index(incoming)] = 2j
                data.append(td.ModeData(monitor=monitor,
                    amps=td.ModeAmpsDataArray(amps, coords=dict(direction=["+", "-"],
                        f=list(monitor.freqs), mode_index=[0])),
                    n_complex=td.ModeIndexDataArray(np.ones((len(monitor.freqs), 1), complex),
                        coords=dict(f=list(monitor.freqs), mode_index=[0]))))
            elif monitor.name == capture.MONITOR_NAME:
                field = fixture[capture.MONITOR_NAME]
                data.append(td.FieldData(monitor=monitor, **{
                    name: td.ScalarFieldDataArray(getattr(field, name).assign_coords(z=[sim.center[2]])
                                                 .transpose("x", "y", "z", "f"))
                    for name in ("Ex", "Ey", "Ez")}))
        results[key] = td.SimulationData(simulation=sim, data=tuple(data))
    return results


class RealSdkJourneyTests(unittest.TestCase):
    def setUp(self):
        self.network = patch.object(socket.socket, "connect", side_effect=AssertionError("Network forbidden"))
        self.connect = self.network.start()
        self.addCleanup(self.network.stop)
        self.addCleanup(self.connect.assert_not_called)
        td.config.logging.level = "ERROR"

    def test_setup_estimate_solve_use_real_shifted_ports_and_identical_monitors(self):
        for vertical in (False, True):
            with self.subTest(vertical=vertical):
                self.journey(request(vertical), vertical)

    def journey(self, spec, vertical):
        uploaded, batches = [], []

        class Batch:
            def __init__(self, simulations, verbose):
                batches.append(simulations)
                self.jobs = {}

            def run(self, path_dir):
                return batch_results(batches[-1])

        def dispatch(mode):
            with patch.object(sys, "stdin", io.StringIO(json.dumps(spec | dict(mode=mode)))), \
                    patch.object(bridge, "_emit") as emit:
                bridge.main()
                return emit.call_args.args[0]

        with patch.object(web, "upload", side_effect=lambda sim, **kw: uploaded.append(sim) or str(len(uploaded))), \
                patch.object(web, "estimate_cost", return_value=2.5), \
                patch.object(web, "delete") as delete, patch.object(web, "Batch", Batch):
            setup = dispatch("setup")
            self.assertTrue(setup["success"])
            self.assertEqual([], uploaded)
            self.assertEqual([], batches)
            estimate = dispatch("estimate")
            result = dispatch("solve")
        self.assertEqual(5, estimate["estimated_credits"])
        self.assertEqual(2, estimate["simulation_count"])
        self.assertEqual(2, delete.call_count)
        self.assertEqual(1, len(batches))
        self.assertEqual(uploaded, list(batches[0].values()))
        self.assertIsNone(result["setup_error"])
        self.assertEqual(setup["setup"], result["setup"])

        modeler, _ = bridge._build_modeler(td, json.loads(json.dumps(spec)))
        self.assertEqual(set(modeler.sim_dict), set(batches[0]))
        axis = 1 if vertical else 0
        for port, expected in zip(modeler.ports, spec["ports"]):
            self.assertAlmostEqual(expected["width"] * 3, port.size[1-axis])
            self.assertEqual("+" if port.name == "in" else "-", port.direction)
            shifted = modeler.shift_port(port)
            self.assertEqual(port.size, shifted.size)
            self.assertEqual(port.direction, shifted.direction)
            self.assertEqual(.11, shifted.center[2])
            if port.name == "in":
                self.assertLess(shifted.center[axis], port.center[axis])
            else:
                self.assertGreater(shifted.center[axis], port.center[axis])
            key = modeler.get_task_name(port=port, mode_index=0)
            sim = batches[0][key]
            self.assertEqual(shifted.center, sim.sources[0].center)
            self.assertEqual(port.size, sim.sources[0].size)
            self.assertEqual(port.direction, sim.sources[0].direction)
            added = [m for m in sim.monitors if m.name.startswith("lunima_core_")]
            self.assertEqual(2 if port.name == "in" else 0, len(added))
            if added:
                self.assertEqual({capture.MONITOR_NAME, capture.TIME_MONITOR_NAME}, {m.name for m in added})
            self.assertEqual(list(modeler.sim_dict[key].monitors), [m for m in sim.monitors if m not in added])
            recorded_bytes = sum(sim.monitors_data_size[m.name] for m in added)
            self.assertLessEqual(recorded_bytes, capture.MAX_FIELD_BYTES)
            for monitor in added:
                self.assertEqual(.11, monitor.center[2])
                self.assertEqual(0, monitor.size[2])
                np.testing.assert_allclose(sim.discretize_monitor(monitor).boundaries.z, .11)
                if isinstance(monitor, td.FieldTimeMonitor):
                    self.assertEqual(("Hz",), monitor.fields)
                    self.assertLessEqual(monitor.num_steps(sim.tmesh), 48)
                    print(f"axis={axis}, added bytes={recorded_bytes}, time samples={monitor.num_steps(sim.tmesh)}")
        for structure in modeler.simulation.structures:
            self.assertEqual((0, .22), structure.geometry.slab_bounds)
        for stub, port in zip(modeler.simulation.structures[1:], spec["ports"]):
            vertices = np.asarray(stub.geometry.vertices)
            self.assertAlmostEqual(port["width"], np.ptp(vertices[:, 1-axis]))
        # This exact result is consumed by the parser/store/viewer fixture tests.
        result.pop("setup")
        result.pop("setup_error")
        expected = json.loads(FIXTURE.read_text())
        expected["field"]["slice_z"] = .11
        self.assertEqual(expected, result)
        self.assertEqual([], result["field"]["frames_f16"])

    def test_sdk_floor_blocks_every_entry_before_construction_or_web(self):
        for version in ("2.9.9", "2.10", "2.10.0", "2.10.1rc1", "unknown"):
            for mode in ("check", "setup", "estimate", "solve"):
                with self.subTest(version=version, mode=mode), \
                        patch.object(td, "__version__", version), \
                        patch.object(bridge, "_build_modeler") as build, \
                        patch.object(sys, "stdin", io.StringIO(json.dumps(dict(mode=mode)))), \
                        patch.object(bridge, "_emit") as emit:
                    with self.assertRaises(SystemExit):
                        bridge.main()
                    build.assert_not_called()
                    self.assertEqual("tidy3d", emit.call_args.args[0]["missing_backend"])
                    self.assertIn("2.10.1 required", emit.call_args.args[0]["error"])
        for version in ("2.10.1", "2.10.2", "2.11.0", "3.0.0"):
            self.assertFalse(bridge._tidy3d_version_too_old(version))


if __name__ == "__main__":
    unittest.main()
