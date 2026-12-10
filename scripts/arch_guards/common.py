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


_RAW_STRING = re.compile(r'\$*("{3,})')
_VERBATIM_STRING = re.compile(r'(?:\$@|@\$|@)"')


def _blank(chunk):
    return "".join(c if c == "\n" else " " for c in chunk)


def _end_of_quoted(text, start, quote, verbatim):
    """Index after the closing quote of a string or char literal opened just before `start`."""
    i, n = start, len(text)
    while i < n:
        c = text[i]
        if verbatim and c == quote:
            if text[i + 1:i + 2] == quote:
                i += 2
                continue
            return i + 1
        if not verbatim:
            if c == "\\":
                i += 2
                continue
            if c == quote:
                return i + 1
            if c == "\n":
                return i  # Unterminated on this line: stop, do not swallow the file.
        i += 1
    return n


def blank_non_code(text):
    """Replace comments and string/char literals with spaces, keeping line structure.

    Handles //, /* */, regular, interpolated, verbatim and raw (\"\"\") strings, so text
    inside them cannot look like a using directive, namespace or App.Services access.
    """
    out, i, n = [], 0, len(text)
    while i < n:
        two = text[i:i + 2]
        if two == "//":
            end = text.find("\n", i)
            end = n if end < 0 else end
        elif two == "/*":
            end = text.find("*/", i + 2)
            end = n if end < 0 else end + 2
        else:
            raw = _RAW_STRING.match(text, i)
            verbatim = None if raw else _VERBATIM_STRING.match(text, i)
            if raw:
                close = text.find(raw.group(1), raw.end())
                end = n if close < 0 else close + len(raw.group(1))
            elif verbatim:
                end = _end_of_quoted(text, verbatim.end(), '"', True)
            elif text[i] == '"' or two == '$"':
                end = _end_of_quoted(text, i + (2 if two == '$"' else 1), '"', False)
            elif text[i] == "'":
                end = _end_of_quoted(text, i + 1, "'", False)
            else:
                out.append(text[i])
                i += 1
                continue
        out.append(_blank(text[i:end]))
        i = end
    return "".join(out)


def code_lines(text):
    """Yield (line_number, line) with comments and literals blanked; blank lines are skipped."""
    for number, line in enumerate(blank_non_code(text).splitlines(), 1):
        if line.strip():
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
    """Top-level type declarations with the namespace in effect, including nested block namespaces.

    Brace depth separates top-level types from nested ones: a type is top-level when the only
    braces open around it belong to namespaces.
    """
    file_namespace = ""
    stack = []  # [name, depth before its "{", opened]
    depth = 0
    found = []
    for number, line in code_lines(text):
        match = _NAMESPACE.match(line)
        if match and line.rstrip().endswith(";"):
            file_namespace = match.group(1)
        elif match:
            stack.append([match.group(1), depth, False])
        else:
            declaration = _TYPE.match(line) or _DELEGATE.match(line)
            opened = [entry for entry in stack if entry[2]]
            if declaration and depth == len(opened):
                parts = ([file_namespace] if file_namespace else []) + [entry[0] for entry in stack]
                found.append(TypeDeclaration(number, ".".join(parts), declaration.group(2).lstrip("@"),
                                             len(declaration.group(1).expandtabs(4))))
        for c in line:
            if c == "{":
                depth += 1
                for entry in stack:
                    if not entry[2] and depth == entry[1] + 1:
                        entry[2] = True
            elif c == "}":
                depth -= 1
                while stack and stack[-1][2] and depth <= stack[-1][1]:
                    stack.pop()
    return found
