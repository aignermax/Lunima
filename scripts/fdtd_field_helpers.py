"""
fdtd_field_helpers.py - Meep-free helpers of the FDTD field capture
(fdtd_field_capture.py): port reference planes and flux signs, frame selection,
downsampling and float16 encoding. numpy is imported lazily by the array helpers.

Unit-tested in scripts/tests/test_fdtd_field_capture.py.
"""

import base64
import math

MAX_GRID_SIDE = 160          # pixels on the longest side of a stored map
MAX_FRAMES = 48              # animation frames emitted (the app thins further if needed)
FRAME_PHASE_STEP = 1.0 / 8.0  # frame interval = (1 + 1/8) optical periods: the carrier
                              # advances 45 deg per frame instead of aliasing
MIN_FRAME_PEAK = 0.02        # frames darker than this fraction of the peak are dropped
PORT_MARGIN = 2.0            # um, gplugins write_sparameters_meep default (flux plane = width + 2*margin)
SOURCE_PORT_MONITOR_SHIFT = -0.3   # um along the port normal: gplugins' source-port monitor plane
                                   # (downstream of its source at -0.1)
OUTPUT_PLANE_SHIFT = -0.1          # um along the port normal: gplugins' port_monitor_offset
DEFAULT_SLICE_Z = 0.11       # um, mid-plane of the 220 nm core (gpdk layer stack, zmin = 0)


# --------------------------------------------------------------------------- pure helpers

def port_normal(orientation):
    """Unit vector the port faces (out of the device) for a Manhattan orientation."""
    o = float(orientation) % 360.0
    table = {0.0: (1.0, 0.0), 90.0: (0.0, 1.0), 180.0: (-1.0, 0.0), 270.0: (0.0, -1.0)}
    if o not in table:
        raise ValueError(f"Port orientation {orientation} is not Manhattan (0/90/180/270).")
    return table[o]


def port_plane(port, shift):
    """Centre and in-plane size (sx, sy) of the flux plane at a port, moved by
    `shift` um along the outward normal (negative = into the device), matching
    the mode-monitor planes gplugins uses for the S-parameters."""
    nx, ny = port_normal(port["orientation"])
    cx = float(port["x"]) + nx * shift
    cy = float(port["y"]) + ny * shift
    span = float(port["width"]) + 2 * PORT_MARGIN
    size = (0.0, span) if nx != 0 else (span, 0.0)
    return (cx, cy), size


def outward_sign(port):
    """+1 when Meep's positive flux through the port plane leaves the device."""
    nx, ny = port_normal(port["orientation"])
    return 1.0 if (nx + ny) > 0 else -1.0


def dominant_output(input_port, s_by_key, port_names, centre_index):
    """Port (other than the input) with the largest |S_out,in|^2 at the centre wavelength."""
    best, best_power = None, -1.0
    for name in port_names:
        if name == input_port:
            continue
        values = s_by_key.get(f"{name}@0,{input_port}@0")
        if values is None:
            continue
        re, im = values[centre_index]
        power = re * re + im * im
        if power > best_power:
            best, best_power = name, power
    return best


def frame_interval(fcen):
    """Snapshot interval in Meep time units: a little more than one optical period."""
    return (1.0 + FRAME_PHASE_STEP) / float(fcen)


def select_frames(peaks, max_frames=MAX_FRAMES, min_peak=MIN_FRAME_PEAK):
    """Indices of the frames to keep: those brighter than `min_peak` of the global
    peak, thinned evenly (always keeping the first bright frame) to `max_frames`."""
    if not peaks:
        return []
    top = max(peaks)
    if top <= 0:
        return []
    bright = [i for i, p in enumerate(peaks) if p >= min_peak * top]
    if len(bright) <= max_frames:
        return bright
    stride = math.ceil(len(bright) / max_frames)
    return bright[::stride]


def downsample_factor(width, height, max_side=MAX_GRID_SIDE):
    """Smallest integer factor that brings the longest side to <= max_side."""
    return max(1, math.ceil(max(width, height) / max_side))


