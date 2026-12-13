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

sys.path.append(os.path.dirname(os.path.dirname(os.path.realpath(__file__))))

from arch_guards import (checkouts, guard_design_tokens, guard_layer_imports,  # noqa: E402
                         guard_namespace_ownership, guard_process_launch, guard_service_locator,
                         guard_source_size, guard_tmp_paths, guard_vertical_slice)
from arch_guards.common import SetupError, SourceFile  # noqa: E402,F401  (SetupError: re-exported)
from arch_guards.repo import IndexRepo, Repo  # noqa: E402,F401  (re-exported for the tests)

GUARDS = (guard_namespace_ownership, guard_layer_imports, guard_service_locator, guard_process_launch,
          guard_vertical_slice, guard_design_tokens, guard_tmp_paths, guard_source_size)
ROOT = pathlib.Path(os.path.realpath(__file__)).parents[2]
BLOCK = 2
GUARDED_SUFFIXES = (".cs", ".axaml")  # Every guard except source-size reads only these.
BYPASS_VALUES = ("0", "off", "false", "no", "skip")
_PATCH_FILE = re.compile(r"^\*\*\* (?:Add File|Update File|Move to): (.+?)\s*$", re.M)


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
    """Repository-relative POSIX path, or None for files outside this checkout.

    Both sides go through realpath, so symlinks, junctions, mapped/subst drives, 8.3 short
    names (RUNNER~1) and /var -> /private/var still resolve to the same checkout.
    """
    candidate = path if os.path.isabs(path) else os.path.join(base, path)
    try:
        rel = os.path.relpath(os.path.realpath(candidate), os.path.realpath(str(ROOT)))
    except ValueError:  # Another drive on Windows.
        return None
    if rel == os.curdir or rel == os.pardir or rel.startswith(os.pardir + os.sep) or os.path.isabs(rel):
        return None
    return rel.replace(os.sep, "/")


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
    # Codex puts the apply_patch text in tool_input.command (a string or an argv list).
    command = tool_input.get("command")
    for text in (command if isinstance(command, list) else [command]):
        if isinstance(text, str) and "*** Begin Patch" in text:
            paths.extend(_PATCH_FILE.findall(text))
    return paths


def read_disk(paths, base, notes=None):
    sources = []
    for path in paths:
        rel = relative(path, base)
        if rel is None:
            if notes is not None:
                notes.append("not checked, outside this checkout (%s): %s" % (ROOT, path))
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


def wanted(path, skip):
    """Only read blobs some guard looks at; the size guard alone needs every source file."""
    if path.endswith(GUARDED_SUFFIXES):
        return True
    return guard_source_size.NAME not in skip


def staged_sources(skip):
    paths = git_paths("diff", "--cached", "--name-only", "--diff-filter=ACMR", "-z")
    return [SourceFile(path, git("show", ":" + path)) for path in paths if wanted(path, skip)]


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


def disk_sources(paths, base, notes):
    """Files of this checkout to check here, plus the files other checkouts must check."""
    own, foreign, unplaced = checkouts.split(paths, base, ROOT)
    for path in unplaced:
        notes.append("not checked, outside this checkout (%s): %s" % (ROOT, path))
    return read_disk(own, base, notes), Repo(ROOT), foreign


def collect(args, notes):
    """Return (sources to check here, where their rules come from, {other checkout: paths})."""
    if args.hook:
        raw = sys.stdin.buffer.read().decode("utf-8", errors="replace")
        event = json.loads(raw) if raw.strip() else {}
        base = event.get("cwd") or os.getcwd()
        return disk_sources(hook_paths(event), base, notes)
    if args.staged:
        return staged_sources(set(args.skip)), IndexRepo(ROOT), {}
    if args.all:
        return read_disk(git_paths("ls-files", "-z"), ROOT), Repo(ROOT), {}
    return disk_sources(args.paths, os.getcwd(), notes)


def delegate_all(foreign, skip):
    """Let every other checkout's own runner judge its files; return (blocked, files checked)."""
    blocked, checked = False, 0
    for root in sorted(foreign):
        try:
            code = checkouts.delegate(root, foreign[root], sys.stderr, skip)
        except Exception as error:  # Fail open, like every other setup problem.
            sys.stderr.write("Lunima architecture guards: %s not checked (internal error: %r).\n" % (root, error))
            continue
        if code is not None:
            blocked = blocked or code == BLOCK
            checked += len(foreign[root])
    return blocked, checked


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
        dropped = []
        sources, repo, foreign = collect(args, dropped)
        findings, notes = run(repo, sources, skip=set(args.skip))
        notes = dropped + notes
    except Exception as error:  # Fail open on malformed events, git or I/O problems.
        sys.stderr.write("Lunima architecture guards skipped (internal error: %r).\n" % (error,))
        return 0
    for note in notes:
        sys.stderr.write("Lunima architecture guards: %s\n" % note)
    blocked, delegated = delegate_all(foreign, args.skip)
    if findings:
        report(findings, sys.stderr)
    if findings or blocked:
        return BLOCK
    if not args.hook:
        print("Lunima architecture guards passed: %d file(s) checked." % (len(sources) + delegated))
    return 0


if __name__ == "__main__":
    sys.exit(main())
