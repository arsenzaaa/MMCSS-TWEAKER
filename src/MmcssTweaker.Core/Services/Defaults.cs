namespace MmcssTweaker.Core;

// Original Tweaker reset values, restricted to fields covered by the backup schema.
public static class Defaults
{
    public static IEnumerable<Setting> Values()
    {
        yield return new(Area.SystemProfile, "NetworkThrottlingIndex", 10);
        yield return new(Area.SystemProfile, "SystemResponsiveness", 20);
        foreach (string name in new[] { "NoLazyMode", "LazyModeTimeout", "SchedulerPeriod",
                     "IdleDetectionCycles", "MaxThreadsPerProcess", "MaxThreadsTotal", "SchedulerTimerResolution" })
            yield return new(Area.SystemProfile, name);

        foreach (var area in new[] { Area.AudioTask, Area.ProAudioTask })
        {
            bool audio = area == Area.AudioTask;
            yield return new(area, "Affinity", 0);
            yield return new(area, "Background Only", Text: audio ? "True" : "False");
            yield return new(area, "Priority", audio ? 6u : 1u);
            yield return new(area, "Scheduling Category", Text: audio ? "Medium" : "High");
            yield return new(area, "BackgroundPriority");
            yield return new(area, "Priority When Yielded");
            yield return new(area, "Latency Sensitive");
        }
        yield return new(Area.NdisParameters, "ReceiveWorkerThreadPriority");
    }
}
