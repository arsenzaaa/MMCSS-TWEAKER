namespace MmcssTweaker.Core;

public enum MmcssPreset { Performance, Internet, NetAdapterCx, NetAdapterCxInternet }

public static class Presets
{
    public static bool IsCx(this MmcssPreset preset) =>
        preset is MmcssPreset.NetAdapterCx or MmcssPreset.NetAdapterCxInternet;

    public static Setting[] Create(MmcssPreset preset)
    {
        if (!Enum.IsDefined(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        List<Setting> values =
        [
            new(Area.SystemProfile, "NetworkThrottlingIndex", 0x0a),
            new(Area.SystemProfile, "SystemResponsiveness", 0x14),
            new(Area.SystemProfile, "MaxThreadsPerProcess", 0x08),
            new(Area.SystemProfile, "MaxThreadsTotal", 0x40),
            new(Area.SystemProfile, "NoLazyMode", 0),
            new(Area.SystemProfile, "SchedulerTimerResolution", 0x2710),
            new(Area.SystemProfile, "LazyModeTimeout", uint.MaxValue),
            new(Area.SystemProfile, "SchedulerPeriod", 0x000f4240),
            new(Area.SystemProfile, "IdleDetectionCycles", 0x1f)
        ];

        bool performance = preset == MmcssPreset.Performance;
        foreach (var area in new[] { Area.AudioTask, Area.ProAudioTask })
        {
            values.Add(new(area, "Affinity", 0));
            values.Add(new(area, "Clock Rate", 0x2710));
            values.Add(new(area, "Scheduling Category", Text: performance ? "Medium" : "Low"));
            values.Add(new(area, "Latency Sensitive", Text: "False"));
            if (performance)
            {
                values.Add(new(area, "Priority", 1));
                values.Add(new(area, "Priority When Yielded", 0x10));
            }
            else
            {
                values.Add(new(area, "BackgroundPriority", 3));
            }
        }

        if (!preset.IsCx())
            values.Add(new(Area.NdisParameters, "ReceiveWorkerThreadPriority", performance ? 8u : 0x10u));
        return values.ToArray();
    }
}
