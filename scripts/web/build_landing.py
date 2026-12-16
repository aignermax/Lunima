#!/usr/bin/env python3
"""Render the landing page of lunima.org in every language from one template.

Sources (all in ``docs/_i18n/``, which Jekyll does not publish):

* ``landing.template.html`` - the page; ``{{key}}`` is a text, ``{{@name}}`` a generated value
* ``landing.<lang>.json``   - the texts of one language, same keys in every language
* ``site.json``             - the release version shown as the static fallback

Output: ``docs/index.html`` (English, the default) and ``docs/<lang>/index.html``.

Usage::

    python3 scripts/web/build_landing.py                    # regenerate every page
    python3 scripts/web/build_landing.py --check            # fail if a key is missing or a page is stale
    python3 scripts/web/build_landing.py --version 0.27.0   # release: set the version, regenerate

On Windows run it with ``py -I``. Exit code: 0 success, 1 check failed or invalid sources.
"""
from __future__ import annotations

import argparse
import json
import re
import sys
from dataclasses import dataclass
from pathlib import Path
from typing import Dict, List, Optional, Sequence

ROOT = Path(__file__).resolve().parents[2]
SITE_URL = "https://lunima.org/"
GENERATOR = "scripts/web/build_landing.py"
PLACEHOLDER = re.compile(r"\{\{(@?[\w.]+)\}\}")
VERSION = re.compile(r"^\d+\.\d+\.\d+$")
# Keys the generator itself reads; every other key must appear in the template.
GENERATED_PREFIXES = ("js.", "lang.")


@dataclass(frozen=True)
class Language:
    """One published language: its BCP 47 tag, folder under docs/ and Open Graph locale."""

    code: str
    folder: str
    og_locale: str
    short: str


LANGUAGES = (
    Language("en", "", "en_US", "EN"),
    Language("de", "de", "de_DE", "DE"),
    Language("es", "es", "es_ES", "ES"),
    Language("ja", "ja", "ja_JP", "JA"),
    Language("zh-Hans", "zh-Hans", "zh_CN", "ZH"),
)
DEFAULT = LANGUAGES[0]

GLOBE = ('<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.4" aria-hidden="true">'
         '<circle cx="8" cy="8" r="6.3"/><path d="M1.9 8h12.2M8 1.7c-3.3 3.6-3.3 9 0 12.6M8 1.7c3.3 3.6 3.3 9 0 12.6"/></svg>')


@dataclass(frozen=True)
class Sources:
    """Everything a page is rendered from."""

    template: str
    texts: Dict[str, Dict[str, str]]
    version: str


def i18n_dir(root: Path) -> Path:
    return root / "docs" / "_i18n"


def page_path(root: Path, language: Language) -> Path:
    """Where the page of ``language`` is published (relative to the site: ``<folder>/index.html``)."""
    docs = root / "docs"
    return docs / language.folder / "index.html" if language.folder else docs / "index.html"


def _read(path: Path) -> str:
    # utf-8-sig: editors on Windows may save the JSON sources with a byte-order mark.
    return path.read_text(encoding="utf-8-sig").replace("\r\n", "\n")


def load_sources(root: Path = ROOT) -> Sources:
    """Read the template, every language's texts and the version from ``docs/_i18n``."""
    directory = i18n_dir(root)
    texts = {}
    for language in LANGUAGES:
        path = directory / f"landing.{language.code}.json"
        texts[language.code] = json.loads(_read(path)) if path.is_file() else {}
    version = json.loads(_read(directory / "site.json"))["version"]
    return Sources(_read(directory / "landing.template.html"), texts, version)


def validate(sources: Sources) -> List[str]:
    """Problems that would make a page wrong: missing, extra, unused or unsafe texts."""
    problems = []
    if not VERSION.match(str(sources.version)):
        problems.append(f"site.json: version '{sources.version}' is not X.Y.Z")
    reference = sources.texts[DEFAULT.code]
    if not reference:
        return problems + [f"landing.{DEFAULT.code}.json: missing or empty"]
    for language in LANGUAGES:
        texts = sources.texts[language.code]
        name = f"landing.{language.code}.json"
        problems += [f"{name}: missing key '{key}'" for key in reference if key not in texts]
        problems += [f"{name}: key '{key}' is not in landing.{DEFAULT.code}.json" for key in texts if key not in reference]
        for key, value in texts.items():
            if not isinstance(value, str) or not value.strip():
                problems.append(f"{name}: '{key}' must be a non-empty string")
            elif '"' in value:
                problems.append(f"{name}: '{key}' contains a straight double quote; use “ ” or single quotes in HTML")
    used = {key for key in PLACEHOLDER.findall(sources.template) if not key.startswith("@")}
    for value in reference.values():
        used.update(key for key in PLACEHOLDER.findall(str(value)) if not key.startswith("@"))
    problems += [f"template: '{{{{{key}}}}}' has no text" for key in sorted(used - reference.keys())]
    problems += [f"landing.{DEFAULT.code}.json: '{key}' is not used by the template"
                 for key in reference if key not in used and not key.startswith(GENERATED_PREFIXES)]
    return problems


def _url(language: Language) -> str:
    return SITE_URL + (language.folder + "/" if language.folder else "")


