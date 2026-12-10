"""Resolve and validate release source identity before publication."""
import json
import os
from pathlib import Path
import re
import subprocess
import xml.etree.ElementTree as ET

from scripts.release.build_version import PREVIEW_BRANCH, parse_preview, parse_stable
from scripts.release.sign_manifest import (validate_commit, validate_identity, validate_preview_identity,
                                           validate_version)


def metadata(event_name, event, environment, version, head, tag_commit, build_version=None):
    """Release identity. ``channel`` is stable or preview (both signed) or manual (unsigned)."""
    validate_version(version)
    validate_commit(head)
    if event_name == "repository_dispatch":
        payload = event["client_payload"]
        tag, expected = payload["tag"], payload["sha"]
        if payload["version"] != version:
            raise ValueError("Dispatched version does not match the checked-out project")
    elif event_name == "push" and environment.get("GITHUB_REF_TYPE") == "tag":
        tag, expected = environment["GITHUB_REF_NAME"], environment["GITHUB_SHA"]
    elif event_name == "workflow_dispatch":
        expected = environment["GITHUB_SHA"]
        run = environment["GITHUB_RUN_NUMBER"]
        if head != expected or not re.fullmatch(r"[0-9]+", run):
            raise ValueError("Manual build source identity is invalid")
        if environment.get("GITHUB_REF") == PREVIEW_BRANCH:
            return preview_metadata(version, build_version, run, head, expected)
        return dict(version=version, tag=f"v{version}-build.{run}", commit=head,
                    expected_commit=expected, tag_commit="", stable="false", channel="manual")
    else:
        raise ValueError("Unsupported release trigger")
    validate_identity(version, tag, head, expected, tag_commit)
    return dict(version=version, tag=tag, commit=head, expected_commit=expected,
                tag_commit=tag_commit, stable="true", channel="stable")


def preview_metadata(project_version, build_version, run, head, expected):
    """A dev preview carries the version the build jobs stamped; its number is this run's."""
    if not build_version:
        raise ValueError("A preview release needs the build version")
    base, number = parse_preview(build_version)
    if base < parse_stable(project_version):
        raise ValueError("A preview must lead up to a release at or above the project version")
    if str(number) != run:
        raise ValueError("Preview number does not match this workflow run")
    tag = "v" + build_version
    validate_preview_identity(build_version, tag, head, expected)
    return dict(version=build_version, tag=tag, commit=head, expected_commit=expected,
                tag_commit="", stable="false", channel="preview")


RELEASE_BRANCH = "origin/main"


def require_signable_source(result, ref, is_on_main):
    """Only sources that went through review get the publisher signature.

    A stable release must be a commit already on main (a v* tag pushed on any other commit is
    refused), a preview must come from a run on dev. ``is_on_main(commit)`` answers whether the
    commit is an ancestor of origin/main. Unsigned manual builds are not restricted.
    """
    channel = result["channel"]
    if channel == "stable" and not is_on_main(result["commit"]):
        raise ValueError("A stable release must be built from a commit on main")
    if channel == "preview" and ref != PREVIEW_BRANCH:
        raise ValueError("A preview must be built from dev")
    return result


def is_ancestor_of_main(commit):
    subprocess.check_call(["git", "fetch", "--no-tags", "--quiet", "origin",
                           "+refs/heads/main:refs/remotes/origin/main"])
    return subprocess.run(["git", "merge-base", "--is-ancestor", commit, RELEASE_BRANCH]).returncode == 0


def git_commit(reference):
    return subprocess.check_output(["git", "rev-parse", "--verify", reference + "^{commit}"],
                                   text=True).strip()


def main():
    project = ET.parse("CAP.Desktop/CAP.Desktop.csproj")
    versions = [element.text for element in project.iter("Version")]
    if len(versions) != 1:
        raise ValueError("Expected one project version")
    version = versions[0]
    validate_version(version)
    event = json.loads(Path(os.environ["GITHUB_EVENT_PATH"]).read_text(encoding="utf-8"))
    event_name = os.environ["GITHUB_EVENT_NAME"]
    tag_commit = None if event_name == "workflow_dispatch" else git_commit("refs/tags/v" + version)
    result = metadata(event_name, event, os.environ, version, git_commit("HEAD"), tag_commit,
                      os.environ.get("BUILD_VERSION"))
    require_signable_source(result, os.environ.get("GITHUB_REF", ""), is_ancestor_of_main)
    with Path(os.environ["GITHUB_OUTPUT"]).open("a", encoding="utf-8") as output:
        output.write("".join(f"{key}={value}\n" for key, value in result.items()))


if __name__ == "__main__":
    main()
