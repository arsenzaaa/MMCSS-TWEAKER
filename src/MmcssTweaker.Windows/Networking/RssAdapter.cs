using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using MmcssTweaker.Core;

namespace MmcssTweaker.Windows;

internal sealed record RssAdapter(Guid Id, string Path, int? Cpu, string? AffinityPath = null, bool AssignAffinity = false)
{
    internal RssTarget? Target => Cpu is int n ? new(Id, n, AssignAffinity) : null;

    [DllImport("kernel32.dll")]
    private static extern ushort GetActiveProcessorGroupCount();

    [DllImport("kernel32.dll")]
    private static extern uint GetActiveProcessorCount(ushort group);

    internal static RssAdapter? Find(RegistryKey adapter, string subKey, bool allowAutomatic)
    {
        if (!Guid.TryParse(adapter.GetValue("NetCfgInstanceId") as string, out var id)) return null;
        int? cpu = null;
        string? path = null;
        bool assign = false;
        try
        {
            // AssignmentSetOverride does not identify a processor group.
            if (GetActiveProcessorGroupCount() == 1 && adapter.GetValue("DeviceInstanceID") is string device)
            {
                path = $@"SYSTEM\CurrentControlSet\Enum\{device}\Device Parameters\Interrupt Management\Affinity Policy";
                using var affinity = Registry.LocalMachine.OpenSubKey(path);
                (cpu, assign) = Resolve(affinity?.GetValue("DevicePolicy"), affinity?.GetValue("AssignmentSetOverride"),
                    GetActiveProcessorCount(0), allowAutomatic, NicAffinity.Select);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            // Other settings stay available when IRQ affinity cannot be read.
        }
        return new(id, RegistryPaths.NetworkAdapterClass + @"\" + subKey, cpu, path, assign);
    }

    internal static (int? Cpu, bool Assign) Resolve(object? policy, object? mask, uint count,
        bool allowAutomatic, Func<int?> select)
    {
        if (policy is 4 && mask != null) return (FirstCpu(mask, count), false);
        if (!allowAutomatic || policy is not (null or 0 or 4) || mask != null) return (null, false);
        int? cpu = select();
        return cpu is >= 0 and < 64 && cpu < count ? (cpu, true) : (null, false);
    }

    internal static Setting[] AffinitySettings(int cpu)
    {
        if (cpu is < 0 or >= 64) throw new InvalidDataException();
        int length = cpu / 8 + 1;
        string mask = Convert.ToHexString(BitConverter.GetBytes(1UL << cpu), 0, length);
        return [new(Area.AdapterAffinity, "AssignmentSetOverride", Text: mask),
            new(Area.AdapterAffinity, "DevicePolicy", 4)];
    }

    internal void ValidateAffinity(KeyState state, int cpu, RegistryHive hive = RegistryHive.LocalMachine)
    {
        var mask = state.Values.Single(v => v.Name == "AssignmentSetOverride");
        var policy = state.Values.Single(v => v.Name == "DevicePolicy");
        var expected = AffinitySettings(cpu);
        if (AffinityPath == null || state.AdapterId != Id ||
            (mask.Missing ? policy.Number is not (null or 0 or 4) : !expected.ToHashSet().SetEquals(state.Values)))
            throw new InvalidDataException("Invalid IRQ backup.");
        using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = root.OpenSubKey(AffinityPath);
        var current = key?.GetValue("AssignmentSetOverride");
        if (current == null && key?.GetValue("DevicePolicy") is null or 0 or 4) return;
        if (current is not byte[] data || Convert.ToHexString(data) != expected[0].Text ||
            key?.GetValue("DevicePolicy") is not 4)
            throw new InvalidOperationException("IRQ affinity changed. Restore cancelled.");
    }

    internal static int? FirstCpu(object? value, uint count)
    {
        ulong mask = ToMask(value);
        int cpu = BitOperations.TrailingZeroCount(mask);
        return mask != 0 && cpu < count ? cpu : null;
    }

    internal static ulong ToMask(object? value) => value switch
        {
            int d => unchecked((uint)d),
            long q => unchecked((ulong)q),
            byte[] { Length: > 0 and <= 8 } b => b.Reverse().Aggregate(0UL, (m, x) => (m << 8) | x),
            _ => 0
        };

    internal Setting[] Settings()
    {
        if (Cpu is not (>= 0 and < 64)) throw new InvalidOperationException("No valid IRQ affinity.");
        string n = Cpu.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        static Setting Value(string name, string text) => new(Area.AdapterRss, name, Text: text);
        return [
            Value("*RSSProfile", "2"),
            Value("*RssBaseProcGroup", "0"), Value("*RssBaseProcNumber", n),
            Value("*RssMaxProcGroup", "0"), Value("*RssMaxProcNumber", n),
            Value("*MaxRssProcessors", "1"), Value("*NumRssQueues", "1"), Value("*RSS", "1")
        ];
    }

    internal bool Configured()
    {
        using var key = Registry.LocalMachine.OpenSubKey(Path);
        return !AssignAffinity && key != null && Settings().All(v => key.GetValue(v.Name) as string == v.Text);
    }

    internal void ValidateBackup(KeyState state)
    {
        if (!state.Exists || state.AdapterId != Id ||
            state.Values.Any(v => !v.Missing && !uint.TryParse(v.Text,
                System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _)))
            throw new InvalidDataException("Invalid RSS settings or different network adapter.");
    }
}
