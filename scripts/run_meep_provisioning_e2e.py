#!/usr/bin/env python3
"""Run the provisioning journey against a fresh, disposable Docker-in-Docker daemon."""
import json
import os
import subprocess
import sys
import tempfile
import time
import uuid

import run_tests


DIND_IMAGE = "docker:29-dind"
START_TIMEOUT = 90
TEST_TIMEOUT = 600
LOCK_TIMEOUT = 1500


def docker(*args, environment=None, timeout=60):
    result = subprocess.run(["docker", *args], env=environment, timeout=timeout,
                            capture_output=True, text=True, check=True)
    return result.stdout.strip()


def isolated_environment(host, config):
    environment = dict(os.environ)
    for key in ("DOCKER_CONTEXT", "DOCKER_TLS_VERIFY", "DOCKER_CERT_PATH", "BUILDX_BUILDER", "BUILDX_CONFIG"):
        environment.pop(key, None)
    environment["DOCKER_HOST"] = host
    environment["DOCKER_CONFIG"] = config
    return environment


def run():
    # Acquire the repository lock before allocating Docker resources or starting a build.
    with run_tests.test_lock(LOCK_TIMEOUT), tempfile.TemporaryDirectory(prefix="lunima-docker-config-") as config:
        token = uuid.uuid4().hex
        name = "lunima-provisioning-daemon-" + token
        started = time.monotonic()
        created = False
        try:
            docker("pull", DIND_IMAGE, timeout=180)
            docker("create", "--name", name, "--privileged",
                   "--publish", "127.0.0.1::2375", "--env", "DOCKER_TLS_CERTDIR=",
                   DIND_IMAGE, "--tls=false", "--label", "lunima.provisioning-test=" + token)
            created = True
            docker("start", name)
            binding = json.loads(docker("inspect", name))[0]["NetworkSettings"]["Ports"]["2375/tcp"][0]
            host = "tcp://127.0.0.1:" + binding["HostPort"]
            environment = isolated_environment(host, config)
            deadline = time.monotonic() + START_TIMEOUT
            while True:
                try:
                    info = json.loads(docker("info", "--format", "{{json .}}", environment=environment, timeout=10))
                    break
                except (subprocess.SubprocessError, json.JSONDecodeError):
                    if time.monotonic() >= deadline:
                        raise TimeoutError("Disposable Docker daemon did not become ready")
                    time.sleep(1)
            if "lunima.provisioning-test=" + token not in info.get("Labels", []):
                raise RuntimeError("Disposable daemon identity mismatch")
            print(f"Isolated Docker: {info['ServerVersion']} / {info['OperatingSystem']} / {info['Architecture']}", flush=True)
            environment.update(LUNIMA_DOCKER_TEST_HOST=host, LUNIMA_DOCKER_TEST_TOKEN=token,
                               DOTNET_PROCESSOR_COUNT="2", DOTNET_CLI_UI_LANGUAGE="en",
                               DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
            command = ["dotnet", "test", str(run_tests.ROOT / "UnitTests" / "UnitTests.csproj"),
                       "--nologo", "-v", "q", "-m:1", "--filter",
                       "FullyQualifiedName~MeepImageDockerJourneyTests",
                       "--logger", "console;verbosity=minimal",
                       "--logger", "trx;LogFileName=meep-provisioning.trx",
                       "--results-directory", str(run_tests.ROOT / "TestResults" / "local")]
            return run_tests.run(command, environment, TEST_TIMEOUT)
        finally:
            if created:
                docker("stop", "--time", "10", name)
                docker("rm", "--volumes", name)
            print(f"Elapsed including daemon setup, build/test and cleanup: {time.monotonic() - started:.1f}s", flush=True)


if __name__ == "__main__":
    try:
        sys.exit(run())
    except (OSError, subprocess.SubprocessError, RuntimeError) as error:
        print(f"Provisioning E2E FAILED (not skipped): {error}", file=sys.stderr)
        sys.exit(1)
