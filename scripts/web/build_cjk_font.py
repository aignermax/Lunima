#!/usr/bin/env python3
"""Builds the web app's CJK fallback font: Noto Sans CJK cut down to the UI's own characters.

The browser has no system fonts, and the UI font (Inter) has no Japanese or Chinese glyphs, so
the ja and zh-Hans translations would render as boxes. A full Noto Sans CJK face is about 16 MB;
the ~1,500 characters the translations use fit in well under 1 MB.

Run it again after translations gain new characters (the CjkWebFontCoverageTests guard fails
until you do):

    python3 -m venv /tmp/fontenv && /tmp/fontenv/bin/pip install fonttools
    /tmp/fontenv/bin/python scripts/web/build_cjk_font.py --source /path/to/NotoSansCJK-Regular.ttc

Noto Sans CJK is under the SIL Open Font License 1.1; the license travels with the subset.
"""
from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
I18N_DIR = REPO / "CAP.Avalonia" / "Assets" / "i18n"
LANGUAGE_NAMES = REPO / "CAP.Avalonia" / "Services" / "Localization" / "SupportedLanguage.cs"
OUTPUT = REPO / "CAP.Browser" / "Assets" / "Fonts" / "NotoSansCJKjp-Lunima.otf"
LICENSE = OUTPUT.with_name("NotoSansCJK-LICENSE.txt")
# Radicals, CJK punctuation, kana, ideographs, compatibility and fullwidth forms, extension planes.
CJK_RANGES = ((0x2E80, 0x9FFF), (0xF900, 0xFAFF), (0xFE30, 0xFE4F), (0xFF00, 0xFFEF), (0x20000, 0x3134F))
JAPANESE_FACE_IN_COLLECTION = 0
COPYRIGHT_NAME_ID = 0


def ui_characters() -> set[str]:
    """Every CJK character the UI can show: translations and the language picker's names."""
    texts = []
    for strings in sorted(I18N_DIR.glob("strings-*.json")):
        texts.extend(json.loads(strings.read_text(encoding="utf-8")).values())
    texts.append(LANGUAGE_NAMES.read_text(encoding="utf-8"))
    return {char for text in texts for char in text if is_cjk(ord(char))}


def is_cjk(code_point: int) -> bool:
    return any(first <= code_point <= last for first, last in CJK_RANGES)


def build(source: Path, face: int) -> None:
    from fontTools import subset
    from fontTools.ttLib import TTFont

    chars = ui_characters()
    # The source timestamp, not the build time: rebuilding with unchanged strings changes no byte.
    font = TTFont(source, fontNumber=face, recalcTimestamp=False)
    options = subset.Options()
    options.hinting = False
    options.desubroutinize = True
    options.name_IDs = ["*"]
    subsetter = subset.Subsetter(options)
    subsetter.populate(unicodes=sorted(ord(char) for char in chars))
    subsetter.subset(font)
    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    font.save(OUTPUT)
    copyright_notice = font["name"].getDebugName(COPYRIGHT_NAME_ID) or ""
    LICENSE.write_text(license_text(copyright_notice), encoding="utf-8")
    print(f"{OUTPUT.relative_to(REPO)}: {len(chars)} characters, {OUTPUT.stat().st_size // 1024} KiB")


def license_text(copyright_notice: str) -> str:
    template = (Path(__file__).with_name("OFL-1.1.txt")).read_text(encoding="utf-8")
    header = (
        "NotoSansCJKjp-Lunima.otf is a subset of Noto Sans CJK JP Regular "
        "(https://github.com/notofonts/noto-cjk), cut down to the characters of Lunima's UI "
        "by scripts/web/build_cjk_font.py.\n\n"
    )
    return header + copyright_notice + "\n\n" + template


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--source", type=Path, required=True, help="NotoSansCJK-Regular.ttc or NotoSansCJKjp-Regular.otf")
    parser.add_argument("--face", type=int, default=JAPANESE_FACE_IN_COLLECTION,
                        help="face index inside a .ttc (0 = JP)")
    args = parser.parse_args(argv)
    build(args.source, args.face)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
