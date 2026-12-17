using Microsoft.Win32;
using MmcssTweaker.Core;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("MmcssTweaker.Windows.Tests")]

namespace MmcssTweaker.Windows;

internal sealed record KeyState(Area Area, bool Exists, Setting[] Values, Guid? AdapterId = null);
internal interface IStore
{
    KeyState[] Capture();
    void Write(KeyState key);
}

internal sealed class RegistryStore(RegistryHive hive, IReadOnlyDictionary<Area, string> paths,
    IReadOnlyList<Field> fields, Guid? adapterId = null) : IStore
{
    public KeyState[] Capture()
    {
        using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        return fields.GroupBy(f => f.Area).Select(group =>
        {
            using var key = root.OpenSubKey(paths[group.Key]);
            if (group.Key == Area.AdapterRss) VerifyAdapter(key);
            return new KeyState(group.Key, key != null, group.Select(f =>
            {
                object? raw = key?.GetValue(f.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (raw is null) return new Setting(f.Area, f.Name);
                if (f.Area == Area.AdapterAffinity && f.Name == "AssignmentSetOverride" && raw is byte[] data)
                    return new Setting(f.Area, f.Name, Text: Convert.ToHexString(data));
                if (raw is int n && !f.IsText && key!.GetValueKind(f.Name) == RegistryValueKind.DWord)
                    return new Setting(f.Area, f.Name, unchecked((uint)n));
                if (raw is string s && f.IsText && key!.GetValueKind(f.Name) == RegistryValueKind.String)
                    return new Setting(f.Area, f.Name, Text: s);
                throw new InvalidDataException($"Unsupported registry type: {f.Area} / {f.Name}");
            }).ToArray(), group.Key is Area.AdapterRss or Area.AdapterAffinity ? adapterId : null);
        }).ToArray();
    }

    private void VerifyAdapter(RegistryKey? key)
    {
        if (adapterId == null || !Guid.TryParse(key?.GetValue("NetCfgInstanceId") as string, out var current) ||
            current != adapterId) throw new InvalidOperationException("Network adapter changed.");
    }

    public void Write(KeyState state)
    {
        using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        string path = paths[state.Area];
        if (state.Area == Area.AdapterAffinity)
        {
            using var adapter = root.OpenSubKey(paths[Area.AdapterRss]);
            VerifyAdapter(adapter);
        }
        using (var key = state.Exists && state.Area != Area.AdapterRss ? root.CreateSubKey(path) : root.OpenSubKey(path, true))
        {
            if (state.Area == Area.AdapterRss) VerifyAdapter(key);
            if (key == null) return;
            foreach (var item in state.Values)
            {
                if (item.Number is uint n) key.SetValue(item.Name, unchecked((int)n), RegistryValueKind.DWord);
                else if (state.Area == Area.AdapterAffinity && item.Text != null)
                    key.SetValue(item.Name, Convert.FromHexString(item.Text), RegistryValueKind.Binary);
                else if (item.Text != null) key.SetValue(item.Name, item.Text, RegistryValueKind.String);
                else key.DeleteValue(item.Name, false);
            }
            if (state.Exists || key.ValueCount != 0 || key.SubKeyCount != 0) return;
        }
        root.DeleteSubKey(path, false);
    }
}
