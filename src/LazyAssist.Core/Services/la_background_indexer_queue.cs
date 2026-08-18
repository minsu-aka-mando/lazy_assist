using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace LazyAssist.Core.Services
{
    public class IndexWorkItem
    {
        public string FilePath { get; set; } = string.Empty;
        public string? Content { get; set; }
        public bool Force { get; set; }
        public bool IsHighPriority { get; set; }
        public bool ResolveIncludes { get; set; }
    }

    public class BackgroundIndexerQueue : IDisposable
    {
        private readonly SymbolIndexerService _indexerService;
        private readonly ProfilerService _profiler;
        private readonly BlockingCollection<IndexWorkItem> _highPriorityQueue;
        private readonly BlockingCollection<IndexWorkItem> _normalQueue;
        private readonly CancellationTokenSource _cts;
        private readonly Task[] _workerTasks;
        private readonly HashSet<string> _enqueuedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public event Action<string, bool, double, int>? OnFileProcessed;
        public event Action<int, int, string>? OnProgressChanged; // processed, total, currentFileName

        private int _totalEnqueued = 0;
        private int _processedCount = 0;

        public int WorkerCount { get; }
        public int TotalEnqueued => _totalEnqueued;
        public int ProcessedCount => _processedCount;
        public int QueueCount => _highPriorityQueue.Count + _normalQueue.Count;
        public bool IsIndexing => QueueCount > 0;

        public BackgroundIndexerQueue(SymbolIndexerService indexerService, ProfilerService profiler, int? workerCount = null)
        {
            _indexerService = indexerService ?? throw new ArgumentNullException(nameof(indexerService));
            _profiler = profiler ?? new ProfilerService();
            _highPriorityQueue = new BlockingCollection<IndexWorkItem>();
            _normalQueue = new BlockingCollection<IndexWorkItem>();
            _cts = new CancellationTokenSource();

            // CPU Core / 2 worker threads (minimum 1)
            WorkerCount = workerCount ?? Math.Max(1, Environment.ProcessorCount / 2);

            _workerTasks = new Task[WorkerCount];
            for (int i = 0; i < WorkerCount; i++)
            {
                _workerTasks[i] = Task.Factory.StartNew(
                    ProcessQueue,
                    _cts.Token,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default);
            }
        }

        public void EnqueueHighPriorityFile(string filePath, string? content = null, bool force = false, bool resolveIncludes = true)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return;

            Interlocked.Increment(ref _totalEnqueued);
            _highPriorityQueue.Add(new IndexWorkItem
            {
                FilePath = filePath,
                Content = content,
                Force = force,
                IsHighPriority = true,
                ResolveIncludes = resolveIncludes
            });
            OnProgressChanged?.Invoke(_processedCount, _totalEnqueued, Path.GetFileName(filePath));
        }

        public void EnqueueFile(string filePath, string? content = null, bool force = false, bool resolveIncludes = false)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return;

            Interlocked.Increment(ref _totalEnqueued);
            _normalQueue.Add(new IndexWorkItem
            {
                FilePath = filePath,
                Content = content,
                Force = force,
                IsHighPriority = false,
                ResolveIncludes = resolveIncludes
            });
            OnProgressChanged?.Invoke(_processedCount, _totalEnqueued, Path.GetFileName(filePath));
        }

        private static readonly HashSet<string> IgnoredDirectoryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".vs", ".git", ".svn", ".hg", "bin", "obj", "Debug", "Release", "x64", "x86", "arm64",
            "node_modules", "packages", "TestResults", "bld", "dist"
        };

        public void EnqueueFiles(IEnumerable<string> filePaths)
        {
            if (filePaths == null) return;
            foreach (var file in filePaths)
            {
                if (!string.IsNullOrWhiteSpace(file) && SymbolIndexerService.IsSupportedFile(file))
                {
                    EnqueueFile(file, force: false);
                }
            }
        }

        public void EnqueueDirectory(string directoryPath)
        {
            if (!Directory.Exists(directoryPath))
                return;

            Task.Run(() =>
            {
                EnumerateAndEnqueueFiles(directoryPath);
            });
        }

        private void EnumerateAndEnqueueFiles(string dirPath)
        {
            try
            {
                var dirInfo = new DirectoryInfo(dirPath);
                if (IgnoredDirectoryNames.Contains(dirInfo.Name))
                    return;

                foreach (var file in Directory.EnumerateFiles(dirPath))
                {
                    if (SymbolIndexerService.IsSupportedFile(file))
                    {
                        EnqueueFile(file, force: false);
                    }
                }

                foreach (var subDir in Directory.EnumerateDirectories(dirPath))
                {
                    string subDirName = Path.GetFileName(subDir);
                    if (!IgnoredDirectoryNames.Contains(subDirName) && !subDirName.StartsWith("."))
                    {
                        EnumerateAndEnqueueFiles(subDir);
                    }
                }
            }
            catch
            {
            }
        }

        private void ProcessQueue()
        {
            try
            {
                Thread.CurrentThread.Priority = ThreadPriority.BelowNormal;
            }
            catch
            {
                // Fallback if platform does not permit setting thread priority
            }

            var sw = new Stopwatch();

            try
            {
                while (!_cts.Token.IsCancellationRequested)
                {
                    IndexWorkItem? item = null;

                    // Consume high-priority items first
                    if (_highPriorityQueue.TryTake(out item))
                    {
                        // High priority item taken
                    }
                    else
                    {
                        // Block waiting on either queue
                        var handles = new[] { _highPriorityQueue, _normalQueue };
                        int index = BlockingCollection<IndexWorkItem>.TakeFromAny(handles, out item, _cts.Token);
                        if (index < 0 || item == null)
                            continue;
                    }

                    if (item != null)
                    {
                        try
                        {
                            string fileName = Path.GetFileName(item.FilePath);
                            OnProgressChanged?.Invoke(_processedCount, _totalEnqueued, fileName);

                            sw.Restart();
                            bool parsed = _indexerService.IndexFile(item.FilePath, item.Content, item.Force, out int symbolCount);
                            sw.Stop();

                            Interlocked.Increment(ref _processedCount);
                            double elapsedMs = sw.Elapsed.TotalMilliseconds;
                            _profiler.RecordParse(elapsedMs, symbolCount, skippedByCache: !parsed);

                            OnFileProcessed?.Invoke(item.FilePath, parsed, elapsedMs, symbolCount);
                            OnProgressChanged?.Invoke(_processedCount, _totalEnqueued, fileName);

                            // Cascading external include files indexing
                            if (item.ResolveIncludes)
                            {
                                var includes = _indexerService.ExtractIncludes(item.FilePath, item.Content);
                                foreach (var inc in includes)
                                {
                                    string? resolved = _indexerService.ResolveIncludeFilePath(item.FilePath, inc);
                                    if (!string.IsNullOrEmpty(resolved) && File.Exists(resolved))
                                    {
                                        bool shouldAdd = false;
                                        lock (_enqueuedPaths)
                                        {
                                            if (_enqueuedPaths.Add(resolved))
                                            {
                                                shouldAdd = true;
                                            }
                                        }

                                        if (shouldAdd)
                                        {
                                            EnqueueHighPriorityFile(resolved, force: false, resolveIncludes: true);
                                        }
                                    }
                                }
                            }
                        }
                        catch (OperationCanceledException)
                        {
                            break;
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine($"[LazyAssist Error] Indexing failed for {item.FilePath}: {ex.Message}");
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Normal exit when queue cancellation token fires on Dispose/Close
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[LazyAssist Error] Queue processing terminated: {ex.Message}");
            }
        }

        public void Dispose()
        {
            _cts.Cancel();
            _highPriorityQueue.CompleteAdding();
            _normalQueue.CompleteAdding();
            try
            {
                Task.WaitAll(_workerTasks, 1500);
            }
            catch { }
            _highPriorityQueue.Dispose();
            _normalQueue.Dispose();
            _cts.Dispose();
        }
    }
}
