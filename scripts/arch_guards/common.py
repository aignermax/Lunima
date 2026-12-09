"""Shared types and light C# text parsing for the architecture guards (stdlib only)."""
import collections
import re

# One rule violation. `line` is 1-based, or 0 for a whole-file finding.
Finding = collections.namedtuple("Finding", "guard line message authority")


class SourceFile(object):
    """A file to check: repository-relative POSIX path, raw bytes and decoded text."""

    def __init__(self, path, data):
        self.path = path
        self.data = data
        self.text = data.decode("utf-8-sig", errors="replace")


class SetupError(Exception):
    """A guard cannot run (missing inventory, changed test shape); reported, never blocking."""


# Projects compiled into shipping assemblies (ArchitecturePolicy.Repository.Assemblies).
SHIPPING_ROOTS = (
    "CAP_Contracts/",
    "Connect-A-Pic-Core/",
    "CAP-DataAccess/",
    "CAP.Avalonia/",
    "CAP.Desktop/",
    "CAP.Browser/",
)

_USING = re.compile(
    r"^\s*(?:global\s+)?using\s+(static\s+)?(?:(\w+)\s*=\s*)?([A-Za-z_][\w.]*)(?:<[^;]*>)?\s*;")
_NAMESPACE = re.compile(r"^\s*namespace\s+([A-Za-z_][\w.]*)\s*(?:;|\{|$)")
_TYPE = re.compile(
    r"^(\s*)(?:\[[^\]]*\]\s*)*"
    r"(?:(?:public|internal|private|protected|static|sealed|abstract|partial|readonly|unsafe|file|new|ref)\s+)*"
    r"(?:class|struct|interface|enum|record(?:\s+class|\s+struct)?)\s+(@?[A-Za-z_]\w*)")
_DELEGATE = re.compile(
    r"^(\s*)(?:(?:public|internal|private|protected|unsafe|file|new)\s+)*delegate\s+[^(;]*?\b([A-Za-z_]\w*)\s*(?:<[^>]*>)?\s*\(")

UsingDirective = collections.namedtuple("UsingDirective", "line text is_static alias target")
TypeDeclaration = collections.namedtuple("TypeDeclaration", "line namespace name indent")


def is_build_output(path):
    """Mirrors the tests' IsBuildOutput: anything under a bin/ or obj/ folder."""
    return any(part in ("bin", "obj") for part in path.split("/")[:-1])


def is_shipping_csharp(path):
    return path.endswith(".cs") and path.startswith(SHIPPING_ROOTS) and not is_build_output(path)


def code_lines(text):
    """Yield (line_number, line) for lines outside comments; block comments are blanked."""
    in_block = False
    for number, line in enumerate(text.splitlines(), 1):
        if in_block:
            end = line.find("*/")
            if end < 0:
                continue
            line = " " * (end + 2) + line[end + 2:]
            in_block = False
        stripped = line.lstrip()
        if stripped.startswith("//"):
            continue
        if stripped.startswith("/*"):
            end = stripped.find("*/", 2)
            if end < 0:
                in_block = True
                continue
            line = line[:len(line) - len(stripped)] + " " * (end + 2) + stripped[end + 2:]
        yield number, line


def using_directives(text):
    found = []
    for number, line in code_lines(text):
        match = _USING.match(line)
        if match:
            found.append(UsingDirective(number, line.strip(), bool(match.group(1)),
                                        match.group(2), match.group(3)))
    return found


def type_declarations(text):
    """Top-level-ish type declarations with the namespace in effect at that line."""
    namespace = ""
    found = []
    for number, line in code_lines(text):
        match = _NAMESPACE.match(line)
        if match:
            namespace = match.group(1)
            continue
        match = _TYPE.match(line) or _DELEGATE.match(line)
        if match:
            indent = len(match.group(1).expandtabs(4))
            found.append(TypeDeclaration(number, namespace, match.group(2).lstrip("@"), indent))
    return outermost(found)


def outermost(declarations):
    """Drop nested types: per namespace, keep declarations at the smallest indentation."""
    minimum = {}
    for declaration in declarations:
        current = minimum.get(declaration.namespace)
        if current is None or declaration.indent < current:
            minimum[declaration.namespace] = declaration.indent
    return [d for d in declarations if d.indent == minimum[d.namespace]]
