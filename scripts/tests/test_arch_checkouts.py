"""Guards judge an edited file by the checkout it lives in, and staged mode reads rules from the index."""
import json
import os
import pathlib
import shutil
import subprocess
import sys
import tempfile
import unittest

sys.path.append(str(pathlib.Path(__file__).resolve().parent))

from arch_test_support import (CLEAN, VIOLATION, WIDGET, CopiedRepoCase, clean_environment,  # noqa: E402
                               run_guards, write_event)

MODEL_NAMESPACES = "Tools/Lunima.ArchitectureAnalyzers/RepositoryModelNamespaces.cs"
OWNED = '        yield return new("CAP_Core.Analysis", RepositoryModules.Domain);\n'
NEW_AREA = "namespace CAP_Core.BrandNewArea;\npublic sealed class Widget { }\n"


class WorktreeCheckoutTests(CopiedRepoCase):
    """An agent worktree (nested under .claude/worktrees or a sibling) is checked with its own rules."""

    def add_worktree(self, path):
        self.commit_all()
        added = self.git("worktree", "add", "--quiet", "-b", "agent-x", str(path))
        self.assertEqual(0, added.returncode, added.stderr)
        widget = path / WIDGET
        widget.parent.mkdir(parents=True, exist_ok=True)
        widget.write_text(VIOLATION, encoding="utf-8")
        return widget

    def sibling_path(self):
        holder = tempfile.mkdtemp(prefix="lunima-sibling-")
        self.addCleanup(shutil.rmtree, holder, True)
        return pathlib.Path(holder) / "agent-x"

    def test_nested_worktree_edit_is_blocked_by_the_main_checkout_runner(self):
        widget = self.add_worktree(self.repo / ".claude/worktrees/agent-x")
        result = self.run_runner(["--hook", "claude"], write_event(widget))
        self.assertEqual(2, result.returncode, result.stderr)
        self.assertIn(b"LUN001", result.stderr)
        header = "results from checkout %s" % os.path.realpath(str(widget.parents[2]))
        self.assertIn(header, result.stderr.decode("utf-8"))

    def test_sibling_worktree_edit_is_blocked(self):
        widget = self.add_worktree(self.sibling_path())
        result = self.run_runner(["--hook", "claude"], write_event(widget))
        self.assertEqual(2, result.returncode, result.stderr)

    def test_clean_worktree_edit_passes(self):
        widget = self.add_worktree(self.repo / ".claude/worktrees/agent-x")
        widget.write_text(CLEAN, encoding="utf-8")
        result = self.run_runner(["--hook", "claude"], write_event(widget))
        self.assertEqual((0, b""), (result.returncode, result.stderr))

    def test_worktree_rules_come_from_the_worktree(self):
        # The worktree owns a namespace the launching checkout does not know yet.
        widget = self.add_worktree(self.repo / ".claude/worktrees/agent-x")
        inventory = widget.parents[2] / MODEL_NAMESPACES
        text = inventory.read_text(encoding="utf-8-sig")
        inventory.write_text(text.replace(OWNED, OWNED + OWNED.replace("Analysis", "BrandNewArea")), encoding="utf-8")
        widget.write_text(NEW_AREA, encoding="utf-8")
        self.assertEqual(0, self.run_runner(["--hook"], write_event(widget)).returncode)
        self.widget.write_text(NEW_AREA, encoding="utf-8")
        self.assertEqual(2, self.run_runner(["--hook"], write_event(self.widget)).returncode)

    def test_worktree_without_guards_is_skipped_with_a_note(self):
        widget = self.add_worktree(self.repo / ".claude/worktrees/agent-x")
        shutil.rmtree(str(widget.parents[2] / "scripts/arch_guards"))
        result = self.run_runner(["--hook"], write_event(widget))
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertIn(b"no architecture guards", result.stderr)
        listed = self.run_runner([str(widget)])
        self.assertIn(b"passed: 0 file(s) checked", listed.stdout)

    def test_pass_summary_counts_delegated_files(self):
        widget = self.add_worktree(self.repo / ".claude/worktrees/agent-x")
        widget.write_text(CLEAN, encoding="utf-8")
        self.widget.write_text(CLEAN, encoding="utf-8")
        result = self.run_runner([str(widget), str(self.widget)])
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertIn(b"passed: 2 file(s) checked", result.stdout)

    @unittest.skipUnless(shutil.which("sh"), "POSIX sh is not available")
    def test_claude_settings_command_from_the_main_checkout_blocks_worktree_edits(self):
        widget = self.add_worktree(self.repo / ".claude/worktrees/agent-x")
        command = self.configured_command(".claude/settings.json", "command")
        result = subprocess.run(["sh", "-c", command], input=json.dumps(write_event(widget)).encode(),
                                stdout=subprocess.PIPE, stderr=subprocess.PIPE, cwd=str(self.repo),
                                env=clean_environment({"CLAUDE_PROJECT_DIR": str(self.repo)}))
        self.assertEqual(2, result.returncode, result.stderr)

    def test_windows_style_backslash_paths_resolve(self):
        widget = self.add_worktree(self.repo / ".claude/worktrees/agent-x")
        if sys.platform != "win32":
            self.skipTest("backslash is a path separator only on Windows")
        result = self.run_runner(["--hook"], write_event(str(widget).replace("/", "\\")))
        self.assertEqual(2, result.returncode, result.stderr)


class StagedRulesTests(CopiedRepoCase):
    """--staged checks index blobs, so the rules it applies must come from the index too."""

    def test_unstaged_inventory_edits_do_not_excuse_a_staged_violation(self):
        self.commit_all()
        self.widget.write_text(NEW_AREA, encoding="utf-8")
        self.git("add", WIDGET)
        inventory = self.repo / MODEL_NAMESPACES
        text = inventory.read_text(encoding="utf-8-sig")
        inventory.write_text(text.replace(OWNED, OWNED + OWNED.replace("Analysis", "BrandNewArea")), encoding="utf-8")
        result = self.run_runner(["--staged", "--skip", "source-size"])
        self.assertEqual(2, result.returncode, result.stderr)
        self.assertIn(b"CAP_Core.BrandNewArea", result.stderr)

    def test_index_repo_reads_blobs_not_the_working_tree(self):
        self.commit_all()
        allowlist = self.repo / "UnitTests/Architecture/CrossPlatformProcessLaunchTests.cs"
        committed = allowlist.read_text(encoding="utf-8-sig")
        allowlist.write_text("changed on disk only", encoding="utf-8")
        repo = run_guards.IndexRepo(self.repo)
        self.assertEqual(committed, repo.read_text("UnitTests/Architecture/CrossPlatformProcessLaunchTests.cs"))
        with self.assertRaises(run_guards.SetupError):
            repo.read_text("UnitTests/Architecture/NotInTheIndex.cs")


if __name__ == "__main__":
    unittest.main()
