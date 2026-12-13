"""Mirror of CrossPlatformProcessLaunchTests: launch processes only through the shared abstractions.

The allowlist is read from the test itself, so the hook and the test cannot drift apart.
"""
import re

from .common import Finding, SetupError, is_shipping_csharp

NAME = "process-launch"
AUTHORITY = ("UnitTests/Architecture/CrossPlatformProcessLaunchTests.cs "
             "(fails the xUnit check; rule in CLAUDE.md section 1.2)")
TEST_FILE = "UnitTests/Architecture/CrossPlatformProcessLaunchTests.cs"

_ALLOWLIST_BLOCK = re.compile(r"AllowedDirectLaunchFiles\s*=\s*new[^{]*\{(.*?)\};", re.S)
_ALLOWED_FILE = re.compile(r'^\s*"([^"]+\.cs)"\s*,', re.M)


def allowed_files(repo):
    def load():
        match = _ALLOWLIST_BLOCK.search(repo.read_text(TEST_FILE))
        if not match:
            raise SetupError("AllowedDirectLaunchFiles not found in " + TEST_FILE)
        return frozenset(path.lower() for path in _ALLOWED_FILE.findall(match.group(1)))
    return repo.cached("process-launch-allowlist", load)


def check(source, repo):
    if not is_shipping_csharp(source.path):
        return []
    allowed = source.path.lower() in allowed_files(repo)
    findings = []
    for number, line in enumerate(source.text.splitlines(), 1):
        trimmed = line.lstrip()
        if trimmed.startswith("//") or trimmed.startswith("*"):
            continue
        if 'Process.Start("' in line:
            findings.append(Finding(NAME, number,
                                    'Process.Start("...") hardcodes an executable. Open URLs/files through '
                                    "IUrlLauncher; run tools through ProcessLaunchFactory.TryBuild(...).",
                                    AUTHORITY))
        if not allowed and "new ProcessStartInfo" in line:
            findings.append(Finding(NAME, number,
                                    "new ProcessStartInfo outside the sanctioned launchers. Build it with "
                                    "ProcessLaunchFactory.TryBuild(...) (tools) or use IUrlLauncher (URLs/files); "
                                    "do not extend the test's allowlist.", AUTHORITY))
    return findings
