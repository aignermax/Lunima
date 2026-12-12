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
    crosses it) and the recorded field across the plane. The fundamental-mode
    power at the output is the overlap of that field with the field recorded at
    the input plane, which carries exactly the eigenmode the source launched. No
    mode solver is involved, so the result is independent of the eigenmode
    coefficients gplugins computes |S21|^2 from. The planes are gplugins'
    S-parameter reference planes, so the ratio must reproduce |S21|^2; the flux
    shows how much light reaches the port outside the fundamental mode
    (higher-order modes, radiation), which |S21|^2 does not count.

In 3D, fdtd_field_volume.VolumeCapture also records the whole volume at the centre
wavelength for the slice and 3D views (issue #1719).

The field plane is a 2D slice whatever the dimensionality: the simulation plane
in 2D, the core mid-plane (z = slice_z) in 3D. Snapshots are downsampled to at most
MAX_GRID_SIDE pixels per side when taken and kept in a bounded FrameBuffer on the
MPI master only; everything is normalised and emitted as base64 float16 so the JSON
stays small (the app re-encodes and budget-checks it).

Every hook is guarded: a capture failure is reported as field_error and never stops
the S-matrix run. Pure helpers live in fdtd_field_helpers.py and are unit-tested in
scripts/tests/test_fdtd_field_capture.py.
"""


from fdtd_field_helpers import (  # noqa: F401  (re-exported for callers)
    MAX_GRID_SIDE, MAX_FRAMES, FRAME_PHASE_STEP, MIN_FRAME_PEAK,
    PORT_MARGIN, SOURCE_PORT_MONITOR_SHIFT, OUTPUT_PLANE_SHIFT, DEFAULT_SLICE_Z,
    port_normal, port_plane, outward_sign, transverse_reversed, mode_overlap_powers,
    dominant_output, frame_interval, select_frames, downsample_factor,
    grid_extent, encode_f16, block_mean, common_shape,
    to_rows_from_bottom, FrameBuffer,
)


# --------------------------------------------------------------------------- Meep capture

class FieldCapture:
    """Attaches to the first Meep simulation gplugins runs and records its field."""

    def __init__(self, spec):
        self.ports = spec["ports"]
        self.is_3d = bool(spec.get("is_3d", False))
        self.slice_z = float(spec.get("field_slice_z", DEFAULT_SLICE_Z)) if self.is_3d else 0.0
        lambdas = _linspace(float(spec.get("wavelength_start", 1.5)),
                            float(spec.get("wavelength_stop", 1.6)),
                            int(spec.get("wavelength_points", 11)))
        self.freqs = [1.0 / w for w in lambdas]
        self.fcen = sum(self.freqs) / len(self.freqs)
        self.fcheck = self.freqs[len(self.freqs) // 2]
        self.sim = None
        self.factor = None
        self.buffer = FrameBuffer(2 * MAX_FRAMES)
        self.result = None
        self.error = None
        self.volume_capture = None
        if self.is_3d and spec.get("capture_volume", True):
            from fdtd_field_volume import VolumeCapture
            core = float((spec.get("stack_3d") or {}).get("core_height", 0.22))
            self.volume_capture = VolumeCapture(self.fcheck, core)

    def install(self):
        """Patches meep.Simulation.run so the first run records the field."""
        import meep as mp
        original_run = mp.Simulation.run
        mp.Simulation.run = self.wrap_run(original_run, mp.at_every)
        return original_run

    def wrap_run(self, original_run, at_every):
        """Replacement for Simulation.run: the first call records, later calls pass through."""
        capture = self

        def run(sim, *step_funcs, **kwargs):
            if capture.sim is not None:
                return original_run(sim, *step_funcs, **kwargs)
            capture.sim = sim
            extra = ()
            if capture.guard(capture._attach, sim):
                extra = (at_every(frame_interval(capture.fcen),
                                  lambda s: capture.guard(capture._snapshot, s)),)
            out = original_run(sim, *(step_funcs + extra), **kwargs)
            capture.guard(capture._collect, sim)
            return out

        return run

    def guard(self, hook, sim):
        """Runs a hook unless the capture already failed. Any exception disables the
        capture and is kept in `error`; the S-matrix run carries on. True on success."""
        if self.error is not None:
            return False
        try:
            hook(sim)
            return True
        except Exception as e:  # noqa: BLE001 - a capture failure must spare the S-matrix
            self.error = f"field capture failed in {hook.__name__.lstrip('_')}: {e}"
            return False

    def _plane(self, sim):
        import meep as mp
        sx = sim.cell_size.x - 2 * _pml_thickness(sim)
        sy = sim.cell_size.y - 2 * _pml_thickness(sim)
        c = sim.geometry_center
        return mp.Volume(center=mp.Vector3(c.x, c.y, self.slice_z), size=mp.Vector3(sx, sy, 0))

    def _attach(self, sim):
        import meep as mp
        self.volume = self._plane(sim)
        self.snapshot_component = mp.Hz if self.is_3d else mp.Ez
        self.dft = sim.add_dft_fields([mp.Ex, mp.Ey, mp.Ez], self.freqs, where=self.volume)
        self.fluxes, self.port_fields = {}, {}
        source = self.ports[0]["name"]
        sz = sim.cell_size.z - 2 * _pml_thickness(sim) if self.is_3d else 0
        for p in self.ports:
            shift = SOURCE_PORT_MONITOR_SHIFT if p["name"] == source else OUTPUT_PLANE_SHIFT
            (cx, cy), (sx, sy) = port_plane(p, shift)
            centre, size = mp.Vector3(cx, cy, 0), mp.Vector3(sx, sy, sz)
            self.fluxes[p["name"]] = sim.add_flux(self.fcheck, 0, 1, mp.FluxRegion(center=centre, size=size))
            self.port_fields[p["name"]] = sim.add_dft_fields(
                [self.snapshot_component], [self.fcheck], where=mp.Volume(center=centre, size=size))
        if self.volume_capture is not None:
            self.volume_capture.attach(sim, _pml_thickness(sim))

    def _snapshot(self, sim):
        import meep as mp
        import numpy as np
        if not self.buffer.wants_next():
            self.buffer.offer(None, 0.0, 0.0)
            return
        # get_array is collective: every rank reads, only the master keeps the frame.
        arr = np.asarray(sim.get_array(component=self.snapshot_component, vol=self.volume), dtype=float)
        if self.factor is None:
            self.factor = downsample_factor(arr.shape[0], arr.shape[1])
        if not mp.am_master():
            self.buffer.offer(None, 0.0, 0.0)
            return
        small = block_mean(to_rows_from_bottom(arr), self.factor)
        peak = float(np.max(np.abs(small))) if small.size else 0.0
        self.buffer.offer(small, float(sim.meep_time()), peak)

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
        flux = {name: float(mp.get_fluxes(f)[0]) for name, f in self.fluxes.items()}
        profiles = {p["name"]: self._port_profile(sim, p) for p in self.ports}
        self.result = (intensity, flux, profiles)
        if self.volume_capture is not None:
            self.volume_capture.collect(sim)

    def _port_profile(self, sim, port):
        """Field across the port plane at the check wavelength in the common transverse
        orientation, flattened (3D: one run along t per z sample)."""
        import numpy as np
        arr = np.asarray(sim.get_dft_array(self.port_fields[port["name"]], self.snapshot_component, 0))
        arr = np.squeeze(arr)
        arr = arr.reshape(arr.shape[0], -1) if arr.ndim else arr.reshape(1, 1)
        if transverse_reversed(port):
            arr = arr[::-1]
        return [complex(v) for v in arr.T.reshape(-1)]

    def payload(self, s_by_key, port_names, wavelengths):
        """JSON-ready field description, or None when nothing was captured."""
        if self.error is not None:
            raise RuntimeError(self.error)
        if self.result is None:
            return None
        import numpy as np
        intensity, flux, profiles = self.result
        keep = select_frames(self.buffer.peaks)
        frames = [self.buffer.frames[i] for i in keep]
        factor = self.factor or downsample_factor(*intensity[0].shape)
        maps = [block_mean(to_rows_from_bottom(m), factor) for m in intensity]
        height, width = common_shape(maps + frames)
        maps = [m[:height, :width] for m in maps]
        maps = [m / m.max() if m.max() > 0 else m for m in maps]
        frames = [f[:height, :width] for f in frames]
        peak = max((float(np.max(np.abs(f))) for f in frames), default=0.0)
        frames = [f / peak for f in frames] if peak > 0 else frames

        resolution = float(self.sim.resolution)
        x_min, x_max = grid_extent(self.volume.center.x - self.volume.size.x / 2, width * factor, factor, resolution)
        y_min, y_max = grid_extent(self.volume.center.y - self.volume.size.y / 2, height * factor, factor, resolution)
        return {
            "width": int(width), "height": int(height),
            "x_min": x_min, "y_min": y_min, "x_max": x_max, "y_max": y_max,
            "slice_z": self.slice_z,
            "excited_port": self.ports[0]["name"],
            "snapshot_component": "Hz" if self.is_3d else "Ez",
            "wavelengths": [float(w) for w in wavelengths],
            "intensity_f16": [encode_f16(m) for m in maps],
            "frames_f16": [encode_f16(f) for f in frames],
            "frame_times": [self.buffer.times[i] for i in keep],
            "port_power": self._port_power(flux, profiles, s_by_key, port_names, wavelengths),
            "volume": self.volume_capture.payload() if self.volume_capture is not None else None,
            "volume_error": self.volume_capture.error if self.volume_capture is not None else None,
        }

    def _port_power(self, flux, profiles, s_by_key, port_names, wavelengths):
        centre = len(wavelengths) // 2
        source = self.ports[0]
        output = dominant_output(source["name"], s_by_key, port_names, centre)
        if output is None:
            return None
        out_port = next(p for p in self.ports if p["name"] == output)
        input_power, output_power = mode_overlap_powers(profiles[source["name"]], profiles[output])
        return {
            "input_port": source["name"],
            "output_port": output,
            "wavelength": float(wavelengths[centre]),
            "input_flux": -outward_sign(source) * flux[source["name"]],
            "output_flux": outward_sign(out_port) * flux[output],
            "input_mode_power": input_power,
            "output_mode_power": output_power,
        }


def _pml_thickness(sim):
    return float(sim.boundary_layers[0].thickness) if sim.boundary_layers else 0.0


def _linspace(start, stop, n):
    if n <= 1:
        return [start]
    return [start + (stop - start) * i / (n - 1) for i in range(n)]
