"""
fdtd_field_capture.py - records the light field of a Meep S-matrix run for Lunima's
field view (issue #1682).

gplugins' write_sparameters_meep builds and runs one Meep simulation per input
port and keeps only the mode coefficients. FieldCapture hooks into the FIRST of
those runs (the excitation of the first port) and records, in that same run:

  * time snapshots of one field component on the field plane (Ez in 2D, Hz on
    the core plane in 3D) - the animation;
  * the steady-state |E|^2 per swept wavelength (DFT of Ex, Ey, Ez) - the heat map;
  * at the centre wavelength, per port plane: the Poynting flux (all light that
    crosses it) and the power in the fundamental guided mode, projected from the
    same recorded DFT field - the physics check against |S21|^2 of the same run.
    The planes are gplugins' S-parameter reference planes, so the fundamental-mode
    ratio must reproduce |S21|^2; the flux shows how much light reaches the port
    outside the fundamental mode (higher-order modes, radiation), which |S21|^2
    does not count.

The field plane is a 2D slice whatever the dimensionality: the simulation plane
in 2D, the core mid-plane (z = slice_z) in 3D. Arrays are downsampled to at most
MAX_GRID_SIDE pixels per side, normalised and emitted as base64 float16 so the
JSON stays small (the app re-encodes and budget-checks it).

Pure helpers (port planes, flux signs, frame selection, downsampling) live in
fdtd_field_helpers.py and are unit-tested in scripts/tests/test_fdtd_field_capture.py.
"""


from fdtd_field_helpers import (  # noqa: F401  (re-exported for callers)
    MAX_GRID_SIDE, MAX_FRAMES, FRAME_PHASE_STEP, MIN_FRAME_PEAK,
    PORT_MARGIN, SOURCE_PORT_MONITOR_SHIFT, OUTPUT_PLANE_SHIFT, DEFAULT_SLICE_Z,
    port_normal, port_plane, outward_sign, mode_direction_index,
    dominant_output, frame_interval, select_frames, downsample_factor,
    grid_extent, encode_f16, block_mean, common_shape,
    to_rows_from_bottom,
)


# --------------------------------------------------------------------------- Meep capture

