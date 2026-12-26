using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using LooseTextureCompilerCore;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace FFXIVLooseTextureCompiler.ImageProcessing;

/// <summary>
/// UV bridge between canvas and preview mesh space, using a direct map when one exists and the
/// chained route from <see cref="FastUVTransfer.GetTransferMapRoute"/> otherwise.
/// </summary>
public sealed class PainterUvBridge : IDisposable
{
    private float[] _inverseMapX;
    private float[] _inverseMapY;
    private bool[] _inverseMapValid;
    private int _inverseMapWidth;
    private int _inverseMapHeight;
    private float[] _fallbackMapX;
    private float[] _fallbackMapY;
    private bool[] _fallbackMapValid;
    private int _fallbackMapWidth;
    private int _fallbackMapHeight;
    private string _forwardMapPath;
    private string _inverseMapPath;
    private string _lastLookupPath;
    private string _canvasType;
    private string _previewType;

    /// <summary>One loaded map of a route, indexed by its destination space.</summary>
    private sealed class RouteMap
    {
        public string Path;
        public float[]? X;
        public float[]? Y;
        public bool[]? Valid;
        public int Width;
        public int Height;
    }

    private List<RouteMap> _routeMaps;      // null = legacy single-map mode
    private bool _canvasMirrored;           // canvas space is one-sided (gen2/vanillamale)
    private bool _previewMirrored;          // preview space is gen2/vanillamale
    private string _routeDescription;

    public bool IsActive =>
        !string.IsNullOrEmpty(_canvasType)
        && !string.IsNullOrEmpty(_previewType)
        && !string.Equals(_canvasType, _previewType, StringComparison.OrdinalIgnoreCase)
        && (_routeMaps != null || _inverseMapX != null);

    /// <summary>Whether a forward transfer is configured at all (legacy map or route).</summary>
    public bool HasForwardTransfer => _routeMaps != null || !string.IsNullOrEmpty(_forwardMapPath);

    public string CanvasType => _canvasType;
    public string PreviewType => _previewType;
    public string ForwardMapPath => _forwardMapPath;
    public string InverseMapPath => _inverseMapPath;
    public string LoadedMapPath => _forwardMapPath;
    public string LastLookupPath => _lastLookupPath;

    /// <summary>Human-readable description of the active route, for debug readouts.</summary>
    public string ActiveRouteDescription => _routeDescription;

