# Python retirement ordering investigation (#1843)

## Cause

At integration head `4120ee71`, the ownership test released provisioning immediately
after `ShellActivationCoordinator.StopAsync()`. Python shutdown uses
`CancellationTokenSource.CancelAsync()`: requesting cancellation does not mean its
callbacks have executed. `PythonStartupViewModel.RunAsync()` owns a linked CTS with
`using`. If provisioning finishes first, the attempt disposes that CTS and removes
its parent registration before shutdown reaches it. The intended throwing callback
never runs; there is no callback exception for either owner to propagate.

This explains the [Linux fast-rest failure](https://github.com/aignermax/Lunima/actions/runs/49763832512/job/153305232849).
It does not establish a regression caused by the preceding docs/media change.

## Deterministic reproduction

On Windows, the unchanged two-test ownership class passed. A temporary diagnostic
barrier then reproduced the same missing `AggregateException` without sleeps:

1. After `provisioned`, retain the current attempt from `python.StartOnceAsync()`.
2. Obtain Python's private `_shutdown` CTS with reflection **only in the diagnostic
   test**, and register a callback after the attempt's linked CTS registration.
3. That callback signals a `TaskCompletionSource` and waits on a
   `ManualResetEventSlim` (bounded to ten seconds). CTS callbacks run newest first,
   so this holds cancellation before it reaches the attempt.
4. Call shell `StopAsync()` and await the callback-entry signal (five-second bound).
5. Release provisioning and await the retained attempt (five-second bound). The
   linked CTS has now been disposed while its parent cancellation is held.
6. Release the barrier and retain the original exception assertion. It fails:
   `python.StopAsync()` completes without throwing.

The diagnostic's `finally` releases the barrier and drains its registration before
the existing cleanup. Reflection and the diagnostic barrier are not shipped in
the test. Local evidence is in ignored `TestResults/local/` logs:

- Baseline: `tests-20261216-130722-25064.log` — 2 passed.
- Forced ordering: `tests-20261216-130832-44612.log` — 1 passed, 1 failed at the exception assertion.
- Corrected ownership/retirement selection: `tests-20261216-130914-32268.log` — 18 passed, none skipped.

## Correction and verification

The permanent test signals inside the throwing provisioning cancellation callback
and awaits that signal before releasing provisioning. The callback must therefore
execute, independently of thread-pool scheduling. All signals run continuations
asynchronously; every wait has a timeout.

The full startup/provision/environment/prompt journey remains. Assertions cover
held provisioning after cancellation, prompt cancellation despite the child
failure, pending environment work after both children retire, completed startup
and connection tasks, stable retirement task identity, and the original exception
instance at both Python and shell ownership boundaries. Production coordination
already starts all retirements and drains them together; no production change is
needed for this reproduced failure.

Local verification uses `scripts/run_tests.py` serially with the filter
`FullyQualifiedName~ShellActivation|FullyQualifiedName~ShellHelperRetirement|FullyQualifiedName~ShellWorkRetirement|FullyQualifiedName~PythonCancellationOrdering|FullyQualifiedName~PythonPanelRetirement`,
`--timeout 600 --lock-timeout 60`. Linux fast-rest and aggregate evidence belongs
to the final PR's CI run. No UI or independent customer acceptance is claimed.
