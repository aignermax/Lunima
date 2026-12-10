"""Pure helpers of the FDTD field capture (fdtd_field_helpers.py); no Meep needed."""
import base64
import importlib.util
import struct
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location("fdtd_field_helpers", ROOT / "scripts" / "fdtd_field_helpers.py")
capture = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(capture)

try:
    import numpy as np
except ImportError:  # CI python has no numpy; the array helpers are then skipped.
    np = None

EAST = {"x": 2.0, "y": 0.0, "width": 0.5, "orientation": 0}
WEST = {"x": 0.0, "y": 0.0, "width": 0.5, "orientation": 180}
NORTH = {"x": 2.0, "y": 2.0, "width": 0.5, "orientation": 90}


class PortGeometryTests(unittest.TestCase):
    def test_normals_follow_the_port_orientation(self):
        self.assertEqual((1.0, 0.0), capture.port_normal(0))
        self.assertEqual((0.0, 1.0), capture.port_normal(90))
        self.assertEqual((-1.0, 0.0), capture.port_normal(-180))
        with self.assertRaises(ValueError):
            capture.port_normal(45)

    def test_plane_moves_into_the_device_and_spans_width_plus_margins(self):
        centre, size = capture.port_plane(WEST, -0.3)
        self.assertEqual((0.3, 0.0), centre)
        self.assertEqual((0.0, 0.5 + 2 * capture.PORT_MARGIN), size)
        centre, size = capture.port_plane(NORTH, capture.OUTPUT_PLANE_SHIFT)
        self.assertAlmostEqual(1.9, centre[1])
        self.assertEqual(0.0, size[1])

    def test_flux_sign_points_out_of_the_device(self):
        self.assertEqual(1.0, capture.outward_sign(EAST))
        self.assertEqual(1.0, capture.outward_sign(NORTH))
        self.assertEqual(-1.0, capture.outward_sign(WEST))

    def test_mode_direction_for_entering_and_leaving_light(self):
        # Light enters through the west port travelling +x: Meep's forward coefficient.
        self.assertEqual(0, capture.mode_direction_index(WEST, incoming=True))
        self.assertEqual(1, capture.mode_direction_index(WEST, incoming=False))
        self.assertEqual(0, capture.mode_direction_index(NORTH, incoming=False))


class SelectionTests(unittest.TestCase):
    def test_dominant_output_is_the_strongest_other_port(self):
        s = {"o2@0,o1@0": [[0.1, 0.0], [0.6, 0.6]], "o3@0,o1@0": [[0.9, 0.0], [0.2, 0.0]],
             "o1@0,o1@0": [[1.0, 0.0], [1.0, 0.0]]}
        self.assertEqual("o2", capture.dominant_output("o1", s, ["o1", "o2", "o3"], 1))
        self.assertEqual("o3", capture.dominant_output("o1", s, ["o1", "o2", "o3"], 0))
        self.assertIsNone(capture.dominant_output("o1", {}, ["o1", "o2"], 0))

    def test_frame_interval_is_slightly_more_than_one_period(self):
        self.assertAlmostEqual(1.125 / 0.645, capture.frame_interval(0.645))

    def test_select_frames_drops_dark_frames_and_thins_evenly(self):
        self.assertEqual([], capture.select_frames([]))
        self.assertEqual([], capture.select_frames([0.0, 0.0]))
        self.assertEqual([1, 2], capture.select_frames([0.001, 1.0, 0.5, 0.01]))
        kept = capture.select_frames([1.0] * 100, max_frames=48)
        self.assertLessEqual(len(kept), 48)
        self.assertEqual(0, kept[0])

    def test_downsample_factor_caps_the_longest_side(self):
        self.assertEqual(1, capture.downsample_factor(160, 20))
        self.assertEqual(2, capture.downsample_factor(161, 20))
        self.assertEqual(4, capture.downsample_factor(100, 610))

    def test_grid_extent_covers_whole_pixels_after_averaging(self):
        low, high = capture.grid_extent(-1.0, 5, 2, 20)
        self.assertAlmostEqual(-1.025, low)
        self.assertAlmostEqual(-1.025 + 3 * 2 / 20, high)


@unittest.skipIf(np is None, "numpy not installed")
class ArrayHelperTests(unittest.TestCase):
    def test_encode_f16_is_little_endian_half_precision(self):
        raw = base64.b64decode(capture.encode_f16(np.array([[1.0, -0.5]])))
        self.assertEqual(struct.pack("<ee", 1.0, -0.5), raw)

    def test_block_mean_averages_partial_edge_blocks(self):
        a = np.arange(9, dtype=float).reshape(3, 3)
        reduced = capture.block_mean(a, 2)
        self.assertEqual((2, 2), reduced.shape)
        self.assertAlmostEqual((0 + 1 + 3 + 4) / 4, reduced[0, 0])
        self.assertAlmostEqual(8.0, reduced[1, 1])

    def test_meep_xy_arrays_become_rows_from_bottom(self):
        xy = np.array([[1, 2], [3, 4], [5, 6]])  # 3 x-samples, 2 y-samples
        rows = capture.to_rows_from_bottom(xy)
        self.assertEqual((2, 3), rows.shape)
        self.assertEqual([1, 3, 5], list(rows[0]))

    def test_common_shape_crops_to_the_smallest(self):
        self.assertEqual((2, 3), capture.common_shape([np.zeros((2, 4)), np.zeros((3, 3))]))


if __name__ == "__main__":
    unittest.main()
