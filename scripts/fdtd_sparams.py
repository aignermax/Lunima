"""
fdtd_sparams.py - open-source FDTD S-matrix bridge for Lunima.

Reads a JSON spec from stdin describing a component's exported GDS plus its
ports (Lunima knows its pin positions, so it passes them explicitly rather than
having us reconstruct them from the GDS), runs Meep FDTD via gplugins, and
writes an S-matrix JSON to stdout. Intended to run inside the pinned
`lunima-meep` Docker image (Meep is conda-only and has no native Windows build).

Input JSON (stdin):
    {
      "gds_path":    "/work/component.gds",
      "ports": [ {"name":"o1","x":0.0,"y":0.0,"orientation":180,"width":0.5},
                 {"name":"o2","x":12.0,"y":0.0,"orientation":0,"width":0.5} ],
      "layer":       [1, 0],          # silicon layer/datatype (default [1,0])
      "wavelength_start": 1.5,         # um
      "wavelength_stop":  1.6,
      "wavelength_points": 11,
      "resolution":  20,               # pixels/um
      "is_3d":       false,
      "ymargin":     2.0,
      "xmargin":     2.0,
      "capture_field": true,           # optional: record the light field (fdtd_field_capture.py)
      "stack_3d": {"core_height": 0.22, "core_index": 3.476, "cladding_index": 1.444,
                   "vertical_padding": 1.0, "pml": 1.0}   # 3D only, see stack_3d_settings()
    }

Output JSON (stdout) - success:
    { "success": true, "is_3d": false, "resolution": 20,
      "ports": ["o1","o2"], "wavelengths": [...],
      "s": { "o2@0,o1@0": [[re,im], ...], ... },
      "energy_sum_per_input": { "o1@0": 0.996, ... },
      "field": { ... } | null,         # only with capture_field, see fdtd_field_capture.py
      "field_error": "..." }           # only when capturing the field failed (S-matrix still valid)

Output JSON (stdout) - failure:
    { "success": false, "error": "...", "missing_backend": "gdsfactory"|null }

Only the MPI master rank emits the JSON, so the output is identical whether run
as `python fdtd_sparams.py` or `mpirun -np N python fdtd_sparams.py`.
"""

import sys
import json
import math
import os
import warnings

# tqdm reads its environment when imported by gplugins.
os.environ["TQDM_DISABLE"] = "1"

# The 3D core is centred on z = 0 (see stack_3d_settings), so its mid-plane is z = 0.
CORE_MID_PLANE_Z = 0.0
UNDEFINED_SPARAMS_ERROR = (
    "No guided light could be launched at port(s) {ports}, so their S-parameters are undefined (0/0). "
    "Every pin must sit on the end of a waveguide in the component geometry; "
    "use 'Check setup' to see where the ports are.")
NON_FINITE_OUTPUT_ERROR = "The FDTD solver produced non-finite numbers (NaN or infinity); no result was stored."


def _is_master():
    try:
        import meep as mp
        return mp.am_master()
    except Exception:
        return True


def _emit(obj):
    if _is_master():
        print(_to_json(obj))


def _to_json(obj):
    """Strict JSON: a NaN or infinity would make the whole line unparseable for Lunima."""
    try:
        return json.dumps(obj, allow_nan=False)
    except ValueError:
        return json.dumps({"success": False, "error": NON_FINITE_OUTPUT_ERROR})


def undefined_input_ports(s_out):
    """Input ports (sorted) whose serialised S-parameters contain NaN or infinity.

    Keys follow gplugins' "out@mode,in@mode"; values are [real, imag] pairs.
    """
    bad = set()
    for key, values in s_out.items():
        if any(not math.isfinite(part) for pair in values for part in pair):
            bad.add(key.split(",")[1].split("@")[0])
    return sorted(bad)


def _fail(message, missing_backend=None):
    _emit({"success": False, "error": message, "missing_backend": missing_backend})
    sys.exit(0 if missing_backend else 1)


