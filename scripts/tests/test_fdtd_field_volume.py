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
    COMPONENT_NAMES, MAX_VOLUME_SIDE, block_mean_3d, pack_volume, volume_factors,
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
        # Meep grids can be one voxel longer for some components.
        fields["Hz"] = np.zeros((nx + 1, ny, nz), dtype=complex)
        v = pack_volume(fields, ((0, 4), (0, 3), (-1, 1)), (-0.11, 0.11), 1.55)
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
        v = pack_volume(fields, ((0, 1), (0, 1), (0, 1)), (0, 0.2), 1.55)
        self.assertTrue(np.all(decode(v["data_f16"][0], (2, 2, 2)) == 0))


if __name__ == "__main__":
    unittest.main()
