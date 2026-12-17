using System.Diagnostics.Eventing.Reader;
using System.Runtime.InteropServices;
using System.Xml.Linq;
using Microsoft.Win32;

namespace MmcssTweaker.Windows;

// NIC-only adaptation of DEVICE-TWEAKER's AutoAffinityPlanner. No other devices are reassigned.
internal static class NicAffinity
{
    internal readonly record struct Logical(int Cpu, int Core, int Cache, int Efficiency);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemCpuSetInformation([Out] byte[]? data, uint length,
        out uint required, nint process, uint flags);

    internal static int? Select()
    {
        GetSystemCpuSetInformation(null, 0, out uint size, 0, 0);
        if (size == 0) return null;
        var data = new byte[size];
        if (!GetSystemCpuSetInformation(data, size, out size, 0, 0)) return null;
        List<Logical> processors = [];
        for (int p = 0; p < size;)
        {
            // SYSTEM_CPU_SET_INFORMATION has a variable stride and a union at offset 8.
            if (size - p < 20) return null;
            int stride = BitConverter.ToInt32(data, p);
            if (stride < 20 || stride > size - p) return null;
            if (BitConverter.ToInt32(data, p + 4) == 0 && BitConverter.ToUInt16(data, p + 12) == 0)
                processors.Add(new(data[p + 14], data[p + 15], data[p + 16], data[p + 18]));
            p += stride;
        }
        return Choose(processors, Ratings(processors.Count), BusyMask());
    }

    private static ulong BusyMask()
    {
        ulong mask = 0;
        using var pci = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\PCI");
        if (pci == null) return 0;
        foreach (var device in pci.GetSubKeyNames())
        {
            using var model = pci.OpenSubKey(device);
            if (model == null) continue;
            foreach (var instance in model.GetSubKeyNames())
            {
                try
                {
                    using var key = model.OpenSubKey(instance);
                    string? type = (key?.GetValue("ClassGUID") as string)?.ToUpperInvariant();
                    // Respect explicit display and USB interrupt reservations, including SMT siblings.
                    if (type is not ("{4D36E968-E325-11CE-BFC1-08002BE10318}" or
                        "{36FC9E60-C465-11CF-8056-444553540000}")) continue;
                    using var policy = key!.OpenSubKey(@"Device Parameters\Interrupt Management\Affinity Policy");
                    if (policy?.GetValue("DevicePolicy") is 4)
                        mask |= RssAdapter.ToMask(policy.GetValue("AssignmentSetOverride"));
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
                {
                    continue;
                }
            }
        }
        return mask;
    }

    internal static int? Choose(IReadOnlyList<Logical> processors, Dictionary<int, int> ratings, ulong reserved = 0)
    {
        if (processors.Count == 0) return null;
        bool ranked = processors.All(lp => ratings.ContainsKey(lp.Cpu)) && ratings.Values.Distinct().Count() > 1;
        var cores = processors.GroupBy(lp => lp.Core).Select(group => new
        {
            Primary = group.MinBy(lp => lp.Cpu),
            Reserved = group.Any(lp => (reserved & (1UL << lp.Cpu)) != 0),
            Rating = ranked ? group.Max(lp => ratings[lp.Cpu]) : 0
        }).ToArray();
        int fastest = cores.Max(c => c.Primary.Efficiency);
        var preferred = cores.Where(c => c.Primary.Efficiency == fastest).ToArray();
        // Keep the NIC on a performance core, outside the boot core when possible.
        return preferred.OrderBy(c => c.Reserved)
            .ThenBy(c => c.Primary.Cpu == 0)
            .ThenByDescending(c => c.Rating)
            .ThenBy(c => c.Primary.Cache)
            .ThenBy(c => c.Primary.Cpu).First().Primary.Cpu;
    }

    private static Dictionary<int, int> Ratings(int count)
    {
        Dictionary<int, int> result = [];
        try
        {
            const string filter = "*[System[Provider[@Name='Microsoft-Windows-Kernel-Processor-Power'] and EventID=55]]";
            using var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, filter)
                { ReverseDirection = true });
            for (int i = 0; i < count * 4 && result.Count < count; i++)
            {
                using var record = reader.ReadEvent();
                if (record == null) break;
                var xml = XElement.Parse(record.ToXml());
                var data = xml.Descendants(xml.Name.Namespace + "Data").ToArray();
                string? Get(string name) => data.FirstOrDefault(e => (string?)e.Attribute("Name") == name)?.Value;
                if (Get("Group") == "0" && int.TryParse(Get("Number"), out int cpu) &&
                    int.TryParse(Get("MaximumPerformancePercent"), out int rating) && rating > 0)
                    result.TryAdd(cpu, rating);
            }
        }
        catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException or
            System.Security.SecurityException or System.Xml.XmlException)
        {
            return [];
        }
        return result;
    }
}
