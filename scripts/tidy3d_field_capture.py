"""Optional core-plane data from the existing first-port Tidy3D task.

Mode amplitudes use Tidy3D's power-normalized basis and the same reference
planes/directions as ModalComponentModeler. This is a consistency check,
not an independent validation of the solver. No integrated |E|² power is used.
"""
import math

from fdtd_field_helpers import MAX_GRID_SIDE, MAX_FRAMES, dominant_output, encode_f16

C_UM_PER_S = 299792458e6
MONITOR_NAME = "lunima_core_field"
TIME_MONITOR_NAME = "lunima_core_time"
MAX_FIELD_BYTES = 2 * 1024 * 1024
MIN_GRID_SIDE = 16


def monitor_simulations(td, modeler, capture=True):
    """Construct the identical bounded monitor set for estimate and solve."""
    simulations = dict(modeler.sim_dict.items())
    if not capture:
        return simulations
    port = modeler.ports[0]
    key = modeler.get_task_name(port=port, mode_index=0)
    sim = simulations[key]
    # Leave room for base64 and metadata; the store enforces its encoded budget too.
    # Three complex64 frequency components and one float32 time component.
    bytes_per_pixel = 24 * len(modeler.freqs) + 4 * MAX_FRAMES
    side = min(MAX_GRID_SIDE, int(math.sqrt(MAX_FIELD_BYTES / bytes_per_pixel)))
    if side < MIN_GRID_SIDE:
        raise ValueError("Field wavelength count exceeds the spatial sampling budget")
    intervals = tuple(max(1, math.ceil(len(axis) / (side - 2)))
                      for axis in (sim.grid.boundaries.x, sim.grid.boundaries.y))
    monitor = td.FieldMonitor(
        name=MONITOR_NAME, center=sim.center, size=(*sim.size[:2], 0),
        freqs=modeler.freqs, fields=("Ex", "Ey", "Ez"), colocate=True,
        interval_space=(*intervals, 1))
    time_monitor = td.FieldTimeMonitor(
        name=TIME_MONITOR_NAME, center=sim.center, size=(*sim.size[:2], 0),
        fields=("Hz",), colocate=True, interval_space=(*intervals, 1),
        start=0, stop=sim.run_time, interval=max(1, math.ceil(len(sim.tmesh) / MAX_FRAMES)))
    simulations[key] = sim.updated_copy(monitors=(*sim.monitors, monitor, time_monitor))
    return simulations


def field_payload(sim_data, modeler, wavelengths, s_by_key):
    """Convert labeled, possibly nonuniform solver samples to uniform pixel centres."""
    import numpy as np
    field = sim_data[MONITOR_NAME]
    components = [getattr(field, name).sel(f=C_UM_PER_S / np.asarray(wavelengths))
                  .transpose("f", "z", "y", "x") for name in ("Ex", "Ey", "Ez")]
    first = components[0]
    x, y = np.asarray(first.x), np.asarray(first.y)
    z = np.asarray(first.z)
    if len(z) != 1 or not np.isclose(z[0], modeler.simulation.center[2]):
        raise ValueError("Field is not on the core-centre plane")
    for axis in (x, y):
        if len(axis) < 2 or not np.isfinite(axis).all() or not (np.diff(axis) > 0).all():
            raise ValueError("Invalid field coordinates")
    for component in components:
        if (component.shape != first.shape or not np.array_equal(component.x, x)
                or not np.array_equal(component.y, y) or not np.array_equal(component.z, z)
                or not np.isfinite(component).all()):
            raise ValueError("Invalid field dimensions or nonfinite samples")
    width, height = min(len(x), MAX_GRID_SIDE), min(len(y), MAX_GRID_SIDE)
    while width * height * len(wavelengths) * 4 > MAX_FIELD_BYTES:
        width, height = width // 2, height // 2
        if min(width, height) < MIN_GRID_SIDE:
            raise ValueError("Field exceeds the output budget")
    # The contract stores pixel edges, not nonuniform Yee-grid coordinates.
    ux = x[0] + (np.arange(width) + 0.5) * (x[-1] - x[0]) / width
    uy = y[0] + (np.arange(height) + 0.5) * (y[-1] - y[0]) / height
    intensity = sum(np.abs(np.asarray(c)[:, 0]) ** 2 for c in components)
    maps = []
    for plane in intensity:
        rows = np.array([np.interp(ux, x, row) for row in plane])
        uniform = np.array([np.interp(uy, y, col) for col in rows.T]).T
        peak = uniform.max()
        maps.append(encode_f16(uniform / peak if peak > 0 else uniform))
    payload = dict(width=width, height=height, x_min=float(x[0]), x_max=float(x[-1]),
                y_min=float(y[0]), y_max=float(y[-1]), slice_z=float(z[0]),
                excited_port=modeler.ports[0].name, snapshot_component="",
                wavelengths=[float(w) for w in wavelengths], intensity_f16=maps,
                frames_f16=[], frame_times=[],
                port_power=port_power(sim_data, modeler, wavelengths, s_by_key))
    try:
        payload.update(time_payload(sim_data, payload))
    except KeyError:
        pass
    except (AttributeError, ValueError, TypeError, IndexError) as error:
        payload["animation_error"] = str(error)
    return payload