    public void Configure(string canvasType, string previewType, string modDirectoryHint = null)
    {
        canvasType = NormalizeBodyType(canvasType);
        previewType = NormalizeBodyType(previewType);

        if (string.Equals(canvasType, previewType, StringComparison.OrdinalIgnoreCase))
        {
            Clear();
            _canvasType = canvasType;
            _previewType = previewType;
            _lastLookupPath = null;
            return;
        }

        if (string.Equals(_canvasType, canvasType, StringComparison.OrdinalIgnoreCase)
            && string.Equals(_previewType, previewType, StringComparison.OrdinalIgnoreCase)
            && (_inverseMapX != null || _routeMaps != null))
        {
            return;
        }

        Clear();
        _canvasType = canvasType;
        _previewType = previewType;
        _canvasMirrored = FastUVTransfer.IsMirroredLayout(canvasType);
        _previewMirrored = FastUVTransfer.IsMirroredLayout(previewType);

        GlobalPathStorage.ResolveResourceBaseDirectory(modDirectoryHint);

        // A direct map for the exact pair wins when one exists.
        _forwardMapPath = FastUVTransfer.GetBodyTransferMapPath(canvasType, previewType, modDirectoryHint);
        _inverseMapPath = _forwardMapPath;
        _lastLookupPath = _forwardMapPath;

        if (_inverseMapPath != null)
        {
            LoadInverseMap(_inverseMapPath);

            string fallbackPath = FastUVTransfer.GetBodyTransferMapPath(previewType, canvasType, modDirectoryHint);
            if (!string.Equals(fallbackPath, _inverseMapPath, StringComparison.OrdinalIgnoreCase))
                LoadFallbackMap(fallbackPath);
            return;
        }

        // Otherwise walk the doubled-space route with chained maps and affine expand/crop.
        List<string> route = FastUVTransfer.GetTransferMapRoute(canvasType, previewType);
        if (route != null)
        {
            var maps = new List<RouteMap>();
            bool complete = true;
            foreach (string mapName in route)
            {
                string mapPath = FastUVTransfer.FindBodyTransferMapFile(mapName, modDirectoryHint);
                if (mapPath == null)
                {
                    complete = false;
                    if (string.Equals(mapName, TbseTransferMaps.BiboToTbseFile, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(mapName, TbseTransferMaps.TbseToBiboFile, StringComparison.OrdinalIgnoreCase))
                        TbseTransferMaps.RaiseMapsMissing(mapName);
                    else
                        System.Diagnostics.Debug.WriteLine($"[PainterUvBridge] Route map missing: {mapName}");
                    break;
                }

                var routeMap = new RouteMap { Path = mapPath };
                LoadMapArrays(mapPath, ref routeMap);
                if (routeMap.X == null)
                {
                    complete = false;
                    break;
                }
                maps.Add(routeMap);
            }

            if (complete && (maps.Count > 0 || _canvasMirrored || _previewMirrored))
            {
                _routeMaps = maps;
                _routeDescription = BuildRouteDescription(route, canvasType, previewType);
                _lastLookupPath = maps.Count > 0 ? maps[0].Path : null;
                return;
            }
            // Incomplete route, fall through to the no-map bookkeeping below.
        }

        // Record where a map was looked for and ask for the pinned pair on cross-gender bridges.
        string filename = $"{canvasType}_to_{previewType}_transfer.tif";
        foreach (string baseDir in GlobalPathStorage.GetResourceBaseCandidates(modDirectoryHint))
        {
            _lastLookupPath = Path.Combine(baseDir, "res", "fastuvtransfer", "body", filename);
            break;
        }

        if (route == null
            && IsHumanBodyLayout(canvasType) && IsHumanBodyLayout(previewType)
            && FastUVTransfer.IsCrossGenderPair(canvasType, previewType))
        {
            TbseTransferMaps.RaiseMapsMissing(filename);
        }
    }

    private static bool IsHumanBodyLayout(string type)
        => type is "bibo" or "gen3" or "gen2" or "vanillamale" or "tbse";

    private static string BuildRouteDescription(List<string> route, string canvasType, string previewType)
    {
        string parts = route.Count == 0
            ? "affine"
            : string.Join(" → ", route);
        string affineIn = FastUVTransfer.IsMirroredLayout(canvasType) ? " (expand)" : string.Empty;
        string affineOut = FastUVTransfer.IsMirroredLayout(previewType) ? " (crop)" : string.Empty;
        return $"{canvasType} → {previewType}: {parts}{affineIn}{affineOut}";
    }

    /// <summary>
    /// Reprojects a canvas-space bitmap onto the preview mesh's UV layout, resized back to the
    /// canvas bitmap's dimensions.
    /// </summary>
    public System.Drawing.Bitmap TransferToPreview(System.Drawing.Bitmap canvasBitmap)
    {
        if (canvasBitmap == null) return null;

        if (_routeMaps != null)
        {
            System.Drawing.Bitmap work = canvasBitmap;
            bool workIsCanvas = true;
            try
            {
                if (_canvasMirrored)
                {
                    System.Drawing.Bitmap expanded = FastUVTransfer.ExpandMirroredSheet(work);
                    if (expanded == null) return null;
                    work = expanded;
                    workIsCanvas = false;
                }

                foreach (RouteMap map in _routeMaps)
                {
                    System.Drawing.Bitmap next = UVTransferMap.ApplyTransferMap(work, map.Path);
                    if (next == null)
                    {
                        if (!workIsCanvas) work.Dispose();
                        return null;
                    }
                    if (!workIsCanvas) work.Dispose();
                    work = next;
                    workIsCanvas = false;
                }

                if (_previewMirrored)
                {
                    // A mirrored space is only the right half of its doubled counterpart.
                    System.Drawing.Bitmap cropped = ImageManipulation.CutInHalf(work);
                    if (!workIsCanvas) work.Dispose();
                    work = cropped;
                }

                if (work.Width != canvasBitmap.Width || work.Height != canvasBitmap.Height)
                {
                    System.Drawing.Bitmap resized = new System.Drawing.Bitmap(canvasBitmap.Width, canvasBitmap.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(resized))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.DrawImage(work, new System.Drawing.Rectangle(0, 0, resized.Width, resized.Height));
                    }
                    work.Dispose();
                    work = resized;
                }
                return work;
            }
            catch
            {
                if (!workIsCanvas)
                {
                    try { work.Dispose(); } catch { }
                }
                return null;
            }
        }

        // Legacy single map.
        if (string.IsNullOrEmpty(_forwardMapPath)) return null;
        return UVTransferMap.ApplyTransferMap(canvasBitmap, _forwardMapPath);
    }

