"""MPI logging policy without installing Meep or starting a solver."""
import importlib.util
import os
import sys
import types
from pathlib import Path
import unittest
from unittest.mock import patch
import warnings

SPEC = importlib.util.spec_from_file_location(
    "fdtd_sparams", Path(__file__).resolve().parents[1] / "fdtd_sparams.py")
bridge = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(bridge)


class FdtdLoggingTests(unittest.TestCase):
    def test_run_applies_warning_policy_before_calling_backend(self):
        def solve(**kwargs):
            warnings.warn_explicit("invalid value encountered in divide", RuntimeWarning,
                                   "backend.py", 1, module="gplugins.gmeep")
            warnings.warn_explicit("solver diagnostic", UserWarning,
                                   "backend.py", 2, module="gplugins.gmeep")
            return {"result": "unchanged"}

        modules = {"gplugins.gmeep": types.SimpleNamespace(write_sparameters_meep=solve),
                   "fdtd_z_mirror": types.SimpleNamespace(wanted=lambda spec: False)}
        with warnings.catch_warnings(record=True) as seen, patch.dict(sys.modules, modules), \
                patch.object(bridge, "_is_master", return_value=True), \
                patch.object(bridge, "build_component", return_value="component"):
            warnings.simplefilter("always")
            self.assertEqual(("component", {"result": "unchanged"}, None), bridge.run({}))
            self.assertEqual(["solver diagnostic"], [str(item.message) for item in seen])

    def test_progress_disabled_before_backend_import(self):
        self.assertEqual("1", os.environ.get("TQDM_DISABLE"))

    def test_master_only_suppresses_known_backend_warnings(self):
        with warnings.catch_warnings(record=True) as seen, patch.object(bridge, "_is_master", return_value=True):
            warnings.simplefilter("always")
            bridge.configure_warnings()
            for message, category, module in [
                ("Casting complex values to real discards the imaginary part", RuntimeWarning, "meep"),
                ("invalid value encountered in divide", RuntimeWarning, "gplugins.gmeep.write_sparameters_meep"),
                ("invalid value encountered in divide", RuntimeWarning, "other"),
                ("new diagnostic", UserWarning, "meep"),
            ]:
                warnings.warn_explicit(message, category, "backend.py", 1, module=module)
            self.assertEqual(["invalid value encountered in divide", "new diagnostic"],
                             [str(item.message) for item in seen])

    def test_workers_do_not_duplicate_warnings_or_result(self):
        with warnings.catch_warnings(record=True) as seen, patch.object(bridge, "_is_master", return_value=False):
            warnings.simplefilter("always")
            bridge.configure_warnings()
            warnings.warn("worker diagnostic")
            with patch("builtins.print") as output:
                bridge._emit({"success": False, "error": "No guided light"})
                output.assert_not_called()
            self.assertEqual([], seen)


if __name__ == "__main__":
    unittest.main()
