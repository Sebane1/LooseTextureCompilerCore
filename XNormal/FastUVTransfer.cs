using FFXIVLooseTextureCompiler.ImageProcessing;
using LooseTextureCompilerCore;
using System.Drawing;
using System.IO;
using System.Collections.Generic;
using System;

namespace FFXIVLooseTextureCompiler
{
    public class FastUVTransfer
    {
        public static List<Tuple<string, string>> biboToGen2Batch = new List<Tuple<string, string>>();
        public static List<Tuple<string, string>> biboToGen3Batch = new List<Tuple<string, string>>();
        public static List<Tuple<string, string>> biboToTbseBatch = new List<Tuple<string, string>>();
        public static List<Tuple<string, string>> gen3ToGen2Batch = new List<Tuple<string, string>>();
        public static List<Tuple<string, string>> gen3ToBiboBatch = new List<Tuple<string, string>>();
        public static List<Tuple<string, string>> gen2ToBiboBatch = new List<Tuple<string, string>>();
        public static List<Tuple<string, string>> gen2ToGen3Batch = new List<Tuple<string, string>>();
        public static List<Tuple<string, string>> otopopToVanillaLalaBatch = new List<Tuple<string, string>>();
        public static List<Tuple<string, string>> vanillaLalaToOtopopBatch = new List<Tuple<string, string>>();
        public static List<Tuple<string, string>> vanillaLalaToAsymLalaBatch = new List<Tuple<string, string>>();
        public static List<Tuple<string, string>> asymLalaToVanillaLalaBatch = new List<Tuple<string, string>>();
        public static List<Tuple<string, string>> asymLalaToOtopopBatch = new List<Tuple<string, string>>();
        public static List<Tuple<string, string>> otopopToAsymLalaBatch = new List<Tuple<string, string>>();
        public static List<Tuple<string, string>> relalaToAsymLalaBatch = new List<Tuple<string, string>>();
        public static List<Tuple<string, string>> asymLalaToRelalaBatch = new List<Tuple<string, string>>();

        /// <summary>Cross-layout sheet conversions queued as (input, output, fromSpace, toSpace) tuples.</summary>
        public static List<Tuple<string, string, string, string>> sheetBatch = new List<Tuple<string, string, string, string>>();