    public System.Drawing.Bitmap TransferCanvasToPreview(System.Drawing.Bitmap canvasBitmap) => TransferToPreview(canvasBitmap);

    public bool TryMapPreviewToCanvas(Vector2 previewUv, out Vector2 canvasUv)
    {
        canvasUv = default;
        if (!IsActive)
            return false;

        if (_routeMaps != null)
            return TryMapRoute(previewUv, out canvasUv);

        if (TryMapWithMap(previewUv, _inverseMapX, _inverseMapY, _inverseMapValid, _inverseMapWidth, _inverseMapHeight, out canvasUv))
            return true;

        if (_fallbackMapX != null
            && TryMapWithMap(previewUv, _fallbackMapX, _fallbackMapY, _fallbackMapValid, _fallbackMapWidth, _fallbackMapHeight, out canvasUv))
            return true;

        return false;
    }

    /// <summary>Walks the route backwards, sampling each map destination-first to land closer to the canvas.</summary>
    private bool TryMapRoute(Vector2 previewUv, out Vector2 canvasUv)
    {
        canvasUv = default;
        float u = Math.Clamp(previewUv.X, 0f, 1f);
        float v = Math.Clamp(previewUv.Y, 0f, 1f);

        // A mirrored preview space is the right half of the doubled sheet.
        if (_previewMirrored)
            u = 0.5f + u * 0.5f;

        for (int i = _routeMaps.Count - 1; i >= 0; i--)
        {
            RouteMap map = _routeMaps[i];
            if (!TryMapWithMap(new Vector2(u, v), map.X, map.Y, map.Valid, map.Width, map.Height, out Vector2 sampled))
                return false;
            u = sampled.X;
            v = sampled.Y;
        }

        // A mirrored canvas space is the doubled sheet's right half, so fold the left half over.
        if (_canvasMirrored)
        {
            if (u < 0.5f) u = 1f - u;
            u = (u - 0.5f) * 2f;
        }

        canvasUv = new Vector2(u, v);
        return u >= 0f && u <= 1f && v >= 0f && v <= 1f;
    }

    private static bool TryMapWithMap(
        Vector2 previewUv,
        float[]? mapX,
        float[]? mapY,
        bool[]? mapValid,
        int mapWidth,
        int mapHeight,
        out Vector2 canvasUv)
    {
        canvasUv = default;
        if (mapX == null || mapWidth <= 1 || mapHeight <= 1)
            return false;

        previewUv = new Vector2(
            Math.Clamp(previewUv.X, 0f, 1f),
            Math.Clamp(previewUv.Y, 0f, 1f));

        float fx = previewUv.X * (mapWidth - 1);
        float fy = previewUv.Y * (mapHeight - 1);

        int x0 = Math.Clamp((int)MathF.Floor(fx), 0, mapWidth - 1);
        int y0 = Math.Clamp((int)MathF.Floor(fy), 0, mapHeight - 1);
        int x1 = Math.Min(x0 + 1, mapWidth - 1);
        int y1 = Math.Min(y0 + 1, mapHeight - 1);

        float tx = fx - x0;
        float ty = fy - y0;

        if (!SampleFrom(mapX, mapY, mapValid, mapWidth, mapHeight, x0, y0, out float u00, out float v00)
            || !SampleFrom(mapX, mapY, mapValid, mapWidth, mapHeight, x1, y0, out float u10, out float v10)
            || !SampleFrom(mapX, mapY, mapValid, mapWidth, mapHeight, x0, y1, out float u01, out float v01)
            || !SampleFrom(mapX, mapY, mapValid, mapWidth, mapHeight, x1, y1, out float u11, out float v11))
        {
            return false;
        }

        float u = u00 * (1f - tx) * (1f - ty)
                + u10 * tx * (1f - ty)
                + u01 * (1f - tx) * ty
                + u11 * tx * ty;
        float v = v00 * (1f - tx) * (1f - ty)
                + v10 * tx * (1f - ty)
                + v01 * (1f - tx) * ty
                + v11 * tx * ty;

        if (float.IsNaN(u) || float.IsNaN(v))
            return false;

        canvasUv = new Vector2(u, v);
        return canvasUv.X >= 0f && canvasUv.X <= 1f && canvasUv.Y >= 0f && canvasUv.Y <= 1f;
    }

