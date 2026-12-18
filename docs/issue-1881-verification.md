# Concurrent recalculation ownership (#1881)

## Boundary and scope

`RecalculateAllTransmissionsAsync` previously scheduled independent calls to the synchronous
pass on the same manager. Those calls shared the repair service's failed-attempt `HashSet`,
repair counters, router work-budget fields, breakout plans and obstacle grid. Locking only
`HashSet.Add` would leave the route/repair transaction interleaved.

Both public recalculation entry points now acquire one manager-local, cancellation-aware
admission gate for the **complete** pass. Async waiters do not occupy worker threads. An
async canceled waiter returns `false`; a synchronous canceled waiter returns without entering
the pass. An active canceled pass finishes its existing cleanup;
uncanceled queued requests execute rather than being coalesced or dropped. Exceptions still
propagate, and ownership is released in `finally`, without requiring the UI synchronization
context. Different managers remain independent. Direct connection edits and snapshot commit
coordination retain their existing ownership contracts; this does not add a general document lock.

The routing algorithm, physical acceptance, failure classification and expansion budgets are
unchanged. No UI was changed. The linear journey compares every route's geometry and DRC
before/after; there is no intended visible routing change requiring new canvas/Checks screenshots.
Independent customer acceptance is disabled and is not claimed.

## Attribution and coordination

Compared:

- dev: `2095ab42718169b200f9a2a617368d8987b6d309`
- PR #1879 base: `9b6085619b535ecbb44d351d799a9a657a2bb49f`
- PR #1879 head: `225fb3e80fac99d702a9e3e2a19fd435178918f0`
- PR #1836 head: `74f79f40658d0ed760aa13dfce0c8a6504474b8d`

Across the first three revisions, the manager blob is
`08ee346a2f3494a9cf3afa79568abe88c17dd5c2` and the repair-service blob is
`6251e3dc43a7fb7a29a845bc5f5ea3e2c4107620`. The entire dev/base difference is
`UnitTests/UI/Flows/UiFlowConnectionUndoFocusTests.cs`. This is a pre-existing concurrency
boundary defect, not evidence that #1879 introduced it.

PR #1836's service changes lock individual live obstacle updates and refresh connection
snapshots; they do not serialize complete passes or protect the failed-attempt cache.
Its six requested changes remain on that PR. The product owner received coordination notes
with this boundary and comparison; no duplicate implementation of #1832 was added here.

Comparison commands:

```powershell
git diff --name-only 9b608561 origin/dev
git diff --name-only 9b608561 225fb3e8 -- Connect-A-Pic-Core/Components/Connections Connect-A-Pic-Core/Routing
git rev-parse 2095ab42:Connect-A-Pic-Core/Components/Connections/WaveguideConnectionManager.cs 9b608561:Connect-A-Pic-Core/Components/Connections/WaveguideConnectionManager.cs 225fb3e8:Connect-A-Pic-Core/Components/Connections/WaveguideConnectionManager.cs
git rev-parse 2095ab42:Connect-A-Pic-Core/Components/Connections/ContentionRepairService.cs 9b608561:Connect-A-Pic-Core/Components/Connections/ContentionRepairService.cs 225fb3e8:Connect-A-Pic-Core/Components/Connections/ContentionRepairService.cs
git diff 977700b4 74f79f40 -- Connect-A-Pic-Core/Components/Connections/ContentionRepairService.cs Connect-A-Pic-Core/Components/Connections/WaveguideConnectionManager.cs
```

## Deterministic schedule

`RecalculationDuringRepairAttempt_CannotEnterSharedRepairState` reuses the corridor-detour
fixture. The first production recalculation enters `RunAttempts`, inserts its attempt key,
and pauses at the router's existing route-completion callback **inside** that repair.
Assertions establish one attempted repair and one in-flight cache entry before submitting
the second production recalculation.

The admission observer reports the real semaphore wait task. With the old manager, the
second pass instead reports its actual `Initial` phase. Both paths resolve the same test
latch: an incomplete admission task is required while the first repair remains suspended.
Thus the negative control fails on observed overlapping execution, not on a probabilistic
HashSet crash or an elapsed observation window. The 30-second waits are hang guards only.
Cleanup releases the first pass and awaits both tasks even after a failed assertion. No
sleeps, retries, exception suppression or skipped assertions are used.

