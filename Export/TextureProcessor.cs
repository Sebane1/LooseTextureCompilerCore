using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection.Metadata;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Linq;
using CoenM.ImageHash;
using CoenM.ImageHash.HashAlgorithms;
using FFXIVLooseTextureCompiler.ImageProcessing;
using FFXIVLooseTextureCompiler.PathOrganization;
using FFXIVLooseTextureCompiler.Racial;
using FFXIVVoicePackCreator.Json;
using LooseTextureCompilerCore;
using Newtonsoft.Json;
using Penumbra.GameData.Files;
using Penumbra.LTCImport.Dds;
using SixLabors.ImageSharp.Drawing;
using SixLabors.ImageSharp.PixelFormats;
using static FFXIVLooseTextureCompiler.TextureProcessor;
using Color = System.Drawing.Color;
using Group = FFXIVVoicePackCreator.Json.Group;
using Path = System.IO.Path;
using Size = System.Drawing.Size;
using FFXIVLooseTextureCompiler.Export;

namespace FFXIVLooseTextureCompiler
{
    public class TextureProcessor
    {
        public bool ExportBc7 { get; set; } = false;
        private readonly List<string> _targetedOutputPaths = new List<string>();
        public IReadOnlyList<string> TargetedOutputPaths { get { return _targetedOutputPaths; } }
        private ConcurrentDictionary<string, TextureSet> _redirectionCache;
        private ConcurrentDictionary<string, TextureSet> _mtrlCache;
        private ConcurrentDictionary<string, Bitmap> _normalCache;
        private ConcurrentDictionary<string, Bitmap> _maskCache;
        private ConcurrentDictionary<string, Bitmap> _glowCache;
        private ConcurrentDictionary<string, long> _normalOrder = new ConcurrentDictionary<string, long>();
        private ConcurrentDictionary<string, long> _maskOrder = new ConcurrentDictionary<string, long>();
        private ConcurrentDictionary<string, long> _glowOrder = new ConcurrentDictionary<string, long>();
        private static long _bitmapCacheSeq;
        private ConcurrentDictionary<string, string> _xnormalCache;
        private XNormal _xnormal;
        private List<KeyValuePair<string, string>> _textureSetQueue;
        private int _fileCount;
        private int _gcCounter;
        private System.Threading.SemaphoreSlim _exportSemaphore = new System.Threading.SemaphoreSlim(4);
        private int _activeExportThreads = 0;

        private bool _finalizeResults;
        private bool _generateNormals;
        private bool _generateMulti;
        public bool UseFastUVTransfer { get; set; } = true;
        public float ExportScale { get; set; } = 1.0f;

        string _basePath = "";
        int _exportCompletion = 0;
        private int _exportMax;
        private DifferenceHash _hashAlgorithm;
        public System.Collections.Concurrent.ConcurrentQueue<string> _asyncBenchLog = new System.Collections.Concurrent.ConcurrentQueue<string>();

        public int ExportMax { get => _exportMax; }
        public int ExportCompletion { get => _exportCompletion; }
        public string BasePath { get => _basePath; set => _basePath = value; }

        private void ScaleAndConvertToTex(Bitmap originalBitmap, out byte[] data, bool exportBc7, bool useGpu)
        {
            PenumbraTextureImporter.BitmapToTex(originalBitmap, out data, exportBc7, useGpu);
        }

        public TextureProcessor(string basePath = null)
        {
            _basePath = !string.IsNullOrEmpty(basePath) ? basePath : GlobalPathStorage.OriginalBaseDirectory;
            OnProgressChange += delegate
            {
                _exportCompletion++;
            };
        }

        public event EventHandler OnProgressChange;
        public event EventHandler OnStartedProcessing;
        public event EventHandler OnLaunchedXnormal;
        public event EventHandler<string> OnProgressReport;
        public event EventHandler<string> OnError;

        private Bitmap ResolveBitmapScaled(string inputFile, bool noAlpha = false)
        {
            return TexIO.ResolveBitmap(inputFile, noAlpha);
        }

        private void AddToBitmapCache(ConcurrentDictionary<string, Bitmap> cache, ConcurrentDictionary<string, long> order, string key, Bitmap bitmap)
        {
            if (cache.Count >= ComputeSharpLayering.CacheEntryLimit)
            {
                // Evict the least recently inserted entry instead of an arbitrary dictionary key.
                string oldestKey = null;
                long oldestSeq = long.MaxValue;
                foreach (var kvp in order)
                {
                    if (kvp.Value < oldestSeq) { oldestSeq = kvp.Value; oldestKey = kvp.Key; }
                }
                if (oldestKey != null)
                {
                    order.TryRemove(oldestKey, out _);
                    if (cache.TryRemove(oldestKey, out Bitmap old) && old != null) old.Dispose();
                }
            }
            order[key] = Interlocked.Increment(ref _bitmapCacheSeq);
            cache.TryAdd(key, bitmap);
        }

        private Bitmap GetMergedBitmap(string file)
        {
            if (file.Contains("gen3"))
            {
                object test = new object();
            }
            if (file.Contains("baseTexBaked") && (file.Contains("_d_") ||
                file.Contains("_g_") || file.Contains("_n_") || file.Contains("_m_")))
            {
                string path1 = file.Replace("baseTexBaked", "alpha_baseTexBaked");
                string path2 = file.Replace("baseTexBaked", "rgb_baseTexBaked");
                if (FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(path1) && FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(path2))
                {
                    Bitmap alpha = ResolveBitmapScaled(path1);
                    Bitmap rgb = ResolveBitmapScaled(path2);
                    Bitmap merged = ImageManipulation.MergeAlphaToRGB(alpha, rgb);
                    TexIO.SaveBitmap(merged, file);
                    try
                    {
                        Task.Run(() =>
                        {
                            Thread.Sleep(5000);
                            File.Delete(path1);
                            File.Delete(path2);
                        });
                    }
                    catch
                    {

                    }
                    alpha.Dispose();
                    rgb.Dispose();
                    return merged;
                }
            }
            return ResolveBitmapScaled(file);
        }
        public static ulong CreateHashLocal(string path)
        {
            var hashAlgorithm = new DifferenceHash();
            ulong hash = 0;
            using (var image = TexIO.ResolveBitmap(path))
            {
                if (image != null)
                {
                    using (var resized = TexIO.Resize(image, 100, 100))
                    {
                        using (var imageSharped = TexIO.BitmapToImageSharp(resized))
                        {
                            hash = hashAlgorithm.Hash(imageSharped);
                        }
                    }
                }
            }
            return hash;
        }
        private static readonly ConcurrentDictionary<string, ulong> _hashCache = new ConcurrentDictionary<string, ulong>();

        // Disk entries key off file identity, memory entries key off the path and invalidate on VFS writes.
        private static string HashCacheKey(string path)
        {
            try
            {
                if (path.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase)) return path;
                System.IO.FileInfo info = new System.IO.FileInfo(path);
                if (!info.Exists) return null;
                return path + "|" + info.LastWriteTimeUtc.Ticks + "|" + info.Length;
            }
            catch
            {
                return null;
            }
        }

        public static void InvalidateHashCache(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            _hashCache.TryRemove(path, out _);
            foreach (string key in _hashCache.Keys)
            {
                if (key.StartsWith(path + "|", StringComparison.OrdinalIgnoreCase)) _hashCache.TryRemove(key, out _);
            }
            // VFS data changed, so the file hash memo for this path is stale too.
            LooseTextureCompilerCore.LtcUtility.InvalidateFileHashCache(path);
        }

        public ulong CreateHash(string path)
        {
            OnProgressReport?.Invoke(this, "Hashing " + Path.GetFileNameWithoutExtension(path));
            string cacheKey = HashCacheKey(path);
            if (cacheKey != null && _hashCache.TryGetValue(cacheKey, out ulong cachedHash))
            {
                OnProgressReport?.Invoke(this, "Hash Calculated");
                return cachedHash;
            }
            ulong hash = ComputeHashValue(path);
            if (cacheKey != null) _hashCache[cacheKey] = hash;
            OnProgressReport?.Invoke(this, "Hash Calculated");
            return hash;
        }

