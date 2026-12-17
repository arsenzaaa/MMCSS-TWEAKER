# MMCSS Tweaker user guide

[Home](../README.en.md) · [Русский](guide.md)

[Settings](#editor) · [Networking](#network) · [Recovery](#restore) · [Command line](#cli)

[MMCSS](https://learn.microsoft.com/en-us/windows/win32/procthread/multimedia-class-scheduler-service) is a Windows service that manages thread priorities for multimedia applications. Audio settings apply to threads that an application registers for the Audio task.

**Before your first change**, create a backup on the Backups page.

<a id="editor"></a>
## Editor settings

<a id="profiles"></a>
**Auto-optimize** offers two profiles for the detected driver. Both profiles update Audio and Pro Audio.

| Driver | Performance | Internet |
|---|---|---|
| NDIS | Medium, `Priority = 1`, `Priority When Yielded = 16`. NDIS priority is 8 | Low, `BackgroundPriority = 3`. Writes 16 to `ReceiveWorkerThreadPriority` |
| NetAdapterCx | Low, `BackgroundPriority = 3`. Network settings stay unchanged | Same audio settings. Enables [RSS with one queue](#network) and sets RX priority to 15 |

Both profiles set `Affinity = 0`, `Clock Rate = 10000` and `Latency Sensitive = False` for both audio tasks. The table below lists the shared system settings. Registry examples use hexadecimal DWORD values.

```reg
[HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile]
"SystemResponsiveness"=dword:00000014
"NetworkThrottlingIndex"=dword:0000000a
```

| Setting | Purpose | Input | Profile |
|---|---|---|---|
| `MaxThreadsPerProcess` | MMCSS thread limit per process | 8–128 | 8 |
| `MaxThreadsTotal` | Total MMCSS thread limit | 64–65535 | 64 |
| `NetworkThrottlingIndex` | Network packet throttling | 1–70 or Unlimited | 10 |
| `SchedulerTimerResolution` | Timer resolution in 100 ns units | 1–10000 | 10000 |
| `SystemResponsiveness` | Percentage of the period during which MMCSS lowers thread priorities | 10–100 | 20 |
| `NoLazyMode` | Lazy mode | 0 on, 1 off | 0 |
| `SchedulerPeriod` | Scheduler period | 50000–1000000 | 1000000 |
| `IdleDetectionCycles` | Idle detection cycles | 1–31 | 31 |
| `LazyModeTimeout` | Lazy mode timeout | Hex without `0x` | `FFFFFFFF` |

The last three fields are available when `NoLazyMode = 0`. Unlimited writes `FFFFFFFF` to `NetworkThrottlingIndex`.

### How the scheduler divides a period

`SchedulerPeriod` sets the cycle length in 100 ns units. `SystemResponsiveness` sets the percentage of that cycle during which the scheduler lowers the priority of registered threads. **Boosted** raises their priority. **Exhausted** lowers it to 1–7. These threads can still run when the processor is available.

| SchedulerPeriod | SystemResponsiveness | Boosted | Exhausted |
|---|---|---|---|
| 100,000 (10 ms) | 20 | 8 ms | 2 ms |
| 100,000 (10 ms) | 10 | 9 ms | 1 ms |
| 1,000,000 (100 ms) | 20 | 80 ms | 20 ms |

These are phase lengths. An 80 ms Boosted phase does not guarantee any one thread 80 ms of CPU time. A missing or out-of-range `SchedulerPeriod` falls back to 10 ms.

**Setting `SystemResponsiveness` to 100 prevents MMCSS from starting.** In this case, the editor estimates the audio thread priority at 15 without MMCSS. The driver returns `STATUS_SERVER_DISABLED` before reading `NetworkThrottlingIndex`. If the driver opens `SystemProfile` but the value is missing or unreadable, it also uses 100.

Values from 10 through 99 round down to a multiple of ten (`19 → 10`, `99 → 90`). Values below 10 or above 100 default to 20.

### Scheduler waits and thread limits

- With `NoLazyMode = 0`, the scheduler can enter Lazy Mode after several consecutive checks show that other threads have enough CPU time. `NoLazyMode = 1` skips this check. The scheduler can still wait when no threads are active.
- `IdleDetectionCycles` sets the number of consecutive checks and defaults to 2. `LazyModeTimeout` sets the wait time in 100 ns units. A missing value or zero gives 100 ms. `FFFFFFFF` corresponds to about 429.5 seconds. An event or task deadline can end the wait sooner.
- `SchedulerTimerResolution` sets a lower bound on the delay requested for a yield deadline. `10000` corresponds to 1 ms. This field does not tell you the resolution of every Windows timer.
- `MaxThreadsTotal` limits MMCSS registrations across the system. `MaxThreadsPerProcess` limits them within one process. Missing or out-of-range values default to 256 and 32 respectively. Once either limit is reached, the next registration returns `STATUS_TOO_MANY_THREADS`.

### Audio

The editor reads `Tasks\Audio`. It also writes each manual change to `Tasks\Pro Audio`. The `Affinity` field accepts a hexadecimal mask for the audio task. Network interrupt affinity is configured separately. `Latency Sensitive` accepts `True` or `False`.

```reg
[HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Audio]
"Scheduling Category"="Medium"
"Priority"=dword:00000001
"Priority When Yielded"=dword:00000010

[HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Pro Audio]
"Scheduling Category"="Medium"
"Priority"=dword:00000001
"Priority When Yielded"=dword:00000010
```

| Scheduling Category | Editable priority fields |
|---|---|
| Low | `BackgroundPriority` 1–8 |
| Medium | `Priority` 1–8, `Priority When Yielded` 1–19 |
| High | `Priority When Yielded` 1–19 |

### Reading the audio thread priority

An application selects a task such as `Audio` when it registers a thread with `AvSetMmThreadCharacteristics`. It can then adjust that thread’s relative priority using `AvSetMmThreadPriority`. The editor knows the profile values but cannot see this adjustment or the current scheduler phase. The estimate assumes normal AVRT priority (adjustment 0).

| Category | Priority before the yield cap | Example |
|---|---|---|
| Low | Add 7 to an explicit `BackgroundPriority` | `4 → 11` |
| Medium | `16 + (Priority − 1) + adjustment`, limited to 16–23 | With `Priority = 6`, 0 gives 21 and +1 gives 22 |
| High | `24 + adjustment`, limited to 23–26 | +1 gives 25 |

For Medium, [Microsoft documents a range of 16–22](https://learn.microsoft.com/en-us/windows/win32/procthread/multimedia-class-scheduler-service#thread-priorities). On some Windows versions, the priority can reach 23.

**`Priority When Yielded`** caps priority during a timed yield. For example, a cap of 16 lowers a boosted priority of 22 to 16. A priority already below the cap stays unchanged. The audio row shows the capped priority under Yield. The scheduler calculates Exhausted priority separately.

`Affinity` specifies which logical processors can run the thread. If the mask is `0` or contains no available processors, Windows uses the system mask.

`Clock Rate` is a scheduling hint and does not guarantee a fixed interval between audio thread runs.

<a id="network"></a>
## Networking

### What NetworkThrottlingIndex limits

MMCSS tracks threads across all Medium and High tasks. When the first such thread becomes active, MMCSS can enable receive throttling in NDIS. When the last one becomes inactive, MMCSS can lift the limit. Switching between Boosted and Exhausted does not affect the count.

Even when Audio is set to Low, another Medium or High task can keep throttling active.

For receive paths using `ndisPeriodicReceives`, the index bounds the batch size in `NET_BUFFER_LIST` (NBL) units. A single NBL may describe several buffers. A value of `10` cannot be translated directly into ten wire frames per millisecond. NetAdapterCx also passes data to NDIS. Whether the limit applies depends on the adapter’s receive handler.

| Registry value | Effective limit |
|---|---|
| `0` | Uses 1 |
| `1–70` | Uses the supplied value |
| `71–4294967294` | Uses 70 |
| `FFFFFFFF` (hex) | Disables the limit and its associated NDIS worker thread. MMCSS can still run |
| Missing or unreadable | Uses 10 |

### Receive priorities

A DPC running at `DISPATCH_LEVEL` delays ordinary threads on the same logical CPU. Raising a thread’s priority does not let it preempt that DPC.

**NDIS.** The editor accepts 8 or 16–31 for `ReceiveWorkerThreadPriority`. To edit it, select Medium or High for audio and clear Unlimited. A blank field yields an estimate of 8 for an active worker. Low or Unlimited makes the estimate read Inactive. This is why the Internet profile can show Inactive even though it writes 16.

```reg
[HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\NDIS\Parameters]
"ReceiveWorkerThreadPriority"=dword:00000008
```

**NetAdapterCx.** `WorkerThreadPriority` (`REG_DWORD`, 1–15) sets the priority of the worker thread that handles incoming packets (RX). All queues on this dispatcher share the setting. It does not change transmit (TX) priority.

The `cpu_N` string value (`REG_SZ`) in `ExecutionContextProfiles` names the profile subkey that contains `WorkerThreadPriority`. This example sets priority 15 for CPU 10. The CPU number must match the RSS configuration.

```reg
[HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\ExecutionContext\Parameters\Reserved\ExecutionContextProfiles]
"cpu_10"="RxProfile"

[HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\ExecutionContext\Parameters\Reserved\ExecutionContextProfiles\RxProfile]
"WorkerThreadPriority"=dword:0000000f
```

[RSS](https://learn.microsoft.com/en-us/windows-hardware/drivers/network/standardized-inf-keywords-for-rss) must be enabled, and the RX queue must use the dispatcher for the logical processor specified by `cpu_N`. Applying `WorkerThreadPriority` manually or through the Internet profile assigns a single RSS queue to the first logical processor in the adapter’s interrupt affinity mask. If no mask is set, the app configures affinity automatically. CPU 10 is only an example. Restart Windows after changing these settings.

<a id="restore"></a>
## How to undo changes

1. Open **Backups**. Select the file saved before the change. Filenames use UTC.
2. Select **Restore**, confirm and restart Windows. Unsaved edits are discarded.

Backups are stored under `%LOCALAPPDATA%\MmcssTweaker\Backups` for the account running the app. A snapshot is saved before changes and restores. RSS backups are tied to the adapter GUID. A manual IRQ mask change after automatic assignment blocks restoration of the previous affinity.

**Reset to defaults** applies [the app’s defaults](../src/MmcssTweaker.Core/Services/Defaults.cs). Reset leaves RSS, IRQ and the ExecutionContext profile in place. Recover their previous values from a backup taken before the network changes.

<a id="cli"></a>
## Command line

| Arguments | Action |
|---|---|
| `--gui` | Open the editor. Also the default with no arguments |
| `--help`, `-h`, `/?` | Show help |
| `--auto-optimize` | Open the profile chooser |
| `--auto-optimize performance` | Apply Performance immediately |
| `--auto-optimize internet` | Apply Internet immediately |

**The last two commands write settings without showing the chooser.** Windows may prompt for elevation. Exit codes are `0` success, `1` operation failed, `2` invalid arguments and `3` selection cancelled.

---

Some settings behave differently across Windows and driver versions. [How MMCSS works (in Russian)](https://github.com/Seniroad/Computer-RU-Setup-guide/blob/2f2c98903592a4b7a64e6d0f3550a9af0eb9b50e/guide/Explorations.md#mmcss)
