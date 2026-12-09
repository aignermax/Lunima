"""No new `App.Services` service-locator access outside composition roots.

`App` lives in the composition namespace `CAP.Avalonia`; presentation and lower modules may
not depend on composition, so the analyzer rejects such access as LUN001. ARCHITECTURE.md
calls existing App.Services access debt, not a pattern to extend.
"""
import re

from .common import Finding, code_lines, is_shipping_csharp, type_declarations

NAME = "service-locator"
AUTHORITY = ("LUN001 'Forbidden module dependency' (non-composition -> composition) from "
             "Tools/Lunima.ArchitectureAnalyzers; rule stated in ARCHITECTURE.md 'Composition and presentation'")

_APP_SERVICES = re.compile(r"\bApp\.Services\b")
_COMPOSITION = "composition"


def check(source, repo):
    if not is_shipping_csharp(source.path):
        return []
    inventory = repo.inventory()
    modules = set(inventory.type_module(d.namespace, d.name) for d in type_declarations(source.text))
    if not modules or None in modules or _COMPOSITION in modules:
        return []
    findings = []
    for number, line in code_lines(source.text):
        if _APP_SERVICES.search(line):
            message = ("App.Services is a service locator on the composition root; module '%s' may not use it. "
                       "Take the dependency as a constructor parameter and register it in the relevant "
                       "CAP.Avalonia/DI feature extension." % "', '".join(sorted(modules)))
            findings.append(Finding(NAME, number, message, AUTHORITY))
    return findings
