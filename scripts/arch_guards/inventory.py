"""Reads the architecture analyzer's own ownership inventory, so the guards never fork it.

Source of truth: Tools/Lunima.ArchitectureAnalyzers/Repository*.cs. The guards parse the
`yield return new("Name", RepositoryModules.X)` entries and the allowed module edges.
"""
import pathlib
import re

ANALYZER_DIR = "Tools/Lunima.ArchitectureAnalyzers"
NAMESPACE_FILES = ("RepositoryModelNamespaces.cs", "RepositoryPresentationNamespaces.cs")
TYPE_FILES = ("RepositoryTypeOwnership.cs", "RepositoryBoundaryOwnership.cs")
EXTERNAL_FILES = ("RepositoryExternalAssemblies.cs",)

# Packages whose root namespace differs from their assembly name (assembly -> namespace).
NAMESPACE_ALIASES = {
    "Microsoft.Extensions.Logging": "Microsoft.Extensions.Logging.Abstractions",
    "NCalc": "NCalc.Core",
}

_CONSTANT = re.compile(r'const\s+string\s+(\w+)\s*=\s*"([^"]+)"')
_ENTRY = re.compile(r'yield\s+return\s+new\s*\(\s*"([^"]+)"\s*,\s*RepositoryModules\.(\w+)\s*\)')
_EDGE = re.compile(r'yield\s+return\s+\(\s*(\w+)\s*,\s*(\w+)\s*\)')


class InventoryError(Exception):
    """The analyzer inventory could not be read; guards that need it are skipped."""


class Inventory(object):
    def __init__(self, namespaces, types, externals, edges):
        self.namespaces = namespaces
        self.types = types
        self.externals = externals
        self.edges = edges

    def allows(self, source, target):
        return source == target or (source, target) in self.edges

    def type_module(self, namespace, name):
        """ArchitectureDependencyCollector.Module: exact type entry, else exact namespace entry."""
        full = (namespace + "." + name) if namespace else name
        return self.types.get(full) or self.namespaces.get(namespace)

    def import_modules(self, directive):
        """Modules a using directive can bring into scope; empty when the guard cannot tell.

        A repository namespace may also hold types with their own ownership entry, so any of
        those modules is a legitimate reason for the import.
        """
        target = directive.target
        if (directive.is_static or directive.alias) and target in self.types:
            return {self.types[target]}
        namespace = target
        if namespace not in self.namespaces and (directive.is_static or directive.alias):
            namespace = target.rsplit(".", 1)[0]
        if namespace in self.namespaces:
            modules = {self.namespaces[namespace]}
            modules.update(module for name, module in self.types.items()
                           if name.rsplit(".", 1)[0] == namespace)
            return modules
        external = self.external_module(target)
        return {external} if external else set()

    def external_module(self, namespace):
        best = None
        for prefix, module in self.externals.items():
            if namespace == prefix or namespace.startswith(prefix + "."):
                if best is None or len(prefix) > len(best[0]):
                    best = (prefix, module)
        return best[1] if best else None


def load(root):
    directory = pathlib.Path(root) / ANALYZER_DIR
    try:
        constants = dict(_CONSTANT.findall(_read(directory / "RepositoryModules.cs")))
        edges = set()
        for source, target in _EDGE.findall(_read(directory / "RepositoryModules.cs")):
            edges.add((constants[source], constants[target]))
        namespaces = _entries(directory, NAMESPACE_FILES, constants)
        types = _entries(directory, TYPE_FILES, constants)
        externals = _entries(directory, EXTERNAL_FILES, constants)
    except (OSError, KeyError, UnicodeError) as error:
        raise InventoryError("cannot read the analyzer inventory in %s: %s" % (ANALYZER_DIR, error))
    for namespace, assembly in NAMESPACE_ALIASES.items():
        if assembly in externals:
            externals.setdefault(namespace, externals[assembly])
    if not namespaces or not edges:
        raise InventoryError("the analyzer inventory in %s is empty or changed shape" % ANALYZER_DIR)
    return Inventory(namespaces, types, externals, edges)


def _entries(directory, names, constants):
    entries = {}
    for name in names:
        for key, constant in _ENTRY.findall(_read(directory / name)):
            entries[key] = constants[constant]
    return entries


def _read(path):
    return path.read_text(encoding="utf-8-sig")
