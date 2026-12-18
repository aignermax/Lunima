"""
Compare a native (C#) GDS export with the Nazca export of the same design.

The two files have different cell hierarchies (Nazca: one cell per waveguide segment;
native: routes flat in the top cell), so both top cells are flattened first. Then:

  1. Pin labels (TEXT on 1/10): every reference label is matched to the nearest system
     label with the same text; reports max / RMS deviation and unmatched labels.
  2. Route polygons on mapped layer pairs (REF_LAYER:SYS_LAYER): area centroids matched
     nearest-first; the flattened polygons are also written to single-cell "FLAT" GDS files
     and run through scripts/extract_gds_coords.py + scripts/compare_gds_coords.py
     (vertex centroids, the repository's standard coordinate comparison).
  3. XOR area per layer pair (meaningful when both sides draw the same width).

Usage:
    py -I scripts/compare_native_vs_nazca_gds.py NAZCA.gds NATIVE.gds \
        [--pairs 1111/0:1/0,2/0:2/0] [--tolerance 0.01] [--out DIR]

Requires gdstk. Exit code 0 when every label and route deviation is within tolerance.
"""

import argparse
import json
import math
import os
import sys

import gdstk

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import compare_gds_coords  # noqa: E402
import extract_gds_coords  # noqa: E402

PORT_LABEL = (1, 10)


def flat_top(path):
    lib = gdstk.read_gds(path)
    tops = lib.top_level()
    if len(tops) != 1:
        raise SystemExit(f"{path}: expected one top cell, found {[t.name for t in tops]}")
    return tops[0].copy(tops[0].name + "_flat").flatten()


def area_centroid(points):
    a = cx = cy = 0.0
    n = len(points)
    for i in range(n):
        x0, y0 = points[i]
        x1, y1 = points[(i + 1) % n]
        cross = x0 * y1 - x1 * y0
        a += cross
        cx += (x0 + x1) * cross
        cy += (y0 + y1) * cross
    if abs(a) < 1e-12:
        return tuple(sum(c) / n for c in zip(*points))
    return cx / (3 * a), cy / (3 * a)


def stats(values):
    if not values:
        return {"count": 0, "max_um": None, "rms_um": None}
    return {
        "count": len(values),
        "max_um": round(max(values), 6),
        "rms_um": round(math.sqrt(sum(v * v for v in values) / len(values)), 6),
    }


def compare_labels(ref, sys_):
    pool = {}
    for label in sys_.labels:
        if (label.layer, label.texttype) == PORT_LABEL:
            pool.setdefault(label.text, []).append(tuple(label.origin))
    deviations, unmatched = [], []
    for label in ref.labels:
        if (label.layer, label.texttype) != PORT_LABEL:
            continue
        candidates = pool.get(label.text, [])
        if not candidates:
            unmatched.append(label.text)
            continue
        best = min(candidates, key=lambda p: math.dist(p, label.origin))
        candidates.remove(best)
        deviations.append(math.dist(best, label.origin))
    leftover = sum(len(v) for v in pool.values())
    return {**stats(deviations), "unmatched_reference": unmatched, "extra_in_system": leftover}


def layer_polys(cell, layer):
    return [p for p in cell.polygons if (p.layer, p.datatype) == layer]


def compare_routes(ref_polys, sys_polys):
    sys_centroids = [area_centroid(p.points) for p in sys_polys]
    deviations = []
    for poly in ref_polys:
        if not sys_centroids:
            break
        c = area_centroid(poly.points)
        deviations.append(min(math.dist(c, s) for s in sys_centroids))
    ref_area = sum(p.area() for p in ref_polys)
    xor = gdstk.boolean(ref_polys, sys_polys, "xor") if ref_polys or sys_polys else []
    xor_area = sum(p.area() for p in xor)
    return {
        **stats(deviations),
        "reference_polygons": len(ref_polys),
        "system_polygons": len(sys_polys),
        "xor_area_um2": round(xor_area, 3),
        "xor_area_fraction": round(xor_area / ref_area, 6) if ref_area else None,
    }


def standard_compare(ref_polys, sys_polys, out_dir, tag, tolerance):
    paths = []
    for name, polys in (("reference", ref_polys), ("system", sys_polys)):
        lib = gdstk.Library(unit=1e-6, precision=1e-9)
        cell = lib.new_cell("FLAT")
        for p in polys:
            cell.add(gdstk.Polygon(p.points, layer=1, datatype=0))
        path = os.path.join(out_dir, f"{tag}_{name}_flat.gds")
        lib.write_gds(path)
        paths.append(path)
    ref_data = extract_gds_coords.extract_coords(paths[0])
    sys_data = extract_gds_coords.extract_coords(paths[1])
    report = compare_gds_coords.compare(ref_data, sys_data, tolerance)
    return {k: report[k] for k in ("passed", "max_deviation_um", "rms_deviation_um")}


def parse_pairs(text):
    pairs = []
    for item in text.split(","):
        ref, sys_ = item.split(":")
        pairs.append((tuple(map(int, ref.split("/"))), tuple(map(int, sys_.split("/")))))
    return pairs


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("reference", help="Nazca-exported GDS")
    parser.add_argument("system", help="native-exported GDS")
    parser.add_argument("--pairs", default="1111/0:1/0,2/0:2/0", help="REF_LAYER:SYS_LAYER pairs")
    parser.add_argument("--tolerance", type=float, default=0.01, help="max deviation in µm")
    parser.add_argument("--out", default=None, help="folder for flattened files and the JSON report")
    args = parser.parse_args()

    out_dir = args.out or os.path.dirname(os.path.abspath(args.system))
    os.makedirs(out_dir, exist_ok=True)
    tag = os.path.splitext(os.path.basename(args.system))[0]
    ref, sys_ = flat_top(args.reference), flat_top(args.system)

    report = {"reference": args.reference, "system": args.system, "tolerance_um": args.tolerance,
              "labels": compare_labels(ref, sys_), "routes": {}}
    passed = report["labels"]["max_um"] is None or report["labels"]["max_um"] <= args.tolerance
    for ref_layer, sys_layer in parse_pairs(args.pairs):
        rp, sp = layer_polys(ref, ref_layer), layer_polys(sys_, sys_layer)
        key = f"{ref_layer[0]}/{ref_layer[1]}->{sys_layer[0]}/{sys_layer[1]}"
        entry = compare_routes(rp, sp)
        if rp and sp:
            entry["compare_gds_coords"] = standard_compare(rp, sp, out_dir, f"{tag}_{ref_layer[0]}_{sys_layer[0]}", args.tolerance)
        report["routes"][key] = entry
        passed &= entry["max_um"] is None or entry["max_um"] <= args.tolerance
    report["passed"] = passed

    with open(os.path.join(out_dir, f"{tag}_vs_nazca.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, indent=2)
    print(json.dumps(report, indent=2))
    return 0 if passed else 1


if __name__ == "__main__":
    sys.exit(main())
