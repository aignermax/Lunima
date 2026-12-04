using System.ComponentModel;

namespace CAP_Core.Export.Processes;

/// <summary>
/// Classifies launch errors that belong to one candidate executable (missing, not executable,
/// wrong format or architecture, blocked by policy), as opposed to failures of the shared
/// launcher that would affect every candidate and must not be reported as "not found".
/// </summary>
internal static class CandidateStartFailure
{
    // ENOENT, ENOEXEC, EACCES, ENOTDIR, EISDIR, ETXTBSY (identical on Linux and macOS).
    private static readonly int[] UnixCommon = { 2, 8, 13, 20, 21, 26 };
    // ENAMETOOLONG, ELOOP.
    private static readonly int[] LinuxOnly = { 36, 40 };
    // ELOOP, ENAMETOOLONG, EBADEXEC, EBADARCH, EBADMACHO.
    private static readonly int[] MacOnly = { 62, 63, 85, 86, 88 };
    // FILE_NOT_FOUND, PATH_NOT_FOUND, ACCESS_DENIED, BAD_FORMAT, INVALID_NAME, BAD_EXE_FORMAT,
    // EXE_MACHINE_TYPE_MISMATCH, VIRUS_INFECTED, DIRECTORY, ELEVATION_REQUIRED,
    // ACCESS_DISABLED_BY_POLICY, FILE_CORRUPT, SYSTEM_INTEGRITY_POLICY_VIOLATION.
    private static readonly int[] Windows = { 2, 3, 5, 11, 123, 193, 216, 225, 267, 740, 1260, 1392, 4551 };

    /// <summary>True when <paramref name="error"/> says this executable cannot be started.</summary>
    internal static bool IsCandidateLocal(Win32Exception error)
    {
        var code = error.NativeErrorCode;
        if (OperatingSystem.IsWindows()) return Array.IndexOf(Windows, code) >= 0;
        if (Array.IndexOf(UnixCommon, code) >= 0) return true;
        return OperatingSystem.IsMacOS() ? Array.IndexOf(MacOnly, code) >= 0
            : OperatingSystem.IsLinux() && Array.IndexOf(LinuxOnly, code) >= 0;
    }
}
