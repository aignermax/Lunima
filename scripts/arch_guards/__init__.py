"""Fast, edit-time mirrors of the architecture rules that the build and CI enforce.

Each guard is a cheap text check over one file. The authoritative checks remain the
Roslyn analyzer in Tools/Lunima.ArchitectureAnalyzers and the tests under
UnitTests/Architecture; every guard message names the check it mirrors.
"""
