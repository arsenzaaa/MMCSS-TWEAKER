using System.Text.Json;
using MmcssTweaker.Core;

namespace MmcssTweaker.Windows;

internal sealed class BackupManager(IStore store, string directory, IReadOnlyList<Field> schema)
{
    public string[] Files() => Directory.Exists(directory)
        ? Directory.GetFiles(directory, "*.json").Select(f => Path.GetFileName(f))
            .OrderDescending(StringComparer.Ordinal).ToArray() : [];

    private void Save(KeyState[] snapshot)
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, $"{DateTime.UtcNow:yyyy-MM-dd_HH-mm-ss-fffffff}.json");
        using (var stream = new FileStream(path + ".tmp", FileMode.CreateNew, FileAccess.Write))
        {
            JsonSerializer.Serialize(stream, snapshot);
            stream.Flush(true);
        }
        File.Move(path + ".tmp", path);
    }

    public void Backup() => Save(store.Capture());

    public void Reset(IEnumerable<Setting> defaults)
    {
        var target = defaults.GroupBy(s => s.Area)
            .Select(g => new KeyState(g.Key, true, g.ToArray())).ToArray();
        Commit(target, restore: true, reset: true);
    }

    public void Restore(string file) => Restore(ReadBackup(file));

    internal KeyState[] ReadBackup(string file)
    {
        if (!Files().Contains(file, StringComparer.Ordinal)) throw new FileNotFoundException(file);
        using var stream = File.OpenRead(Path.Combine(directory, file));
        return JsonSerializer.Deserialize<KeyState[]>(stream) ?? throw new InvalidDataException();
    }

    internal void Restore(KeyState[] target) => Commit(target, true);

    public void Apply(Setting[] changes)
    {
        if (changes.Length == 0) return;
        Commit(changes.GroupBy(s => s.Area).Select(g => new KeyState(g.Key, true, g.ToArray())).ToArray(), false);
    }

    private void Commit(KeyState[] target, bool restore, bool reset = false)
    {
        // Never accept a registry path or arbitrary value name from a backup.
        var remaining = schema.ToDictionary(f => (f.Area, f.Name));
        HashSet<Area> areas = [];
        foreach (var key in target)
        {
            if (key == null || !areas.Add(key.Area) || key.Values is not { Length: > 0 })
                throw new InvalidDataException();
            foreach (var item in key.Values)
            {
                if (item == null || item.Area != key.Area || !remaining.Remove((item.Area, item.Name), out var field)
                    || (!key.Exists && !item.Missing) || (!restore && item.Missing)
                    || (field.IsText ? item.Number != null : item.Text != null))
                    throw new InvalidDataException();
            }
        }
        // Earlier snapshots and the original reset operation omit both Clock Rate values.
        // Leave those values untouched rather than interpreting their absence as deletion.
        if (restore && remaining.Count != 0 &&
            !(remaining.Count == 2 && remaining.ContainsKey((Area.AudioTask, "Clock Rate"))
              && remaining.ContainsKey((Area.ProAudioTask, "Clock Rate"))))
            throw new InvalidDataException();

        var before = store.Capture();
        Save(before);
        Stack<KeyState> undo = new();
        try
        {
            foreach (var key in target)
            {
                var old = before.Single(s => s.Area == key.Area);
                if (reset && !old.Exists && key.Values.All(v => v.Missing)) continue;
                var names = key.Values.Select(v => v.Name).ToHashSet();
                undo.Push(old with { Values = old.Values.Where(v => names.Contains(v.Name)).ToArray() });
                store.Write(key);
            }
        }
        catch (Exception failure)
        {
            List<Exception> errors = [failure];
            foreach (var key in undo)
            {
                try { store.Write(key); }
                catch (Exception error) { errors.Add(error); }
            }
            if (errors.Count > 1) throw new AggregateException("Rollback incomplete", errors);
            throw;
        }
    }
}
