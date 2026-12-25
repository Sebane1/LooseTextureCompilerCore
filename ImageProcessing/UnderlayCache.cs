using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;

namespace FFXIVLooseTextureCompiler.ImageProcessing {
    /// <summary>RAM-first cache of decoded underlay pixels for the export phase, budgeted by available system memory.</summary>
    public static class UnderlayCache {
        private sealed class Entry {
            public byte[] Pixels;
            public int Width;
            public int Height;
            public long LastAccessTicks;
        }

        private static readonly ConcurrentDictionary<string, Entry> _entries = new ConcurrentDictionary<string, Entry>();
        private static readonly object _evictLock = new object();
        private static long _residentBytes;

        private static long _hits;
        private static long _misses;
        public static long HitCount => Interlocked.Read(ref _hits);
        public static long MissCount => Interlocked.Read(ref _misses);

        /// <summary>Current tier footprint for audit logging.</summary>
        public static (int Count, long Bytes) ResidentStats() {
            lock (_evictLock) {
                return (_entries.Count, _residentBytes);
            }
        }

        private static long _budgetBytes;

        private static long ComputeBudget() {
            // Sampled once per session from free RAM so a growing export heap cannot evict pinned underlays mid-run.
            if (_budgetBytes == 0) {
                lock (_evictLock) {
                    if (_budgetBytes == 0) {
                        ulong available = FFXIVLooseTextureCompiler.Export.MemoryHelper.GetAvailablePhysicalMemoryBytes();
                        if (available == 0) available = FFXIVLooseTextureCompiler.Export.MemoryHelper.GetTotalPhysicalMemoryBytes();
                        long budget = (long)(available / 8);
                        if (budget < 256L * 1024 * 1024) budget = 256L * 1024 * 1024;
                        if (budget > 2L * 1024 * 1024 * 1024) budget = 2L * 1024 * 1024 * 1024;
                        _budgetBytes = budget;
                    }
                }
            }
            return _budgetBytes;
        }

        private static string EntryKey(string path) {
            if (string.IsNullOrEmpty(path) || path.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase)) return null;
            try {
                FileInfo info = new FileInfo(path);
                if (!info.Exists) return null;
                return path + "|" + info.LastWriteTimeUtc.Ticks + "|" + info.Length;
            } catch {
                return null;
            }
        }

        /// <summary>Returns decoded underlay pixels from RAM when the file identity is unchanged.</summary>
        public static bool TryGet(string path, out byte[] pixels, out int width, out int height) {
            pixels = null;
            width = 0;
            height = 0;
            string key = EntryKey(path);
            if (key == null) return false;
            if (_entries.TryGetValue(key, out Entry entry) && entry.Pixels != null) {
                entry.LastAccessTicks = DateTime.UtcNow.Ticks;
                Interlocked.Increment(ref _hits);
                pixels = entry.Pixels;
                width = entry.Width;
                height = entry.Height;
                return true;
            }
            Interlocked.Increment(ref _misses);
            return false;
        }

        /// <summary>Loads underlay pixels through the decode cache and pins them in RAM within budget.</summary>
        public static void Warm(string path) {
            string key = EntryKey(path);
            if (key == null) return;
            if (_entries.ContainsKey(key)) return;

            var (width, height, pixels) = DecodeCache.GetOrDecode(path, () => ComputeSharpLayering.DecodeFileBytes(path));
            if (pixels == null || width <= 0 || height <= 0) return;

            long budget = ComputeBudget();
            lock (_evictLock) {
                if (!_entries.ContainsKey(key)) {
                    long size = (long)pixels.Length;
                    _entries[key] = new Entry {
                        Pixels = pixels,
                        Width = width,
                        Height = height,
                        LastAccessTicks = DateTime.UtcNow.Ticks,
                    };
                    _residentBytes += size;
                }
                while (_residentBytes > budget && _entries.Count > 0) {
                    string victimKey = null;
                    long oldest = long.MaxValue;
                    foreach (var pair in _entries) {
                        if (pair.Value.LastAccessTicks < oldest) {
                            oldest = pair.Value.LastAccessTicks;
                            victimKey = pair.Key;
                        }
                    }
                    if (victimKey == null) break;
                    if (_entries.TryRemove(victimKey, out Entry victim)) {
                        _residentBytes -= victim.Pixels?.Length ?? 0;
                    }
                }
            }
        }

        /// <summary>Drops every cached underlay so memory can be reclaimed.</summary>
        public static void Clear() {
            lock (_evictLock) {
                _entries.Clear();
                _residentBytes = 0;
                // Next session resamples the budget against current free RAM.
                _budgetBytes = 0;
            }
        }
    }
}
