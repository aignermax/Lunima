# Isolated provisioning journey evidence

Recorded on 2026-12-11 for issue #1764. This verifies provisioning freshness,
not Meep/FDTD physics, UI discoverability or independent customer acceptance.

## Successful final run

Exact command from the repository root:

```powershell
py scripts/run_meep_provisioning_e2e.py
```

- Result: **1 passed, 0 failed, 0 skipped**, launcher exit code 0.
- Test duration: **11.7516598 seconds** (TRX); total launcher duration: **32.7 seconds**.
- Host: Windows, Docker Desktop Linux engine 29.10.1, WSL2 kernel
  `5.15.167.4-microsoft-standard-WSL2`.
- Disposable inner daemon: `docker:29-dind`, Docker Engine 29.10.2,
  Alpine Linux v3.25, linux/amd64. No host socket or host Docker data directory mounted.
- Fixture base: `python:3.12-alpine`; each isolated daemon starts with empty image/container
  inventory. No Meep install. Outer image layers and .NET build outputs were warm.
- Production tag sequence:
  `lunima-meep:3-80b1e526d0c17d54` → `lunima-meep:3-a6d12d77cad033e5` →
  `lunima-meep:3-381435d152cdde04`.
- Containers executed the copied helper and returned `helper-v1`, `helper-v2`,
  `helper-v3`. Reprovisioning v2 invoked only `image inspect`, with zero builds.
- The old running container returned v1 after provisioning v2. After stopping/removing
  it, provisioning v3 removed both obsolete Lunima tags; `foreign-provisioning:keep`
  remained executable and returned v1. Exactly three real builds occurred.
- Local log: `TestResults/local/tests-20261211-213413-7920.log`;
  structured output: `TestResults/local/meep-provisioning.trx` (ignored local artifacts).

## Regression sensitivity

Temporarily replaced the production `EnsureImageAsync` content-derived assignment
with `_imageTag ??= "lunima-meep:3";`, then ran the same launcher command. No mocks
or fake Docker results were substituted. The production file was restored byte-for-byte
in a `finally` block and rebuilt before the successful final run above.

Result: **0 passed, 1 failed, 0 skipped**, launcher exit code 1, total 52.1 seconds.
The assertion executing the second container expected `helper-v2` but received
`helper-v1`. This demonstrates detection of the original stale-code failure, beyond
merely comparing host hashes or tags. Log:
`TestResults/local/tests-20261211-213041-31072.log`.

## Focused supporting checks

```powershell
dotnet build UnitTests/UnitTests.csproj --nologo -v q -m:1
py scripts/run_tests.py --filter 'FullyQualifiedName~MeepImageIdentityTests|FullyQualifiedName~MeepImageProvisioningTests|FullyQualifiedName~FdtdDockerContextShippedTests' --lock-timeout 1500 --timeout 300
py -m unittest scripts.tests.test_meep_provisioning_e2e
```

Build ran under the repository's shared lock with `DOTNET_PROCESSOR_COUNT=2` and
a 300-second timeout: 0 errors, 540 warnings, 25.95 seconds. Supporting .NET tests:
**19 passed, 0 failed, 0 skipped**, 303 ms. Launcher safety tests: **3 passed**,
0.004 seconds, bounded by a 30-second subprocess timeout. These check rejection of
a mismatched daemon identity, context/TLS/Buildx isolation and owned-resource cleanup after
test failure. LF/CRLF and unlisted production COPY inputs remain covered by existing tests.

The first exploratory scenario passed, but its verbose console format was rejected
by the shared helper's success parser. The launcher now uses the helper's expected
minimal format and retains detailed output in TRX; that exploratory command is not
counted as successful acceptance.

`fdtd_setup.py` is not present in this checkout's production COPY list (#1759 is
not integrated here). The fixture derives all copied names from the production list,
so integration adds it automatically. Native Linux/macOS host runs and real Meep
physics were not executed. No new product threshold or UX decision was required;
the timeouts only bound this opt-in test's resource lifetime.