def build_component(spec):
    """
    Build the component geometry and attach the ports supplied by Lunima.

    Geometry comes from explicit polygons when present (e.g. the Nazca preview
    render), otherwise from a GDS file. Ports are always supplied explicitly
    because Lunima knows its own pin positions.
    """
    import gdsfactory as gf
    import gdsfactory.gpdk as gpdk
    gpdk.PDK.activate()

    layer = tuple(spec.get("layer", [1, 0]))
    polygons = spec.get("polygons") or []

    c = gf.Component()
    if polygons:
        for pts in guide_polygons(polygons, layer):
            c.add_polygon(pts, layer=layer)
    else:
        c << gf.import_gds(spec["gds_path"])

    for p in spec["ports"]:
        c.add_port(
            p["name"],
            center=(float(p["x"]), float(p["y"])),
            width=float(p["width"]),
            orientation=float(p["orientation"]),
            layer=layer,
        )
    return c


def stack_3d_settings(spec):
    """Extra write_sparameters_meep settings of a 3D run; empty in 2D so 2D stays unchanged.

    The stack values come from the 3D bend-loss reference (scripts/bend_reference_3d,
    experiment.json): a 220 nm Si core (n = 3.476) in SiO2 (n = 1.444) with 1 um of
    cladding and 1 um of PML above and below. A z-symmetric stack runs as its upper half
    (fdtd_z_mirror). gplugins extrudes every polygon into one
    mp.Prism, so a bend drawn as one outline is a single seamless prism. Without these
    settings gplugins' write_sparameters_meep defaults to zero vertical margin, which
    puts the PML right on the core.
    """
    if not spec.get("is_3d"):
        return {}
    stack = spec.get("stack_3d") or {}
    core_index = float(stack.get("core_index", 3.476))
    cladding_index = float(stack.get("cladding_index", 1.444))
    core_height = float(stack.get("core_height", 0.22))
    # The core is centred on z = 0, the cell centre. gplugins does not count a derived
    # core level into the cell height, so the margins carry the core's half height.
    margin = float(stack.get("vertical_padding", 1.0)) + core_height / 2
    return {
        "zmargin_top": margin,
        "zmargin_bot": margin,
        "tpml": float(stack.get("pml", 1.0)),
        "clad_material": "sio2",
        "material_name_to_meep": {"si": core_index, "sio2": cladding_index},
        "layer_stack": core_layer_stack(core_height),
    }


def guide_polygons(polygons, layer):
    """Vertex lists of the polygons simulated as the waveguide core.

    Only the core layer gets a material in the layer stack. A polygon on any other layer
    would be drawn in Lunima's field view but simulated as empty cladding, so the run
    fails loudly instead of returning a plausible-looking but meaningless S-matrix.
    """
    core = int(layer[0])
    stray = sorted({int(p.get("layer", core)) for p in polygons} - {core})
    if stray:
        raise ValueError(
            f"Geometry on layer(s) {stray} would not be simulated: only layer {core} "
            "is the waveguide core in this run.")
    return [[(float(x), float(y)) for x, y in p["points"]] for p in polygons]


def core_layer_stack(core_height):
    """The active PDK's core level alone (the level the 2D path simulates too), at the
    recipe thickness and centred on z = 0, so no other stack level adds geometry."""
    import gdsfactory as gf
    from gdsfactory.technology import LayerStack
    core = gf.get_active_pdk().layer_stack.layers["core"].model_copy(
        update={"thickness": core_height, "zmin": -core_height / 2, "material": "si"})
    return LayerStack(layers={"core": core})


