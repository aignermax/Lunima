"""Where the guards read their rule sources: a checkout's working tree, or its git index."""
import pathlib
import subprocess

from . import inventory
from .common import SetupError


class Repo(object):
    """Repository root plus lazily loaded, cached rule sources read from the working tree."""

    def __init__(self, root):
        self.root = pathlib.Path(root)
        self._cache = {}

    def cached(self, key, loader):
        if key not in self._cache:
            self._cache[key] = loader()
        return self._cache[key]

    def read(self, relative):
        """Text of a repository-relative file; raises OSError or UnicodeError."""
        return (self.root / relative).read_text(encoding="utf-8-sig")

    def read_text(self, relative):
        try:
            return self.read(relative)
        except (OSError, UnicodeError) as error:
            raise SetupError("cannot read %s: %s" % (relative, error))

    def inventory(self):
        def load():
            try:
                return inventory.load(self.read)
            except inventory.InventoryError as error:
                raise SetupError(str(error))
        return self.cached("inventory", load)


class IndexRepo(Repo):
    """Reads rule sources from the git index, so --staged judges staged code by staged rules."""

    def read(self, relative):
        shown = subprocess.run(["git", "-C", str(self.root), "show", ":" + relative],
                               stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        if shown.returncode != 0:
            raise OSError("not in the index: %s" % shown.stderr.decode("utf-8", errors="replace").strip())
        return shown.stdout.decode("utf-8-sig").replace("\r\n", "\n")
