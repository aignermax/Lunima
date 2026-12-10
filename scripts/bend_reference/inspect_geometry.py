"""Plot the actual Meep dielectric grid and port planes for the R=2 um baseline."""
import argparse
from pathlib import Path
import json

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import meep as mp

from collect import geometry, HERE


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    config = json.loads((HERE / "experiment.json").read_text())
    if mp.__version__ != config["meep_version"]:
        raise RuntimeError("Wrong Meep version")
    mp.verbosity(0)
    cell, objects, incoming, outgoing, _ = geometry(config, 2, "bend")
    sim = mp.Simulation(cell_size=cell, geometry=objects, dimensions=2,
                        default_material=mp.Medium(index=config["cladding_index"]),
                        boundary_layers=[mp.PML(config["pml_um"])], resolution=40)
    sim.init_sim()
    epsilon = sim.get_array(center=mp.Vector3(), size=cell, component=mp.Dielectric)
    figure, axis = plt.subplots(figsize=(6, 6))
    axis.imshow(epsilon.T, origin="lower", extent=(-cell.x / 2, cell.x / 2,
                -cell.y / 2, cell.y / 2), cmap="Blues", vmin=1.444 ** 2, vmax=2.848 ** 2)
    half = config["mode_window_um"] / 2
    axis.plot([incoming.x] * 2, [incoming.y - half, incoming.y + half], "g-", label="Input plane")
    axis.plot([outgoing.x - half, outgoing.x + half], [outgoing.y] * 2, "r-", label="Output plane")
    axis.plot([incoming.x - 1] * 2, [incoming.y - half, incoming.y + half], "k--", label="Mode source")
    pml = config["pml_um"]
    for bound in (-cell.x / 2 + pml, cell.x / 2 - pml):
        axis.axvline(bound, color="gray", linestyle=":")
        axis.axhline(bound, color="gray", linestyle=":")
    axis.set(xlabel="x (µm)", ylabel="y (µm)", title="R = 2 µm, 40 px/µm; dotted boundary = PML")
    axis.legend(loc="upper left", fontsize=8)
    figure.tight_layout()
    figure.savefig(args.output, dpi=140)
    plt.close(figure)
    sim.reset_meep()


if __name__ == "__main__":
    main()
