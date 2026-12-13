# FDTD diagnostics

The run status keeps a **Details** action beside the existing status text in both
component windows. It opens the saved solver log through the platform file launcher.
This keeps Peter's workflow uninterrupted and gives Mirko inspectable diagnostics.

`Issue1784FdtdLoggingTests` clicks the actual run button, drives the Docker boundary
with 16 ranks' worth of captured progress/warnings, and verifies both success and
the no-guided-light error. It checks one Docker run, rejection of a repeated command
while busy, at most five console lines, temporary-directory cleanup, retained output,
and the Details file-launch target.

The observed pair of runs cannot be attributed conclusively to one physical click
from timestamps alone. The button has one command binding; the missing busy check
in the workflow allowed repeated command execution to queue another solve. The
regression exercises that path without introducing a debounce interval.

Logs are stored under the user's local application data directory, `Lunima/logs/fdtd`.
The issue specifies no retention duration or size limit; no automatic deletion policy
is introduced. Changing `fdtd_sparams.py` changes the content-derived Meep image tag,
so the next local run requires the expected one-time rebuild.

## Screenshots

Synthetic Docker results in the real component settings dialog:

![Error remains readable with Details available](error.png)

![Successful run retains Details](success.png)

No live MPI solve or paid cloud job is used by these tests. Native file opening on
macOS/Linux and real MPI warning volume remain manual checks.

## Verification

- Windows desktop build: `dotnet build CAP.Desktop/CAP.Desktop.csproj --nologo -v q -m:1`.
- 61 focused .NET tests: logging/button journey, log storage, instance recompute,
  cloud confirmation, definition backend selection, Docker cancellation, shared
  memory sizing and image identity.
- 14 Python tests across `test_fdtd_logging.py`, `test_fdtd_sparams_undefined.py`
  and `test_fdtd_sparams_3d.py`, each file run separately.
- The backend-warning regression fails against the original Python bridge.
- Removing only the workflow busy guard makes both UI regression cases fail at
  the repeated command invocation; restoring it passes both cases.

The lifetime regression checks the single start entry before invalidating the
document or stopping the window, then verifies that completion adds no entries.
This covers local/cloud runs and both successful and throwing backends, preserving
the prohibition on obsolete status, notifications and errors while allowing the
required start message.

Review follow-up verification on Windows:

- Desktop build passed with zero warnings and errors.
- 18 focused publication, logging UI and raw-log tests passed.
- `py scripts/run_tests.py --timeout 1800 --lock-timeout 2100`: 12,166 passed,
  12 skipped, zero failures in 11m 51s (default Slow/Heavy exclusions).
- `py scripts/check_source_size.py` and `git diff --check` passed.
- macOS/Linux and real MPI execution were not rerun.