def run(spec):
    configure_warnings()
    try:
        from gplugins.gmeep import write_sparameters_meep
    except ImportError as e:
        missing = "gdsfactory" if "gdsfactory" in str(e) else "gplugins"
        _fail(f"FDTD backend missing ({e}). Install with: pip install gplugins", missing)

    component = build_component(spec)

    import fdtd_z_mirror
    if fdtd_z_mirror.wanted(spec):
        import meep
        fdtd_z_mirror.install(meep)

    capture = None
    if spec.get("is_3d"):
        spec.setdefault("field_slice_z", CORE_MID_PLANE_Z)
    if spec.get("capture_field"):
        from fdtd_field_capture import FieldCapture
        capture = FieldCapture(spec)
        capture.install()

    sp = write_sparameters_meep(
        component=component,
        is_3d=bool(spec.get("is_3d", False)),
        resolution=int(spec.get("resolution", 20)),
        ymargin=float(spec.get("ymargin", 2.0)),
        xmargin=float(spec.get("xmargin", 2.0)),
        wavelength_start=float(spec.get("wavelength_start", 1.5)),
        wavelength_stop=float(spec.get("wavelength_stop", 1.6)),
        wavelength_points=int(spec.get("wavelength_points", 11)),
        overwrite=True,
        run=spec.get("mode") != "setup",
        **stack_3d_settings(spec),
    )
    return component, sp, capture


def configure_warnings():
    """Keep actionable diagnostics on the master; undefined inputs fail in serialise."""
    if not _is_master():
        warnings.filterwarnings("ignore")
        return
    warnings.filterwarnings(
        "ignore", message="Casting complex values to real discards the imaginary part",
        module=r"meep(\.|$)")
    warnings.filterwarnings(
        "ignore", message="invalid value encountered in divide", category=RuntimeWarning,
        module=r"gplugins\.gmeep(\.|$)")


def serialise(component, sp, spec, capture=None):
    import numpy as np

    keys = [k for k in sp if "@" in k]
    s_out, energy_sum = {}, {}
    for k in keys:
        arr = np.asarray(sp[k])
        s_out[k] = [[float(z.real), float(z.imag)] for z in arr]
        inp = k.split(",")[1]
        energy_sum[inp] = energy_sum.get(inp, 0.0) + float(abs(arr[len(arr) // 2]) ** 2)

    undefined = undefined_input_ports(s_out)
    if undefined:
        return {"success": False, "error": UNDEFINED_SPARAMS_ERROR.format(ports=", ".join(undefined))}

    out = {
        "success": True,
        "setup": spec.get("_setup"),
        "setup_error": spec.get("_setup_error"),
        "is_3d": bool(spec.get("is_3d", False)),
        "resolution": int(spec.get("resolution", 20)),
        "ports": [p.name for p in component.ports],
        "wavelengths": [float(x) for x in np.asarray(sp["wavelengths"])],
        "s": s_out,
        "energy_sum_per_input": energy_sum,
    }
    if capture is not None:
        # A failed field capture must never cost the user the S-matrix it rode along with.
        try:
            out["field"] = capture.payload(s_out, out["ports"], out["wavelengths"])
        except Exception as e:
            out["field"] = None
            out["field_error"] = str(e)
    return out


def _load_spec():
    """Read the JSON spec from a --spec=PATH file (robust under mpirun) or stdin."""
    for a in sys.argv[1:]:
        if a.startswith("--spec="):
            with open(a.split("=", 1)[1]) as f:
                return json.load(f)
    return json.loads(sys.stdin.read())


def main():
    spec = _load_spec()
    from fdtd_setup import capture_meep_setup, SetupComplete
    try:
        with capture_meep_setup(spec):
            component, sp, capture = run(spec)
    except SetupComplete:
        _emit({"success": True, "is_3d": bool(spec.get("is_3d")), "setup": spec["_setup"]})
        return
    except ImportError as e:
        missing = "gdsfactory" if "gdsfactory" in str(e) else "gplugins"
        _fail(f"FDTD backend missing ({e}). Install with: pip install gplugins", missing)
    _emit(serialise(component, sp, spec, capture))


if __name__ == "__main__":
    try:
        main()
    except SystemExit:
        raise
    except Exception as e:
        import traceback
        _emit({"success": False, "error": str(e), "trace": traceback.format_exc()[-1500:]})
        sys.exit(1)
