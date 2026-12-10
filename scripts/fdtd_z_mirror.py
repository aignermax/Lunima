"""
fdtd_z_mirror.py - simulates only the upper half of a z-symmetric 3D stack.

A 3D stack whose core is centred on z = 0 with the same cladding above and below is
mirror-symmetric in z. The fundamental TE mode is even under that mirror (Meep's
EVEN_Z: Ex, Ey even, Ez odd), so Meep can step half the cell with mp.Mirror(mp.Z),
which halves run time and memory - the same trick the 3D bend-loss reference uses.

gplugins builds the mp.Simulation, the EigenModeSource and the mode decomposition
itself and hardcodes NO_PARITY, so install() wraps those three entry points:
  * Simulation(...) gets symmetries=[Mirror(Z, phase=+1)] unless symmetries are given;
  * EigenModeSource / get_eigenmode_coefficients get EVEN_Z (combined with any other
    parity flags) instead of NO_PARITY, so the launched and the decomposed mode are the
    even TE mode the symmetry keeps.
The S-parameters stay the raw mode coefficients gplugins computes.
"""

EVEN_PHASE = 1


def even_z_parity(mp, parity):
    """Parity flags with EVEN_Z added (NO_PARITY becomes EVEN_Z)."""
    if parity is None or parity == mp.NO_PARITY:
        return mp.EVEN_Z
    return parity | mp.EVEN_Z


def install(mp):
    """Patches Meep for a z-mirror run; returns a function that undoes the patch."""
    original_init = mp.Simulation.__init__
    original_coefficients = mp.Simulation.get_eigenmode_coefficients
    original_source = mp.EigenModeSource

    def init(sim, *args, **kwargs):
        if not kwargs.get("symmetries"):
            kwargs["symmetries"] = [mp.Mirror(mp.Z, phase=EVEN_PHASE)]
        original_init(sim, *args, **kwargs)

    def coefficients(sim, *args, **kwargs):
        kwargs["eig_parity"] = even_z_parity(mp, kwargs.get("eig_parity"))
        return original_coefficients(sim, *args, **kwargs)

    def source(*args, **kwargs):
        kwargs["eig_parity"] = even_z_parity(mp, kwargs.get("eig_parity"))
        return original_source(*args, **kwargs)

    mp.Simulation.__init__ = init
    mp.Simulation.get_eigenmode_coefficients = coefficients
    mp.EigenModeSource = source

    def restore():
        mp.Simulation.__init__ = original_init
        mp.Simulation.get_eigenmode_coefficients = original_coefficients
        mp.EigenModeSource = original_source

    return restore


def wanted(spec):
    """True for a 3D run on a z-symmetric stack."""
    stack = spec.get("stack_3d") or {}
    return bool(spec.get("is_3d")) and bool(stack.get("z_symmetric", False))