class FieldCapture:
    """Attaches to the first Meep simulation gplugins runs and records its field."""

    def __init__(self, spec):
        self.spec = spec
        self.ports = spec["ports"]
        self.is_3d = bool(spec.get("is_3d", False))
        self.slice_z = float(spec.get("field_slice_z", DEFAULT_SLICE_Z)) if self.is_3d else 0.0
        lambdas = _linspace(float(spec.get("wavelength_start", 1.5)),
                            float(spec.get("wavelength_stop", 1.6)),
                            int(spec.get("wavelength_points", 11)))
        self.wavelengths = lambdas
        self.freqs = [1.0 / w for w in lambdas]
        self.fcen = sum(self.freqs) / len(self.freqs)
        self.fcheck = self.freqs[len(self.freqs) // 2]
        self.sim = None
        self.frames, self.frame_times, self.frame_peaks = [], [], []
        self.result = None

    def install(self):
        """Patches meep.Simulation.run so the first run records the field."""
        import meep as mp
        capture = self
        original_run = mp.Simulation.run

        def run(sim, *step_funcs, **kwargs):
            if capture.sim is not None:
                return original_run(sim, *step_funcs, **kwargs)
            capture._attach(sim)
            step = mp.at_every(frame_interval(capture.fcen), capture._snapshot)
            out = original_run(sim, *(step_funcs + (step,)), **kwargs)
            capture._collect(sim)
            return out

        mp.Simulation.run = run
        return original_run

    def _plane(self, sim):
        import meep as mp
        sx = sim.cell_size.x - 2 * _pml_thickness(sim)
        sy = sim.cell_size.y - 2 * _pml_thickness(sim)
        c = sim.geometry_center
        return mp.Volume(center=mp.Vector3(c.x, c.y, self.slice_z), size=mp.Vector3(sx, sy, 0))

    def _attach(self, sim):
        import meep as mp
        self.sim = sim
        self.volume = self._plane(sim)
        self.snapshot_component = mp.Hz if self.is_3d else mp.Ez
        self.dft = sim.add_dft_fields([mp.Ex, mp.Ey, mp.Ez], self.freqs, where=self.volume)
        self.fluxes = {}
        source = self.ports[0]["name"]
        for p in self.ports:
            shift = SOURCE_PORT_MONITOR_SHIFT if p["name"] == source else OUTPUT_PLANE_SHIFT
            (cx, cy), (sx, sy) = port_plane(p, shift)
            sz = 0
            if self.is_3d:
                sz = sim.cell_size.z - 2 * _pml_thickness(sim)
            region = mp.FluxRegion(center=mp.Vector3(cx, cy, 0), size=mp.Vector3(sx, sy, sz))
            self.fluxes[p["name"]] = sim.add_flux(self.fcheck, 0, 1, region)

    def _snapshot(self, sim):
        import numpy as np
        arr = np.asarray(sim.get_array(component=self.snapshot_component, vol=self.volume), dtype=float)
        self.frames.append(arr)
        self.frame_times.append(float(sim.meep_time()))
        self.frame_peaks.append(float(np.max(np.abs(arr))) if arr.size else 0.0)

    def _collect(self, sim):
        import meep as mp
        import numpy as np
        intensity = []
        for i in range(len(self.freqs)):
            total = None
            for comp in (mp.Ex, mp.Ey, mp.Ez):
                e = np.asarray(sim.get_dft_array(self.dft, comp, i))
                total = np.abs(e) ** 2 if total is None else total + np.abs(e) ** 2
            intensity.append(total)
        source = self.ports[0]["name"]
        flux, mode = {}, {}
        for p in self.ports:
            f = self.fluxes[p["name"]]
            flux[p["name"]] = float(mp.get_fluxes(f)[0])
            mode[p["name"]] = self._mode_power(sim, f, p, incoming=p["name"] == source)
        self.result = (intensity, flux, mode)

    @staticmethod
    def _mode_power(sim, flux_region, port, incoming):
        """Power of the fundamental mode crossing the plane (same parity choice as gplugins)."""
        import meep as mp
        nx, _ = port_normal(port["orientation"])
        k = mp.Vector3(x=1) if nx != 0 else mp.Vector3(y=1)
        res = sim.get_eigenmode_coefficients(
            flux_region, [1], eig_parity=mp.NO_PARITY, kpoint_func=lambda f, n: k)
        alpha = res.alpha[0, 0, mode_direction_index(port, incoming)]
        return float(abs(alpha) ** 2)

    def payload(self, s_by_key, port_names, wavelengths):
        """JSON-ready field description, or None when nothing was captured."""
        import numpy as np
        if self.result is None:
            return None
        intensity, flux, mode = self.result
        source = self.ports[0]["name"]
        centre = len(wavelengths) // 2
        keep = select_frames(self.frame_peaks)
        raw_frames = [to_rows_from_bottom(self.frames[i]) for i in keep]
        maps = [to_rows_from_bottom(m) for m in intensity]
        height, width = common_shape(maps + raw_frames)
        maps = [m[:height, :width] for m in maps]
        raw_frames = [f[:height, :width] for f in raw_frames]
        factor = downsample_factor(width, height)
        maps = [block_mean(m, factor) for m in maps]
        maps = [m / m.max() if m.max() > 0 else m for m in maps]

        frames = [block_mean(f, factor) for f in raw_frames]
        peak = max((float(np.max(np.abs(f))) for f in frames), default=0.0)
        frames = [f / peak for f in frames] if peak > 0 else frames

        resolution = float(self.sim.resolution)
        x_min, x_max = grid_extent(self.volume.center.x - self.volume.size.x / 2, width, factor, resolution)
        y_min, y_max = grid_extent(self.volume.center.y - self.volume.size.y / 2, height, factor, resolution)
        out_h, out_w = maps[0].shape
        return {
            "width": int(out_w),
            "height": int(out_h),
            "x_min": x_min,
            "y_min": y_min,
            "x_max": x_max,
            "y_max": y_max,
            "slice_z": self.slice_z,
            "excited_port": source,
            "snapshot_component": "Hz" if self.is_3d else "Ez",
            "wavelengths": [float(w) for w in wavelengths],
            "intensity_f16": [encode_f16(m) for m in maps],
            "frames_f16": [encode_f16(f) for f in frames],
            "frame_times": [self.frame_times[i] for i in keep],
            "port_power": self._port_power(flux, mode, s_by_key, port_names, centre, wavelengths),
        }

    def _port_power(self, flux, mode, s_by_key, port_names, centre, wavelengths):
        source = self.ports[0]
        output = dominant_output(source["name"], s_by_key, port_names, centre)
        if output is None:
            return None
        out_port = next(p for p in self.ports if p["name"] == output)
        return {
            "input_port": source["name"],
            "output_port": output,
            "wavelength": float(wavelengths[centre]),
            "input_flux": -outward_sign(source) * flux[source["name"]],
            "output_flux": outward_sign(out_port) * flux[output],
            "input_mode_power": mode[source["name"]],
            "output_mode_power": mode[output],
        }


def _pml_thickness(sim):
    return float(sim.boundary_layers[0].thickness) if sim.boundary_layers else 0.0


def _linspace(start, stop, n):
    if n <= 1:
        return [start]
    return [start + (stop - start) * i / (n - 1) for i in range(n)]
