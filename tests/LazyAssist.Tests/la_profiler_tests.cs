using System;
using System.IO;
using System.Threading;
using Xunit;
using LazyAssist.Core.Database;
using LazyAssist.Core.Services;

namespace LazyAssist.Tests
{
    public class ProfilerTests
    {
        [Fact]
        public void ProfilerService_TracksParseAndQueryMetricsCorrectly()
        {
            var profiler = new ProfilerService();

            profiler.RecordParse(15.5, 10, skippedByCache: false);
            profiler.RecordParse(0.0, 0, skippedByCache: true);
            profiler.RecordQuery(2.3);

            var metrics = profiler.GetMetrics();

            Assert.Equal(2, metrics.TotalParseRequests);
            Assert.Equal(1, metrics.CacheHits);
            Assert.Equal(1, metrics.CacheMisses);
            Assert.Equal(10, metrics.TotalIndexedSymbols);
            Assert.Equal(15.5, metrics.LastParseTimeMs);
            Assert.Equal(15.5, metrics.AverageParseTimeMs);
            Assert.Equal(1, metrics.TotalQueries);
            Assert.Equal(2.3, metrics.LastQueryTimeMs);

            string summary = metrics.ToString();
            Assert.Contains("LazyAssist Profiling Metrics", summary);
            Assert.Contains("Cache Hits", summary);
        }
    }

    public class BackgroundIndexerQueueTests : IDisposable
    {
        private readonly string _tempDbFile;
        private readonly SymbolDatabase _db;
        private readonly SymbolIndexerService _service;
        private readonly ProfilerService _profiler;
        private readonly BackgroundIndexerQueue _queue;

        public BackgroundIndexerQueueTests()
        {
            _tempDbFile = Path.Combine(Path.GetTempPath(), $"lazyassist_queue_test_{Guid.NewGuid():N}.db");
            _db = new SymbolDatabase(_tempDbFile);
            _profiler = new ProfilerService();
            _service = new SymbolIndexerService(_db, _profiler);
            _queue = new BackgroundIndexerQueue(_service, _profiler);
        }

        public void Dispose()
        {
            _queue.Dispose();
            _db.Dispose();
            if (File.Exists(_tempDbFile))
            {
                try { File.Delete(_tempDbFile); } catch { }
            }
        }

        [Fact]
        public void BackgroundIndexerQueue_ProcessesWorkOnBackgroundThread()
        {
            string file = @"C:\src\AsyncTest.cs";
            string code = "public class AsyncService { public void DoWork() {} }";

            var resetEvent = new ManualResetEvent(false);
            string processedFile = string.Empty;

            _queue.OnFileProcessed += (f, parsed, elapsed, count) =>
            {
                processedFile = f;
                resetEvent.Set();
            };

            _queue.EnqueueFile(file, code, force: true);

            bool signaled = resetEvent.WaitOne(3000);
            Assert.True(signaled, "Background indexer queue should process enqueued file within 3s.");
            Assert.Equal(file, processedFile);

            var metrics = _profiler.GetMetrics();
            Assert.True(metrics.TotalParseRequests > 0);
        }

        [Fact]
        public void BackgroundIndexerQueue_ProcessesMultipleFilesWithMultiThreading()
        {
            const int fileCount = 20;
            var countdown = new CountdownEvent(fileCount);

            _queue.OnFileProcessed += (f, parsed, elapsed, count) =>
            {
                if (!countdown.IsSet)
                {
                    countdown.Signal();
                }
            };

            for (int i = 0; i < fileCount; i++)
            {
                string file = $@"C:\src\WorkerTest_{i}.cs";
                string code = $"public class WorkerClass{i} {{ public void Run{i}() {{}} }}";
                _queue.EnqueueFile(file, code, force: true);
            }

            bool completed = countdown.Wait(5000);
            Assert.True(completed, "Multi-threaded background queue should process all 20 files within 5s.");
            Assert.True(_queue.WorkerCount >= 1);
            Assert.Equal(fileCount, _queue.ProcessedCount);
        }
    }
}