def _href(source: Language, target: Language) -> str:
    root = "../" if source.folder else ""
    path = root + (target.folder + "/" if target.folder else "")
    return path or "./"


def _alternates() -> str:
    lines = [f'<link rel="alternate" hreflang="{language.code}" href="{_url(language)}">' for language in LANGUAGES]
    lines.append(f'<link rel="alternate" hreflang="x-default" href="{_url(DEFAULT)}">')
    return "\n".join(lines)


def _og_alternates(current: Language) -> str:
    return "\n".join(f'<meta property="og:locale:alternate" content="{language.og_locale}">'
                     for language in LANGUAGES if language != current)


def _switcher(current: Language, texts: Dict[str, Dict[str, str]]) -> str:
    label = texts[current.code]["lang.label"]
    items = []
    for language in LANGUAGES:
        current_mark = ' aria-current="page"' if language == current else ""
        items.append(f'          <li><a href="{_href(current, language)}" hreflang="{language.code}" '
                     f'lang="{language.code}"{current_mark}>{texts[language.code]["lang.name"]}</a></li>')
    return "\n".join([
        '      <details class="lang" data-lang-menu>',
        f'        <summary title="{label}" aria-label="{label}: {texts[current.code]["lang.name"]}">'
        f'{GLOBE}<span>{current.short}</span></summary>',
        '        <ul class="lang-list">',
        *items,
        "        </ul>",
        "      </details>",
    ])


def _json_for_script(data: Dict[str, object]) -> str:
    return json.dumps(data, ensure_ascii=False, sort_keys=True).replace("</", "<\\/")


def _hint(current: Language, texts: Dict[str, Dict[str, str]]) -> str:
    """The English page's offer of another language, filled in by docs/site/lang.js."""
    if current != DEFAULT:
        return ""
    hints = {}
    for language in LANGUAGES[1:]:
        own = texts[language.code]
        hints[language.code] = {"text": own["lang.hint"], "link": own["lang.hint_link"],
                                "dismiss": own["lang.hint_dismiss"], "label": own["lang.label"],
                                "href": _href(current, language)}
    return "\n".join([
        '<div class="lang-hint" id="lang-hint" role="region" hidden>',
        '  <div class="wrap lang-hint-row"><span data-hint-text></span><a data-hint-link href="./"></a>'
        '<button class="lang-hint-close" type="button" data-hint-dismiss>×</button></div>',
        "</div>",
        f'<script type="application/json" id="lang-hints">{_json_for_script(hints)}</script>',
    ])


def render(sources: Sources, language: Language) -> str:
    """The complete page of ``language``."""
    texts = sources.texts[language.code]
    generated = {
        "@lang": language.code,
        "@root": "../" if language.folder else "",
        "@version": sources.version,
        "@url": _url(language),
        "@og_locale": language.og_locale,
        "@og_locale_alternates": _og_alternates(language),
        "@alternates": _alternates(),
        "@language_switcher": _switcher(language, sources.texts),
        "@language_hint": _hint(language, sources.texts),
        "@js_strings": _json_for_script({key: value for key, value in texts.items() if key.startswith("js.")}),
        "@generated_notice": (f"Generated by {GENERATOR} from docs/_i18n/landing.template.html and "
                              f"landing.{language.code}.json. Edit those and run the script, not this file."),
    }
    page = PLACEHOLDER.sub(lambda match: texts.get(match.group(1), match.group(0)), sources.template)
    page = PLACEHOLDER.sub(lambda match: generated.get(match.group(1), match.group(0)), page)
    leftover = sorted(set(PLACEHOLDER.findall(page)))
    if leftover:
        raise ValueError(f"{language.code}: unresolved placeholders {leftover}")
    return page


def render_all(sources: Sources, root: Path = ROOT) -> Dict[Path, str]:
    """Every page, keyed by the file it belongs in."""
    return {page_path(root, language): render(sources, language) for language in LANGUAGES}


def stale_pages(sources: Sources, root: Path = ROOT) -> List[str]:
    """Pages on disk that differ from what the sources produce."""
    stale = []
    for path, page in render_all(sources, root).items():
        if not path.is_file() or _read(path) != page:
            stale.append(path.relative_to(root).as_posix())
    return stale


def set_version(version: str, root: Path = ROOT) -> None:
    """Record the released version; the next render puts it on every page."""
    if not VERSION.match(version):
        raise ValueError(f"version '{version}' is not X.Y.Z")
    path = i18n_dir(root) / "site.json"
    data = json.loads(_read(path))
    data["version"] = version
    path.write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8", newline="\n")


def main(argv: Optional[Sequence[str]] = None, root: Path = ROOT) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--check", action="store_true", help="only verify texts and generated pages")
    parser.add_argument("--version", help="set the release version (X.Y.Z) before rendering")
    args = parser.parse_args(argv)
    if args.version:
        set_version(args.version, root)
    sources = load_sources(root)
    problems = validate(sources)
    if problems:
        print("\n".join(problems), file=sys.stderr)
        return 1
    if args.check:
        stale = stale_pages(sources, root)
        for path in stale:
            print(f"{path} is stale: run python3 {GENERATOR}", file=sys.stderr)
        return 1 if stale else 0
    for path, page in render_all(sources, root).items():
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(page, encoding="utf-8", newline="\n")
        print(f"wrote {path.relative_to(root).as_posix()}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
