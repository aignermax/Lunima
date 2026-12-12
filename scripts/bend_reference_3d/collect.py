"""Collect 3D TE0 guided-mode powers for one point; run under mpirun with pinned Meep 1.25.0."""
import argparse
import hashlib
import json
import os
import platform
import resource
import sys
import time
from datetime import datetime, timezone
from pathlib import Path

import meep as mp

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import plan  # noqa: E402

AXES = {"x": mp.X, "y": mp.Y}
# Set by the documented `docker run -e` to the image id, so each run names its exact solver build.
IMAGE_VARIABLE = "BEND_REFERENCE_IMAGE"


def _vector(local, center, z=0.0):
    return mp.Vector3(local[0] - center[0], local[1] - center[1], z)


def _objects(layout, config):
    materials = {"core": mp.Medium(index=config["core_index"]),
                 "cladding": mp.Medium(index=config["cladding_index"])}
    center = layout["cell_center"]
    objects = []
    for item in layout["primitives"]:
        material = materials[item["material"]]
        position = _vector(item["center"], center)
        if item["shape"] == "prism":
            # Without an explicit centre a Meep prism starts at the vertices' z and extends
            # `height` along +z, so the base sits at -height/2 to centre the core on z = 0.
            vertices = [_vector(v, center, -item["height"] / 2) for v in item["vertices"]]
            objects.append(mp.Prism(vertices, height=item["height"], material=material))
        elif item["shape"] == "cylinder":
            objects.append(mp.Cylinder(radius=item["radius"], height=item["height"],
                                       center=position, material=material))
        else:
            sx, sy = item["size"]
            objects.append(mp.Block(size=mp.Vector3(sx, sy, item["height"]),
                                    center=position, material=material))
    return objects


def _plane(layout, key):
    lateral, vertical = layout["mode_window"]
    entry = layout[key]
    size = mp.Vector3(0, lateral, vertical) if entry["direction"] == "x" \
        else mp.Vector3(lateral, 0, vertical)
    return _vector(entry["center"], layout["cell_center"]), size, AXES[entry["direction"]]


def simulate(config, point):
    layout = plan.layout(config, point["width_um"], point["radius_um"], point["kind"],
                         point["padding_um"])
    frequencies = [1000 / wavelength for wavelength in config["wavelengths_nm"]]
    parity = mp.EVEN_Z  # TE-like: in-plane E even about the core mid-plane.
    source_center, source_size, _ = _plane(layout, "source")
    source = mp.EigenModeSource(
        mp.GaussianSource(sum(frequencies) / len(frequencies), fwidth=config["source_fwidth"]),
        center=source_center, size=source_size, direction=mp.X,
        eig_band=1, eig_parity=parity, eig_match_freq=True)
    sim = mp.Simulation(cell_size=mp.Vector3(*layout["cell_size"]),
                        geometry=_objects(layout, config), sources=[source],
                        default_material=mp.Medium(index=config["cladding_index"]),
                        boundary_layers=[mp.PML(config["pml_um"])],
                        symmetries=[mp.Mirror(mp.Z)],
                        resolution=point["resolution"], eps_averaging=True)
    monitors = {}
    for key in ("input", "output"):
        center, size, direction = _plane(layout, key)
        monitors[key] = sim.add_mode_monitor(
            frequencies, mp.ModeRegion(center=center, size=size, direction=direction))
    probe, _, _ = _plane(layout, "output")
    started = time.monotonic()
    sim.run(until_after_sources=mp.stop_when_fields_decayed(
        config["decay_interval"], mp.Hz, probe, config["decay_threshold"]))
    coefficients = {key: sim.get_eigenmode_coefficients(monitor, [1], eig_parity=parity).alpha
                    for key, monitor in monitors.items()}
    wall = time.monotonic() - started
    powers = []
    for i, wavelength in enumerate(config["wavelengths_nm"]):
        powers.append({"wavelength_nm": wavelength,
                       "input_forward": float(abs(coefficients["input"][0, i, 0]) ** 2),
                       "input_backward": float(abs(coefficients["input"][0, i, 1]) ** 2),
                       "output_forward": float(abs(coefficients["output"][0, i, 0]) ** 2),
                       "output_backward": float(abs(coefficients["output"][0, i, 1]) ** 2)})
    peak_rss_mb = mp.sum_to_all(resource.getrusage(resource.RUSAGE_SELF).ru_maxrss / 1024)
    result = dict(point, reference_length_um=plan.reference_length(config, point["radius_um"]),
                  cell_um=list(layout["cell_size"]), end_time=sim.meep_time(),
                  timesteps=int(sim.fields.t), wall_seconds=wall, mpi_ranks=mp.count_processors(),
                  peak_rss_mb_all_ranks=peak_rss_mb, powers=powers)
    sim.reset_meep()
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--width", type=float, required=True)
    parser.add_argument("--radius", type=float, required=True)
    parser.add_argument("--resolution", type=int, required=True)
    parser.add_argument("--kind", choices=plan.KINDS, required=True)
    parser.add_argument("--padding", type=float, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    config_bytes = (HERE / "experiment.json").read_bytes()
    config = json.loads(config_bytes)
    if mp.__version__ != config["meep_module_version"]:
        raise RuntimeError(f"Expected Meep {config['meep_module_version']}, got {mp.__version__}")
    point = dict(width_um=args.width, radius_um=args.radius, resolution=args.resolution,
                 kind=args.kind, padding_um=args.padding)
    if not any(point in points for points in plan.point_sets(config).values()):
        parser.error("Point is outside the declared sweep and convergence matrix")
    mp.verbosity(1)
    result = simulate(config, point)
    result["provenance"] = {
        "solver": "Meep", "version": mp.__version__, "python": platform.python_version(),
        "platform": platform.platform(), "utc": datetime.now(timezone.utc).isoformat(),
        "image_id": os.environ.get(IMAGE_VARIABLE, "unrecorded"),
        "recipe_sha256": plan.recipe_sha256(config, point),
        "experiment_sha256": hashlib.sha256(config_bytes).hexdigest(),
        "script_sha256": hashlib.sha256(Path(__file__).read_bytes()).hexdigest(),
        "plan_sha256": hashlib.sha256((HERE / "plan.py").read_bytes()).hexdigest()}
    if mp.am_master():
        args.output.parent.mkdir(parents=True, exist_ok=True)
        temporary = args.output.with_suffix(".tmp")
        temporary.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
        temporary.replace(args.output)


if __name__ == "__main__":
    main()
