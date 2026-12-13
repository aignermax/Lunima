"""Tests for fdtd_z_mirror.py with a stand-in for the meep module (no Meep needed)."""

import os
import sys
import types
import unittest

sys.path.insert(0, os.path.join(os.path.dirname(__file__), ".."))

import fdtd_z_mirror  # noqa: E402


def fake_meep():
    mp = types.SimpleNamespace(NO_PARITY=0, EVEN_Z=1, ODD_Z=2, EVEN_Y=4, Z=2)

    class Simulation:
        def __init__(self, **kwargs):
            self.kwargs = kwargs

        def get_eigenmode_coefficients(self, monitor, bands, **kwargs):
            return kwargs

    mp.Simulation = Simulation
    mp.Mirror = lambda direction, phase=1: ("mirror", direction, phase)
    mp.EigenModeSource = lambda **kwargs: kwargs
    return mp


class ZMirrorTests(unittest.TestCase):
    def test_install_adds_the_mirror_and_even_parity(self):
        mp = fake_meep()
        restore = fdtd_z_mirror.install(mp)

        sim = mp.Simulation(resolution=10)
        self.assertEqual(sim.kwargs["symmetries"], [("mirror", mp.Z, 1)])
        self.assertEqual(mp.EigenModeSource(eig_parity=mp.NO_PARITY)["eig_parity"], mp.EVEN_Z)
        self.assertEqual(sim.get_eigenmode_coefficients(None, [1])["eig_parity"], mp.EVEN_Z)
        self.assertEqual(mp.EigenModeSource(eig_parity=mp.EVEN_Y)["eig_parity"], mp.EVEN_Y | mp.EVEN_Z)

        restore()
        self.assertNotIn("symmetries", mp.Simulation(resolution=10).kwargs)

    def test_given_symmetries_are_kept(self):
        mp = fake_meep()
        fdtd_z_mirror.install(mp)

        sim = mp.Simulation(symmetries=["own"])
        self.assertEqual(sim.kwargs["symmetries"], ["own"])

    def test_only_symmetric_3d_runs_want_the_mirror(self):
        self.assertTrue(fdtd_z_mirror.wanted({"is_3d": True, "stack_3d": {"z_symmetric": True}}))
        self.assertFalse(fdtd_z_mirror.wanted({"is_3d": True, "stack_3d": {"z_symmetric": False}}))
        self.assertFalse(fdtd_z_mirror.wanted({"is_3d": True, "stack_3d": {}}))
        self.assertFalse(fdtd_z_mirror.wanted({"is_3d": False, "stack_3d": {"z_symmetric": True}}))


if __name__ == "__main__":
    unittest.main()
