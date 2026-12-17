using Microsoft.Win32;
using MmcssTweaker.Core;

namespace MmcssTweaker.Windows;

internal sealed class RxProfile
{
    internal const string Root = RegistryPaths.ServicesRoot +
        @"\ExecutionContext\Parameters\Reserved\ExecutionContextProfiles";
    private const Area Profile = Area.ExecutionProfile;
    private const Area Slots = Area.ExecutionSlots;
    internal int Cpu { get; }
    private readonly string slot;
    private readonly string name;
    private readonly string legacy;
    private readonly Setting[] values;

    internal RxProfile(int cpu)
    {
        if (cpu is < 0 or > 63) throw new ArgumentOutOfRangeException(nameof(cpu));
        Cpu = cpu;
        slot = $"cpu_{cpu}";
        // Preserve the identifier used in existing backups even when the priority changes.
        name = $"MmcssTweakerCpu{cpu}P15";
        legacy = $"RealtekTestCPU{cpu}P15";
        values =
        [
            new(Profile, "Flags", 0), new(Profile, "MaxTimeAtDispatch", 0),
            new(Profile, "DispatchTimeWarning", 10000), new(Profile, "DispatchTimeWarningInterval", 3600000),
            new(Profile, "DpcWatchdogTimerThreshold", 80), new(Profile, "WorkerThreadPriority", 15),
            new(Slots, slot, Text: name)
        ];
    }

    internal uint? Priority(RegistryKey root)
    {
        if (root.GetValue(slot, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not string current ||
            current.Length == 0 || current.Contains('\\') || root.GetValueKind(slot) != RegistryValueKind.String)
            return null;
        using var key = root.OpenSubKey(current);
        return key?.GetValue("WorkerThreadPriority") is int p and >= 1 and <= 15 ? (uint)p : null;
    }

    private bool Matches(RegistryKey key, bool fixedPriority) =>
        key.ValueCount == values.Length - 1 && key.SubKeyCount == 0 &&
        values[..^1].All(v => key.GetValue(v.Name) is int n &&
            (v.Name == "WorkerThreadPriority" && !fixedPriority ? n is >= 1 and <= 15 : n == v.Number));

    private bool LegacyExists(RegistryKey root)
    {
        using var key = root.OpenSubKey(legacy);
        return key != null && Matches(key, true);
    }

    internal bool Available(RegistryKey root)
    {
        using var existing = root.OpenSubKey(name);
        if (!root.GetValueNames().Contains(slot, StringComparer.OrdinalIgnoreCase)) return existing == null;
        if (root.GetValueKind(slot) != RegistryValueKind.String) return false;
        var current = root.GetValue(slot) as string;
        if (existing == null) return current == legacy && LegacyExists(root);
        return current == name && Matches(existing, false) &&
            !root.GetValueNames().Any(n => n != slot && string.Equals(root.GetValue(n) as string, name,
                StringComparison.OrdinalIgnoreCase));
    }

    internal void ValidateRestore(RegistryKey root, KeyState[] target)
    {
        EnsureAvailable(root);
        if (target.Single(k => k.Area == Slots).Values.Single().Text == legacy && !LegacyExists(root))
            throw new InvalidDataException("Original RX profile missing or changed.");
    }

    internal void EnsureAvailable(RegistryKey root)
    {
        if (!Available(root))
            throw new InvalidOperationException($"ExecutionContext: {slot} already has a custom profile.");
    }

    internal BackupManager Manager(RegistryHive hive, Dictionary<Area, string> paths, Field[] schema, string directory, RssAdapter? adapter = null)
    {
        var scoped = new Dictionary<Area, string>(paths)
        {
            [Profile] = paths[Slots] + @"\" + name
        };
        if (adapter != null) scoped[Area.AdapterRss] = adapter.Path;
        var rss = adapter == null ? [] : (adapter with { Cpu = Cpu }).Settings();
        if (adapter?.AssignAffinity == true)
        {
            scoped[Area.AdapterAffinity] = adapter.AffinityPath ?? throw new InvalidDataException();
            rss = [.. rss, .. RssAdapter.AffinitySettings(Cpu)];
        }
        Field[] fields = [.. schema, .. values.Concat(rss).Select(v => new Field(v.Area, v.Name))];
        return new(new RegistryStore(hive, scoped, fields, adapter?.Id), directory, fields);
    }

    internal Setting[] AppendTo(Setting[] changes, uint priority = 15)
    {
        if (priority is < 1 or > 15) throw new ArgumentOutOfRangeException(nameof(priority));
        return [.. changes, .. values.Select(v => v.Name == "WorkerThreadPriority" ? v with { Number = priority } : v)];
    }

    // Accept only the managed profile, an empty slot or the verified original test binding.
    internal static RxProfile? FromBackup(KeyState[] target)
    {
        if (!target.Any(k => k.Area is Profile or Slots)) return null;
        var binding = target.Single(k => k.Area == Slots);
        var profile = target.Single(k => k.Area == Profile);
        var entry = binding.Values.Single();
        if (!binding.Exists || entry.Name is not ['c','p','u','_', .. var suffix] ||
            !int.TryParse(suffix, out int cpu)) throw new InvalidDataException();
        var rx = new RxProfile(cpu);
        if (entry.Name != rx.slot) throw new InvalidDataException();
        if (profile.Exists)
        {
            var priority = profile.Values.Single(v => v.Name == "WorkerThreadPriority").Number;
            if (priority is not (>= 1 and <= 15) ||
                !rx.AppendTo([], priority.Value).ToHashSet().SetEquals([.. profile.Values, entry]))
                throw new InvalidDataException();
        }
        else if ((!entry.Missing && entry.Text != rx.legacy) || profile.Values.Any(v => !v.Missing))
            throw new InvalidDataException();
        return rx;
    }
}
