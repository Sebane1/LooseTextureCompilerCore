using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using FFXIVLooseTextureCompiler.Export;

namespace FFXIVLooseTextureCompiler.ImageProcessing
{
    /// <summary>
    /// Virtual filesystem (memory:\\ paths) with RAM residency, disk spill, byte accounting and LRU eviction.
    /// </summary>
    public sealed class VirtualFileSystemStore : IEnumerable<KeyValuePair<string, TexIO.MemoryFile>>
    {
        /// <summary>Where the fastest copy of an entry currently lives.</summary>
        public enum Tier { None = 0, Ram = 1, Disk = 2 }

        public const long MinimumMaxBytes = 2L * 1024 * 1024 * 1024;
        public const long AbsoluteMaxBytes = 8L * 1024 * 1024 * 1024;

        private readonly ConcurrentDictionary<string, TexIO.MemoryFile> _files = new();
        private readonly ConcurrentDictionary<string, long> _lastAccessUtcTicks = new();
        private readonly ConcurrentDictionary<string, string> _diskMirrors = new();
        private long _totalBytes;
        private long _hitCount;
        private long _missCount;
        private long _evictionCount;
        private long _diskHitCount;
        private long _spillCount;
        private readonly object _evictLock = new();

        /// <summary>When false, evicted entries are dropped instead of spilled to the dedicated cache location.</summary>
        public static bool DiskTierEnabled { get; set; } = true;

        private long _maxBytes = GetDefaultMaxBytes();

        public long MaxBytes
        {
            get => Interlocked.Read(ref _maxBytes);
            set => Interlocked.Exchange(ref _maxBytes, Math.Max(value, MinimumMaxBytes));
        }

        public int Count => _files.Count;

        public long TotalBytes => Interlocked.Read(ref _totalBytes);

        public long HitCount => Interlocked.Read(ref _hitCount);

        public long MissCount => Interlocked.Read(ref _missCount);

        public long EvictionCount => Interlocked.Read(ref _evictionCount);

        public long DiskHitCount => Interlocked.Read(ref _diskHitCount);

        public long SpillCount => Interlocked.Read(ref _spillCount);

        public int DiskMirrorCount => _diskMirrors.Count;

        public static long EstimateBytes(TexIO.MemoryFile file) =>
            file.Data != null ? file.Data.LongLength : 0;

        private static long GetDefaultMaxBytes()
        {
            ulong availableBytes = MemoryHelper.GetAvailablePhysicalMemoryBytes();
            if (availableBytes == 0)
                return MinimumMaxBytes;

            long halfAvailable = (long)Math.Min(availableBytes / 2, long.MaxValue);
            return Math.Clamp(halfAvailable, ComputeMinimumMaxBytes(), AbsoluteMaxBytes);
        }

        // The floor shrinks on small-RAM machines so the VFS never claims more than a quarter of memory.
        private static long ComputeMinimumMaxBytes()
        {
            ulong availableBytes = MemoryHelper.GetAvailablePhysicalMemoryBytes();
            long quarterAvailable = (long)(availableBytes / 4);
            return Math.Clamp(quarterAvailable, 512L * 1024 * 1024, MinimumMaxBytes);
        }

        public bool TryGetValue(string key, out TexIO.MemoryFile value)
        {
            if (_files.TryGetValue(key, out value))
            {
                Touch(key);
                Interlocked.Increment(ref _hitCount);
                return true;
            }

            // A disk-tier mirror is promoted back into RAM on read.
            if (DiskTierEnabled && _diskMirrors.TryGetValue(key, out string mirrorPath))
            {
                TexIO.MemoryFile loaded = LoadMirror(mirrorPath);
                if (loaded.Data != null)
                {
                    AddToRam(key, loaded, false);
                    Interlocked.Increment(ref _diskHitCount);
                    value = loaded;
                    return true;
                }
            }

            Interlocked.Increment(ref _missCount);
            value = default;
            return false;
        }

        public bool ContainsKey(string key)
        {
            if (_files.ContainsKey(key)) return true;
            // Existence spans tiers because a disk mirror still counts as present.
            return DiskTierEnabled && _diskMirrors.TryGetValue(key, out string mirrorPath) && File.Exists(mirrorPath);
        }

        /// <summary>Reports where the fastest copy of an entry currently lives.</summary>
        public Tier GetTier(string key)
        {
            if (_files.ContainsKey(key)) return Tier.Ram;
            if (_diskMirrors.TryGetValue(key, out string mirrorPath) && File.Exists(mirrorPath)) return Tier.Disk;
            return Tier.None;
        }

        public TexIO.MemoryFile this[string key]
        {
            get
            {
                _files.TryGetValue(key, out var value);
                if (value.Data != null)
                    Touch(key);
                return value;
            }
            set => Set(key, value);
        }

