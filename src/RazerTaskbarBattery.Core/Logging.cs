namespace RazerTaskbarBattery.Core;

public enum LogLevel { Trace, Info, Warning, Error }

/// <summary>Minimal logging hook so the libraries stay free of logging frameworks.</summary>
public delegate void LogSink(LogLevel level, string message);

public static class Log
{
    public static readonly LogSink None = static (_, _) => { };
}
