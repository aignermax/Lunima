"""Mirror of LUN002: every shipping type needs an explicitly owned namespace or type entry.

A new folder usually means a new namespace, which the analyzer rejects until someone adds
a reviewed ownership entry. Catching it at edit time saves a full build round trip.
"""
from .common import Finding, is_shipping_csharp, type_declarations

NAME = "namespace-ownership"
AUTHORITY = ("LUN002 'Unclassified architecture ownership' from Tools/Lunima.ArchitectureAnalyzers, "
             "an error in every shipping project's build")

_PRESENTATION_ROOTS = ("CAP.Avalonia/", "CAP.Desktop/", "CAP.Browser/")


def check(source, repo):
    if not is_shipping_csharp(source.path):
        return []
    inventory = repo.inventory()
    unowned = {}
    for declaration in type_declarations(source.text):
        if inventory.type_module(declaration.namespace, declaration.name) is None:
            unowned.setdefault(declaration.namespace, []).append(declaration)
    inventory_file = ("RepositoryPresentationNamespaces.cs" if source.path.startswith(_PRESENTATION_ROOTS)
                      else "RepositoryModelNamespaces.cs")
    findings = []
    for namespace, declarations in sorted(unowned.items()):
        names = ", ".join(d.name for d in declarations)
        shown = namespace or "<global namespace>"
        message = ("namespace '%s' (types: %s) has no architecture owner. Use an existing owned namespace, "
                   "or add a reviewed entry for '%s' with its module (domain, application, infrastructure, "
                   "contracts, presentation, composition) to Tools/Lunima.ArchitectureAnalyzers/%s." % (
                       shown, names, shown, inventory_file))
        findings.append(Finding(NAME, declarations[0].line, message, AUTHORITY))
    return findings
