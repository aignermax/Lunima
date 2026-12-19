# Lunima release process

## Prepare and review

1. Review feature PRs, fix findings, and merge passing changes into `dev`.
2. Update `<Version>` in `CAP.Desktop/CAP.Desktop.csproj` on a branch from `dev`. Review and merge that PR into `dev`.
3. Open `dev` → `main` with the title `chore: update version to X.Y.Z`. Review the final diff and wait for CI before merging.
4. Confirm that `main` contains the intended version and commit. The website deploys from `main` too.

The optional `version_change.yaml` workflow creates a version-change PR. Check its base branch before merging; it does not replace reviewing the complete release batch.

## Tag and build

`auto_tag_on_version_pr.yaml` runs when a PR with the title prefix above is merged into `main`. It reads the project version, creates `vX.Y.Z` if absent, and explicitly dispatches `Build_Exe.yaml` for the merge commit. Do not also push a manual tag or dispatch a second build.

`Build_Exe.yaml` runs tests (including Heavy tests), then packages Windows, Linux, and both macOS architectures. The release is published only after the required jobs succeed. Build duration depends on the runners and test workload; follow the actual Actions run.

The test job is skipped when `xUnitTests.yaml` already passed the full suite in a push run (every shard of `scripts/ci/test-shards.json`, Heavy included) for exactly the same source tree: the `dev` → `main` merge commit has the tree of the `dev` commit whose push run just went green. `scripts/release/tested_tree.py` decides this and links the run it relied on in the job summary; no such run, a red or partial run, a different tree, or a failing lookup means the tests run as before. Merge the release PR only after the `dev` push run of its head finished, or the build tests again. A manual run can force the tests with the `full-tests` input.

If a release PR used a different title, verify the intended `main` commit/version and existing tags before creating a tag manually. A `v*` tag push also triggers the release workflow. If a build fails, inspect and fix the failure; do not delete or move a published version tag to conceal it. Re-run a transient failure on the same commit, or release a new version for code changes.

The same merge into `main` runs `pages.yaml`, which rebuilds lunima.org and the web app under
`/app/` (once Pages is switched to GitHub Actions, see [WEB-APP.md](WEB-APP.md#publishing-on-lunimaorg)).
After it finishes, open `https://lunima.org/app/`, check that the Home card lists examples, and
open a share link made with the released desktop app.

## Verify the seven downloads

For version `X.Y.Z`, the published release must contain non-empty assets:

- `Lunima-Setup-X.Y.Z.msi`
- `Lunima-X.Y.Z-win-x64.zip`
- `Lunima-X.Y.Z-linux-x64.tar.gz`
- `Lunima-X.Y.Z-osx-arm64.dmg`
- `Lunima-X.Y.Z-osx-x64.dmg`
- `Lunima-X.Y.Z-osx-arm64.zip`
- `Lunima-X.Y.Z-osx-x64.zip`

Confirm the tag points to the intended release commit, the build tests passed, download links work, and the website offers the matching version. Use [RELEASE-CHECKLIST.md](RELEASE-CHECKLIST.md) for behavior checks. Record what was actually tested; a headless UI test is not a native desktop smoke test.

After the downloads are published, update the static version labels and fallback asset links of the landing page to the released version. The page exists in five languages (`docs/index.html`, `docs/de/`, `docs/es/`, `docs/ja/`, `docs/zh-Hans/`), all generated from `docs/_i18n/`, so the version is set in one place:

```bash
python3 scripts/web/build_landing.py --version X.Y.Z   # Windows: py -I scripts/web/build_landing.py --version X.Y.Z
```

This writes `docs/_i18n/site.json` and regenerates every language page; commit all of them. Never edit the generated pages by hand: `scripts/tests/test_build_landing.py` and the Pages workflow fail when a page differs from what the generator produces. Verify the labels with the GitHub API unavailable as well as with the live latest-release response; an API failure must not send visitors to an older installer.

Landing page texts live in `docs/_i18n/landing.<lang>.json` (one key set for all languages) and the markup in `docs/_i18n/landing.template.html`. To change a text, edit the key in every language file and run the script without arguments.

## Installation and first start

The Windows MSI is framework-dependent and checks for the compatible .NET 10 x64 runtime. Portable builds include .NET. macOS packages are unsigned; the release page documents first-launch steps.

Python and its preview/export packages are not bundled into the MSI. First desktop launch prepares the managed environment in the background. Editing and exploration remain available while it installs; the status indicator exposes progress, retry, and failure details. A healthy explicit external interpreter is preserved. Validate fresh provisioning and reuse separately, without changing a developer's personal Python installation.

For updates of a recognized Windows MSI installation, verify that the unsaved-work prompt is respected, the installer keeps the registered directory, and Lunima relaunches only after success. Portable copies retain the manual installation path. Clean-machine installation and native update behavior still need platform smoke tests in addition to automated command/fixture checks.

The first upgrade from 0.18.1 still uses the updater already installed in that version, including its existing MSI wizard. The simplified update flow is available for subsequent updates initiated by 0.18.2 or later; publishing a new installer cannot retroactively replace the running old updater.
