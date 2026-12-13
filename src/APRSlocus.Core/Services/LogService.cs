namespace APRSlocus.Core.Services;

public enum LogLevel { Debug, Info, Warn, Error }

public sealed record LogEntry(DateTime Time, LogLevel Level, string Source, string Message);

/// <summary>有界日志缓冲区。</summary>
public sealed class LogService
{
    private readonly Queue<LogEntry> _entries = new();
    private readonly object _sync = new();

    public int Capacity { get; set; } = 5000;
    public event EventHandler<LogEntry>? Added;

    public void Debug(string source, string message) => Add(LogLevel.Debug, source, message);
    public void Info(string source, string message) => Add(LogLevel.Info, source, message);
    public void Warn(string source, string message) => Add(LogLevel.Warn, source, message);
    public void Error(string source, string message) => Add(LogLevel.Error, source, message);

    public void Add(LogLevel level, string source, string message)
    {
        var entry = new LogEntry(DateTime.Now, level, source, message);
        lock (_sync)
        {
            _entries.Enqueue(entry);
            while (_entries.Count > Capacity) _entries.Dequeue();
        }
        Added?.Invoke(this, entry);
    }

    public IReadOnlyList<LogEntry> Snapshot(int limit = 2000)
    {
        lock (_sync) return _entries.Reverse().Take(limit).ToArray();
    }

    public void Clear()
    {
        lock (_sync) _entries.Clear();
    }
}
