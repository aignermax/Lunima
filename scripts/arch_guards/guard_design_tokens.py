"""Mirror of DesignTokenGuardTests: no new hard-coded hex colors or sub-11 font sizes in views.

Counts are compared against the test's own ratchet, UnitTests/Architecture/DesignTokenBaseline.json.
"""
import json
import re

from .common import Finding, SetupError, is_build_output

NAME = "design-tokens"
AUTHORITY = "UnitTests/Architecture/DesignTokenGuardTests.cs (fails the xUnit check)"
BASELINE_FILE = "UnitTests/Architecture/DesignTokenBaseline.json"

_HEX = re.compile(r'"#[0-9A-Fa-f]{3,8}"')
_SMALL_FONT = re.compile(r'FontSize="(?:[0-9]|10)(?:\.[0-9]+)?"')


def baseline(repo):
    def load():
        try:
            data = json.loads(repo.read_text(BASELINE_FILE))
        except ValueError as error:
            raise SetupError("cannot parse %s: %s" % (BASELINE_FILE, error))
        return dict((path, (int(v.get("HexColors", 0)), int(v.get("SmallFonts", 0)))) for path, v in data.items())
    return repo.cached("design-tokens", load)


def check(source, repo):
    path = source.path
    if not (path.endswith(".axaml") and path.startswith("CAP.Avalonia/")) \
            or path.startswith("CAP.Avalonia/Styles/") or is_build_output(path):
        return []
    allowed_hex, allowed_small = baseline(repo).get(path, (0, 0))
    findings = []
    for pattern, allowed, advice in (
            (_HEX, allowed_hex, "hard-coded hex color; use a Brush.* token from CAP.Avalonia/Styles"),
            (_SMALL_FONT, allowed_small, "font size below 11; use a FontSize.* token or a TextBlock class")):
        hits = [(n, m.group(0)) for n, line in enumerate(source.text.splitlines(), 1)
                for m in pattern.finditer(line)]
        if len(hits) > allowed:
            for number, literal in hits:
                findings.append(Finding(NAME, number, "%s %s (this file may have %d)." % (literal, advice, allowed),
                                        AUTHORITY))
    return findings
