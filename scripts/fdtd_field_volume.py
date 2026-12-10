"""
fdtd_field_volume.py - records the 3D field of a Meep run for Lunima's 3D field view
(issue #1719).

In a 3D run, VolumeCapture adds one DFT monitor over the whole simulated volume (inside
the PML) at the centre wavelength, for all six field components. After the run it fetches
one component at a time, box-averages it down to at most MAX_VOLUME_SIDE voxels per side
right away and drops the full array, so the peak per rank is one full complex component
plus, on the master, its reduction. get_dft_array is collective (every rank must call it
and every rank receives the whole array); only the master keeps the reduced copies.

The payload carries |E|^2, |H|^2 and the real part of each component, each normalised to
its own maximum over the volume, as base64 float16 in (z, y, x) order - x fastest, as the
app reads it - and the true extent of the averaged grid (partial edge blocks included).

A failure here never touches the S-matrix or the 2D field: it is kept in `error` and the
volume is left out. Pure helpers are numpy-only and unit-tested in
scripts/tests/test_fdtd_field_volume.py; the Meep calls are thin.
"""

from fdtd_field_helpers import encode_f16, grid_extent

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


def reduce_component(array, shape, factors):
    """Trims a component to the common shape and box-averages it to complex64."""
    import numpy as np
    a = np.asarray(array)
    if any(n < s for n, s in zip(a.shape, shape)):
        raise ValueError(f"component grid {a.shape} is smaller than the common grid {shape}")
    return block_mean_3d(a[:shape[0], :shape[1], :shape[2]], factors).astype(np.complex64)


def common_grid(first_shape):
    """Grid every component covers: Meep's DFT grids differ by at most one voxel per axis."""
    return tuple(max(1, n - 1) for n in first_shape)


def normalised(array):
    """Scales to 0..1 (intensity) or -1..1 (real part) by the maximum magnitude."""
    import numpy as np
    peak = float(np.max(np.abs(array))) if array.size else 0.0
    return array / peak if peak > 0 else array


def pack_volume(small, origin, counts, factors, resolution, core_z, wavelength_um):
    """JSON-ready volume from box-averaged complex (x, y, z) arrays per component name.

    origin = first Meep sample (x, y, z) in um; counts = samples per axis before averaging."""
    import numpy as np
    e2 = sum(np.abs(small[c]) ** 2 for c in ("Ex", "Ey", "Ez"))
    h2 = sum(np.abs(small[c]) ** 2 for c in ("Hx", "Hy", "Hz"))
    arrays = {"|E|²": normalised(e2), "|H|²": normalised(h2)}
    arrays.update({c: normalised(np.real(small[c])) for c in COMPONENT_NAMES})
    nx, ny, nz = e2.shape
    (x0, x1), (y0, y1), (z0, z1) = (grid_extent(o, n, f, resolution) for o, n, f in zip(origin, counts, factors))
    return {
        "nx": int(nx), "ny": int(ny), "nz": int(nz),
        "x_min": x0, "x_max": x1, "y_min": y0, "y_max": y1, "z_min": z0, "z_max": z1,
        "core_z_min": core_z[0], "core_z_max": core_z[1],
        "wavelength": float(wavelength_um),
        "components": list(arrays.keys()),
        "data_f16": [encode_f16(np.transpose(a, (2, 1, 0))) for a in arrays.values()],
    }


class VolumeCapture:
    """DFT of all six components over the simulated volume at one frequency."""

    def __init__(self, frequency, core_height):
        self.frequency = frequency
        self.core_z = (-core_height / 2, core_height / 2)
        self.dft = None
        self.region = None
        self.resolution = None
        self.shape = None
        self.factors = None
        self.small = None
        self.error = None

    def attach(self, sim, pml):
        """Adds the volume DFT; a failure disables only the volume."""
        try:
            import meep as mp
            size = mp.Vector3(*(s - 2 * pml for s in (sim.cell_size.x, sim.cell_size.y, sim.cell_size.z)))
            self.region = mp.Volume(center=sim.geometry_center, size=size)
            self.resolution = float(sim.resolution)
            components = [getattr(mp, c) for c in COMPONENT_NAMES]
            self.dft = sim.add_dft_fields(components, [self.frequency], where=self.region)
        except Exception as e:  # noqa: BLE001 - the volume must never cost the run
            self._fail("attach", e)

    def collect(self, sim):
        """Collective: every rank fetches each component in the same order; never raises."""
        if self.dft is None:
            return
        import meep as mp
        master = mp.am_master()
        small = {}
        for name in COMPONENT_NAMES:
            try:
                array = sim.get_dft_array(self.dft, getattr(mp, name), 0)
            except Exception as e:  # noqa: BLE001
                self._fail("collect", e)
                return
            if master and self.error is None:
                small[name] = self._reduce(array)
            del array
        self.small = small if master and self.error is None else None

    def _reduce(self, array):
        try:
            if self.shape is None:
                self.shape = common_grid(array.shape)
                self.factors = volume_factors(self.shape)
            return reduce_component(array, self.shape, self.factors)
        except Exception as e:  # noqa: BLE001
            self._fail("collect", e)
            return None

    def _fail(self, step, error):
        self.error = self.error or f"3D field volume failed in {step}: {error}"
        self.small = None

    def payload(self):
        """The volume for the JSON output, or None (see `error`)."""
        if self.small is None or self.error is not None:
            return None
        try:
            c, s = self.region.center, self.region.size
            origin = (c.x - s.x / 2, c.y - s.y / 2, c.z - s.z / 2)
            return pack_volume(self.small, origin, self.shape, self.factors, self.resolution,
                               self.core_z, 1.0 / self.frequency)
        except Exception as e:  # noqa: BLE001
            self._fail("payload", e)
            return None
