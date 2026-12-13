"""Per-port widths survive preview and both solver bridges without solver processes.

The Meep component test ends at a mocked gdsfactory add_port boundary. It
proves forwarded width arguments, not actual gplugins extension geometry or a
live Meep solve. Tidy3D geometry helpers also run with test doubles, without a
paid cloud job. These are unit contracts, not solver/physics acceptance.
"""
import importlib.util
from pathlib import Path
import sys
from types import SimpleNamespace as NS
import unittest
from unittest.mock import patch

SCRIPTS = Path(__file__).resolve().parents[1]


def load(name):
    spec = importlib.util.spec_from_file_location(name, SCRIPTS / (name + ".py"))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


class PortWidthTests(unittest.TestCase):
    def setUp(self):
        self.ports = [dict(name="in", x=0, y=0, orientation=180, width=.8),
                      dict(name="out", x=20, y=0, orientation=0, width=1.2)]

    def test_nazca_preview_preserves_declared_and_missing_widths(self):
        cell = NS(pin={"a0": NS(xya=lambda: (0, 0, 180), width=.8),
                       "b0": NS(xya=lambda: (20, 0, 0), width=1.2),
                       "aux": NS(xya=lambda: (10, 5, 90))})
        pins = load("render_component_preview")._extract_pins(cell, 3)
        self.assertEqual([.8, 1.2, None], [p["width"] for p in pins])

    def test_gdsfactory_preview_uses_micron_width_not_database_units(self):
        cell = NS(dbbox=lambda: NS(left=0, right=20, bottom=-1, top=1),
                  get_polygons_points=lambda **kw: {},
                  ports=[NS(name=p["name"], dcenter=(p["x"], p["y"]),
                            orientation=p["orientation"], dwidth=p["width"],
                            width=int(p["width"] * 1000)) for p in self.ports])
        with patch.dict(sys.modules, {"gdsfactory": NS()}):
            pins = load("render_gdsfactory_preview")._extract(cell)["pins"]
        self.assertEqual([.8, 1.2], [p["width"] for p in pins])

    def test_gdsfactory_preview_accepts_ports_without_width(self):
        cell = NS(dbbox=lambda: NS(left=0, right=20, bottom=-1, top=1),
                  get_polygons_points=lambda **kw: {},
                  ports=[NS(name="in", dcenter=(0, 0), orientation=180)])
        with patch.dict(sys.modules, {"gdsfactory": NS()}):
            pins = load("render_gdsfactory_preview")._extract(cell)["pins"]
        self.assertIsNone(pins[0]["width"])

    def test_meep_bridge_passes_individual_widths_to_gplugins_component(self):
        ports = []
        component = NS(add_polygon=lambda *args, **kw: None,
                       add_port=lambda name, **kw: ports.append(dict(name=name, **kw)))
        gpdk = NS(PDK=NS(activate=lambda: None))
        gf = NS(Component=lambda: component, gpdk=gpdk)
        with patch.dict(sys.modules, {"gdsfactory": gf, "gdsfactory.gpdk": gpdk}):
            result = load("fdtd_sparams").build_component({"ports": self.ports,
                "polygons": [{"layer": 1, "points": [[0, 0], [20, 0], [20, 1]]}]})
        self.assertIs(component, result)
        self.assertEqual([.8, 1.2], [p["width"] for p in ports])

    def test_meep_flux_planes_follow_each_port_width(self):
        helpers = load("fdtd_field_helpers")
        for port in self.ports:
            _, size = helpers.port_plane(port, 0)
            self.assertAlmostEqual(port["width"] + 2 * helpers.PORT_MARGIN, size[1])

    def test_tidy3d_stubs_and_mode_planes_follow_each_port(self):
        bridge = load("tidy3d_sparams")
        for angle in (0, 90, 180, 270):
            ports = [dict(p, orientation=angle) for p in self.ports]
            rects = bridge._port_extension_rects(ports, (-2, 22, -2, 2))
            modes = bridge._build_ports(NS(ModeSpec=lambda **kw: kw), NS(Port=lambda **kw: NS(**kw)),
                                        {"ports": ports}, .22)
            transverse = 1 if angle in (0, 180) else 0
            for port, rect, mode in zip(ports, rects, modes):
                span = max(v[transverse] for v in rect) - min(v[transverse] for v in rect)
                self.assertAlmostEqual(port["width"], span)
                self.assertAlmostEqual(port["width"] * bridge.PORT_MODE_SIZE_FACTOR,
                                       mode.size[transverse])


if __name__ == "__main__":
    unittest.main()
