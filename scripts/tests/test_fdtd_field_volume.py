"""Unit tests for the pure helpers of fdtd_field_volume.py (no Meep needed)."""

import base64
import os
import sys
import unittest

try:
    import numpy as np
except ImportError:  # CI python has no numpy; the volume helpers are then skipped.
    np = None

sys.path.insert(0, os.path.join(os.path.dirname(__file__), ".."))

from fdtd_field_volume import (  # noqa: E402
    COMPONENT_NAMES, MAX_VOLUME_SIDE, VolumeCapture, block_mean_3d, common_grid, pack_volume,
    reduce_component, volume_factors,
)


def decode(b64, shape):
    return np.frombuffer(base64.b64decode(b64), dtype="<f2").astype(float).reshape(shape)


@unittest.skipIf(np is None, "numpy not installed")
class VolumeHelperTests(unittest.TestCase):
    def test_factors_keep_every_axis_within_the_limit(self):
        self.assertEqual(volume_factors((330, 48, 10)), (7, 1, 1))
        for n, f in zip((330, 48, 10), volume_factors((330, 48, 10))):
            self.assertLessEqual(-(-n // f), MAX_VOLUME_SIDE)

    def test_block_mean_averages_partial_edge_blocks(self):
        a = np.arange(3 * 1 * 1, dtype=float).reshape(3, 1, 1)
        out = block_mean_3d(a, (2, 1, 1))
        self.assertEqual(out.shape, (2, 1, 1))
        self.assertAlmostEqual(out[0, 0, 0], 0.5)
        self.assertAlmostEqual(out[1, 0, 0], 2.0)

    def test_block_mean_keeps_complex_values(self):
        a = np.full((2, 2, 2), 1 + 2j)
        self.assertAlmostEqual(block_mean_3d(a, (2, 2, 2))[0, 0, 0], 1 + 2j)

    def test_pack_orders_x_fastest_and_normalises(self):
        nx, ny, nz = 4, 3, 2
        x = np.arange(nx)[:, None, None] * np.ones((nx, ny, nz))
        fields = {c: np.zeros((nx, ny, nz), dtype=complex) for c in COMPONENT_NAMES}
        fields["Ey"] = x.astype(complex)
        v = pack_volume(fields, (0, 0, -1), (nx, ny, nz), (1, 1, 1), 1.0, (-0.11, 0.11), 1.55)
        self.assertEqual((v["nx"], v["ny"], v["nz"]), (nx, ny, nz))
        self.assertEqual(v["components"][:2], ["|E|²", "|H|²"])
        ey = decode(v["data_f16"][v["components"].index("Ey")], (nz, ny, nx))
        self.assertAlmostEqual(ey[1, 2, 3], 1.0, places=3)
        self.assertAlmostEqual(ey[0, 0, 1], 1 / 3, places=3)
        e2 = decode(v["data_f16"][0], (nz, ny, nx))
        self.assertAlmostEqual(e2.max(), 1.0, places=3)
        self.assertAlmostEqual(v["core_z_max"], 0.11)

    def test_pack_handles_a_dark_volume(self):
        fields = {c: np.zeros((2, 2, 2), dtype=complex) for c in COMPONENT_NAMES}
        v = pack_volume(fields, (0, 0, 0), (2, 2, 2), (1, 1, 1), 10.0, (0, 0.2), 1.55)
        self.assertTrue(np.all(decode(v["data_f16"][0], (2, 2, 2)) == 0))

    def test_extent_covers_the_partial_edge_block(self):
        # 5 samples at pitch 0.1 from x = 0, averaged in blocks of 2: 3 blocks of 0.2 um
        # starting half a pitch before the first sample, so block centres stay uniform.
        fields = {c: np.zeros((3, 1, 1), dtype=complex) for c in COMPONENT_NAMES}
        v = pack_volume(fields, (0.0, 0.0, 0.0), (5, 1, 1), (2, 1, 1), 10.0, (0, 0.2), 1.55)
        self.assertAlmostEqual(v["x_min"], -0.05)
        self.assertAlmostEqual(v["x_max"], 0.55)

    def test_reduce_trims_to_the_common_grid_and_keeps_complex64(self):
        shape = common_grid((5, 4, 3))
        self.assertEqual(shape, (4, 3, 2))
        out = reduce_component(np.ones((5, 4, 3), dtype=complex), shape, (2, 1, 1))
        self.assertEqual(out.shape, (2, 3, 2))
        self.assertEqual(out.dtype, np.complex64)
        with self.assertRaises(ValueError):
            reduce_component(np.ones((3, 4, 3)), shape, (2, 1, 1))


class FakeMeep:
    """Stands in for meep: records get_dft_array calls per rank."""
    Ex, Ey, Ez, Hx, Hy, Hz = "Ex", "Ey", "Ez", "Hx", "Hy", "Hz"

    def __init__(self, master):
        self.master = master

    def am_master(self):
        return self.master


class FakeSim:
    def __init__(self, shape, fail_on=None):
        self.calls, self.shape, self.fail_on = [], shape, fail_on

    def get_dft_array(self, dft, component, index):
        self.calls.append(component)
        if component == self.fail_on:
            raise RuntimeError("boom")
        return np.ones(self.shape, dtype=complex)


@unittest.skipIf(np is None, "numpy not installed")
class VolumeCaptureCollectTests(unittest.TestCase):
    def collect(self, master, sim):
        capture = VolumeCapture(1 / 1.55, 0.22)
        capture.dft = object()
        sys.modules["meep"] = FakeMeep(master)
        try:
            capture.collect(sim)
        finally:
            del sys.modules["meep"]
        return capture

    def test_every_rank_fetches_each_component_once_and_only_the_master_keeps_them(self):
        master_sim, worker_sim = FakeSim((9, 9, 9)), FakeSim((9, 9, 9))
        master = self.collect(True, master_sim)
        worker = self.collect(False, worker_sim)
        self.assertEqual(master_sim.calls, list(COMPONENT_NAMES))
        self.assertEqual(worker_sim.calls, list(COMPONENT_NAMES))
        self.assertEqual(set(master.small), set(COMPONENT_NAMES))
        self.assertEqual(master.small["Ex"].shape, (8, 8, 8))
        self.assertIsNone(worker.small)

    def test_a_failed_reduction_keeps_every_rank_in_step_and_reports_the_error(self):
        sim = FakeSim((9, 9, 9))
        capture = VolumeCapture(1 / 1.55, 0.22)
        capture.dft = object()
        capture.shape, capture.factors = (20, 20, 20), (1, 1, 1)  # larger than the arrays
        sys.modules["meep"] = FakeMeep(True)
        try:
            capture.collect(sim)
        finally:
            del sys.modules["meep"]
        self.assertEqual(sim.calls, list(COMPONENT_NAMES), "the collective calls must continue")
        self.assertIsNone(capture.payload())
        self.assertIn("collect", capture.error)

    def test_a_failed_fetch_disables_only_the_volume(self):
        capture = self.collect(True, FakeSim((4, 4, 4), fail_on="Ey"))
        self.assertIsNone(capture.payload())
        self.assertIn("boom", capture.error)


if __name__ == "__main__":
    unittest.main()
