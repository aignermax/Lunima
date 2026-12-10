"""Route each edited file to the checkout it belongs to.

The hook command starts the runner of the checkout Claude Code or Codex was launched in, but
agents edit files in other worktrees too (nested under .claude/worktrees/ or siblings). Those
files are judged by their own checkout's runner and rules, never silently skipped.
"""
import os
import subprocess
import sys

RUNNER = os.path.join("scripts", "arch_guards", "run_guards.py")
# Set for a delegated run, so a runner never hands files on a second time.
DELEGATED = "LUNIMA_ARCH_GUARDS_DELEGATED"
TIMEOUT_SECONDS = 25


def _key(path):
    return os.path.normcase(os.path.realpath(path))


def checkout_of(path, home):
    """The checkout holding `path`: the nearest ancestor that has a .git entry or is `home`.

    A linked worktree has a .git file, the main checkout a .git directory. Returns None when
    no ancestor qualifies (the file is outside every checkout).
    """
    home_key = _key(home)
    current = os.path.dirname(os.path.realpath(path))
    while True:
        if os.path.normcase(current) == home_key or os.path.exists(os.path.join(current, ".git")):
            return current
        parent = os.path.dirname(current)
        if parent == current:
            return None
        current = parent


def split(paths, base, home):
    """Partition paths into (home paths, {foreign checkout: absolute paths}, unplaced paths)."""
    own, foreign, unplaced = [], {}, []
    delegated = os.environ.get(DELEGATED) == "1"
    for path in paths:
        absolute = path if os.path.isabs(path) else os.path.join(base, path)
        root = checkout_of(absolute, home)
        if root is not None and _key(root) == _key(home):
            own.append(path)
        elif root is None or delegated:
            unplaced.append(path)
        else:
            foreign.setdefault(root, []).append(os.path.realpath(absolute))
    return own, foreign, unplaced


def delegate(root, paths, stream, skip=()):
    """Run `root`'s own runner on `paths`; return its exit code (0 when it has no guards).

    Its messages are copied to `stream`; its stdout summary is dropped (hooks report on stderr).
    """
    runner = os.path.join(root, RUNNER)
    if not os.path.isfile(runner):
        stream.write("Lunima architecture guards: not checked, checkout %s has no architecture guards: %s\n"
                     % (root, ", ".join(paths)))
        return 0
    environment = dict(os.environ)
    environment[DELEGATED] = "1"
    options = [argument for name in skip for argument in ("--skip", name)]
    result = subprocess.run([sys.executable, runner] + options + ["--"] + paths, cwd=root, env=environment, stdin=subprocess.DEVNULL,
                            stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=TIMEOUT_SECONDS)
    stream.write(result.stderr.decode("utf-8", errors="replace").replace("\r\n", "\n"))
    if result.returncode not in (0, 2):
        stream.write("Lunima architecture guards: the runner of %s failed (exit %d); not blocking.\n"
                     % (root, result.returncode))
        return 0
    return result.returncode
