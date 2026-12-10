"""Run the 3D probe or full sweep resumably inside the bend-reference-3d container.

A point whose JSON exists and carries the hashes of the current experiment/collector/plan is
skipped; anything else is (re)computed. After every finished point the SHA-256 manifest of
the output directory is rewritten, so an interrupted sweep leaves a consistent record.
"""
import argparse
import hashlib
import json
import subprocess
import sys
import time
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from threading import Lock

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import analyze  # noqa: E402
import plan  # noqa: E402


def pending(points, output, hashes):
    """Points without a current, valid result file in the output directory."""
    todo = []
    for point in points:
        path = output / f"{plan.point_stem(**_stem_args(point))}.json"
        if path.exists():
            try:
                if analyze.is_current(json.loads(path.read_text(encoding="utf-8")), hashes):
                    continue
            except (ValueError, KeyError):
                pass
        todo.append(point)
    return todo


def _stem_args(point):
    return dict(width=point["width_um"], radius=point["radius_um"],
                resolution=point["resolution"], kind=point["kind"], padding=point["padding_um"])


def write_manifest(output, config_bytes):
    """Hash every raw artefact (json + log) relative to the output directory."""
    files = sorted(p for p in output.rglob("*") if p.is_file() and p.suffix in (".json", ".log")
                   and p.name != "manifest.json")
    manifest = {"schema": 1,
                "experiment_sha256": hashlib.sha256(config_bytes).hexdigest(),
                "sha256": {p.relative_to(output).as_posix():
                           hashlib.sha256(p.read_bytes()).hexdigest() for p in files}}
    (output / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")


def run_point(point, output, ranks, timeout):
    stem = plan.point_stem(**_stem_args(point))
    command = ["mpirun", "-np", str(ranks), sys.executable, str(HERE / "collect.py"),
               "--width", f"{point['width_um']:g}", "--radius", f"{point['radius_um']:g}",
               "--resolution", str(point["resolution"]), "--kind", point["kind"],
               "--padding", f"{point['padding_um']:g}", "--output", str(output / f"{stem}.json")]
    started = time.monotonic()
    with (output / f"{stem}.log").open("w") as log:
        subprocess.run(command, stdout=log, stderr=subprocess.STDOUT, timeout=timeout, check=True)
    return stem, time.monotonic() - started


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    parser.add_argument("--set", choices=["probe", "sweep"], default="sweep")
    parser.add_argument("--ranks", type=int, help="MPI ranks per point (default: experiment)")
    parser.add_argument("--jobs", type=int, default=1, help="points run concurrently")
    parser.add_argument("--timeout", type=int, default=6 * 3600, help="seconds per point")
    args = parser.parse_args()
    config_bytes = (HERE / "experiment.json").read_bytes()
    config = json.loads(config_bytes)
    points = plan.sweep_points(config) if args.set == "sweep" else plan.probe_points(config)
    args.output.mkdir(parents=True, exist_ok=True)
    todo = pending(points, args.output, analyze.source_hashes())
    todo.sort(key=lambda point: -plan.voxel_estimate(config, point))
    print(f"{len(points) - len(todo)} of {len(points)} points current; running {len(todo)}",
          flush=True)
    ranks = args.ranks or config["mpi_ranks"]
    lock = Lock()

    def job(point):
        stem, seconds = run_point(point, args.output, ranks, args.timeout)
        with lock:
            write_manifest(args.output, config_bytes)
            print(f"done {stem} in {seconds:.0f} s", flush=True)

    with ThreadPoolExecutor(max_workers=args.jobs) as pool:
        for future in [pool.submit(job, point) for point in todo]:
            future.result()
    write_manifest(args.output, config_bytes)


if __name__ == "__main__":
    main()
