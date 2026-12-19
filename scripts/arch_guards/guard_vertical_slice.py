"""Mirror of VerticalSliceConventionTests: no `using` reach-ins into a sibling feature's namespace.

Feature folders, namespaces and allowed dependencies are read from the test itself.
"""
import re

from .common import Finding, SetupError

NAME = "vertical-slice"
AUTHORITY = ("UnitTests/Architecture/VerticalSliceConventionTests.cs "
             "(fails the xUnit check; rule in AGENTS.md section 1.1)")
TEST_FILE = "UnitTests/Architecture/VerticalSliceConventionTests.cs"

_ENTRY = re.compile(r'\["(\w+)"\]\s*=\s*new\s*\[\]\s*\{(.*?)\}', re.S)
_COMBINE = re.compile(r"Path\.Combine\(([^)]*)\)")
_STRING = re.compile(r'"([^"]*)"')
_PROCESS_IMPORTS = ("CAP_Core.Export.Processes", "CAP_Core.Export.ProcessLaunchFactory")


def _table(text, name):
    match = re.search(name + r"\s*=\s*new\s+Dictionary<[^>]*>\s*\{(.*?)\n\s*\};", text, re.S)
    if not match:
        raise SetupError("%s not found in %s" % (name, TEST_FILE))
    return _ENTRY.findall(match.group(1))


def conventions(repo):
    def load():
        text = repo.read_text(TEST_FILE)
        folders = {}
        for feature, body in _table(text, "FeatureFolders"):
            folders[feature] = ["/".join(_STRING.findall(args)) + "/" for args in _COMBINE.findall(body)]
        namespaces = dict((f, _STRING.findall(body)) for f, body in _table(text, "FeatureNamespaces"))
        allowed = dict((f, _STRING.findall(body)) for f, body in _table(text, "AllowedFeatureDependencies"))
        if not folders or set(folders) != set(namespaces):
            raise SetupError("feature tables in %s changed shape" % TEST_FILE)
        return folders, namespaces, allowed
    return repo.cached("vertical-slice", load)


def is_sibling_import(path, imported, siblings):
    """Port of VerticalSliceConventionTests.IsSiblingImport, including its two exemptions."""
    agent_bridge = path.startswith(("CAP.Avalonia/Services/AgentBridge/",
                                    "CAP.Avalonia/ViewModels/Settings/AgentBridge/", "UnitTests/AgentBridge/"))
    alias = imported.find(" = ")
    if alias >= 0:
        if not agent_bridge:
            return False
        imported = imported[alias + 3:].strip()
    process_consumer = path.startswith(("CAP.Avalonia/Services/AgentBridge/Registration/", "UnitTests/AgentBridge/"))
    if process_consumer and imported in _PROCESS_IMPORTS:
        return False
    return any(imported == ns or imported.startswith(ns + ".") for ns in siblings)


def owning_features(path, folders):
    """Features whose folder holds `path`. Port of VerticalSliceConventionTests.BelongsToNestedFeature:
    a file inside a more specific feature folder nested in another (NativeGds inside Export) is
    checked under the nested feature only."""
    owners = []
    for feature, roots in folders.items():
        for root in roots:
            if not path.startswith(root):
                continue
            nested = any(other_root != root and other_root.startswith(root) and path.startswith(other_root)
                         for other, other_roots in folders.items() if other != feature for other_root in other_roots)
            if not nested:
                owners.append(feature)
                break
    return owners


def check(source, repo):
    if not source.path.endswith(".cs"):
        return []
    folders, namespaces, allowed = conventions(repo)
    features = owning_features(source.path, folders)
    findings = []
    for feature in features:
        permitted = allowed.get(feature, [])
        siblings = [ns for other, values in namespaces.items()
                    if other != feature and other not in permitted for ns in values]
        for number, line in enumerate(source.text.splitlines(), 1):
            trimmed = line.lstrip()
            if not trimmed.startswith("using "):
                continue
            imported = trimmed[6:].rstrip("; ")
            if imported.startswith(("global ", "static ")):
                continue
            if is_sibling_import(source.path, imported, siblings):
                findings.append(Finding(NAME, number,
                                        "`using %s` reaches into a sibling feature from feature '%s'. Reference "
                                        "your own feature or the shared kernel (AGENTS.md 1.1), or move the "
                                        "shared type into the kernel." % (imported, feature), AUTHORITY))
    return findings