        private static ulong ComputeHashValue(string path)
        {
            string md5 = LtcUtility.GetMD5HashFromFile(path);
            if (string.IsNullOrEmpty(md5)) return (ulong)path.GetHashCode();

            if (md5.Length >= 16) {
                if (ulong.TryParse(md5.Substring(0, 16), System.Globalization.NumberStyles.HexNumber, null, out ulong result)) return result;
            }
            return (ulong)md5.GetHashCode();
        }
        public void BatchTextureSet(TextureSet parent, TextureSet child)
        {
            OnProgressReport?.Invoke(this, "UV Transfer Batching " + parent.TextureSetName);
            if (!string.IsNullOrEmpty(child.FinalBase))
            {
                // Create a hash algorithm
                var hash = CreateHash(parent.FinalBase);

                if (!FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(child.FinalBase) || !parent.Hashes.ContainsKey(child.FinalBase) || hash != parent.Hashes[child.FinalBase])
                {
                    OnProgressReport?.Invoke(this, "Queue For UV Transfer");
                    AddToXnormalPool(parent, child, XNormalTextureType.Base);
                    if (_finalizeResults)
                    {
                        parent.Hashes[child.FinalBase] = hash;
                    }
                }
            }
            if (!string.IsNullOrEmpty(child.FinalNormal))
            {
                // Create a hash algorithm
                var hash = CreateHash(parent.FinalNormal);

                if (!FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(child.FinalNormal) || !parent.Hashes.ContainsKey(child.FinalNormal) || hash != parent.Hashes[child.FinalNormal])
                {
                    OnProgressReport?.Invoke(this, "Queue For UV Transfer");
                    AddToXnormalPool(parent, child, XNormalTextureType.Normal);
                    if (_finalizeResults)
                    {
                        parent.Hashes[child.FinalNormal] = hash;
                    }
                }
            }
            if (!string.IsNullOrEmpty(child.FinalMask))
            {
                // Create a hash algorithm
                var hash = CreateHash(parent.FinalMask);

                if (!FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(child.FinalMask) || !parent.Hashes.ContainsKey(child.FinalMask) || hash != parent.Hashes[child.FinalMask])
                {
                    OnProgressReport?.Invoke(this, "Queue For UV Transfer");
                    AddToXnormalPool(parent, child, XNormalTextureType.Mask);
                    if (_finalizeResults)
                    {
                        parent.Hashes[child.FinalMask] = hash;
                    }
                }
            }
            if (!string.IsNullOrEmpty(child.FinalGlow))
            {
                // Create a hash algorithm
                var hash = CreateHash(parent.FinalGlow);

                if (!FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(child.FinalGlow) || !parent.Hashes.ContainsKey(child.FinalGlow) || hash != parent.Hashes[child.FinalGlow])
                {
                    OnProgressReport?.Invoke(this, "Queue For UV Transfer");
                    AddToXnormalPool(parent, child, XNormalTextureType.Glow);
                    if (_finalizeResults)
                    {
                        parent.Hashes[child.FinalGlow] = hash;
                    }
                }
            }
        }
        public enum XNormalTextureType
        {
            Base, Normal, Mask, Glow
        }
        public void AddToXnormalPool(TextureSet parent, TextureSet child, XNormalTextureType xNormalTextureType)
        {
            string parentTexturePath = "";
            string childTexturePath = "";
            string internalPath = "";
            switch (xNormalTextureType)
            {
                case XNormalTextureType.Base:
                    parentTexturePath = parent.FinalBase;
                    childTexturePath = child.FinalBase;
                    internalPath = parent.InternalBasePath;
                    break;
                case XNormalTextureType.Normal:
                    parentTexturePath = parent.FinalNormal;
                    childTexturePath = child.FinalNormal;
                    internalPath = parent.InternalNormalPath;
                    break;
                case XNormalTextureType.Mask:
                    parentTexturePath = parent.FinalMask;
                    childTexturePath = child.FinalMask;
                    internalPath = parent.InternalMaskPath;
                    break;
                case XNormalTextureType.Glow:
                    parentTexturePath = parent.FinalGlow;
                    childTexturePath = child.FinalGlow;
                    internalPath = parent.InternalNormalPath;
                    break;
            }

            if (!_xnormalCache.ContainsKey(childTexturePath))
            {
                string baseTextureAlpha = ImageManipulation.ReplaceExtension(
                ImageManipulation.AddSuffix(parentTexturePath, "_alpha"), ".png");
                string baseTextureRGB = ImageManipulation.ReplaceExtension(
                ImageManipulation.AddSuffix(parentTexturePath, "_rgb"), ".png");
                if (_finalizeResults || !FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(childTexturePath.Replace("baseTexBaked", "rgb_baseTexBaked"))
                    || !FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(childTexturePath.Replace("baseTexBaked", "alpha_baseTexBaked")))
                {
                    if (childTexturePath.Contains("baseTexBaked"))
                    {
                        _xnormalCache.TryAdd(childTexturePath, childTexturePath);
                        Bitmap baseTexture = ResolveBitmapScaled(parentTexturePath);
                        if (Directory.Exists(Path.GetDirectoryName(baseTextureAlpha))
                            && Directory.Exists(Path.GetDirectoryName(baseTextureRGB)) || childTexturePath.StartsWith(@"memory:\"))
                        {
                            string childAlpha = childTexturePath.Replace("baseTexBaked", "alpha");
                            string childRGB = childTexturePath.Replace("baseTexBaked", "rgb");

                            bool useLegacy = true;
                            if (_finalizeResults && UseFastUVTransfer)
                            {
                                if (FastUVTransfer.GenerateBasedOnSourceBody(internalPath, parentTexturePath, childTexturePath))
                                {
                                    useLegacy = false;
                                }
                            }

                            if (useLegacy)
                            {
                                // Legacy XNormal path: requires RGB and Alpha to be split for precision baking.
                                TexIO.SaveBitmap(ImageManipulation.ExtractTransparency(baseTexture), baseTextureAlpha);
                                TexIO.SaveBitmap(ImageManipulation.ExtractRGB(baseTexture), baseTextureRGB);
                                if (_finalizeResults)
                                {
                                    _xnormal.AddToBatch(internalPath, baseTextureAlpha, childAlpha, false);
                                    _xnormal.AddToBatch(internalPath, baseTextureRGB, childRGB, xNormalTextureType == XNormalTextureType.Normal);
                                }
                                else
                                {
                                    if (!FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(ImageManipulation.AddSuffix(childTexturePath, "_baseTexBaked")))
                                    {
                                        if (!FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(childAlpha))
                                        {
                                            new Bitmap(1024, 1024).Save(ImageManipulation.AddSuffix(childAlpha, "_baseTexBaked"), ImageFormat.Png);
                                        }
                                        if (!FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(childRGB))
                                        {
                                            new Bitmap(1024, 1024).Save(ImageManipulation.AddSuffix(childRGB, "_baseTexBaked"), ImageFormat.Png);
                                        }
                                    }
                                }
                            }
                        }
                        else
                        {
                            //MessageBox.Show("Something has gone terribly wrong. " + parent.Base + "is missing");
                        }
                    }
                }
            }
        }
        private static void EnqueueSetLayers(TextureSet set) {
            FFXIVLooseTextureCompiler.ImageProcessing.DecodePrefetcher.Enqueue(set.Base);
            foreach (string overlay in set.BaseOverlays) FFXIVLooseTextureCompiler.ImageProcessing.DecodePrefetcher.Enqueue(overlay);
            FFXIVLooseTextureCompiler.ImageProcessing.DecodePrefetcher.Enqueue(set.Normal);
            foreach (string overlay in set.NormalOverlays) FFXIVLooseTextureCompiler.ImageProcessing.DecodePrefetcher.Enqueue(overlay);
            FFXIVLooseTextureCompiler.ImageProcessing.DecodePrefetcher.Enqueue(set.Mask);
            foreach (string overlay in set.MaskOverlays) FFXIVLooseTextureCompiler.ImageProcessing.DecodePrefetcher.Enqueue(overlay);
            FFXIVLooseTextureCompiler.ImageProcessing.DecodePrefetcher.Enqueue(set.Glow);
            foreach (string overlay in set.GlowOverlays) FFXIVLooseTextureCompiler.ImageProcessing.DecodePrefetcher.Enqueue(overlay);
        }

        public List<Group> Export(List<TextureSet> textureSetList, Dictionary<string, int> groupOptionTypes,
            string modPath, int generationType, bool generateNormals,
            bool generateMulti, bool useXNormal, string xNormalPathOverride = "")
        {
            List<Group> outputGroups = new List<Group>();
            Dictionary<string, List<TextureSet>> groups = new Dictionary<string, List<TextureSet>>();
            try
            {
                System.Diagnostics.Stopwatch exportTimer = System.Diagnostics.Stopwatch.StartNew();
                System.Text.StringBuilder benchLog = new System.Text.StringBuilder();
                benchLog.AppendLine("--- Export Benchmark Start ---");

                int i = 0;
                _fileCount = 0;
                _finalizeResults = useXNormal;
                if (_normalCache != null) { foreach (var item in _normalCache.Values) item?.Dispose(); _normalCache.Clear(); }
                if (_maskCache != null) { foreach (var item in _maskCache.Values) item?.Dispose(); _maskCache.Clear(); }
                if (_glowCache != null) { foreach (var item in _glowCache.Values) item?.Dispose(); _glowCache.Clear(); }
                _normalOrder.Clear();
                _maskOrder.Clear();
                _glowOrder.Clear();
                _mtrlCache?.Clear();

                _xnormalCache?.Clear();
                _redirectionCache?.Clear();
                _normalCache = new ConcurrentDictionary<string, Bitmap>();
                _maskCache = new ConcurrentDictionary<string, Bitmap>();
                _glowCache = new ConcurrentDictionary<string, Bitmap>();
                _xnormalCache = new ConcurrentDictionary<string, string>();
                _redirectionCache = new ConcurrentDictionary<string, TextureSet>();
                _mtrlCache = new ConcurrentDictionary<string, TextureSet>();
                _xnormal = new XNormal();
                _xnormal.XNormalPathOverride = xNormalPathOverride;
                _xnormal.BasePathOverride = _basePath;
                _generateNormals = generateNormals;
                _generateMulti = generateMulti;
                _exportCompletion = 0;
                _exportMax = 0;
                _targetedOutputPaths.Clear();
                _exportMax = (textureSetList.Count * 4) + textureSetList.Count;
                Dictionary<string, string> alreadyCalculatedBases = new Dictionary<string, string>();
                Dictionary<string, string> alreadyCalculatedNormals = new Dictionary<string, string>();
                Dictionary<string, string> alreadyCalculatedMasks = new Dictionary<string, string>();
                Dictionary<string, string> alreadyCalculatedGlows = new Dictionary<string, string>();
                OnProgressReport?.Invoke(this, "Preparing Data");
                // Warm the decode cache for every layer path while the set loop starts.
                if (FFXIVLooseTextureCompiler.ImageProcessing.DecodeCache.Enabled) {
                    foreach (TextureSet prefetchSet in textureSetList) {
                        EnqueueSetLayers(prefetchSet);
                        foreach (TextureSet childSet in prefetchSet.ChildSets) EnqueueSetLayers(childSet);
                    }
                }
                foreach (TextureSet textureSet in textureSetList)
                {
                    OnProgressReport?.Invoke(this, "Merging Layers " + textureSet.TextureSetName);
                    string targetUV = ImageManipulation.IdentifyTargetUV(textureSet.InternalBasePath);

                    // Non-playable items (minions, etc.) — skip all UV conversion
                    if (textureSet.NotAPlayableItem)
                    {
                        targetUV = "";
                    }

                    if (!alreadyCalculatedBases.ContainsKey(textureSet.FinalBase) &&
                        (!string.IsNullOrEmpty(textureSet.Base) || textureSet.BaseOverlays.Count > 0))
                    {
                        List<string> images = new List<string>();
                        List<string> uvs = new List<string>();
                        List<System.Numerics.Vector4> tints = new List<System.Numerics.Vector4>();
                        List<int> blendModes = new List<int>();
                        images.Add(textureSet.Base);
                        tints.Add(textureSet.BaseTint);
                        blendModes.Add(textureSet.BaseBlendMode);
                        if (string.IsNullOrEmpty(textureSet.BaseUV))
                        {
                            if (ImageManipulation.HasTextIdentifiers(textureSet.Base))
                            {
                                uvs.Add(ImageManipulation.IdentifyUV(textureSet.Base));
                            }
                            else
                            {
                                uvs.Add("");
                            }
                        }
                        else if (textureSet.BaseUV.ToLower() == "none")
                        {
                            uvs.Add("");
                        }
                        else if (textureSet.BaseUV.ToLower() == "auto")
                        {
                            uvs.Add(ImageManipulation.IdentifyUV(textureSet.Base));
                        }
                        else
                        {
                            uvs.Add(textureSet.BaseUV);
                        }
                        for (int j = 0; j < textureSet.BaseOverlays.Count; j++)
                        {
                            images.Add(textureSet.BaseOverlays[j]);
                            tints.Add(j < textureSet.BaseOverlayTints.Count ? textureSet.BaseOverlayTints[j] : System.Numerics.Vector4.One);
                            blendModes.Add(j < textureSet.BaseOverlayBlendModes.Count ? textureSet.BaseOverlayBlendModes[j] : 0);
                            if (j < textureSet.BaseOverlayUVs.Count && !string.IsNullOrEmpty(textureSet.BaseOverlayUVs[j]))
                            {
                                if (textureSet.BaseOverlayUVs[j].ToLower() == "auto")
                                {
                                    uvs.Add(ImageManipulation.IdentifyUV(textureSet.BaseOverlays[j]));
                                }
                                else if (textureSet.BaseOverlayUVs[j].ToLower() == "none")
                                {
                                    uvs.Add("");
                                }
                                else
                                {
                                    uvs.Add(textureSet.BaseOverlayUVs[j]);
                                }
                            }
                            else
                            {
                                uvs.Add("");
                            }
                        }
                        textureSet.FinalBase = ImageManipulation.MergeImageLayers(images, uvs, targetUV, textureSet.FinalBase, ExportScale, tints, blendModes);
                        alreadyCalculatedBases[textureSet.FinalBase] = "";
                    }

                    if (!alreadyCalculatedNormals.ContainsKey(textureSet.FinalNormal) &&
                        (!string.IsNullOrEmpty(textureSet.Normal) || textureSet.NormalOverlays.Count > 0))
                    {
                        List<string> images = new List<string>();
                        List<string> uvs = new List<string>();
                        images.Add(textureSet.Normal);
                        if (string.IsNullOrEmpty(textureSet.NormalUV))
                        {
                            if (ImageManipulation.HasTextIdentifiers(textureSet.Normal))
                            {
                                uvs.Add(ImageManipulation.IdentifyUV(textureSet.Normal));
                            }
                            else
                            {
                                uvs.Add("");
                            }
                        }
                        else if (textureSet.NormalUV.ToLower() == "none")
                        {
                            uvs.Add("");
                        }
                        else if (textureSet.NormalUV.ToLower() == "auto")
                        {
                            uvs.Add(ImageManipulation.IdentifyUV(textureSet.Normal));
                        }
                        else
                        {
                            uvs.Add(textureSet.NormalUV);
                        }
                        for (int j = 0; j < textureSet.NormalOverlays.Count; j++)
                        {
                            images.Add(textureSet.NormalOverlays[j]);
                            if (j < textureSet.NormalOverlayUVs.Count && !string.IsNullOrEmpty(textureSet.NormalOverlayUVs[j]))
                            {
                                if (textureSet.NormalOverlayUVs[j].ToLower() == "auto")
                                {
                                    uvs.Add(ImageManipulation.IdentifyUV(textureSet.NormalOverlays[j]));
                                }
                                else if (textureSet.NormalOverlayUVs[j].ToLower() == "none")
                                {
                                    uvs.Add("");
                                }
                                else
                                {
                                    uvs.Add(textureSet.NormalOverlayUVs[j]);
                                }
                            }
                            else
                            {
                                uvs.Add("");
                            }
                        }
                        textureSet.FinalNormal = ImageManipulation.MergeImageLayers(images, uvs, targetUV, textureSet.FinalNormal, ExportScale);
                        alreadyCalculatedNormals[textureSet.FinalNormal] = "";
                    }

                    if (!alreadyCalculatedMasks.ContainsKey(textureSet.FinalMask) &&
                        (!string.IsNullOrEmpty(textureSet.Mask) || textureSet.MaskOverlays.Count > 0))
                    {
                        List<string> images = new List<string>();
                        List<string> uvs = new List<string>();
                        images.Add(textureSet.Mask);
                        if (string.IsNullOrEmpty(textureSet.MaskUV))
                        {
                            if (ImageManipulation.HasTextIdentifiers(textureSet.Mask))
                            {
                                uvs.Add(ImageManipulation.IdentifyUV(textureSet.Mask));
                            }
                            else
                            {
                                uvs.Add("");
                            }
                        }
                        else if (textureSet.MaskUV.ToLower() == "none")
                        {
                            uvs.Add("");
                        }
                        else if (textureSet.MaskUV.ToLower() == "auto")
                        {
                            uvs.Add(ImageManipulation.IdentifyUV(textureSet.Mask));
                        }
                        else
                        {
                            uvs.Add(textureSet.MaskUV);
                        }
                        for (int j = 0; j < textureSet.MaskOverlays.Count; j++)
                        {
                            images.Add(textureSet.MaskOverlays[j]);
                            if (j < textureSet.MaskOverlayUVs.Count && !string.IsNullOrEmpty(textureSet.MaskOverlayUVs[j]))
                            {
                                if (textureSet.MaskOverlayUVs[j].ToLower() == "auto")
                                {
                                    uvs.Add(ImageManipulation.IdentifyUV(textureSet.MaskOverlays[j]));
                                }
                                else if (textureSet.MaskOverlayUVs[j].ToLower() == "none")
                                {
                                    uvs.Add("");
                                }
                                else
                                {
                                    uvs.Add(textureSet.MaskOverlayUVs[j]);
                                }
                            }
                            else
                            {
                                uvs.Add("");
                            }
                        }
                        textureSet.FinalMask = ImageManipulation.MergeImageLayers(images, uvs, targetUV, textureSet.FinalMask, ExportScale);
                        alreadyCalculatedMasks[textureSet.FinalMask] = "";
                    }

                    if (!alreadyCalculatedGlows.ContainsKey(textureSet.FinalGlow) &&
                        (!string.IsNullOrEmpty(textureSet.Glow) || textureSet.GlowOverlays.Count > 0))
                    {
                        List<string> images = new List<string>();
                        List<string> uvs = new List<string>();
                        List<System.Numerics.Vector4> tints = new List<System.Numerics.Vector4>();
                        List<int> blendModes = new List<int>();
                        
                        string primaryGlowPath = !string.IsNullOrEmpty(textureSet.Glow) ? textureSet.Glow : (textureSet.GlowOverlays.Count > 0 ? textureSet.GlowOverlays[0] : "");
                        if (!string.IsNullOrEmpty(primaryGlowPath)) {
                            var dims = FFXIVLooseTextureCompiler.ImageProcessing.ComputeSharpLayering.GetDimensions(primaryGlowPath);
                            int width = dims.Width > 0 ? dims.Width : 4096;
                            int height = dims.Height > 0 ? dims.Height : 4096;
                            string memoryPath = $"memory:\\black_canvas_{width}x{height}";
                            if (!FFXIVLooseTextureCompiler.ImageProcessing.TexIO.VirtualFileSystem.ContainsKey(memoryPath)) {
                                using (Bitmap black = new Bitmap(width, height)) {
                                    using (Graphics g = Graphics.FromImage(black)) {
                                        g.Clear(System.Drawing.Color.Black);
                                    }
                                    FFXIVLooseTextureCompiler.ImageProcessing.TexIO.SaveMemoryBitmap(black, memoryPath);
                                }
                            }
                            images.Add(memoryPath);
                            uvs.Add("");
                            tints.Add(System.Numerics.Vector4.One);
                            blendModes.Add(0);
                        }

                        images.Add(textureSet.Glow);
                        tints.Add(textureSet.GlowTint);
                        blendModes.Add(textureSet.GlowBlendMode);
                        if (string.IsNullOrEmpty(textureSet.GlowUV))
                        {
                            if (ImageManipulation.HasTextIdentifiers(textureSet.Glow))
                            {
                                uvs.Add(ImageManipulation.IdentifyUV(textureSet.Glow));
                            }
                            else
                            {
                                uvs.Add("");
                            }
                        }
                        else if (textureSet.GlowUV.ToLower() == "none")
                        {
                            uvs.Add("");
                        }
                        else if (textureSet.GlowUV.ToLower() == "auto")
                        {
                            uvs.Add(ImageManipulation.IdentifyUV(textureSet.Glow));
                        }
                        else
                        {
                            uvs.Add(textureSet.GlowUV);
                        }
                        for (int j = 0; j < textureSet.GlowOverlays.Count; j++)
                        {
                            images.Add(textureSet.GlowOverlays[j]);
                            tints.Add(j < textureSet.GlowOverlayTints.Count ? textureSet.GlowOverlayTints[j] : System.Numerics.Vector4.One);
                            blendModes.Add(j < textureSet.GlowOverlayBlendModes.Count ? textureSet.GlowOverlayBlendModes[j] : 0);
                            if (j < textureSet.GlowOverlayUVs.Count && !string.IsNullOrEmpty(textureSet.GlowOverlayUVs[j]))
                            {
                                if (textureSet.GlowOverlayUVs[j].ToLower() == "auto")
                                {
                                    uvs.Add(ImageManipulation.IdentifyUV(textureSet.GlowOverlays[j]));
                                }
                                else if (textureSet.GlowOverlayUVs[j].ToLower() == "none")
                                {
                                    uvs.Add("");
                                }
                                else
                                {
                                    uvs.Add(textureSet.GlowOverlayUVs[j]);
                                }
                            }
                            else
                            {
                                uvs.Add("");
                            }
                        }
                        textureSet.FinalGlow = ImageManipulation.MergeImageLayers(images, uvs, targetUV, textureSet.FinalGlow, ExportScale, tints, blendModes);
                        alreadyCalculatedGlows[textureSet.FinalGlow] = "";
                    }

                    if (!groups.ContainsKey(textureSet.GroupName))
                    {
                        groups.Add(textureSet.GroupName, new List<TextureSet>() { textureSet });
                        foreach (TextureSet childSet in textureSet.ChildSets)
                        {
                            childSet.GroupName = textureSet.GroupName;
                            groups[textureSet.GroupName].Add(childSet);
                            BatchTextureSet(textureSet, childSet);
                            _exportMax += 4;
                        }
                    }
                    else
                    {
                        groups[textureSet.GroupName].Add(textureSet);
                        foreach (TextureSet childSet in textureSet.ChildSets)
                        {
                            childSet.GroupName = textureSet.GroupName;
                            groups[textureSet.GroupName].Add(childSet);
                            BatchTextureSet(textureSet, childSet);
                            _exportMax += 4;
                        }
                    }
                    OnProgressChange.Invoke(this, EventArgs.Empty);
                }
                if (_finalizeResults)
                {
                    if (OnLaunchedXnormal != null)
                    {
                        OnLaunchedXnormal.Invoke(this, EventArgs.Empty);
                    }
                    try
                    {
                        FastUVTransfer.ProcessBatches();
                    }
                    catch (Exception ex)
                    {
                        OnError?.Invoke(this, "FastUVTransfer failed: " + ex.Message);
                    }
                    try
                    {
                        _xnormal.ProcessBatches();
                    }
                    catch (Exception ex)
                    {
                        OnError?.Invoke(this, "XNormal failed: " + ex.Message);
                    }
                }
                if (OnStartedProcessing != null)
                {
                    OnStartedProcessing.Invoke(this, EventArgs.Empty);
                }
                OnProgressReport?.Invoke(this, "Export To Penumbra");
                foreach (List<TextureSet> textureSets in groups.Values)
                {
                    string groupName = textureSets[0].GroupName ?? "Unknown";
                    int choiceOption = (groupOptionTypes != null && groupOptionTypes.ContainsKey(groupName))
                    ? (groupOptionTypes[groupName] == 0
                    ? generationType : groupOptionTypes[groupName] - 1)
                    : generationType;
                    Group group = new Group(groupName.Replace(@"/", "-").Replace(@"\", "-"), "", 0,
                        (choiceOption == 2 && textureSets.Count > 1) ? "Single" : "Multi", 0);
                    Option option = null;
                    Option baseTextureOption = null;
                    Option normalOption = null;
                    Option maskOption = null;
                    Option materialOption = null;
                    bool alreadySetOption = false;
                    foreach (TextureSet textureSet in textureSets)
                    {
                        string textureSetHash = GetHashFromTextureSet(textureSet, choiceOption);
                        string familySlug = GetFamilySlug(textureSet);
                        PerfLog.Line($"tex-id {textureSet.TextureSetName} | id={textureSetHash.Substring(0, 8)} fam={familySlug} grp={textureSet.GroupName} | fb={textureSet.FinalBase} fn={textureSet.FinalNormal} fm={textureSet.FinalMask} fg={textureSet.FinalGlow} glow={textureSet.Glow} mat={textureSet.Material} | scale={ExportScale.ToString("R")} choice={choiceOption} gnorm={_generateNormals} gmulti={_generateMulti} bc7={ExportBc7} fastuv={UseFastUVTransfer} skinStr={SkinToneSuppressor.GlobalStrength.ToString("R")} | tints={textureSet.BaseOverlayTints.Count},{textureSet.GlowOverlayTints.Count} uvs=[{string.Join(",", textureSet.BaseOverlayUVs)}] blends=[{string.Join(",", textureSet.BaseOverlayBlendModes)}] skmasks=[{string.Join(",", textureSet.BaseOverlaySkinToneMasks)}] nUVs=[{string.Join(",", textureSet.NormalOverlayUVs)}] mUVs=[{string.Join(",", textureSet.MaskOverlayUVs)}] gUVs=[{string.Join(",", textureSet.GlowOverlayUVs)}] gBlends=[{string.Join(",", textureSet.GlowOverlayBlendModes)}] | bsSkin={textureSet.BaseSkinToneMask.ToString("R")} base={textureSet.Base} buv={textureSet.BaseUV} nmask={textureSet.NormalMask} ncorr={textureSet.NormalCorrection} nap={textureSet.NotAPlayableItem} invA={textureSet.InvertNormalAlpha} invG={textureSet.InvertNormalGeneration} ignG={textureSet.IgnoreNormalGeneration} ignM={textureSet.IgnoreMaskGeneration} | bk={(textureSet.BackupTexturePaths == null ? "null" : (textureSet.BackupTexturePaths.Base ?? "") + "/" + (textureSet.BackupTexturePaths.BaseSecondary ?? "") + "/" + (textureSet.BackupTexturePaths.Normal ?? "") + "/" + (textureSet.BackupTexturePaths.Mask ?? "") + "/" + textureSet.BackupTexturePaths.IsFace + "/" + textureSet.BackupTexturePaths.FillsMissingTextures)} | ip={textureSet.InternalBasePath},{textureSet.InternalNormalPath},{textureSet.InternalMaskPath},{textureSet.InternalMaterialPath}");
                        string baseTextureDiskPath = "";
                        string normalDiskPath = "";
                        string maskDiskPath = "";
                        string materialDiskPath = "";
                        bool baseSkip = false;
                        bool normalSkip = false;
                        bool maskSkip = false;
                        if (_redirectionCache.ContainsKey(textureSetHash))
                        {
                            TextureSet cachedSet = _redirectionCache[textureSetHash];
                            baseTextureDiskPath = GetDiskPath(cachedSet.InternalBasePath, modPath, familySlug, "base", textureSetHash);
                            normalDiskPath = GetDiskPath(cachedSet.InternalNormalPath, modPath, familySlug, "norm", textureSetHash);
                            maskDiskPath = GetDiskPath(cachedSet.InternalMaskPath, modPath, familySlug, "mask", textureSetHash);
                            materialDiskPath = GetDiskPath(cachedSet.InternalMaterialPath, modPath, familySlug, "mtrl", GetMaterialId(cachedSet, textureSetHash));
                            baseSkip = true;
                            normalSkip = true;
                            maskSkip = true;
                        }
                        else
                        {
                            baseTextureDiskPath = GetDiskPath(textureSet.InternalBasePath, modPath, familySlug, "base", textureSetHash);
                            normalDiskPath = GetDiskPath(textureSet.InternalNormalPath, modPath, familySlug, "norm", textureSetHash);
                            maskDiskPath = GetDiskPath(textureSet.InternalMaskPath, modPath, familySlug, "mask", textureSetHash);
                            materialDiskPath = GetDiskPath(textureSet.InternalMaterialPath, modPath, familySlug, "mtrl", GetMaterialId(textureSet, textureSetHash));
                            _redirectionCache.TryAdd(textureSetHash, textureSet);
                            // Any output that already matches this identity is reused instead of re-encoded.
                            baseSkip = File.Exists(baseTextureDiskPath);
                            normalSkip = File.Exists(normalDiskPath);
                            maskSkip = File.Exists(maskDiskPath);
                            if (baseSkip || normalSkip || maskSkip) PerfLog.Line($"tex-skip reuse prior outputs for {textureSet.TextureSetName}");
                        }
                        foreach (string targetedPath in new[] { baseTextureDiskPath, normalDiskPath, maskDiskPath, materialDiskPath })
                        {
                            if (!string.IsNullOrEmpty(targetedPath)) _targetedOutputPaths.Add(targetedPath);
                        }
                        switch (choiceOption)
                        {
                            case 0:
                                if (!string.IsNullOrEmpty(textureSet.FinalBase) && !string.IsNullOrEmpty(textureSet.InternalBasePath))
                                {
                                    System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                                    bool result = BaseLogic(textureSet, baseTextureDiskPath, baseSkip);
                                    sw.Stop();
                                    benchLog.AppendLine($"  [TextureSet: {textureSet.TextureSetName}] BaseLogic: {sw.ElapsedMilliseconds}ms");
                                    if (result)
                                    {
                                        AddDetailedGroupOption(textureSet.InternalBasePath,
                                            baseTextureDiskPath.Replace(modPath + "\\", null), "Base", "", textureSet,
                                            textureSets, group, baseTextureOption, out baseTextureOption);
                                    }
                                    else
                                    {
                                        OnProgressChange.Invoke(this, EventArgs.Empty);
                                    }
                                }
                                else
                                {
                                    OnProgressChange.Invoke(this, EventArgs.Empty);
                                }
                                if (!string.IsNullOrEmpty(textureSet.InternalNormalPath))
                                {
                                    System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                                    bool result = NormalLogic(textureSet, normalDiskPath, normalSkip);
                                    sw.Stop();
                                    benchLog.AppendLine($"  [TextureSet: {textureSet.TextureSetName}] NormalLogic: {sw.ElapsedMilliseconds}ms");
                                    if (result)
                                    {
                                        AddDetailedGroupOption(textureSet.InternalNormalPath,
                                            normalDiskPath.Replace(modPath + "\\", null), "Normal", "", textureSet,
                                            textureSets, group, normalOption, out normalOption);
                                    }
                                    else
                                    {
                                        OnProgressChange.Invoke(this, EventArgs.Empty);
                                    }
                                }
                                else
                                {
                                    OnProgressChange.Invoke(this, EventArgs.Empty);
                                }
                                if (!string.IsNullOrEmpty(textureSet.InternalMaskPath))
                                {
                                    System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                                    bool result = MaskLogic(textureSet, maskDiskPath, maskSkip);
                                    sw.Stop();
                                    benchLog.AppendLine($"  [TextureSet: {textureSet.TextureSetName}] MaskLogic: {sw.ElapsedMilliseconds}ms");
                                    if (result)
                                    {
                                        AddDetailedGroupOption(textureSet.InternalMaskPath,
                                            maskDiskPath.Replace(modPath + "\\", null), "Mask", "", textureSet,
                                            textureSets, group, maskOption, out maskOption);
                                    }
                                    else
                                    {
                                        OnProgressChange.Invoke(this, EventArgs.Empty);
                                    }
                                }
                                else
                                {
                                    OnProgressChange.Invoke(this, EventArgs.Empty);
                                }
                                if ((!string.IsNullOrEmpty(textureSet.Material) || !string.IsNullOrEmpty(textureSet.Glow))
                                    && !string.IsNullOrEmpty(textureSet.InternalMaterialPath))
                                {
                                    System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                                    bool result = MaterialLogic(textureSet, materialDiskPath, File.Exists(materialDiskPath));
                                    sw.Stop();
                                    benchLog.AppendLine($"  [TextureSet: {textureSet.TextureSetName}] MaterialLogic: {sw.ElapsedMilliseconds}ms");
                                    if (result)
                                    {
                                        AddDetailedGroupOption(textureSet.InternalMaterialPath,
                                            materialDiskPath.Replace(modPath + "\\", null), "Material", "", textureSet,
                                            textureSets, group, materialOption, out materialOption);
                                    }
                                    else
                                    {
                                        OnProgressChange.Invoke(this, EventArgs.Empty);
                                    }
                                }
                                else
                                {
                                    OnProgressChange.Invoke(this, EventArgs.Empty);
                                }
                                break;
                            case 1:
                            case 2:
                            case 3:
                                if ((!textureSet.IsChildSet && choiceOption != 3) || (choiceOption == 3 && !alreadySetOption))
                                {
                                    if (!string.IsNullOrEmpty(textureSet.FinalBase) ||
                                        !string.IsNullOrEmpty(textureSet.FinalNormal) ||
                                        !string.IsNullOrEmpty(textureSet.FinalMask) ||
                                        !string.IsNullOrEmpty(textureSet.Glow) ||
                                        !string.IsNullOrEmpty(textureSet.Material))
                                    {
                                        if (group.Options.Count == 0 || !alreadySetOption)
                                        {
                                            string textureSetName = textureSet.TextureSetName ?? "Unknown";
                                            string optionName = textureSetName == textureSet.GroupName || choiceOption == 3 ? "Enable"
                                            : textureSetName + (textureSet.ChildSets != null && textureSet.ChildSets.Count > 0 ? " (Universal)" : "");
                                            option = new Option(optionName, 0);
                                            group.Options.Add(option);
                                            alreadySetOption = true;
                                        }
                                    }
                                }
                                if (!string.IsNullOrEmpty(textureSet.FinalBase) && !string.IsNullOrEmpty(textureSet.InternalBasePath))
                                {
                                    System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                                    bool result = BaseLogic(textureSet, baseTextureDiskPath, baseSkip);
                                    sw.Stop();
                                    benchLog.AppendLine($"  [TextureSet: {textureSet.TextureSetName}] BaseLogic: {sw.ElapsedMilliseconds}ms");
                                    if (result)
                                    {
                                        if (option == null)
                                        {
                                            option = new Option(textureSet.TextureSetName ?? "Unknown", 0);
                                            group.Options.Add(option);
                                        }
                                        option.Files[textureSet.InternalBasePath] =
                                           baseTextureDiskPath.Replace(modPath + "\\", null);
                                    }
                                    else
                                    {
                                        OnProgressChange.Invoke(this, EventArgs.Empty);
                                    }
                                }
                                else
                                {
                                    OnProgressChange.Invoke(this, EventArgs.Empty);
                                }
                                if (!string.IsNullOrEmpty(textureSet.InternalNormalPath))
                                {
                                    System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                                    bool result = NormalLogic(textureSet, normalDiskPath, normalSkip);
                                    sw.Stop();
                                    benchLog.AppendLine($"  [TextureSet: {textureSet.TextureSetName}] NormalLogic: {sw.ElapsedMilliseconds}ms");
                                    if (result)
                                    {
                                        if (option == null)
                                        {
                                            option = new Option(textureSet.TextureSetName ?? "Unknown", 0);
                                            group.Options.Add(option);
                                        }
                                        option.Files[textureSet.InternalNormalPath] =
                                            normalDiskPath.Replace(modPath + "\\", null);
                                    }
                                    else
                                    {
                                        OnProgressChange.Invoke(this, EventArgs.Empty);
                                    }
                                }
                                else
                                {
                                    OnProgressChange.Invoke(this, EventArgs.Empty);
                                }
                                if (!string.IsNullOrEmpty(textureSet.InternalMaskPath))
                                {
                                    System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                                    bool result = MaskLogic(textureSet, maskDiskPath, maskSkip);
                                    sw.Stop();
                                    benchLog.AppendLine($"  [TextureSet: {textureSet.TextureSetName}] MaskLogic: {sw.ElapsedMilliseconds}ms");
                                    if (result)
                                    {
                                        if (option == null)
                                        {
                                            option = new Option(textureSet.TextureSetName ?? "Unknown", 0);
                                            group.Options.Add(option);
                                        }
                                        option.Files[textureSet.InternalMaskPath] =
                                           maskDiskPath.Replace(modPath + "\\", null);
                                    }
                                    else
                                    {
                                        OnProgressChange.Invoke(this, EventArgs.Empty);
                                    }
                                }
                                else
                                {
                                    OnProgressChange.Invoke(this, EventArgs.Empty);
                                }
                                if ((!string.IsNullOrEmpty(textureSet.Material) || !string.IsNullOrEmpty(textureSet.Glow))
                                    && !string.IsNullOrEmpty(textureSet.InternalMaterialPath))
                                {
                                    System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                                    Trace.WriteLine($"[Glow Debug] Export: calling MaterialLogic. Material='{textureSet.Material}', Glow='{textureSet.Glow}', InternalMtrlPath='{textureSet.InternalMaterialPath}', materialDiskPath='{materialDiskPath}', BasePath='{BasePath}'");
                                    bool result = MaterialLogic(textureSet, materialDiskPath, File.Exists(materialDiskPath));
                                    sw.Stop();
                                    benchLog.AppendLine($"  [TextureSet: {textureSet.TextureSetName}] MaterialLogic: {sw.ElapsedMilliseconds}ms");
                                    if (result)
                                    {
                                        if (option == null)
                                        {
                                            option = new Option(textureSet.TextureSetName ?? "Unknown", 0);
                                            group.Options.Add(option);
                                        }
                                        option.Files[textureSet.InternalMaterialPath] =
                                           materialDiskPath.Replace(modPath + "\\", null);
                                        Trace.WriteLine($"[Glow Debug] Export: MaterialLogic succeeded, added to option files: '{textureSet.InternalMaterialPath}' -> '{materialDiskPath.Replace(modPath + "\\", null)}'");
                                    }
                                    else
                                    {
                                        Trace.WriteLine("[Glow Debug] Export: MaterialLogic returned false");
                                        OnProgressChange.Invoke(this, EventArgs.Empty);
                                    }
                                }
                                else
                                {
                                    Trace.WriteLine($"[Glow Debug] Export: skipping MaterialLogic. Material='{textureSet.Material}', Glow='{textureSet.Glow}', InternalMtrlPath='{textureSet.InternalMaterialPath}'");
                                    OnProgressChange.Invoke(this, EventArgs.Empty);
                                }
                                break;
                        }
                    }
                    if (group.Options.Count > 0)
                    {
                        outputGroups.AddRange(ExportGroup(group));
                    }
                }
                while (_exportCompletion < _exportMax)
                {
                    Thread.Sleep(10);
                }
                // Trim the memory filesystem once the export completes so RAM drops early.
                TexIO.VirtualFileSystem.TrimAfterExport();

                while (_asyncBenchLog.TryDequeue(out string asyncLog)) {
                    benchLog.AppendLine(asyncLog);
                }

                exportTimer.Stop();
                benchLog.AppendLine($"--- Export Benchmark End ---");
                benchLog.AppendLine($"Total Export Time: {exportTimer.ElapsedMilliseconds}ms");
                try {
                    File.AppendAllText(Path.Combine(Path.GetTempPath(), "Export_Benchmark.txt"), benchLog.ToString());
                } catch { }
                return outputGroups;
            }
            catch (Exception e)
            {
                OnError?.Invoke(this, e.ToString());
                return outputGroups;
            }
        }

        private string GetDiskPath(string internalPath, string modPath, string familySlug, string role, string id)
        {
            // Output name carries the family slug, role and content hash but never the race-specific basename.
            if (string.IsNullOrEmpty(internalPath)) return "";
            string extension = Path.GetExtension(internalPath);
            string prefix = string.IsNullOrEmpty(familySlug) ? role : familySlug + "_" + role;
            return Path.Combine(modPath, @"do_not_edit\textures\" + AppendIdentifier(prefix + "_" + id + extension));
        }

        // Stable identity hash so unchanged sets keep one filename and skip redundant re-encoding.
        public string GetHashFromTextureSet(TextureSet textureSet, int choiceOption)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append(textureSet.FinalBase ?? "").Append('|');
            sb.Append(textureSet.FinalNormal ?? "").Append('|');
            sb.Append(textureSet.FinalMask ?? "").Append('|');
            sb.Append(textureSet.FinalGlow ?? "").Append('|');
            sb.Append(textureSet.Glow ?? "").Append('|');
            sb.Append(textureSet.Material ?? "").Append('|');
            // Group name and internal paths are excluded so race-swapped bodies of one family share a content identity.
            sb.Append(textureSet.Base ?? "").Append('|');
            sb.Append(textureSet.BaseUV ?? "").Append('|');
            sb.Append(textureSet.NormalMask ?? "").Append('|');
            sb.Append(textureSet.NormalCorrection ?? "").Append('|');
            if (textureSet.BackupTexturePaths != null)
            {
                sb.Append(textureSet.BackupTexturePaths.Base ?? "").Append('|');
                sb.Append(textureSet.BackupTexturePaths.BaseSecondary ?? "").Append('|');
                sb.Append(textureSet.BackupTexturePaths.Normal ?? "").Append('|');
                sb.Append(textureSet.BackupTexturePaths.Mask ?? "").Append('|');
                sb.Append(textureSet.BackupTexturePaths.IsFace).Append('|');
                sb.Append(textureSet.BackupTexturePaths.FillsMissingTextures).Append('|');
            }
            else
            {
                sb.Append("null|");
            }
            sb.Append(textureSet.InvertNormalAlpha).Append('|');
            sb.Append(textureSet.InvertNormalGeneration).Append('|');
            sb.Append(textureSet.IgnoreNormalGeneration).Append('|');
            sb.Append(textureSet.IgnoreMaskGeneration).Append('|');
            sb.Append(textureSet.NotAPlayableItem).Append('|');
            sb.Append(textureSet.BaseSkinToneMask.ToString("R")).Append('|');
            foreach (string uv in textureSet.BaseOverlayUVs) sb.Append(uv ?? "").Append(',');
            sb.Append('|');
            foreach (System.Numerics.Vector4 tint in textureSet.BaseOverlayTints) sb.Append(tint.X.ToString("R")).Append(',').Append(tint.Y.ToString("R")).Append(',').Append(tint.Z.ToString("R")).Append(',').Append(tint.W.ToString("R")).Append(';');
            sb.Append('|');
            foreach (int blend in textureSet.BaseOverlayBlendModes) sb.Append(blend).Append(',');
            sb.Append('|');
            foreach (float mask in textureSet.BaseOverlaySkinToneMasks) sb.Append(mask.ToString("R")).Append(',');
            sb.Append('|');
            foreach (string uv in textureSet.NormalOverlayUVs) sb.Append(uv ?? "").Append(',');
            sb.Append('|');
            foreach (string uv in textureSet.MaskOverlayUVs) sb.Append(uv ?? "").Append(',');
            sb.Append('|');
            foreach (string uv in textureSet.GlowOverlayUVs) sb.Append(uv ?? "").Append(',');
            sb.Append('|');
            foreach (System.Numerics.Vector4 tint in textureSet.GlowOverlayTints) sb.Append(tint.X.ToString("R")).Append(',').Append(tint.Y.ToString("R")).Append(',').Append(tint.Z.ToString("R")).Append(',').Append(tint.W.ToString("R")).Append(';');
            sb.Append('|');
            foreach (int blend in textureSet.GlowOverlayBlendModes) sb.Append(blend).Append(',');
            sb.Append('|');
            sb.Append(ExportScale.ToString("R")).Append('|');
            sb.Append(_generateNormals).Append('|');
            sb.Append(_generateMulti).Append('|');
            sb.Append(ExportBc7).Append('|');
            sb.Append(UseFastUVTransfer).Append('|');
            sb.Append(SkinToneSuppressor.GlobalStrength.ToString("R")).Append('|');
            sb.Append(choiceOption);
            return LooseTextureCompilerCore.LtcUtility.CreateMD5(sb.ToString());
        }

        // The family slug classifies the set from its internal paths so output names stay race agnostic.
        public static string GetFamilySlug(TextureSet textureSet)
        {
            string keyword = DetectFamilyKeyword(textureSet?.InternalBasePath)
                ?? DetectFamilyKeyword(textureSet?.InternalNormalPath)
                ?? DetectFamilyKeyword(textureSet?.InternalMaskPath)
                ?? DetectFamilyKeyword(textureSet?.InternalMaterialPath);
            return keyword ?? "gen2";
        }

        private static string DetectFamilyKeyword(string internalPath)
        {
            if (string.IsNullOrEmpty(internalPath)) return null;
            return PainterUvBridge.DetectFamilyKeywordFromPath(internalPath.ToLowerInvariant());
        }

        // The generated .mtrl embeds internal texture paths so material identity stays race specific.
        public static string GetMaterialId(TextureSet textureSet, string textureSetHash)
        {
            return LooseTextureCompilerCore.LtcUtility.CreateMD5(
                (textureSet.InternalMaterialPath ?? "") + "|" +
                (textureSet.InternalBasePath ?? "") + "|" +
                (textureSet.InternalNormalPath ?? "") + "|" +
                (textureSet.InternalMaskPath ?? "") + "|" +
                textureSetHash);
        }

        public string RedirectToDisk(string path)
        {
            return @"do_not_edit\textures\" + Path.GetFileName(path.Replace("/", @"\"));
        }
        public void AddDetailedGroupOption(string path, string diskPath, string name, string alternateName,
            TextureSet textureSet, List<TextureSet> textureSets, Group group, Option inputOption, out Option outputOption)
        {
            if (!textureSet.IsChildSet)
            {
                outputOption = new Option((textureSets.Count > 1 ? textureSet.TextureSetName + " " : "")
                + name + (textureSet.ChildSets.Count > 0 ? " (Universal)" : ""), 0);
                group.Options.Add(outputOption);
            }
            else
            {
                if (inputOption != null)
                {
                    outputOption = inputOption;
                }
                else
                {
                    outputOption = new Option((textureSets.Count > 1 ? textureSet.TextureSetName + " " : "")
                    + name, 0);
                    group.Options.Add(outputOption);
                }
            }
            if (!outputOption.Files.ContainsKey(path))
            {
                outputOption.Files.Add(path, diskPath);
            }
            else
            {
                outputOption.Files[path] = diskPath;
            }
        }
        private bool MaskLogic(TextureSet textureSet, string maskDiskPath, bool skipTexExport)
        {
            bool outputGenerated = false;
            // Non-playable items: skip all mask processing, straight pass-through.
            if (textureSet.NotAPlayableItem)
            {
                bool minionMask = !string.IsNullOrEmpty(textureSet.FinalMask);
                if (minionMask && !skipTexExport)
                {
                    Task.Run(() => ExportTex(textureSet.FinalMask, maskDiskPath, ExportType.DontManipulate));
                }
                if (skipTexExport && minionMask)
                {
                    OnProgressChange?.Invoke(this, EventArgs.Empty);
                }
                return minionMask;
            }
            if (!string.IsNullOrEmpty(textureSet.FinalMask) && !string.IsNullOrEmpty(textureSet.InternalMaskPath))
            {
                if (!string.IsNullOrEmpty(textureSet.FinalBase) && !textureSet.InternalMaskPath.Contains("/eye/") && string.IsNullOrEmpty(textureSet.BackupTexturePaths.Mask)
                    && (textureSet.InternalMaskPath.Contains("obj/face") || textureSet.InternalMaskPath.Contains("obj/body")))
                {
                    if (!skipTexExport)
                    {
                        string maskUnderlay = (textureSet.BackupTexturePaths != null) ? (textureSet.BackupTexturePaths.Mask ?? "") : "";
                        Task.Run(() => ExportTex(textureSet.FinalMask, maskDiskPath, ExportType.DTMask, "", textureSet.FinalBase, maskUnderlay));
                    }
                }
                else if (textureSet.InternalMaskPath.Contains("etc_") || textureSet.InternalMaskPath.Contains("hair"))
                {
                    if (!skipTexExport)
                    {
                        Task.Run(() => ExportTex(textureSet.FinalMask, maskDiskPath, ExportType.DontManipulate));
                    }
                }
                else
                {
                    if (!skipTexExport)
                    {
                        string maskUnderlay = (textureSet.BackupTexturePaths != null) ? (textureSet.BackupTexturePaths.Mask ?? "") : "";
                        Task.Run(() => ExportTex(textureSet.FinalMask, maskDiskPath, ExportType.None, "", "", maskUnderlay));
                    }
                }
                outputGenerated = true;
            }
            else if (!string.IsNullOrEmpty(textureSet.FinalBase) && !string.IsNullOrEmpty(textureSet.InternalMaskPath)
                      && _generateMulti && !(textureSet.InternalMaskPath.ToLower().Contains("iri")))
            {
                if (!textureSet.IgnoreMaskGeneration)
                {
                    if (!skipTexExport)
                    {
                        Task.Run(() => ExportTex(textureSet.FinalBase, maskDiskPath, ExportType.Mask, "",
                        textureSet.FinalBase, textureSet.BackupTexturePaths != null ? textureSet.BackupTexturePaths.Base : ""));
                    }
                    outputGenerated = true;
                }
            }
            if (skipTexExport && outputGenerated)
            {
                OnProgressChange?.Invoke(this, EventArgs.Empty);
            }
            return outputGenerated;
        }
        private bool MaterialLogic(TextureSet textureSet, string materialDiskPath, bool skipMaterialExport)
        {
            bool outputGenerated = false;
            if ((!string.IsNullOrEmpty(textureSet.Material)
                && !string.IsNullOrEmpty(textureSet.InternalMaterialPath))
                || !string.IsNullOrEmpty(textureSet.FinalGlow))
            {
                if (!skipMaterialExport)
                {
                    if (!_mtrlCache.ContainsKey(materialDiskPath))
                    {
                        _mtrlCache[materialDiskPath] = textureSet;
                        Task.Run(() =>
                        {
                            try
                            {
                                Directory.CreateDirectory(Path.GetDirectoryName(materialDiskPath));
                                string value = !string.IsNullOrEmpty(textureSet.Material) ?
                                textureSet.Material :
                                Path.Combine((!string.IsNullOrEmpty(BasePath) ? BasePath :
                                GlobalPathStorage.OriginalBaseDirectory),
                                textureSet.InternalBasePath.Contains("eye") ?
                                @"res\materials\eye_glow.mtrl"
                                : @"res\materials\skin_glow.mtrl");

                                Trace.WriteLine($"[Glow Debug] MaterialLogic: donor mtrl path = '{value}', exists = {FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(value)}");
                                if (!FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(value))
                                {
                                    OnError?.Invoke(this, $"[Glow] Donor material file not found: {value}");
                                    OnProgressChange?.Invoke(this, EventArgs.Empty);
                                    return;
                                }

                                // Read donor .mtrl file
                                var data = File.ReadAllBytes(value);
                                MtrlFile mtrlFile = new MtrlFile(data);
                                int index = 0;

                                // Set texture paths on material.
                                if (!string.IsNullOrEmpty(textureSet.InternalBasePath))
                                {
                                    mtrlFile.Textures[index++].Path = textureSet.InternalBasePath;
                                }
                                mtrlFile.Textures[index++].Path = textureSet.InternalNormalPath;
                                mtrlFile.Textures[index++].Path = textureSet.InternalMaskPath;

                                if (!string.IsNullOrEmpty(textureSet.FinalGlow))
                                {
                                    // Get emmisive values
                                    MtrlFile.Constant constant = new MtrlFile.Constant();
                                    foreach (var item in mtrlFile.ShaderPackage.Constants)
                                    {
                                        if (item.Id == 0x38A64362)
                                        {
                                            Color colour = ImageManipulation.CalculateMajorityColour(GetMergedBitmap(textureSet.FinalGlow));
                                            constant = item;
                                            var constantValue = mtrlFile.GetConstantValue<float>(constant);

                                            // Set emmisive colour RGB
                                            constantValue[0] = (float)colour.R / 255f;
                                            constantValue[1] = (float)colour.G / 255f;
                                            constantValue[2] = (float)colour.B / 255f;
                                            Trace.WriteLine($"[Glow Debug] MaterialLogic: emissive colour set to R={colour.R}, G={colour.G}, B={colour.B}");
                                            break;
                                        }
                                    }
                                }
                                Stopwatch timeoutTimer = new Stopwatch();
                                timeoutTimer.Start();
                                while (TexIO.IsFileLocked(materialDiskPath) && timeoutTimer.ElapsedMilliseconds < 30000)
                                {
                                    Thread.Sleep(10);
                                }
                                File.WriteAllBytes(materialDiskPath, mtrlFile.Write());
                                Trace.WriteLine($"[Glow Debug] MaterialLogic: wrote mtrl to '{materialDiskPath}'");
                            }
                            catch (Exception e)
                            {
                                Trace.WriteLine($"[Glow Debug] MaterialLogic EXCEPTION: {e}");
                                OnError?.Invoke(this, e.ToString());
                            }
                            OnProgressChange?.Invoke(this, EventArgs.Empty);
                        });
                    }
                    else
                    {
                        OnProgressChange?.Invoke(this, EventArgs.Empty);
                    }
                }
                // A reused material still counts as generated so the option registers and the event fires.
                outputGenerated = true;
            }
            if (skipMaterialExport && outputGenerated)
            {
                OnProgressChange?.Invoke(this, EventArgs.Empty);
            }
            return outputGenerated;
        }

        /// <summary>Collects the set's diffuse layers as suppression descriptors, resolved to the target UV.</summary>
        private List<SkinToneSuppressionLayer> BuildSkinToneSuppression(TextureSet textureSet) {
            // Eyes have no skin shader to suppress against.
            if (textureSet.InternalBasePath.Contains("eye")) return null;
            if (SkinToneSuppressor.GlobalStrength <= 0f) return null;

            string targetUV = ImageManipulation.IdentifyTargetUV(textureSet.InternalBasePath);
            var layers = new List<SkinToneSuppressionLayer>();

            if (!string.IsNullOrEmpty(textureSet.Base)) {
                string baseUV = textureSet.BaseUV;
                if (string.IsNullOrEmpty(baseUV)) {
                    baseUV = ImageManipulation.HasTextIdentifiers(textureSet.Base) ? ImageManipulation.IdentifyUV(textureSet.Base) : "";
                } else if (baseUV.ToLower() == "none") {
                    baseUV = "";
                } else if (baseUV.ToLower() == "auto") {
                    baseUV = ImageManipulation.IdentifyUV(textureSet.Base);
                }
                layers.Add(new SkinToneSuppressionLayer {
                    ArtPath = ImageManipulation.ResolveLayerPathForTargetUV(textureSet.Base, baseUV, targetUV),
                    Mask = Math.Clamp(textureSet.BaseSkinToneMask, 0f, 1f),
                });
            }

            for (int j = 0; j < textureSet.BaseOverlays.Count; j++) {
                string art = textureSet.BaseOverlays[j];
                if (string.IsNullOrEmpty(art)) continue;
                string uv = j < textureSet.BaseOverlayUVs.Count ? textureSet.BaseOverlayUVs[j] : "";
                float mask = j < textureSet.BaseOverlaySkinToneMasks.Count ? textureSet.BaseOverlaySkinToneMasks[j] : 1f;
                layers.Add(new SkinToneSuppressionLayer {
                    ArtPath = ImageManipulation.ResolveLayerPathForTargetUV(art, uv, targetUV),
                    Mask = Math.Clamp(mask, 0f, 1f),
                });
            }

            return layers.Count > 0 ? layers : null;
        }

        private bool NormalLogic(TextureSet textureSet, string normalDiskPath, bool skipTexExport)
        {
            bool outputGenerated = false;
            var nlogicSw = System.Diagnostics.Stopwatch.StartNew();
            // Non-playable items (minions, etc.): skip all normal generation/merging.
            // Just convert the normal PNG straight to .tex with no processing.
            if (textureSet.NotAPlayableItem)
            {
                bool minionNormal = !string.IsNullOrEmpty(textureSet.FinalNormal);
                if (minionNormal && !skipTexExport)
                {
                    Task.Run(() => ExportTex(textureSet.FinalNormal, normalDiskPath, ExportType.DontManipulate));
                }
                if (skipTexExport && minionNormal)
                {
                    OnProgressChange?.Invoke(this, EventArgs.Empty);
                }
                return minionNormal;
            }
            var skinToneSw = System.Diagnostics.Stopwatch.StartNew();
            List<SkinToneSuppressionLayer> skinToneSuppression = BuildSkinToneSuppression(textureSet);
            long skinToneMs = skinToneSw.ElapsedMilliseconds;
            if (!string.IsNullOrEmpty(textureSet.FinalNormal) && !string.IsNullOrEmpty(textureSet.InternalNormalPath))
            {
                if (_generateNormals && !textureSet.IgnoreNormalGeneration && !string.IsNullOrEmpty(textureSet.FinalBase))
                {
                    if (!skipTexExport)
                    {
                        Task.Run(() => ExportTex(textureSet.FinalNormal, normalDiskPath, ExportType.MergeNormal,
                        textureSet.FinalBase, textureSet.NormalMask,
                        textureSet.BackupTexturePaths != null ? textureSet.BackupTexturePaths.Normal : "", textureSet.NormalCorrection, !textureSet.InternalBasePath.Contains("eye") ? textureSet.FinalGlow : "",
                        skinToneSuppression: skinToneSuppression));
                    }
                    outputGenerated = true;
                }
                else
                {
                    if (!skipTexExport)
                    {
                        Task.Run(() => ExportTex(textureSet.FinalNormal, normalDiskPath, ExportType.None, "", "",
                    textureSet.BackupTexturePaths != null ? textureSet.BackupTexturePaths.Normal : "", "", !textureSet.InternalBasePath.Contains("eye") ? textureSet.FinalGlow : "",
                    false, textureSet.InvertNormalAlpha || !string.IsNullOrEmpty(textureSet.FinalGlow), !string.IsNullOrEmpty(textureSet.FinalGlow)));
                    }
                    outputGenerated = true;
                }
            }
            else if ((!string.IsNullOrEmpty(textureSet.FinalBase) || !string.IsNullOrEmpty(textureSet.FinalGlow))
                  && !string.IsNullOrEmpty(textureSet.InternalNormalPath) && _generateNormals)
            {
                if (!textureSet.IgnoreNormalGeneration)
                {
                    if (textureSet.BackupTexturePaths != null)
                    {
                        if (!skipTexExport)
                        {
                            string normalPath = Path.IsPathRooted(textureSet.BackupTexturePaths.Normal) ? textureSet.BackupTexturePaths.Normal : Path.Combine(_basePath, textureSet.BackupTexturePaths.Normal);
                            Task.Run(() => ExportTex(normalPath,
                            normalDiskPath, ExportType.MergeNormal, textureSet.FinalBase, textureSet.NormalMask,
                            (textureSet.BackupTexturePaths != null ? textureSet.BackupTexturePaths.Normal : ""),
                            textureSet.NormalCorrection, !textureSet.InternalBasePath.Contains("eye") ? textureSet.FinalGlow : "", textureSet.InvertNormalGeneration,
                            skinToneSuppression: skinToneSuppression));
                        }
                        outputGenerated = true;
                    }
                    else
                    {
                        if (!textureSet.InternalBasePath.Contains("eye"))
                        {
                            if (!skipTexExport)
                            {
                                Task.Run(() => ExportTex(textureSet.FinalBase, normalDiskPath,
                                ExportType.Normal, "", textureSet.NormalMask, textureSet.BackupTexturePaths != null ?
                                textureSet.BackupTexturePaths.Base : "",
                                textureSet.NormalCorrection, textureSet.FinalGlow, textureSet.InvertNormalGeneration));
                            }
                        }
                        outputGenerated = true;
                    }
                }
            }
            else if (!string.IsNullOrEmpty(textureSet.FinalGlow)
                  && !string.IsNullOrEmpty(textureSet.InternalNormalPath))
            {
                if (!textureSet.InternalBasePath.Contains("eye"))
                {
                    if (!skipTexExport)
                    {
                        string glowNormalInput = textureSet.BackupTexturePaths != null ?
                        Path.IsPathRooted(textureSet.BackupTexturePaths.Normal) ? textureSet.BackupTexturePaths.Normal : Path.Combine(_basePath, textureSet.BackupTexturePaths.Normal) : "";
                        Task.Run(() => ExportTex(glowNormalInput, normalDiskPath,
                        ExportType.SkipLayering, "", textureSet.NormalMask, "",
                        textureSet.NormalCorrection, textureSet.FinalGlow, textureSet.InvertNormalGeneration, textureSet.InternalBasePath.Contains("fac_")));
                    }
                }
                outputGenerated = true;
            }
            else if (textureSet.BackupTexturePaths != null && textureSet.BackupTexturePaths.FillsMissingTextures)
            {
                if (!textureSet.InternalBasePath.Contains("eye"))
                {
                    if (!skipTexExport)
                    {
                        string normalInput =
                        Path.IsPathRooted(textureSet.BackupTexturePaths.Normal) ? textureSet.BackupTexturePaths.Normal : Path.Combine(_basePath, textureSet.BackupTexturePaths.Normal);
                        Task.Run(() => ExportTex(normalInput, normalDiskPath,
                        ExportType.SkipLayering, "", textureSet.NormalMask, "",
                        textureSet.NormalCorrection, "", textureSet.InvertNormalGeneration, false));
                    }
                }
            }
            PerfLog.Line($"nlogic {textureSet.TextureSetName} total={nlogicSw.ElapsedMilliseconds}ms skinTone={skinToneMs}ms");
            if (skipTexExport && outputGenerated)
            {
                OnProgressChange?.Invoke(this, EventArgs.Empty);
            }
            return outputGenerated;
        }

        private bool BaseLogic(TextureSet textureSet, string baseTextureDiskPath, bool skipTexExport)
        {
            bool outputGenerated = false;
            if (textureSet == null) return false;
            // Non-playable items (minions, etc.): skip underlay/UV logic.
            // The base is already pre-composited — just convert straight to .tex.
            if (textureSet.NotAPlayableItem)
            {
                bool minionBase = !string.IsNullOrEmpty(textureSet.FinalBase);
                if (minionBase && !skipTexExport)
                {
                    Task.Run(() => ExportTex(textureSet.FinalBase, baseTextureDiskPath, ExportType.DontManipulate));
                }
                if (skipTexExport && minionBase)
                {
                    OnProgressChange?.Invoke(this, EventArgs.Empty);
                }
                return minionBase;
            }
            string underlay = "";
            if (textureSet.BackupTexturePaths != null && !textureSet.NotAPlayableItem)
            {
                if (!textureSet.BackupTexturePaths.IsFace)
                {
                    underlay = (RaceInfo.ReverseRaceLookup(textureSet.InternalBasePath) == 6 ?
                         textureSet.BackupTexturePaths.BaseSecondary : textureSet.BackupTexturePaths.Base);
                }
                else
                {
                    underlay = textureSet.BackupTexturePaths.Base;
                }
            }
            if (!string.IsNullOrEmpty(textureSet.FinalBase))
            {
                if (!skipTexExport)
                {
                    Task.Run(() => ExportTex(textureSet.FinalBase, baseTextureDiskPath, ExportType.None, "", "", underlay));
                }
                outputGenerated = true;
            }
            if (skipTexExport && outputGenerated)
            {
                OnProgressChange?.Invoke(this, EventArgs.Empty);
            }
            return outputGenerated;
        }

        public void CleanGeneratedAssets(string path)
        {
            if (!Directory.Exists(path)) return;
            // Only generated group json is removed up front because tex files are swept at the end of the export.
            foreach (string file in Directory.EnumerateFiles(path))
            {
                if (file.EndsWith(".json"))
                {
                    bool isGenerated = false;
                    using (StreamReader jsonFile = File.OpenText(file))
                    {
                        try
                        {
                            JsonSerializer serializer = new JsonSerializer();
                            Group group = (Group)serializer.Deserialize(jsonFile, typeof(Group));
                            if (!string.IsNullOrEmpty(group.Description) && group.Description.Contains("-generated"))
                            {
                                isGenerated = true;
                            }
                        }
                        catch
                        {
                            // Todo: should we report when we skip a .json we cant read?
                        }
                    }
                    if (isGenerated)
                    {
                        File.Delete(file);
                    }
                }
            }
            foreach (string directory in Directory.EnumerateDirectories(path))
            {
                CleanGeneratedAssets(directory);
            }
        }

        // Deletes generated files the export no longer references while keeping recent ones for quick toggles.
        public void SweepOrphanedGeneratedAssets(string path, IReadOnlyList<string> keepPaths, TimeSpan graceWindow)
        {
            if (!Directory.Exists(path)) return;
            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string kept in keepPaths)
            {
                if (!string.IsNullOrEmpty(kept)) keep.Add(Path.GetFullPath(kept));
            }
            DateTime graceCutoff = DateTime.UtcNow.Subtract(graceWindow);
            foreach (string file in Directory.EnumerateFiles(path))
            {
                if (!file.Contains("_generated")) continue;
                if (keep.Contains(Path.GetFullPath(file))) continue;
                if (File.GetLastWriteTimeUtc(file) > graceCutoff) continue;
                try { File.Delete(file); } catch { }
            }
            foreach (string directory in Directory.EnumerateDirectories(path))
            {
                SweepOrphanedGeneratedAssets(directory, keepPaths, graceWindow);
            }
        }

        private List<Group> ExportGroup(Group group)
        {
            List<Group> resultGroups = new List<Group>();
            group.Description += " -generated";
            bool isSingle = group.Type == "Single";
            if (group.Options.Count > (isSingle ? int.MaxValue : 32))
            {
                int groupsToSplitTo = group.Options.Count / 32;
                for (int i = 0; i < groupsToSplitTo; i++)
                {
                    int rangeStartingPoint = 32 * i;
                    int maxRange = group.Options.Count - rangeStartingPoint;
                    Group newGroup = new Group(group.Name + $" ({i + 1})", group.Description,
                                    group.Priority, group.Type, group.DefaultSettings);
                    newGroup.Options = group.Options.GetRange(rangeStartingPoint, maxRange > 32 ? 32 : maxRange);
                    resultGroups.Add(newGroup);
                }
            }
            else if (group.Options.Count > 0)
            {
                resultGroups.Add(group);
            }
            return resultGroups;
        }

        public enum ExportType
        {
            None,
            Normal,
            Mask,
            MergeNormal,
            Glow,
            GlowEyeMask,
            XNormalImport,
            DontManipulate,
            DTMask,
            SkipLayering,
        }
        public async Task<bool> ExportTex(string inputFile, string outputFile, ExportType exportType = ExportType.None,
            string baseTextureNormal = "", string modifierMap = "", string layeringImage = "",
            string normalCorrection = "", string alphaOverride = "", bool modifier = false, bool invertAlpha = false, bool dontInvertAlphaOverride = false,
            List<SkinToneSuppressionLayer> skinToneSuppression = null)
        {
            var gateSw = System.Diagnostics.Stopwatch.StartNew();
            while (MemoryHelper.GetMaxSafeThreadsBasedOnRAM() <= _activeExportThreads)
            {
                await Task.Delay(250);
            }
            Interlocked.Increment(ref _activeExportThreads);
            await _exportSemaphore.WaitAsync();
            gateSw.Stop();
            if (gateSw.ElapsedMilliseconds > 0) PerfLog.Line($"tex-gate wait {gateSw.ElapsedMilliseconds}ms threads={_activeExportThreads} file={Path.GetFileName(outputFile)}");
            try
            {
                byte[] data = new byte[0];
                try
                {
                    {
                        string fileName = Path.GetFileName(outputFile).ToLower();
                        bool isNormalMap = exportType == ExportType.Normal
                            || exportType == ExportType.MergeNormal
                            || exportType == ExportType.XNormalImport
                            || fileName.Contains("_n_") || fileName.EndsWith("_n.tex")
                            || fileName.Contains("_norm_") || fileName.EndsWith("_norm.tex");

                        bool isMaskMap = exportType == ExportType.Mask
                            || exportType == ExportType.DTMask
                            || fileName.Contains("_m_") || fileName.EndsWith("_m.tex")
                            || fileName.Contains("_mask_") || fileName.EndsWith("_mask.tex");

                        bool actualExportBc7 = ExportBc7 && !isNormalMap;
                        bool actualUseGpu = !(isNormalMap);

                        System.Diagnostics.Stopwatch fullSw = System.Diagnostics.Stopwatch.StartNew();
                        if (!string.IsNullOrEmpty(layeringImage)) UnderlayCache.Warm(Path.Combine(_basePath, layeringImage));
                        switch (exportType)
                        {
                            case ExportType.None:
                                // Try raw-bytes path first (avoids GDI premultiplied alpha corruption)
                                byte[] rawTexData = ExportTypeNoneRaw(inputFile, layeringImage, alphaOverride, invertAlpha, dontInvertAlphaOverride, actualExportBc7, actualUseGpu);
                                if (rawTexData != null && rawTexData.Length > 0) {
                                    data = rawTexData;
                                } else {
                                    // Fallback: alpha-override path or other cases that need GDI Bitmap
                                    using (Bitmap resultBitmap = ExportTypeNone(inputFile, layeringImage, alphaOverride, invertAlpha, dontInvertAlphaOverride))
                                    {
                                        if (resultBitmap != null) ScaleAndConvertToTex(resultBitmap, out data, actualExportBc7, actualUseGpu);
                                        else _asyncBenchLog.Enqueue($"  [Tex Error] ExportType.None '{Path.GetFileName(outputFile)}' returned null bitmap!");
                                    }
                                }
                                break;
                            case ExportType.SkipLayering:
                                using (Bitmap resultBitmap = ExportTypeSkipLayering(inputFile, layeringImage, alphaOverride, invertAlpha, dontInvertAlphaOverride))
                                {
                                    if (resultBitmap != null) ScaleAndConvertToTex(resultBitmap, out data, actualExportBc7, actualUseGpu);
                                    else _asyncBenchLog.Enqueue($"  [Tex Error] ExportType.SkipLayering '{Path.GetFileName(outputFile)}' returned null bitmap!");
                                }
                                break;
                            case ExportType.DontManipulate:
                                if (ExportScale < 1.0f && ExportScale > 0.0f)
                                {
                                    using (Bitmap dontManipulateBitmap = ResolveBitmapScaled(inputFile))
                                    {
                                        if (dontManipulateBitmap != null) ScaleAndConvertToTex(dontManipulateBitmap, out data, actualExportBc7, actualUseGpu);
                                    }
                                }
                                else
                                {
                                    data = TexIO.GetTexBytes(inputFile);
                                }
                                break;
                            case ExportType.Glow:
                                using (Bitmap glowResult = ExportTypeGlowAsBitmap(inputFile, modifierMap, layeringImage))
                                {
                                    if (glowResult != null) ScaleAndConvertToTex(glowResult, out data, actualExportBc7, actualUseGpu);
                                    else _asyncBenchLog.Enqueue($"  [Tex Error] ExportType.Glow '{Path.GetFileName(outputFile)}' returned null bitmap!");
                                }
                                break;
                            case ExportType.GlowEyeMask:
                                using (Bitmap eyeResult = ExportTypeGlowEyeMaskAsBitmap(inputFile, modifierMap))
                                {
                                    if (eyeResult != null) ScaleAndConvertToTex(eyeResult, out data, actualExportBc7, actualUseGpu);
                                    else _asyncBenchLog.Enqueue($"  [Tex Error] ExportType.GlowEyeMask '{Path.GetFileName(outputFile)}' returned null bitmap!");
                                }
                                break;
                            case ExportType.DTMask:
                                using (Bitmap dtResult = ExportTypeDTMaskAsBitmap(inputFile, modifierMap, layeringImage))
                                {
                                    if (dtResult != null) ScaleAndConvertToTex(dtResult, out data, actualExportBc7, actualUseGpu);
                                    else _asyncBenchLog.Enqueue($"  [Tex Error] ExportType.DTMask '{Path.GetFileName(outputFile)}' returned null bitmap!");
                                }
                                break;
                            case ExportType.Normal:
                                using (Bitmap normalResult = ExportTypeNormalAsBitmap(inputFile, outputFile, modifierMap, normalCorrection, modifier, alphaOverride, invertAlpha))
                                {
                                    if (normalResult != null) ScaleAndConvertToTex(normalResult, out data, exportBc7: false, actualUseGpu);
                                    else _asyncBenchLog.Enqueue($"  [Tex Error] ExportType.Normal '{Path.GetFileName(outputFile)}' returned null bitmap!");
                                }
                                break;
                            case ExportType.Mask:
                                using (Bitmap maskResult = ExportTypeMaskAsBitmap(inputFile, layeringImage, exportType, modifierMap))
                                {
                                    if (maskResult != null) ScaleAndConvertToTex(maskResult, out data, actualExportBc7, actualUseGpu);
                                    else _asyncBenchLog.Enqueue($"  [Tex Error] ExportType.Mask '{Path.GetFileName(outputFile)}' returned null bitmap!");
                                }
                                break;
                            case ExportType.MergeNormal:
                                using (Bitmap mergeResult = ExportTypeMergeNormalAsBitmap(inputFile, outputFile, layeringImage, baseTextureNormal, modifierMap,
                                normalCorrection, modifier, alphaOverride, invertAlpha, skinToneSuppression))
                                {
                                    if (mergeResult != null) ScaleAndConvertToTex(mergeResult, out data, exportBc7: false, actualUseGpu);
                                    else _asyncBenchLog.Enqueue($"  [Tex Error] ExportType.MergeNormal '{Path.GetFileName(outputFile)}' returned null bitmap!");
                                }
                                break;
                            case ExportType.XNormalImport:
                                using (Bitmap xnResult = ExportTypeXNormalImportAsBitmap(inputFile, baseTextureNormal))
                                {
                                    if (xnResult != null) ScaleAndConvertToTex(xnResult, out data, exportBc7: false, actualUseGpu);
                                    else _asyncBenchLog.Enqueue($"  [Tex Error] ExportType.XNormalImport '{Path.GetFileName(outputFile)}' returned null bitmap!");
                                }
                                break;
                        }
                        fullSw.Stop();
                        _asyncBenchLog.Enqueue($"  [Tex Processing] {exportType} '{Path.GetFileName(outputFile)}' completed in: {fullSw.ElapsedMilliseconds}ms");
                    }
                    if (data.Length > 0)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(outputFile));
                        while (TexIO.IsFileLocked(outputFile))
                        {
                            Thread.Sleep(10);
                        }
                        if (FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(outputFile))
                        {
                            File.Delete(outputFile);
                        }
                        
                        System.Diagnostics.Stopwatch ioSw = System.Diagnostics.Stopwatch.StartNew();
                        File.WriteAllBytes(outputFile, data);
                        ioSw.Stop();
                        _asyncBenchLog.Enqueue($"  [Tex IO] Wrote '{Path.GetFileName(outputFile)}' ({data.Length / 1024} KB) to disk: {ioSw.ElapsedMilliseconds}ms");
                    }
                }
                catch (Exception e)
                {
                    _asyncBenchLog.Enqueue($"  [Tex EXCEPTION] '{Path.GetFileName(outputFile)}' - {e.Message}");
                    OnError?.Invoke(this, e.ToString());
                }
                if (OnProgressChange != null)
                {
                    OnProgressChange.Invoke(this, EventArgs.Empty);
                }
                return true;
            }
            finally
            {
                _exportSemaphore.Release();
                Interlocked.Decrement(ref _activeExportThreads);
            }
        }

