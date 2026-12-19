using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using CAP_DataAccess.Components.ComponentDraftMapper;
using CAP_DataAccess.Components.ComponentDraftMapper.DTOs;

namespace CAP_DataAccess.Components.AddCustomComponent;

/// <summary>What <see cref="UserPdkStore.SaveComponentKeyed"/> did with the component.</summary>
public enum KeyedComponentSaveOutcome
{
    /// <summary>No entry with the same identity existed — the component was appended.</summary>
    Added,

    /// <summary>An entry with the same identity was replaced (previous file state backed up to <c>.trash</c>).</summary>
    Replaced,

    /// <summary>
    /// A DIFFERENT component already uses the same display name — nothing was
    /// written, so neither component is silently lost.
    /// </summary>
    NameClash,
}

/// <summary>Outcome and target file of <see cref="UserPdkStore.SaveComponentKeyed"/>.</summary>
public sealed record KeyedComponentSaveResult(KeyedComponentSaveOutcome Outcome, string FilePath);

public sealed class UserPdkStore : IUserPdkLibrary
{
    private readonly string _root;
    private readonly PdkJsonSaver _saver;
    private readonly PdkLoader _loader;

    public UserPdkStore(string userPdkRootDirectory, PdkJsonSaver saver, PdkLoader loader)
    {
        _root = userPdkRootDirectory;
        _saver = saver;
        _loader = loader;
    }

    public static string DefaultRootDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lunima", "user-pdks");

    public static UserPdkStore CreateDefault() => new(DefaultRootDirectory, new PdkJsonSaver(), new PdkLoader());

    /// <summary>The writable root directory every managed user-PDK file (and its sidecar files, e.g. imported .gds) lives in.</summary>
    public string RootDirectory => _root;

    public IReadOnlyList<string> GetPdkFilePaths(string? directory = null)
    {
        var source = directory ?? _root;
        return Directory.Exists(source) ? PdkFileOrder.Sorted(Directory.GetFiles(source, "*.json")) : Array.Empty<string>();
    }

    public string ForkBundledPdk(string bundledFilePath, string pdkName)
    {
        var target = ResolveNamedPath(pdkName);
        if (File.Exists(target))
            return target;

        Directory.CreateDirectory(_root);
        File.Copy(bundledFilePath, target);
        return target;
    }

    /// <summary>
    /// Writes an edited whole-PDK draft as the user's fork of a bundled PDK
    /// (offset-editor save path). The bundled JSON is never touched; the draft
    /// is saved to the fork location in the managed root. If a fork already
    /// exists (e.g. created earlier by the component editor), its previous
    /// state is backed up to <c>.trash</c> before being replaced, so no user
    /// edit is silently lost. Returns the fork file path.
    /// </summary>
    public string SaveDraftAsFork(PdkDraft draft, string pdkName)
    {
        var target = ResolveNamedPath(pdkName);
        Directory.CreateDirectory(_root);

        if (File.Exists(target))
        {
            BackupToTrash(target);
        }

        SaveValidated(draft, target);
        return target;
    }

    public PdkTrashService CreateTrashService() => new(_root, _loader, _saver);

    IPdkTrash IUserPdkLibrary.CreateTrashService() => CreateTrashService();

    public string ResolvePath(ProcessDefinition process) =>
        Path.Combine(_root, Slug(process.Name) + ".json");

    public bool ComponentExists(ProcessDefinition process, string componentName)
    {
        var path = ResolvePath(process);
        if (!File.Exists(path))
        {
            return false;
        }

        var pdk = _loader.LoadFromFileForEditing(path);
        return pdk.Components.Exists(c => string.Equals(c.Name, componentName, StringComparison.OrdinalIgnoreCase));
    }

    public string Save(ProcessDefinition process, PdkComponentDraft component, string backend, string? routingCrossSection)
    {
        var path = ResolvePath(process);
        Directory.CreateDirectory(_root);

        var pdk = File.Exists(path)
            ? _loader.LoadFromFileForEditing(path)
            : NewPdk(process, backend, routingCrossSection);

        pdk.Components.RemoveAll(c => string.Equals(c.Name, component.Name, StringComparison.OrdinalIgnoreCase));
        pdk.Components.Add(component);

        SaveValidated(pdk, path);
        return path;
    }

    private static PdkDraft NewPdk(ProcessDefinition process, string backend, string? routingCrossSection) => new()
    {
        Name = $"My {process.Name} Components",
        Foundry = process.Foundry,
        Backend = backend,
        Process = process,
        GdsFactoryRoutingCrossSection = routingCrossSection,
        Components = new()
    };

    public string ResolveNamedPath(string pdkName) =>
        Path.Combine(_root, Slug(pdkName) + ".json");

