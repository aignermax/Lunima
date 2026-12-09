#!/usr/bin/env python3
"""Run Lunima's local architecture guards on edited, staged or listed files.

Modes:
  --hook          read a Claude Code or Codex PostToolUse event from stdin
  --staged        check the staged blobs (pre-commit)
  --all           check every tracked file (CI / baseline verification)
  PATH ...        check these files from disk

Exit 2 = a guard found a violation (blocks the edit/commit; the message goes to stderr).
Exit 0 = clean, bypassed, or the guards could not run (fail open; reason on stderr).
CI stays authoritative: every message names the analyzer rule or test it mirrors.
Bypass in an emergency with LUNIMA_ARCH_HOOKS=0 (or `git commit --no-verify`).
"""
import argparse
import json
import os
import pathlib
import re
import subprocess
import sys

sys.path.append(str(pathlib.Path(__file__).resolve().parents[1]))

from arch_guards import (guard_design_tokens, guard_layer_imports, guard_namespace_ownership,  # noqa: E402
                         guard_process_launch, guard_service_locator, guard_source_size,
                         guard_tmp_paths, guard_vertical_slice, inventory)
from arch_guards.common import SetupError, SourceFile  # noqa: E402

GUARDS = (guard_namespace_ownership, guard_layer_imports, guard_service_locator, guard_process_launch,
          guard_vertical_slice, guard_design_tokens, guard_tmp_paths, guard_source_size)
ROOT = pathlib.Path(__file__).resolve().parents[2]
BLOCK = 2
BYPASS_VALUES = ("0", "off", "false", "no", "skip")
_PATCH_FILE = re.compile(r"^\*\*\* (?:Add File|Update File|Move to): (.+?)\s*$", re.M)


class Repo(object):
    """Repository root plus lazily loaded, cached rule sources."""

    def __init__(self, root):
        self.root = pathlib.Path(root)
        self._cache = {}

    def cached(self, key, loader):
        if key not in self._cache:
            self._cache[key] = loader()
        return self._cache[key]

    def read_text(self, relative):
        try:
            return (self.root / relative).read_text(encoding="utf-8-sig")
        except (OSError, UnicodeError) as error:
            raise SetupError("cannot read %s: %s" % (relative, error))

    def inventory(self):
        def load():
            try:
                return inventory.load(self.root)
            except inventory.InventoryError as error:
                raise SetupError(str(error))
        return self.cached("inventory", load)


def run(repo, sources, skip=()):
    """Return (findings by path, setup notes)."""
    findings, notes = {}, []
    for source in sources:
        for guard in GUARDS:
            if guard.NAME in skip:
                continue
            try:
                found = guard.check(source, repo)
            except SetupError as error:
                note = "%s skipped: %s" % (guard.NAME, error)
                if note not in notes:
                    notes.append(note)
                continue
            except Exception as error:  # Fail open: a guard bug must never block work.
                notes.append("%s skipped on %s (internal error: %r)" % (guard.NAME, source.path, error))
                continue
            if found:
                findings.setdefault(source.path, []).extend(found)
    return findings, notes


def report(findings, stream):
    stream.write("Lunima architecture guard: this change breaks a rule that the build/CI enforces.\n")
    for path in sorted(findings):
        stream.write("\n%s\n" % path)
        for finding in sorted(findings[path], key=lambda f: (f.line, f.guard)):
            where = ("line %d: " % finding.line) if finding.line else ""
            stream.write("  - [%s] %s%s\n" % (finding.guard, where, finding.message))
            stream.write("    Enforced by: %s\n" % finding.authority)
    stream.write("\nFix the code, not the guard. The guards mirror the analyzer/tests named above, which stay "
                 "authoritative in CI. See CONTRIBUTING.md 'Local architecture hooks'.\n")


def relative(path, base):
    """Repository-relative POSIX path, or None for files outside this repository."""
    candidate = pathlib.Path(path)
    if not candidate.is_absolute():
        candidate = pathlib.Path(base) / candidate
    try:
        resolved = pathlib.Path(os.path.normcase(os.path.abspath(str(candidate))))
        root = pathlib.Path(os.path.normcase(os.path.abspath(str(ROOT))))
        rel = resolved.relative_to(root)
    except ValueError:
        return None
    # normcase lowercases on Windows; recover the on-disk spelling from the original path.
    original = pathlib.Path(os.path.abspath(str(candidate)))
    parts = original.parts[-len(rel.parts):] if rel.parts else ()
    return "/".join(parts) or None


