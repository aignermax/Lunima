"""Run each approved point serially with a wall timeout; never reuse unverified data."""
import argparse
import json
import subprocess
import sys
from pathlib import Path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    parser.add_argument("--timeout", type=int, default=1800, help="seconds per simulation")
    args = parser.parse_args()
    here = Path(__file__).resolve().parent
    config = json.loads((here / "experiment.json").read_text())
    args.output.mkdir(parents=True, exist_ok=True)
    for radius in config["radii_um"]:
        radius_dir = args.output / f"r{radius:g}"
        radius_dir.mkdir(parents=True, exist_ok=True)
        for resolution in config["resolutions_px_per_um"]:
            for kind in ("straight", "bend"):
                stem = f"{kind}-r{radius:g}-n{resolution}"
                output = radius_dir / f"{stem}.json"
                if output.exists():
                    raise FileExistsError(f"Use a fresh output directory: {output}")
                print(stem, flush=True)
                with (radius_dir / f"{stem}.log").open("w") as log:
                    subprocess.run([sys.executable, str(here / "collect.py"),
                                    "--radius", str(radius), "--resolution", str(resolution),
                                    "--kind", kind, "--output", str(output)],
                                   stdout=log, stderr=subprocess.STDOUT,
                                   timeout=args.timeout, check=True)


if __name__ == "__main__":
    main()
