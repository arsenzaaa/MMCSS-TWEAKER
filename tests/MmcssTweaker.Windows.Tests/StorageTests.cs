using Microsoft.Win32;
using MmcssTweaker.Core;
using Xunit;

namespace MmcssTweaker.Windows.Tests;

public sealed class StorageTests : IDisposable
{
    private const Area Group = Area.SystemProfile;
    private readonly string path = @"Software\MmcssTweaker.Tests." + Guid.NewGuid().ToString("N");
    private readonly string dir = Directory.CreateTempSubdirectory().FullName;
    private readonly Field[] schema = [new(Group, "Example"), new(Group, "Other")];
    private readonly RegistryStore store;
    private readonly BackupManager manager;

    public StorageTests()
    {
        store = new(RegistryHive.CurrentUser, new Dictionary<Area, string> { [Group] = path }, schema);
        manager = new(store, dir, schema);
    }

    [Fact]
    public void ResetBacksUpBeforeReplacingAndRemovingValues()
    {
        using var key = Registry.CurrentUser.CreateSubKey(path);
        key.SetValue("Example", 42);
        key.SetValue("Other", 23);
        key.SetValue("Unrelated", "keep");
        manager.Reset([new(Group, "Example", 7), new(Group, "Other")]);
        Assert.Equal(7, key.GetValue("Example"));
        Assert.Null(key.GetValue("Other"));
        Assert.Equal("keep", key.GetValue("Unrelated"));
        manager.Restore(Assert.Single(manager.Files()));
        Assert.Equal(42, key.GetValue("Example"));
        Assert.Equal(23, key.GetValue("Other"));
    }

    [Fact]
    public void ResetDoesNotCreateAnEmptyKey()
    {
        manager.Reset([new(Group, "Example"), new(Group, "Other")]);
        Assert.False(store.Capture()[0].Exists);
    }

    [Fact]
    public void OlderSnapshotsLeaveNewFieldsUntouched()
    {
        var paths = new Dictionary<Area, string>
        {
            [Area.AudioTask] = path + @"\First",
            [Area.ProAudioTask] = path + @"\Second"
        };
        Field[] previous = [new(Area.AudioTask, "Example"), new(Area.ProAudioTask, "Example")];
        Field[] current = [.. previous, new(Area.AudioTask, "Clock Rate"), new(Area.ProAudioTask, "Clock Rate")];
        var legacy = new BackupManager(new RegistryStore(RegistryHive.CurrentUser, paths, previous), dir, previous);
        legacy.Backup();
        string file = Assert.Single(legacy.Files());
        var updated = new RegistryStore(RegistryHive.CurrentUser, paths, current);
        var backups = new BackupManager(updated, dir, current);
        backups.Apply([new(Area.AudioTask, "Clock Rate", 17), new(Area.ProAudioTask, "Clock Rate", 23)]);
        backups.Restore(file);
        Assert.Equal(new uint?[] { 17, 23 }, updated.Capture().Select(k => k.Values.Last().Number));
    }

    [Fact]
    public void RestoresMissingKey()
    {
        manager.Apply([new(Group, "Example", 42)]);
        Assert.Equal(42u, store.Capture()[0].Values[0].Number);
        manager.Restore(Assert.Single(manager.Files()));
        Assert.False(store.Capture()[0].Exists);
    }

    [Fact]
    public void PreservesOtherDataAndUnsignedValues()
    {
        using var key = Registry.CurrentUser.CreateSubKey(path);
        key.SetValue("Example", -1);
        key.SetValue("Unrelated", "abc");
        manager.Apply([new(Group, "Example", 7), new(Group, "Other", 0)]);
        manager.Restore(Assert.Single(manager.Files()));
        Assert.Equal(uint.MaxValue, store.Capture()[0].Values[0].Number);
        Assert.Null(key.GetValue("Other"));
        Assert.Equal("abc", key.GetValue("Unrelated"));
    }

    [Fact]
    public void InvalidBackupCannotWriteUnknownNames()
    {
        manager.Backup();
        string file = Assert.Single(manager.Files());
        string full = Path.Combine(dir, file);
        File.WriteAllText(full, File.ReadAllText(full).Replace("Example", "Unexpected"));
        Assert.Throws<InvalidDataException>(() => manager.Restore(file));
        Assert.False(store.Capture()[0].Exists);
        Assert.Throws<FileNotFoundException>(() => manager.Restore("../" + file));
    }

    [Fact]
    public void FailedSavePreventsWrites()
    {
        string file = Path.Combine(dir, "block");
        File.WriteAllText(file, "");
        var blocked = new BackupManager(store, file, schema);
        Assert.ThrowsAny<IOException>(() => blocked.Apply([new(Group, "Example", 1)]));
        Assert.False(store.Capture()[0].Exists);
    }

    [Fact]
    public void FailedWriteRollsBack()
    {
        manager.Apply([new(Group, "Example", 10)]);
        var broken = new BackupManager(new FailOnce(store), dir, schema);
        Assert.Throws<IOException>(() => broken.Apply([new(Group, "Example", 2), new(Group, "Other", 3)]));
        Assert.Equal(10u, store.Capture()[0].Values[0].Number);
        Assert.True(store.Capture()[0].Values[1].Missing);
    }

