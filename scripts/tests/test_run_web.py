"""The local web-app runner serves WebAssembly correctly and refuses a missing publish."""
import contextlib
import importlib.util
import io
import pathlib
import tempfile
import threading
import unittest
import urllib.request


SCRIPT = pathlib.Path(__file__).resolve().parents[1] / "web" / "run_web.py"
spec = importlib.util.spec_from_file_location("run_web", SCRIPT)
run_web = importlib.util.module_from_spec(spec)
spec.loader.exec_module(run_web)


class RunWebTests(unittest.TestCase):
    def test_publish_command_targets_the_browser_project_in_release(self):
        command = run_web.publish_command(pathlib.Path("out"))
        self.assertEqual(["dotnet", "publish"], command[:2])
        self.assertIn(str(run_web.PROJECT), command)
        self.assertEqual("Release", command[command.index("-c") + 1])
        self.assertTrue(run_web.PROJECT.is_file(), "CAP.Browser project moved")

    def test_server_sends_wasm_mime_type_without_caching(self):
        with tempfile.TemporaryDirectory() as site:
            pathlib.Path(site, "dotnet.native.wasm").write_bytes(b"\0asm")
            server = run_web.create_server(pathlib.Path(site), 0)
            threading.Thread(target=server.serve_forever, daemon=True).start()
            try:
                url = f"http://127.0.0.1:{server.server_address[1]}/dotnet.native.wasm"
                with urllib.request.urlopen(url) as response:
                    self.assertEqual("application/wasm", response.headers["Content-Type"])
                    self.assertEqual("no-store", response.headers["Cache-Control"])
            finally:
                server.shutdown()
                server.server_close()

    def test_serving_without_a_publish_reports_a_missing_prerequisite(self):
        with tempfile.TemporaryDirectory() as output, contextlib.redirect_stderr(io.StringIO()):
            code = run_web.main(["--no-publish", "--no-open", "--output", output])
        self.assertEqual(2, code)


if __name__ == "__main__":
    unittest.main()
