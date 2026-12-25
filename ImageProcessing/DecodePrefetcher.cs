using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;

namespace FFXIVLooseTextureCompiler.ImageProcessing {
    /// <summary>Background queue that warms DecodeCache entries while the pipeline keeps working.</summary>
    public static class DecodePrefetcher {
        private const int MaxQueued = 1024;
        private static readonly ConcurrentQueue<string> _queue = new ConcurrentQueue<string>();
        private static readonly ConcurrentDictionary<string, byte> _inFlight = new ConcurrentDictionary<string, byte>();
        private static Thread _worker;
        private static readonly object _startLock = new object();

        private static long _enqueued;
        private static long _skippedCached;
        private static long _skippedCpuCache;
        private static long _skippedFull;
        private static long _decoded;
        private static long _decodeMs;

        /// <summary>Adds a file path to the warm queue when the decode cache is enabled.</summary>
        public static void Enqueue(string path) {
            if (!DecodeCache.Enabled || string.IsNullOrEmpty(path)) return;
            if (path.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase)) return;
            if (_queue.Count >= MaxQueued) {
                Interlocked.Increment(ref _skippedFull);
                return;
            }
            if (_inFlight.ContainsKey(path)) return;
            if (DecodeCache.IsCached(path)) {
                Interlocked.Increment(ref _skippedCached);
                return;
            }
            // Sebby: the RAM pixel cache already serves this file, so prefetching would be redundant work.
            if (ComputeSharpLayering.HasCpuPixels(path)) {
                Interlocked.Increment(ref _skippedCpuCache);
                return;
            }
            _inFlight[path] = 0;
            _queue.Enqueue(path);
            Interlocked.Increment(ref _enqueued);
            EnsureWorker();
        }

        /// <summary>Logs prefetch counters to the audit trail.</summary>
        public static void DumpStats() {
            PerfLog.Line($"prefetcher enqueued={Interlocked.Read(ref _enqueued)} decoded={Interlocked.Read(ref _decoded)} decodeMs={Interlocked.Read(ref _decodeMs)} skippedCached={Interlocked.Read(ref _skippedCached)} skippedCpuCache={Interlocked.Read(ref _skippedCpuCache)} skippedFull={Interlocked.Read(ref _skippedFull)} queueDepth={_queue.Count}");
        }

        private static void EnsureWorker() {
            lock (_startLock) {
                if (_worker != null && _worker.IsAlive) return;
                _worker = new Thread(ProcessLoop) { IsBackground = true, Name = "DecodePrefetcher" };
                _worker.Start();
            }
        }

        private static void ProcessLoop() {
            while (true) {
                if (_queue.TryDequeue(out string path)) {
                    _inFlight.TryRemove(path, out _);
                    try {
                        if (File.Exists(path) && !DecodeCache.IsCached(path) && !ComputeSharpLayering.HasCpuPixels(path)) {
                            var sw = System.Diagnostics.Stopwatch.StartNew();
                            DecodeCache.GetOrDecode(path, () => ComputeSharpLayering.DecodeFileBytes(path));
                            sw.Stop();
                            Interlocked.Increment(ref _decoded);
                            Interlocked.Add(ref _decodeMs, sw.ElapsedMilliseconds);
                        }
                    } catch {
                        // A failed prefetch just means the pipeline decodes the file later.
                    }
                } else {
                    Thread.Sleep(50);
                }
            }
        }
    }
}
