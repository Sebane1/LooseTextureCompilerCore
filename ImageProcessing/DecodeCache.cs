using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace FFXIVLooseTextureCompiler.ImageProcessing {
    /// <summary>Disk-backed decoded pixel cache that keeps repeated decodes out of system RAM.</summary>
    public static class DecodeCache {
        /// <summary>When true decoded pixels are stored on disk and served back on a hit.</summary>
        public static bool Enabled { get; set; } = false;

        /// <summary>Total disk budget for cached entries with least-recently-used eviction.</summary>
        public static long BudgetBytes { get; set; } = 4L * 1024 * 1024 * 1024;

        private static long _hits;
        private static long _misses;
        private static long _stores;
        public static long HitCount => System.Threading.Interlocked.Read(ref _hits);
        public static long MissCount => System.Threading.Interlocked.Read(ref _misses);
        public static long StoreCount => System.Threading.Interlocked.Read(ref _stores);

        private static string _cacheDirectory;
        private static readonly object _gate = new object();
        private static readonly ConcurrentDictionary<string, long> _entrySizes = new ConcurrentDictionary<string, long>();
        private static readonly ConcurrentDictionary<string, long> _entryAccess = new ConcurrentDictionary<string, long>();
        private static readonly ConcurrentDictionary<string, object> _decodeGates = new ConcurrentDictionary<string, object>();
        private static long _residentBytes;
        private static bool _seeded;

        /// <summary>Directory holding the cached entries, defaulting to a folder under the system temp path.</summary>
        public static string CacheDirectory {
            get {
                if (_cacheDirectory == null) {
                    lock (_gate) {
                        if (_cacheDirectory == null) _cacheDirectory = Path.Combine(Path.GetTempPath(), "ddt-decode-cache");
                    }
                }
                return _cacheDirectory;
            }
            set {
                lock (_gate) {
                    _cacheDirectory = value;
                    _seeded = false;
                }
            }
        }

        private static string EntryPathFor(string absolutePath, long ticks, long length) {
            string key = absolutePath + "|" + ticks + "|" + length;
            using (SHA256 sha = SHA256.Create()) {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(key));
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return Path.Combine(CacheDirectory, sb.ToString() + ".raw");
            }
        }

        /// <summary>Returns decoded pixels from disk or from the decoder and stores the result on a miss.</summary>
        public static (int Width, int Height, byte[] Pixels) GetOrDecode(string path, Func<(int Width, int Height, byte[] Pixels)> decode) {
            if (!Enabled || string.IsNullOrEmpty(path) || path.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase)) return decode();

            string absolutePath;
            try {
                absolutePath = Path.GetFullPath(path);
            } catch {
                return decode();
            }

            string entryPath;
            try {
                FileInfo info = new FileInfo(absolutePath);
                if (!info.Exists) return decode();
                entryPath = EntryPathFor(absolutePath, info.LastWriteTimeUtc.Ticks, info.Length);
            } catch {
                return decode();
            }

            (int Width, int Height, byte[] Pixels) hit = TryRead(entryPath);
            if (hit.Pixels != null) {
                System.Threading.Interlocked.Increment(ref _hits);
                return hit;
            }

            object gate = _decodeGates.GetOrAdd(entryPath, _ => new object());
            lock (gate) {
                hit = TryRead(entryPath);
                if (hit.Pixels != null) {
                    System.Threading.Interlocked.Increment(ref _hits);
                    return hit;
                }

                System.Threading.Interlocked.Increment(ref _misses);
                (int Width, int Height, byte[] Pixels) decoded = decode();
                if (decoded.Pixels != null && decoded.Width > 0 && decoded.Height > 0) {
                    if (TryWrite(entryPath, decoded)) System.Threading.Interlocked.Increment(ref _stores);
                }
                return decoded;
            }
        }

        /// <summary>True when a cache entry for the file already exists on disk.</summary>
        public static bool IsCached(string path) {
            if (!Enabled || string.IsNullOrEmpty(path) || path.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase)) return false;
            try {
                string absolutePath = Path.GetFullPath(path);
                FileInfo info = new FileInfo(absolutePath);
                if (!info.Exists) return false;
                return File.Exists(EntryPathFor(absolutePath, info.LastWriteTimeUtc.Ticks, info.Length));
            } catch {
                return false;
            }
        }

        private static (int Width, int Height, byte[] Pixels) TryRead(string entryPath) {
            try {
                if (!File.Exists(entryPath)) return default;
                using (FileStream fs = new FileStream(entryPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (BinaryReader br = new BinaryReader(fs)) {
                    int width = br.ReadInt32();
                    int height = br.ReadInt32();
                    if (width <= 0 || height <= 0) return default;
                    long expected = (long)width * height * 4L;
                    if (fs.Length - 8L != expected) return default;
                    byte[] pixels = br.ReadBytes((int)expected);
                    TrackEntry(entryPath, expected + 8L);
                    return (width, height, pixels);
                }
            } catch {
                return default;
            }
        }

        private static bool TryWrite(string entryPath, (int Width, int Height, byte[] Pixels) decoded) {
            string tempPath = entryPath + "." + Guid.NewGuid().ToString("n") + ".tmp";
            try {
                Directory.CreateDirectory(CacheDirectory);
                using (FileStream fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                using (BinaryWriter bw = new BinaryWriter(fs)) {
                    bw.Write(decoded.Width);
                    bw.Write(decoded.Height);
                    bw.Write(decoded.Pixels);
                }
                File.Move(tempPath, entryPath, true);
                lock (_gate) {
                    EnsureSeededLocked();
                    long size = 8L + decoded.Pixels.Length;
                    bool isNew = !_entrySizes.ContainsKey(entryPath);
                    _entrySizes[entryPath] = size;
                    _entryAccess[entryPath] = DateTime.UtcNow.Ticks;
                    if (isNew) _residentBytes += size;
                }
                EvictIfNeeded();
                return true;
            } catch {
                try {
                    if (File.Exists(tempPath)) File.Delete(tempPath);
                } catch { }
                return false;
            }
        }

        private static void TrackEntry(string entryPath, long size) {
            lock (_gate) {
                EnsureSeededLocked();
                if (!_entrySizes.ContainsKey(entryPath)) {
                    _entrySizes[entryPath] = size;
                    _residentBytes += size;
                }
                _entryAccess[entryPath] = DateTime.UtcNow.Ticks;
            }
        }

        private static void EnsureSeededLocked() {
            if (_seeded) return;
            _seeded = true;
            try {
                if (!Directory.Exists(CacheDirectory)) return;
                foreach (string file in Directory.GetFiles(CacheDirectory, "*.raw")) {
                    try {
                        long size = new FileInfo(file).Length;
                        if (size >= 8L) {
                            _entrySizes[file] = size;
                            _entryAccess.TryAdd(file, File.GetLastWriteTimeUtc(file).Ticks);
                            _residentBytes += size;
                        }
                    } catch { }
                }
            } catch { }
        }

        private static void EvictIfNeeded() {
            List<KeyValuePair<string, long>> snapshot;
            lock (_gate) {
                if (_residentBytes <= BudgetBytes) return;
                snapshot = new List<KeyValuePair<string, long>>(_entryAccess);
            }
            snapshot.Sort((a, b) => a.Value.CompareTo(b.Value));
            foreach (KeyValuePair<string, long> pair in snapshot) {
                bool underBudget;
                lock (_gate) underBudget = _residentBytes <= BudgetBytes;
                if (underBudget) break;
                bool deleted;
                try {
                    if (File.Exists(pair.Key)) File.Delete(pair.Key);
                    deleted = true;
                } catch {
                    deleted = false;
                }
                if (!deleted) continue;
                lock (_gate) {
                    if (_entrySizes.TryGetValue(pair.Key, out long size)) {
                        _entrySizes.TryRemove(pair.Key, out _);
                        _entryAccess.TryRemove(pair.Key, out _);
                        _residentBytes -= size;
                    }
                }
            }
        }
    }
}
