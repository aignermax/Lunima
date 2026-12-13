"""Preview readers preserve the source grid for pin geometry validation."""
import sys
import unittest
from types import SimpleNamespace as NS
from unittest.mock import patch

from test_fdtd_port_widths import load


class PreviewQuantizationTests(unittest.TestCase):
    def test_gdstk_preserves_nondefault_precision(self):
        polygon = NS(layer=1, points=[[0, 0], [1, 0], [1, 1]])
        library = NS(unit=1e-6, precision=1e-8, cells=[NS(polygons=[polygon])])
        with patch.dict(sys.modules, {"gdstk": NS(read_gds=lambda path: library)}):
            polygons = load("render_component_preview")._extract_polygons_gdstk("test.gds")
        self.assertAlmostEqual(0.01, polygons[0]["coordinate_resolution_um"])

    def test_gdspy_imports_file_units_and_precision(self):
        polygon = NS(layers=[1], polygons=[[[0, 0], [1, 0], [1, 1]]])
        library = NS(unit=1e-6, precision=1e-10, cells={"cell": NS(polygons=[polygon])})

        def read(**kwargs):
            self.assertEqual("import", kwargs["units"])
            return library

        with patch.dict(sys.modules, {"gdspy": NS(GdsLibrary=read)}):
            polygons = load("render_component_preview")._extract_polygons_gdspy("test.gds")
        self.assertAlmostEqual(0.0001, polygons[0]["coordinate_resolution_um"])

    def test_gdsfactory_preserves_layout_grid(self):
        cell = NS(dbbox=lambda: NS(left=0, right=1, bottom=0, top=1),
                  get_polygons_points=lambda **kw: {(1, 0): [[[0, 0], [1, 0], [1, 1]]]},
                  kcl=NS(dbu=0.01), ports=[])
        with patch.dict(sys.modules, {"gdsfactory": NS()}):
            result = load("render_gdsfactory_preview")._extract(cell)
        self.assertEqual(0.01, result["polygons"][0]["coordinate_resolution_um"])


if __name__ == "__main__":
    unittest.main()