    private sealed class FailOnce(IStore inner) : IStore
    {
        private bool failed;
        public KeyState[] Capture() => inner.Capture();
        public void Write(KeyState key)
        {
            if (failed) { inner.Write(key); return; }
            failed = true;
            inner.Write(key with { Values = [key.Values.First()] });
            throw new IOException("Simulated interruption");
        }
    }

    [Fact]
    public void ScopedBackupRestoresBindingWithoutTouchingOtherProcessors()
    {
        var paths = new Dictionary<Area, string> { [Group] = path, [Area.ExecutionSlots] = path + @"\Profiles" };
        using var root = Registry.CurrentUser.CreateSubKey(paths[Area.ExecutionSlots]);
        root.SetValue("cpu_4", "Other");
        var rx = new RxProfile(2);
        rx.EnsureAvailable(root);
        var scoped = rx.Manager(RegistryHive.CurrentUser, paths, schema, dir);
        scoped.Apply(rx.AppendTo([new(Group, "Example", 1)]));
        var before = manager.ReadBackup(Assert.Single(manager.Files()));
        Assert.NotNull(RxProfile.FromBackup(before));
        rx.EnsureAvailable(root);
        Assert.NotNull(rx.Priority(root));
        scoped.Restore(before);
        Assert.Null(root.GetValue("cpu_2"));
        Assert.Empty(root.GetSubKeyNames());
        Assert.Equal("Other", root.GetValue("cpu_4"));
        var redo = manager.ReadBackup(manager.Files().First());
        Assert.NotNull(RxProfile.FromBackup(redo));
        root.SetValue("cpu_2", "Custom");
        Assert.Throws<InvalidOperationException>(() => rx.EnsureAvailable(root));
        var binding = redo.Single(k => k.Area == Area.ExecutionSlots);
        binding.Values[0] = binding.Values[0] with { Text = "Custom" };
        Assert.Throws<InvalidDataException>(() => RxProfile.FromBackup(redo));
    }

    [Fact]
    public void ManualRxEditPreservesOriginalTestProfileAndRestoresBinding()
    {
        var paths = new Dictionary<Area, string> { [Group] = path, [Area.ExecutionSlots] = path + @"\Profiles" };
        using var root = Registry.CurrentUser.CreateSubKey(paths[Area.ExecutionSlots]);
        const string legacy = "RealtekTestCPU2P15";
        var rx = new RxProfile(2);
        using var original = root.CreateSubKey(legacy);
        foreach (var v in rx.AppendTo([]).Where(v => v.Area == Area.ExecutionProfile))
            original.SetValue(v.Name, (int)v.Number!.Value);
        root.SetValue("cpu_2", legacy);
        rx.EnsureAvailable(root);
        var scoped = rx.Manager(RegistryHive.CurrentUser, paths, schema, dir);
        scoped.Apply(rx.AppendTo([], 11));
        var before = manager.ReadBackup(Assert.Single(manager.Files()));
        Assert.Equal(11u, rx.Priority(root));
        rx.EnsureAvailable(root);
        scoped.Apply(rx.AppendTo([], 3));
        Assert.Equal(3u, rx.Priority(root));
        Assert.Equal(15, original.GetValue("WorkerThreadPriority"));
        RxProfile.FromBackup(before)!.ValidateRestore(root, before);
        scoped.Restore(before);
        Assert.Equal(legacy, root.GetValue("cpu_2"));
        Assert.Equal(15u, rx.Priority(root));
        Assert.Single(root.GetSubKeyNames());
    }

    [Fact]
    public void AffinitySelectsLowestLogicalCpuAcrossRegistryTypes()
    {
        Assert.Equal(10, RssAdapter.FirstCpu(new byte[] { 0, 12 }, 16));
        Assert.Equal(0, RssAdapter.FirstCpu(5, 8));
        Assert.Equal(31, RssAdapter.FirstCpu(int.MinValue, 32));
        Assert.Equal(48, RssAdapter.FirstCpu(1L << 48, 64));
        Assert.Null(RssAdapter.FirstCpu(0, 16));
        Assert.Null(RssAdapter.FirstCpu(32, 4));
        Assert.Null(RssAdapter.FirstCpu(null, 8));
    }

