using PoE2FilterSync.Models;

namespace PoE2FilterSync.Services;

public sealed class SyncLogService
{
    private readonly object _lock = new();
    private readonly List<LogEntry> _entries = new();
    private const int MaxEntries = 200;

    public void Info(string message) => Add("INFO", message);
    public void Warn(string message) => Add("WARN", message);
    public void Error(string message) => Add("ERROR", message);

    private void Add(string level, string message)
    {
        lock (_lock)
        {
            _entries.Add(new LogEntry
            {
                Timestamp = DateTimeOffset.Now,
                Level = level,
                Message = message
            });
            if (_entries.Count > MaxEntries)
            {
                _entries.RemoveRange(0, _entries.Count - MaxEntries);
            }
        }
    }

    public List<LogEntry> GetAll()
    {
        lock (_lock)
        {
            return _entries.AsEnumerable().Reverse().ToList();
        }
    }
}
