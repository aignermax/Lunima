#!/usr/bin/env python3
"""Publish the Lunima web app and serve it locally, or boot-test it in headless Chrome.

Usage::

    python3 scripts/web/run_web.py                 # publish, serve on :8080, open the browser
    python3 scripts/web/run_web.py --no-publish    # serve the last publish again
    python3 scripts/web/run_web.py --smoke         # publish, then boot-test headless (CI)

Publishing needs the ``wasm-tools`` workload once (``dotnet workload install wasm-tools``):
Skia and HarfBuzz are linked into the app's WebAssembly binary. The smoke test needs Node.js,
Google Chrome (or ``CHROME_PATH``) and ``npm ci --prefix scripts/web``.

Exit code: 0 success, 1 publish or smoke test failed, 2 a prerequisite is missing.
"""
from __future__ import annotations

import argparse
import functools
import http.server
import shutil
import subprocess
import sys
import threading
import webbrowser
from pathlib import Path
from typing import List, Optional, Sequence

ROOT = Path(__file__).resolve().parents[2]
PROJECT = ROOT / "CAP.Browser" / "CAP.Browser.csproj"
DEFAULT_OUTPUT = ROOT / "artifacts" / "web"
SMOKE_SCRIPT = Path(__file__).resolve().parent / "smoke_web_app.mjs"
SMOKE_MODULES = Path(__file__).resolve().parent / "node_modules"
DEFAULT_PORT = 8080
SMOKE_TIMEOUT_SECONDS = 180
WORKLOAD_HINT = "Install the WebAssembly build tools once: dotnet workload install wasm-tools"
# The runtime fetches these by extension; Python's table lacks some or maps them too loosely.
MIME_TYPES = {
    ".wasm": "application/wasm",
    ".js": "text/javascript",
    ".mjs": "text/javascript",
    ".json": "application/json",
    ".dat": "application/octet-stream",
    ".dll": "application/octet-stream",
    ".pdb": "application/octet-stream",
}


def publish_command(output: Path) -> List[str]:
    """The dotnet command that publishes the web app into ``output``."""
    return ["dotnet", "publish", str(PROJECT), "-c", "Release", "-o", str(output), "-nologo"]


def publish(output: Path) -> bool:
    """Publishes the app; prints the workload hint when the WebAssembly tools are missing."""
    print(f"Publishing the web app to {output} …", flush=True)
    result = subprocess.run(publish_command(output), cwd=ROOT, text=True, capture_output=True)
    if result.returncode == 0:
        return True
    print(result.stdout[-6000:], result.stderr[-3000:], sep="\n", file=sys.stderr)
    if "wasm-tools" in result.stdout + result.stderr:
        print(WORKLOAD_HINT, file=sys.stderr)
    return False


class WebAppRequestHandler(http.server.SimpleHTTPRequestHandler):
    """Static file handler with WebAssembly MIME types and no caching between publishes."""

    extensions_map = {**http.server.SimpleHTTPRequestHandler.extensions_map, **MIME_TYPES}

    def end_headers(self) -> None:
        self.send_header("Cache-Control", "no-store")
        super().end_headers()

    def log_message(self, format: str, *args: object) -> None:  # noqa: A002 - base signature
        if args and str(args[1]).startswith(("4", "5")):
            super().log_message(format, *args)


def create_server(site: Path, port: int) -> http.server.ThreadingHTTPServer:
    """An HTTP server for ``site`` on localhost; port 0 picks a free port."""
    handler = functools.partial(WebAppRequestHandler, directory=str(site))
    return http.server.ThreadingHTTPServer(("127.0.0.1", port), handler)


def run_smoke(server: http.server.ThreadingHTTPServer, screenshot: Path) -> int:
    """Boots the served app in headless Chrome through smoke_web_app.mjs."""
    if shutil.which("node") is None:
        print("Node.js is required for --smoke.", file=sys.stderr)
        return 2
    if not SMOKE_MODULES.is_dir():
        print("Run once: npm ci --prefix scripts/web", file=sys.stderr)
        return 2
    url = f"http://127.0.0.1:{server.server_address[1]}/"
    threading.Thread(target=server.serve_forever, daemon=True).start()
    try:
        screenshot.parent.mkdir(parents=True, exist_ok=True)
        return subprocess.run(["node", str(SMOKE_SCRIPT), url, str(screenshot),
                               str(SMOKE_TIMEOUT_SECONDS)]).returncode
    finally:
        server.shutdown()


def serve(server: http.server.ThreadingHTTPServer, open_browser: bool) -> int:
    """Serves until Ctrl+C."""
    url = f"http://localhost:{server.server_address[1]}/"
    print(f"Lunima web app: {url}  (Ctrl+C to stop)", flush=True)
    if open_browser:
        webbrowser.open(url)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass
    finally:
        server.server_close()
    return 0


def parse_args(argv: Optional[Sequence[str]]) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description=__doc__.split("\n", 1)[0])
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT, help="publish folder")
    parser.add_argument("--port", type=int, default=DEFAULT_PORT, help="local port (serve mode)")
    parser.add_argument("--no-publish", action="store_true", help="serve the existing publish")
    parser.add_argument("--no-open", action="store_true", help="do not open a browser")
    parser.add_argument("--smoke", action="store_true", help="boot-test headless instead of serving")
    parser.add_argument("--screenshot", type=Path, default=DEFAULT_OUTPUT / "smoke.png",
                        help="screenshot written by --smoke")
    return parser.parse_args(argv)


def main(argv: Optional[Sequence[str]] = None) -> int:
    args = parse_args(argv)
    output = args.output.resolve()
    if not args.no_publish and not publish(output):
        return 1
    site = output / "wwwroot"
    if not (site / "index.html").is_file():
        print(f"No published web app in {site}; run without --no-publish.", file=sys.stderr)
        return 2
    if args.smoke:
        return run_smoke(create_server(site, 0), args.screenshot.resolve())
    return serve(create_server(site, args.port), not args.no_open)


if __name__ == "__main__":
    sys.exit(main())