Other cases cover all four synchronous/asynchronous entry combinations, queued cancellation,
active cancellation followed by replacement, exception propagation/release, and independent
managers. The headless journey reuses `SyntheticCanvas`, `SyntheticCells.FeedCoupler`, the
existing geometry snapshot and native save/load helpers. It checks live object membership,
pin incidence, exact manual/frozen geometry, component collisions, registered obstacle
geometry, a reconstructed obstacle raster, and DRC findings before/after overlap and reload.
Reload comparisons use endpoint component identifiers and pin names because native reload
creates new connection IDs; in-memory comparisons additionally require object and ID identity.

## Reproducing the negative control

Run the following Python from the repository root with this change's tests present. It
substitutes the exact original manager source, adding only an **unused** internal observer
holder so the same test compiles; original methods never access it. All production code
outside the manager is unchanged between dev and the #1879 base. These are source-substitution
controls, not separate full-checkout builds. The repair service is the unchanged baseline
file throughout. The fixed source is restored even on failure.

```python
import pathlib, subprocess, sys

path = pathlib.Path('Connect-A-Pic-Core/Components/Connections/WaveguideConnectionManager.cs')
fixed = path.read_bytes()
try:
    for rev in ('2095ab42718169b200f9a2a617368d8987b6d309',
                '9b6085619b535ecbb44d351d799a9a657a2bb49f'):
        source = subprocess.check_output(['git', 'show', f'{rev}:{path.as_posix()}']).decode('utf-8')
        source = source.replace('    private readonly WaveguideRouter _router;',
            '    private readonly WaveguideRouter _router;\n'
            '    internal RoutingRecalculationQueue RecalculationQueue { get; } = new();')
        path.write_text(source, encoding='utf-8')
        result = subprocess.run([sys.executable, 'scripts/run_tests.py',
            'RecalculationDuringRepairAttempt', '--timeout', '600', '--lock-timeout', '60'], timeout=680)
        print(rev, result.returncode)
finally:
    path.write_bytes(fixed)
```

## Verification results

Windows x64, SDK `10.0.405` selected by `global.json` (`10.0.100`, `latestFeature`).
All local .NET checks ran serially through the shared test lock.

- Fixed in-repair control: **1 passed / 0 failed**.
- In-repair controls with the original manager: dev **1 failed / 0 passed** and #1879 base
  **1 failed / 0 passed**, both on `admission.IsCompleted` (expected false, actual true).
  Local logs: `tests-20261218-211401-26704.log` and `tests-20261218-211436-21824.log` in
  `TestResults/local/`; the script restored the fixed manager afterward.
- Affected `slow-export-agentbridge-routing-components` shard: **244 passed / 0 failed /
  2 skipped**, 4m25s. Both existing skips are `CornerstoneDrcIntegrationTests` requiring
  the foundry deck. Log: `TestResults/local/tests-20261218-211511-52508.log`.
- Final focus: **56 passed / 0 failed / 0 skipped**, including all ten new concurrency/journey
  cases. Log: `TestResults/local/tests-20261218-212100-41632.log`.
- Solution build: **exit 0, 0 errors, 470 warnings**, 17.52s. No warnings reference either new
  concurrency test files or `RoutingRecalculationQueue`. Log: `TestResults/local/issue-1881-build.log`.
  The build ran under `scripts.run_tests.test_lock(60)`, with `DOTNET_PROCESSOR_COUNT=2` and
  a 600-second process timeout; the command below is the enclosed build command.

```powershell
py scripts/run_tests.py --filter 'FullyQualifiedName~ConcurrentRecalculation|FullyQualifiedName~ContentionRepair|FullyQualifiedName~ContentionConvergence|FullyQualifiedName~FrozenAndStyledRouteCollision|FullyQualifiedName~RoutingSnapshotParity|FullyQualifiedName~RoutingSnapshotCrossing|FullyQualifiedName~RoutingPassTimings' --timeout 600 --lock-timeout 60
py scripts/run_tests.py RecalculationDuringRepairAttempt --timeout 600 --lock-timeout 60
py scripts/run_tests.py --filter 'Category=Slow&(FullyQualifiedName~UnitTests.Export.|FullyQualifiedName~UnitTests.AgentBridge.|FullyQualifiedName~UnitTests.Routing.|FullyQualifiedName~UnitTests.Components.)&Category!=Heavy' --include-expensive --timeout 1800 --lock-timeout 60
dotnet build ConnectAPICPro.sln -v q -m:1
py scripts/check_source_size.py
```

The whole-tree size check passed (maximum 999 lines), and repository hooks were already
enabled. macOS and Linux have not been run locally. No OS-specific APIs, paths, or formatting
were added to production code; admission uses .NET `SemaphoreSlim` on all three platforms.