def time_payload(sim_data, field):
    """Resample real Hz at recorded seconds onto the static field's pixel centres."""
    import numpy as np
    data = sim_data[TIME_MONITOR_NAME].Hz.transpose("t", "z", "y", "x")
    if data.sizes["z"] != 1 or not np.isclose(float(data.z[0]), field["slice_z"]):
        raise ValueError("Time field is not on the core-centre plane")
    for axis in ("x", "y", "t"):
        values = np.asarray(data[axis])
        minimum = 1 if axis == "t" else 2
        if len(values) < minimum or not np.isfinite(values).all():
            raise ValueError("Invalid time field coordinates")
        delta = np.diff(values)
        if not ((delta > 0).all() or (delta < 0).all()):
            raise ValueError("Time field coordinates must be strictly monotonic")
        if len(values) > 1 and values[0] > values[-1]:
            data = data.isel({axis: slice(None, None, -1)})
    times = np.asarray(data.t)
    if (times < 0).any() or len(times) > MAX_FRAMES:
        raise ValueError("Time field exceeds the frame budget or contains negative time")
    values = np.asarray(data)[:, 0]
    if np.iscomplexobj(values) or not np.isfinite(values).all():
        raise ValueError("Time field must contain finite real Hz samples")
    width, height = field["width"], field["height"]
    if width * height * (len(times) + len(field["wavelengths"])) * 4 > MAX_FIELD_BYTES:
        raise ValueError("Time field exceeds the output budget")
    ux = field["x_min"] + (np.arange(width) + .5) * (field["x_max"] - field["x_min"]) / width
    uy = field["y_min"] + (np.arange(height) + .5) * (field["y_max"] - field["y_min"]) / height
    x, y = np.asarray(data.x), np.asarray(data.y)
    if ux[0] < x[0] or ux[-1] > x[-1] or uy[0] < y[0] or uy[-1] > y[-1]:
        raise ValueError("Time field does not cover the static pixel centres")
    maps = []
    for plane in values:
        rows = np.array([np.interp(ux, x, row) for row in plane])
        maps.append(np.array([np.interp(uy, y, col) for col in rows.T]).T)
    peak = np.max(np.abs(maps))
    return dict(snapshot_component="Hz", frame_time_unit="s",
                frames_f16=[encode_f16(m / peak if peak > 0 else m) for m in maps],
                frame_times=times.tolist())


def port_power(sim_data, modeler, wavelengths, s_by_key):
    """Incoming source mode and outgoing destination mode: |a|², not net flux."""
    import numpy as np
    source = modeler.ports[0]
    index = len(wavelengths) // 2
    output = dominant_output(source.name, s_by_key, [p.name for p in modeler.ports], index)
    if output is None:
        return None
    target = next(p for p in modeler.ports if p.name == output)
    frequency = C_UM_PER_S / wavelengths[index]
    def power(port, direction):
        amplitude = sim_data[port.name].amps.sel(f=frequency, direction=direction, mode_index=0)
        value = float(abs(complex(np.asarray(amplitude).item())) ** 2)
        if not math.isfinite(value):
            raise ValueError("Nonfinite mode power")
        return value
    incoming = power(source, source.direction)
    outgoing = power(target, "-" if target.direction == "+" else "+")
    if incoming <= 0:
        raise ValueError("No incident mode power for normalization")
    return dict(input_port=source.name, output_port=target.name, wavelength=float(wavelengths[index]),
                input_flux=None, output_flux=None,
                input_mode_power=incoming, output_mode_power=outgoing)
