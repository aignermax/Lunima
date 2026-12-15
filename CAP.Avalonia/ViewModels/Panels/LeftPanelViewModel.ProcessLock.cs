using CAP_Core.Components.Process;
using CAP_DataAccess.Components.ComponentDraftMapper;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;

namespace CAP.Avalonia.ViewModels.Panels;

public partial class LeftPanelViewModel
{
    public IReadOnlyList<PdkProcessEntry> GetLoadedPdkProcessEntries() =>
        _loadedPdkDrafts.Where(d => !d.ProcessAgnostic)
            .Select(d => new PdkProcessEntry(d.Name, ProcessFingerprintFactory.From(d))).ToList();

    public IReadOnlyList<PdkDraft> GetLoadedPdkDrafts() => _loadedPdkDrafts;

    public IReadOnlyList<string> GetProcessAgnosticPdkNames() =>
        _loadedPdkDrafts.Where(d => d.ProcessAgnostic).Select(d => d.Name).ToList();

    public void ApplyActiveProcess(ActiveProcessSelection? active, bool preserveMemberToggles = false)
    {
        _lastAppliedProcess = active;
        UpdatePdkProcessCaptions(active);
        if (active is { IsPlayground: false })
        {
            // ManualTogglesEnabled must be set BEFORE ApplyProcessLock, whose FilterComponents → SavePdkFilterState guard reads it.
            PdkManager.ManualTogglesEnabled = false;
            PdkManager.ApplyProcessLock(
                ResolveLiveMemberPdkNames(active).Concat(GetProcessAgnosticPdkNames()),
                preserveMemberToggles);
            FilterComponents();
        }
        else
        {
            PdkManager.ManualTogglesEnabled = true;
            PdkManager.ClearProcessLock();
            RestorePdkFilterState();
            FilterComponents();
        }
    }

    /// <summary>
    /// Scopes the library to one die of an assembly: its process, narrowed to the PDKs
    /// enabled on that die (<paramref name="enabledPdkNames"/>; null = all process PDKs).
    /// Process-agnostic tool PDKs stay available. An unbound die falls back to
    /// <see cref="ApplyActiveProcess"/> semantics.
    /// </summary>
    public void ApplyDieScope(ActiveProcessSelection? process, IReadOnlyList<string>? enabledPdkNames)
    {
        if (process is not { IsPlayground: false })
        {
            ApplyActiveProcess(process);
            return;
        }
        _lastAppliedProcess = process;
        UpdatePdkProcessCaptions(process);
        PdkManager.ManualTogglesEnabled = false;
        PdkManager.ApplyProcessLock(DieScopePdkNames(process, enabledPdkNames).Concat(GetProcessAgnosticPdkNames()));
        FilterComponents();
    }

    /// <summary>The PDKs a die may use: its process's live members, narrowed to the die's enabled subset.</summary>
    internal IReadOnlyList<string> DieScopePdkNames(ActiveProcessSelection process, IReadOnlyList<string>? enabledPdkNames)
    {
        var members = ResolveLiveMemberPdkNames(process);
        if (enabledPdkNames is not { Count: > 0 })
            return members;
        return members.Where(m => enabledPdkNames.Contains(m, StringComparer.OrdinalIgnoreCase)).ToList();
    }

    internal IReadOnlyList<string> ResolveLiveMemberPdkNames(ActiveProcessSelection active)
    {
        if (active.Fingerprint is not { IsSpecified: true } fingerprint)
            return active.MemberPdkNames;

        var loadedDrafts = GetLoadedPdkDrafts();
        var snapshotMembersWithProcess = loadedDrafts
            .Where(d => active.MemberPdkNames.Contains(d.Name, StringComparer.OrdinalIgnoreCase)
                        && d.Process != null)
            .ToList();
        var referenceProcess = (
            snapshotMembersWithProcess.FirstOrDefault(d => IsBundledPdkName(d.Name))
            ?? snapshotMembersWithProcess.FirstOrDefault()
        )?.Process;

        var candidates = GetLoadedPdkProcessEntries()
            .Where(e => e.Fingerprint.IsSpecified && ProcessCompatibility.AreCompatible(e.Fingerprint, fingerprint))
            .OrderByDescending(e => IsBundledPdkName(e.PdkName))
            .ThenByDescending(e => active.MemberPdkNames.Contains(e.PdkName, StringComparer.OrdinalIgnoreCase));

        var accepted = new List<(string Name, ProcessDefinition? Process)>();
        foreach (var candidate in candidates)
        {
            var candidateProcess = loadedDrafts.FirstOrDefault(d =>
                string.Equals(d.Name, candidate.PdkName, StringComparison.OrdinalIgnoreCase))?.Process;
            if (!ProcessLayerConsistency.LayersConsistent(referenceProcess, candidateProcess))
                continue;
            if (accepted.Any(a => !ProcessLayerConsistency.LayersConsistent(a.Process, candidateProcess)))
                continue;
            accepted.Add((candidate.PdkName, candidateProcess));
        }

        return accepted.Select(a => a.Name).ToList();
    }

    /// <summary>
    /// True when <paramref name="name"/> carries foundry authority for the #570 layer-consistency
    /// reference: a bundled PDK itself, or a user fork shadowing one. The fork inherits that
    /// authority ONLY while its process is layer-consistent with the bundled original — a
    /// hand-edited fork with renumbered layers must never become the layer reference and lock
    /// genuine foundry PDKs out; it falls through the normal layer check instead.
    /// </summary>
    private bool IsBundledPdkName(string name)
    {
        var row = PdkManager.LoadedPdks.FirstOrDefault(p =>
            string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (row is { IsBundled: true })
            return true;
        if (row is not { ShadowsBundledPdk: true })
            return false;

        var originalProcess = GetBundledOriginDraft(row.Name)?.Process;
        if (originalProcess is null)
            return false; // cannot validate against the foundry truth → no reference authority

        var forkProcess = _loadedPdkDrafts.FirstOrDefault(d =>
            string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase))?.Process;
        return ProcessLayerConsistency.LayersConsistent(originalProcess, forkProcess);
    }

    private void UpdatePdkProcessCaptions(ActiveProcessSelection? active)
    {
        var groups = ProcessCatalog.BuildGroups(GetLoadedPdkProcessEntries());
        foreach (var row in PdkManager.LoadedPdks)
        {
            row.ProcessName = groups.FirstOrDefault(g => g.MemberPdkNames.Contains(row.Name, StringComparer.OrdinalIgnoreCase))?.DisplayName ?? row.Name;
            row.ScopeProcessName = active?.DisplayName ?? "";
        }
    }

    private ActiveProcessSelection? _lastAppliedProcess;

    internal void ReapplyActiveProcessAfterPdkChange()
    {
        // Every library mutation funnels through this hook, so the ✕-visibility flags are
        // recomputed once per change — never per hover/binding.
        RefreshTemplateDeletableFlags();

        if (_lastAppliedProcess is { IsPlayground: false })
            ApplyActiveProcess(_lastAppliedProcess, preserveMemberToggles: true);
    }
}