    [Fact]
    public void RssAndPriorityRestoreTogetherOnOriginalAdapterOnly()
    {
        var adapter = new RssAdapter(Guid.NewGuid(), path + @"\Adapter", 6);
        var paths = new Dictionary<Area, string> { [Group] = path, [Area.ExecutionSlots] = path + @"\Profiles" };
        using var root = Registry.CurrentUser.CreateSubKey(paths[Area.ExecutionSlots]);
        using var key = Registry.CurrentUser.CreateSubKey(adapter.Path);
        key.SetValue("NetCfgInstanceId", adapter.Id.ToString("B"));
        key.SetValue("*RSS", "0");
        key.SetValue("*NumRssQueues", "4");
        var rx = new RxProfile(6);
        var scoped = rx.Manager(RegistryHive.CurrentUser, paths, schema, dir, adapter);
        scoped.Apply(rx.AppendTo(adapter.Settings(), 12));
        Assert.Equal("1", key.GetValue("*RSS"));
        Assert.Equal("6", key.GetValue("*RssBaseProcNumber"));
        Assert.Equal("6", key.GetValue("*RssMaxProcNumber"));
        Assert.Equal("1", key.GetValue("*MaxRssProcessors"));
        Assert.Equal("1", key.GetValue("*NumRssQueues"));
        Assert.Equal(12u, rx.Priority(root));
        var before = manager.ReadBackup(Assert.Single(manager.Files()));
        var rss = before.Single(k => k.Area == Area.AdapterRss);
        adapter.ValidateBackup(rss);
        Assert.Throws<InvalidDataException>(() => adapter.ValidateBackup(rss with { AdapterId = Guid.NewGuid() }));
        key.SetValue("NetCfgInstanceId", Guid.NewGuid().ToString("B"));
        Assert.Throws<InvalidOperationException>(() => scoped.Restore(before));
        key.SetValue("NetCfgInstanceId", adapter.Id.ToString("B"));
        scoped.Restore(before);
        Assert.Equal("0", key.GetValue("*RSS"));
        Assert.Equal("4", key.GetValue("*NumRssQueues"));
        Assert.Null(key.GetValue("*RssBaseProcNumber"));
        Assert.Null(root.GetValue("cpu_6"));
    }

    [Fact]
    public void AffinityFallbackHonorsExplicitPolicyAndPhysicalCores()
    {
        NicAffinity.Logical[] topology = [
            new(0, 0, 0, 1), new(1, 0, 0, 1), new(2, 1, 0, 1), new(3, 1, 0, 1),
            new(4, 2, 0, 1), new(5, 2, 0, 1), new(6, 3, 0, 0)];
        var ratings = topology.ToDictionary(lp => lp.Cpu, lp => 100 + lp.Cpu);
        Assert.Equal(4, NicAffinity.Choose(topology, ratings));
        Assert.Equal(2, NicAffinity.Choose(topology, ratings, 1UL << 5));
        Assert.Equal(2, NicAffinity.Choose(topology, []));
        Assert.Equal(((int?)4, true), RssAdapter.Resolve(null, null, 7, true, () => 4));
        Assert.Equal(((int?)2, false), RssAdapter.Resolve(4, 12, 7, true, () => throw new Exception()));
        Assert.Null(RssAdapter.Resolve(3, null, 7, true, () => 4).Cpu);
        Assert.Null(RssAdapter.Resolve(null, null, 7, false, () => 4).Cpu);
    }

    [Fact]
    public void AutomaticAffinityRoundTripsWithRssAndProtectsLaterManualChanges()
    {
        var adapter = new RssAdapter(Guid.NewGuid(), path + @"\Adapter", 10, path + @"\IRQ", true);
        var paths = new Dictionary<Area, string> { [Group] = path, [Area.ExecutionSlots] = path + @"\Profiles" };
        using var root = Registry.CurrentUser.CreateSubKey(paths[Area.ExecutionSlots]);
        using var key = Registry.CurrentUser.CreateSubKey(adapter.Path);
        key.SetValue("NetCfgInstanceId", adapter.Id.ToString("B"));
        var rx = new RxProfile(10);
        var scoped = rx.Manager(RegistryHive.CurrentUser, paths, schema, dir, adapter);
        scoped.Apply(rx.AppendTo([.. adapter.Settings(), .. RssAdapter.AffinitySettings(10)], 12));
        var before = manager.ReadBackup(Assert.Single(manager.Files()));
        var saved = before.Single(k => k.Area == Area.AdapterAffinity);
        using (var irq = Registry.CurrentUser.OpenSubKey(adapter.AffinityPath!, true)!)
        {
            Assert.Equal(4, irq.GetValue("DevicePolicy"));
            Assert.Equal(new byte[] { 0, 4 }, (byte[])irq.GetValue("AssignmentSetOverride")!);
            irq.SetValue("AssignmentSetOverride", new byte[] { 2 });
            Assert.Throws<InvalidOperationException>(() => adapter.ValidateAffinity(saved, 10, RegistryHive.CurrentUser));
            irq.SetValue("AssignmentSetOverride", new byte[] { 0, 4 });
        }
        adapter.ValidateAffinity(saved, 10, RegistryHive.CurrentUser);
        scoped.Restore(before);
        Assert.Null(Registry.CurrentUser.OpenSubKey(adapter.AffinityPath!));
        Assert.Null(key.GetValue("*RSS"));
        Assert.Null(root.GetValue("cpu_10"));
        var redo = manager.ReadBackup(manager.Files().First());
        adapter.ValidateAffinity(redo.Single(k => k.Area == Area.AdapterAffinity), 10, RegistryHive.CurrentUser);
        scoped.Restore(redo);
        using var restored = Registry.CurrentUser.OpenSubKey(adapter.AffinityPath!);
        Assert.Equal(RegistryValueKind.Binary, restored!.GetValueKind("AssignmentSetOverride"));
    }

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(path, false);
        Directory.Delete(dir, true);
    }
}
