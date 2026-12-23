using System.IO;
using RazerTaskbarBattery.Core;

namespace RazerTaskbarBattery.Widget;

/// <summary>Small rolling log in %LOCALAPPDATA%\RazerTaskbarBattery\widget.log (max ~1 MB, one backup).</summary>
internal sealed class FileLog(string path, bool verbose)
{
    private const long MaxBytes = 1024 * 1024;
    private readonly Lock _gate = new();

    public bool Verbose { get; set; } = verbose;

    public void Write(LogLevel level, string message)
    {
        if (level == LogLevel.Trace && !Verbose) return;
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var info = new FileInfo(path);
                if (info.Exists && info.Length > MaxBytes)
                    File.Move(path, path + ".old", overwrite: true);
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {level.ToString().ToUpperInvariant(),-7} {message}{Environment.NewLine}");
            }
            catch
            {
                // Logging must never take the widget down.
            }
        }
    }
}
