# Hidden custom-PDK component recovery

Placement: the affected row in the existing PDK rail offers **Recover component…**.
Its compact flyout identifies the hidden component and exact pin coordinate/bounds
in µm, then opens the existing editor. This serves Peter's precise diagnosis and
Priya's own-PDK workflow without startup modal interruptions or a new sidebar section.
All new copy is localized in English, German, Spanish, Japanese and Simplified Chinese.

Recovery is restricted to a readable managed file with one invalid, raw-code-backed
component whose validation errors are pin bounds. Unsupported files retain existing
startup diagnostics. The normal PDK list and explicit import remain strict. Recovery
reads the original definition; it never saves the tolerant startup draft. The editor
keeps the original filename and component name fixed during repair. Renaming/moving
can happen after recovery through normal editing. No geometry is automatically changed
and no stored Python is executed by discovery or opening the recovery editor.

## Regression evidence

`CustomPdkSaveJourneyTests.LegacyInvalidFile_RecoveryCommand_RestoresFreshLibraryAndPlacement`
seeds the serializer fixture (0.5 µm footprint, `b0` at 20 µm, valid sibling), starts
the production library, invokes the PDK recovery command and captures the existing
editor host seam. It checks original code/file/process identity, cancellation, an
invalid retry, rejected rename, successful 20 µm correction, sibling preservation,
and untouched bytes of a different file containing the same PDK/component names.
Fresh production libraries then place both components and save/reload `.lun`, checking
geometry, pins, PDK/process binding and no footprint overlaps. Geometry execution and
the shell boundary are mocked; validation, persistence and placement are real.

`PdkRecoveryScreenshotTests` additionally exercises the actual AXAML flyout command
and `ComponentEditorWindowHost`, including close/reopen without saving. Library preview
rendering is disabled in this isolated screenshot fixture; the editor's external
geometry renderer supplies the deterministic correction. These are worker regression
and design artifacts, not customer discoverability evidence. Independent customer
retesting is pending while customer automation is disabled.

The reachability mutation restored **only** the startup loader file from base
`df21bd51` in a `try/finally`, ran
`py scripts/run_tests.py LegacyInvalidFile_RecoveryCommand --timeout 600 --lock-timeout 60`,
and failed **1/1** at `row.Recovery.ShouldNotBeNull()`. The working file was restored
byte-for-byte. This reproduces the base branch's blocked entry rather than substituting
a direct store repair. Mutation log: `tests-20261213-051301-31660.log` under ignored
`TestResults/local/`.

## Commands and platform

Windows, .NET SDK selected by `global.json`; all .NET commands run serially with
`DOTNET_PROCESSOR_COUNT=2`, the shared test lock and a 600-second timeout.

Final build: **0 errors, 0 warnings**. Focused test run: **108 passed, 0 failed,
0 skipped** (4 seconds), including strict import, rejected saves, startup loading,
editor/migration behavior, recovery boundaries, five languages and the actual host.
Logs: `issue-1777-build.log` and `tests-20261213-051510-7044.log` in
`TestResults/local/`. Four PNGs were generated and visually inspected. Earlier
development runs exposed a mixed source encoding and a shared UI-thread language
notification; source encoding was corrected and language-changing journey tests
now run on the headless Avalonia dispatcher.

```powershell
dotnet build UnitTests/UnitTests.csproj --nologo -v q -m:1
$env:UI_SHOT_DIR = Join-Path (Get-Location) 'docs/pr-media/issue-1777'
py scripts/run_tests.py --filter 'FullyQualifiedName~CustomPdkSaveJourneyTests|FullyQualifiedName~PdkRecovery|FullyQualifiedName~NewComponentViewModel|FullyQualifiedName~UserPdkStoreValidationTests|FullyQualifiedName~UserPdkStartupReloadTests|FullyQualifiedName~PdkLoader|FullyQualifiedName~PdkManagerViewModelTests' --timeout 600 --lock-timeout 60
py scripts/check_source_size.py --staged
git diff --check
```

CodeGraph's affected-file approximation spans much of the shell through `LeftPanel`;
verification is restricted to the changed PDK/editor area, not the full suite.
Linux/macOS, real Python/solver execution and independent customer testing were not run.
Paths use existing store/path abstractions and numeric diagnostics use invariant formatting.
No product threshold or timing decision was needed.

Screenshots: [four production-surface captures](../pr-media/issue-1777/README.md).
