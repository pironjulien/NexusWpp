using System;
using System.Collections.Generic;
using System.Linq;

namespace DesktopHtmlHost
{
    internal sealed record ProcessUsage(string Name, int CpuPercent, long RamMb);

    // Busiest processes from the per-process PDH counters. "Process V2" (Windows 11) names every
    // instance "name:pid"; the legacy "Process" object (Windows 10) repeats the executable name for
    // each instance ("svchost" x80) without any suffix in PdhGetFormattedCounterArray, so its rows
    // are paired by occurrence: every counter of one object is formatted from the same instance list.
    internal static class ProcessRanking
    {
        internal const string CpuV2 = @"\Process V2(*)\% Processor Time";
        internal const string RamV2 = @"\Process V2(*)\Working Set - Private";
        internal const string CpuV1 = @"\Process(*)\% Processor Time";
        internal const string RamV1 = @"\Process(*)\Working Set - Private";

        // "chrome:1234" -> ("chrome", 1234); "chrome" -> ("chrome", -1).
        internal static void ParseInstance(string instance, out string name, out int pid)
        {
            name = instance ?? ""; pid = -1;
            int colon = name.LastIndexOf(':');
            if (colon > 0 && int.TryParse(name.AsSpan(colon + 1), out int value)) { pid = value; name = name.Substring(0, colon); }
        }

        internal static bool IsAggregate(string name, int pid)
        {
            return name == "_Total" || name == "Idle" || pid == 0;
        }

        // Ranks every process: the four busiest by CPU (share of all logical processors) and the
        // largest private working set. pidNames receives pid -> name when the instances carry a pid.
        // Exponential average of each application's memory (all its processes by name) over about
        // 10 minutes, one update per ranking, `seconds` after the previous one (a pause ages the entries); the
        // largest one, or null. Names gone fade out and are dropped under 1 MB. The compressed memory store is left out.
        // `observed` is the time the averages stand for, 10 minutes at most: every sample weighs its share of it, so an
        // application seen for a few seconds never counts as ten minutes of memory. A pause wears that time out, and the
        // average starts again from the samples that follow it.
        internal static ProcessUsage? UpdateAverages(Dictionary<string, double> averages, List<KeyValuePair<string, double>> ramRows, double seconds, ref double observed)
        {
            double sample = Math.Clamp(seconds, 0.1, 10);
            observed = Math.Min(observed, 600) * Math.Exp(-Math.Max(0, seconds - sample) / 600.0) + sample;
            double weight = sample / observed;
            var current = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in ramRows)
            {
                ParseInstance(row.Key, out string name, out int pid);
                if (IsAggregate(name, pid) || name == MemoryCompression) continue;
                current[name] = current.GetValueOrDefault(name) + Math.Max(0, row.Value) / (1024 * 1024);
            }
            foreach (var name in averages.Keys.ToList())
            {
                double next = averages[name] * (1 - weight) + current.GetValueOrDefault(name) * weight;
                if (next < 1 && !current.ContainsKey(name)) averages.Remove(name); else averages[name] = next;
                current.Remove(name);
            }
            foreach (var entry in current) averages[entry.Key] = entry.Value * weight;
            if (averages.Count == 0) return null;
            var best = averages.OrderByDescending(entry => entry.Value).First();
            return new ProcessUsage(best.Key, 0, (long)Math.Round(best.Value));
        }

        internal static void Rank(List<KeyValuePair<string, double>> cpuRows, List<KeyValuePair<string, double>> ramRows, int cpuCount,
            out ProcessUsage[] top, out ProcessUsage? topRam, Dictionary<int, string>? pidNames)
        {
            Rank(cpuRows, ramRows, cpuCount, out top, out topRam, pidNames, out _);
        }

        // Windows' compressed memory store, always the largest "process" and not an application:
        // left out of the busiest RAM process, its size is reported apart (-1 when not running).
        internal const string MemoryCompression = "Memory Compression";

        internal static void Rank(List<KeyValuePair<string, double>> cpuRows, List<KeyValuePair<string, double>> ramRows, int cpuCount,
            out ProcessUsage[] top, out ProcessUsage? topRam, Dictionary<int, string>? pidNames, out long compressedMb)
        {
            cpuCount = Math.Max(1, cpuCount);
            // Same instance key and the same occurrence of that key in both arrays.
            var ram = new Dictionary<string, Queue<double>>(StringComparer.Ordinal);
            foreach (var row in ramRows)
            {
                if (!ram.TryGetValue(row.Key, out var values)) ram[row.Key] = values = new Queue<double>();
                values.Enqueue(row.Value);
            }
            var processes = new List<ProcessUsage>(cpuRows.Count);
            var load = new List<(double Cpu, ProcessUsage Process)>(cpuRows.Count);
            foreach (var row in cpuRows)
            {
                double ramBytes = ram.TryGetValue(row.Key, out var values) && values.Count > 0 ? values.Dequeue() : 0;
                ParseInstance(row.Key, out string name, out int pid);
                if (IsAggregate(name, pid)) continue;
                if (pid > 0 && pidNames != null) pidNames[pid] = name;
                int cpuPercent = (int)Math.Min(99, Math.Round(Math.Max(0, row.Value) / cpuCount));
                var usage = new ProcessUsage(name, cpuPercent, (long)(Math.Max(0, ramBytes) / (1024 * 1024)));
                processes.Add(usage);
                load.Add((row.Value, usage));
            }
            // Ranked before rounding: on a quiet PC every process rounds to 0 %, and the first one listed won.
            top = load.OrderByDescending(p => p.Cpu).Take(4).Select(p => p.Process).ToArray();
            var store = processes.FirstOrDefault(p => p.Name == MemoryCompression);
            compressedMb = store != null ? store.RamMb : -1;
            topRam = processes.Where(p => p.Name != MemoryCompression).OrderByDescending(p => p.RamMb).FirstOrDefault();
        }
    }
}
