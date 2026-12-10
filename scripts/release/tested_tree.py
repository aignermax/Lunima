"""Find a full, green xUnitTests run for the exact source tree a release builds.

The dev -> main release PR creates a merge commit whose tree equals the dev tree that
the dev push run just tested with the full suite (Heavy included). Re-running those
tests in the release build costs ~20 min and proves nothing new, so Build_Exe.yaml asks
this script first and skips its test job only when such a run exists. Anything else
(no run, a red or partial run, a different tree, an API error) means: run the tests.

Only push runs count: they run every shard including Heavy (scripts/ci/select_test_shards.py),
and their head_sha is the commit they tested. Pull-request runs skip Heavy; scheduled runs
report the default branch's sha while testing dev. The run must also show every shard of
scripts/ci/test-shards.json as a successful job, so a reduced shard set never counts.
"""
import argparse
import json
import os
from pathlib import Path
import sys
import urllib.request

FULL_SUITE_EVENTS = ("push",)
SHARD_PREFIX = "🧪 "
SHARDS_FILE = Path(__file__).resolve().parents[1] / "ci" / "test-shards.json"


def expected_shards(path=SHARDS_FILE):
    """Job names of every shard the suite is split into (same tree, so same file)."""
    shards = json.loads(Path(path).read_text(encoding="utf-8"))["shards"]
    return {SHARD_PREFIX + shard["name"] for shard in shards}


def shards_complete(jobs, expected):
    """True when every expected shard ran as a job and every shard job succeeded."""
    shards = [job for job in jobs if job.get("name", "").startswith(SHARD_PREFIX.strip())]
    succeeded = {job["name"] for job in shards if job.get("conclusion") == "success"}
    return bool(expected) and expected <= succeeded and all(job.get("conclusion") == "success" for job in shards)


def find_tested_run(target_tree, runs, tree_of, jobs_of, expected):
    """The first run that tested ``target_tree`` with the full suite, or None.

    ``runs`` are workflow runs (newest first); ``tree_of(sha)`` resolves a commit's tree;
    ``jobs_of(run_id)`` lists a run's jobs; ``expected`` are the shard job names.
    """
    for run in runs:
        if run.get("conclusion") != "success" or run.get("event") not in FULL_SUITE_EVENTS:
            continue
        if tree_of(run["head_sha"]) != target_tree:
            continue
        if shards_complete(jobs_of(run["id"]), expected):
            return run
    return None


class GitHub:
    def __init__(self, repository, token):
        self.base = f"https://api.github.com/repos/{repository}"
        self.token = token
        self._trees = {}

    def get(self, path):
        request = urllib.request.Request(self.base + path, headers={
            "Accept": "application/vnd.github+json",
            "Authorization": f"Bearer {self.token}",
            "X-GitHub-Api-Version": "2022-11-28",
        })
        with urllib.request.urlopen(request, timeout=30) as response:
            return json.load(response)

    def tree_of(self, sha):
        if sha not in self._trees:
            self._trees[sha] = self.get(f"/git/commits/{sha}")["tree"]["sha"]
        return self._trees[sha]

    def runs(self, workflow, limit):
        return self.get(f"/actions/workflows/{workflow}/runs?status=success&event=push&per_page={limit}")["workflow_runs"]

    def jobs_of(self, run_id):
        return self.get(f"/actions/runs/{run_id}/jobs?per_page=100")["jobs"]


def write_outputs(values):
    output = os.environ.get("GITHUB_OUTPUT")
    if output:
        with Path(output).open("a", encoding="utf-8") as handle:
            handle.write("".join(f"{key}={value}\n" for key, value in values.items()))


def write_summary(text):
    summary = os.environ.get("GITHUB_STEP_SUMMARY")
    if summary:
        with Path(summary).open("a", encoding="utf-8") as handle:
            handle.write(text + "\n")
    print(text)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--sha", required=True, help="commit the release builds")
    parser.add_argument("--workflow", default="xUnitTests.yaml")
    parser.add_argument("--limit", type=int, default=30, help="recent green runs to inspect")
    parser.add_argument("--force", action="store_true", help="always run the tests")
    args = parser.parse_args(argv)

    if args.force:
        write_outputs({"skip": "false", "run_url": ""})
        write_summary("Full test run requested: the release build runs the test suite.")
        return 0
    try:
        github = GitHub(os.environ["GITHUB_REPOSITORY"], os.environ["GH_TOKEN"])
        run = find_tested_run(github.tree_of(args.sha), github.runs(args.workflow, args.limit),
                              github.tree_of, github.jobs_of, expected_shards())
    except Exception as error:  # Any doubt means testing again, never skipping.
        write_outputs({"skip": "false", "run_url": ""})
        write_summary(f"Could not look up earlier test runs ({error}); the release build runs the test suite.")
        return 0
    if run is None:
        write_outputs({"skip": "false", "run_url": ""})
        write_summary(f"No full green {args.workflow} run for the tree of {args.sha}; "
                      "the release build runs the test suite.")
        return 0
    write_outputs({"skip": "true", "run_url": run["html_url"]})
    write_summary(f"Tests skipped: {args.workflow} already passed the full suite for this exact source tree "
                  f"({run['event']} run on {run['head_sha'][:12]}): {run['html_url']}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