    public void Dispose()
    {
        Clear();
    }

    public static string NormalizeBodyType(string bodyType)
    {
        if (string.IsNullOrWhiteSpace(bodyType))
            return null;

        string lower = bodyType.ToLowerInvariant();
        if (lower is "bibo" or "b+" or "bibo+")
            return "bibo";
        if (lower is "gen3" or "tfgen3")
            return "gen3";
        if (lower is "tbse" or "the body se" or "hrbody")
            return "tbse";
        if (lower is "gen2" or "vanilla" or "legacy")
            return "gen2";
        return lower;
    }

    public static string BodyTypeIndexToKeyword(int bodyTypeIndex)
    {
        return bodyTypeIndex switch
        {
            1 => "bibo",
            2 => "gen3",
            3 => "tbse",
            _ => "gen2"
        };
    }

    // Maps an internal texture path to the body family keyword so output naming stays race agnostic.
    public static string DetectBodyKeywordFromPath(string lowerPath)
    {
        if (string.IsNullOrEmpty(lowerPath))
            return null;
        if (lowerPath.Contains("bibo") || lowerPath.Contains("b+") || lowerPath.Contains("turali bod") || lowerPath.Contains("lavabod") || lowerPath.Contains("rue") || lowerPath.Contains("yab") || lowerPath.Contains("yet another body") || lowerPath.Contains("lithe"))
            return "bibo";
        if (lowerPath.Contains("gen3") || lowerPath.Contains("tfgen3") || lowerPath.Contains("pythia") || lowerPath.Contains("exqb") || System.Text.RegularExpressions.Regex.IsMatch(lowerPath, @"(^|[^a-z])eve([^a-z]|$)") || lowerPath.Contains("gaia") || lowerPath.Contains("riderthicc"))
            return "gen3";
        if (lowerPath.Contains("tbse") || lowerPath.Contains("the body se") || lowerPath.Contains("hrbody") || lowerPath.Contains("swole") || lowerPath.Contains("hunk") || lowerPath.Contains("the body"))
            return "tbse";

        bool isFacePath = lowerPath.Contains("obj/face") || lowerPath.Contains("fac_") || lowerPath.Contains("/face/") || lowerPath.Contains("_face");
        if (!isFacePath)
        {
            if (lowerPath.Contains("_b_d") || lowerPath.Contains("_b_n") || lowerPath.Contains("_b_s") || lowerPath.Contains("_b_m") ||
                lowerPath.Contains("b_d.tex") || lowerPath.Contains("b_n.tex") || lowerPath.Contains("b_s.tex") || lowerPath.Contains("b_m.tex"))
            {
                return "tbse";
            }
        }
        return null;
    }

    // Full body family routing mirroring UniversalTextureSetCreator so lala bodies get their own naming.
    public static string DetectFamilyKeywordFromPath(string lowerPath)
    {
        if (string.IsNullOrEmpty(lowerPath))
            return null;
        if (lowerPath.Contains("skin_otopop") || lowerPath.Contains("otopop") || lowerPath.Contains("v01_c1101b0001_g"))
            return "otopop";
        if (lowerPath.Contains("--c1101b0001_"))
            return "vanilla_lala";
        if (lowerPath.Contains("v01_c1101b0001_b"))
            return "asym_lala";
        if (lowerPath.Contains("relala"))
            return "relala";
        string keyword = DetectBodyKeywordFromPath(lowerPath);
        if (keyword != null)
            return keyword;
        bool isFacePath = lowerPath.Contains("obj/face") || lowerPath.Contains("fac_") || lowerPath.Contains("/face/") || lowerPath.Contains("_face");
        if (!isFacePath && (lowerPath.Contains("_b_base") || lowerPath.Contains("b_base.tex")))
            return "tbse";
        return null;
    }