        public void Set(string key, TexIO.MemoryFile value)
        {
            if (string.IsNullOrEmpty(key)) return;

            // A rewritten key invalidates any stale disk mirror.
            if (_diskMirrors.TryRemove(key, out string stalePath))
            {
                try { if (File.Exists(stalePath)) File.Delete(stalePath); } catch { }
            }

            AddToRam(key, value, true);
        }

        private void AddToRam(string key, TexIO.MemoryFile value, bool invalidate)
        {
            if (_files.TryRemove(key, out var old))
                Interlocked.Add(ref _totalBytes, -EstimateBytes(old));

            _files[key] = value;
            _lastAccessUtcTicks[key] = DateTime.UtcNow.Ticks;
            Interlocked.Add(ref _totalBytes, EstimateBytes(value));
            if (invalidate)
            {
                ComputeSharpLayering.InvalidateCache(key);
                FFXIVLooseTextureCompiler.TextureProcessor.InvalidateHashCache(key);
            }
            TrimToMaxBytes();
        }

        public void Clear()
        {
            _files.Clear();
            _lastAccessUtcTicks.Clear();
            // Spill files stay on disk since they are content keyed and inert without an index entry.
            _diskMirrors.Clear();
            Interlocked.Exchange(ref _totalBytes, 0);
            Interlocked.Exchange(ref _hitCount, 0);
            Interlocked.Exchange(ref _missCount, 0);
            Interlocked.Exchange(ref _evictionCount, 0);
            Interlocked.Exchange(ref _diskHitCount, 0);
            Interlocked.Exchange(ref _spillCount, 0);
        }

        /// <summary>Trim cached memory:\\ entries after an export completes.</summary>
        public void TrimAfterExport() => TrimToMaxBytes();

        public void TrimToMaxBytes(long? maxBytes = null)
        {
            long limit = maxBytes ?? MaxBytes;
            if (Interlocked.Read(ref _totalBytes) <= limit)
                return;

            lock (_evictLock)
            {
                if (Interlocked.Read(ref _totalBytes) <= limit)
                    return;

                var victims = _lastAccessUtcTicks
                     .OrderBy(kvp => kvp.Value)
                     .Select(kvp => kvp.Key)
                     .ToList();

                int removed = 0;
                foreach (string key in victims)
                {
                    if (Interlocked.Read(ref _totalBytes) <= limit)
                        break;

                    if (_files.TryRemove(key, out var removedFile))
                    {
                        Interlocked.Add(ref _totalBytes, -EstimateBytes(removedFile));
                        _lastAccessUtcTicks.TryRemove(key, out _);
                        ComputeSharpLayering.InvalidateCache(key);
                        FFXIVLooseTextureCompiler.TextureProcessor.InvalidateHashCache(key);
                        // Eviction demotes to the disk tier instead of dropping the bytes.
                        if (DiskTierEnabled && SpillToDisk(key, removedFile))
                            Interlocked.Increment(ref _spillCount);
                        removed++;
                    }
                }

                if (removed > 0)
                {
                    Interlocked.Add(ref _evictionCount, removed);
                    Trace.WriteLine(
                        $"[VFS] Evicted {removed} least-recently-used memory:\\ file(s); " +
                        $"{Interlocked.Read(ref _totalBytes) / (1024 * 1024)} MB retained (limit {limit / (1024 * 1024)} MB).");
                }
            }
        }

        private void Touch(string key)
        {
            if (_files.ContainsKey(key))
                _lastAccessUtcTicks[key] = DateTime.UtcNow.Ticks;
        }

        private bool SpillToDisk(string key, TexIO.MemoryFile file)
        {
            try
            {
                string path = LooseTextureCompilerCore.SetCacheStore.Combine(SpillFileName(key));
                using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
                using (BinaryWriter bw = new BinaryWriter(fs))
                {
                    bw.Write(file.Width);
                    bw.Write(file.Height);
                    bw.Write(file.Data != null ? file.Data.LongLength : 0L);
                    if (file.Data != null) bw.Write(file.Data);
                }
                _diskMirrors[key] = path;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static TexIO.MemoryFile LoadMirror(string path)
        {
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read))
                using (BinaryReader br = new BinaryReader(fs))
                {
                    int width = br.ReadInt32();
                    int height = br.ReadInt32();
                    long length = br.ReadInt64();
                    if (length <= 0 || length > int.MaxValue) return default;
                    byte[] data = br.ReadBytes((int)length);
                    if (data.Length == length)
                        return new TexIO.MemoryFile { Width = width, Height = height, Data = data };
                }
            }
            catch { }
            return default;
        }

        private static string SpillFileName(string key)
        {
            string ext = Path.GetExtension(key);
            if (string.IsNullOrEmpty(ext)) ext = ".raw";
            return LooseTextureCompilerCore.LtcUtility.CreateMD5(key) + ext;
        }

        public IEnumerator<KeyValuePair<string, TexIO.MemoryFile>> GetEnumerator() => _files.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
