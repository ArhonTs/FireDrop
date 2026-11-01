using System.Text.Json;

namespace FireDrop.Core;

/// <summary>One received file as remembered between application runs.</summary>
public sealed record HistoryEntry(
    string FileName,
    string FullPath,
    long Size,
    DateTime CompletedAt,
    double Speed);

/// <summary>
/// Keeps the list of received files on disk so the window shows the latest transfers
/// after a restart instead of an empty list. Only paths and sizes are stored — the
/// files themselves stay exactly where the user saved them.
/// </summary>
public sealed class TransferHistory
{
    private const int MaxEntries = 300;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly object _gate = new();
    private readonly List<HistoryEntry> _entries;

    private TransferHistory(List<HistoryEntry> entries) => _entries = entries;

    private static string HistoryPath => Path.Combine(AppPaths.DataDirectory, "history.json");

    public IReadOnlyList<HistoryEntry> Entries
    {
        get { lock (_gate) return _entries.ToArray(); }
    }

    public int Count
    {
        get { lock (_gate) return _entries.Count; }
    }

    public static TransferHistory Load()
    {
        try
        {
            if (File.Exists(HistoryPath))
            {
                var stored = JsonSerializer.Deserialize<List<HistoryEntry>>(
                    File.ReadAllText(HistoryPath), JsonOptions);

                if (stored is not null)
                {
                    return new TransferHistory(Sanitize(stored));
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Не удалось прочитать историю передач", ex);
        }

        return new TransferHistory(new List<HistoryEntry>());
    }

    public void Add(HistoryEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.FullPath)) return;

        lock (_gate)
        {
            _entries.RemoveAll(existing =>
                string.Equals(existing.FullPath, entry.FullPath, StringComparison.OrdinalIgnoreCase));
            _entries.Insert(0, entry);
            if (_entries.Count > MaxEntries)
                _entries.RemoveRange(MaxEntries, _entries.Count - MaxEntries);
        }

        Save();
    }

    public void Remove(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath)) return;

        int removed;
        lock (_gate)
        {
            removed = _entries.RemoveAll(entry =>
                string.Equals(entry.FullPath, fullPath, StringComparison.OrdinalIgnoreCase));
        }

        if (removed > 0) Save();
    }

    public void Clear()
    {
        lock (_gate) _entries.Clear();
        Save();
    }

    /// <summary>Drops entries whose file was deleted outside the application.</summary>
    public int RemoveMissing()
    {
        int removed;
        lock (_gate)
        {
            removed = _entries.RemoveAll(entry => !File.Exists(entry.FullPath));
        }

        if (removed > 0) Save();
        return removed;
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDirectory);

            List<HistoryEntry> snapshot;
            lock (_gate) snapshot = _entries.ToList();

            // Write next to the real file first so a crash cannot leave half a list behind.
            var temporary = HistoryPath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(snapshot, JsonOptions));
            File.Move(temporary, HistoryPath, overwrite: true);
        }
        catch (Exception ex)
        {
            AppLog.Error("Не удалось сохранить историю передач", ex);
        }
    }

    private static List<HistoryEntry> Sanitize(List<HistoryEntry> source)
    {
        var result = new List<HistoryEntry>(source.Count);
        foreach (var entry in source)
        {
            if (entry is null || string.IsNullOrWhiteSpace(entry.FullPath)) continue;
            result.Add(entry with { CompletedAt = entry.CompletedAt });
            if (result.Count >= MaxEntries) break;
        }

        return result;
    }
}
