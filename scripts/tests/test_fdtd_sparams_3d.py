"""Pure helpers of the FDTD bridge (fdtd_sparams.py): 3D settings and core geometry; no Meep or gdsfactory needed."""
import importlib.util
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location("fdtd_sparams", ROOT / "scripts" / "fdtd_sparams.py")
bridge = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(bridge)

STACK = {"core_height": 0.22, "core_index": 3.476, "cladding_index": 1.444,
         "vertical_padding": 1.0, "pml": 1.0}


class Stack3DSettingsTests(unittest.TestCase):
    def setUp(self):
        self._original = bridge.core_layer_stack
        bridge.core_layer_stack = lambda height: ("core-stack", height)

    def tearDown(self):
        bridge.core_layer_stack = self._original

    def test_2d_runs_get_no_extra_settings_so_2d_stays_unchanged(self):
        self.assertEqual({}, bridge.stack_3d_settings({"is_3d": False, "stack_3d": STACK}))
        self.assertEqual({}, bridge.stack_3d_settings({}))

    def test_3d_runs_use_the_benchmark_recipe(self):
        settings = bridge.stack_3d_settings({"is_3d": True, "stack_3d": STACK})
        self.assertEqual({"si": 3.476, "sio2": 1.444}, settings["material_name_to_meep"])
        self.assertEqual(1.0, settings["tpml"])
        self.assertEqual("sio2", settings["clad_material"])
        self.assertEqual(("core-stack", 0.22), settings["layer_stack"])

    def test_margins_give_one_micron_of_cladding_on_each_side_of_the_centred_core(self):
        settings = bridge.stack_3d_settings({"is_3d": True, "stack_3d": STACK})
        self.assertAlmostEqual(1.11, settings["zmargin_top"])
        self.assertAlmostEqual(1.11, settings["zmargin_bot"])
        cell = 2 * settings["tpml"] + settings["zmargin_top"] + settings["zmargin_bot"]
        self.assertAlmostEqual(0.22 + 2 * (1.0 + 1.0), cell)


if __name__ == "__main__":
    unittest.main()


class GuidePolygonsTests(unittest.TestCase):
    SQUARE = [[0, 0], [1, 0], [1, 1], [0, 1]]

    def test_core_layer_polygons_become_vertex_lists(self):
        polygons = [{"layer": 1, "points": self.SQUARE}]
        self.assertEqual([[(0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0)]],
                         bridge.guide_polygons(polygons, (1, 0)))

    def test_geometry_on_another_layer_fails_instead_of_simulating_empty_cladding(self):
        polygons = [{"layer": 1, "points": self.SQUARE}, {"layer": 1111, "points": self.SQUARE}]
        with self.assertRaisesRegex(ValueError, "1111"):
            bridge.guide_polygons(polygons, (1, 0))
