"""Shared fixtures for the architecture-guard tests: a copied repository with the real rule sources."""
import json
import os
import pathlib
import shutil
import subprocess
import sys
import tempfile
import unittest

SCRIPTS = pathlib.Path(__file__).resolve().parents[1]
ROOT = SCRIPTS.parent
if str(SCRIPTS) not in sys.path:
    sys.path.append(str(SCRIPTS))

from arch_guards import run_guards  # noqa: E402
from arch_guards.common import SourceFile  # noqa: E402

# Files a copied repository needs so the runner reads the same rule sources as the real one.
RULE_SOURCES = (
    "Tools/Lunima.ArchitectureAnalyzers",
    "UnitTests/Architecture/CrossPlatformProcessLaunchTests.cs",
    "UnitTests/Architecture/VerticalSliceConventionTests.cs",
    "UnitTests/Architecture/DesignTokenBaseline.json",
    "scripts/check_source_size.py",
    "scripts/source_size_policy.json",
    "scripts/arch_guards",
    ".githooks/pre-commit",
    ".claude/settings.json",
    ".codex/hooks.json",
)
VIOLATION = "using Avalonia.Media;\nnamespace CAP_Core.Analysis;\npublic class Widget { }\n"
CLEAN = "using System.Linq;\nnamespace CAP_Core.Analysis;\npublic class Widget { }\n"
WIDGET = "Connect-A-Pic-Core/Analysis/Widget.cs"


def source(path, text):
    return SourceFile(path, text.encode("utf-8"))


def copy_rule_sources(target_root):
    for relative in RULE_SOURCES:
        source_path, target = ROOT / relative, target_root / relative
        target.parent.mkdir(parents=True, exist_ok=True)
        if source_path.is_dir():
            shutil.copytree(str(source_path), str(target), ignore=shutil.ignore_patterns("__pycache__", "bin", "obj"))
        else:
            shutil.copy2(str(source_path), str(target))  # Keeps the hook's exec bit.


def clean_environment(env=None):
    environment = dict(os.environ)
    for key in ("LUNIMA_ARCH_HOOKS", "LUNIMA_ARCH_GUARDS_DELEGATED"):
        environment.pop(key, None)
    environment.update(env or {})
    return environment


def write_event(path):
    return {"tool_name": "Write", "tool_input": {"file_path": str(path)}}


class GuardCase(unittest.TestCase):
    """Runs one guard against the real repository's rule sources."""
    guard = None

    @classmethod
    def setUpClass(cls):
        cls.repo = run_guards.Repo(ROOT)

    def findings(self, path, text):
        found = self.guard.check(source(path, text), self.repo)
        for finding in found:
            self.assertEqual(self.guard.NAME, finding.guard)
            self.assertTrue(finding.authority)
        return found

    def assertBlocked(self, path, text, count=1):
        found = self.findings(path, text)
        self.assertEqual(count, len(found), found)
        return found

    def assertClean(self, path, text):
        self.assertEqual([], self.findings(path, text))


class CopiedRepoCase(unittest.TestCase):
    """A temporary copy of the repository's rule sources with the runner and hook launchers."""

    def setUp(self):
        temp = tempfile.TemporaryDirectory(prefix="lunima-arch-")
        self.addCleanup(temp.cleanup)
        self.repo = pathlib.Path(temp.name)
        copy_rule_sources(self.repo)
        self.runner = self.repo / "scripts/arch_guards/run_guards.py"
        self.widget = self.repo / WIDGET
        self.widget.parent.mkdir(parents=True)

    def run_runner(self, args, event=None, env=None, runner=None, cwd=None):
        data = event if isinstance(event, str) else json.dumps(event) if event is not None else ""
        return subprocess.run([sys.executable, str(runner or self.runner)] + args, input=data.encode("utf-8"),
                              stdout=subprocess.PIPE, stderr=subprocess.PIPE, cwd=str(cwd or self.repo),
                              env=clean_environment(env))

    def configured_command(self, config, key):
        data = json.loads((ROOT / config).read_text(encoding="utf-8"))
        return data["hooks"]["PostToolUse"][0]["hooks"][0][key]

    def git(self, *args, cwd=None):
        return subprocess.run(["git"] + list(args), cwd=str(cwd or self.repo), stdout=subprocess.PIPE,
                              stderr=subprocess.PIPE)

    def commit_all(self, message="rules"):
        self.git("init", "--quiet")
        self.git("config", "user.email", "test@example.invalid")
        self.git("config", "user.name", "Arch Guard Test")
        self.git("config", "core.autocrlf", "false")
        self.git("add", ".")
        committed = self.git("commit", "--quiet", "-m", message)
        self.assertEqual(0, committed.returncode, committed.stderr)
