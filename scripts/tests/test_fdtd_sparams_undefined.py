"""A port without a waveguide yields 0/0 S-parameters: the bridge must say so in valid JSON."""
import importlib.util
import io
import json
import unittest
from contextlib import redirect_stdout
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location("fdtd_sparams", ROOT / "scripts" / "fdtd_sparams.py")
bridge = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(bridge)

NAN = float("nan")


class UndefinedSParameterTests(unittest.TestCase):
    def test_ports_whose_launch_failed_are_named_once_and_sorted(self):
        s_out = {
            "a0@0,a0@0": [[0.01, 0.0]], "b0@0,a0@0": [[0.0, 0.0]],
            "a0@0,b0@0": [[NAN, NAN]], "b0@0,b0@0": [[NAN, 0.0]],
            "a0@0,c0@0": [[float("inf"), 0.0]],
        }
        self.assertEqual(["b0", "c0"], bridge.undefined_input_ports(s_out))

    def test_finite_results_report_no_undefined_ports(self):
        self.assertEqual([], bridge.undefined_input_ports({"o2@0,o1@0": [[0.9, -0.1], [0.8, 0.2]]}))

    def test_emitted_line_stays_valid_json_even_with_nan(self):
        buffer = io.StringIO()
        with redirect_stdout(buffer):
            bridge._emit({"success": True, "s": {"o2@0,o1@0": [[NAN, 0.0]]}})
        result = json.loads(buffer.getvalue())
        self.assertFalse(result["success"])
        self.assertEqual(bridge.NON_FINITE_OUTPUT_ERROR, result["error"])

    def test_finite_results_are_emitted_unchanged(self):
        buffer = io.StringIO()
        with redirect_stdout(buffer):
            bridge._emit({"success": True, "s": {"o2@0,o1@0": [[0.5, 0.25]]}})
        self.assertEqual({"success": True, "s": {"o2@0,o1@0": [[0.5, 0.25]]}}, json.loads(buffer.getvalue()))


try:
    import numpy  # noqa: F401
    HAS_NUMPY = True
except ImportError:
    HAS_NUMPY = False


class _Port:
    def __init__(self, name):
        self.name = name


class _Component:
    ports = [_Port("a0"), _Port("b0")]


@unittest.skipUnless(HAS_NUMPY, "serialise needs numpy")
class SerialiseTests(unittest.TestCase):
    def test_a_floating_port_fails_with_a_message_that_names_it(self):
        sp = {"wavelengths": [1.55], "a0@0,a0@0": [0.01 + 0j], "b0@0,a0@0": [0j],
              "a0@0,b0@0": [complex(NAN, NAN)], "b0@0,b0@0": [complex(NAN, NAN)]}
        result = bridge.serialise(_Component(), sp, {"_setup": {"cell_min": [0, 0, 0]}})
        self.assertFalse(result["success"])
        self.assertIn("port(s) b0", result["error"])
        self.assertIn("Check setup", result["error"])
        json.dumps(result, allow_nan=False)


if __name__ == "__main__":
    unittest.main()