        public class ModularTransferJob
        {
            public string SourceMesh { get; set; }
            public string TargetMesh { get; set; }
            public string Input { get; set; }
            public string Output { get; set; }
        }
        public static List<ModularTransferJob> modularBatch = new List<ModularTransferJob>();

        
        /// <summary>
        /// If a gen2 source is square-padded (content in left half), stretch the left half
        /// to fill the full width so transfer map UV coordinates align correctly.
        /// Returns the input unchanged if it's already 1:2 aspect ratio.
        /// </summary>
        private static Bitmap PrepareGen2ForTransfer(Bitmap input)
        {
            if (input == null) return null;
            int w = input.Width;
            int h = input.Height;
            if (w != h) return input; // Already 1:2, no prep needed
            // Square padded: gen2 content in left half, stretch to fill full width
            int halfW = w / 2;
            Bitmap stretched = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(stretched))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                var srcRect = new System.Drawing.Rectangle(0, 0, halfW, h);
                var destRect = new System.Drawing.Rectangle(0, 0, w, h);
                g.DrawImage(input, destRect, srcRect, System.Drawing.GraphicsUnit.Pixel);
            }
            return stretched;
        }

        /// <summary>
        /// File-based variant: loads, stretches if needed, saves to a temp VFS path, returns the path.
        /// </summary>
        private static string PrepareGen2FileForTransfer(string inputImage)
        {
            using (Bitmap source = TexIO.ResolveBitmap(inputImage))
            {
                if (source == null || source.Width != source.Height) return inputImage;
                using (Bitmap stretched = PrepareGen2ForTransfer(source))
                {
                    string preparedPath = inputImage + "_gen2_stretched.raw";
                    if (inputImage.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase))
                        preparedPath = inputImage + "_gen2_stretched.raw";
                    TexIO.SaveBitmap(stretched, preparedPath);
                    return preparedPath;
                }
            }
        }

        public static string GetBodyTransferMapPath(string sourceBodyType, string destBodyType, string modDirectoryHint = null)
        {
            sourceBodyType = FFXIVLooseTextureCompiler.ImageProcessing.PainterUvBridge.NormalizeBodyType(sourceBodyType);
            destBodyType = FFXIVLooseTextureCompiler.ImageProcessing.PainterUvBridge.NormalizeBodyType(destBodyType);
            if (string.IsNullOrEmpty(sourceBodyType) || string.IsNullOrEmpty(destBodyType))
                return null;
            if (string.Equals(sourceBodyType, destBodyType, StringComparison.OrdinalIgnoreCase))
                return null;

            string transferMapFilename = $"{sourceBodyType}_to_{destBodyType}_transfer.tif";
            foreach (string baseDir in GlobalPathStorage.GetResourceBaseCandidates(modDirectoryHint))
            {
                string transferMapPath = Path.Combine(baseDir, "res", "fastuvtransfer", "body", transferMapFilename);
                if (FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(transferMapPath))
                {
                    GlobalPathStorage.OriginalBaseDirectory = baseDir;
                    return transferMapPath;
                }
            }

            return null;
        }

        public static Bitmap PerformTransfer(Bitmap inputImage, string transferMapFilename)
        {
            string transferMapPath = Path.Combine(GlobalPathStorage.OriginalBaseDirectory, "res", "fastuvtransfer", "body", transferMapFilename);
            if (!FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(transferMapPath)) return null;
            if (UVTransferMap.UseGPUAcceleration)
            {
                return ComputeSharpUVTransfer.ApplyTransferMapFast(inputImage, transferMapPath, true);
            }
            return UVTransferMap.ApplyTransferMap(inputImage, transferMapPath);
        }

        public static Bitmap BiboToGen2(Bitmap inputImage) => PerformTransfer(inputImage, "bibo_to_gen2_transfer.tif");
        public static Bitmap BiboToGen3(Bitmap inputImage) => PerformTransfer(inputImage, "bibo_to_gen3_transfer.tif");
        public static Bitmap Gen3ToGen2(Bitmap inputImage) => PerformTransfer(inputImage, "gen3_to_gen2_transfer.tif");
        public static Bitmap Gen3ToBibo(Bitmap inputImage) => PerformTransfer(inputImage, "gen3_to_bibo_transfer.tif");
        public static Bitmap Gen2ToBibo(Bitmap inputImage) {
            if (inputImage == null) return null;
            int srcW = inputImage.Width;
            int srcH = inputImage.Height;
            // Gen2 content occupies the left half (or full width if 1:2).
            int halfW = (srcW == srcH) ? srcW / 2 : srcW;
            int outW = halfW * 2;
            int outH = srcH;
            // Extract left half into a temp bitmap
            var leftRect = new System.Drawing.Rectangle(0, 0, halfW, srcH);
            using (Bitmap leftHalf = new Bitmap(halfW, srcH, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (Graphics gTemp = Graphics.FromImage(leftHalf))
                {
                    gTemp.DrawImage(inputImage, new System.Drawing.Rectangle(0, 0, halfW, srcH), leftRect, System.Drawing.GraphicsUnit.Pixel);
                }
                // Create flipped copy
                using (Bitmap flipped = (Bitmap)leftHalf.Clone())
                {
                    flipped.RotateFlip(RotateFlipType.RotateNoneFlipX);
                    Bitmap output = new Bitmap(outW, outH, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    using (Graphics g = Graphics.FromImage(output))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        // Right half = original gen2 content
                        g.DrawImage(leftHalf, outW / 2, 0, halfW, srcH);
                        // Left half = mirrored gen2 content
                        g.DrawImage(flipped, 0, 0, halfW, srcH);
                    }
                    return output;
                }
            }
        }
        public static Bitmap Gen2ToGen3(Bitmap inputImage) {
            if (inputImage == null) return null;
            // If the input is square-padded (gen2 content in left half), stretch to fill 1:1
            Bitmap prepared = PrepareGen2ForTransfer(inputImage);
            Bitmap result = PerformTransfer(prepared, "gen2_to_gen3_transfer.tif");
            if (prepared != inputImage) prepared.Dispose();
            return result;
        }
        public static Bitmap OtopopToVanillaLala(Bitmap inputImage) => PerformTransfer(inputImage, "otopop_to_vanillalala_transfer.tif");
        public static Bitmap VanillaLalaToOtopop(Bitmap inputImage) => PerformTransfer(inputImage, "vanillalala_to_otopop_transfer.tif");
        public static Bitmap VanillaLalaToAsymLala(Bitmap inputImage) => PerformTransfer(inputImage, "vanillalala_to_asymlala_transfer.tif");
        public static Bitmap AsymLalaToVanillaLala(Bitmap inputImage) => PerformTransfer(inputImage, "asymlala_to_vanillalala_transfer.tif");
        public static Bitmap AsymLalaToOtopop(Bitmap inputImage) => PerformTransfer(inputImage, "asymlala_to_otopop_transfer.tif");
        public static Bitmap OtopopToAsymLala(Bitmap inputImage) => PerformTransfer(inputImage, "otopop_to_asymlala_transfer.tif");
        public static Bitmap RelalaToAsymLala(Bitmap inputImage) => PerformTransfer(inputImage, "relala_to_asymlala_transfer.tif");
        public static Bitmap AsymLalaToRelala(Bitmap inputImage) => PerformTransfer(inputImage, "asymlala_to_relala_transfer.tif");
        public static void ProcessBatches()
        {
            var batchSw = System.Diagnostics.Stopwatch.StartNew();
            // Warm the decode cache for every queued transfer input before the batches run.
            foreach (var item in gen3ToBiboBatch) DecodePrefetcher.Enqueue(item.Item1);
            foreach (var item in biboToGen3Batch) DecodePrefetcher.Enqueue(item.Item1);
            foreach (var item in biboToTbseBatch) DecodePrefetcher.Enqueue(item.Item1);
            foreach (var item in tbseToBiboBatch) DecodePrefetcher.Enqueue(item.Item1);
            foreach (var item in sheetBatch) DecodePrefetcher.Enqueue(item.Item1);
            foreach (var item in gen2ToBiboBatch) DecodePrefetcher.Enqueue(item.Item1);
            foreach (var item in gen2ToGen3Batch) DecodePrefetcher.Enqueue(item.Item1);
            foreach (var item in otopopToVanillaLalaBatch) DecodePrefetcher.Enqueue(item.Item1);
            foreach (var item in vanillaLalaToOtopopBatch) DecodePrefetcher.Enqueue(item.Item1);
            foreach (var item in vanillaLalaToAsymLalaBatch) DecodePrefetcher.Enqueue(item.Item1);
            foreach (var item in asymLalaToVanillaLalaBatch) DecodePrefetcher.Enqueue(item.Item1);
            foreach (var item in asymLalaToOtopopBatch) DecodePrefetcher.Enqueue(item.Item1);
            foreach (var item in otopopToAsymLalaBatch) DecodePrefetcher.Enqueue(item.Item1);
            foreach (var item in relalaToAsymLalaBatch) DecodePrefetcher.Enqueue(item.Item1);
            foreach (var item in asymLalaToRelalaBatch) DecodePrefetcher.Enqueue(item.Item1);
            foreach (var item in modularBatch) DecodePrefetcher.Enqueue(item.Input);
            foreach (var item in gen3ToGen2Batch) DecodePrefetcher.Enqueue(item.Item2.Replace("gen2", "bibo"));
            foreach (var item in biboToGen2Batch) DecodePrefetcher.Enqueue(item.Item1);

            foreach (var item in gen3ToBiboBatch) Gen3ToBibo(item.Item1, item.Item2);
            foreach (var item in biboToGen3Batch) BiboToGen3(item.Item1, item.Item2);
            // Cross-gender routes use the body transfer maps because there are no TBSE meshes to bake.
            foreach (var item in biboToTbseBatch) ConvertSheet(item.Item1, item.Item2, "bibo", "tbse");
            foreach (var item in tbseToBiboBatch) ConvertSheet(item.Item1, item.Item2, "tbse", "bibo");
            foreach (var item in sheetBatch) ConvertSheet(item.Item1, item.Item2, item.Item3, item.Item4);
            foreach (var item in gen2ToBiboBatch) Gen2ToBibo(item.Item1, item.Item2);
            foreach (var item in gen2ToGen3Batch) Gen2ToGen3(item.Item1, item.Item2);

            foreach (var item in otopopToVanillaLalaBatch) OtopopToVanillaLala(item.Item1, item.Item2);
            foreach (var item in vanillaLalaToOtopopBatch) VanillaLalaToOtopop(item.Item1, item.Item2);
            foreach (var item in vanillaLalaToAsymLalaBatch) VanillaLalaToAsymLala(item.Item1, item.Item2);
            foreach (var item in asymLalaToVanillaLalaBatch) AsymLalaToVanillaLala(item.Item1, item.Item2);
            foreach (var item in asymLalaToOtopopBatch) AsymLalaToOtopop(item.Item1, item.Item2);
            foreach (var item in otopopToAsymLalaBatch) OtopopToAsymLala(item.Item1, item.Item2);
            foreach (var item in relalaToAsymLalaBatch) RelalaToAsymLala(item.Item1, item.Item2);
            foreach (var item in asymLalaToRelalaBatch) AsymLalaToRelala(item.Item1, item.Item2);

            foreach (var item in modularBatch) PerformModularTransfer(item.SourceMesh, item.TargetMesh, item.Input, item.Output);

            var cutSw = System.Diagnostics.Stopwatch.StartNew();
            foreach (var item in biboToGen2Batch)
            {
                while (!FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(item.Item1))
                {
                    Thread.Sleep(100);
                }
                TexIO.SaveBitmap(ImageManipulation.CutInHalf(TexIO.ResolveBitmap(item.Item1)), item.Item2);
            }
            foreach (var item in gen3ToGen2Batch)
            {
                string preBakedFile = item.Item2.Replace("gen2", "bibo");
                while (!FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(preBakedFile))
                {
                    Thread.Sleep(100);
                }
                TexIO.SaveBitmap(ImageManipulation.CutInHalf(TexIO.ResolveBitmap(preBakedFile)), item.Item2);
            }
            cutSw.Stop();
            PerfLog.Line($"gen2Cut loops biboToGen2={biboToGen2Batch.Count} gen3ToGen2={gen3ToGen2Batch.Count} {cutSw.ElapsedMilliseconds}ms");

            batchSw.Stop();
            PerfLog.Line($"ProcessBatches total {batchSw.ElapsedMilliseconds}ms");
            ClearBatches();
        }

        public static void ClearBatches()
        {
            biboToGen2Batch.Clear();
            biboToGen3Batch.Clear();
            biboToTbseBatch.Clear();
            tbseToBiboBatch.Clear();
            gen3ToGen2Batch.Clear();
            gen3ToBiboBatch.Clear();
            gen2ToBiboBatch.Clear();
            gen2ToGen3Batch.Clear();
            otopopToVanillaLalaBatch.Clear();
            vanillaLalaToOtopopBatch.Clear();
            vanillaLalaToAsymLalaBatch.Clear();
            asymLalaToVanillaLalaBatch.Clear();
            asymLalaToOtopopBatch.Clear();
            otopopToAsymLalaBatch.Clear();
            relalaToAsymLalaBatch.Clear();
            asymLalaToRelalaBatch.Clear();
            sheetBatch.Clear();
            modularBatch.Clear();
        }

        private static void PerformTransfer(string inputImage, string outputImage, string transferMapFilename, System.Action<string, string> xnormalFallback)
        {


            string transferMapPath = Path.Combine(GlobalPathStorage.OriginalBaseDirectory, "res", "fastuvtransfer", "body", transferMapFilename);

            // If the map doesn't exist for some reason, fallback to XNormal
            if (!FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(transferMapPath))
            {
                xnormalFallback(inputImage, outputImage);
                string xnormalOutput = ImageManipulation.AddSuffix(outputImage, "_baseTexBaked");
                if (FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(xnormalOutput))
                {
                    if (FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(outputImage)) File.Delete(outputImage);
                    File.Move(xnormalOutput, outputImage);
                }
                return;
            }
            // GPU fast path: file → GPU → file, zero Bitmap overhead
            if (D3D11Backend.Enabled)
            {
                try
                {
                    if (D3D11Backend.TransferFile(inputImage, outputImage, transferMapPath))
                        return;
                }
                catch (Exception e)
                {
                    System.Diagnostics.Debug.WriteLine($"[FastUVTransfer] D3D11 transfer failed, falling back: {e.Message}");
                }
            }
            if (UVTransferMap.UseGPUAcceleration)
            {
                try
                {
                    if (ComputeSharpUVTransfer.TransferFile(inputImage, outputImage, transferMapPath))
                        return;
                }
                catch (Exception e)
                {
                    System.IO.File.WriteAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gpu_fast_transfer_error.txt"), e.ToString());
                    // Fallback to Bitmap path
                }
            }

            using (Bitmap sourceTexture = TexIO.ResolveBitmap(inputImage))
            {
                using (Bitmap result = UVTransferMap.ApplyTransferMap(sourceTexture, transferMapPath))
                {
                    TexIO.SaveBitmap(result, outputImage);
                }
            }
        }

        public static void BiboToGen2(string inputImage, string outputImage)
        {
            PerformTransfer(inputImage, outputImage, "bibo_to_gen2_transfer.tif", XNormal.BiboToGen3);
        }

        public static void BiboToGen3(string inputImage, string outputImage)
        {
            PerformTransfer(inputImage, outputImage, "bibo_to_gen3_transfer.tif", XNormal.BiboToGen3);
        }

        public static void Gen3ToGen2(string inputImage, string outputImage)
        {
            PerformTransfer(inputImage, outputImage, "gen3_to_gen2_transfer.tif", XNormal.Gen3ToBibo);
        }

        public static void Gen3ToBibo(string inputImage, string outputImage)
        {
            PerformTransfer(inputImage, outputImage, "gen3_to_bibo_transfer.tif", XNormal.Gen3ToBibo);
        }

        public static void Gen2ToBibo(string inputImage, string outputImage)
        {
            ExpandMirroredSheet(inputImage, outputImage);
        }

        public static void Gen2ToGen3(string inputImage, string outputImage)
        {
            // Pre-stretch the gen2 padded image to 1:1 before transfer map
            string preparedPath = PrepareGen2FileForTransfer(inputImage);
            PerformTransfer(preparedPath, outputImage, "gen2_to_gen3_transfer.tif", XNormal.Gen2ToGen3);
        }

        public static void OtopopToVanillaLala(string inputImage, string outputImage)
        {
            PerformTransfer(inputImage, outputImage, "otopop_to_vanilla_transfer.tif", XNormal.OtopopToVanillaLala);
        }

        public static void VanillaLalaToOtopop(string inputImage, string outputImage)
        {
            PerformTransfer(inputImage, outputImage, "vanilla_to_otopop_transfer.tif", XNormal.VanillaLalaToOtopop);
        }

        public static void VanillaLalaToAsymLala(string inputImage, string outputImage)
        {
            PerformTransfer(inputImage, outputImage, "vanilla_to_asymlala_transfer.tif", XNormal.VanillaLalaToAsymLala);
        }

        public static void AsymLalaToVanillaLala(string inputImage, string outputImage)
        {
            PerformTransfer(inputImage, outputImage, "asymlala_to_vanilla_transfer.tif", XNormal.AsymLalaToVanillaLala);
        }

        public static void AsymLalaToOtopop(string inputImage, string outputImage)
        {
            PerformTransfer(inputImage, outputImage, "asymlala_to_otopop_transfer.tif", XNormal.AsymLalaToOtopop);
        }

        public static void OtopopToAsymLala(string inputImage, string outputImage)
        {
            PerformTransfer(inputImage, outputImage, "otopop_to_asymlala_transfer.tif", XNormal.OtopopToAsymLala);
        }

        public static void RelalaToAsymLala(string inputImage, string outputImage)
        {
            PerformTransfer(inputImage, outputImage, "relala_to_asymlala_transfer.tif", XNormal.RelalaToAsymLala);
        }

        public static void AsymLalaToRelala(string inputImage, string outputImage)
        {
            PerformTransfer(inputImage, outputImage, "asymlala_to_relala_transfer.tif", XNormal.AsymLalaToRelala);
        }

        public static List<Tuple<string, string>> tbseToBiboBatch = new List<Tuple<string, string>>();

        public static bool EnableCrossGenderConversion { get; set; } = true;

        /// <summary>Whether exactly one side of the pair is a men's layout (tbse or vanillamale).</summary>
        public static bool IsCrossGenderPair(string fromSpace, string toSpace)
        {
            static bool IsMens(string s) =>
                string.Equals(s, "tbse", StringComparison.OrdinalIgnoreCase)
                || string.Equals(s, "vanillamale", StringComparison.OrdinalIgnoreCase);
            return IsMens(fromSpace) != IsMens(toSpace);
        }

        /// <summary>The doubled-space counterpart of a layout, of which a mirrored space is one half.</summary>
        private static string DoubledSpaceOf(string space)
        {
            if (string.Equals(space, "gen2", StringComparison.OrdinalIgnoreCase)) return "bibo";
            if (string.Equals(space, "vanillamale", StringComparison.OrdinalIgnoreCase)) return "tbse";
            return space?.ToLowerInvariant();
        }

        /// <summary>Whether the layout is a mirrored one-sided space.</summary>
        private static bool IsMirroredSpace(string space)
            => string.Equals(space, "gen2", StringComparison.OrdinalIgnoreCase)
            || string.Equals(space, "vanillamale", StringComparison.OrdinalIgnoreCase);

        /// <summary>The transfer maps joining two doubled spaces in order, or null when no route exists.</summary>
        private static List<string> MapHops(string fromDoubled, string toDoubled)
        {
            static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
            if (Is(fromDoubled, toDoubled)) return new List<string>();
            if ((Is(fromDoubled, "bibo") && (Is(toDoubled, "gen3") || Is(toDoubled, "tbse")))
                || (Is(toDoubled, "bibo") && (Is(fromDoubled, "gen3") || Is(fromDoubled, "tbse"))))
                return new List<string> { $"{fromDoubled}_to_{toDoubled}_transfer.tif" };
            if (Is(fromDoubled, "gen3") && Is(toDoubled, "tbse"))
                return new List<string> { "gen3_to_bibo_transfer.tif", "bibo_to_tbse_transfer.tif" };
            if (Is(fromDoubled, "tbse") && Is(toDoubled, "gen3"))
                return new List<string> { "tbse_to_bibo_transfer.tif", "bibo_to_gen3_transfer.tif" };
            return null;
        }

        /// <summary>Whether a route exists between two layout spaces, ignoring whether its maps are on disk.</summary>
        public static bool CanConvertSheet(string fromSpace, string toSpace)
        {
            if (string.IsNullOrEmpty(fromSpace) || string.IsNullOrEmpty(toSpace)) return false;
            if (string.Equals(fromSpace, toSpace, StringComparison.OrdinalIgnoreCase)) return false;
            string from = DoubledSpaceOf(fromSpace);
            string to = DoubledSpaceOf(toSpace);
            if (from == null || to == null) return false;
            return MapHops(from, to) != null;
        }

        /// <summary>Finds a body transfer map under the known resource bases, or null.</summary>
        private static string FindBodyTransferMap(string transferMapFilename, string modDirectoryHint = null)
        {
            foreach (string baseDir in GlobalPathStorage.GetResourceBaseCandidates(modDirectoryHint))
            {
                string path = Path.Combine(baseDir, "res", "fastuvtransfer", "body", transferMapFilename);
                if (FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(path))
                {
                    GlobalPathStorage.OriginalBaseDirectory = baseDir;
                    return path;
                }
            }
            return null;
        }

        /// <summary>Locates a body transfer map by file name under the known resource bases, or null.</summary>
        public static string FindBodyTransferMapFile(string transferMapFilename, string modDirectoryHint = null)
            => FindBodyTransferMap(transferMapFilename, modDirectoryHint);

        /// <summary>Whether the layout is a mirrored one-sided space (gen2 or vanillamale).</summary>
        public static bool IsMirroredLayout(string space) => IsMirroredSpace(space);

        /// <summary>
        /// The transfer map files joining two layout spaces after normalising mirrored spaces to their
        /// doubled counterparts, empty for pure affine pairs and null when no route exists.
        /// </summary>
        public static List<string> GetTransferMapRoute(string fromSpace, string toSpace)
        {
            if (string.IsNullOrEmpty(fromSpace) || string.IsNullOrEmpty(toSpace)) return null;
            string from = DoubledSpaceOf(fromSpace);
            string to = DoubledSpaceOf(toSpace);
            if (from == null || to == null) return null;
            return MapHops(from, to);
        }

        /// <summary>
        /// Applies one body transfer map to a file, returning false and writing nothing when the map is absent.
        /// </summary>
        private static bool ApplyBodyMapFile(string inputPath, string outputPath, string transferMapFilename)
        {
            string mapPath = FindBodyTransferMap(transferMapFilename);
            if (mapPath == null)
            {
                if (string.Equals(transferMapFilename, TbseTransferMaps.BiboToTbseFile, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(transferMapFilename, TbseTransferMaps.TbseToBiboFile, StringComparison.OrdinalIgnoreCase))
                {
                    TbseTransferMaps.RaiseMapsMissing(transferMapFilename);
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"[FastUVTransfer] Transfer map missing: {transferMapFilename}");
                }
                return false;
            }

            if (D3D11Backend.Enabled)
            {
                try
                {
                    if (D3D11Backend.TransferFile(inputPath, outputPath, mapPath)) return true;
                }
                catch (Exception e)
                {
                    System.Diagnostics.Debug.WriteLine($"[FastUVTransfer] D3D11 map apply failed for {transferMapFilename}: {e.Message}");
                }
            }
            if (UVTransferMap.UseGPUAcceleration)
            {
                try
                {
                    if (ComputeSharpUVTransfer.TransferFile(inputPath, outputPath, mapPath)) return true;
                }
                catch (Exception e)
                {
                    System.Diagnostics.Debug.WriteLine($"[FastUVTransfer] GPU map apply failed for {transferMapFilename}: {e.Message}");
                }
            }

            using (Bitmap sourceTexture = TexIO.ResolveBitmap(inputPath))
            {
                if (sourceTexture == null) return false;
                using (Bitmap result = UVTransferMap.ApplyTransferMap(sourceTexture, mapPath))
                {
                    TexIO.SaveBitmap(result, outputPath);
                }
            }
            return true;
        }

        /// <summary>Expands one-sided art into a doubled sheet with the art in the right half and its mirror in the left.</summary>
        public static void ExpandMirroredSheet(string inputImage, string outputImage)
        {
            using (Bitmap source = TexIO.ResolveBitmap(inputImage))
            {
                if (source == null) return;
                using (Bitmap result = ExpandMirroredSheet(source))
                {
                    if (result != null) TexIO.SaveBitmap(result, outputImage);
                }
            }
        }

        /// <summary>The in-memory expansion behind the file variant, with the caller owning the result.</summary>
        public static Bitmap ExpandMirroredSheet(Bitmap source)
        {
            if (source == null) return null;
            int srcW = source.Width;
            int srcH = source.Height;
            // Square sheets carry the content in the left half, taller ones use the full width.
            int halfW = (srcW == srcH) ? srcW / 2 : srcW;
            int outW = halfW * 2;
            int outH = srcH;
            var leftRect = new System.Drawing.Rectangle(0, 0, halfW, srcH);
            using (Bitmap content = new Bitmap(halfW, srcH, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (Graphics gTemp = Graphics.FromImage(content))
                {
                    gTemp.DrawImage(source, new System.Drawing.Rectangle(0, 0, halfW, srcH), leftRect, System.Drawing.GraphicsUnit.Pixel);
                }
                using (Bitmap flipped = (Bitmap)content.Clone())
                {
                    flipped.RotateFlip(RotateFlipType.RotateNoneFlipX);
                    Bitmap result = new Bitmap(outW, outH, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    using (Graphics g = Graphics.FromImage(result))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.DrawImage(content, outW / 2, 0, halfW, srcH);
                        g.DrawImage(flipped, 0, 0, halfW, srcH);
                    }
                    return result;
                }
            }
        }

        /// <summary>
        /// Carries art between body layout spaces, returning false and writing nothing when the route
        /// is unknown or a needed map is absent.
        /// </summary>
        public static bool ConvertSheet(string inputImage, string outputImage, string fromSpace, string toSpace)
        {
            if (string.IsNullOrEmpty(inputImage) || string.IsNullOrEmpty(outputImage)) return false;
            if (string.IsNullOrEmpty(fromSpace) || string.IsNullOrEmpty(toSpace)) return false;
            if (string.Equals(fromSpace, toSpace, StringComparison.OrdinalIgnoreCase)) return true;

            string from = DoubledSpaceOf(fromSpace);
            string to = DoubledSpaceOf(toSpace);
            if (from == null || to == null) return false;

            if (!EnableCrossGenderConversion && IsCrossGenderPair(fromSpace, toSpace)) return false;

            List<string> hops = MapHops(from, to);
            if (hops == null) return false;

            string workDir = outputImage.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase)
                ? Path.GetTempPath()
                : (Path.GetDirectoryName(outputImage) ?? Path.GetTempPath());
            string fileStem = Path.GetFileNameWithoutExtension(outputImage);
            var temps = new List<string>();
            string work = inputImage;
            try
            {
                if (IsMirroredSpace(fromSpace))
                {
                    string expanded = Path.Combine(workDir, $"{fileStem}_expand_tmp.png");
                    ExpandMirroredSheet(inputImage, expanded);
                    temps.Add(expanded);
                    work = expanded;
                }

                int hop = 0;
                foreach (string map in hops)
                {
                    string next = Path.Combine(workDir, $"{fileStem}_hop{hop}_tmp.png");
                    hop++;
                    if (!ApplyBodyMapFile(work, next, map)) return false;
                    temps.Add(next);
                    work = next;
                }

                if (IsMirroredSpace(toSpace))
                {
                    // A mirrored space is only the right half of its doubled counterpart.
                    using (Bitmap sheet = TexIO.ResolveBitmap(work))
                    {
                        if (sheet == null) return false;
                        TexIO.SaveBitmap(ImageManipulation.CutInHalf(sheet), outputImage);
                    }
                }
                else if (!string.Equals(work, inputImage, StringComparison.OrdinalIgnoreCase))
                {
                    using (Bitmap sheet = TexIO.ResolveBitmap(work))
                    {
                        if (sheet == null) return false;
                        TexIO.SaveBitmap(sheet, outputImage);
                    }
                }
                return true;
            }
            finally
            {
                foreach (string temp in temps)
                {
                    try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                }
            }
        }

        public static void BiboToTbse(string inputImage, string outputImage) => ConvertSheet(inputImage, outputImage, "bibo", "tbse");
        public static void TbseToBibo(string inputImage, string outputImage) => ConvertSheet(inputImage, outputImage, "tbse", "bibo");
        public static void Gen3ToTbse(string inputImage, string outputImage) => ConvertSheet(inputImage, outputImage, "gen3", "tbse");
        public static void TbseToGen3(string inputImage, string outputImage) => ConvertSheet(inputImage, outputImage, "tbse", "gen3");
        public static void Gen2ToTbse(string inputImage, string outputImage) => ConvertSheet(inputImage, outputImage, "gen2", "tbse");
        public static void TbseToGen2(string inputImage, string outputImage) => ConvertSheet(inputImage, outputImage, "tbse", "gen2");
        public static void BiboToVanillaMale(string inputImage, string outputImage) => ConvertSheet(inputImage, outputImage, "bibo", "vanillamale");
        public static void VanillaMaleToBibo(string inputImage, string outputImage) => ConvertSheet(inputImage, outputImage, "vanillamale", "bibo");
        public static void TbseToVanillaMale(string inputImage, string outputImage) => ConvertSheet(inputImage, outputImage, "tbse", "vanillamale");
        public static void VanillaMaleToTbse(string inputImage, string outputImage) => ConvertSheet(inputImage, outputImage, "vanillamale", "tbse");
        public static void Gen3ToVanillaMale(string inputImage, string outputImage) => ConvertSheet(inputImage, outputImage, "gen3", "vanillamale");
        public static void VanillaMaleToGen3(string inputImage, string outputImage) => ConvertSheet(inputImage, outputImage, "vanillamale", "gen3");
        public static void Gen2ToVanillaMale(string inputImage, string outputImage) => ConvertSheet(inputImage, outputImage, "gen2", "vanillamale");
        public static void VanillaMaleToGen2(string inputImage, string outputImage) => ConvertSheet(inputImage, outputImage, "vanillamale", "gen2");

        /// <summary>Whether an internal game path is a TBSE body texture rather than a plain vanilla one.</summary>
        private static bool IsTbseBodyPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string lower = path.ToLowerInvariant();
            return lower.Contains("tbse")
                || lower.Contains("_b_d") || lower.Contains("_b_n")
                || lower.Contains("_b_m") || lower.Contains("_b_s") || lower.Contains("_b_base");
        }

        public static bool GenerateBasedOnSourceBody(string internalPath, string inputPath, string outputPath)
        {
            bool wasHandled = true;

            if (internalPath.Contains("bibo"))
            {
                if (outputPath.Contains("gen2")) biboToGen2Batch.Add(new Tuple<string, string>(inputPath, outputPath));
                else if (outputPath.Contains("gen3")) biboToGen3Batch.Add(new Tuple<string, string>(inputPath, outputPath));
                else if (outputPath.Contains("tbse")) biboToTbseBatch.Add(new Tuple<string, string>(inputPath, outputPath));
                else wasHandled = false;
            }
            else if (internalPath.Contains("eve") || internalPath.Contains("gen3"))
            {
                if (outputPath.Contains("gen2")) gen3ToGen2Batch.Add(new Tuple<string, string>(inputPath, outputPath));
                else if (outputPath.Contains("bibo")) gen3ToBiboBatch.Add(new Tuple<string, string>(inputPath, outputPath));
                else if (outputPath.Contains("tbse")) sheetBatch.Add(Tuple.Create(inputPath, outputPath, "gen3", "tbse"));
                else wasHandled = false;
            }
            else if (IsTbseBodyPath(internalPath))
            {
                // TBSE paths also contain "obj/body", so this branch must precede the generic gen2 one.
                if (outputPath.Contains("bibo")) tbseToBiboBatch.Add(new Tuple<string, string>(inputPath, outputPath));
                else if (outputPath.Contains("gen3")) sheetBatch.Add(Tuple.Create(inputPath, outputPath, "tbse", "gen3"));
                else if (outputPath.Contains("gen2")) sheetBatch.Add(Tuple.Create(inputPath, outputPath, "tbse", "gen2"));
                else wasHandled = false;
            }
            else if (internalPath.Contains("body"))
            {
                if (outputPath.Contains("bibo")) gen2ToBiboBatch.Add(new Tuple<string, string>(inputPath, outputPath));
                else if (outputPath.Contains("gen3")) gen2ToGen3Batch.Add(new Tuple<string, string>(inputPath, outputPath));
                else if (outputPath.Contains("tbse")) sheetBatch.Add(Tuple.Create(inputPath, outputPath, "gen2", "tbse"));
                else wasHandled = false;
            }
            else if (internalPath.Contains("skin_otopop") || internalPath.Contains("v01_c1101b0001_g"))
            {
                if (outputPath.Contains("vanilla_lala")) otopopToVanillaLalaBatch.Add(new Tuple<string, string>(inputPath, outputPath));
                else wasHandled = false;
            }
            else if (internalPath.Contains("--c1101b0001"))
            {
                if (outputPath.Contains("otopop")) vanillaLalaToOtopopBatch.Add(new Tuple<string, string>(inputPath, outputPath));
                else wasHandled = false;
            }
            else if (internalPath.Contains("v01_c1101b0001_b"))
            {
                if (outputPath.Contains("otopop")) asymLalaToOtopopBatch.Add(new Tuple<string, string>(inputPath, outputPath));
                else if (outputPath.Contains("vanilla_lala")) asymLalaToVanillaLalaBatch.Add(new Tuple<string, string>(inputPath, outputPath));
                else if (outputPath.Contains("relala")) asymLalaToRelalaBatch.Add(new Tuple<string, string>(inputPath, outputPath));
                else wasHandled = false;
            }
            else if (internalPath.Contains("relala"))
            {
                if (outputPath.Contains("v01_c1101b0001_b")) relalaToAsymLalaBatch.Add(new Tuple<string, string>(inputPath, outputPath));
                else wasHandled = false;
            }
            else
            {
                wasHandled = false;
            }

            // --- ADDITIVE MODULAR FALLBACK FOR FACES/OTHER MESHES ---
            if (!wasHandled)
            {
                if (XNormal.TryGetMeshes(internalPath, outputPath, false, out string sourceMesh, out string targetMesh))
                {
                    modularBatch.Add(new ModularTransferJob() { SourceMesh = sourceMesh, TargetMesh = targetMesh, Input = inputPath, Output = outputPath });
                    return true;
                }
                else
                {
                    return false; // Unhandled entirely, TextureProcessor legacy path will catch it
                }
            }

            return true;
        }

        public static void PerformModularTransfer(string sourceMeshRelPath, string targetMeshRelPath, string inputImage, string outputImage, string transferMapNameOverride = null)
        {
            string sourceMeshName = Path.GetFileNameWithoutExtension(sourceMeshRelPath);
            string targetMeshName = Path.GetFileNameWithoutExtension(targetMeshRelPath);
            string transferMapName = transferMapNameOverride ?? $"{sourceMeshName}_to_{targetMeshName}_transfer.tif";

            // Note: Since this is additive for faces/extras, we can put it in a generic folder, but sticking to "body" works for now 
            // since that's where the res folder is, or we could use "dynamic". Let's use fastuvtransfer\dynamic
            string transferMapDir = Path.Combine(GlobalPathStorage.OriginalBaseDirectory, "res", "fastuvtransfer", "dynamic");
            Directory.CreateDirectory(transferMapDir);

            string transferMapPath = Path.Combine(transferMapDir, transferMapName);

            // If the map doesn't exist, generate it seamlessly using XNormal!
            // Also detect and purge maps baked with the buggy 8-bit coordinate_map.tif
            if (FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(transferMapPath))
            {
                if (IsQuantizedTransferMap(transferMapPath))
                {
                    try { File.Delete(transferMapPath); } catch { }
                }
            }
            if (!FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(transferMapPath))
            {
                XNormal.BakeTransferMap(sourceMeshRelPath, targetMeshRelPath, transferMapPath);
            }
            // GPU fast path: file → GPU → file, zero Bitmap overhead
            if (D3D11Backend.Enabled)
            {
                try
                {
                    if (D3D11Backend.TransferFile(inputImage, outputImage, transferMapPath))
                        return;
                }
                catch (Exception e)
                {
                    System.Diagnostics.Debug.WriteLine($"[FastUVTransfer] D3D11 transfer failed, falling back: {e.Message}");
                }
            }
            if (UVTransferMap.UseGPUAcceleration)
            {
                try
                {
                    if (ComputeSharpUVTransfer.TransferFile(inputImage, outputImage, transferMapPath))
                        return;
                }
                catch (Exception e)
                {
                    System.IO.File.WriteAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gpu_fast_transfer_error2.txt"), e.ToString());
                    // Fallback to Bitmap path
                }
            }

            using (Bitmap sourceTexture = TexIO.ResolveBitmap(inputImage))
            {
                using (Bitmap result = UVTransferMap.ApplyTransferMap(sourceTexture, transferMapPath))
                {
                    TexIO.SaveBitmap(result, outputImage);
                }
            }
        }

        /// <summary>
        /// Detects transfer maps that were baked from an 8-bit quantized coordinate map.
        /// In such maps, R and G values are exact multiples of 257 (0, 257, 514, ..., 65535).
        /// </summary>
        private static bool IsQuantizedTransferMap(string transferMapPath)
        {
            try
            {
                using (var image = SixLabors.ImageSharp.Image.Load<SixLabors.ImageSharp.PixelFormats.Rgba64>(transferMapPath))
                {
                    int eightBitCount = 0;
                    int sampleCount = 0;
                    int target = 200;

                    image.ProcessPixelRows(accessor =>
                    {
                        int step = Math.Max(1, accessor.Height / 20);
                        for (int y = 0; y < accessor.Height && sampleCount < target; y += step)
                        {
                            var row = accessor.GetRowSpan(y);
                            int xStep = Math.Max(1, accessor.Width / 10);
                            for (int x = 0; x < accessor.Width && sampleCount < target; x += xStep)
                            {
                                var pixel = row[x];
                                if (pixel.A < 100) continue;
                                sampleCount++;
                                if (pixel.R % 257 == 0 && pixel.G % 257 == 0)
                                    eightBitCount++;
                            }
                        }
                    });

                    return sampleCount > 50 && (float)eightBitCount / sampleCount > 0.95f;
                }
            }
            catch
            {
                return false;
            }
        }

    }
}



