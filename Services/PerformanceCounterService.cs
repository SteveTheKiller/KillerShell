using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace KillerShell.Services
{
    internal static class PerformanceCounterService
    {
        internal static double ClampPercent(double value)
            => Math.Min(100, Math.Max(0, value));

        internal static Dictionary<string, double> AggregateGpuUtilization(IEnumerable<KeyValuePair<string, double>> samples)
        {
            var engines = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var sample in samples)
            {
                int start = sample.Key.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
                int end = sample.Key.IndexOf("_engtype_", StringComparison.OrdinalIgnoreCase);
                if (start < 0 || end <= start || double.IsNaN(sample.Value) || double.IsInfinity(sample.Value)) continue;
                string engine = sample.Key[start..end];
                engines.TryGetValue(engine, out double current);
                engines[engine] = current + Math.Max(0, sample.Value);
            }
            var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var engine in engines)
            {
                string luid = PerformanceMetricFormatter.GpuLuid(engine.Key);
                result.TryGetValue(luid, out double current);
                result[luid] = Math.Max(current, ClampPercent(engine.Value));
            }
            return result;
        }

        internal static bool CategoryExists(string category)
        {
            try { return PerformanceCounterCategory.Exists(category); }
            catch { return false; }
        }
    }
}