        private Bitmap ExportTypeSkipLayering(string inputFile, string layeringImage, string alphaOverride, bool invertAlpha, bool dontInvertAlphaOverride)
        {
            if (FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(alphaOverride))
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                int width = 4096, height = 4096;
                // Get the base normal map dimensions to use as the output bounds
                if (inputFile.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase)) {
                    if (FFXIVLooseTextureCompiler.ImageProcessing.TexIO.VirtualFileSystem.TryGetValue(inputFile, out var memFile)) {
                        width = memFile.Width;
                        height = memFile.Height;
                    }
                } else if (inputFile.EndsWith(".tex", StringComparison.OrdinalIgnoreCase)) {
                    try {
                        using (var stream = new FileStream(inputFile, FileMode.Open, FileAccess.Read)) {
                            var scratch = global::Penumbra.LTCImport.Textures.PenumbraTexFileParser.Parse(stream);
                            width = scratch.Meta.Width;
                            height = scratch.Meta.Height;
                        }
                    } catch {}
                } else if (inputFile.EndsWith(".ltct", StringComparison.OrdinalIgnoreCase)) {
                    try {
                        using (var ltctImg = FFXIVLooseTextureCompiler.ImageProcessing.TexIO.OpenImageFromXOR(inputFile)) {
                            if (ltctImg != null) {
                                width = ltctImg.Width;
                                height = ltctImg.Height;
                            }
                        }
                    } catch {}
                } else {
                    try {
                        using (var img = System.Drawing.Image.FromFile(inputFile)) {
                            width = img.Width;
                            height = img.Height;
                        }
                    } catch {}
                }

