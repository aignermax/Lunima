"""The hook runner and the checked-in Claude Code, Codex and git hook commands block real violations."""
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
sys.path.append(str(SCRIPTS))

from arch_guards import run_guards  # noqa: E402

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


def make_directory_link(link, target):
    """Symlink (POSIX, or Windows with the privilege) or junction; False if the OS refuses both."""
    try:
        os.symlink(str(target), str(link), target_is_directory=True)
        return True
    except (OSError, NotImplementedError, AttributeError):
        pass
    if os.name == "nt":
        made = subprocess.run(["cmd.exe", "/C", "mklink", "/J", str(link), str(target)],
                              stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        return made.returncode == 0
    return False


class HookPayloadTests(unittest.TestCase):
    def test_claude_write_and_edit_events(self):
        self.assertEqual(["C:\\repo\\A.cs"], run_guards.hook_paths(
            {"tool_name": "Edit", "tool_input": {"file_path": "C:\\repo\\A.cs", "old_string": "x"}}))

    def test_codex_apply_patch_events(self):
        patch = ("*** Begin Patch\n*** Add File: src/New.cs\n+class N { }\n*** Update File: src/Old.cs\n"
                 "*** Move to: src/Moved.cs\n@@\n-a\n+b\n*** Delete File: src/Gone.cs\n*** End Patch\n")
        expected = ["src/New.cs", "src/Old.cs", "src/Moved.cs"]
        self.assertEqual(expected, run_guards.hook_paths({"tool_name": "apply_patch", "tool_input": {"command": patch}}))
        self.assertEqual(expected, run_guards.hook_paths({"tool_input": {"command": ["apply_patch", patch]}}))
        self.assertEqual([], run_guards.hook_paths({"tool_target_is_remote": True, "tool_input": {"command": patch}}))

    def test_unrelated_events_have_no_paths(self):
        self.assertEqual([], run_guards.hook_paths({"tool_name": "Bash", "tool_input": {"command": "ls"}}))

    def test_patch_text_inside_written_content_is_not_parsed(self):
        event = {"tool_name": "Write", "tool_input": {"file_path": "docs/patch.md",
                                                      "content": "*** Begin Patch\n*** Add File: x.cs\n"}}
        self.assertEqual(["docs/patch.md"], run_guards.hook_paths(event))

    def test_staged_mode_reads_only_guarded_blobs_when_size_is_skipped(self):
        self.assertTrue(run_guards.wanted("CAP.Avalonia/Views/A.axaml", {"source-size"}))
        self.assertFalse(run_guards.wanted("CAP-DataAccess/PDKs/big.json", {"source-size"}))
        self.assertTrue(run_guards.wanted("README.md", set()))


class EndToEndTests(unittest.TestCase):
    """Runs the real runner and hook launcher in a copied repository."""

    VIOLATION = "using Avalonia.Media;\nnamespace CAP_Core.Analysis;\npublic class Widget { }\n"
    CLEAN = "using System.Linq;\nnamespace CAP_Core.Analysis;\npublic class Widget { }\n"

    def setUp(self):
        temp = tempfile.TemporaryDirectory(prefix="lunima-arch-")
        self.addCleanup(temp.cleanup)
        self.repo = pathlib.Path(temp.name)
        for relative in RULE_SOURCES:
            source_path, target = ROOT / relative, self.repo / relative
            target.parent.mkdir(parents=True, exist_ok=True)
            if source_path.is_dir():
                shutil.copytree(str(source_path), str(target),
                                ignore=shutil.ignore_patterns("__pycache__", "bin", "obj"))
            else:
                shutil.copy2(str(source_path), str(target))  # Keeps the hook's exec bit.
        self.runner = self.repo / "scripts/arch_guards/run_guards.py"
        self.widget = self.repo / "Connect-A-Pic-Core/Analysis/Widget.cs"
        self.widget.parent.mkdir(parents=True)

    def run_runner(self, args, event=None, env=None):
        environment = dict(os.environ)
        environment.pop("LUNIMA_ARCH_HOOKS", None)
        environment.update(env or {})
        data = event if isinstance(event, str) else json.dumps(event) if event is not None else ""
        return subprocess.run([sys.executable, str(self.runner)] + args, input=data.encode("utf-8"),
                              stdout=subprocess.PIPE, stderr=subprocess.PIPE, cwd=str(self.repo), env=environment)

    def claude_event(self):
        return {"tool_name": "Write", "tool_input": {"file_path": str(self.widget)}}

    def test_claude_event_blocks_with_exit_2_and_names_the_authority(self):
        self.widget.write_text(self.VIOLATION, encoding="utf-8")
        result = self.run_runner(["--hook", "claude"], self.claude_event())
        self.assertEqual(2, result.returncode, result.stderr)
        stderr = result.stderr.decode("utf-8")
        self.assertIn("Connect-A-Pic-Core/Analysis/Widget.cs", stderr)
        self.assertIn("LUN001", stderr)

    def test_clean_edit_passes_silently(self):
        self.widget.write_text(self.CLEAN, encoding="utf-8")
        result = self.run_runner(["--hook"], self.claude_event())
        self.assertEqual((0, b""), (result.returncode, result.stderr))

    def test_codex_apply_patch_relative_to_event_cwd(self):
        self.widget.write_text(self.VIOLATION, encoding="utf-8")
        patch = "*** Begin Patch\n*** Add File: Analysis/Widget.cs\n+x\n*** End Patch\n"
        event = {"tool_name": "apply_patch", "cwd": str(self.repo / "Connect-A-Pic-Core"),
                 "tool_input": {"command": patch}}
        self.assertEqual(2, self.run_runner(["--hook", "codex"], event).returncode)

    def test_files_outside_the_repository_are_ignored(self):
        self.widget.write_text(self.VIOLATION, encoding="utf-8")
        self.assertEqual(2, self.run_runner(["--hook"], self.claude_event()).returncode)
        outside_dir = tempfile.mkdtemp(prefix="lunima-outside-")
        self.addCleanup(shutil.rmtree, outside_dir)
        outside = pathlib.Path(outside_dir) / "Connect-A-Pic-Core/Analysis/Widget.cs"
        outside.parent.mkdir(parents=True)
        outside.write_text(self.VIOLATION, encoding="utf-8")
        result = self.run_runner(["--hook"], {"tool_name": "Write", "tool_input": {"file_path": str(outside)}})
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertIn(b"outside this checkout", result.stderr)

    def test_paths_through_a_directory_link_are_checked(self):
        self.widget.write_text(self.VIOLATION, encoding="utf-8")
        holder = tempfile.mkdtemp(prefix="lunima-link-")
        self.addCleanup(shutil.rmtree, holder)
        link = pathlib.Path(holder) / "linked-checkout"
        if not make_directory_link(link, self.repo):
            self.skipTest("this OS cannot create a directory symlink or junction")
        self.addCleanup(os.rmdir if os.name == "nt" else os.unlink, str(link))
        via_link = link / "Connect-A-Pic-Core/Analysis/Widget.cs"
        result = self.run_runner(["--hook"], {"tool_name": "Write", "tool_input": {"file_path": str(via_link)}})
        self.assertEqual(2, result.returncode, result.stderr)
        # And the other way round: runner reached through the link, event path real.
        linked_runner = link / "scripts/arch_guards/run_guards.py"
        result = subprocess.run([sys.executable, str(linked_runner), "--hook"],
                                input=json.dumps(self.claude_event()).encode("utf-8"),
                                stdout=subprocess.PIPE, stderr=subprocess.PIPE, cwd=str(self.repo))
        self.assertEqual(2, result.returncode, result.stderr)

    def test_fails_open_on_bad_input_and_missing_rule_sources(self):
        self.assertEqual(0, self.run_runner(["--hook"], "{not json").returncode)
        self.widget.write_text(self.VIOLATION, encoding="utf-8")
        shutil.rmtree(str(self.repo / "Tools"))
        result = self.run_runner(["--hook"], self.claude_event())
        self.assertEqual(0, result.returncode)
        self.assertIn(b"layer-imports skipped", result.stderr)

    def test_bad_arguments_never_look_like_a_block(self):
        self.assertEqual(1, self.run_runner(["--no-such-flag"]).returncode)

    def test_environment_bypass(self):
        self.widget.write_text(self.VIOLATION, encoding="utf-8")
        self.assertEqual(2, self.run_runner(["--hook"], self.claude_event()).returncode)
        result = self.run_runner(["--hook"], self.claude_event(), env={"LUNIMA_ARCH_HOOKS": "0"})
        self.assertEqual(0, result.returncode)

    def configured_command(self, config, key):
        data = json.loads((ROOT / config).read_text(encoding="utf-8"))
        return data["hooks"]["PostToolUse"][0]["hooks"][0][key]

    def run_configured(self, argv, env=None):
        self.git("init", "--quiet")  # The commands locate the checkout with git rev-parse.
        self.widget.write_text(self.VIOLATION, encoding="utf-8")
        environment = dict(os.environ)
        environment.pop("LUNIMA_ARCH_HOOKS", None)
        environment.update(env or {})
        patch = "*** Begin Patch\n*** Add File: Connect-A-Pic-Core/Analysis/Widget.cs\n+x\n*** End Patch\n"
        event = {"tool_name": "apply_patch", "cwd": str(self.repo), "tool_input": {"command": patch}}
        return subprocess.run(argv, input=json.dumps(event).encode("utf-8"), stdout=subprocess.PIPE,
                              stderr=subprocess.PIPE, cwd=str(self.widget.parent), env=environment)

    @unittest.skipUnless(shutil.which("sh"), "POSIX sh is not available")
    def test_posix_commands_do_nothing_without_the_launcher(self):
        # An older worktree branch has no guards: that must not look like a violation (exit 2).
        (self.repo / "scripts/arch_guards/hook.sh").unlink()
        for config in (".claude/settings.json", ".codex/hooks.json"):
            result = self.run_configured(["sh", "-c", self.configured_command(config, "command")],
                                         env={"CLAUDE_PROJECT_DIR": str(self.repo)})
            self.assertEqual(0, result.returncode, (config, result.stderr))

    @unittest.skipUnless(shutil.which("sh"), "POSIX sh is not available")
    def test_claude_settings_command_blocks(self):
        command = self.configured_command(".claude/settings.json", "command")
        result = self.run_configured(["sh", "-c", command], env={"CLAUDE_PROJECT_DIR": str(self.repo)})
        self.assertEqual(2, result.returncode, result.stderr)

    @unittest.skipIf(os.name == "nt", "Codex runs `command` through $SHELL -lc on Linux/macOS")
    def test_codex_posix_command_blocks(self):
        command = self.configured_command(".codex/hooks.json", "command")
        result = self.run_configured(["sh", "-lc", command])
        self.assertEqual(2, result.returncode, result.stderr)

    @unittest.skipUnless(os.name == "nt", "Codex runs `commandWindows` on Windows")
    def test_codex_windows_command_blocks_in_cmd_and_powershell(self):
        command = self.configured_command(".codex/hooks.json", "commandWindows")
        # Codex passes cmd.exe a quoted raw command line, and appends this exit-code
        # epilogue to PowerShell -Command (codex-rs/hooks/src/engine/command_runner.rs).
        result = self.run_configured('cmd.exe /C "%s"' % command)
        self.assertEqual(2, result.returncode, result.stderr)
        epilogue = "\nif ($?) { exit 0 }\nif ($LASTEXITCODE) { exit $LASTEXITCODE }\nexit 1"
        for shell in ("pwsh", "powershell"):
            if shutil.which(shell):
                result = self.run_configured([shell, "-NoProfile", "-Command", command + epilogue])
                self.assertEqual(2, result.returncode, (shell, result.stderr))

    def git(self, *args):
        return subprocess.run(["git"] + list(args), cwd=str(self.repo), stdout=subprocess.PIPE,
                              stderr=subprocess.PIPE)

    def test_pre_commit_blocks_staged_violations(self):
        self.git("init", "--quiet")
        self.git("config", "user.email", "test@example.invalid")
        self.git("config", "user.name", "Arch Guard Test")
        self.git("config", "core.hooksPath", ".githooks")
        self.git("add", ".")
        self.assertEqual(0, self.git("commit", "--quiet", "-m", "rules").returncode)
        self.widget.write_text(self.VIOLATION, encoding="utf-8")
        self.git("add", "Connect-A-Pic-Core")
        blocked = self.git("commit", "--quiet", "-m", "must not commit")
        self.assertNotEqual(0, blocked.returncode)
        self.assertIn(b"LUN001", blocked.stderr)
        self.widget.write_text(self.CLEAN, encoding="utf-8")
        self.git("add", "Connect-A-Pic-Core")
        committed = self.git("commit", "--quiet", "-m", "clean")
        self.assertEqual(0, committed.returncode, committed.stderr)


if __name__ == "__main__":
    unittest.main()
