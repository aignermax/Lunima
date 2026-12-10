import unittest

from scripts.release.tested_tree import expected_shards, find_tested_run, shards_complete

TREE = "t" * 40
OTHER_TREE = "u" * 40
EXPECTED = {"🧪 fast-ui", "🧪 slow-rest"}
GREEN_SHARDS = [{"name": "🧪 fast-ui", "conclusion": "success"},
                {"name": "🧪 slow-rest", "conclusion": "success"},
                {"name": "🔍 xUnit Tests", "conclusion": "success"}]


def run(run_id, sha, event="push", conclusion="success"):
    return {"id": run_id, "head_sha": sha, "event": event, "conclusion": conclusion,
            "html_url": f"https://example.invalid/runs/{run_id}"}


class TestedTreeTests(unittest.TestCase):
    def find(self, runs, trees, jobs=None):
        jobs = jobs or {}
        return find_tested_run(TREE, runs, trees.__getitem__, lambda run_id: jobs.get(run_id, GREEN_SHARDS), EXPECTED)

    def test_same_tree_from_a_full_push_run_is_reused(self):
        # The dev push run tested commit "dev"; the release merge commit has the same tree.
        found = self.find([run(1, "dev")], {"dev": TREE})
        self.assertEqual(1, found["id"])

    def test_different_tree_is_not_reused(self):
        self.assertIsNone(self.find([run(1, "dev")], {"dev": OTHER_TREE}))

    def test_pull_request_scheduled_and_manual_runs_are_not_reused(self):
        # PR runs skip Heavy tests; scheduled runs report main's sha while testing dev.
        for event in ("pull_request", "schedule", "workflow_dispatch"):
            with self.subTest(event=event):
                self.assertIsNone(self.find([run(1, "c", event=event)], {"c": TREE}))

    def test_red_or_cancelled_runs_are_not_reused(self):
        for conclusion in ("failure", "cancelled", None):
            with self.subTest(conclusion=conclusion):
                self.assertIsNone(self.find([run(1, "c", conclusion=conclusion)], {"c": TREE}))

    def test_runs_with_skipped_or_failed_shards_are_not_reused(self):
        partial = [{"name": "🧪 fast-ui", "conclusion": "success"}, {"name": "🧪 slow-rest", "conclusion": "skipped"}]
        none = [{"name": "🔍 xUnit Tests", "conclusion": "success"}]
        missing = [{"name": "🧪 fast-ui", "conclusion": "success"}, {"name": "🔍 xUnit Tests", "conclusion": "success"}]
        matrix_skipped = [{"name": "🧪 ${{ matrix.name }}", "conclusion": "skipped"}]
        for jobs in (partial, none, missing, matrix_skipped):
            with self.subTest(jobs=jobs):
                self.assertIsNone(self.find([run(1, "c")], {"c": TREE}, {1: jobs}))

    def test_first_matching_run_wins_after_skipping_non_matching_ones(self):
        runs = [run(3, "new", event="pull_request"), run(2, "other"), run(1, "dev")]
        found = self.find(runs, {"new": TREE, "other": OTHER_TREE, "dev": TREE})
        self.assertEqual(1, found["id"])

    def test_shards_complete_requires_every_expected_shard(self):
        self.assertTrue(shards_complete(GREEN_SHARDS, EXPECTED))
        self.assertFalse(shards_complete([], EXPECTED))
        self.assertFalse(shards_complete(GREEN_SHARDS, set()))

    def test_expected_shards_come_from_the_shard_file(self):
        shards = expected_shards()
        self.assertIn("🧪 slow-ui", shards)
        self.assertGreaterEqual(len(shards), 5)


if __name__ == "__main__":
    unittest.main()
