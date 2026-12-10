"""Run the 3D convergence probe or the sweep resumably inside the bend-reference-3d container.

A point whose JSON exists and carries the recipe hash and collector hash the current code
would produce is skipped; anything else is (re)computed. After every finished point the
SHA-256 manifest of the finished points (JSON + log) is rewritten, so an interrupted run
leaves a consistent record and never hashes a log that is still being written.
"""
import argparse
import hashlib
import json
import os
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

IMAGE_VARIABLE = "BEND_REFERENCE_IMAGE"


def stem(point):
    return plan.point_stem(point["width_um"], point["radius_um"], point["resolution"],
                           point["kind"], point["padding_um"])


def pending(points, output, config, collector=None):
    """Points without a current, valid result file in the output directory."""
    todo = []
    for point in points:
        path = output / f"{stem(point)}.json"
        if path.exists():
            try:
                run = json.loads(path.read_text(encoding="utf-8"))
                if analyze.is_current(run, config, collector):
                    continue
            except (ValueError, KeyError):
                pass
        todo.append(point)
    return todo


def timeout_seconds(config, point):
    """Generous per-point wall limit scaled with the point's modelled cost."""
    model = config["runtime_model"]
    return max(model["minimum_timeout_s"],
               model["timeout_factor"] * plan.estimated_seconds(config, point))


def write_manifest(output, config_bytes):
    """Hash finished points only: each result JSON and the log of the same run."""
    files = []
    for result in sorted(output.glob("*.json")):
        if result.name in ("manifest.json", analyze.FROZEN_PROVENANCE):
            continue
        files.append(result)
        log = result.with_suffix(".log")
        if log.exists():
            files.append(log)
    manifest = {"schema": 2,
                "experiment_sha256": hashlib.sha256(config_bytes).hexdigest(),
                "sha256": {p.relative_to(output).as_posix():
                           hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted(files)}}
    (output / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8",
                                          newline="\n")


def run_point(point, output, ranks, timeout):
    name = stem(point)
    command = ["mpirun", "-np", str(ranks), sys.executable, str(HERE / "collect.py"),
               "--width", f"{point['width_um']:g}", "--radius", f"{point['radius_um']:g}",
               "--resolution", str(point["resolution"]), "--kind", point["kind"],
               "--padding", f"{point['padding_um']:g}", "--output", str(output / f"{name}.json")]
    started = time.monotonic()
    with (output / f"{name}.log").open("w") as log:
        subprocess.run(command, stdout=log, stderr=subprocess.STDOUT, timeout=timeout, check=True)
    return name, time.monotonic() - started


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    parser.add_argument("--set", choices=["convergence", "sweep"], default="sweep")
    parser.add_argument("--ranks", type=int, help="MPI ranks per point (default: experiment)")
    parser.add_argument("--jobs", type=int, default=1, help="points run concurrently")
    parser.add_argument("--timeout", type=int, help="seconds per point (default: cost model)")
    args = parser.parse_args()
    config_bytes = (HERE / "experiment.json").read_bytes()
    config = json.loads(config_bytes)
    if not os.environ.get(IMAGE_VARIABLE):
        print(f"warning: {IMAGE_VARIABLE} unset; runs will not record the image id", flush=True)
    points = plan.point_sets(config)[args.set]
    args.output.mkdir(parents=True, exist_ok=True)
    todo = pending(points, args.output, config)
    todo.sort(key=lambda point: -plan.estimated_seconds(config, point))
    total = sum(plan.estimated_seconds(config, point) for point in todo)
    print(f"{len(points) - len(todo)} of {len(points)} points current; running {len(todo)} "
          f"(model: {total / 3600:.1f} point-hours)", flush=True)
    ranks = args.ranks or config["mpi_ranks"]
    lock = Lock()

    def job(point):
        timeout = args.timeout or timeout_seconds(config, point)
        name, seconds = run_point(point, args.output, ranks, timeout)
        with lock:
            write_manifest(args.output, config_bytes)
            print(f"done {name} in {seconds:.0f} s", flush=True)

    with ThreadPoolExecutor(max_workers=args.jobs) as pool:
        for future in [pool.submit(job, point) for point in todo]:
            future.result()
    write_manifest(args.output, config_bytes)


if __name__ == "__main__":
    main()
