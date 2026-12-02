using System.Collections.ObjectModel;
using System.Windows;
using SI3D.Editor.Models;

namespace SI3D.Editor.Services;

/// <summary>
/// Application-wide log. Bound to by the Console panel.
/// Thread-safe: the native core may log from other threads.
/// </summary>
public static class LogService
{
    private const int MaxEntries = 2000;

    public static ObservableCollection<LogEntry> Entries { get; } = new();

    public static void Add(LogLevel level, string message)
    {
        void Append()
        {
            Entries.Add(new LogEntry(level, message));
            while (Entries.Count > MaxEntries)
            {
                Entries.RemoveAt(0);
            }
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            Append();
        }
        else
        {
            dispatcher.BeginInvoke(Append);
        }
    }

    public static void Trace(string message) => Add(LogLevel.Trace, message);
    public static void Info(string message) => Add(LogLevel.Info, message);
    public static void Warn(string message) => Add(LogLevel.Warn, message);
    public static void Error(string message) => Add(LogLevel.Error, message);
}
