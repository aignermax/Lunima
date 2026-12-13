"""Synthetic time samples through the production converter; no cloud execution."""
import base64
import importlib.util
import json
from pathlib import Path
import sys
from types import SimpleNamespace as NS
import unittest
from unittest.mock import patch

import numpy as np
import xarray as xr

from test_tidy3d_field_capture import modeler_fixture, converted_result, FIXTURE
import test_tidy3d_field_capture as static_tests
import tidy3d_field_capture as capture

TIME_FIXTURE = FIXTURE.with_name("tidy3d-time-field.json")


def time_data():
    # Distinct x/y slopes expose transposition and reversal; time is deliberately descending.
    x, y, t = np.array([4., 2., 0.]), np.array([3., 0., -1.]), np.array([7e-12, 2e-12, 0.])
    values = np.array([(1 + x[None, :] + 2*y[:, None]) * scale for scale in [-1, .5, 1]])
    return xr.DataArray(values[:, None], dims=("t", "z", "y", "x"),
                        coords=dict(t=t, z=[.2], y=y, x=x)).transpose("x", "t", "y", "z")


def time_result():
    modeler, waves, data, matrix = modeler_fixture()
    data[capture.TIME_MONITOR_NAME] = NS(Hz=time_data())
    with patch.object(static_tests, "modeler_fixture", return_value=(modeler, waves, data, matrix)):
        result = converted_result()
    result.pop("setup")
    result.pop("setup_error")
    return result


class Tidy3dTimeCaptureTests(unittest.TestCase):
    @unittest.skipUnless(importlib.util.find_spec("tidy3d"), "optional offline SDK check requires tidy3d")
    def test_sdk_time_monitor_bounds_before_download(self):
        import tidy3d as td
        sim = td.Simulation(center=(2, 1, .2), size=(40, 40, 2), run_time=20e-12,
                            grid_spec=td.GridSpec.uniform(dl=.1))
        modeler = NS(ports=[NS(name="in")], freqs=[2e14, 1.9e14], simulation=sim,
                     sim_dict={"in": sim, "out": sim}, get_task_name=lambda **kw: "in")
        with patch("tidy3d.web.upload", side_effect=AssertionError("No live upload")), \
                patch("tidy3d.web.Batch", side_effect=AssertionError("No live batch")):
            simulations = capture.monitor_simulations(td, modeler)
        monitored = simulations["in"]
        time = next(m for m in monitored.monitors if m.name == capture.TIME_MONITOR_NAME)
        self.assertIsInstance(time, td.FieldTimeMonitor)
        self.assertEqual(("Hz",), time.fields)
        self.assertEqual((2, 1, .2), time.center)
        self.assertEqual(0, time.size[2])
        self.assertLessEqual(time.num_steps(monitored.tmesh), capture.MAX_FRAMES)
        self.assertEqual((), simulations["out"].monitors)
        self.assertLessEqual(sum(monitored.monitors_data_size.values()), capture.MAX_FIELD_BYTES)

    def test_converter_fixture_preserves_axes_signed_component_and_physical_times(self):
        result = time_result()
        self.assertEqual(json.loads(TIME_FIXTURE.read_text()), result)
        field = result["field"]
        self.assertEqual([0, 2e-12, 7e-12], field["frame_times"])
        self.assertEqual("s", field["frame_time_unit"])
        self.assertEqual("Hz", field["snapshot_component"])
        frames = [np.frombuffer(base64.b64decode(m), dtype="<f2") for m in field["frames_f16"]]
        # Uniform pixel centres: x=2/3,2,10/3; y=-1/3,1,7/3. Peak=9.
        np.testing.assert_allclose(frames[0], np.array([1, 7/3, 11/3, 11/3, 5, 19/3, 19/3, 23/3, 9])/9, atol=.0003)
        np.testing.assert_array_equal(frames[1], frames[0] / 2)
        np.testing.assert_array_equal(frames[2], -frames[0])

    def test_invalid_or_absent_time_preserves_static_and_mode_power(self):
        for failure in ("absent", "dimension", "nan", "infinity", "z", "duplicate", "negative",
                        "complex", "coverage", "overflow", "budget"):
            with self.subTest(failure=failure):
                modeler, waves, data, _ = modeler_fixture()
                baseline = capture.field_payload(data, modeler, waves, {"out@0,in@0": [[.5, 0]]*2})
                values = time_data()
                if failure == "dimension": values = values.isel(z=0)
                if failure == "nan": values.values.flat[0] = np.nan
                if failure == "infinity": values.values.flat[0] = np.inf
                if failure == "z": values = values.assign_coords(z=[1.])
                if failure == "duplicate": values = values.assign_coords(t=[0., 0., 1e-12])
                if failure == "negative": values = values.assign_coords(t=[-1., 0., 1e-12])
                if failure == "complex": values = values.astype(complex) + 1j
                if failure == "coverage": values = values.assign_coords(x=[2., 1., 0.])
                if failure == "overflow":
                    values = xr.concat([values.isel(t=0)] * 49, dim="t").assign_coords(t=np.arange(49)*1e-12)
                if failure != "absent": data[capture.TIME_MONITOR_NAME] = NS(Hz=values)
                budget = 100 if failure == "budget" else capture.MAX_FIELD_BYTES
                with patch.object(capture, "MAX_FIELD_BYTES", budget):
                    result = capture.field_payload(data, modeler, waves, {"out@0,in@0": [[.5, 0]]*2})
                self.assertEqual([], result["frames_f16"])
                self.assertEqual([], result["frame_times"])
                self.assertEqual(baseline["intensity_f16"], result["intensity_f16"])
                self.assertEqual(baseline["port_power"], result["port_power"])


if __name__ == "__main__":
    if "--write-fixture" in sys.argv:
        TIME_FIXTURE.write_text(json.dumps(time_result(), indent=2) + "\n")
    else:
        unittest.main()
