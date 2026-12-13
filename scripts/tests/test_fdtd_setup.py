"""Solver-free checks of setup extraction and dry-run entry points."""
import io
import json
from pathlib import Path
import sys
from types import SimpleNamespace as Obj
import unittest
from unittest.mock import Mock, patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import fdtd_setup
import fdtd_sparams
import tidy3d_sparams


class SetupTests(unittest.TestCase):
    def test_tidy_dry_run_uses_built_shifted_sources_without_cloud(self):
        source = Obj(center=(-0.087, 0, .11), size=(0, 1.5, 2.22), name="in", direction="+")
        monitor = Obj(center=(0, 0, .11), size=(0, 1.5, 2.22), name="in")
        sim = Obj(simulation_bounds=((-3, -3, -2), (8, 3, 2)),
                  pml_thicknesses=((.8, .9), (.7, .6), (.5, .4)), sources=[source], monitors=[monitor])
        modeler = Obj(sim_dict={"in": sim}, run=Mock(side_effect=AssertionError("run")))
        web = Mock()
        with patch.object(tidy3d_sparams, "_import_tidy3d"), \
             patch.object(tidy3d_sparams, "_build_modeler", return_value=(modeler, [1.5, 1.6])), \
             patch.object(tidy3d_sparams, "_run_modeler", side_effect=AssertionError("submit")) as run, \
             patch.object(tidy3d_sparams, "estimate", side_effect=AssertionError("upload")) as estimate, \
             patch.dict(sys.modules, {"tidy3d.web": web}), \
             patch("sys.stdin", io.StringIO('{"mode":"setup"}')), \
             patch("sys.stdout", new_callable=io.StringIO) as output:
            tidy3d_sparams.main()
        result = json.loads(output.getvalue())["setup"]
        self.assertEqual(-.087, result["sources"][0]["center"][0])
        self.assertEqual([1.0, 0.0, 0.0], result["sources"][0]["direction"])
        self.assertEqual([.8, .9], result["pml"][0])
        self.assertEqual([0.0, 0.0, .11], result["monitors"][0]["center"])
        run.assert_not_called()
        estimate.assert_not_called()
        modeler.run.assert_not_called()
        self.assertEqual([], web.mock_calls)

    def meep_backend(self):
        class Simulation:
            def add_mode_monitor(self, *args):
                return Obj()
        mp = Obj(Simulation=Simulation, ALL=-1, X=0, Y=1, Z=2, Low=-1, High=1)
        sim = Simulation()
        sim.geometry_center = (12, -5, 0)
        sim.cell_size = (20, 10, 0)
        sim.boundary_layers = [Obj(thickness=1.5, direction=mp.ALL, side=mp.ALL)]
        sim.sources = [Obj(center=(10.1, -5, 0), size=(0, 4.5, 0), eig_kpoint=(1, 0, 0))]
        def build():
            # These are the regions supplied by gplugins, not reconstructed by the extractor.
            region = Obj(center=(10.3, -5, 0), size=(0, 4.5, 0))
            monitor = sim.add_mode_monitor([1 / 1.55], region)
            return dict(sim=sim, monitors={"in": monitor}, port_source_name="in")
        return mp, Obj(get_simulation=build)

    def test_meep_reads_non_origin_cell_and_real_regions_and_restores_hooks(self):
        mp, backend = self.meep_backend()
        original = backend.get_simulation
        original_monitor = mp.Simulation.add_mode_monitor
        spec = {}
        with patch.dict(sys.modules, {"meep": mp}), \
             patch.object(fdtd_setup.importlib, "import_module", return_value=backend):
            with fdtd_setup.capture_meep_setup(spec):
                backend.get_simulation()
        setup = spec["_setup"]
        self.assertEqual([2, -10, 0], setup["cell_min"])
        self.assertEqual([22, 0, 0], setup["cell_max"])
        self.assertEqual([10.3, -5, 0], setup["monitors"][0]["center"])
        self.assertEqual([10.1, -5, 0], setup["sources"][0]["center"])
        self.assertEqual([0, 0], setup["pml"][2])
        self.assertIs(original, backend.get_simulation)
        self.assertIs(original_monitor, mp.Simulation.add_mode_monitor)

    def test_meep_setup_failure_preserves_solver_build_and_restores_hooks(self):
        mp, backend = self.meep_backend()
        original = backend.get_simulation
        spec = {}
        with patch.dict(sys.modules, {"meep": mp}), \
             patch.object(fdtd_setup.importlib, "import_module", return_value=backend), \
             patch.object(fdtd_setup, "meep_setup", side_effect=ValueError("invalid setup")):
            with fdtd_setup.capture_meep_setup(spec):
                built = backend.get_simulation()
                self.assertIn("sim", built)
        self.assertEqual("invalid setup", spec["_setup_error"])
        self.assertNotIn("_setup", spec)
        self.assertIs(original, backend.get_simulation)

    def test_missing_backend_keeps_install_diagnostic(self):
        with patch.object(fdtd_sparams, "_load_spec", return_value={"mode": "setup"}), \
             patch.object(fdtd_setup, "capture_meep_setup", side_effect=ImportError("gplugins")), \
             patch.object(fdtd_sparams, "_emit") as emit:
            with self.assertRaises(SystemExit):
                fdtd_sparams.main()
        self.assertEqual("gplugins", emit.call_args.args[0]["missing_backend"])
        self.assertFalse(emit.call_args.args[0]["success"])

    def test_meep_dry_run_unwinds_before_solver_step(self):
        mp, backend = self.meep_backend()
        step = Mock(side_effect=AssertionError("solver stepped"))
        def write(**kwargs):
            self.assertFalse(kwargs["run"])
            backend.get_simulation()
            step()
        with patch.dict(sys.modules, {"meep": mp, "gplugins.gmeep": Obj(write_sparameters_meep=write)}), \
             patch.object(fdtd_setup.importlib, "import_module", return_value=backend), \
             patch.object(fdtd_sparams, "build_component", return_value=Obj()), \
             patch.object(fdtd_sparams, "_load_spec", return_value={"mode": "setup"}), \
             patch.object(fdtd_sparams, "_emit") as emit:
            fdtd_sparams.main()
        step.assert_not_called()
        self.assertTrue(emit.call_args.args[0]["success"])
        self.assertIn("setup", emit.call_args.args[0])


if __name__ == "__main__":
    unittest.main()