def _strings(value):
    if isinstance(value, str):
        yield value
    elif isinstance(value, dict):
        for item in value.values():
            for text in _strings(item):
                yield text
    elif isinstance(value, list):
        for item in value:
            for text in _strings(item):
                yield text


def hook_paths(event):
    """Edited file paths from a Claude Code (Write/Edit/MultiEdit) or Codex (apply_patch) event."""
    if event.get("tool_target_is_remote") is True:
        return []  # Codex: the edited files live on another filesystem.
    tool_input = event.get("tool_input") or {}
    if not isinstance(tool_input, dict):
        tool_input = {"command": tool_input}
    paths = []
    for key in ("file_path", "notebook_path"):
        if isinstance(tool_input.get(key), str):
            paths.append(tool_input[key])
    for text in _strings(tool_input):
        if "*** Begin Patch" in text:
            paths.extend(_PATCH_FILE.findall(text))
    return paths


def read_disk(paths, base):
    sources = []
    for path in paths:
        rel = relative(path, base)
        if rel is None:
            continue
        file = ROOT / rel
        if file.is_file():
            sources.append(SourceFile(rel, file.read_bytes()))
    return sources


def git(*args):
    return subprocess.run(["git", "-C", str(ROOT)] + list(args), check=True,
                          stdout=subprocess.PIPE, stderr=subprocess.PIPE).stdout


def git_paths(*args):
    return [p.decode("utf-8") for p in git(*args).split(b"\0") if p]


def staged_sources():
    paths = git_paths("diff", "--cached", "--name-only", "--diff-filter=ACMR", "-z")
    return [SourceFile(path, git("show", ":" + path)) for path in paths]


class UsageError(Exception):
    """Bad command-line arguments: a setup problem, so it must not look like a block (exit 2)."""


class _Parser(argparse.ArgumentParser):
    def error(self, message):
        raise UsageError(message)


def parse_args(argv):
    parser = _Parser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--hook", nargs="?", const="auto", choices=("auto", "claude", "codex"),
                      help="read a PostToolUse event from stdin")
    mode.add_argument("--staged", action="store_true", help="check staged blobs")
    mode.add_argument("--all", action="store_true", help="check every tracked file")
    parser.add_argument("--skip", action="append", default=[], metavar="GUARD", help="skip a guard by name")
    parser.add_argument("paths", nargs="*", help="files to check")
    return parser.parse_args(argv)


def collect(args):
    if args.hook:
        raw = sys.stdin.buffer.read().decode("utf-8", errors="replace")
        event = json.loads(raw) if raw.strip() else {}
        base = event.get("cwd") or os.getcwd()
        return read_disk(hook_paths(event), base)
    if args.staged:
        return staged_sources()
    if args.all:
        return read_disk(git_paths("ls-files", "-z"), ROOT)
    return read_disk(args.paths, os.getcwd())


def main(argv=None):
    for stream in (sys.stdout, sys.stderr):
        if hasattr(stream, "reconfigure"):
            stream.reconfigure(encoding="utf-8", errors="replace")
    if os.environ.get("LUNIMA_ARCH_HOOKS", "").strip().lower() in BYPASS_VALUES:
        sys.stderr.write("Lunima architecture guards bypassed (LUNIMA_ARCH_HOOKS).\n")
        return 0
    try:
        args = parse_args(argv)
    except UsageError as error:
        sys.stderr.write("Lunima architecture guards: %s\n" % error)
        return 1
    try:
        sources = collect(args)
        findings, notes = run(Repo(ROOT), sources, skip=set(args.skip))
    except Exception as error:  # Fail open on malformed events, git or I/O problems.
        sys.stderr.write("Lunima architecture guards skipped (internal error: %r).\n" % (error,))
        return 0
    for note in notes:
        sys.stderr.write("Lunima architecture guards: %s\n" % note)
    if findings:
        report(findings, sys.stderr)
        return BLOCK
    if not args.hook:
        print("Lunima architecture guards passed: %d file(s) checked." % len(sources))
    return 0


if __name__ == "__main__":
    sys.exit(main())