    private void LoadInverseMap(string mapPath) => LoadMapData(mapPath, true);

    private void LoadFallbackMap(string mapPath)
    {
        if (string.IsNullOrEmpty(mapPath))
            return;
        LoadMapData(mapPath, false);
    }

    private void LoadMapData(string mapPath, bool primary)
    {
        float[]? x = null, y = null;
        bool[]? valid = null;
        int width = 0, height = 0;
        LoadMapArrays(mapPath, ref x, ref y, ref valid, out width, out height);
        if (primary)
        {
            _inverseMapWidth = width;
            _inverseMapHeight = height;
            _inverseMapX = x!;
            _inverseMapY = y!;
            _inverseMapValid = valid!;
        }
        else
        {
            _fallbackMapWidth = width;
            _fallbackMapHeight = height;
            _fallbackMapX = x!;
            _fallbackMapY = y!;
            _fallbackMapValid = valid!;
        }
    }

    private static void LoadMapArrays(string mapPath, ref RouteMap routeMap)
    {
        float[]? x = null, y = null;
        bool[]? valid = null;
        int width = 0, height = 0;
        LoadMapArrays(mapPath, ref x, ref y, ref valid, out width, out height);
        routeMap.Width = width;
        routeMap.Height = height;
        routeMap.X = x;
        routeMap.Y = y;
        routeMap.Valid = valid;
    }

    private static void LoadMapArrays(string mapPath, ref float[]? x, ref float[]? y, ref bool[]? valid, out int width, out int height)
    {
        x = null;
        y = null;
        valid = null;
        width = 0;
        height = 0;
        try
        {
            using var transferImage = Image.Load<Rgba64>(mapPath);
            int w = transferImage.Width;
            int h = transferImage.Height;
            int count = w * h;
            var mapX = new float[count];
            var mapY = new float[count];
            var mapValid = new bool[count];

            transferImage.ProcessPixelRows(accessor =>
            {
                for (int row = 0; row < accessor.Height; row++)
                {
                    Span<Rgba64> rowSpan = accessor.GetRowSpan(row);
                    int rowOffset = row * w;
                    for (int col = 0; col < accessor.Width; col++)
                    {
                        Rgba64 pixel = rowSpan[col];
                        int idx = rowOffset + col;
                        bool isValid = pixel.A >= 65535;
                        mapValid[idx] = isValid;
                        if (isValid)
                        {
                            mapX[idx] = pixel.R / 65535.0f;
                            mapY[idx] = pixel.G / 65535.0f;
                        }
                    }
                }
            });

            x = mapX;
            y = mapY;
            valid = mapValid;
            width = w;
            height = h;
        }
        catch
        {
            x = null;
            y = null;
            valid = null;
        }
    }

    private static bool SampleFrom(
        float[] mapX,
        float[] mapY,
        bool[]? mapValid,
        int mapWidth,
        int mapHeight,
        int x,
        int y,
        out float u,
        out float v)
    {
        u = v = 0f;
        if (mapValid == null || x < 0 || y < 0 || x >= mapWidth || y >= mapHeight)
            return false;

        int idx = y * mapWidth + x;
        if (!mapValid[idx])
            return false;

        u = mapX[idx];
        v = mapY[idx];
        return true;
    }

    private void Clear()
    {
        ClearMapData();
        ClearRouteData();
        _canvasType = null;
        _previewType = null;
    }

    private void ClearRouteData()
    {
        _routeMaps = null;
        _canvasMirrored = false;
        _previewMirrored = false;
        _routeDescription = null;
    }

    private void ClearMapData()
    {
        _inverseMapX = null;
        _inverseMapY = null;
        _inverseMapValid = null;
        _inverseMapWidth = 0;
        _inverseMapHeight = 0;
        _forwardMapPath = null;
        _inverseMapPath = null;
        ClearFallbackMapData();
    }

    private void ClearFallbackMapData()
    {
        _fallbackMapX = null;
        _fallbackMapY = null;
        _fallbackMapValid = null;
        _fallbackMapWidth = 0;
        _fallbackMapHeight = 0;
    }
}