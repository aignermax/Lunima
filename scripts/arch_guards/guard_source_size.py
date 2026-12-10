"""Mirror of the 999-line source ceiling, reusing scripts/check_source_size.py and its policy."""
import importlib.util

from .common import Finding, SetupError

NAME = "source-size"
AUTHORITY = ("scripts/check_source_size.py in the 'Architecture guardrails' workflow and "
             "UnitTests/Architecture/FileSizeLimitTests.cs")
CHECKER = "scripts/check_source_size.py"


def checker(repo):
    def load():
        path = repo.root / CHECKER
        spec = importlib.util.spec_from_file_location("lunima_check_source_size", str(path))
        module = importlib.util.module_from_spec(spec)
        try:
            spec.loader.exec_module(module)
        except (OSError, ValueError, KeyError) as error:
            raise SetupError("cannot load %s: %s" % (CHECKER, error))
        return module
    return repo.cached("source-size", load)


def check(source, repo):
    policy = checker(repo)
    if not policy.is_source(source.path):
        return []
    if b"\0" in source.data:
        return [Finding(NAME, 0, "binary content in a source file.", AUTHORITY)]
    count = policy.physical_lines(source.data)
    if count <= policy.MAX_LINES:
        return []
    return [Finding(NAME, 0, "%d physical lines (maximum %d; prefer 250 or fewer for new files). Extract focused "
                             "responsibilities; partial-class splitting, minifying or deleting assertions is not "
                             "a fix." % (count, policy.MAX_LINES), AUTHORITY)]
