"""Loads the app's 3D field export (.npz) with numpy, as a user's analysis script would.

The fixture is written by the C# FdtdFieldNpzWriter; FdtdVolumeExportTests.
Npz_PythonFixture_MatchesTheWriter keeps it identical to what the writer produces.
"""

import json
import os
import unittest

try:
    import numpy as np
except ImportError:  # local Python without numpy; CI installs it for this test.
    np = None

FIXTURE = os.path.join(os.path.dirname(__file__), "fixtures", "fdtd_volume_sample.npz")


@unittest.skipIf(np is None, "numpy not installed")
class VolumeNpzRoundTripTests(unittest.TestCase):
    def setUp(self):
        self.npz = np.load(FIXTURE, allow_pickle=False)

    def tearDown(self):
        self.npz.close()

    def test_arrays_are_z_y_x_as_the_axes_entry_says(self):
        self.assertEqual(list(self.npz["axes"]), ["z", "y", "x"])
        ey = self.npz["Ey"]
        self.assertEqual(ey.shape, (2, 3, 4))
        self.assertEqual(ey.dtype, np.float32)
        # Ey = (i + 10 j + 100 k) / 1000 at x index i, y index j, z index k.
        self.assertAlmostEqual(float(ey[1, 2, 3]), 0.123, places=6)
        self.assertEqual(np.unravel_index(np.argmax(self.npz["E_intensity"]), (2, 3, 4)), (1, 2, 3))

    def test_spacing_and_origin_rebuild_the_coordinate_vectors(self):
        spacing, origin = self.npz["spacing_um"], self.npz["origin_um"]
        np.testing.assert_allclose(spacing, [0.5, 0.2, 0.1])
        for axis, name in enumerate(("z_um", "y_um", "x_um")):
            n = self.npz[name].size
            np.testing.assert_allclose(origin[axis] + spacing[axis] * np.arange(n), self.npz[name], atol=1e-12)
        np.testing.assert_allclose(self.npz["x_um"], [0.05, 0.15, 0.25, 0.35])

    def test_metadata_says_what_the_values_are(self):
        meta = json.loads(str(self.npz["metadata"]))
        self.assertEqual(meta["axes"], ["z", "y", "x"])
        self.assertEqual(meta["shape"], [2, 3, 4])
        self.assertEqual(meta["units"]["coordinates"], "um")
        self.assertIn("real part", meta["values"])
        self.assertIn("float16", meta["quantization"])
        self.assertIn("maximum", meta["normalization"])
        self.assertAlmostEqual(float(self.npz["wavelength_um"]), 1.55)
        np.testing.assert_allclose(self.npz["core_z_um"], [-0.11, 0.11])


if __name__ == "__main__":
    unittest.main()
