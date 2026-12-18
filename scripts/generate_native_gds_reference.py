"""
Record Nazca reference coordinates for the native GDS regression test
(UnitTests/Export/NativeGds/NativeGdsNazcaReferenceTests.cs).

Input: a folder with the Nazca scripts the test writes when LUNIMA_NATIVE_REFERENCE_DIR is set
(one <stem>_nazca.py per design). For each script this tool

  1. writes <stem>_nazcafix.py: bare route primitives (nd.strt / nd.bend / nd.sinebend / nd.cobra
     without layer= or xs=) get width=WG_WIDTH on layer 1111/0. That is the PDK core width the
     native export draws; stock Nazca would draw 1.0 um there (issue #1865), so without this the
     two outputs differ by design, not by geometry;
  2. runs it with Nazca (the script writes <stem>_nazcafix.gds next to itself);
  3. keeps only the polygons drawn directly in the design cell and in die content cells - the
     routes, not the component cells - and samples their vertices per layer. Designs named with
     --whole (e.g. imported GDS layouts, whose components embed the same real GDS on both sides)
     keep every polygon of the flattened layout instead.

Output JSON: {stem: {"scope": "routes"|"whole", "layers": {"L/D": {"area": um2, "points": [[x, y], ...]}}}}.

Usage:
    py scripts/generate_native_gds_reference.py FOLDER OUT.json [--samples 150] [--whole STEM ...]

Requires nazca and gdstk.
"""

import argparse
import glob
import json
import os
import re
import subprocess
import sys

import gdstk

ROUTE_CALL = re.compile(r"(\s+nd\.(strt|bend|sinebend|cobra)\()(.*)(\)\.put\(.*)")
DIE_FRAME = (999, 0)
DEFAULT_XS_LAYER = "(1111, 0)"


def patch_default_xs(source, target):
    lines = []
    with open(source, encoding="utf-8") as handle:
        for line in handle:
            match = ROUTE_CALL.match(line)
            if match and "layer=" not in match.group(3) and "xs=" not in match.group(3):
                args = match.group(3)
                if "width" not in args:
                    args += ", width=WG_WIDTH"
                line = f"{match.group(1)}{args}, layer={DEFAULT_XS_LAYER}{match.group(4)}\n"
            elif match and "xs=" in match.group(3) and "width" not in match.group(3):
                line = f"{match.group(1)}{match.group(3)}, width=WG_WIDTH{match.group(4)}\n"
            lines.append(line)
    with open(target, "w", encoding="utf-8") as handle:
        handle.writelines(lines)


def route_polygons(gds_path):
    """Polygons drawn directly in the design cell and in die content cells, in design coordinates."""
    top = gdstk.read_gds(gds_path).top_level()[0]
    polygons = [p.copy() for p in top.polygons]
    for die in top.references:
        for inner in die.cell.references:
            if not inner.cell.name.endswith("_content"):
                continue
            for polygon in inner.cell.polygons:
                moved = polygon.copy()
                moved.translate(inner.origin[0] + die.origin[0], inner.origin[1] + die.origin[1])
                polygons.append(moved)
    return [p for p in polygons if (p.layer, p.datatype) != DIE_FRAME]


def whole_polygons(gds_path):
    """Every polygon of the flattened layout, die frames excluded."""
    top = gdstk.read_gds(gds_path).top_level()[0]
    return [p for p in top.copy(top.name + "_flat").flatten().polygons if (p.layer, p.datatype) != DIE_FRAME]


def sample(polygons, count):
    result = {}
    for polygon in polygons:
        key = f"{polygon.layer}/{polygon.datatype}"
        entry = result.setdefault(key, {"area": 0.0, "all": []})
        entry["area"] += polygon.area()
        entry["all"].extend(polygon.points.tolist())
    for entry in result.values():
        points = entry.pop("all")
        step = max(1, len(points) // count)
        entry["area"] = round(entry["area"], 3)
        entry["points"] = [[round(x, 4), round(y, 4)] for x, y in points[::step]]
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("folder")
    parser.add_argument("out")
    parser.add_argument("--samples", type=int, default=150)
    parser.add_argument("--whole", nargs="*", default=[], help="design stems compared as whole layouts")
    args = parser.parse_args()
    reference = {}
    for script in sorted(glob.glob(os.path.join(args.folder, "*_nazca.py"))):
        stem = os.path.basename(script)[: -len("_nazca.py")]
        fixed = os.path.join(args.folder, f"{stem}_nazcafix.py")
        patch_default_xs(script, fixed)
        subprocess.run([sys.executable, fixed], check=True, cwd=args.folder, capture_output=True)
        gds = os.path.splitext(fixed)[0] + ".gds"
        whole = stem in args.whole
        polygons = whole_polygons(gds) if whole else route_polygons(gds)
        reference[stem] = {"scope": "whole" if whole else "routes", "layers": sample(polygons, args.samples)}
        print(stem, {k: len(v["points"]) for k, v in reference[stem]["layers"].items()})
    with open(args.out, "w", encoding="utf-8") as handle:
        json.dump(reference, handle, indent=0, sort_keys=True)


if __name__ == "__main__":
    main()
