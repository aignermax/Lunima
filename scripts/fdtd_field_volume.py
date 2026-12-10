"""
fdtd_field_volume.py - records the 3D field of a Meep run for Lunima's 3D field view
(issue #1719).

In a 3D run, VolumeCapture adds one DFT monitor over the whole simulated volume (inside
the PML) at the centre wavelength, for all six field components. After the run it reads
the arrays, box-averages them down to at most MAX_VOLUME_SIDE voxels per side and emits
|E|^2, |H|^2 and the real part of each component, each normalised to its own maximum
over the volume, as base64 float16 in (z, y, x) order - x fastest, as the app reads it.

The DFT adds 6 complex values per voxel to the run's memory; the app's run estimate
counts that. Pure helpers (downsampling, packing) are numpy-only and unit-tested in
scripts/tests/test_fdtd_field_volume.py; the Meep calls are thin.
"""

from fdtd_field_helpers import encode_f16

MAX_VOLUME_SIDE = 48
COMPONENT_NAMES = ("Ex", "Ey", "Ez", "Hx", "Hy", "Hz")


def volume_factors(shape, max_side=MAX_VOLUME_SIDE):
    """Per-axis box size so every axis ends at most max_side long."""
    return tuple(max(1, -(-n // max_side)) for n in shape)


def block_mean_3d(array, factors):
    """Box-average a 3D numpy array (partial edge blocks average what exists)."""
    import numpy as np
    a = np.asarray(array)
    pads = [(0, (-n) % f) for n, f in zip(a.shape, factors)]
    padded = np.pad(a.astype(complex if np.iscomplexobj(a) else float), pads, constant_values=np.nan)
    fx, fy, fz = factors
    nx, ny, nz = (s // f for s, f in zip(padded.shape, factors))
    blocks = padded.reshape(nx, fx, ny, fy, nz, fz)
    if np.iscomplexobj(blocks):
        return np.nanmean(blocks.real, axis=(1, 3, 5)) + 1j * np.nanmean(blocks.imag, axis=(1, 3, 5))
    return np.nanmean(blocks, axis=(1, 3, 5))


def normalised(array):
    """Scales to 0..1 (intensity) or -1..1 (real part) by the maximum magnitude."""
    import numpy as np
    peak = float(np.max(np.abs(array))) if array.size else 0.0
    return array / peak if peak > 0 else array


def pack_volume(fields, bounds, core_z, wavelength_um):
    """JSON-ready volume from complex (x, y, z) arrays per component name.

    bounds = ((x_min, x_max), (y_min, y_max), (z_min, z_max)) in um."""
    import numpy as np
    shape = common_shape_3d([fields[c] for c in COMPONENT_NAMES])
    factors = volume_factors(shape)
    small = {c: block_mean_3d(fields[c][:shape[0], :shape[1], :shape[2]], factors) for c in COMPONENT_NAMES}
    e2 = sum(np.abs(small[c]) ** 2 for c in ("Ex", "Ey", "Ez"))
    h2 = sum(np.abs(small[c]) ** 2 for c in ("Hx", "Hy", "Hz"))
    arrays = {"|E|²": normalised(e2), "|H|²": normalised(h2)}
    arrays.update({c: normalised(np.real(small[c])) for c in COMPONENT_NAMES})
    nx, ny, nz = e2.shape
    (x0, x1), (y0, y1), (z0, z1) = bounds
    return {
        "nx": int(nx), "ny": int(ny), "nz": int(nz),
        "x_min": x0, "x_max": x1, "y_min": y0, "y_max": y1, "z_min": z0, "z_max": z1,
        "core_z_min": core_z[0], "core_z_max": core_z[1],
        "wavelength": float(wavelength_um),
        "components": list(arrays.keys()),
        "data_f16": [encode_f16(np.transpose(a, (2, 1, 0))) for a in arrays.values()],
    }


def common_shape_3d(arrays):
    """Smallest shape of all arrays: Meep's DFT grids can differ by one voxel per component."""
    return tuple(min(a.shape[d] for a in arrays) for d in range(3))


class VolumeCapture:
    """DFT of all six components over the simulated volume at one frequency."""

    def __init__(self, frequency, core_height):
        self.frequency = frequency
        self.core_z = (-core_height / 2, core_height / 2)
        self.dft = None
        self.region = None
        self.fields = None

    def attach(self, sim, pml):
        import meep as mp
        size = mp.Vector3(*(s - 2 * pml for s in (sim.cell_size.x, sim.cell_size.y, sim.cell_size.z)))
        self.region = mp.Volume(center=sim.geometry_center, size=size)
        components = [getattr(mp, c) for c in COMPONENT_NAMES]
        self.dft = sim.add_dft_fields(components, [self.frequency], where=self.region)

    def collect(self, sim):
        import meep as mp
        import numpy as np
        self.fields = {c: np.asarray(sim.get_dft_array(self.dft, getattr(mp, c), 0)) for c in COMPONENT_NAMES}

    def payload(self):
        if self.fields is None:
            return None
        c, s = self.region.center, self.region.size
        bounds = tuple((float(m - n / 2), float(m + n / 2)) for m, n in ((c.x, s.x), (c.y, s.y), (c.z, s.z)))
        return pack_volume(self.fields, bounds, self.core_z, 1.0 / self.frequency)