                long setupMs = sw.ElapsedMilliseconds;
                sw.Restart();
                
                // Use the GPU cache path which inherently supports scaling the alpha map dynamically
                Bitmap result = ComputeSharpLayering.MergeAlphaToRGBGpuFromPaths(inputFile, alphaOverride, width, height, invertAlpha && !dontInvertAlphaOverride);
                
                long compositeMs = sw.ElapsedMilliseconds;
                sw.Stop();
                _asyncBenchLog.Enqueue($"    [SkipLayering Detail] CachedGpuPath Setup={setupMs}ms, Composite={compositeMs}ms");
                
                return result;
            }
            
            return GetMergedBitmap(inputFile) ?? new Bitmap(4096, 4096);
        }

        // ── Bitmap-returning variants: skip the PNG compress→decompress round-trip ──

        private Bitmap ExportTypeXNormalImportAsBitmap(string inputFile, string baseTextureNormal)
        {
            using (Bitmap bitmap = ResolveBitmapScaled(inputFile))
            {
                if (bitmap != null)
                {
                    using (Bitmap underlay = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format32bppArgb))
                    {
                        using (Graphics g = Graphics.FromImage(underlay))
                        {
                            g.Clear(Color.FromArgb(255, 160, 113, 94));
                            if (!string.IsNullOrEmpty(baseTextureNormal))
                            {
                                using (Bitmap baseTex = ResolveBitmapScaled(baseTextureNormal))
                                {
                                    g.DrawImage(baseTex, 0, 0, bitmap.Width, bitmap.Height);
                                }
                            }
                        }
                        return MapWriting.TransplantData(underlay, bitmap);
                    }
                }
            }
            return null;
        }

        private Bitmap ExportTypeGlowAsBitmap(string inputFile, string glowMap, string layeringImage)
        {
            string descriminator = inputFile + glowMap + "glow";
            lock (_glowCache)
            {
                if (_glowCache.ContainsKey(descriminator))
                {
                    return TexIO.NewBitmap(_glowCache[descriminator]);
                }
                else
                {
                    using (Bitmap bitmap = ResolveBitmapScaled(inputFile))
                    {
                        if (bitmap != null)
                        {
                            if (!string.IsNullOrEmpty(layeringImage))
                            {
                                using (Bitmap image = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format32bppArgb))
                                {
                                    using (Bitmap layer = ResolveBitmapScaled(Path.Combine(_basePath, layeringImage)))
                                    {
                                        using (Graphics g = Graphics.FromImage(image))
                                        {
                                            g.Clear(Color.Transparent);
                                            g.DrawImage(layer, 0, 0, bitmap.Width, bitmap.Height);
                                            using (Bitmap merged = GetMergedBitmap(inputFile))
                                            {
                                                g.DrawImage(merged, 0, 0, bitmap.Width, bitmap.Height);
                                            }
                                        }
                                    }
                                    using (Bitmap glowMapBitmap = GetMergedBitmap(glowMap))
                                    {
                                        using (Bitmap resizedGlowMap = ImageManipulation.Resize(glowMapBitmap, bitmap.Width, bitmap.Height))
                                        {
                                            Bitmap glowBitmap = MapWriting.CalculateBase(image, resizedGlowMap);
                                            AddToBitmapCache(_glowCache, _glowOrder, descriminator, glowBitmap);
                                            return TexIO.NewBitmap(glowBitmap);
                                        }
                                    }
                                }
                            }
                            else
                            {
                                if (!string.IsNullOrEmpty(glowMap))
                                {
                                    using (Bitmap glowMapBitmap = ResolveBitmapScaled(glowMap))
                                    {
                                        Bitmap glowBitmap = MapWriting.CalculateBase(bitmap, glowMapBitmap);
                                        AddToBitmapCache(_glowCache, _glowOrder, descriminator, glowBitmap);
                                        return TexIO.NewBitmap(glowBitmap);
                                    }
                                }
                                else
                                {
                                    // If there is no glow map to merge, simply return the base bitmap
                                    AddToBitmapCache(_glowCache, _glowOrder, descriminator, bitmap);
                                    return TexIO.NewBitmap(bitmap);
                                }
                            }
                        }
                    }
                }
            }
            return null;
        }

        private Bitmap ExportTypeGlowEyeMaskAsBitmap(string inputFile, string mask)
        {
            string descriminator = inputFile + mask + "glowEyeMulti";
            lock (_glowCache)
            {
                if (_glowCache.ContainsKey(descriminator))
                {
                    return TexIO.NewBitmap(_glowCache[descriminator]);
                }
                else
                {
                    using (Bitmap bitmap = ResolveBitmapScaled(inputFile))
                    {
                        if (bitmap != null)
                        {
                            using (Bitmap maskBitmap = ResolveBitmapScaled(mask))
                            {
                                Bitmap glowBitmap = MapWriting.CalculateEyeMulti(bitmap, maskBitmap);
                                AddToBitmapCache(_glowCache, _glowOrder, descriminator, glowBitmap);
                                return TexIO.NewBitmap(glowBitmap);
                            }
                        }
                    }
                }
            }
            return null;
        }

        private Bitmap ExportTypeDTMaskAsBitmap(string inputFile, string mask, string layeringImage = "")
        {
            string descriminator = inputFile + mask + layeringImage + "glowMulti";
            lock (_glowCache)
            {
                if (_glowCache.ContainsKey(descriminator))
                {
                    return TexIO.NewBitmap(_glowCache[descriminator]);
                }
                else
                {
                    using (Bitmap bitmap = ResolveBitmapScaled(inputFile))
                    {
                        if (bitmap != null)
                        {
                            using (Bitmap maskBitmap = ResolveBitmapScaled(mask))
                            {
                                Bitmap maskChannelMap = MapWriting.CalculateMulti(bitmap, maskBitmap);

                                if (!string.IsNullOrEmpty(layeringImage))
                                {
                                    string fullLayerPath = Path.Combine(_basePath, layeringImage);
                                    if (File.Exists(fullLayerPath))
                                    {
                                        using (Bitmap underlayMask = ResolveBitmapScaled(fullLayerPath))
                                        {
                                            Bitmap blendedMask = new Bitmap(underlayMask.Width, underlayMask.Height, PixelFormat.Format32bppArgb);
                                            using (Graphics g = Graphics.FromImage(blendedMask))
                                            {
                                                g.Clear(Color.Transparent);
                                                g.DrawImage(underlayMask, 0, 0, underlayMask.Width, underlayMask.Height);
                                                g.DrawImage(maskChannelMap, 0, 0, underlayMask.Width, underlayMask.Height);
                                            }
                                            maskChannelMap.Dispose();
                                            maskChannelMap = blendedMask;
                                        }
                                    }
                                }

                                AddToBitmapCache(_glowCache, _glowOrder, descriminator, maskChannelMap);
                                return TexIO.NewBitmap(maskChannelMap);
                            }
                        }
                    }
                }
            }
            return null;
        }

        private Bitmap ExportTypeNormalAsBitmap(string inputFile, string outputFile, string modifierMap,
            string normalCorrection, bool modifier, string alphaOverride, bool invertAlpha)
        {
            Bitmap output;
            string cacheKey = $"{inputFile}|{modifierMap}|{normalCorrection}|{modifier}|{alphaOverride}|{invertAlpha}";
            lock (_normalCache)
            {
                if (_normalCache.ContainsKey(cacheKey))
                {
                    output = _normalCache[cacheKey];
                }
                else
                {
                    using (Bitmap bitmap = ResolveBitmapScaled(inputFile))
                    {
                        using (Bitmap target = new Bitmap(bitmap.Size.Width, bitmap.Size.Height, PixelFormat.Format32bppArgb))
                        {
                            using (Graphics g = Graphics.FromImage(target))
                            {
                                g.Clear(Color.Transparent);
                                ImageManipulation.DrawImage(target, bitmap, 0, 0, bitmap.Width, bitmap.Height);
                            }

                            Bitmap toCalculate = modifier ? ImageManipulation.InvertImage(target) : target;
                            if (FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(modifierMap))
                            {
                                using (Bitmap normalMaskBitmap = ResolveBitmapScaled(modifierMap))
                                {
                                    output = Normal.Calculate(toCalculate, normalMaskBitmap);
                                }
                            }
                            else
                            {
                                output = Normal.Calculate(toCalculate);
                            }
                            if (modifier) toCalculate.Dispose();

                            if (!string.IsNullOrEmpty(alphaOverride))
                            {
                                Bitmap layered = ImageManipulation.LayerImages(output, output, alphaOverride, invertAlpha);
                                output.Dispose();
                                output = layered;
                            }
                            AddToBitmapCache(_normalCache, _normalOrder, cacheKey, output);
                        }
                    }
                }
            }
            Bitmap finalOutput = output;
            if (!string.IsNullOrEmpty(normalCorrection))
            {
                using (Bitmap correction = ResolveBitmapScaled(normalCorrection))
                {
                    finalOutput = ImageManipulation.ResizeAndMerge(output, correction);
                }
            }
            // Return a copy if it's the cached version, or the finalOutput directly if it was freshly created
            Bitmap result = (finalOutput == output) ? TexIO.NewBitmap(finalOutput) : finalOutput;
            return result;
        }

        private Bitmap ExportTypeMaskAsBitmap(string inputFile, string layeringImage, ExportType exportType, string modifierMap)
        {
            string cacheKey = $"{inputFile}|{layeringImage}|{exportType}|{modifierMap}";
            lock (_maskCache)
            {
                if (_maskCache.ContainsKey(cacheKey))
                {
                    return TexIO.NewBitmap(_maskCache[cacheKey]);
                }
                else
                {
                    using (Bitmap bitmap = ResolveBitmapScaled(inputFile))
                    {
                        if (bitmap != null)
                        {
                            Bitmap image = null;
                            if (layeringImage != null)
                            {
                                image = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format32bppArgb);
                                using (Bitmap layer = ResolveBitmapScaled(Path.Combine(_basePath, layeringImage)))
                                {
                                    using (Graphics g = Graphics.FromImage(image))
                                    {
                                        g.Clear(Color.Transparent);
                                        g.DrawImage(layer, 0, 0, bitmap.Width, bitmap.Height);
                                        using (Bitmap merged = GetMergedBitmap(inputFile))
                                        {
                                            g.DrawImage(merged, 0, 0, bitmap.Width, bitmap.Height);
                                        }
                                    }
                                }
                            }

                            Bitmap toProcess = image ?? bitmap;
                            Bitmap generatedMulti = ComputeSharpLayering.ConvertBaseToDawntrailSkinMultiGpu(toProcess);
                            if (image != null) image.Dispose();

                            Bitmap mask = generatedMulti;
                            if (!string.IsNullOrEmpty(modifierMap))
                            {
                                using (Bitmap modifierTex = ResolveBitmapScaled(modifierMap))
                                {
                                    mask = MapWriting.CalculateMulti(generatedMulti, modifierTex);
                                }
                                generatedMulti.Dispose();
                            }
                            AddToBitmapCache(_maskCache, _maskOrder, cacheKey, mask);
                            return TexIO.NewBitmap(mask);
                        }
                    }
                }
            }
            return null;
        }

        private Bitmap ExportTypeMergeNormalAsBitmap(string inputFile, string outputFile, string layeringImage,
            string baseTextureNormal, string modifierMap, string normalCorrection, bool modifier, string alphaOverride, bool invertAlpha,
            List<SkinToneSuppressionLayer> skinToneSuppression = null)
        {
            Bitmap output = null;
            if (!string.IsNullOrEmpty(baseTextureNormal))
            {
                lock (_normalCache)
                {
                    if (!_normalCache.ContainsKey(baseTextureNormal))
                    {
                        using (Bitmap baseTexture = ResolveBitmapScaled(baseTextureNormal))
                        {
                            if (baseTexture != null)
                            {
                                using (Bitmap canvasImage = new Bitmap(baseTexture.Size.Width, baseTexture.Size.Height, PixelFormat.Format32bppArgb))
                                {
                                    if (FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(modifierMap))
                                    {
                                        using (Bitmap normalMaskBitmap = ResolveBitmapScaled(modifierMap))
                                        {
                                            using (Bitmap inputTex = ResolveBitmapScaled(inputFile))
                                            {
                                                output = ImageManipulation.MergeNormals(inputTex, baseTexture,
                                                    canvasImage, normalMaskBitmap, baseTextureNormal, modifier);
                                            }
                                        }
                                    }
                                    else
                                    {
                                        using (Bitmap bitmap = ResolveBitmapScaled(inputFile))
                                        {
                                            if (bitmap != null)
                                            {
                                                if (!string.IsNullOrEmpty(layeringImage))
                                                {
                                                    using (Bitmap bottomLayer = ResolveBitmapScaled(Path.Combine(_basePath, layeringImage)))
                                                    {
                                                        using (Bitmap topLayer = GetMergedBitmap(inputFile))
                                                        {
                                                            using (Bitmap layered = ImageManipulation.LayerImages(bottomLayer, topLayer))
                                                            {
                                                                output = ImageManipulation.MergeNormals(layered, baseTexture, canvasImage, null, baseTextureNormal, modifier);
                                                            }
                                                        }
                                                    }
                                                }
                                                else
                                                {
                                                    output = ImageManipulation.MergeNormals(bitmap, baseTexture, canvasImage, null, baseTextureNormal, modifier);
                                                }
                                            }
                                        }
                                    }
                                    // Fade the merged normal's blue under overlay coverage, the DDT counterpart to Proteus's base-normal suppression.
                                    if (skinToneSuppression != null && skinToneSuppression.Count > 0 && output != null) {
                                        SkinToneSuppressor.Suppress(output, skinToneSuppression, baseTexture);
                                    }
                                    if (!string.IsNullOrEmpty(normalCorrection))
                                    {
                                        using (Bitmap correction = ResolveBitmapScaled(normalCorrection))
                                        {
                                            Bitmap newOutput = ImageManipulation.ResizeAndMerge(output, correction);
                                            output.Dispose();
                                            output = newOutput;
                                        }
                                    }
                                    if (!string.IsNullOrEmpty(alphaOverride))
                                    {
                                        Bitmap layered = ImageManipulation.LayerImages(output, output, alphaOverride, invertAlpha, false);
                                        output.Dispose();
                                        output = layered;
                                    }
                                    if (output != null)
                                    {
                                        AddToBitmapCache(_normalCache, _normalOrder, baseTextureNormal, output);
                                        return TexIO.NewBitmap(output);
                                    }
                                }
                            }
                        }
                    }
                    else
                    {
                        return TexIO.NewBitmap(_normalCache[baseTextureNormal]);
                    }
                }
            }
            else
            {
                return ExportTypeNone(inputFile, layeringImage, alphaOverride, invertAlpha, false);
            }
            return null;
        }

        private void ExportTypeXNormalImport(string inputFile, string baseTextureNormal, Stream stream)
        {
            using (Bitmap bitmap = ResolveBitmapScaled(inputFile))
            {
                if (bitmap != null)
                {
                    using (Bitmap underlay = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format32bppArgb))
                    {
                        using (Graphics g = Graphics.FromImage(underlay))
                        {
                            g.Clear(Color.FromArgb(255, 160, 113, 94));
                            if (!string.IsNullOrEmpty(baseTextureNormal))
                            {
                                using (Bitmap baseTex = ResolveBitmapScaled(baseTextureNormal))
                                {
                                    g.DrawImage(baseTex, 0, 0, bitmap.Width, bitmap.Height);
                                }
                            }
                        }
                        using (Bitmap result = MapWriting.TransplantData(underlay, bitmap))
                        {
                            TexIO.SaveBitmap(result, stream);
                        }
                    }
                }
            }
        }

        private void ExportTypeMergeNormal(string inputFile, string outputFile, string layeringImage,
            string baseTextureNormal, string modifierMap, string normalCorrection, Stream stream, bool modifier, string alphaOverride, bool invertAlpha)
        {
            Bitmap output = null;
            if (!string.IsNullOrEmpty(baseTextureNormal))
            {
                lock (_normalCache)
                {
                    if (!_normalCache.ContainsKey(baseTextureNormal))
                    {
                        using (Bitmap baseTexture = ResolveBitmapScaled(baseTextureNormal))
                        {
                            if (baseTexture != null)
                            {
                                using (Bitmap canvasImage = new Bitmap(baseTexture.Size.Width, baseTexture.Size.Height, PixelFormat.Format32bppArgb))
                                {
                                    if (FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(modifierMap))
                                    {
                                        using (Bitmap normalMaskBitmap = ResolveBitmapScaled(modifierMap))
                                        {
                                            using (Bitmap inputTex = ResolveBitmapScaled(inputFile))
                                            {
                                                output = ImageManipulation.MergeNormals(inputTex, baseTexture,
                                                    canvasImage, normalMaskBitmap, baseTextureNormal, modifier);
                                            }
                                        }
                                    }
                                    else
                                    {
                                        using (Bitmap bitmap = ResolveBitmapScaled(inputFile))
                                        {
                                            if (bitmap != null)
                                            {
                                                if (!string.IsNullOrEmpty(layeringImage))
                                                {
                                                    using (Bitmap bottomLayer = ResolveBitmapScaled(Path.Combine(_basePath, layeringImage)))
                                                    {
                                                        using (Bitmap topLayer = GetMergedBitmap(inputFile))
                                                        {
                                                            using (Bitmap layered = ImageManipulation.LayerImages(bottomLayer, topLayer))
                                                            {
                                                                output = ImageManipulation.MergeNormals(layered, baseTexture, canvasImage, null, baseTextureNormal, modifier);
                                                            }
                                                        }
                                                    }
                                                }
                                                else
                                                {
                                                    output = ImageManipulation.MergeNormals(bitmap, baseTexture, canvasImage, null, baseTextureNormal, modifier);
                                                }
                                            }
                                        }
                                    }
                                    if (!string.IsNullOrEmpty(normalCorrection))
                                    {
                                        using (Bitmap correction = ResolveBitmapScaled(normalCorrection))
                                        {
                                            Bitmap newOutput = ImageManipulation.ResizeAndMerge(output, correction);
                                            output.Dispose();
                                            output = newOutput;
                                        }
                                    }
                                    if (!string.IsNullOrEmpty(alphaOverride))
                                    {
                                        using (Bitmap alphaOverrideBitmap = ResolveBitmapScaled(alphaOverride))
                                        {
                                            using (Bitmap alphaGray = Grayscale.MakeGrayscale(alphaOverrideBitmap))
                                            {
                                                Bitmap finalOutput = output;
                                                Bitmap finalAlpha = alphaGray;
                                                bool outputDisposed = false, alphaDisposed = false;
                                                if (output.Size.Height < alphaGray.Size.Height)
                                                {
                                                    finalOutput = ImageManipulation.Resize(output, alphaGray.Size.Width, alphaGray.Size.Height);
                                                    outputDisposed = true;
                                                }
                                                else
                                                {
                                                    finalAlpha = ImageManipulation.Resize(alphaGray, output.Size.Width, output.Size.Height);
                                                    alphaDisposed = true;
                                                }

                                                using (Bitmap rgb = ImageManipulation.ExtractRGB(finalOutput))
                                                {
                                                    Bitmap newOutput = ImageManipulation.MergeAlphaToRGB(finalAlpha, rgb);
                                                    if (outputDisposed) finalOutput.Dispose();
                                                    if (alphaDisposed) finalAlpha.Dispose();
                                                    output.Dispose();
                                                    output = newOutput;
                                                }
                                            }
                                        }
                                    }
                                    if (output != null)
                                    {
                                        TexIO.SaveBitmap(output, stream);
                                        AddToBitmapCache(_normalCache, _normalOrder, baseTextureNormal, output);
                                    }
                                }
                            }
                        }
                    }
                    else
                    {
                        TexIO.SaveBitmap(_normalCache[baseTextureNormal], stream);
                    }
                }
            }
        }

        private void ExportTypeMask(string inputFile, string layeringImage, ExportType exportType, string modifierMap, Stream stream)
        {
            lock (_maskCache)
            {
                if (_maskCache.ContainsKey(inputFile))
                {
                    TexIO.SaveBitmap(_maskCache[inputFile], stream);
                }
                else
                {
                    using (Bitmap bitmap = ResolveBitmapScaled(inputFile))
                    {
                        if (bitmap != null)
                        {
                            Bitmap image = null;
                            if (layeringImage != null)
                            {
                                image = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format32bppArgb);
                                using (Bitmap layer = ResolveBitmapScaled(Path.Combine(_basePath, layeringImage)))
                                {
                                    using (Graphics g = Graphics.FromImage(image))
                                    {
                                        g.Clear(Color.Transparent);
                                        g.DrawImage(layer, 0, 0, bitmap.Width, bitmap.Height);
                                        using (Bitmap merged = GetMergedBitmap(inputFile))
                                        {
                                            g.DrawImage(merged, 0, 0, bitmap.Width, bitmap.Height);
                                        }
                                    }
                                }
                            }

                            Bitmap toProcess = image ?? bitmap;
                            Bitmap generatedMulti = ComputeSharpLayering.ConvertBaseToDawntrailSkinMultiGpu(toProcess);
                            if (image != null) image.Dispose();

                            Bitmap mask = generatedMulti;
                            if (!string.IsNullOrEmpty(modifierMap))
                            {
                                using (Bitmap modifierTex = ResolveBitmapScaled(modifierMap))
                                {
                                    mask = MapWriting.CalculateMulti(generatedMulti, modifierTex);
                                }
                                generatedMulti.Dispose();
                            }
                            TexIO.SaveBitmap(mask, stream);
                            AddToBitmapCache(_maskCache, _maskOrder, inputFile, mask);
                        }
                    }
                }
            }
        }

        private void ExportTypeNormal(string inputFile, string outputFile, string modifierMap,
            string normalCorrection, bool modifier, Stream stream, string alphaOverride, bool invertAlpha)
        {
            Bitmap output;
            lock (_normalCache)
            {
                if (_normalCache.ContainsKey(inputFile))
                {
                    output = _normalCache[inputFile];
                }
                else
                {
                    using (Bitmap bitmap = ResolveBitmapScaled(inputFile))
                    {
                        using (Bitmap target = new Bitmap(bitmap.Size.Width, bitmap.Size.Height, PixelFormat.Format32bppArgb))
                        {
                            using (Graphics g = Graphics.FromImage(target))
                            {
                                g.Clear(Color.Transparent);
                                ImageManipulation.DrawImage(target, bitmap, 0, 0, bitmap.Width, bitmap.Height);
                            }

                            Bitmap toCalculate = modifier ? ImageManipulation.InvertImage(target) : target;
                            if (FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(modifierMap))
                            {
                                using (Bitmap normalMaskBitmap = ResolveBitmapScaled(modifierMap))
                                {
                                    output = Normal.Calculate(toCalculate, normalMaskBitmap);
                                }
                            }
                            else
                            {
                                output = Normal.Calculate(toCalculate);
                            }
                            if (modifier) toCalculate.Dispose();

                            if (!string.IsNullOrEmpty(alphaOverride))
                            {
                                Bitmap layered = ImageManipulation.LayerImages(output, output, alphaOverride, invertAlpha);
                                output.Dispose();
                                output = layered;
                            }
                            AddToBitmapCache(_normalCache, _normalOrder, inputFile, output);
                        }
                    }
                }
            }
            Bitmap finalOutput = output;
            if (!string.IsNullOrEmpty(normalCorrection))
            {
                using (Bitmap correction = ResolveBitmapScaled(normalCorrection))
                {
                    finalOutput = ImageManipulation.ResizeAndMerge(output, correction);
                }
            }
            TexIO.SaveBitmap(finalOutput, stream);
            if (finalOutput != output) finalOutput.Dispose();
        }

        private void ExportTypeDTMask(string inputFile, string mask, Stream stream)
        {
            string descriminator = inputFile + mask + "glowMulti";
            Bitmap glowOutput;
            lock (_glowCache)
            {
                if (_glowCache.ContainsKey(descriminator))
                {
                    glowOutput = _glowCache[descriminator];
                    TexIO.SaveBitmap(glowOutput, stream);
                }
                else
                {
                    using (Bitmap bitmap = ResolveBitmapScaled(inputFile))
                    {
                        if (bitmap != null)
                        {
                            using (Bitmap maskBitmap = ResolveBitmapScaled(mask))
                            {
                                Bitmap maskChannelMap = MapWriting.CalculateMulti(bitmap, maskBitmap);
                                TexIO.SaveBitmap(maskChannelMap, stream);
                                AddToBitmapCache(_glowCache, _glowOrder, descriminator, maskChannelMap);
                            }
                        }
                    }
                }
            }
        }

        private void ExportTypeGlowEyeMask(string inputFile, string mask, Stream stream)
        {
            string descriminator = inputFile + mask + "glowEyeMulti";
            Bitmap glowOutput;
            lock (_glowCache)
            {
                if (_glowCache.ContainsKey(descriminator))
                {
                    glowOutput = _glowCache[descriminator];
                    TexIO.SaveBitmap(glowOutput, stream);
                }
                else
                {
                    using (Bitmap bitmap = ResolveBitmapScaled(inputFile))
                    {
                        if (bitmap != null)
                        {
                            using (Bitmap maskBitmap = ResolveBitmapScaled(mask))
                            {
                                Bitmap glowBitmap = MapWriting.CalculateEyeMulti(bitmap, maskBitmap);
                                TexIO.SaveBitmap(glowBitmap, stream);
                                AddToBitmapCache(_glowCache, _glowOrder, descriminator, glowBitmap);
                            }
                        }
                    }
                }
            }
        }

        private void ExportTypeGlow(string inputFile, string glowMap, string layeringImage, Stream stream)
        {
            Bitmap glowOutput = null;
            string descriminator = inputFile + glowMap + "glow";
            lock (_glowCache)
            {
                if (_glowCache.ContainsKey(descriminator))
                {
                    glowOutput = _glowCache[descriminator];
                    TexIO.SaveBitmap(glowOutput, stream);
                }
                else
                {
                    using (Bitmap bitmap = ResolveBitmapScaled(inputFile))
                    {
                        if (bitmap != null)
                        {
                            if (!string.IsNullOrEmpty(layeringImage))
                            {
                                using (Bitmap image = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format32bppArgb))
                                {
                                    using (Bitmap layer = ResolveBitmapScaled(Path.Combine(_basePath, layeringImage)))
                                    {
                                        using (Graphics g = Graphics.FromImage(image))
                                        {
                                            g.Clear(Color.Transparent);
                                            g.DrawImage(layer, 0, 0, bitmap.Width, bitmap.Height);
                                            using (Bitmap merged = GetMergedBitmap(inputFile))
                                            {
                                                g.DrawImage(merged, 0, 0, bitmap.Width, bitmap.Height);
                                            }
                                        }
                                    }
                                    using (Bitmap glowMapBitmap = GetMergedBitmap(glowMap))
                                    {
                                        using (Bitmap resizedGlowMap = ImageManipulation.Resize(glowMapBitmap, bitmap.Width, bitmap.Height))
                                        {
                                            Bitmap glowBitmap = MapWriting.CalculateBase(image, resizedGlowMap);
                                            TexIO.SaveBitmap(glowBitmap, stream);
                                            AddToBitmapCache(_glowCache, _glowOrder, descriminator, glowBitmap);
                                        }
                                    }
                                }
                            }
                            else
                            {
                                if (!string.IsNullOrEmpty(glowMap))
                                {
                                    using (Bitmap glowMapBitmap = ResolveBitmapScaled(glowMap))
                                    {
                                        Bitmap glowBitmap = MapWriting.CalculateBase(bitmap, glowMapBitmap);
                                        TexIO.SaveBitmap(glowBitmap, stream);
                                        AddToBitmapCache(_glowCache, _glowOrder, descriminator, glowBitmap);
                                    }
                                }
                                else
                                {
                                    TexIO.SaveBitmap(bitmap, stream);
                                    AddToBitmapCache(_glowCache, _glowOrder, descriminator, bitmap);
                                }
                            }
                        }
                    }
                }
            }
        }

        private Bitmap ExportTypeNone(string inputFile, string layeringImage, string alphaOverride = "", bool invertAlpha = false, bool dontInvertAlphaOverrid = false)
        {
            if (!string.IsNullOrEmpty(layeringImage))
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                string underlayPath = Path.Combine(_basePath, layeringImage);
                
                if (string.IsNullOrEmpty(alphaOverride))
                {
                    // Fast path: no alpha override, use fully cached GPU pipeline
                    var paths = new System.Collections.Generic.List<string> { underlayPath, inputFile };
                    int width = 4096;
                    int height = 4096;
                    
                    // Determine canvas dimensions from the underlayPath so the underlay is never cropped/scaled down
                    string baselinePath = FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(underlayPath) || underlayPath.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase) ? underlayPath : inputFile;
                    if (baselinePath.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase))
                    {
                        if (FFXIVLooseTextureCompiler.ImageProcessing.TexIO.VirtualFileSystem.TryGetValue(baselinePath, out FFXIVLooseTextureCompiler.ImageProcessing.TexIO.MemoryFile memFile))
                        {
                            width = memFile.Width;
                            height = memFile.Height;
                        }
                    }
                    else if (baselinePath.EndsWith(".tex", StringComparison.OrdinalIgnoreCase))
                    {
                        try {
                            using (var stream = new FileStream(baselinePath, FileMode.Open, FileAccess.Read)) {
                                var scratch = global::Penumbra.LTCImport.Textures.PenumbraTexFileParser.Parse(stream);
                                width = scratch.Meta.Width;
                                height = scratch.Meta.Height;
                            }
                        } catch {}
                    }
                    else if (baselinePath.EndsWith(".ltct", StringComparison.OrdinalIgnoreCase))
                    {
                        try {
                            using (var ltctImg = FFXIVLooseTextureCompiler.ImageProcessing.TexIO.OpenImageFromXOR(baselinePath)) {
                                if (ltctImg != null) {
                                    width = ltctImg.Width;
                                    height = ltctImg.Height;
                                }
                            }
                        } catch {}
                    }
                    else
                    {
                        try {
                            using (var img = System.Drawing.Image.FromFile(baselinePath)) {
                                width = img.Width;
                                height = img.Height;
                            }
                        } catch {}
                    }
                    
                    long setupMs = sw.ElapsedMilliseconds;
                    sw.Restart();
                    if (width <= 0 || height <= 0)
                    {
                        width = 4096;
                        height = 4096;
                    }
                    // Vanilla/gen2 body textures are 1:2 aspect ratio (e.g. 2048x4096).
                    // If we detected a square canvas but the underlay is gen2 body, enforce 1:2.
                    if (width == height && layeringImage.IndexOf("gen2", StringComparison.OrdinalIgnoreCase) >= 0
                        && (layeringImage.IndexOf("body", StringComparison.OrdinalIgnoreCase) >= 0 || layeringImage.IndexOf("b0001", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        width = height / 2;
                    }
                    // preserveBaseAlpha: the underlay's alpha is authoritative (e.g. lip colour
                    // influence on face normals). The GPU merge restores it as a final shader pass.
                    Bitmap result = ComputeSharpLayering.MergeMultipleImagesGpuFromPaths(paths, width, height, preserveBaseAlpha: true);
                    long compositeMs = sw.ElapsedMilliseconds;
                    sw.Stop();
                    _asyncBenchLog.Enqueue($"    [None Detail] CachedGpuPath Setup={setupMs}ms, Composite={compositeMs}ms");
                    return result;
                }
                else
                {
                    // Alpha override path: use original LayerImages which handles alpha correctly
                    using (Bitmap bottomLayer = ResolveBitmapScaled(underlayPath))
                    {
                        using (Bitmap topLayer = GetMergedBitmap(inputFile))
                        {
                            long setupMs = sw.ElapsedMilliseconds;
                            sw.Restart();
                            Bitmap result = ImageManipulation.LayerImages(bottomLayer, topLayer, alphaOverride, invertAlpha, dontInvertAlphaOverrid);
                            long compositeMs = sw.ElapsedMilliseconds;
                            sw.Stop();
                            _asyncBenchLog.Enqueue($"    [None Detail] AlphaOverridePath Setup={setupMs}ms, Composite={compositeMs}ms");
                            return result;
                        }
                    }
                }
            }
            else
            {
                Bitmap bitmap = GetMergedBitmap(inputFile.StartsWith(@"res\") ? Path.Combine(_basePath, inputFile) : inputFile);
                if (bitmap != null)
                {
                    if (string.IsNullOrEmpty(alphaOverride))
                    {
                        return bitmap;
                    }
                    else
                    {
                        Bitmap result = ImageManipulation.LayerImages(bitmap, bitmap, alphaOverride, invertAlpha, dontInvertAlphaOverrid);
                        bitmap.Dispose();
                        return result;
                    }
                }
            }
            return null;
        }



        private static readonly ConcurrentDictionary<string, (int Width, int Height)> _baselineDimCache = new ConcurrentDictionary<string, (int Width, int Height)>();

        /// <summary>Probes canvas dimensions from a baseline texture, caching physical file results by identity.</summary>
        private (int Width, int Height) ProbeBaselineDimensions(string baselinePath) {
            string cacheKey = baselinePath;
            bool cacheable = !baselinePath.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase);
            if (cacheable) {
                try {
                    var fi = new FileInfo(baselinePath);
                    if (!fi.Exists) return (0, 0);
                    cacheKey = baselinePath + "|" + fi.LastWriteTimeUtc.Ticks + "|" + fi.Length;
                } catch {
                    cacheable = false;
                }
            }
            if (cacheable && _baselineDimCache.TryGetValue(cacheKey, out (int Width, int Height) hit) && (hit.Width > 0 || hit.Height > 0)) return hit;

            int width = 0;
            int height = 0;
            if (baselinePath.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase)) {
                if (FFXIVLooseTextureCompiler.ImageProcessing.TexIO.VirtualFileSystem.TryGetValue(baselinePath, out FFXIVLooseTextureCompiler.ImageProcessing.TexIO.MemoryFile memFile)) {
                    width = memFile.Width;
                    height = memFile.Height;
                }
            } else if (baselinePath.EndsWith(".tex", StringComparison.OrdinalIgnoreCase)) {
                try {
                    using (var stream = new FileStream(baselinePath, FileMode.Open, FileAccess.Read)) {
                        var scratch = global::Penumbra.LTCImport.Textures.PenumbraTexFileParser.Parse(stream);
                        width = scratch.Meta.Width;
                        height = scratch.Meta.Height;
                    }
                } catch { }
            } else if (baselinePath.EndsWith(".ltct", StringComparison.OrdinalIgnoreCase)) {
                try {
                    using (var ltctImg = FFXIVLooseTextureCompiler.ImageProcessing.TexIO.OpenImageFromXOR(baselinePath)) {
                        if (ltctImg != null) {
                            width = ltctImg.Width;
                            height = ltctImg.Height;
                        }
                    }
                } catch { }
            } else {
                try {
                    using (var img = System.Drawing.Image.FromFile(baselinePath)) {
                        width = img.Width;
                        height = img.Height;
                    }
                } catch { }
            }
            if (cacheable && (width > 0 || height > 0)) _baselineDimCache[cacheKey] = (width, height);
            return (width, height);
        }

        /// <summary>
        /// Raw-bytes variant of ExportTypeNone that bypasses GDI Bitmap entirely.
        /// Returns .tex bytes directly, or null if this path can't handle the request
        /// (e.g. alpha-override scenarios that still need the GDI Bitmap path).
        /// </summary>
        private byte[] ExportTypeNoneRaw(string inputFile, string layeringImage, string alphaOverride,
            bool invertAlpha, bool dontInvertAlphaOverride, bool exportBc7, bool useGpu) {

            // Only handle the no-alpha-override layering path
            if (string.IsNullOrEmpty(layeringImage) || !string.IsNullOrEmpty(alphaOverride))
                return null;

            var sw = System.Diagnostics.Stopwatch.StartNew();
            string underlayPath = Path.Combine(_basePath, layeringImage);
            UnderlayCache.Warm(underlayPath);

            var paths = new System.Collections.Generic.List<string> { underlayPath, inputFile };

            // Determine canvas dimensions from the underlay
            string baselinePath = FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(underlayPath) || underlayPath.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase) ? underlayPath : inputFile;
            var (probeWidth, probeHeight) = ProbeBaselineDimensions(baselinePath);
            int width = probeWidth > 0 ? probeWidth : 4096;
            int height = probeHeight > 0 ? probeHeight : 4096;
            // Vanilla/gen2 body textures are 1:2 aspect ratio (e.g. 2048x4096).
            // If we detected a square canvas but the underlay is gen2 body, enforce 1:2.
            if (width == height && layeringImage.IndexOf("gen2", StringComparison.OrdinalIgnoreCase) >= 0
                && (layeringImage.IndexOf("body", StringComparison.OrdinalIgnoreCase) >= 0 || layeringImage.IndexOf("b0001", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                width = height / 2;
            }

            long setupMs = sw.ElapsedMilliseconds;
            sw.Restart();

            // Use the raw-bytes pipeline — no GDI Bitmap anywhere
            var (bgraPixels, outW, outH) = ComputeSharpLayering.MergeMultipleImagesGpuFromPathsRaw(paths, width, height, preserveBaseAlpha: true);

            long compositeMs = sw.ElapsedMilliseconds;
            sw.Stop();
            _asyncBenchLog.Enqueue($"    [None Detail] RawGpuPath Setup={setupMs}ms, Composite={compositeMs}ms");

            var encodeSw = System.Diagnostics.Stopwatch.StartNew();
            byte[] texData;
            if (exportBc7) {
                // Swizzle BGRA → RGBA for RgbaBytesToTex
                for (int i = 0; i < bgraPixels.Length; i += 4) {
                    byte tmp = bgraPixels[i];
                    bgraPixels[i] = bgraPixels[i + 2];
                    bgraPixels[i + 2] = tmp;
                }
                PenumbraTextureImporter.RgbaBytesToTex(bgraPixels, outW, outH, out texData, exportBc7, useGpu);
            } else {
                // Uncompressed .tex stores BGRA directly, so the cancelling swizzles become one copy.
                PenumbraTextureImporter.BgraBytesToTex(bgraPixels, outW, outH, out texData);
            }
            encodeSw.Stop();
            _asyncBenchLog.Enqueue($"    [None Detail] Encode={encodeSw.ElapsedMilliseconds}ms");
            return texData;
        }

        public string AppendIdentifier(string value)
        {
            return ImageManipulation.AddSuffix(value, "_generated");
        }
    }
}