    public bool NamedPdkExists(string pdkName) => File.Exists(ResolveNamedPath(pdkName));

    public string CreateNamedPdkWithProcess(string pdkName, ProcessDefinition process, string backend, string? routingCrossSection)
    {
        if (NamedPdkExists(pdkName))
        {
            throw new InvalidOperationException($"A custom PDK named '{pdkName}' already exists.");
        }

        var path = ResolveNamedPath(pdkName);
        Directory.CreateDirectory(_root);

        var draft = new PdkDraft
        {
            Name = pdkName,
            Foundry = process.Foundry,
            Backend = backend,
            Process = process,
            GdsFactoryRoutingCrossSection = routingCrossSection,
            Components = new()
        };

        SaveValidated(draft, path);
        return path;
    }

    public bool ComponentExistsInFile(string filePath, string componentName)
    {
        if (!File.Exists(filePath))
        {
            return false;
        }

        var pdk = _loader.LoadFromFileForEditing(filePath);
        return pdk.Components.Exists(c => string.Equals(c.Name, componentName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Lists every user-managed PDK in the root directory: process-bound ones and
    /// process-agnostic ones (e.g. created by a GDS import). Membership in the root
    /// directory IS the "user-defined" classification — bundled PDKs never live here —
    /// so a process-agnostic file must not be excluded merely for declaring no
    /// fabrication process (its <see cref="UserPdkInfo.Process"/> is null then).
    /// Unreadable files and files with neither a process nor the process-agnostic
    /// flag are skipped.
    /// </summary>
    public IReadOnlyList<UserPdkInfo> ListCustomPdks()
    {
        var result = new List<UserPdkInfo>();
        if (!Directory.Exists(_root))
        {
            return result;
        }

        foreach (var path in PdkFileOrder.Sorted(Directory.GetFiles(_root, "*.json")))
        {
            try
            {
                var pdk = _loader.LoadFromFileForEditing(path);
                if (pdk.Process is not null || pdk.ProcessAgnostic)
                {
                    result.Add(new UserPdkInfo(pdk.Name, path, pdk.Process));
                }
            }
            catch
            {
            }
        }

        return result;
    }

    /// <summary>Returns recovery metadata only for readable files owned by this store.</summary>
    public PdkComponentRecovery? GetComponentRecovery(string filePath)
    {
        if (!IsInManagedRoot(filePath)) return null;
        try { return PdkRecoveryReader.Read(_loader, filePath); }
        catch (Exception) { return null; }
    }

    public string SaveToNamedPdk(string pdkName, ProcessDefinition process, PdkComponentDraft component, string backend, string? routingCrossSection)
    {
        var path = ResolveNamedPath(pdkName);
        Directory.CreateDirectory(_root);

        var pdk = File.Exists(path)
            ? _loader.LoadFromFileForEditing(path)
            : NewNamedPdk(pdkName, process, backend, routingCrossSection);
        pdk.Name = pdkName;
        pdk.Process = process;

        pdk.Components.RemoveAll(c => string.Equals(c.Name, component.Name, StringComparison.OrdinalIgnoreCase));
        pdk.Components.Add(component);

        SaveValidated(pdk, path);
        return path;
    }

    /// <summary>
    /// Saves <paramref name="component"/> into the named PDK keyed by
    /// <paramref name="isSameComponent"/> (a caller-supplied identity, e.g. the
    /// registry component id embedded in the provenance note) instead of the
    /// display name, which is not unique. An entry with the same identity is
    /// replaced — but only after the previous file state was backed up to
    /// <c>.trash</c>, so a re-download never silently destroys what was there.
    /// A DIFFERENT component already using the same display name is reported as
    /// <see cref="KeyedComponentSaveOutcome.NameClash"/> and NOTHING is written:
    /// neither component is silently dropped.
    /// </summary>
    public KeyedComponentSaveResult SaveComponentKeyed(
        string pdkName,
        ProcessDefinition process,
        PdkComponentDraft component,
        Predicate<PdkComponentDraft> isSameComponent,
        string backend,
        string? routingCrossSection)
    {
        var path = ResolveNamedPath(pdkName);

        PdkDraft pdk;
        var replaced = false;
        if (File.Exists(path))
        {
            pdk = _loader.LoadFromFileForEditing(path);
            var removed = pdk.Components.RemoveAll(c => isSameComponent(c));
            if (removed == 0
                && pdk.Components.Exists(c => string.Equals(c.Name, component.Name, StringComparison.OrdinalIgnoreCase)))
            {
                return new KeyedComponentSaveResult(KeyedComponentSaveOutcome.NameClash, path);
            }

            replaced = removed > 0;
            if (replaced)
            {
                BackupToTrash(path);
            }
        }
        else
        {
            pdk = NewNamedPdk(pdkName, process, backend, routingCrossSection);
        }

        pdk.Name = pdkName;
        pdk.Process = process;
        pdk.Components.Add(component);

        Directory.CreateDirectory(_root);
        SaveValidated(pdk, path);
        return new KeyedComponentSaveResult(
            replaced ? KeyedComponentSaveOutcome.Replaced : KeyedComponentSaveOutcome.Added, path);
    }

    public string AppendToExistingPdk(string filePath, PdkComponentDraft component)
    {
        var pdk = _loader.LoadFromFileUnvalidated(filePath);

        pdk.Components.RemoveAll(c => string.Equals(c.Name, component.Name, StringComparison.OrdinalIgnoreCase));
        pdk.Components.Add(component);

        SaveValidated(pdk, filePath);
        return filePath;
    }

    private static PdkDraft NewNamedPdk(string pdkName, ProcessDefinition process, string backend, string? routingCrossSection) => new()
    {
        Name = pdkName,
        Foundry = process.Foundry,
        Backend = backend,
        Process = process,
        GdsFactoryRoutingCrossSection = routingCrossSection,
        Components = new()
    };

    public string MoveToTrash(string filePath)
    {
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException($"PDK file not found: {filePath}", filePath);
        }
        if (!IsInManagedRoot(filePath))
        {
            throw new InvalidOperationException(
                $"'{filePath}' is outside the managed user-PDK directory and must not be moved to its trash.");
        }

        var trashPath = ResolveTrashDestination(filePath);
        Directory.CreateDirectory(Path.GetDirectoryName(trashPath)!);
        File.Move(filePath, trashPath);
        return trashPath;
    }

    public bool IsInManagedRoot(string filePath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(filePath));
        var root = Path.GetFullPath(_root)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return string.Equals(directory, root, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Replaces (or adds) <paramref name="component"/> in the PDK file with a single
    /// load-modify-save — any failure leaves the file fully old or fully new, never with the
    /// component missing. Optionally backs the previous state up to <c>.trash</c> first.
    /// Returns false when the file does not exist.
    /// </summary>
    public bool ReplaceComponent(string filePath, PdkComponentDraft component, bool backupFirst = true)
    {
        if (!File.Exists(filePath))
        {
            return false;
        }

        var pdk = _loader.LoadFromFileUnvalidated(filePath);
        pdk.Components.RemoveAll(c => string.Equals(c.Name, component.Name, StringComparison.OrdinalIgnoreCase));
        pdk.Components.Add(component);

        if (backupFirst)
        {
            BackupToTrash(filePath);
        }

        SaveValidated(pdk, filePath);
        return true;
    }

    public string? RemoveComponent(string filePath, string componentName, bool backupFirst = true)
    {
        if (!File.Exists(filePath))
        {
            return null;
        }

        var pdk = _loader.LoadFromFileUnvalidated(filePath);
        var removedCount = pdk.Components.RemoveAll(c => string.Equals(c.Name, componentName, StringComparison.OrdinalIgnoreCase));
        if (removedCount == 0)
        {
            return null;
        }

        if (backupFirst)
        {
            BackupToTrash(filePath);
        }

        SaveValidated(pdk, filePath);
        return filePath;
    }

    /// <summary>
    /// Writes <paramref name="pdk"/> only if the library will load it again; otherwise the
    /// file keeps its previous content and the validation problems are thrown.
    /// </summary>
    private void SaveValidated(PdkDraft pdk, string path)
    {
        _loader.ValidateForEditing(pdk);
        _saver.SaveToFile(pdk, path);
    }

    private string BackupToTrash(string filePath)
    {
        var trashPath = ResolveTrashDestination(filePath);
        Directory.CreateDirectory(Path.GetDirectoryName(trashPath)!);
        File.Copy(filePath, trashPath);
        return trashPath;
    }

    private string ResolveTrashDestination(string filePath)
    {
        var trashDir = Path.Combine(_root, TrashDirectoryName);
        var baseName = Path.GetFileNameWithoutExtension(filePath);
        var timestamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

        var candidate = Path.Combine(trashDir, $"{baseName}-{timestamp}.json");
        var suffix = 1;
        while (File.Exists(candidate))
        {
            candidate = Path.Combine(trashDir, $"{baseName}-{timestamp}-{suffix}.json");
            suffix++;
        }

        return candidate;
    }

    private const string TrashDirectoryName = ".trash";

    private static string Slug(string name)
    {
        var lower = (name ?? string.Empty).ToLower(CultureInfo.InvariantCulture);
        var slug = Regex.Replace(lower, "[^a-z0-9]+", "-").Trim('-');
        return slug.Length == 0 ? "custom" : slug;
    }
}
