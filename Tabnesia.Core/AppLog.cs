namespace Tabnesia;

enum LogLevel { Info, Warn }

/// <summary>Where the core writes its log lines: Android's log in the app (TabnesiaApp), nowhere in tests.</summary>
static class AppLog
{
    public static Action<LogLevel, string>? Sink { get; set; }

    public static void Info(string message) => Sink?.Invoke(LogLevel.Info, message);
    public static void Warn(string message) => Sink?.Invoke(LogLevel.Warn, message);
}
