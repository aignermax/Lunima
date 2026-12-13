# Custom PDK save regression evidence

`CustomPdkSaveJourneyTests` exercises the production `NewComponentViewModel.LoadForEdit`
and `SaveCommand`, `UserPdkStore`, startup library loading through
`LeftPanelViewModel.ReloadUserPdksAtStartupAsync`, template instantiation, canvas
placement and `FileOperationsViewModel` with `NativeDesignFileStore` for `.lun` I/O.

The initial guide is 10 µm long. Its rejected replacement has a 0.5 µm footprint
and output pin `b0` at 20 µm. Under `de-DE`, the editor must expose the exact
validation message once in its status and log one error, publish no save event,
and preserve the original file bytes. The same editor then saves a 20 µm guide.
Fresh library and canvas sessions verify geometry, pin positions, PDK identity,
unchanged sibling definition and absence of component footprint overlaps.

## External boundaries

- Only external geometry execution (`IPdkGeometryRenderer`) and the unused shell
  launcher are mocked. Geometry extraction, draft conversion, validation,
  persistence, library conversion, placement and native design loading are real.
- All PDKs, preferences and `.lun` files live in a unique temporary directory.
  No installed user PDK, bundled PDK, Python, Docker, solver or hardware is touched.
- This is developer regression evidence. No customer automation, screenshot
  acceptance or new UI is involved.

## Legacy recovery boundary

Historical boundary at #1774: superseded by the editor entry in
[issue #1777](issue-1777-custom-pdk-recovery.md).

The legacy test writes an invalid draft using `PdkJsonSaver`, without manually
editing JSON. Startup retains the valid sibling and hides the invalid guide.
`UserPdkStore.ListCustomPdks` also omits that invalid PDK because it validates the
whole file; consequently a new component editor has no matching PDK choice.
There is no library template from which to open the broken guide for editing.

The existing supported recovery seam is
`UserPdkStore.AppendToExistingPdk(path, correctedDraft)`: it reads without
validation, replaces the named component, validates the completed PDK and saves.
The test calls that seam with a corrected draft and repeats fresh startup,
placement and `.lun` round-trip checks. It does **not** claim that a user can
repair the hidden component from the current editor UI. No library redesign or
new recovery surface is included.

## Verification

Executed on Windows with .NET SDK 10.0.405 (selected through `global.json`):

- `dotnet build UnitTests/UnitTests.csproj --nologo -v q -m:1`
  with `DOTNET_PROCESSOR_COUNT=2`, the shared test lock and a 600-second timeout:
  passed, zero errors, 16 existing data-access analyzer warnings.
- `py scripts/run_tests.py CustomPdkSaveJourneyTests --timeout 600 --lock-timeout 60`:
  both tests passed (384 ms test duration).
- Mutation control: temporarily restored **only** `AppendToExistingPdk` to the
  implementation from `e29a800b^` (before the #1766 fix):
  `LoadFromFileForEditing` followed by `_saver.SaveToFile`, without validating the
  replacement first. The same test command failed both tests: rejection changed
  the file bytes; legacy recovery threw `PdkValidationException` before replacing
  the invalid entry. The source was restored byte-for-byte in a `finally` block.
- After restoration:
  `py scripts/run_tests.py --filter 'FullyQualifiedName~CustomPdkSaveJourneyTests|FullyQualifiedName~UserPdkStoreValidationTests' --timeout 600 --lock-timeout 60`:
  **7 passed, 0 failed, 0 skipped** (364 ms test duration).
- `py scripts/check_source_size.py --staged` and `git diff --check`: passed.
  CodeGraph's affected-file query selected the new journey test file.

Initial execution waited for a separate QA run's shared lock. During test
development, concrete preview collection types and equivalent ±180° pin-angle
assertions were corrected; neither required production changes. Detailed local
logs are under ignored `TestResults/local/` (final test log
`tests-20261213-021012-33284.log`, mutation log
`tests-20261213-020934-12016.log`, build log `issue-1774-build.log`).
The full suite, Linux and macOS were not run for this tests-only change.
