"""Mirror of LUN001: a type may only depend on modules its own module is allowed to reach.

Checks `using` directives (plain, static, alias, global) in shipping C# against the
analyzer's ownership inventory and allowed module edges. Typical catches: Avalonia or
CommunityToolkit.Mvvm in Core/Contracts/DataAccess, the DI container outside composition
roots, and lower layers importing presentation namespaces.
"""
from .common import Finding, is_shipping_csharp, type_declarations, using_directives

NAME = "layer-imports"
AUTHORITY = ("LUN001 'Forbidden module dependency' from Tools/Lunima.ArchitectureAnalyzers, "
             "an error in every shipping project's build")

_HINTS = {
    "ui-framework": "Keep Avalonia/Skia/OxyPlot types in presentation (CAP.Avalonia views, controls, "
                    "viewmodels) and give this layer a UI-free contract instead.",
    "mvvm": "ObservableObject, [ObservableProperty] and [RelayCommand] belong to presentation viewmodels; "
            "keep domain, contracts and data access free of MVVM types.",
    "dependency-injection": "Only composition roots (CAP.Avalonia.DI, App, the hosts) touch the container. "
                            "Take dependencies as constructor parameters and register them in the "
                            "feature's CAP.Avalonia/DI extension.",
    "presentation": "Lower layers must not reach up into presentation. Move the shared type down to "
                    "contracts/domain or depend on a contract that presentation implements.",
    "composition": "Only composition roots may depend on composition types.",
}


def check(source, repo):
    if not is_shipping_csharp(source.path):
        return []
    inventory = repo.inventory()
    modules = set(inventory.type_module(d.namespace, d.name) for d in type_declarations(source.text))
    if not modules or None in modules:
        return []  # Unowned types are reported by namespace-ownership; nothing to compare here.
    findings = []
    for directive in using_directives(source.text):
        targets = inventory.import_modules(directive)
        # Fail only when no type in the file may use anything the import can bring into scope.
        if not targets or any(inventory.allows(m, t) for m in modules for t in targets):
            continue
        target = "', '".join(sorted(targets))
        blocked = sorted(modules)
        message = "`%s`: this file's types belong to module '%s', which may not depend on '%s'. %s" % (
            directive.text, "', '".join(blocked), target,
            _HINTS.get(target if len(targets) == 1 else "", "Depend on an allowed module or a contract instead."))
        findings.append(Finding(NAME, directive.line, message, AUTHORITY))
    return findings
