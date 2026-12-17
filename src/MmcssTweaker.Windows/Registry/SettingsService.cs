using Microsoft.Win32;
using MmcssTweaker.Core;

namespace MmcssTweaker.Windows;

public sealed class SettingsService : ISettingsService
{
    private readonly RegistryStore store;
    private readonly BackupManager manager;

    private readonly string directory;
    private readonly Field[] schema;
    private readonly Dictionary<Area, string> paths;

    public SettingsService(string directory)
    {
        this.directory = directory;
        schema = [.. Editor.Fields, new(Area.AudioTask, "Background Only"),
            .. Editor.Fields.Where(f => f.Area == Area.AudioTask).Select(f => f with { Area = Area.ProAudioTask }),
            new(Area.ProAudioTask, "Background Only"),
            new(Area.AudioTask, "Clock Rate"), new(Area.ProAudioTask, "Clock Rate")];
        paths = new()
        {
            [Area.SystemProfile] = RegistryPaths.SystemProfile,
            [Area.NdisParameters] = RegistryPaths.NdisParameters,
            [Area.AudioTask] = RegistryPaths.AudioTask,
            [Area.ProAudioTask] = RegistryPaths.ProAudioTask,
            [Area.ExecutionSlots] = RxProfile.Root
        };
        store = new(RegistryHive.LocalMachine, paths, schema);
        manager = new(store, directory, schema);
    }

    public Snapshot Read()
    {
        var (cx, adapter) = NetAdapterCxDetector.Detect();
        var target = adapter?.Target;
        using var root = target != null ? Registry.LocalMachine.OpenSubKey(RxProfile.Root) : null;
        var rx = target != null ? new RxProfile(target.Cpu) : null;
        return new(store.Capture().SelectMany(k => k.Values).ToArray(), cx, root == null ? null : target,
            root != null ? rx?.Priority(root) : null, root != null && rx?.Available(root) == true,
            target != null && adapter!.Configured());
    }

    private BackupManager Scoped(RxProfile rx, RssAdapter? adapter) =>
        rx.Manager(RegistryHive.LocalMachine, paths, schema, directory, adapter);

    public void Backup() => Exclusive(() =>
    {
        if (NetAdapterCxDetector.Detect().Adapter is { Cpu: int cpu } adapter)
        {
            using var root = Registry.LocalMachine.OpenSubKey(RxProfile.Root);
            var rx = new RxProfile(cpu);
            if (root != null && rx.Available(root))
            {
                Scoped(rx, adapter).Backup();
                return;
            }
        }
        manager.Backup();
    });

    public void ResetDefaults() => Exclusive(() => manager.Reset(Defaults.Values()));
    public string[] Backups() => manager.Files();
    public void Restore(string file) => Exclusive(() =>
    {
        var target = manager.ReadBackup(file);
        if (RxProfile.FromBackup(target) is not { } rx)
        {
            manager.Restore(target);
            return;
        }
        using var root = Registry.LocalMachine.OpenSubKey(RxProfile.Root) ?? throw new InvalidDataException();
        rx.ValidateRestore(root, target);
        RssAdapter? adapter = null;
        if (target.SingleOrDefault(k => k.Area == Area.AdapterRss) is { } rss)
        {
            adapter = NetAdapterCxDetector.Detect().Adapter ?? throw new InvalidDataException("Adapter unavailable.");
            adapter.ValidateBackup(rss);
            var affinity = target.SingleOrDefault(k => k.Area == Area.AdapterAffinity);
            if (affinity != null) adapter.ValidateAffinity(affinity, rx.Cpu);
            adapter = adapter with { AssignAffinity = affinity != null };
        }
        Scoped(rx, adapter).Restore(target);
    });

    public void Apply(Setting[] values, RssTarget? expectedTarget = null) => Exclusive(() =>
    {
        var rx = values.SingleOrDefault(v => v.Area == Area.ExecutionProfile);
        if (rx == null)
        {
            manager.Apply(values);
            return;
        }
        if (rx.Name != Editor.RxPriority.Name || rx.Text != null || rx.Number is not (>= 1 and <= 15))
            throw new InvalidDataException();
        ApplyRx(values.Where(v => v.Area != Area.ExecutionProfile).ToArray(), rx.Number.Value,
            NetAdapterCxDetector.Detect().Adapter, expectedTarget);
    });


    public void Optimize(MmcssPreset preset, RssTarget? expectedTarget = null) => Exclusive(() =>
    {
        var (cx, adapter) = NetAdapterCxDetector.Detect();
        if (cx != preset.IsCx())
            throw new InvalidOperationException("Network adapter changed. Refresh and select the profile again.");
        var changes = Presets.Create(preset);
        if (preset != MmcssPreset.NetAdapterCxInternet)
        {
            manager.Apply(changes);
            return;
        }

        ApplyRx(changes, 15, adapter, expectedTarget);
    });

    private void ApplyRx(Setting[] changes, uint priority, RssAdapter? adapter, RssTarget? expectedTarget)
    {
        if (adapter?.Target is not { } target || target != expectedTarget)
            throw new InvalidOperationException("Network adapter or IRQ affinity changed. Refresh and retry.");
        using var root = Registry.LocalMachine.OpenSubKey(RxProfile.Root) ?? throw new InvalidDataException();
        var rx = new RxProfile(target.Cpu);
        rx.EnsureAvailable(root);
        Setting[] combined = [.. changes, .. adapter.Settings()];
        if (target.AssignAffinity)
            combined = [.. combined, .. RssAdapter.AffinitySettings(target.Cpu)];
        if (rx.Priority(root) != priority) combined = rx.AppendTo(combined, priority);
        Scoped(rx, adapter).Apply(combined);
    }

    private static void Exclusive(Action action)
    {
        using var mutex = new Mutex(false, @"Global\MmcssTweaker.Settings");
        try
        {
            if (!mutex.WaitOne(TimeSpan.FromSeconds(5))) throw new TimeoutException();
        }
        catch (AbandonedMutexException) { /* Ownership transferred to this thread. */ }
        try { action(); }
        finally { mutex.ReleaseMutex(); }
    }
}
