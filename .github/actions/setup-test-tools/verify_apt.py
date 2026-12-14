"""Linux CI smoke test of the actual action step, including its archive cache."""
import hashlib
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import os
from pathlib import Path
import subprocess
import sys
import tempfile
from threading import Thread
import textwrap


def run(command, **kwargs):
    return subprocess.run(command, check=True, timeout=900, **kwargs)


class ForbiddenFeed(BaseHTTPRequestHandler):
    requests = 0

    def do_GET(self):
        type(self).requests += 1
        self.send_error(403)

    def log_message(self, *_):
        pass


def verify(simulation):
    action = Path(__file__).with_name("action.yml")
    step = action.read_text().split("      id: apt\n", 1)[1].split("      run: |\n", 1)[1]
    step = textwrap.dedent(step.split("\n    # Saved only", 1)[0])
    step = step.replace("${{ inputs.simulation-tools }}", simulation)
    step = step.replace("${{ github.action_path }}", str(action.parent.resolve()))
    packages = ["klayout", "ngspice"] if simulation == "true" else ["klayout"]
    source = Path("/etc/apt/sources.list.d/lunima-test-403.list")
    if source.exists():
        raise RuntimeError(f"Refusing to overwrite {source}")
    originals = {p: p.read_bytes() for p in Path("/etc/apt").rglob("*") if p.is_file()}
    server = ThreadingHTTPServer(("127.0.0.1", 0), ForbiddenFeed)
    Thread(target=server.serve_forever, daemon=True).start()
    try:
        feed = f"deb http://127.0.0.1:{server.server_port}/ubuntu noble main\n"
        run(["sudo", "tee", str(source)], input=feed, text=True)
        import urllib.error
        import urllib.request
        try:
            urllib.request.urlopen(f"http://127.0.0.1:{server.server_port}/ubuntu", timeout=10)
            raise AssertionError("Expected the fixture's HTTP 403")
        except urllib.error.HTTPError as error:
            assert error.code == 403
        baseline_requests = ForbiddenFeed.requests
        with tempfile.TemporaryDirectory(prefix="apt-cache-proof-") as temporary:
            home = Path(temporary)
            output = home / "output"
            env = dict(os.environ, HOME=str(home), GITHUB_OUTPUT=str(output), QT_QPA_PLATFORM="offscreen")
            run(["sudo", "apt-get", "clean"])
            run(["bash", "-c", step], env=env)
            archives = home / "apt-debs"
            assert list(archives.glob("klayout_*.deb")), "Cold install must populate the archive cache"
            digest = {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in archives.glob("*.deb")}
            assert "changed=true" in output.read_text()
            # Remove only the requested tools so the warm run must really reinstall them.
            run(["sudo", "apt-get", "remove", "-y", *packages])
            run(["sudo", "apt-get", "clean"])
            output.write_text("")
            run(["bash", "-c", step], env=env)
            assert not output.read_text(), "Unchanged archives should not be saved again"
            assert digest == {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in archives.glob("*.deb")}
            # A corrupt cached archive must be replaced using apt's signed package hashes.
            next(archives.glob("klayout_*.deb")).write_bytes(b"corrupt cached package")
            run(["sudo", "apt-get", "remove", "-y", *packages])
            run(["sudo", "apt-get", "clean"])
            run(["bash", "-c", step], env=env)
            assert "changed=true" in output.read_text()
            assert digest == {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in archives.glob("*.deb")}
        assert ForbiddenFeed.requests == baseline_requests, "apt contacted the unrelated feed"
        assert all(p.read_bytes() == content for p, content in originals.items())
        run(["klayout", "-v"])
        if simulation == "true":
            run(["ngspice", "--version"])
        print(f"PASS: {packages}, cold/warm/corrupt caches, unrelated 403, original sources preserved", flush=True)
    finally:
        run(["sudo", "rm", "-f", str(source)])
        server.shutdown()
        server.server_close()


if __name__ == "__main__":
    verify(sys.argv[1])
