# Publisher-authenticated releases

Stable releases publish exactly seven platform artifacts and `release-manifest.json`.
The manifest signs the UTF-8 payload bytes with ECDSA P-256 / SHA-256 and stores the
signature as 64-byte IEEE P1363 `r || s`. The payload binds the stable version,
resolved source commit, artifact names, runtime identifiers, sizes and SHA-256 hashes.
This is publisher authentication for the updater, separate from Windows Authenticode
or Apple application signing/notarization.

`CAP-DataAccess/Updates/publisher-keys.json` is the single public-key registry. DataAccess
embeds it in the application; `scripts/release/sign_manifest.py` reads the same file.
The registry pins `publisher-2026-10`; its private key exists only as the `release-signing`
environment secret and in the maintainer's offline backup. A build with an empty registry
permits only manual updates, and stable release signing fails closed without the secret.
Tests never generate or commit a production key.

## Provisioning after code review

1. Configure the GitHub `release-signing` environment with required reviewers and
   protected release refs. Restrict who can modify the release workflow and approve
   this environment. Repository dispatch must identify the exact reviewed tag commit.
2. Generate a dedicated P-256 publisher key using your approved secret-management
   procedure. Store its private PKCS#8 PEM only as the environment secret
   `LUNIMA_RELEASE_SIGNING_KEY_PEM`. Do not paste it into commands, logs, issues,
   repository files or release artifacts.
3. Add only its public SubjectPublicKeyInfo PEM to `publisher-keys.json`, keyed by
   a stable ID such as `publisher-2026-01`, through review. Set the environment
   variable `LUNIMA_RELEASE_SIGNING_KEY_ID` to that ID. The signing tool rejects a
   secret that does not match the checked-in pin.
4. Ship the public pin in the application before relying on it for automatic updates.
   Existing installations without a trusted pin continue through manual downloads.
   For rotation, first ship old and new public pins together, then switch the CI key ID.
5. Run the release workflow on a matching stable `vMAJOR.MINOR.PATCH` tag. Review the
   exact source commit and seven staged files before approving protected signing.

The workflow verifies that the project version, tag, tag commit, checked-out commit
and triggering SHA agree. A build dispatched manually on any branch other than `dev` receives
a `-build.N` prerelease tag, carries no manifest, and is explicitly marked for manual download only.

### Preview builds (pre-release channel)

Dispatching "Build & Publish" on `dev` (Actions → Build & Publish → Run workflow → `dev`, or
`gh workflow run Build_Exe.yaml --ref dev`) produces a preview build `X.Y.Z-dev.N`: N is the
workflow run number, X.Y.Z is the project version when `dev` already carries an unreleased
`X.Y.0` bump, otherwise the minor after the newest stable tag, so every preview sorts above the
last stable release. All seven artifacts are signed with the same publisher key and process as
a stable release; the manifest binds them to the dispatched `dev` commit and the `vX.Y.Z-dev.N`
tag that the GitHub prerelease creates. Installed apps receive previews only with
Settings → Software Updates → "Receive pre-release versions" switched on.

Windows Installer and macOS order versions numerically, so previews carry a numeric product
version between two stable releases (`scripts/release/build_version.py`):

| Version | MSI ProductVersion / CFBundleVersion |
|---|---|
| `0.24.0` (stable) | `0.24.0` |
| `0.25.0-dev.53` | `0.24.10053` |
| `0.25.0-dev.54` | `0.24.10054` |
| `0.25.0` (stable) | `0.25.0` |
| `1.0.0-dev.7` | `0.255.10007` |

The MSI therefore upgrades stable → preview → newer preview → next stable in place. A stable
patch release must stay below `X.Y.10000`, and N below 55536. Windows "Apps & features" shows
this numeric version for a preview (e.g. `0.24.10053` for `0.25.0-dev.53`); the app itself and
macOS `CFBundleShortVersionString` show the real version. A preview release is created as a draft
and published only once all seven artifacts and the signed manifest are attached; the updater
also ignores any `-dev.N` prerelease that carries no `release-manifest.json`.

Only the signing step receives the secret. It never writes the private key to disk;
errors use a fixed message so parser/crypto exceptions cannot echo key material.

## Local and CI verification

Use Python 3.11 or newer in an isolated environment:

```text
python -m pip install --require-hashes --only-binary=:all: -r scripts/release/requirements.txt
python -m unittest discover -s scripts/release/tests -p 'test_*.py' -v
```

Tests generate disposable private keys in memory and verify real signatures,
tampering, the exact inventory, wrong keys/curves, source identity, and secret-free
CLI diagnostics. The .NET interoperability test contains only a public fixture key
and a Python-generated signed envelope; its private key was never persisted.

Dependencies are pinned with wheel SHA-256 hashes from the official PyPI metadata:
[cryptography 50.0.2](https://pypi.org/project/cryptography/50.0.2/),
[cffi 2.1.1](https://pypi.org/project/cffi/2.1.1/) and
[pycparser 3.12](https://pypi.org/project/pycparser/3.12/).
The conversion from DER signatures to `(r, s)` follows
[the cryptography API](https://cryptography.io/en/latest/hazmat/primitives/asymmetric/utils/).
Refreshing a dependency requires reviewing the upstream release and replacing its
version and hashes together; CI uses `--require-hashes --only-binary=:all:`.
