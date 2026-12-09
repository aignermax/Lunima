namespace CAP.Browser;

/// <summary>What identifies one version of a file in the in-memory file system.</summary>
internal readonly record struct FileStamp(bool Exists, DateTime WrittenUtc, long Length)
{
    /// <summary>The stamp of <paramref name="path"/> now; the default stamp when it does not exist.</summary>
    public static FileStamp Of(string path)
    {
        var info = new FileInfo(path);
        return info.Exists ? new FileStamp(true, info.LastWriteTimeUtc, info.Length) : default;
    }
}
