import unittest

from scripts.release.build_version import (latest_stable, msi_version, preview_base, preview_version,
                                           resolve)


TAGS = ["v0.22.0", "v0.24.0", "v0.23.0", "v0.24.0-build.17", "v0.25.0-dev.3", "vendor-cache-nazca-0.6.1"]


def msi_key(version):
    """Windows Installer's upgrade order: the first three numeric fields only."""
    return tuple(int(part) for part in msi_version(version).split(".")[:3])


class PreviewVersionTests(unittest.TestCase):
    def test_latest_stable_ignores_prerelease_and_vendor_tags(self):
        self.assertEqual((0, 24, 0), latest_stable(TAGS))
        self.assertIsNone(latest_stable(["vendor-cache-nazca-0.6.1"]))

    def test_preview_leads_to_the_next_minor_when_dev_is_not_bumped(self):
        self.assertEqual((0, 25, 0), preview_base("0.24.0", (0, 24, 0)))
        self.assertEqual("0.25.0-dev.53", preview_version("0.24.0", TAGS, "53"))

    def test_preview_uses_an_already_bumped_project_version(self):
        self.assertEqual((0, 25, 0), preview_base("0.25.0", (0, 24, 0)))
        self.assertEqual((1, 0, 0), preview_base("1.0.0", (0, 24, 0)))

    def test_patch_bump_on_dev_still_previews_a_minor(self):
        # X.Y.Z-dev.N with Z > 0 has no MSI number between X.Y.(Z-1) and X.Y.Z.
        self.assertEqual((0, 25, 0), preview_base("0.24.1", (0, 24, 0)))
        self.assertEqual((0, 25, 0), preview_base("0.24.1", None))

    def test_invalid_run_numbers_are_rejected(self):
        for run in ("", "0", "abc", "-1", "07"):
            with self.subTest(run=run), self.assertRaises(ValueError):
                preview_version("0.24.0", TAGS, run)

    def test_resolve_picks_the_channel_from_event_and_ref(self):
        preview = resolve("workflow_dispatch", "refs/heads/dev", "0.24.0", TAGS, "53")
        self.assertEqual(dict(version="0.25.0-dev.53", msi_version="0.24.10053", channel="preview"), preview)
        manual = resolve("workflow_dispatch", "refs/heads/feature", "0.24.0", TAGS, "53")
        self.assertEqual(dict(version="0.24.0", msi_version="0.24.0", channel="manual"), manual)
        for event in ("push", "repository_dispatch"):
            stable = resolve(event, "refs/tags/v0.24.0", "0.24.0", TAGS, "53")
            self.assertEqual(dict(version="0.24.0", msi_version="0.24.0", channel="stable"), stable)


class MsiVersionTests(unittest.TestCase):
    def test_stable_versions_are_unchanged(self):
        self.assertEqual("0.24.0", msi_version("0.24.0"))
        self.assertEqual("1.2.3", msi_version("1.2.3"))

    def test_previews_map_below_their_release_and_above_the_previous_one(self):
        self.assertEqual("0.24.10053", msi_version("0.25.0-dev.53"))
        self.assertEqual("0.255.10007", msi_version("1.0.0-dev.7"))

    def test_upgrade_chain_stable_preview_newer_preview_next_stable(self):
        chain = ["0.24.0", "0.24.1", "0.25.0-dev.53", "0.25.0-dev.54", "0.25.0-dev.120", "0.25.0",
                 "0.26.0-dev.130", "0.26.0", "0.99.0", "1.0.0-dev.140", "1.0.0"]
        keys = [msi_key(version) for version in chain]
        self.assertEqual(sorted(keys), keys)
        self.assertEqual(len(set(keys)), len(keys), "equal MSI versions would install side by side")

    def test_versions_outside_the_scheme_are_rejected(self):
        for version in ("0.25.1-dev.3", "0.0.0-dev.1", "0.25.0-dev.55536", "256.0.0", "0.256.0",
                        "0.24.10000", "0.25.0-beta.1", "0.25.0-dev.01"):
            with self.subTest(version=version), self.assertRaises(ValueError):
                msi_version(version)


if __name__ == "__main__":
    unittest.main()
