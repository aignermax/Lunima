"""Check that failed isolation and failed tests cannot target or clean the outer inventory."""
import contextlib
import io
import json
import os
import sys
import unittest
from unittest import mock

from scripts import run_tests

with mock.patch.dict(sys.modules, {"run_tests": run_tests}):
    from scripts import run_meep_provisioning_e2e as runner


class MeepProvisioningLauncherTests(unittest.TestCase):
    def test_inherited_context_and_tls_cannot_override_isolated_host(self):
        with mock.patch.dict(os.environ, {"DOCKER_CONTEXT": "personal", "DOCKER_HOST": "tcp://personal:2375",
                                          "DOCKER_TLS_VERIFY": "1", "DOCKER_CERT_PATH": "/personal",
                                          "BUILDX_BUILDER": "remote", "BUILDX_CONFIG": "/personal/buildx",
                                          "DOCKER_CONFIG": "/personal/docker"}):
            environment = runner.isolated_environment("tcp://127.0.0.1:12345", "/disposable/config")
        self.assertEqual("tcp://127.0.0.1:12345", environment["DOCKER_HOST"])
        self.assertEqual("/disposable/config", environment["DOCKER_CONFIG"])
        for key in ("DOCKER_CONTEXT", "DOCKER_TLS_VERIFY", "DOCKER_CERT_PATH", "BUILDX_BUILDER", "BUILDX_CONFIG"):
            self.assertNotIn(key, environment)

    def test_wrong_daemon_identity_prevents_test_launch_but_cleans_owned_daemon(self):
        calls, launch = self.run_launcher(labels=[], expected_error=True)
        launch.assert_not_called()
        self.assert_owned_cleanup(calls)

    def test_test_failure_propagates_and_cleans_only_owned_daemon(self):
        calls, launch = self.run_launcher(labels=["lunima.provisioning-test=" + "a" * 32])
        command, environment, timeout = launch.call_args.args
        self.assertIn("FullyQualifiedName~MeepImageDockerJourneyTests", command)
        self.assertEqual("tcp://127.0.0.1:12345", environment["LUNIMA_DOCKER_TEST_HOST"])
        self.assertEqual(runner.TEST_TIMEOUT, timeout)
        self.assert_owned_cleanup(calls)

    def assert_owned_cleanup(self, calls):
        name = "lunima-provisioning-daemon-" + "a" * 32
        self.assertEqual(("stop", "--time", "10", name), calls[-2])
        self.assertEqual(("rm", "--volumes", name), calls[-1])
        self.assertFalse(any("prune" in call or "--force" in call or "-f" in call for call in calls))

    def run_launcher(self, labels, expected_error=False):
        calls = []

        def docker(*args, **kwargs):
            calls.append(args)
            if args[0] == "inspect":
                return json.dumps([{"NetworkSettings": {"Ports": {"2375/tcp": [{"HostPort": "12345"}]}}}])
            if args[0] == "info":
                return json.dumps({"Labels": labels, "ServerVersion": "test", "OperatingSystem": "test",
                                   "Architecture": "x86_64"})
            return ""

        with mock.patch.object(runner, "docker", side_effect=docker), \
                mock.patch.object(runner.uuid, "uuid4", return_value=mock.Mock(hex="a" * 32)), \
                mock.patch.object(runner.run_tests, "test_lock"), \
                mock.patch.object(runner.run_tests, "run", return_value=1) as launch, \
                contextlib.redirect_stdout(io.StringIO()):
            if expected_error:
                with self.assertRaisesRegex(RuntimeError, "identity mismatch"):
                    runner.run()
            else:
                self.assertEqual(1, runner.run())
        return calls, launch


if __name__ == "__main__":
    unittest.main()
