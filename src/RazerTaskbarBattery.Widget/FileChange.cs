using System.IO;

namespace RazerTaskbarBattery.Widget;

/// <summary>
/// Notices that a file was saved, created or deleted. Meant to be asked about once per second: a change is
/// reported only when the file looks the same twice in a row, so a half-written file is not read.
/// </summary>
internal sealed class FileChange(string path)
{
    private (DateTime Written, long Length) _handled = Look(path);
    private (DateTime Written, long Length) _last = Look(path);

    /// <summary>True once per change.</summary>
    public bool Check()
    {
        var now = Look(path);
        bool settled = now == _last;
        _last = now;
        if (!settled || now == _handled) return false;
        _handled = now;
        return true;
    }

    private static (DateTime, long) Look(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return file.Exists ? (file.LastWriteTimeUtc, file.Length) : default;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return default;
        }
    }
}
