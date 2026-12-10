"""Solver-free layout of the 3D bend benchmark: cell, primitives, monitors and the run matrix.

Everything here is plain floats so the geometry and the normalization contract can be
unit-tested without Meep. Local coordinates: the bend starts at the origin heading +x,
its centre of curvature is (0, R), it ends at (R, R) heading +y; z = 0 is the core mid-plane.
"""
import math

KINDS = ("straight", "bend")


def reference_length(config, radius):
    """Centreline length between the two mode monitors; equal for bend and straight."""
    return 2 * config["reference_offset_um"] + math.pi * radius / 2


def vertical_extent(config, pml):
    """Full cell height; the z mirror halves the simulated volume."""
    return config["core_height_um"] + 2 * (config["vertical_padding_um"] + pml)


def layout(config, width, radius, kind, padding=None):
    """Return cell size/centre (local coordinates), primitives and monitor/source planes."""
    if kind not in KINDS:
        raise ValueError(f"Unknown kind: {kind}")
    if width <= 0 or radius <= width / 2:
        raise ValueError("Radius must exceed the half width")
    pml = config["pml_um"]
    padding = config["lateral_padding_um"] if padding is None else padding
    arm, offset = config["arm_um"], config["reference_offset_um"]
    source_x = -offset - config["source_gap_um"]
    if source_x <= -arm:
        raise ValueError("Source would sit inside the PML")
    height = config["core_height_um"]
    # Lateral clearance between the guide edge and the PML: the PML distance under study.
    margin = width / 2 + padding + pml
    sz = vertical_extent(config, pml)
    if kind == "straight":
        length = reference_length(config, radius)
        xmin, xmax = -arm - pml, length - offset + (arm - offset) + pml
        ymin, ymax = -margin, margin
        # Finite but cell-spanning: an infinite size turns libctl containment tests into NaN.
        primitives = [_block("core", ((xmin + xmax) / 2, 0), (xmax - xmin, width), height)]
        output = dict(center=(length - offset, 0), direction="x")
    else:
        xmin, xmax = -arm - pml, radius + margin
        ymin, ymax = -margin, radius + arm + pml
        primitives = _bend_primitives(width, radius, height, xmin, ymax)
        output = dict(center=(radius, radius + offset), direction="y")
    window = config["mode_window_lateral_um"]
    if window > 2 * (margin - pml):
        raise ValueError("Mode window reaches into the PML")
    return dict(kind=kind, width_um=width, radius_um=radius, pml_um=pml,
                padding_um=padding,
                cell_size=(xmax - xmin, ymax - ymin, sz),
                cell_center=((xmin + xmax) / 2, (ymin + ymax) / 2, 0.0),
                primitives=primitives,
                source=dict(center=(source_x, 0), direction="x"),
                input=dict(center=(-offset, 0), direction="x"),
                output=output,
                mode_window=(window, sz - 2 * pml))


def _block(material, center, size, height):
    return dict(shape="block", material=material, center=center, size=size, height=height)


def _cylinder(material, center, radius, height):
    return dict(shape="cylinder", material=material, center=center, radius=radius, height=height)


def _bend_primitives(width, radius, height, xmin, ymax):
    """Exact circular annulus, masked to one quadrant; later primitives take precedence."""
    outer, inner = radius + width / 2, radius - width / 2
    reach = radius + width
    return [
        _cylinder("core", (0, radius), outer, height),
        _cylinder("cladding", (0, radius), inner, height),
        _block("cladding", (-reach / 2, radius), (reach, 2 * reach), height),
        _block("cladding", (reach / 2, radius + reach / 2), (reach, reach), height),
        _block("core", (xmin / 2, 0), (-xmin, width), height),
        _block("core", (radius, (radius + ymax) / 2), (width, ymax - radius), height),
    ]


def material_at(primitives, x, y, z):
    """Material at a local point, resolving overlaps like Meep (last primitive wins)."""
    found = "cladding"
    for primitive in primitives:
        if abs(z) > primitive["height"] / 2:
            continue
        cx, cy = primitive["center"]
        if primitive["shape"] == "cylinder":
            inside = math.hypot(x - cx, y - cy) <= primitive["radius"]
        else:
            sx, sy = primitive["size"]
            inside = abs(x - cx) <= sx / 2 and abs(y - cy) <= sy / 2
        if inside:
            found = primitive["material"]
    return found


def point_stem(width, radius, resolution, kind, padding):
    """File stem of one simulation; encodes every axis of the matrix."""
    return f"{kind}-w{width * 1000:.0f}-r{radius:g}-n{resolution}-pad{padding:g}"


def sweep_points(config):
    """Full production matrix: width x radius x resolution x kind at the default PML."""
    padding = config["lateral_padding_um"]
    return [dict(width_um=w, radius_um=r, resolution=n, kind=k, padding_um=padding)
            for w in config["widths_um"] for r in config["radii_um"]
            for n in config["resolutions_px_per_um"] for k in KINDS]


def probe_points(config):
    """Convergence probe: resolution ladder at the default clearance plus wider-PML repeats."""
    probe = config["convergence_probe"]
    w, r = probe["width_um"], probe["radius_um"]
    padding = config["lateral_padding_um"]
    points = [dict(width_um=w, radius_um=r, resolution=n, kind=k, padding_um=padding)
              for n in probe["resolutions_px_per_um"] for k in KINDS]
    points += [dict(width_um=w, radius_um=r, resolution=probe["padding_check_resolution"],
                    kind=k, padding_um=p)
               for p in probe["lateral_padding_um"] if p != padding for k in KINDS]
    return points


def voxel_estimate(config, point):
    """Simulated voxels after the z mirror; drives the runtime model in the README."""
    plan = layout(config, point["width_um"], point["radius_um"], point["kind"],
                  point["padding_um"])
    sx, sy, sz = plan["cell_size"]
    n = point["resolution"]
    return math.ceil(sx * n) * math.ceil(sy * n) * math.ceil(sz * n / 2)
