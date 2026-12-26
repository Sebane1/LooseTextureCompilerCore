using ComputeSharp;
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace FFXIVLooseTextureCompiler.ImageProcessing {
    [ThreadGroupSize(1024, 1, 1)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct ApplyTransferMapArrayShader : IComputeShader
    {
        public readonly ReadOnlyTexture2D<Bgra32, float4> Source;
        public readonly ReadOnlyBuffer<float> MapX;
        public readonly ReadOnlyBuffer<float> MapY;
        public readonly ReadOnlyBuffer<int> MapValid;
        public readonly ReadWriteTexture2D<Bgra32, float4> Destination;
        public readonly int DestWidth;
        public readonly int SourceWidth;
        public readonly int SourceHeight;
        public readonly int UseBilinear;

        public ApplyTransferMapArrayShader(ReadOnlyTexture2D<Bgra32, float4> source, ReadOnlyBuffer<float> mapX, ReadOnlyBuffer<float> mapY, ReadOnlyBuffer<int> mapValid, ReadWriteTexture2D<Bgra32, float4> destination, int destWidth, int sourceWidth, int sourceHeight, int useBilinear)
        {
            Source = source;
            MapX = mapX;
            MapY = mapY;
            MapValid = mapValid;
            Destination = destination;
            DestWidth = destWidth;
            SourceWidth = sourceWidth;
            SourceHeight = sourceHeight;
            UseBilinear = useBilinear;
        }

        public void Execute()
        {
            int idx = ThreadIds.X;
            if (idx >= DestWidth * Destination.Height) return;

            int y = idx / DestWidth;
            int x = idx % DestWidth;

            if (MapValid[idx] == 0) return;

            float srcXf = MapX[idx] * (SourceWidth - 1);
            float srcYf = MapY[idx] * (SourceHeight - 1);

            int2 pos = new int2(x, y);

            if (UseBilinear == 1) {
                int x1 = (int)Hlsl.Floor(srcXf);
                int y1 = (int)Hlsl.Floor(srcYf);
                x1 = Hlsl.Clamp(x1, 0, SourceWidth - 1);
                y1 = Hlsl.Clamp(y1, 0, SourceHeight - 1);
                int x2 = Hlsl.Min(x1 + 1, SourceWidth - 1);
                int y2 = Hlsl.Min(y1 + 1, SourceHeight - 1);

                float xDiff = srcXf - x1;
                float yDiff = srcYf - y1;
                float w11 = (1f - xDiff) * (1f - yDiff);
                float w21 = xDiff * (1f - yDiff);
                float w12 = (1f - xDiff) * yDiff;
                float w22 = xDiff * yDiff;

                float4 color11 = Source[new int2(x1, y1)];
                float4 color21 = Source[new int2(x2, y1)];
                float4 color12 = Source[new int2(x1, y2)];
                float4 color22 = Source[new int2(x2, y2)];

                Destination[pos] = color11 * w11 + color21 * w21 + color12 * w12 + color22 * w22;
            } else {
                int srcXi = (int)Hlsl.Round(srcXf);
                int srcYi = (int)Hlsl.Round(srcYf);
                srcXi = Hlsl.Clamp(srcXi, 0, SourceWidth - 1);
                srcYi = Hlsl.Clamp(srcYi, 0, SourceHeight - 1);
                Destination[pos] = Source[new int2(srcXi, srcYi)];
            }
        }
    }

    [ThreadGroupSize(DefaultThreadGroupSizes.XY)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct ApplyTransferMapTextureShader : IComputeShader
    {
        public readonly ReadWriteTexture2D<Bgra32, float4> Source;
        public readonly ReadOnlyTexture2D<Rgba64, float4> Map;
        public readonly ReadWriteTexture2D<Bgra32, float4> Destination;
        public readonly int DestWidth;
        public readonly int SourceWidth;
        public readonly int SourceHeight;
        public readonly int UseBilinear;

        public ApplyTransferMapTextureShader(ReadWriteTexture2D<Bgra32, float4> source, ReadOnlyTexture2D<Rgba64, float4> map, ReadWriteTexture2D<Bgra32, float4> destination, int destWidth, int sourceWidth, int sourceHeight, int useBilinear)
        {
            Source = source;
            Map = map;
            Destination = destination;
            DestWidth = destWidth;
            SourceWidth = sourceWidth;
            SourceHeight = sourceHeight;
            UseBilinear = useBilinear;
        }

        public void Execute()
        {
            int x = ThreadIds.X;
            int y = ThreadIds.Y;
            if (x >= DestWidth || y >= Destination.Height) return;

            int2 pos = new int2(x, y);
            float4 mapPixel = Map[pos];

            if (mapPixel.W < 0.999f) {
                Destination[pos] = float4.Zero;
                return;
            }

            float srcXf = mapPixel.X * (SourceWidth - 1);
            float srcYf = mapPixel.Y * (SourceHeight - 1);

            if (UseBilinear == 1) {
                int x1 = (int)Hlsl.Floor(srcXf);
                int y1 = (int)Hlsl.Floor(srcYf);
                x1 = Hlsl.Clamp(x1, 0, SourceWidth - 1);
                y1 = Hlsl.Clamp(y1, 0, SourceHeight - 1);
                int x2 = Hlsl.Min(x1 + 1, SourceWidth - 1);
                int y2 = Hlsl.Min(y1 + 1, SourceHeight - 1);

                float xDiff = srcXf - x1;
                float yDiff = srcYf - y1;
                float w11 = (1f - xDiff) * (1f - yDiff);
                float w21 = xDiff * (1f - yDiff);
                float w12 = (1f - xDiff) * yDiff;
                float w22 = xDiff * yDiff;

                float4 color11 = Source[new int2(x1, y1)];
                float4 color21 = Source[new int2(x2, y1)];
                float4 color12 = Source[new int2(x1, y2)];
                float4 color22 = Source[new int2(x2, y2)];

                Destination[pos] = color11 * w11 + color21 * w21 + color12 * w12 + color22 * w22;
            } else {
                int srcXi = (int)Hlsl.Round(srcXf);
                int srcYi = (int)Hlsl.Round(srcYf);
                srcXi = Hlsl.Clamp(srcXi, 0, SourceWidth - 1);
                srcYi = Hlsl.Clamp(srcYi, 0, SourceHeight - 1);
                float4 resultColor = Source[new int2(srcXi, srcYi)];
                
                Destination[pos] = resultColor;
            }
        }
    }

    [ThreadGroupSize(DefaultThreadGroupSizes.XY)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct ApplyTransferMapCombinedShader : IComputeShader
    {
        public readonly ReadWriteTexture2D<Bgra32, float4> Source;
        public readonly ReadOnlyTexture2D<Rgba64, float4> Map;
        public readonly ReadWriteTexture2D<Bgra32, float4> DestinationRgb;
        public readonly ReadWriteTexture2D<Bgra32, float4> DestinationAlpha;
        public readonly int DestWidth;
        public readonly int SourceWidth;
        public readonly int SourceHeight;
        public readonly int UseBilinear;

        public ApplyTransferMapCombinedShader(ReadWriteTexture2D<Bgra32, float4> source, ReadOnlyTexture2D<Rgba64, float4> map, ReadWriteTexture2D<Bgra32, float4> destRgb, ReadWriteTexture2D<Bgra32, float4> destAlpha, int destWidth, int sourceWidth, int sourceHeight, int useBilinear)
        {
            Source = source;
            Map = map;
            DestinationRgb = destRgb;
            DestinationAlpha = destAlpha;
            DestWidth = destWidth;
            SourceWidth = sourceWidth;
            SourceHeight = sourceHeight;
            UseBilinear = useBilinear;
        }

        public void Execute()
        {
            int x = ThreadIds.X;
            int y = ThreadIds.Y;
            if (x >= DestWidth || y >= DestinationRgb.Height) return;

            int2 pos = new int2(x, y);
            float4 mapPixel = Map[pos];

            if (mapPixel.W < 0.999f) {
                DestinationRgb[pos] = float4.Zero;
                DestinationAlpha[pos] = float4.Zero;
                return;
            }

            float srcXf = mapPixel.X * (SourceWidth - 1);
            float srcYf = mapPixel.Y * (SourceHeight - 1);

            float4 resultColor;

            if (UseBilinear == 1) {
                int x1 = (int)Hlsl.Floor(srcXf);
                int y1 = (int)Hlsl.Floor(srcYf);
                x1 = Hlsl.Clamp(x1, 0, SourceWidth - 1);
                y1 = Hlsl.Clamp(y1, 0, SourceHeight - 1);
                int x2 = Hlsl.Min(x1 + 1, SourceWidth - 1);
                int y2 = Hlsl.Min(y1 + 1, SourceHeight - 1);

                float dx = srcXf - x1;
                float dy = srcYf - y1;

                float4 color11 = Source[new int2(x1, y1)];
                float4 color21 = Source[new int2(x2, y1)];
                float4 color12 = Source[new int2(x1, y2)];
                float4 color22 = Source[new int2(x2, y2)];

                float w11 = (1.0f - dx) * (1.0f - dy);
                float w21 = dx * (1.0f - dy);
                float w12 = (1.0f - dx) * dy;
                float w22 = dx * dy;

                resultColor = color11 * w11 + color21 * w21 + color12 * w12 + color22 * w22;
            } else {
                int srcXi = (int)Hlsl.Round(srcXf);
                int srcYi = (int)Hlsl.Round(srcYf);
                srcXi = Hlsl.Clamp(srcXi, 0, SourceWidth - 1);
                srcYi = Hlsl.Clamp(srcYi, 0, SourceHeight - 1);
                resultColor = Source[new int2(srcXi, srcYi)];
            }

            DestinationRgb[pos] = new float4(resultColor.X, resultColor.Y, resultColor.Z, 1.0f);
            DestinationAlpha[pos] = new float4(resultColor.W, resultColor.W, resultColor.W, 1.0f);
        }
    }

    [ThreadGroupSize(DefaultThreadGroupSizes.XY)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct HealUvSeamsShader : IComputeShader
    {
        public readonly ReadOnlyTexture2D<Rgba64, float4> Map;
        public readonly ReadWriteTexture2D<Bgra32, float4> DestinationRgb;
        public readonly ReadWriteTexture2D<Bgra32, float4> DestinationAlpha;
        public readonly int DestWidth;
        public readonly int DestHeight;
        public readonly int SourceWidth;
        public readonly int SourceHeight;

        public HealUvSeamsShader(ReadOnlyTexture2D<Rgba64, float4> map, ReadWriteTexture2D<Bgra32, float4> destinationRgb, ReadWriteTexture2D<Bgra32, float4> destinationAlpha, int destWidth, int destHeight, int sourceWidth, int sourceHeight)
        {
            Map = map;
            DestinationRgb = destinationRgb;
            DestinationAlpha = destinationAlpha;
            DestWidth = destWidth;
            DestHeight = destHeight;
            SourceWidth = sourceWidth;
            SourceHeight = sourceHeight;
        }

        public void Execute()
        {
            int x = ThreadIds.X;
            int y = ThreadIds.Y;
            if (x >= DestWidth || y >= DestHeight) return;

            int2 pos = new int2(x, y);
            float4 mapPixel = Map[pos];
            if (mapPixel.W < 0.999f) return;

            float srcX = mapPixel.X * SourceWidth;
            float srcY = mapPixel.Y * SourceHeight;

            bool isSeam = false;
            
            for (int dy = -1; dy <= 1; dy++) {
                for (int dx = -1; dx <= 1; dx++) {
                    if (dx == 0 && dy == 0) continue;
                    int nx = x + dx;
                    int ny = y + dy;
                    
                    if (nx >= 0 && nx < DestWidth && ny >= 0 && ny < DestHeight) {
                        float4 nMap = Map[new int2(nx, ny)];
                        if (nMap.W < 0.999f) {
                            // Exterior boundary (touches empty space)
                            isSeam = true;
                            break;
                        } else {
                            float nSrcX = nMap.X * SourceWidth;
                            float nSrcY = nMap.Y * SourceHeight;
                            float distSq = (srcX - nSrcX) * (srcX - nSrcX) + (srcY - nSrcY) * (srcY - nSrcY);
                            
                            // Interior stitch boundary (Source coordinates jump by more than 4 pixels)
                            if (distSq > 16.0f) {
                                isSeam = true;
                                break;
                            }
                        }
                    } else {
                        // Edge of the texture is an exterior boundary
                        isSeam = true;
                        break;
                    }
                }
                if (isSeam) break;
            }

            // Carve out the seam pixel so Dilation can heal it with pure colors
            if (isSeam) {
                DestinationRgb[pos] = float4.Zero;
                DestinationAlpha[pos] = float4.Zero;
            }
        }
    }

    [ThreadGroupSize(DefaultThreadGroupSizes.XY)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct MergeRgbAndAlphaShader : IComputeShader
    {
        public readonly ReadWriteTexture2D<Bgra32, float4> SourceRgb;
        public readonly ReadWriteTexture2D<Bgra32, float4> SourceAlpha;
        public readonly ReadWriteTexture2D<Bgra32, float4> Destination;
        public readonly int Width;

        public MergeRgbAndAlphaShader(ReadWriteTexture2D<Bgra32, float4> sourceRgb, ReadWriteTexture2D<Bgra32, float4> sourceAlpha, ReadWriteTexture2D<Bgra32, float4> destination, int width)
        {
            SourceRgb = sourceRgb;
            SourceAlpha = sourceAlpha;
            Destination = destination;
            Width = width;
        }

        public void Execute()
        {
            int x = ThreadIds.X;
            int y = ThreadIds.Y;
            if (x >= Width || y >= Destination.Height) return;

            int2 pos = new int2(x, y);

            float4 rgb = SourceRgb[pos];
            float4 alpha = SourceAlpha[pos];

            Destination[pos] = new float4(rgb.X, rgb.Y, rgb.Z, alpha.X);
        }
    }

    [ThreadGroupSize(DefaultThreadGroupSizes.XY)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct DilateEdgesShader : IComputeShader
    {
        public readonly ReadWriteTexture2D<Bgra32, float4> Source;
        public readonly ReadWriteTexture2D<Bgra32, float4> Destination;
        public readonly int Width;
        public readonly int Height;

        public DilateEdgesShader(ReadWriteTexture2D<Bgra32, float4> source, ReadWriteTexture2D<Bgra32, float4> destination, int width, int height)
        {
            Source = source;
            Destination = destination;
            Width = width;
            Height = height;
        }

        public void Execute()
        {
            int x = ThreadIds.X;
            int y = ThreadIds.Y;
            if (x >= Width || y >= Height) return;

            int2 pos = new int2(x, y);

            float4 center = Source[pos];
            if (center.W > 0.0f) {
                Destination[pos] = center;
                return;
            }

            float4 sum = float4.Zero;
            int count = 0;

            for (int dy = -1; dy <= 1; dy++) {
                for (int dx = -1; dx <= 1; dx++) {
                    if (dx == 0 && dy == 0) continue;
                    int2 nPos = new int2(pos.X + dx, pos.Y + dy);
                    
                    if (nPos.X >= 0 && nPos.X < Source.Width && nPos.Y >= 0 && nPos.Y < Source.Height) {
                        float4 neighbor = Source[nPos];
                        if (neighbor.W > 0.0f) {
                            sum += neighbor;
                            count++;
                        }
                    }
                }
            }

            if (count > 0) {
                float4 result = sum / count;
                result.W = 1.0f;
                Destination[pos] = result;
            } else {
                Destination[pos] = float4.Zero;
            }
        }
    }

    public static class ComputeSharpUVTransfer {
        public static Bitmap ApplyTransferMap(Bitmap sourceTexture, float[] mapX, float[] mapY, bool[] mapValid, int destWidth, int destHeight, bool useBilinear) {
            Bitmap result = new Bitmap(destWidth, destHeight, PixelFormat.Format32bppArgb);
            
            LockBitmap srcLock = new LockBitmap(sourceTexture);
            LockBitmap destLock = new LockBitmap(result);
            srcLock.LockBits();
            destLock.LockBits();

            try {
                using ReadOnlyTexture2D<Bgra32, float4> gpuSource = GraphicsDevice.GetDefault().AllocateReadOnlyTexture2D<Bgra32, float4>(sourceTexture.Width, sourceTexture.Height);
                using ReadWriteTexture2D<Bgra32, float4> gpuDest = GraphicsDevice.GetDefault().AllocateReadWriteTexture2D<Bgra32, float4>(destWidth, destHeight);
                using ReadOnlyBuffer<float> gpuMapX = GraphicsDevice.GetDefault().AllocateReadOnlyBuffer<float>(mapX);
                using ReadOnlyBuffer<float> gpuMapY = GraphicsDevice.GetDefault().AllocateReadOnlyBuffer<float>(mapY);
                
                int[] mapValidInt = new int[mapValid.Length];
                for (int i = 0; i < mapValid.Length; i++) mapValidInt[i] = mapValid[i] ? 1 : 0;
                using ReadOnlyBuffer<int> gpuMapValid = GraphicsDevice.GetDefault().AllocateReadOnlyBuffer<int>(mapValidInt);

                ReadOnlySpan<Bgra32> srcSpan = MemoryMarshal.Cast<byte, Bgra32>(new ReadOnlySpan<byte>(srcLock.Pixels));
                gpuSource.CopyFrom(srcSpan);

                GraphicsDevice.GetDefault().For(destWidth * destHeight, new ApplyTransferMapArrayShader(
                    gpuSource,
                    gpuMapX,
                    gpuMapY,
                    gpuMapValid,
                    gpuDest,
                    destWidth,
                    sourceTexture.Width,
                    sourceTexture.Height,
                    useBilinear ? 1 : 0
                ));

                Span<Bgra32> destSpan = MemoryMarshal.Cast<byte, Bgra32>(new Span<byte>(destLock.Pixels));
                gpuDest.CopyTo(destSpan);
            }
            finally {
                srcLock.UnlockBits();
                destLock.UnlockBits();
            }

            return result;
        }

        // Combined CPU+GPU cache for 16-bit transfer maps. The previous design kept two unbounded
        // dictionaries (Rgba64[] arrays and resident VRAM textures) that were only cleared
        // wholesale at plugin unload. Rgba64 is 8 bytes/px, so a few dozen distinct route map
        // paths could pin hundreds of MB of RAM plus the same again in VRAM.
        private const long GpuMapCacheMaxBytes = 1024L * 1024 * 1024;
        private static readonly object _mapCacheLock = new object();
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, MapCacheEntry> _gpuMapCache = new System.Collections.Concurrent.ConcurrentDictionary<string, MapCacheEntry>();

        private sealed class MapCacheEntry {
            public int Width;
            public int Height;
            public ComputeSharp.Rgba64[] Data;
            public ReadOnlyTexture2D<ComputeSharp.Rgba64, float4> Resident;
            public int PinCount;
            public long LastAccessTicks;
            public long Bytes => Data != null ? Data.LongLength * 8L : 0L;
            public long FootprintBytes => Resident != null ? Bytes * 2 : Bytes;
        }

        /// <summary>
        /// Returns a cache entry with its pin already taken; the caller must call ReleaseMap.
        /// The pin is held atomically with the lookup/insert so a concurrent eviction can never
        /// take (and dispose) the entry while it is in use.
        /// </summary>
        private static MapCacheEntry GetOrLoadMapPinned(string transferMapPath) {
            lock (_mapCacheLock) {
                if (_gpuMapCache.TryGetValue(transferMapPath, out MapCacheEntry existing)) {
                    existing.PinCount++;
                    existing.LastAccessTicks = DateTime.UtcNow.Ticks;
                    return existing;
                }
            }
            using (var transferMapImage = SixLabors.ImageSharp.Image.Load<SixLabors.ImageSharp.PixelFormats.Rgba64>(transferMapPath)) {
                int width = transferMapImage.Width;
                int height = transferMapImage.Height;
                ComputeSharp.Rgba64[] mapArray = new ComputeSharp.Rgba64[width * height];

                transferMapImage.ProcessPixelRows(accessor => {
                    for (int y = 0; y < accessor.Height; y++) {
                        var rowSpan = accessor.GetRowSpan(y);
                        var targetSpan = new Span<ComputeSharp.Rgba64>(mapArray, y * width, width);
                        MemoryMarshal.Cast<SixLabors.ImageSharp.PixelFormats.Rgba64, ComputeSharp.Rgba64>(rowSpan).CopyTo(targetSpan);
                    }
                });

                MapCacheEntry entry = new MapCacheEntry {
                    Width = width,
                    Height = height,
                    Data = mapArray,
                    PinCount = 1,
                    LastAccessTicks = DateTime.UtcNow.Ticks,
                };
                lock (_mapCacheLock) {
                    MapCacheEntry stored = _gpuMapCache.GetOrAdd(transferMapPath, entry);
                    if (ReferenceEquals(stored, entry)) {
                        EvictMapsLocked();
                    } else {
                        // Another thread loaded the same map first; keep theirs and drop ours.
                        stored.PinCount++;
                        stored.LastAccessTicks = DateTime.UtcNow.Ticks;
                    }
                    return stored;
                }
            }
        }

        /// <summary>Releases a pin taken by GetOrLoadMapPinned; the entry becomes evictable again at zero.</summary>
        private static void ReleaseMap(MapCacheEntry entry) {
            lock (_mapCacheLock) {
                if (entry.PinCount > 0) entry.PinCount--;
            }
        }

        /// <summary>Evicts least-recently-used unpinned entries until the cache fits its byte ceiling. Caller holds _mapCacheLock.</summary>
        private static void EvictMapsLocked() {
            long total = 0;
            foreach (MapCacheEntry e in _gpuMapCache.Values) total += e.FootprintBytes;
            if (total <= GpuMapCacheMaxBytes) return;
            var ordered = new List<KeyValuePair<string, MapCacheEntry>>(_gpuMapCache);
            ordered.Sort((a, b) => a.Value.LastAccessTicks.CompareTo(b.Value.LastAccessTicks));
            foreach (var kvp in ordered) {
                if (total <= GpuMapCacheMaxBytes) break;
                if (kvp.Value.PinCount > 0) continue;
                if (_gpuMapCache.TryRemove(kvp.Key, out MapCacheEntry removed)) {
                    total -= removed.FootprintBytes;
                    try { removed.Resident?.Dispose(); } catch { }
                    removed.Resident = null;
                    removed.Data = null;
                }
            }
        }

        /// <summary>Lazily uploads the map's CPU pixels to a resident VRAM texture. Caller must hold the entry's pin.</summary>
        private static ReadOnlyTexture2D<ComputeSharp.Rgba64, float4> EnsureResidentMap(MapCacheEntry entry) {
            lock (_mapCacheLock) {
                if (entry.Resident == null) {
                    var device = GraphicsDevice.GetDefault();
                    ReadOnlyTexture2D<ComputeSharp.Rgba64, float4> texture = device.AllocateReadOnlyTexture2D<ComputeSharp.Rgba64, float4>(entry.Width, entry.Height);
                    texture.CopyFrom(entry.Data);
                    entry.Resident = texture;
                }
                return entry.Resident;
            }
        }

        // Shared pool of intermediate buffers per resolution with an in-use slot and a byte
        // ceiling. The previous [ThreadStatic] pool stranded four full-resolution textures per
        // worker thread per resolution: ClearCache() could only dispose the calling thread's
        // pool, and thread-pool workers live for the life of the process.
        private sealed class PooledBuffers {
            public ReadWriteTexture2D<Bgra32, float4> DestRgb;
            public ReadWriteTexture2D<Bgra32, float4> DestAlpha;
            public ReadWriteTexture2D<Bgra32, float4> PingRgb;
            public ReadWriteTexture2D<Bgra32, float4> PingAlpha;
            public bool InUse;
            public bool Pooled;
            public long LastAccessTicks;
            public long Bytes;
            public void DisposeAll() {
                try { DestRgb?.Dispose(); } catch { }
                try { DestAlpha?.Dispose(); } catch { }
                try { PingRgb?.Dispose(); } catch { }
                try { PingAlpha?.Dispose(); } catch { }
            }
        }

        private const long GpuBufferPoolMaxBytes = 1024L * 1024 * 1024;
        private static readonly object _bufferPoolLock = new object();
        private static readonly Dictionary<(int, int), PooledBuffers> _gpuBufferPool = new Dictionary<(int, int), PooledBuffers>();

        private static PooledBuffers AcquirePooledBuffers(int width, int height) {
            var key = (width, height);
            lock (_bufferPoolLock) {
                if (_gpuBufferPool.TryGetValue(key, out PooledBuffers existing) && !existing.InUse) {
                    existing.InUse = true;
                    existing.LastAccessTicks = DateTime.UtcNow.Ticks;
                    return existing;
                }
            }
            // No free pooled entry: allocate a private set. It becomes the pool entry when the
            // key is vacant; otherwise it stays private and the caller disposes it on release.
            var device = GraphicsDevice.GetDefault();
            PooledBuffers buffers = new PooledBuffers {
                DestRgb = device.AllocateReadWriteTexture2D<Bgra32, float4>(width, height),
                DestAlpha = device.AllocateReadWriteTexture2D<Bgra32, float4>(width, height),
                PingRgb = device.AllocateReadWriteTexture2D<Bgra32, float4>(width, height),
                PingAlpha = device.AllocateReadWriteTexture2D<Bgra32, float4>(width, height),
                Bytes = (long)width * height * 16,
                LastAccessTicks = DateTime.UtcNow.Ticks,
            };
            lock (_bufferPoolLock) {
                if (!_gpuBufferPool.ContainsKey(key)) {
                    buffers.Pooled = true;
                    buffers.InUse = true;
                    _gpuBufferPool[key] = buffers;
                }
            }
            EvictBufferPoolIfNeeded();
            return buffers;
        }

        private static void ReleasePooledBuffers((int Width, int Height) key, PooledBuffers buffers) {
            lock (_bufferPoolLock) {
                if (buffers.Pooled) {
                    buffers.InUse = false;
                    buffers.LastAccessTicks = DateTime.UtcNow.Ticks;
                } else {
                    buffers.DisposeAll();
                }
            }
        }

        private static void EvictBufferPoolIfNeeded() {
            lock (_bufferPoolLock) {
                long total = 0;
                foreach (PooledBuffers b in _gpuBufferPool.Values) total += b.Bytes;
                if (total <= GpuBufferPoolMaxBytes) return;
                var ordered = new List<KeyValuePair<(int, int), PooledBuffers>>(_gpuBufferPool);
                ordered.Sort((a, b) => a.Value.LastAccessTicks.CompareTo(b.Value.LastAccessTicks));
                foreach (var kvp in ordered) {
                    if (total <= GpuBufferPoolMaxBytes) break;
                    if (kvp.Value.InUse) continue;
                    if (_gpuBufferPool.Remove(kvp.Key)) {
                        total -= kvp.Value.Bytes;
                        kvp.Value.DisposeAll();
                    }
                }
            }
        }

        public static void ClearCache() {
            lock (_mapCacheLock) {
                foreach (MapCacheEntry e in _gpuMapCache.Values) {
                    try { e.Resident?.Dispose(); } catch { }
                    e.Resident = null;
                    e.Data = null;
                }
                _gpuMapCache.Clear();
            }
            // Dispose every pooled buffer set; the shared pool is reachable from any thread,
            // unlike the old [ThreadStatic] pool ClearCache could only partially free.
            lock (_bufferPoolLock) {
                foreach (PooledBuffers b in _gpuBufferPool.Values) b.DisposeAll();
                _gpuBufferPool.Clear();
            }
        }

        public static Bitmap ApplyTransferMapFast(Bitmap sourceTexture, string transferMapPath, bool useBilinear) {
            MapCacheEntry mapEntry = GetOrLoadMapPinned(transferMapPath);
            var device = GraphicsDevice.GetDefault();

            int destWidth = mapEntry.Width;
            int destHeight = mapEntry.Height;
            Bitmap result = new Bitmap(destWidth, destHeight, PixelFormat.Format32bppArgb);
            
            LockBitmap srcLock = new LockBitmap(sourceTexture);
            LockBitmap destLock = new LockBitmap(result);
            srcLock.LockBits();
            destLock.LockBits();

            var pooledKey = (destWidth, destHeight);
            PooledBuffers pooled = AcquirePooledBuffers(destWidth, destHeight);
            try {
                // Cache the transfer map on the GPU so repeat calls skip the CPU→GPU upload
                ReadOnlyTexture2D<ComputeSharp.Rgba64, float4> gpuMap = EnsureResidentMap(mapEntry);

                using ReadWriteTexture2D<Bgra32, float4> gpuSourceRw = device.AllocateReadWriteTexture2D<Bgra32, float4>(sourceTexture.Width, sourceTexture.Height);
                var gpuDestRgb = pooled.DestRgb;
                var gpuDestAlpha = pooled.DestAlpha;
                var gpuPingRgb = pooled.PingRgb;
                var gpuPingAlpha = pooled.PingAlpha;
                
                ReadOnlySpan<Bgra32> srcSpan = MemoryMarshal.Cast<byte, Bgra32>(new ReadOnlySpan<byte>(srcLock.Pixels));
                gpuSourceRw.CopyFrom(srcSpan);
                device.For(destWidth, destHeight, new ApplyTransferMapCombinedShader(
                    gpuSourceRw,
                    gpuMap,
                    gpuDestRgb,
                    gpuDestAlpha,
                    destWidth,
                    sourceTexture.Width,
                    sourceTexture.Height,
                    useBilinear ? 1 : 0
                ));

                // Mathematically detect both exterior boundaries and interior UV stitches, and carve them out
                device.For(destWidth, destHeight, new HealUvSeamsShader(gpuMap, gpuDestRgb, gpuDestAlpha, destWidth, destHeight, sourceTexture.Width, sourceTexture.Height));

                for (int i = 0; i < UVTransferMap.EdgePadding; i++) {
                    if (i % 2 == 0) {
                        device.For(destWidth, destHeight, new DilateEdgesShader(gpuDestRgb, gpuPingRgb, destWidth, destHeight));
                        device.For(destWidth, destHeight, new DilateEdgesShader(gpuDestAlpha, gpuPingAlpha, destWidth, destHeight));
                    } else {
                        device.For(destWidth, destHeight, new DilateEdgesShader(gpuPingRgb, gpuDestRgb, destWidth, destHeight));
                        device.For(destWidth, destHeight, new DilateEdgesShader(gpuPingAlpha, gpuDestAlpha, destWidth, destHeight));
                    }
                }

                // Merge back into gpuDestRgb (reuse — no extra allocation)
                device.For(destWidth, destHeight, new MergeRgbAndAlphaShader(gpuDestRgb, gpuDestAlpha, gpuPingRgb, destWidth));

                Span<Bgra32> destSpan = MemoryMarshal.Cast<byte, Bgra32>(new Span<byte>(destLock.Pixels));
                gpuPingRgb.CopyTo(destSpan);
            } finally {
                srcLock.UnlockBits();
                destLock.UnlockBits();
                ReleasePooledBuffers(pooledKey, pooled);
                ReleaseMap(mapEntry);
            }

            return result;
        }

        /// <summary>
        /// Fully Bitmap-free file-to-file transfer. Loads source with ImageSharp, processes on GPU,
        /// saves result with ImageSharp. Zero System.Drawing.Bitmap overhead.
        /// Returns true on success, false if the input format isn't supported (caller should fall back).
        /// </summary>
        public static bool TransferFile(string inputPath, string outputPath, string transferMapPath, bool useBilinear = true) {
            string ext = System.IO.Path.GetExtension(inputPath).ToLowerInvariant();
            // Only handle formats we can load directly
            if (ext == ".tex" || ext == ".dds" || ext == ".ltct") return false;

            // Take the map with its pin held so the entry cannot be evicted mid-transfer, and
            // release it no matter how the body exits (including early returns and exceptions).
            MapCacheEntry mapEntry = GetOrLoadMapPinned(transferMapPath);
            try {
                return TransferFileCore(inputPath, outputPath, transferMapPath, useBilinear, mapEntry);
            } finally {
                ReleaseMap(mapEntry);
            }
        }

        private static bool TransferFileCore(string inputPath, string outputPath, string transferMapPath, bool useBilinear, MapCacheEntry mapEntry) {
            var totalSw = System.Diagnostics.Stopwatch.StartNew();
            var phaseSw = System.Diagnostics.Stopwatch.StartNew();

            var device = GraphicsDevice.GetDefault();
            int destWidth = mapEntry.Width;
            int destHeight = mapEntry.Height;
            int totalPixels = destWidth * destHeight;

            long mapCacheMs = phaseSw.ElapsedMilliseconds;
            phaseSw.Restart();

            // Load source directly as Bgra32 bytes — no Bitmap!
            int srcWidth, srcHeight;
            byte[] srcPixels;
            
            if (inputPath.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase)) {
                if (!FFXIVLooseTextureCompiler.ImageProcessing.TexIO.VirtualFileSystem.TryGetValue(inputPath, out var memFile)) return false;
                srcWidth = memFile.Width;
                srcHeight = memFile.Height;
                srcPixels = memFile.Data;
            } else if (inputPath.EndsWith(".raw", StringComparison.OrdinalIgnoreCase)) {
                using (var fs = new System.IO.FileStream(inputPath, System.IO.FileMode.Open, System.IO.FileAccess.Read))
                using (var br = new System.IO.BinaryReader(fs)) {
                    srcWidth = br.ReadInt32();
                    srcHeight = br.ReadInt32();
                    srcPixels = br.ReadBytes(srcWidth * srcHeight * 4);
                }
            } else {
                using (var srcImage = SixLabors.ImageSharp.Image.Load<SixLabors.ImageSharp.PixelFormats.Bgra32>(inputPath)) {
                    srcWidth = srcImage.Width;
                    srcHeight = srcImage.Height;
                    srcPixels = new byte[srcWidth * srcHeight * 4];
                    srcImage.CopyPixelDataTo(srcPixels);
                }
            }

            long loadMs = phaseSw.ElapsedMilliseconds;
            phaseSw.Restart();

            // Result buffer — no Bitmap!
            byte[] resultPixels = new byte[totalPixels * 4];

            using ReadWriteTexture2D<Bgra32, float4> gpuSourceRw = device.AllocateReadWriteTexture2D<Bgra32, float4>(srcWidth, srcHeight);
            ReadOnlySpan<Bgra32> srcSpan = MemoryMarshal.Cast<byte, Bgra32>(srcPixels);
            gpuSourceRw.CopyFrom(srcSpan);

            var pooledKey = (destWidth, destHeight);
            PooledBuffers pooled = AcquirePooledBuffers(destWidth, destHeight);
            try {
                // Cache the transfer map on the GPU
                ReadOnlyTexture2D<ComputeSharp.Rgba64, float4> gpuMap = EnsureResidentMap(mapEntry);
                var gpuDestRgb = pooled.DestRgb;
                var gpuDestAlpha = pooled.DestAlpha;
                var gpuPingRgb = pooled.PingRgb;
                var gpuPingAlpha = pooled.PingAlpha;

                device.For(destWidth, destHeight, new ApplyTransferMapCombinedShader(
                    gpuSourceRw,
                    gpuMap,
                    gpuDestRgb,
                    gpuDestAlpha,
                    destWidth,
                    srcWidth,
                    srcHeight,
                    useBilinear ? 1 : 0
                ));

                // Mathematically detect both exterior boundaries and interior UV stitches, and carve them out
                device.For(destWidth, destHeight, new HealUvSeamsShader(gpuMap, gpuDestRgb, gpuDestAlpha, destWidth, destHeight, srcWidth, srcHeight));

                for (int i = 0; i < UVTransferMap.EdgePadding; i++) {
                    if (i % 2 == 0) {
                        device.For(destWidth, destHeight, new DilateEdgesShader(gpuDestRgb, gpuPingRgb, destWidth, destHeight));
                        device.For(destWidth, destHeight, new DilateEdgesShader(gpuDestAlpha, gpuPingAlpha, destWidth, destHeight));
                    } else {
                        device.For(destWidth, destHeight, new DilateEdgesShader(gpuPingRgb, gpuDestRgb, destWidth, destHeight));
                        device.For(destWidth, destHeight, new DilateEdgesShader(gpuPingAlpha, gpuDestAlpha, destWidth, destHeight));
                    }
                }

                device.For(destWidth, destHeight, new MergeRgbAndAlphaShader(gpuDestRgb, gpuDestAlpha, gpuPingRgb, destWidth));

                Span<Bgra32> destSpan = MemoryMarshal.Cast<byte, Bgra32>(resultPixels);
                gpuPingRgb.CopyTo(destSpan);
            } finally {
                ReleasePooledBuffers(pooledKey, pooled);
            }

            long gpuMs = phaseSw.ElapsedMilliseconds;
            phaseSw.Restart();

            // Save directly based on extension — no Bitmap conversion!
            if (outputPath.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase)) {
                var memFile = new FFXIVLooseTextureCompiler.ImageProcessing.TexIO.MemoryFile();
                memFile.Width = destWidth;
                memFile.Height = destHeight;
                memFile.Data = resultPixels;
                FFXIVLooseTextureCompiler.ImageProcessing.TexIO.VirtualFileSystem[outputPath] = memFile;
            } else if (outputPath.EndsWith(".raw", StringComparison.OrdinalIgnoreCase)) {
                using (var fs = new System.IO.FileStream(outputPath, System.IO.FileMode.Create, System.IO.FileAccess.Write))
                using (var bw = new System.IO.BinaryWriter(fs)) {
                    bw.Write(destWidth);
                    bw.Write(destHeight);
                    bw.Write(resultPixels);
                }
            } else {
                // BestSpeed compression: these are intermediate files that get converted to .tex anyway
                using (var bgraImage = SixLabors.ImageSharp.Image.LoadPixelData<SixLabors.ImageSharp.PixelFormats.Bgra32>(resultPixels, destWidth, destHeight))
                using (var resultImage = bgraImage.CloneAs<SixLabors.ImageSharp.PixelFormats.Rgba32>()) {
                    var encoder = new SixLabors.ImageSharp.Formats.Png.PngEncoder() {
                        TransparentColorMode = SixLabors.ImageSharp.Formats.Png.PngTransparentColorMode.Preserve,
                        ColorType = SixLabors.ImageSharp.Formats.Png.PngColorType.RgbWithAlpha,
                        CompressionLevel = SixLabors.ImageSharp.Formats.Png.PngCompressionLevel.BestSpeed,
                    };
                    using (var fs = new System.IO.FileStream(outputPath, System.IO.FileMode.Create, System.IO.FileAccess.Write)) {
                        resultImage.Save(fs, encoder);
                    }
                }
            }

            long saveMs = phaseSw.ElapsedMilliseconds;
            totalSw.Stop();

            System.Diagnostics.Debug.WriteLine($"[GPU TransferFile] Map:{mapCacheMs}ms | Load:{loadMs}ms | GPU:{gpuMs}ms | Save:{saveMs}ms | Total:{totalSw.ElapsedMilliseconds}ms — {System.IO.Path.GetFileName(inputPath)}");

            return true;
        }
    }
}
