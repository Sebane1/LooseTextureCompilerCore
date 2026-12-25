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

        /// <summary>Adds a file path to the warm queue when the decode cache is enabled.</summary>
        public static void Enqueue(string path) {
            if (!DecodeCache.Enabled || string.IsNullOrEmpty(path)) return;
            if (path.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase)) return;
            if (_queue.Count >= MaxQueued) return;
            if (_inFlight.ContainsKey(path)) return;
            if (DecodeCache.IsCached(path)) return;
            // Sebby: the RAM pixel cache already serves this file, so prefetching would be redundant work.
            if (ComputeSharpLayering.HasCpuPixels(path)) return;
            _inFlight[path] = 0;
            _queue.Enqueue(path);
            EnsureWorker();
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
                            DecodeCache.GetOrDecode(path, () => ComputeSharpLayering.DecodeFileBytes(path));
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
