"""Install test tools using an isolated view of the runner's Ubuntu sources."""
from pathlib import Path
import re
import subprocess
import sys
import tempfile
from urllib.parse import urlsplit


AZURE = re.compile(r"https?://azure\.archive\.ubuntu\.com/ubuntu(?=/|\s|$)")
OPTIONS = ["-o", "Acquire::Retries=2", "-o", "Acquire::http::Timeout=30",
           "-o", "Acquire::https::Timeout=30", "-o", "APT::Update::Error-Mode=any"]


def ubuntu_uri(uri):
    parsed = urlsplit(uri)
    host = parsed.hostname or ""
    return (parsed.scheme in ("http", "https")
            and (host in ("archive.ubuntu.com", "security.ubuntu.com", "ports.ubuntu.com")
                 or host.endswith(".archive.ubuntu.com"))
            and parsed.path.rstrip("/") in ("/ubuntu", "/ubuntu-ports")
            and not parsed.query and not parsed.fragment and not parsed.username)


def scoped_uri(uri, destination):
    if ubuntu_uri(uri):
        return uri
    if uri.startswith("mirror+file:"):
        source = Path(uri.removeprefix("mirror+file:"))
        lines = [line for line in source.read_text().splitlines()
                 if line.split() and ubuntu_uri(line.split()[0])]
        if lines:
            mirror = destination / f"mirror-{len(list(destination.glob('mirror-*')))}.txt"
            mirror.write_text("\n".join(lines) + "\n")
            return f"mirror+file:{mirror}"
    return None


def filter_sources(content, deb822, destination):
    if not deb822:
        selected = []
        for line in content.splitlines(keepends=True):
            match = re.match(r"\s*deb(?:-src)?\s+(?:\[[^\]]*\]\s+)?(\S+)", line)
            if match and (uri := scoped_uri(match[1], destination)):
                selected.append(line[:match.start(1)] + uri + line[match.end(1):])
        return "".join(selected)
    selected = []
    for stanza in re.split(r"\n\s*\n", content):
        match = re.search(r"^URIs:[^\n]*(?:\n[ \t]+[^\n]*)*", stanza, re.MULTILINE | re.IGNORECASE)
        if not match:
            continue
        uris = [scoped_uri(uri, destination) for uri in match[0].split(":", 1)[1].split()]
        uris = [uri for uri in uris if uri]
        if uris:
            selected.append(stanza[:match.start()] + "URIs: " + " ".join(uris) + stanza[match.end():])
    return "\n\n".join(selected) + "\n" if selected else ""


def prepare_sources(apt_root, destination):
    parts = destination / "sources.list.d"
    parts.mkdir()
    sources = [apt_root / "sources.list"]
    sources += sorted((apt_root / "sources.list.d").glob("*.list"))
    sources += sorted((apt_root / "sources.list.d").glob("*.sources"))
    for index, source in enumerate(sources):
        if source.is_file():
            content = filter_sources(source.read_text(), source.suffix == ".sources", destination)
            if content:
                (parts / f"{index}{source.suffix}").write_text(content)
    if not list(parts.iterdir()):
        raise RuntimeError("No required Ubuntu package sources found")
    return parts


def fallback(destination):
    for path in destination.rglob("*"):
        if path.is_file() and (path.suffix in (".list", ".sources") or path.name.startswith("mirror-")):
            original = path.read_text()
            updated = AZURE.sub("https://archive.ubuntu.com/ubuntu", original)
            if updated != original:
                path.write_text(updated)


def install(packages, apt_root=Path("/etc/apt")):
    with tempfile.TemporaryDirectory(prefix="test-tool-apt-") as temporary:
        root = Path(temporary)
        # apt's unprivileged downloader must be able to traverse the temporary view.
        root.chmod(0o755)
        parts = prepare_sources(apt_root, root)
        lists = root / "lists"
        lists.mkdir()
        options = OPTIONS + ["-o", "Dir::Etc::sourcelist=/dev/null",
                             "-o", f"Dir::Etc::sourceparts={parts}",
                             "-o", f"Dir::State::lists={lists}"]
        apt = ["apt-get", *options]
        for attempt in range(2):
            try:
                subprocess.run(["timeout", "--kill-after=15s", "120s", *apt, "update"], check=True)
                subprocess.run(["timeout", "--kill-after=15s", "180s", *apt, "install",
                                "--download-only", "-y", "--no-install-recommends", *packages], check=True)
                break
            except subprocess.CalledProcessError:
                if attempt:
                    raise
                print("Retrying Ubuntu packages through the canonical archive mirror.", flush=True)
                fallback(root)
        # Never put dpkg under the download wall-clock timeout.
        subprocess.run([*apt, "install", "--no-download", "-y", "--no-install-recommends", *packages], check=True)


if __name__ == "__main__":
    install(sys.argv[1:])
