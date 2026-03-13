using System;
using System.Collections.Concurrent;
using System.Diagnostics;

namespace SIGO.UI.Services
{
    public static class NavigationPerformanceProfiler
    {
        private sealed class NavigationMetric
        {
            public string Route { get; init; } = string.Empty;
            public DateTime StartedAtUtc { get; init; }
            public long CreatePageMs { get; set; }
            public long? NavigatedMs { get; set; }
            public long? LoadedMs { get; set; }
            public string PageType { get; set; } = string.Empty;
            public string? Error { get; set; }
        }

        private static readonly ConcurrentDictionary<Guid, NavigationMetric> _metrics = new();

        public static Guid Start(string route)
        {
            var id = Guid.NewGuid();
            _metrics[id] = new NavigationMetric
            {
                Route = route,
                StartedAtUtc = DateTime.UtcNow
            };
            Debug.WriteLine($"[NavPerf] ▶ START route={route} id={id}");
            return id;
        }

        public static void MarkPageCreated(Guid id, long elapsedMs, string pageType)
        {
            if (_metrics.TryGetValue(id, out var metric))
            {
                metric.CreatePageMs = elapsedMs;
                metric.PageType = pageType;
                Debug.WriteLine($"[NavPerf] 🧩 CREATE route={metric.Route} page={pageType} ms={elapsedMs}");
            }
        }

        public static void MarkNavigated(Guid id)
        {
            if (_metrics.TryGetValue(id, out var metric))
            {
                metric.NavigatedMs = ElapsedMs(metric.StartedAtUtc);
                Debug.WriteLine($"[NavPerf] ➡ NAVIGATED route={metric.Route} page={metric.PageType} ms={metric.NavigatedMs}");
            }
        }

        public static void MarkLoaded(Guid id)
        {
            if (_metrics.TryGetValue(id, out var metric))
            {
                metric.LoadedMs = ElapsedMs(metric.StartedAtUtc);
                var label = metric.LoadedMs > 1200 ? "⚠ SLOW" : "✓";
                Debug.WriteLine($"[NavPerf] {label} LOADED route={metric.Route} page={metric.PageType} createMs={metric.CreatePageMs} navigatedMs={metric.NavigatedMs} loadedMs={metric.LoadedMs}");
            }
        }

        public static void MarkFailed(Guid id, string error)
        {
            if (_metrics.TryGetValue(id, out var metric))
            {
                metric.Error = error;
                Debug.WriteLine($"[NavPerf] ✗ FAIL route={metric.Route} page={metric.PageType} error={error}");
            }
        }

        private static long ElapsedMs(DateTime startedAtUtc)
        {
            return (long)(DateTime.UtcNow - startedAtUtc).TotalMilliseconds;
        }
    }
}
