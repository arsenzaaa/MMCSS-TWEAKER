using static MmcssTweaker.Core.Area;

namespace MmcssTweaker.Core;

public static class Editor
{
    public static Field RxPriority { get; } = new(ExecutionProfile, "WorkerThreadPriority", 1, 15);

    public static IReadOnlyList<Field> Fields { get; } = [
        new(SystemProfile, "MaxThreadsPerProcess", 8, 128),
        new(SystemProfile, "MaxThreadsTotal", 64, 65535),
        new(SystemProfile, "NetworkThrottlingIndex", 1, 70),
        new(SystemProfile, "SchedulerTimerResolution", 1, 10000),
        new(SystemProfile, "SystemResponsiveness", 10, 100),
        new(SystemProfile, "NoLazyMode", Choices: ["0", "1"]),
        new(SystemProfile, "SchedulerPeriod", 50000, 1000000),
        new(SystemProfile, "IdleDetectionCycles", 1, 31),
        new(SystemProfile, "LazyModeTimeout", Hex: true),
        new(AudioTask, "Affinity", Hex: true),
        new(AudioTask, "Latency Sensitive", Choices: ["False", "True"]),
        new(AudioTask, "Scheduling Category", Choices: ["Low", "Medium", "High"]),
        new(AudioTask, "Priority", 1, 8),
        new(AudioTask, "BackgroundPriority", 1, 8),
        new(AudioTask, "Priority When Yielded", 1, 19),
        new(NdisParameters, "ReceiveWorkerThreadPriority", 8, 31)
    ];

    public static bool Enabled(string name, string? category, bool lazy, bool unlimited, bool cx) => name switch
    {
        "SchedulerPeriod" or "IdleDetectionCycles" or "LazyModeTimeout" => lazy,
        "NetworkThrottlingIndex" => !unlimited,
        "Priority" => category == "Medium",
        "BackgroundPriority" => category == "Low",
        "Priority When Yielded" => category is "Medium" or "High",
        "ReceiveWorkerThreadPriority" => !cx && !unlimited && category is "Medium" or "High",
        _ => true
    };

    public static IEnumerable<Setting> Expand(IEnumerable<Setting> values)
    {
        foreach (var value in values.Where(v => !v.Missing))
        {
            yield return value;
            if (value.Area == AudioTask) yield return value with { Area = ProAudioTask };
        }
    }
}