def grid_extent(first_sample, count, factor, resolution):
    """(min, max) edges in um of `count` Meep samples starting at `first_sample`
    (pitch 1/resolution, samples at pixel centres) after box-averaging by `factor`."""
    pitch = 1.0 / resolution
    low = first_sample - pitch / 2
    blocks = math.ceil(count / factor)
    return float(low), float(low + blocks * factor * pitch)


def encode_f16(array):
    """Base64 of a numpy array as little-endian float16 (row-major)."""
    import numpy as np
    return base64.b64encode(np.ascontiguousarray(array, dtype="<f2").tobytes()).decode("ascii")


def block_mean(array, factor):
    """Box-average a 2D numpy array by `factor` (partial edge blocks average what exists)."""
    import numpy as np
    if factor <= 1:
        return np.asarray(array, dtype=float)
    a = np.asarray(array, dtype=float)
    h, w = a.shape
    ph, pw = (-h) % factor, (-w) % factor
    padded = np.pad(a, ((0, ph), (0, pw)), constant_values=np.nan)
    blocks = padded.reshape(padded.shape[0] // factor, factor, padded.shape[1] // factor, factor)
    return np.nanmean(blocks, axis=(1, 3))


def common_shape(arrays):
    """(rows, cols) every array can be cropped to: DFT and time-domain arrays of the
    same volume can differ by one Yee cell."""
    return min(a.shape[0] for a in arrays), min(a.shape[1] for a in arrays)


def to_rows_from_bottom(array_xy):
    """Meep arrays are indexed [x, y]; Lunima maps are row-major with row 0 at min y."""
    import numpy as np
    return np.asarray(array_xy).T


def transverse_reversed(port):
    """True when the port's transverse axis t = normal rotated by +90 deg runs against
    the grid axis the plane's samples follow, so the profile must be reversed to put
    every port in the same (t increasing) orientation."""
    nx, ny = port_normal(port["orientation"])
    tx, ty = -ny, nx
    return (tx + ty) < 0


def centred_crop(values, length):
    """The middle `length` samples (planes of the same width can differ by one cell)."""
    start = (len(values) - length) // 2
    return values[start:start + length]


def mode_overlap_powers(input_profile, output_field):
    """(input power, output power in the input's mode), both in |amplitude|^2 x norm.

    The input plane carries the eigenmode the source launched, so its recorded field
    IS the fundamental mode profile m (times an amplitude a). The output field is
    b*m plus other modes; for the scalar out-of-plane component those are orthogonal
    to m, so <m_in, E_out> isolates b. Power ratio = |b|^2 / |a|^2, without any mode
    solver - independent of the eigenmode coefficients gplugins derives S21 from.
    Both sequences hold complex samples in the same transverse orientation."""
    n = min(len(input_profile), len(output_field))
    m = centred_crop(list(input_profile), n)
    e = centred_crop(list(output_field), n)
    norm = sum(abs(v) ** 2 for v in m)
    if norm <= 0:
        return 0.0, 0.0
    overlap = sum(v.conjugate() * w for v, w in zip(m, e))
    return float(norm), float(abs(overlap) ** 2 / norm)


class FrameBuffer:
    """Animation frames with bounded memory: keeps at most `capacity` frames. When full it
    drops every other frame and from then on accepts only every second offer, so the
    kept frames stay evenly spaced over the whole run however long it lasts."""

    def __init__(self, capacity):
        if capacity < 2:
            raise ValueError("capacity must be at least 2")
        self.capacity = capacity
        self.stride = 1
        self._offered = 0
        self.frames, self.times, self.peaks = [], [], []

    def wants_next(self):
        """True when the next offered frame will be kept (skip the field read otherwise)."""
        return self._offered % self.stride == 0

    def offer(self, frame, time, peak):
        """Counts one snapshot opportunity; stores the frame when it falls on the stride."""
        keep = self.wants_next()
        self._offered += 1
        if not keep:
            return
        self.frames.append(frame)
        self.times.append(time)
        self.peaks.append(peak)
        if len(self.frames) >= self.capacity:
            self.frames, self.times, self.peaks = self.frames[::2], self.times[::2], self.peaks[::2]
            self.stride *= 2
