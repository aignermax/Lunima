"""Version numbers a Build & Publish run stamps into every artifact.

Three channels:

* stable  - a ``vX.Y.Z`` tag (push or dispatch): the project's ``<Version>``, unchanged.
* preview - a manual run on ``dev``: ``X.Y.Z-dev.N`` with N = the workflow run number.
  X.Y.Z is the project version when dev already carries an unreleased ``X.Y.0`` bump,
  otherwise the minor after the newest stable tag, so a preview always sorts ABOVE the
  last stable release (SemVer ranks ``0.24.0-dev.N`` below ``0.24.0``).
* manual  - a manual run on any other ref: the project version, unsigned ``-build.N`` page.

Windows Installer compares only major.minor.build (each <= 255.255.65535) and has no
pre-release label, so a preview needs its own numeric product version that sorts between
the previous stable release and the next one (``msi_version``):

    stable  X.Y.Z         -> X.Y.Z                      (unchanged; Z < 10000)
    preview X.Y.0-dev.N   -> X.(Y-1).(10000 + N)        (Y >= 1)
    preview X.0.0-dev.N   -> (X-1).255.(10000 + N)      (major bump)

so 0.24.0 < 0.24.10053 (0.25.0-dev.53) < 0.24.10054 (0.25.0-dev.54) < 0.25.0, and MajorUpgrade
replaces each with the next. macOS uses the same number as CFBundleVersion, which Launch
Services consults when several Lunima.app copies claim ``lunima://``.
"""
import argparse
import os
from pathlib import Path
import re
import subprocess
import xml.etree.ElementTree as ET

STABLE = re.compile(r"(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)")
PREVIEW = re.compile(r"(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)-dev\.(0|[1-9][0-9]*)")
STABLE_TAG = re.compile(r"v" + STABLE.pattern)
PREVIEW_BRANCH = "refs/heads/dev"
MSI_PREVIEW_BUILD_BASE = 10000
MSI_MAX_MAJOR_MINOR = 255
MSI_MAX_BUILD = 65535


def parse_stable(version):
    match = STABLE.fullmatch(version)
    if not match:
        raise ValueError("A stable major.minor.patch version is required")
    return tuple(int(part) for part in match.groups())


def parse_preview(version):
    match = PREVIEW.fullmatch(version)
    if not match:
        raise ValueError("A preview version X.Y.Z-dev.N is required")
    major, minor, patch, number = (int(part) for part in match.groups())
    return (major, minor, patch), number


def latest_stable(tags):
    """Highest ``vX.Y.Z`` tag; vendor caches, ``-build.N`` and ``-dev.N`` tags never count."""
    versions = [parse_stable(tag[1:]) for tag in tags if STABLE_TAG.fullmatch(tag)]
    return max(versions, default=None)


def preview_base(project_version, latest):
    """The release a preview leads up to: always above ``latest`` and always ``X.Y.0``."""
    project = parse_stable(project_version)
    if project[2] == 0 and (latest is None or project > latest):
        return project
    top = max(project, latest) if latest else project
    return (top[0], top[1] + 1, 0)


def preview_version(project_version, tags, run_number):
    if not re.fullmatch(r"[1-9][0-9]*", str(run_number)):
        raise ValueError("The preview number must be a positive run number")
    major, minor, patch = preview_base(project_version, latest_stable(tags))
    version = f"{major}.{minor}.{patch}-dev.{run_number}"
    msi_version(version)  # fail the run early when the number does not fit the MSI scheme
    return version


def msi_version(version):
    """Numeric Windows Installer ProductVersion (also macOS CFBundleVersion) for ``version``."""
    if STABLE.fullmatch(version):
        major, minor, patch = parse_stable(version)
        if major > MSI_MAX_MAJOR_MINOR or minor > MSI_MAX_MAJOR_MINOR or patch >= MSI_PREVIEW_BUILD_BASE:
            raise ValueError("Stable version does not fit the MSI version scheme")
        return version
    (major, minor, patch), number = parse_preview(version)
    build = MSI_PREVIEW_BUILD_BASE + number
    if patch != 0 or build > MSI_MAX_BUILD or major > MSI_MAX_MAJOR_MINOR or minor > MSI_MAX_MAJOR_MINOR:
        raise ValueError("Preview version does not fit the MSI version scheme")
    if minor > 0:
        return f"{major}.{minor - 1}.{build}"
    if major > 0:
        return f"{major - 1}.{MSI_MAX_MAJOR_MINOR}.{build}"
    raise ValueError("A 0.0.0 preview has no lower MSI version")


def resolve(event_name, ref, project_version, tags, run_number):
    """Version, MSI/bundle version and channel for one workflow run."""
    parse_stable(project_version)
    if event_name == "workflow_dispatch" and ref == PREVIEW_BRANCH:
        version = preview_version(project_version, tags, run_number)
        return dict(version=version, msi_version=msi_version(version), channel="preview")
    channel = "manual" if event_name == "workflow_dispatch" else "stable"
    return dict(version=project_version, msi_version=msi_version(project_version), channel=channel)


def project_version(path="CAP.Desktop/CAP.Desktop.csproj"):
    versions = [element.text for element in ET.parse(path).iter("Version")]
    if len(versions) != 1:
        raise ValueError("Expected one project version")
    return versions[0]


def git_tags():
    return subprocess.check_output(["git", "tag", "--list", "v*"], text=True).split()


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--event", default=os.environ.get("GITHUB_EVENT_NAME", ""))
    parser.add_argument("--ref", default=os.environ.get("GITHUB_REF", ""))
    parser.add_argument("--run-number", default=os.environ.get("GITHUB_RUN_NUMBER", ""))
    args = parser.parse_args()
    result = resolve(args.event, args.ref, project_version(), git_tags(), args.run_number)
    lines = "".join(f"{key}={value}\n" for key, value in result.items())
    print(lines, end="")
    if os.environ.get("GITHUB_OUTPUT"):
        with Path(os.environ["GITHUB_OUTPUT"]).open("a", encoding="utf-8") as output:
            output.write(lines)


if __name__ == "__main__":
    main()
