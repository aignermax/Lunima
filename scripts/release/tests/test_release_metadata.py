import unittest

from scripts.release.prepare_release import metadata, require_signable_source


COMMIT = "a" * 40


class ReleaseMetadataTests(unittest.TestCase):
    def test_tag_release_requires_tag_and_trigger_to_match_checkout(self):
        env = dict(GITHUB_SHA=COMMIT, GITHUB_REF_TYPE="tag", GITHUB_REF_NAME="v2.3.4")
        result = metadata("push", {}, env, "2.3.4", COMMIT, COMMIT)
        self.assertEqual("true", result["stable"])
        self.assertEqual(COMMIT, result["commit"])
        with self.assertRaises(ValueError):
            metadata("push", {}, env, "2.3.4", "b" * 40, COMMIT)
        with self.assertRaises(ValueError):
            metadata("push", {}, env, "2.3.4", COMMIT, "b" * 40)

    def test_dispatch_cannot_override_version_or_source_identity(self):
        payload = dict(sha=COMMIT, version="2.3.4", tag="v2.3.4")
        result = metadata("repository_dispatch", {"client_payload": payload}, {}, "2.3.4", COMMIT, COMMIT)
        self.assertEqual("true", result["stable"])
        for changes in ({"sha": "b" * 40}, {"version": "3.0.0"}, {"tag": "v2.3.4-build.1"}):
            with self.subTest(changes=changes), self.assertRaises(ValueError):
                metadata("repository_dispatch", {"client_payload": payload | changes}, {}, "2.3.4", COMMIT, COMMIT)

    def test_manual_build_is_prerelease_without_a_stable_manifest_identity(self):
        result = metadata("workflow_dispatch", {}, dict(GITHUB_SHA=COMMIT, GITHUB_RUN_NUMBER="17"),
                          "2.3.4", COMMIT, None)
        self.assertEqual("false", result["stable"])
        self.assertEqual("v2.3.4-build.17", result["tag"])

    def test_manual_build_off_dev_stays_unsigned(self):
        env = dict(GITHUB_SHA=COMMIT, GITHUB_RUN_NUMBER="17", GITHUB_REF="refs/heads/feature")
        result = metadata("workflow_dispatch", {}, env, "2.3.4", COMMIT, None, "2.4.0-dev.17")
        self.assertEqual("manual", result["channel"])
        self.assertEqual("v2.3.4-build.17", result["tag"])

    def test_dev_dispatch_is_a_signed_preview_of_this_run(self):
        env = dict(GITHUB_SHA=COMMIT, GITHUB_RUN_NUMBER="17", GITHUB_REF="refs/heads/dev")
        result = metadata("workflow_dispatch", {}, env, "2.3.4", COMMIT, None, "2.4.0-dev.17")
        self.assertEqual("preview", result["channel"])
        self.assertEqual("false", result["stable"])
        self.assertEqual("v2.4.0-dev.17", result["tag"])
        self.assertEqual("2.4.0-dev.17", result["version"])
        for build_version in (None, "", "2.4.0-dev.18", "2.4.0", "2.4.0-build.17", "2.3.0-dev.17"):
            with self.subTest(build_version=build_version), self.assertRaises(ValueError):
                metadata("workflow_dispatch", {}, env, "2.3.4", COMMIT, None, build_version)
        with self.assertRaises(ValueError):
            metadata("workflow_dispatch", {}, env, "2.3.4", "b" * 40, None, "2.4.0-dev.17")

    def test_stable_release_must_be_on_main(self):
        env = dict(GITHUB_SHA=COMMIT, GITHUB_REF_TYPE="tag", GITHUB_REF_NAME="v2.3.4")
        result = metadata("push", {}, env, "2.3.4", COMMIT, COMMIT)
        require_signable_source(result, "refs/tags/v2.3.4", lambda commit: commit == COMMIT)
        with self.assertRaises(ValueError):
            require_signable_source(result, "refs/tags/v2.3.4", lambda commit: False)

    def test_preview_must_come_from_dev_and_manual_builds_are_unrestricted(self):
        preview = dict(channel="preview", commit=COMMIT)
        require_signable_source(preview, "refs/heads/dev", lambda commit: False)
        for ref in ("refs/heads/feature", "refs/heads/main", "refs/tags/v2.4.0-dev.1", ""):
            with self.subTest(ref=ref), self.assertRaises(ValueError):
                require_signable_source(preview, ref, lambda commit: True)
        require_signable_source(dict(channel="manual", commit=COMMIT), "refs/heads/feature",
                                lambda commit: False)


if __name__ == "__main__":
    unittest.main()
