"""Collect normalized TE-like guided-mode powers; run with pinned Meep 1.25.0."""
import argparse
import hashlib
import json
import math
import platform
from datetime import datetime, timezone
from pathlib import Path

import meep as mp


HERE = Path(__file__).resolve().parent


def geometry(config, radius, kind):
    """Use a polygonal annular quarter-turn with tangent, PML-terminated arms."""
    width = config["width_um"]
    arm = config["arm_um"]
    pml = config["pml_um"]
    padding = config["transverse_padding_um"]
    offset = config["reference_offset_um"]
    core = mp.Medium(index=config["core_index"])
    length = 2 * offset + math.pi * radius / 2
    if kind == "straight":
        cell = mp.Vector3(length + 2 * (arm - offset + pml), 2 * (padding + pml))
        objects = [mp.Block(size=mp.Vector3(mp.inf, width, mp.inf), material=core)]
        return cell, objects, mp.Vector3(-length / 2), mp.Vector3(length / 2), mp.X
    center = mp.Vector3((radius - arm + padding) / 2, (radius + arm - padding) / 2)
    cell = mp.Vector3(radius + arm + padding + 2 * pml,
                      radius + arm + padding + 2 * pml)
    vertices = []
    sections = config["arc_sections"]
    for radial, indices in [(radius + width / 2, range(sections + 1)),
                            (radius - width / 2, range(sections, -1, -1))]:
        for i in indices:
            angle = math.pi * i / (2 * sections)
            vertices.append(mp.Vector3(radial * math.sin(angle),
                                       radius - radial * math.cos(angle)) - center)
    objects = [mp.Prism(vertices, height=mp.inf, material=core),
               mp.Block(center=mp.Vector3(-(arm + pml) / 2, 0) - center,
                        size=mp.Vector3(arm + pml, width, mp.inf), material=core),
               mp.Block(center=mp.Vector3(radius, radius + (arm + pml) / 2) - center,
                        size=mp.Vector3(width, arm + pml, mp.inf), material=core)]
    return cell, objects, mp.Vector3(-offset, 0) - center, mp.Vector3(radius, radius + offset) - center, mp.Y


def simulate(config, radius, resolution, kind):
    cell, objects, input_plane, output_plane, direction = geometry(config, radius, kind)
    frequencies = [1000 / wavelength for wavelength in config["wavelengths_nm"]]
    span = config["mode_window_um"]
    parity = mp.EVEN_Z  # Hz polarization: in-plane electric field in the 2D reduction.
    source = mp.EigenModeSource(
        mp.GaussianSource(sum(frequencies) / len(frequencies), fwidth=config["source_fwidth"]),
        center=input_plane - mp.Vector3(1), size=mp.Vector3(0, span),
        direction=mp.X, eig_band=1, eig_parity=parity, eig_match_freq=True)
    sim = mp.Simulation(cell_size=cell, geometry=objects, sources=[source],
                        default_material=mp.Medium(index=config["cladding_index"]),
                        boundary_layers=[mp.PML(config["pml_um"])],
                        resolution=resolution, dimensions=2, eps_averaging=True)
    incoming = sim.add_mode_monitor(frequencies, mp.ModeRegion(
        center=input_plane, size=mp.Vector3(0, span), direction=mp.X))
    outgoing = sim.add_mode_monitor(frequencies, mp.ModeRegion(
        center=output_plane, size=mp.Vector3(0, span) if direction == mp.X else mp.Vector3(span, 0),
        direction=direction))
    sim.run(until_after_sources=mp.stop_when_fields_decayed(
        config["decay_interval"], mp.Hz, output_plane, config["decay_threshold"]))
    input_modes = sim.get_eigenmode_coefficients(incoming, [1], eig_parity=parity)
    output_modes = sim.get_eigenmode_coefficients(outgoing, [1], eig_parity=parity)
    powers = []
    for i, wavelength in enumerate(config["wavelengths_nm"]):
        powers.append({"wavelength_nm": wavelength,
                       "input_forward": float(abs(input_modes.alpha[0, i, 0]) ** 2),
                       "input_backward": float(abs(input_modes.alpha[0, i, 1]) ** 2),
                       "output_forward": float(abs(output_modes.alpha[0, i, 0]) ** 2),
                       "output_backward": float(abs(output_modes.alpha[0, i, 1]) ** 2)})
    result = {"kind": kind, "radius_um": radius, "resolution": resolution,
              "reference_length_um": 4 + math.pi * radius / 2,
              "cell_um": [cell.x, cell.y], "end_time": sim.meep_time(), "powers": powers}
    sim.reset_meep()
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--radius", type=float, required=True)
    parser.add_argument("--resolution", type=int, required=True)
    parser.add_argument("--kind", choices=["bend", "straight"], required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    config_bytes = (HERE / "experiment.json").read_bytes()
    config = json.loads(config_bytes)
    if mp.__version__ != config["meep_version"]:
        raise RuntimeError(f"Expected Meep {config['meep_version']}, got {mp.__version__}")
    if args.radius not in config["radii_um"] or args.resolution not in config["resolutions_px_per_um"]:
        parser.error("Point is outside the approved matrix")
    mp.verbosity(0)
    result = simulate(config, args.radius, args.resolution, args.kind)
    result["provenance"] = {
        "solver": "Meep", "version": mp.__version__, "python": platform.python_version(),
        "platform": platform.platform(), "utc": datetime.now(timezone.utc).isoformat(),
        "experiment_sha256": hashlib.sha256(config_bytes).hexdigest(),
        "script_sha256": hashlib.sha256(Path(__file__).read_bytes()).hexdigest()}
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
