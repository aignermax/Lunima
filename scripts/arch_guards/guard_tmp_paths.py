"""Mirror of HardcodedTempPathTests: tests never write to a literal /tmp/ path."""
import re

from .common import Finding, is_build_output

NAME = "tmp-paths"
AUTHORITY = "UnitTests/Architecture/HardcodedTempPathTests.cs (fails the xUnit check)"

# Same expression as HardcodedTempPathTests.LiteralTmpWrite.
_LITERAL_TMP_WRITE = re.compile(
    r'(\b(File|Directory)\.(Write|Append|Create|Copy|Move)\w*|\bnew\s+(StreamWriter|FileStream))\(\s*[@$]*"/tmp/')


def check(source, repo):
    if not (source.path.startswith("UnitTests/") and source.path.endswith(".cs")) or is_build_output(source.path):
        return []
    return [Finding(NAME, number, "writes to a hard-coded /tmp/ path, which fails on Windows and fresh CI "
                                  "runners. Use Path.Combine(Path.GetTempPath(), ...).", AUTHORITY)
            for number, line in enumerate(source.text.splitlines(), 1) if _LITERAL_TMP_WRITE.search(line)]
