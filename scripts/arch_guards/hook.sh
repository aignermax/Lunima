#!/bin/sh
# Edit-time launcher for run_guards.py (Claude Code and Codex PostToolUse on Linux/macOS,
# Claude Code on Windows through Git Bash). Exit 2 comes only from a guard violation;
# a missing runner or Python is reported on stderr with exit 1, a non-blocking hook error.
runner="$(dirname "$0")/run_guards.py"
if [ ! -f "$runner" ]; then
    echo "Lunima architecture guards skipped: $runner not found" >&2
    exit 1
fi
# Probe by running, not by `command -v`: on Windows `python3` is often the Microsoft Store
# stub, which is on PATH but cannot run scripts.
for py in python3 python py; do
    if "$py" -c 'import sys; sys.exit(sys.version_info < (3, 6))' </dev/null >/dev/null 2>&1; then
        exec "$py" "$runner" --hook "$@"
    fi
done
echo "Lunima architecture guards skipped: no Python 3.6+ on PATH (tried python3, python, py)" >&2
exit 1
