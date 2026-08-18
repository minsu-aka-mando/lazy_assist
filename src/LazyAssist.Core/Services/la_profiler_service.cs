using System;
using System.Diagnostics;
using System.Text;

namespace LazyAssist.Core.Services
{
    public class PerformanceMetrics
    {
        public int TotalIndexedFiles { get; set; }
        public int TotalIndexedSymbols { get; set; }
        public int TotalParseRequests { get; set; }
        public int CacheHits { get; set; }
        public int CacheMisses { get; set; }
        public double LastParseTimeMs { get; set; }
        public double TotalParseTimeMs { get; set; }
        public double AverageParseTimeMs => CacheMisses > 0 ? TotalParseTimeMs / CacheMisses : 0;
        public double LastQueryTimeMs { get; set; }
        public int TotalQueries { get; set; }

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== LazyAssist Profiling Metrics ===");
            sb.AppendLine($"Total Parse Requests : {TotalParseRequests}");
            sb.AppendLine($"Cache Hits (Skipped) : {CacheHits}");
            sb.AppendLine($"Cache Misses (Parsed): {CacheMisses}");
            sb.AppendLine($"Total Indexed Files  : {TotalIndexedFiles}");
            sb.AppendLine($"Total Indexed Symbols: {TotalIndexedSymbols}");
            sb.AppendLine($"Last Parse Duration  : {LastParseTimeMs:F2} ms");
            sb.AppendLine($"Avg Parse Duration   : {AverageParseTimeMs:F2} ms");
            sb.AppendLine($"Total Parse Duration : {TotalParseTimeMs:F2} ms");
            sb.AppendLine($"Total Search Queries : {TotalQueries}");
            sb.AppendLine($"Last Query Duration  : {LastQueryTimeMs:F2} ms");
            return sb.ToString();
        }
    }

    public class ProfilerService
    {
        private readonly object _lock = new object();
        private readonly PerformanceMetrics _metrics = new PerformanceMetrics();

        public PerformanceMetrics GetMetrics()
        {
            lock (_lock)
            {
                return new PerformanceMetrics
                {
                    TotalIndexedFiles = _metrics.TotalIndexedFiles,
                    TotalIndexedSymbols = _metrics.TotalIndexedSymbols,
                    TotalParseRequests = _metrics.TotalParseRequests,
                    CacheHits = _metrics.CacheHits,
                    CacheMisses = _metrics.CacheMisses,
                    LastParseTimeMs = _metrics.LastParseTimeMs,
                    TotalParseTimeMs = _metrics.TotalParseTimeMs,
                    LastQueryTimeMs = _metrics.LastQueryTimeMs,
                    TotalQueries = _metrics.TotalQueries
                };
            }
        }

        public void RecordParse(double elapsedMs, int symbolCount, bool skippedByCache)
        {
            lock (_lock)
            {
                _metrics.TotalParseRequests++;
                if (skippedByCache)
                {
                    _metrics.CacheHits++;
                }
                else
                {
                    _metrics.CacheMisses++;
                    _metrics.LastParseTimeMs = elapsedMs;
                    _metrics.TotalParseTimeMs += elapsedMs;
                    _metrics.TotalIndexedSymbols += symbolCount;
                }
            }
        }

        public void RecordQuery(double elapsedMs)
        {
            lock (_lock)
            {
                _metrics.TotalQueries++;
                _metrics.LastQueryTimeMs = elapsedMs;
            }
        }

        public void UpdateTotalIndexedFiles(int totalFiles)
        {
            lock (_lock)
            {
                _metrics.TotalIndexedFiles = totalFiles;
            }
        }

        public void Reset()
        {
            lock (_lock)
            {
                _metrics.TotalIndexedFiles = 0;
                _metrics.TotalIndexedSymbols = 0;
                _metrics.TotalParseRequests = 0;
                _metrics.CacheHits = 0;
                _metrics.CacheMisses = 0;
                _metrics.LastParseTimeMs = 0;
                _metrics.TotalParseTimeMs = 0;
                _metrics.LastQueryTimeMs = 0;
                _metrics.TotalQueries = 0;
            }
        }
    }
}
