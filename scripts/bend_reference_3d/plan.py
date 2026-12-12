"""Solver-free layout of the 3D bend benchmark: cell, primitives, monitors and the run matrix.

Everything here is plain floats so the geometry and the normalization contract can be
unit-tested without Meep. Local coordinates: the bend starts at the origin heading +x,
its centre of curvature is (0, R), it ends at (R, R) heading +y; z = 0 is the core mid-plane.
"""
import hashlib
import json
import math

# "bend" is one seamless prism (arms + polygonal arc); "bend-csg" is the earlier
# cylinder/block construction, kept to quantify the effect of its overlap seams.
KINDS = ("straight", "bend", "bend-csg")
BEND_KINDS = KINDS[1:]
# Bump whenever layout() or the primitive construction changes what is simulated.
GEOMETRY_REVISION = 2

RECIPE_KEYS = ("meep_module_version", "core_index", "cladding_index", "core_height_um",
               "wavelengths_nm", "pml_um", "vertical_padding_um", "reference_offset_um",
               "output_offset_um", "arm_um", "source_gap_um", "mode_window_lateral_um",
               "arc_sections", "source_fwidth", "decay_interval", "decay_threshold")
POINT_KEYS = ("width_um", "radius_um", "resolution", "kind", "padding_um")


def reference_length(config, radius):
    """Centreline length between the two mode monitors; equal for bend and straight."""
    return config["reference_offset_um"] + math.pi * radius / 2 + config["output_offset_um"]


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
    # Guide length kept beyond the output monitor before the PML, mirroring the input side.
    tail = arm - offset
    height = config["core_height_um"]
    # Lateral clearance between the guide edge and the PML.
    margin = width / 2 + padding + pml
    sz = vertical_extent(config, pml)
    if kind == "straight":
        length = reference_length(config, radius)
        xmin, xmax = -arm - pml, length - offset + tail + pml
        ymin, ymax = -margin, margin
        # Finite but cell-spanning: an infinite size turns libctl containment tests into NaN.
        primitives = [_block("core", ((xmin + xmax) / 2, 0), (xmax - xmin, width), height)]
        output = dict(center=(length - offset, 0), direction="x")
    else:
        out = config["output_offset_um"]
        xmin, xmax = -arm - pml, radius + margin
        ymin, ymax = -margin, radius + out + tail + pml
        if kind == "bend":
            primitives = [_prism(bend_outline(width, radius, xmin, ymax, config["arc_sections"]),
                                 height)]
        else:
            primitives = _csg_primitives(width, radius, height, xmin, ymax)
        output = dict(center=(radius, radius + out), direction="y")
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


def bend_outline(width, radius, xmin, ymax, sections):
    """Closed outline of input arm + quarter annulus + output arm, counter-clockwise.

    Arc vertices lie exactly on the circles; with the sections used the chord sagitta is
    far below one grid cell, so faceting is negligible next to the discretization.
    """
    outer, inner = radius + width / 2, radius - width / 2
    angles = [math.pi / 2 * i / sections for i in range(sections + 1)]
    points = [(xmin, -width / 2)]
    points += [(outer * math.sin(a), radius - outer * math.cos(a)) for a in angles]
    points += [(outer, ymax), (inner, ymax)]
    points += [(inner * math.sin(a), radius - inner * math.cos(a)) for a in reversed(angles)]
    points.append((xmin, width / 2))
    return points


def _prism(vertices, height):
    return dict(shape="prism", material="core", vertices=vertices, height=height,
                center=(0.0, 0.0))


def _block(material, center, size, height):
    return dict(shape="block", material=material, center=center, size=size, height=height)


def _cylinder(material, center, radius, height):
    return dict(shape="cylinder", material=material, center=center, radius=radius, height=height)


def _csg_primitives(width, radius, height, xmin, ymax):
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


def _inside_polygon(vertices, x, y):
    inside = False
    for (x1, y1), (x2, y2) in zip(vertices, vertices[1:] + vertices[:1]):
        if (y1 > y) != (y2 > y) and x < x1 + (y - y1) * (x2 - x1) / (y2 - y1):
            inside = not inside
    return inside


def material_at(primitives, x, y, z):
    """Material at a local point, resolving overlaps like Meep (last primitive wins)."""
    found = "cladding"
    for primitive in primitives:
        if abs(z) > primitive["height"] / 2:
            continue
        cx, cy = primitive["center"]
        if primitive["shape"] == "prism":
            inside = _inside_polygon(primitive["vertices"], x, y)
        elif primitive["shape"] == "cylinder":
            inside = math.hypot(x - cx, y - cy) <= primitive["radius"]
        else:
            sx, sy = primitive["size"]
            inside = abs(x - cx) <= sx / 2 and abs(y - cy) <= sy / 2
        if inside:
            found = primitive["material"]
    return found


def recipe(config, point):
    """Every input that determines one simulation; unrelated config edits do not change it."""
    return dict({key: config[key] for key in RECIPE_KEYS}, geometry_revision=GEOMETRY_REVISION,
                **{key: point[key] for key in POINT_KEYS})


def recipe_sha256(config, point):
    canonical = json.dumps(recipe(config, point), sort_keys=True, separators=(",", ":"))
    return hashlib.sha256(canonical.encode("utf-8")).hexdigest()


def point_stem(width, radius, resolution, kind, padding):
    """File stem of one simulation; encodes every axis of the matrix."""
    return f"{kind}-w{width * 1000:.0f}-r{radius:g}-n{resolution}-pad{padding:g}"


def _point(width, radius, resolution, kind, padding):
    return dict(width_um=width, radius_um=radius, resolution=resolution, kind=kind,
                padding_um=padding)


def sweep_points(config):
    """Production matrix: width x radius x resolution x (straight, bend) at the default PML."""
    padding = config["lateral_padding_um"]
    return [_point(w, r, n, k, padding)
            for w in config["widths_um"] for r in config["radii_um"]
            for n in config["resolutions_px_per_um"] for k in ("straight", "bend")]


def convergence_points(config):
    """Extended resolution ladder of the prism bend plus one seamed-CSG comparison point."""
    probe = config["convergence_probe"]
    w, r = probe["width_um"], probe["radius_um"]
    padding = config["lateral_padding_um"]
    points = [_point(w, r, n, k, padding)
              for n in probe["resolutions_px_per_um"] for k in ("straight", "bend")]
    points += [_point(w, r, n, "bend-csg", padding) for n in probe["csg_resolutions_px_per_um"]]
    return points


def point_sets(config):
    return {"sweep": sweep_points(config), "convergence": convergence_points(config)}


def voxel_estimate(config, point):
    """Simulated voxels after the z mirror."""
    plan = layout(config, point["width_um"], point["radius_um"], point["kind"],
                  point["padding_um"])
    sx, sy, sz = plan["cell_size"]
    n = point["resolution"]
    return math.ceil(sx * n) * math.ceil(sy * n) * math.ceil(sz * n / 2)


def estimated_seconds(config, point):
    """Wall-time model from the committed probe: voxel-steps over measured throughput.

    Simulated time grows with the reference path (pulse transit at group index ~4.2);
    Meep's Courant factor 0.5 gives 2 * resolution steps per time unit.
    """
    model = config["runtime_model"]
    extra = reference_length(config, point["radius_um"]) - reference_length(
        config, model["reference_radius_um"])
    simulated = model["simulated_time_at_reference"] + model["time_per_um"] * extra
    steps = simulated * 2 * point["resolution"]
    return voxel_estimate(config, point) * steps / model["voxel_steps_per_second"]
