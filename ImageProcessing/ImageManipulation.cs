using FFXIVLooseTextureCompiler.Export;
using KVImage;
using LooseTextureCompilerCore;
using LooseTextureCompilerCore.Export;
using Lumina.Data.Files;
using Penumbra.GameData.Files.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using SixLabors.ImageSharp.Processing.Processors.Transforms;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Numerics;
using Color = System.Drawing.Color;
using Point = System.Drawing.Point;
using Rectangle = System.Drawing.Rectangle;

namespace FFXIVLooseTextureCompiler.ImageProcessing {
    public class ImageManipulation {
        public static Bitmap[] DivideImageVertically(Bitmap startingImage, int divisions) {
            List<Bitmap> bitmaps = new List<Bitmap>();
            int dividedHeight = startingImage.Height / divisions;
            for (int i = 0; i < divisions; i++) {
                var newImage = TexIO.BitmapToImageSharp(startingImage).Clone(x => x.Crop(
                  new SixLabors.ImageSharp.Rectangle(new SixLabors.ImageSharp.Point(0, i * dividedHeight), new SixLabors.ImageSharp.Size(startingImage.Width, dividedHeight))));
                bitmaps.Add(TexIO.ImageSharpToBitmap(newImage));
            }
            return bitmaps.ToArray();
        }
        public static Bitmap[] DivideImageHorizontally(Bitmap startingImage, int divisions) {
            List<Bitmap> bitmaps = new List<Bitmap>();
            int dividedWidth = startingImage.Width / divisions;
            for (int i = 0; i < divisions; i++) {
                var newImage = TexIO.BitmapToImageSharp(startingImage).Clone(x => x.Crop(
                  new SixLabors.ImageSharp.Rectangle(new SixLabors.ImageSharp.Point(i * dividedWidth, 0), new SixLabors.ImageSharp.Size(dividedWidth, startingImage.Height))));
                bitmaps.Add(TexIO.ImageSharpToBitmap(newImage));
            }
            return bitmaps.ToArray();
        }
        public static Bitmap Crop(Bitmap startingImage, Vector2 size, Vector2 location = new Vector2()) {
            var newImage = TexIO.BitmapToImageSharp(startingImage).Clone(x => x.Crop(
            new SixLabors.ImageSharp.Rectangle(new SixLabors.ImageSharp.Point((int)location.X, (int)location.Y), new SixLabors.ImageSharp.Size((int)size.X, (int)size.Y))));
            return TexIO.ImageSharpToBitmap(newImage);
        }
        public enum UVMapType {
            Base,
            Normal,
            Mask,
            Glow
        }
        public static UVMapType UVMapTypeClassifier(string texture) {
            return UVMapTypeClassifier(TexIO.ResolveBitmap(texture));
        }
        public static UVMapType UVMapTypeClassifier(Bitmap image) {
            LockBitmap source = new LockBitmap(image);
            source.LockBits();
            Color uvMapTest = source.GetPixel(0, 0);
            Color uvMapTest2 = source.GetPixel(image.Width - 1, image.Height - 1);
            source.UnlockBits();
            if (uvMapTest.B >= 250 && uvMapTest2.B >= 250 && 
                uvMapTest.R >= 100 && uvMapTest.R <= 155 && uvMapTest2.R >= 100 && uvMapTest2.R <= 155 && 
                uvMapTest.G >= 100 && uvMapTest.G <= 155 && uvMapTest2.G >= 100 && uvMapTest2.G <= 155) {
                return UVMapType.Normal;
            } else if (uvMapTest.B == 152 && uvMapTest2.B == 152) {
                return UVMapType.Mask;
            } else if ((uvMapTest.A > 50 && uvMapTest2.A > 50) && uvMapTest.B < 5 && uvMapTest2.B < 5 && uvMapTest.R < 5 && uvMapTest2.R < 5 && uvMapTest.G < 5 && uvMapTest2.G < 5) {
                return UVMapType.Glow;
            } else {
                return UVMapType.Base;
            }
        }
        public enum BodyUVType {
            None,
            Gen2,
            Bibo,
            Gen3,
        }

        public static bool HasTextIdentifiers(string file) {
            if (string.IsNullOrEmpty(file)) return false;
            string fileName = Path.GetFileNameWithoutExtension(file).ToLower();
            if (fileName.Contains("bibo") || fileName.Contains("b+")) return true;
            if (fileName.Contains("gen3") || System.Text.RegularExpressions.Regex.IsMatch(fileName, @"(^|[^a-z])eve([^a-z]|$)")) return true;
            if (fileName.Contains("tbse")) return true;
            if (fileName.Contains("gen2") || fileName.Contains("body") || fileName.Contains("mata")) return true;
            return false;
        }

        public static string IdentifyUV(string file) {
            if (string.IsNullOrEmpty(file)) return "";
            string fileName = Path.GetFileNameWithoutExtension(file).ToLower();
            string sourceUV = "";
            if (fileName.Contains("bibo") || fileName.Contains("b+")) sourceUV = "bibo";
            else if (fileName.Contains("gen3") || fileName.Contains("eve")) sourceUV = "gen3";
            else if (fileName.Contains("tbse")) sourceUV = "tbse";
            else if (fileName.Contains("gen2") || fileName.Contains("body") || fileName.Contains("mata")) sourceUV = "gen2";

            if (string.IsNullOrEmpty(sourceUV)) {
                switch (FemaleBodyUVClassifier(file)) {
                    case BodyUVType.Bibo: sourceUV = "bibo"; break;
                    case BodyUVType.Gen3: sourceUV = "gen3"; break;
                    case BodyUVType.Gen2: sourceUV = "gen2"; break;
                }
            }
            return sourceUV;
        }

        public static string IdentifyTargetUV(string internalBasePath) {
            string targetUV = "";
            if (string.IsNullOrEmpty(internalBasePath)) return targetUV;
            string lowerPath = internalBasePath.ToLower();
            if (lowerPath.Contains("v01_c1101b0001_g") || lowerPath.Contains("skin_otopop")) targetUV = "otopop";
            else if (lowerPath.Contains("v01_c1101b0001_b") || lowerPath.Contains("asymlala")) targetUV = "asymlala";
            else if (lowerPath.Contains("--c1101b0001") || lowerPath.Contains("vanilla_lala")) targetUV = "vanillalala";
            else if (lowerPath.Contains("relala")) targetUV = "relala";
            else if (lowerPath.Contains("_b_d") || lowerPath.Contains("_b_base") || lowerPath.Contains("tbse")) targetUV = "tbse";
            else if (lowerPath.Contains("bibo") || lowerPath.Contains("b+")) targetUV = "bibo";
            else if (lowerPath.Contains("gen3") || System.Text.RegularExpressions.Regex.IsMatch(lowerPath, @"(^|[^a-z])eve([^a-z]|$)")) targetUV = "gen3";
            else if (lowerPath.Contains("0101") || lowerPath.Contains("vanilla_male")) targetUV = "vanillamale"; 
            else if (lowerPath.Contains("body") || lowerPath.Contains("mata") || lowerPath.Contains("gen2"))  targetUV = "gen2";
            return targetUV;
        }

        public static BodyUVType FemaleBodyUVClassifier(string texture) {
            return FemaleBodyUVClassifier(TexIO.ResolveBitmap(texture));
        }
        public static BodyUVType FemaleBodyUVClassifier(Bitmap image) {
            if (image.Width == image.Height / 2) {
                return BodyUVType.Gen2;
            } else {
                LockBitmap source = new LockBitmap(image);
                source.LockBits();
                float yPos = 0.244140625f * image.Height;
                int center = image.Width / 2;
                Color firstPixel = source.GetPixel(center, (int)yPos);
                Color secondPixel = source.GetPixel(center, (int)yPos + 1);
                source.UnlockBits();
                if (firstPixel.A == 0) {
                    return BodyUVType.None;
                } else if (firstPixel.ToArgb() == secondPixel.ToArgb()) {
                    return BodyUVType.Bibo;
                } else {
                    return BodyUVType.Gen3;
                }
            }
        }
        public static Color CalculateMajorityColour(Bitmap file) {
            System.Collections.Concurrent.ConcurrentDictionary<int, int> colours = new System.Collections.Concurrent.ConcurrentDictionary<int, int>();
            LockBitmap source = new LockBitmap(file);
            source.LockBits();
             int __safe_width_file = file.Width;
             int __safe_height_file = file.Height;
            System.Threading.Tasks.Parallel.For(0, __safe_height_file, y => {
                for (int x = 0; x < __safe_width_file; x++) {
                    Color sourcePixel = source.GetPixel(x, y);
                    if (sourcePixel.A > 20 && (sourcePixel.R > 50 || sourcePixel.G > 50 || sourcePixel.B > 50)) {
                        int value = sourcePixel.ToArgb();
                        colours.AddOrUpdate(value, 1, (key, oldValue) => oldValue + 1);
                    }
                }
            });
            ;
            source.UnlockBits();
            int index = 0;
            int lastCount = 0;
            for (int i = 0; i < colours.Values.Count; i++) {
                var element = colours.Values.ElementAt(i);
                if (element > lastCount) {
                    lastCount = element;
                    index = i;
                }
            }
            try {
                return Color.FromArgb(colours.Keys.ElementAt(index));
            } catch {
                return Color.Black;
            }
        }
        public static Bitmap BoostAboveThreshold(Bitmap file, int threshhold) {
            Bitmap d3d11 = TryD3D11(() => D3D11Backend.BoostAboveThreshold(file, threshhold));
            if (d3d11 != null) return d3d11;
            try {
                return ComputeSharpImageManipulation.BoostAboveThresholdGpu(file, threshhold);
            } catch (Exception ex) {
                System.Diagnostics.Debug.WriteLine($"[ImageManipulation.BoostAboveThreshold] GPU failed, falling back to CPU: {ex.Message}");
            }
            Bitmap image = TexIO.NewBitmap(file);
            LockBitmap source = new LockBitmap(image);
            source.LockBits();
             int __safe_width_image = image.Width;
             int __safe_height_image = image.Height;
            System.Threading.Tasks.Parallel.For(0, __safe_height_image, y => {
                for (int x = 0; x < __safe_width_image; x++) {
                    Color sourcePixel = source.GetPixel(x, y);
                    Color col = Color.FromArgb(sourcePixel.A,
                        FlattenToThreshold(sourcePixel.R, threshhold),
                        FlattenToThreshold(sourcePixel.G, threshhold),
                        FlattenToThreshold(sourcePixel.B, threshhold));
                    source.SetPixel(x, y, col);
                }
            });
            ;
            source.UnlockBits();
            return image;
        }

        public static void BulkDDSToPng(IEnumerable<string> paths) {
            foreach (string path in paths) {
                if (path.EndsWith(".dds")) {
                    TexIO.SaveBitmap(TexIO.ResolveBitmap(path), ImageManipulation.ReplaceExtension(path, ".png"));
                }
            }
        }

        private static int FlattenToThreshold(float colourValue, float threshhold) {
            float nextPixel = ((colourValue / 255f) * (255 - threshhold)) + threshhold;
            if (nextPixel > 255f) {
                nextPixel = (nextPixel - 255f) + threshhold;
            }
            return (int)nextPixel;
        }

        public static Bitmap SanitizeArtifacts(Bitmap file) {
            Bitmap d3d11 = TryD3D11(() => D3D11Backend.SanitizeArtifacts(file));
            if (d3d11 != null) return d3d11;
            try {
                return ComputeSharpImageManipulation.SanitizeArtifactsGpu(file);
            } catch (Exception ex) {
                System.Diagnostics.Debug.WriteLine($"[ImageManipulation.SanitizeArtifacts] GPU failed, falling back to CPU: {ex.Message}");
            }
            Bitmap image = TexIO.NewBitmap(file);
            LockBitmap source = new LockBitmap(image);
            source.LockBits();
             int __safe_width_image = image.Width;
             int __safe_height_image = image.Height;
            System.Threading.Tasks.Parallel.For(0, __safe_height_image, y => {
                for (int x = 0; x < __safe_width_image; x++) {
                    Color sourcePixel = source.GetPixel(x, y);
                    if (sourcePixel.A < 255) {
                        Color col = Color.FromArgb(0, sourcePixel.R, sourcePixel.G, sourcePixel.B);
                        source.SetPixel(x, y, col);
                    }
                }
            });
            ;
            source.UnlockBits();
            return image;
        }
        public static Bitmap Resize(Bitmap file, int width, int height) {
            return TexIO.Resize(file, width, height);
        }
        public static Bitmap CutInHalf(Bitmap file) {
            return file.Clone(new Rectangle(file.Width / 2, 0, file.Width / 2, file.Height), PixelFormat.Format32bppArgb);
        }

        public static Bitmap InvertImage(Bitmap file) {
            Bitmap d3d11 = TryD3D11(() => D3D11Backend.InvertImage(file));
            if (d3d11 != null) return d3d11;
            try {
                return ComputeSharpImageManipulation.InvertImageGpu(file);
            } catch (Exception ex) {
                System.Diagnostics.Debug.WriteLine($"[ImageManipulation.InvertImage] GPU failed, falling back to CPU: {ex.Message}");
            }
            Bitmap invertedImage = TexIO.NewBitmap(file);
            using (LockBitmap invertedBits = new LockBitmap(invertedImage)) {
                 int __safe_width_invertedBits = invertedBits.Width;
                 int __safe_height_invertedBits = invertedBits.Height;
                System.Threading.Tasks.Parallel.For(0, __safe_height_invertedBits, y => {
                    for (int x = 0; x < __safe_width_invertedBits; x++) {
                        Color invertedPixel = invertedBits.GetPixel(x, y);
                        invertedPixel = Color.FromArgb(invertedPixel.A, (255 - invertedPixel.R), (255 - invertedPixel.G), (255 - invertedPixel.B));
                        invertedBits.SetPixel(x, y, invertedPixel);
                    }
                });
            }
            return invertedImage;
        }

        public static Bitmap ResizeAndMerge(Bitmap target, Bitmap source) {
            Bitmap image = new Bitmap(target);
            Graphics g = Graphics.FromImage(image);
            g.DrawImage(source, 0, 0, target.Width, target.Height);
            return image;
        }
        public static Bitmap ExtractTransparency(Bitmap file) {
            Bitmap image = TexIO.NewBitmap(file);
            LockBitmap source = new LockBitmap(image);
            source.LockBits();
             int __safe_width_image = image.Width;
             int __safe_height_image = image.Height;
            System.Threading.Tasks.Parallel.For(0, __safe_height_image, y => {
                for (int x = 0; x < __safe_width_image; x++) {
                    Color sourcePixel = source.GetPixel(x, y);
                    Color col = Color.FromArgb(255, sourcePixel.A, sourcePixel.A, sourcePixel.A);
                    source.SetPixel(x, y, col);
                }
            });
            ;
            source.UnlockBits();
            return image;
        }
        public static Bitmap ReplaceBlackWithBackingImage(Bitmap file, Bitmap backingImage) {
            Bitmap image = TexIO.NewBitmap(file);
            LockBitmap source = new LockBitmap(image);
            Bitmap backingImageCopy = new Bitmap(backingImage);
            LockBitmap backingImageSource = new LockBitmap(backingImageCopy);
            source.LockBits();
             int __safe_width_image = image.Width;
             int __safe_height_image = image.Height;
            System.Threading.Tasks.Parallel.For(0, __safe_height_image, y => {
                for (int x = 0; x < __safe_width_image; x++) {
                    Color sourcePixel = source.GetPixel(x, y);
                    Color backingPixel = backingImageSource.GetPixel(x, y);
                    if (sourcePixel.A < 200) {
                        Color col = Color.FromArgb(sourcePixel.A, backingPixel.R, backingPixel.G, backingPixel.B);
                        source.SetPixel(x, y, col);
                    }
                }
            });
            ;
            source.UnlockBits();
            return image;
        }
        public static Bitmap ExtractRGB(Bitmap file, bool isNormal = false) {
            if (!isNormal) {
                Bitmap d3d11 = TryD3D11(() => D3D11Backend.ExtractRGB(file));
                if (d3d11 != null) return d3d11;
                try {
                    return ComputeSharpImageManipulation.ExtractRGBGpu(file);
                } catch (Exception ex) {
                    System.Diagnostics.Debug.WriteLine($"[ImageManipulation.ExtractRGB] GPU failed, falling back to CPU: {ex.Message}");
                }
            }
            Bitmap image = TexIO.NewBitmap(file);
            LockBitmap source = new LockBitmap(image);
            source.LockBits();
             int __safe_width_image = image.Width;
             int __safe_height_image = image.Height;
            System.Threading.Tasks.Parallel.For(0, __safe_height_image, y => {
                for (int x = 0; x < __safe_width_image; x++) {
                    Color sourcePixel = source.GetPixel(x, y);
                    Color col = Color.FromArgb(255, sourcePixel.R, sourcePixel.G, sourcePixel.B);
                    if (isNormal) {
                        if (sourcePixel.R == 0 && sourcePixel.G == 0 & sourcePixel.B == 0) {
                            col = Color.FromArgb(255, 127, 128, 255);
                        }
                    }
                    source.SetPixel(x, y, col);
                }
            });
            ;
            source.UnlockBits();
            return image;
        }
        public static Bitmap ExtractRed(Bitmap file) {
            Bitmap d3d11 = TryD3D11(() => D3D11Backend.ExtractRed(file));
            if (d3d11 != null) return d3d11;
            try {
                return ComputeSharpImageManipulation.ExtractRedGpu(file);
            } catch (Exception ex) {
                System.Diagnostics.Debug.WriteLine($"[ImageManipulation.ExtractRed] GPU failed, falling back to CPU: {ex.Message}");
            }
            Bitmap image = TexIO.NewBitmap(file);
            LockBitmap source = new LockBitmap(image);
            source.LockBits();
             int __safe_width_image = image.Width;
             int __safe_height_image = image.Height;
            System.Threading.Tasks.Parallel.For(0, __safe_height_image, y => {
                for (int x = 0; x < __safe_width_image; x++) {
                    Color sourcePixel = source.GetPixel(x, y);
                    Color col = Color.FromArgb(255, sourcePixel.R, sourcePixel.R, sourcePixel.R);
                    source.SetPixel(x, y, col);
                }
            });
            ;
            source.UnlockBits();
            return image;
        }
        public static Bitmap ExtractGreen(Bitmap file) {
            Bitmap d3d11 = TryD3D11(() => D3D11Backend.ExtractGreen(file));
            if (d3d11 != null) return d3d11;
            try {
                return ComputeSharpImageManipulation.ExtractGreenGpu(file);
            } catch (Exception ex) {
                System.Diagnostics.Debug.WriteLine($"[ImageManipulation.ExtractGreen] GPU failed, falling back to CPU: {ex.Message}");
            }
            Bitmap image = TexIO.NewBitmap(file);
            LockBitmap source = new LockBitmap(image);
            source.LockBits();
             int __safe_width_image = image.Width;
             int __safe_height_image = image.Height;
            System.Threading.Tasks.Parallel.For(0, __safe_height_image, y => {
                for (int x = 0; x < __safe_width_image; x++) {
                    Color sourcePixel = source.GetPixel(x, y);
                    Color col = Color.FromArgb(255, sourcePixel.G, sourcePixel.G, sourcePixel.G);
                    source.SetPixel(x, y, col);
                }
            });
            ;
            source.UnlockBits();
            return image;
        }

        public static Bitmap GenerateFaceMulti(Bitmap file, bool asym) {
            Bitmap image = new Bitmap(Grayscale.MakeGrayscale(file));
            LockBitmap source = new LockBitmap(image);
            bool isEqualWidthAndHeight = file.Width == file.Height;
            float lipAreaWidth = (isEqualWidthAndHeight ? 0.125f : 0.25f) * (float)file.Width;
            Rectangle rectangle = new Rectangle(
                (int)(asym ? ((file.Width / 2) - (lipAreaWidth)) : 0),
                (int)(0.6f * (float)file.Height),
                (int)(lipAreaWidth * (asym ? 2 : 1)),
                (int)(0.8f * (float)file.Height));
            source.LockBits();
             int __safe_width_image = image.Width;
             int __safe_height_image = image.Height;
            System.Threading.Tasks.Parallel.For(0, __safe_height_image, y => {
                for (int x = 0; x < __safe_width_image; x++) {
                    Color sourcePixel = source.GetPixel(x, y);
                    bool insideRectangle = rectangle.Contains(x, y);
                    Color col = insideRectangle ?
                        Color.FromArgb(255,
                        Math.Clamp(sourcePixel.G < 135 ? 255 : sourcePixel.G + 100, 0, 255),
                        Math.Clamp(sourcePixel.G < 135 ? 180 : 126, 0, 255),
                        Math.Clamp(sourcePixel.G < 135 ? 255 : (sourcePixel.G < 20 ? sourcePixel.G : 0), 0, 255))
                        : Color.FromArgb(255,
                        Math.Clamp(sourcePixel.G < 40 ? 130 : sourcePixel.G + 100, 0, 255),
                        Math.Clamp((sourcePixel.G < 40 && sourcePixel.G > 20 ? sourcePixel.G + 120
                        : (sourcePixel.G < 20 ? sourcePixel.G : 126)), 0, 255), 0);
                    source.SetPixel(x, y, col);
                }
            });
            ;
            source.UnlockBits();
            return image;
        }
        public static Bitmap GenerateSkinMulti(Bitmap file) {
            Bitmap image = new Bitmap(Grayscale.MakeGrayscale(file));
            LockBitmap source = new LockBitmap(image);
            source.LockBits();
             int __safe_width_image = image.Width;
             int __safe_height_image = image.Height;
            System.Threading.Tasks.Parallel.For(0, __safe_height_image, y => {
                for (int x = 0; x < __safe_width_image; x++) {
                    Color sourcePixel = source.GetPixel(x, y);
                    Color col = Color.FromArgb(255,
                        Math.Clamp(sourcePixel.G < 40 ? 130 : sourcePixel.G + 100, 0, 255),
                        Math.Clamp(sourcePixel.G < 40 && sourcePixel.G > 20 ? sourcePixel.G + 120 :
                        (sourcePixel.G < 20 ? sourcePixel.G : 126), 0, 255), 0);
                    source.SetPixel(x, y, col);
                }
            });
            ;
            source.UnlockBits();
            return image;
        }

        public static Bitmap ExtractBlue(Bitmap file) {
            Bitmap d3d11 = TryD3D11(() => D3D11Backend.ExtractBlue(file));
            if (d3d11 != null) return d3d11;
            try {
                return ComputeSharpImageManipulation.ExtractBlueGpu(file);
            } catch (Exception ex) {
                System.Diagnostics.Debug.WriteLine($"[ImageManipulation.ExtractBlue] GPU failed, falling back to CPU: {ex.Message}");
            }
            Bitmap image = TexIO.NewBitmap(file);
            LockBitmap source = new LockBitmap(image);
            source.LockBits();
             int __safe_width_image = image.Width;
             int __safe_height_image = image.Height;
            System.Threading.Tasks.Parallel.For(0, __safe_height_image, y => {
                for (int x = 0; x < __safe_width_image; x++) {
                    Color sourcePixel = source.GetPixel(x, y);
                    Color col = Color.FromArgb(255, sourcePixel.B, sourcePixel.B, sourcePixel.B);
                    source.SetPixel(x, y, col);
                }
            });
            ;
            source.UnlockBits();
            return image;
        }

        public static Bitmap LipCorrection(Bitmap correctionMap, Bitmap file, bool blurResult) {
            Bitmap image = TexIO.NewBitmap(file);
            Bitmap correctionImage = new Bitmap(correctionMap, (int)((float)image.Height * 0.5f), image.Height);
            LockBitmap source = new LockBitmap(image);
            LockBitmap correctionSource = new LockBitmap(correctionImage);
            Color[] xColors = new Color[correctionMap.Width];
            source.LockBits();
            correctionSource.LockBits();
            Color correctionColor = Color.White;
             int __safe_width_correctionImage = correctionImage.Width;
             int __safe_height_correctionImage = correctionImage.Height;
            System.Threading.Tasks.Parallel.For(0, __safe_height_correctionImage, y => {
                for (int x = 0; x < __safe_width_correctionImage; x++) {
                    Color correctionPixel = correctionSource.GetPixel(x, y);
                    Color sourcePixel = source.GetPixel(x, y);
                    if (correctionPixel.B == 0 && correctionPixel.R == 0 && correctionPixel.G == 255 && correctionPixel.A == 255) {
                        correctionColor = Color.FromArgb(sourcePixel.A, sourcePixel.R, sourcePixel.G, sourcePixel.B);
                        correctionSource.SetPixel(x, y, xColors[x]);
                    }
                    if (correctionPixel.B == 255 && correctionPixel.R == 0 && correctionPixel.G == 0 && correctionPixel.A == 255) {
                        xColors[x] = Color.FromArgb(sourcePixel.A, sourcePixel.R, sourcePixel.G, sourcePixel.B);
                        correctionSource.SetPixel(x, y, xColors[x]);
                    } else if (correctionPixel.R == 255 && correctionPixel.G == 0 && correctionPixel.G == 0 && correctionPixel.A == 255) {
                        correctionSource.SetPixel(x, y, x > 165 ? xColors[x] : correctionColor);
                    } else {
                        correctionSource.SetPixel(x, y, Color.FromArgb(0, sourcePixel.R, sourcePixel.G, sourcePixel.B));
                    }
                }
            });
            ;
            source.UnlockBits();
            correctionSource.UnlockBits();
            if (blurResult) {
                var blur = new GaussianBlur(correctionImage);
                var blurredLips = blur.Process(12);
                return blurredLips;
            } else {
                return correctionImage;
            }
        }
        public static Bitmap EyeCorrection(Bitmap correctionMap, Bitmap file, bool blurResult) {
            Bitmap image = TexIO.NewBitmap(file);
            Bitmap correctionImage = new Bitmap(correctionMap, (int)((float)image.Height * 0.5f), image.Height);
            LockBitmap source = new LockBitmap(image);
            LockBitmap correctionSource = new LockBitmap(correctionImage);
            Color[] xColors = new Color[correctionMap.Width];
            source.LockBits();
            correctionSource.LockBits();
            Color correctionColor = Color.White;
            for (int y = correctionImage.Height - 1; y > 0; y--) {
                for (int x = correctionImage.Width - 1; x > 0; x--) {
                    Color correctionPixel = correctionSource.GetPixel(x, y);
                    Color sourcePixel = source.GetPixel(x, y);
                    if (correctionPixel.B == 0 && correctionPixel.R == 0 && correctionPixel.G == 255 && correctionPixel.A == 255) {
                        correctionColor = Color.FromArgb(sourcePixel.A, sourcePixel.R, sourcePixel.G, sourcePixel.B);
                        correctionSource.SetPixel(x, y, xColors[x]);
                    }
                    if (correctionPixel.B == 255 && correctionPixel.R == 0 && correctionPixel.G == 0 && correctionPixel.A == 255) {
                        xColors[x] = Color.FromArgb(sourcePixel.A, sourcePixel.R, sourcePixel.G, sourcePixel.B);
                        correctionSource.SetPixel(x, y, xColors[x]);
                    } else if (correctionPixel.R == 255 && correctionPixel.G == 0 && correctionPixel.G == 0 && correctionPixel.A == 255) {
                        correctionSource.SetPixel(x, y, x > 165 ? xColors[x] : correctionColor);
                    } else {
                        correctionSource.SetPixel(x, y, Color.FromArgb(0, sourcePixel.R, sourcePixel.G, sourcePixel.B));
                    }
                }
            }
            ;
            source.UnlockBits();
            correctionSource.UnlockBits();
            if (blurResult) {
                var blur = new GaussianBlur(correctionImage);
                var blurredEye = blur.Process(3);
                return blurredEye;
            } else {
                return correctionImage;
            }
        }

        public static Bitmap Blur(Bitmap image, Rectangle rectangle, Int32 blurSize) {
            Bitmap blurred = new Bitmap(image.Width, image.Height);

            // make an exact copy of the bitmap provided
            using (Graphics graphics = Graphics.FromImage(blurred)) {
                graphics.DrawImage(image, new Rectangle(0, 0, image.Width, image.Height),
                    new Rectangle(0, 0, image.Width, image.Height), GraphicsUnit.Pixel);
            }
            // look at every pixel in the blur rectangle
            for (int xx = rectangle.X; xx < rectangle.X + rectangle.Width; xx++) {
                for (int yy = rectangle.Y; yy < rectangle.Y + rectangle.Height; yy++) {
                    int avgA = 0, avgR = 0, avgG = 0, avgB = 0;
                    int blurPixelCount = 0;

                    // average the color of the red, green and blue for each pixel in the
                    // blur size while making sure you don't go outside the image bounds
                    for (int x = xx; (x < xx + blurSize && x < image.Width); x++) {
                        for (int y = yy; (y < yy + blurSize && y < image.Height); y++) {
                            Color pixel = image.GetPixel(x, y);
                            avgA += pixel.A;
                            avgR += pixel.R;
                            avgG += pixel.G;
                            avgB += pixel.B;

                            blurPixelCount++;
                        }
                    }
                    avgA = avgA / blurPixelCount;
                    avgR = avgR / blurPixelCount;
                    avgG = avgG / blurPixelCount;
                    avgB = avgB / blurPixelCount;

                    // now that we know the average for the blur size, set each pixel to that color
                    for (int x = xx; x < xx + blurSize && x < image.Width && x < rectangle.Width; x++) {
                        for (int y = yy; y < yy + blurSize && y < image.Height && y < rectangle.Height; y++) {
                            blurred.SetPixel(x, y, Color.FromArgb(avgA, avgR, avgG, avgB));
                        }
                    }
                }
            }

            return blurred;
        }

        public static Bitmap ExtractAlpha(Bitmap file) {
            Bitmap d3d11 = TryD3D11(() => D3D11Backend.ExtractAlpha(file));
            if (d3d11 != null) return d3d11;
            try {
                return ComputeSharpImageManipulation.ExtractAlphaGpu(file);
            } catch (Exception ex) {
                System.Diagnostics.Debug.WriteLine($"[ImageManipulation.ExtractAlpha] GPU failed, falling back to CPU: {ex.Message}");
            }
            Bitmap image = TexIO.NewBitmap(file);
            LockBitmap source = new LockBitmap(image);
            source.LockBits();
             int __safe_width_image = image.Width;
             int __safe_height_image = image.Height;
            System.Threading.Tasks.Parallel.For(0, __safe_height_image, y => {
                for (int x = 0; x < __safe_width_image; x++) {
                    Color sourcePixel = source.GetPixel(x, y);
                    Color col = Color.FromArgb(255, sourcePixel.A, sourcePixel.A, sourcePixel.A);
                    source.SetPixel(x, y, col);
                }
            });
            ;
            source.UnlockBits();
            return image;
        }

        public static Bitmap GenerateXNormalTranslationMap() {
            Bitmap image = new Bitmap(4096, 4096);
            using (LockBitmap bitmap = new LockBitmap(image)) {
                int i = int.MinValue;
                for (int x = 0; x < bitmap.Width; x++) {
                     int __safe_width_bitmap = bitmap.Width;
                     int __safe_height_bitmap = bitmap.Height;
                    System.Threading.Tasks.Parallel.For(0, __safe_height_bitmap, y => {
                        // Set to some colour
                        Color color = Color.FromArgb(i);
                        color = Color.FromArgb(255, color.R, color.G, color.B);
                        bitmap.SetPixel(x, y, color);
                        i++;
                    });
                }
            }
            return image;
        }

        public static Bitmap BitmapToEyeMulti(Bitmap image, string baseDirectory = null) {
            string gloss = Path.Combine(!string.IsNullOrEmpty(baseDirectory) ? baseDirectory
                : GlobalPathStorage.OriginalBaseDirectory, "res\\textures\\eyes\\gloss.png");
            string template = Path.Combine(!string.IsNullOrEmpty(baseDirectory) ? baseDirectory
                : GlobalPathStorage.OriginalBaseDirectory, "res\\textures\\eyes\\template.png");
            Bitmap canvas = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppArgb);
            Bitmap newEye = Brightness.BrightenImage(Grayscale.MakeGrayscale(image), 1.0f, 1.1f, 1);

            Graphics graphics = Graphics.FromImage(canvas);
            graphics.Clear(Color.Black);
            Bitmap white = new Bitmap(image.Width, image.Height);
            graphics = Graphics.FromImage(white);
            graphics.Clear(Color.White);

            graphics = Graphics.FromImage(canvas);
            graphics.DrawImage(new Bitmap(newEye), 0, 0, image.Width, image.Height);
            graphics.DrawImage(new Bitmap(template), 0, 0, image.Width, image.Height);

            return MergeGrayscalesToRGBA(canvas, new Bitmap(new Bitmap(gloss), image.Width, image.Height), white, new Bitmap(white));
        }

        public static Bitmap BitmapToEyeMaskDawntrail(Bitmap image, bool scaleTexture, string baseDirectory = null) {
            int enforcedSize = 2048;
            string template = Path.Combine(!string.IsNullOrEmpty(baseDirectory) ? baseDirectory
                : GlobalPathStorage.OriginalBaseDirectory, "res\\textures\\eyes\\mask.png");
            if (!File.Exists(template)) {
                throw new FileNotFoundException(
                    $"Eye mask template not found at '{template}'. " +
                    "Please ensure the application's 'res' folder is intact.", template);
            }
            Bitmap canvas = new Bitmap(enforcedSize, enforcedSize, PixelFormat.Format32bppArgb);
            using (Bitmap newEye = Brightness.BrightenImage(Grayscale.MakeGrayscale(image), 0.8f, 1.5f, 1))
            using (Bitmap white = new Bitmap(enforcedSize, enforcedSize))
            using (Bitmap black = new Bitmap(enforcedSize, enforcedSize))
            using (Bitmap bitmapTemplate = new Bitmap(template)) {
                using (Graphics graphics = Graphics.FromImage(canvas)) {
                    graphics.Clear(Color.Black);
                }
                using (Graphics graphics = Graphics.FromImage(white)) {
                    graphics.Clear(Color.White);
                }
                using (Graphics graphics = Graphics.FromImage(black)) {
                    graphics.Clear(Color.Black);
                }
                using (Bitmap scaledBlack = new Bitmap(black, image.Width, image.Height))
                using (Bitmap scaledWhite1 = new Bitmap(white, image.Width, image.Height))
                using (Bitmap scaledWhite2 = new Bitmap(white, image.Width, image.Height))
                using (Bitmap mergedImage = MergeGrayscalesToRGBA(new Bitmap(newEye), scaledBlack,
                    scaledWhite1, scaledWhite2)) {
                    float size = scaleTexture ? ((float)enforcedSize * 0.4096f) : enforcedSize;
                    using (Graphics graphics = Graphics.FromImage(canvas)) {
                        graphics.DrawImage(mergedImage,
                           (enforcedSize / 2) - (size / 2), (enforcedSize / 2) - (size / 2),
                           size, size);
                        graphics.DrawImage(bitmapTemplate, 0, 0, enforcedSize, enforcedSize);
                    }
                }
                using (Bitmap canvasCopy = new Bitmap(canvas))
                using (Bitmap canvasCopy2 = new Bitmap(canvas, enforcedSize, enforcedSize))
                using (Bitmap templateScaled = new Bitmap(bitmapTemplate, enforcedSize, enforcedSize))
                using (Bitmap invertedAlpha = ImageManipulation.InvertImage(ExtractAlpha(templateScaled)))
                using (Bitmap whiteCopy = new Bitmap(white)) {
                    Bitmap result = MergeGrayscalesToRGBA(canvasCopy, canvasCopy2, invertedAlpha, whiteCopy);
                    canvas.Dispose();
                    return result;
                }
            }
        }

        public static Bitmap BitmapToEyeBaseDawntrail(Bitmap image, bool scaleTexture, string baseDirectory = null) {
            int enforcedSize = 2048;
            string template = Path.Combine(!string.IsNullOrEmpty(baseDirectory) ? baseDirectory
                : GlobalPathStorage.OriginalBaseDirectory, "res\\textures\\eyes\\diffuse.png");
            if (!File.Exists(template)) {
                throw new FileNotFoundException(
                    $"Eye diffuse template not found at '{template}'. " +
                    "Please ensure the application's 'res' folder is intact.", template);
            }
            Bitmap canvas = new Bitmap(enforcedSize, enforcedSize, PixelFormat.Format32bppArgb);
            using (Bitmap newEye = Brightness.BrightenImage(Grayscale.MakeGrayscale(image), 1.0f, 1.1f, 1))
            using (Bitmap white = new Bitmap(enforcedSize, enforcedSize))
            using (Bitmap bitmapTemplate = new Bitmap(template)) {
                using (Graphics graphics = Graphics.FromImage(canvas)) {
                    graphics.Clear(Color.Black);
                }
                using (Graphics graphics = Graphics.FromImage(white)) {
                    graphics.Clear(Color.White);
                }
                float size = scaleTexture ? ((float)enforcedSize * 0.4096f) : enforcedSize;
                using (Bitmap newEyeCopy = new Bitmap(newEye))
                using (Graphics graphics = Graphics.FromImage(canvas)) {
                    graphics.DrawImage(newEyeCopy,
                       (enforcedSize / 2) - (size / 2), (enforcedSize / 2) - (size / 2),
                        size, size);
                    graphics.DrawImage(bitmapTemplate, 0, 0, enforcedSize, enforcedSize);
                }
            }
            return canvas;
        }

        public static Bitmap GrayscaleToAlpha(Bitmap file) {
            Bitmap d3d11 = TryD3D11(() => D3D11Backend.GrayscaleToAlpha(file));
            if (d3d11 != null) return d3d11;
            try {
                return ComputeSharpImageManipulation.GrayscaleToAlphaGpu(file);
            } catch (Exception ex) {
                System.Diagnostics.Debug.WriteLine($"[ImageManipulation.GrayscaleToAlpha] GPU failed, falling back to CPU: {ex.Message}");
            }
            Bitmap image = TexIO.NewBitmap(file);
            LockBitmap source = new LockBitmap(image);
            source.LockBits();
             int __safe_width_image = image.Width;
             int __safe_height_image = image.Height;
            System.Threading.Tasks.Parallel.For(0, __safe_height_image, y => {
                for (int x = 0; x < __safe_width_image; x++) {
                    Color sourcePixel = source.GetPixel(x, y);
                    Color col = Color.FromArgb(sourcePixel.R, sourcePixel.R, sourcePixel.R, sourcePixel.R);
                    source.SetPixel(x, y, col);
                }
            });
            ;
            source.UnlockBits();
            return image;
        }

        public static Bitmap MergeGrayscalesToRGBA(Bitmap red, Bitmap green, Bitmap blue, Bitmap alpha) {
            //try {
            //    return ComputeSharpImageManipulation.MergeGrayscalesToRGBAGpu(red, green, blue, alpha);
            //} catch (Exception ex) {
            //    System.Diagnostics.Debug.WriteLine($"[ImageManipulation.MergeGrayscalesToRGBA] GPU failed, falling back to CPU: {ex.Message}");
            //}
            Bitmap image = new Bitmap(red);
            LockBitmap destination = new LockBitmap(image);
            LockBitmap redBits = new LockBitmap(red);
            LockBitmap greenBits = new LockBitmap(green);
            LockBitmap blueBits = new LockBitmap(blue);
            LockBitmap alphaBits = new LockBitmap(alpha);
            redBits.LockBits();
            greenBits.LockBits();
            blueBits.LockBits();
            alphaBits.LockBits();
            destination.LockBits();
            try {
                 int __safe_width_image = image.Width;
                 int __safe_height_image = image.Height;
                System.Threading.Tasks.Parallel.For(0, __safe_height_image, y => {
                    for (int x = 0; x < __safe_width_image; x++) {
                        Color redPixel = redBits.GetPixel(x, y);
                        Color greenPixel = greenBits.GetPixel(x, y);
                        Color bluePixel = blueBits.GetPixel(x, y);
                        Color alphaPixel = alphaBits.GetPixel(x, y);
                        Color col = Color.FromArgb(alphaPixel.R, redPixel.R, greenPixel.G, bluePixel.B);
                        destination.SetPixel(x, y, col);
                    }
                });
                ;
            } catch {
                // Todo send out an error.
            }
            redBits.UnlockBits();
            greenBits.UnlockBits();
            blueBits.UnlockBits();
            alphaBits.UnlockBits();
            destination.UnlockBits();
            return image;
        }

        public static void HairBaseToHairMaps(string filename) {
            Bitmap image = TexIO.ResolveBitmap(filename);
            Bitmap rgb = ImageManipulation.ExtractRGB(image);
            Bitmap alpha = ImageManipulation.ExtractAlpha(image);
            Bitmap hairNormalConversion = Normal.Calculate(rgb);
            Bitmap hairNormalFinal = ImageManipulation.MergeAlphaToRGB(alpha, hairNormalConversion);

            Bitmap hairSpecularGreyscale = ImageManipulation.BoostAboveThreshold(image, 127);
            Bitmap hairSpecularGreyscale2 = ImageManipulation.BoostAboveThreshold(image, 90);
            Bitmap blank = new Bitmap(hairSpecularGreyscale.Width, hairSpecularGreyscale.Height);
            Graphics graphics = Graphics.FromImage(blank);
            graphics.Clear(Color.White);
            Bitmap hairSpecularConversion = ImageManipulation.MergeGrayscalesToRGBA(hairSpecularGreyscale, hairSpecularGreyscale2, blank, alpha);

            LegacyHairNormalToDawntrailNormal(hairSpecularConversion, hairNormalFinal)
                .Save(ImageManipulation.ReplaceExtension(ImageManipulation.AddSuffix(filename, "_normorm"), ".png"), ImageFormat.Png);
            LegacyHairMultiToDawntrailMulti(hairSpecularConversion)
                .Save(ImageManipulation.ReplaceExtension(ImageManipulation.AddSuffix(filename, "_maskask"), ".png"), ImageFormat.Png);
        }

        public static void BaseToNormaMap(string filename) {
            Bitmap image = TexIO.ResolveBitmap(filename);
            Normal.Calculate(image)
                .Save(ImageManipulation.ReplaceExtension(ImageManipulation.AddSuffix(filename, "_norm"), ".png"), ImageFormat.Png);
        }
        public static void BaseToInvertedNormaMap(string filename) {
            Bitmap image = TexIO.ResolveBitmap(filename);
            Normal.Calculate(ImageManipulation.InvertImage(image))
                .Save(ImageManipulation.ReplaceExtension(ImageManipulation.AddSuffix(filename, "_norm"), ".png"), ImageFormat.Png);
        }

        public static Bitmap LegacyHairMultiToDawntrailMulti(Bitmap bitmap) {
            Bitmap blueChannel = new Bitmap(bitmap.Width, bitmap.Height);
            Graphics.FromImage(blueChannel).Clear(Color.FromArgb(255, 47, 47, 47));
            Bitmap redChannel = bitmap;
            return MergeGrayscalesToRGBA(redChannel, InvertImage(ExtractGreen(bitmap)), blueChannel, new Bitmap(redChannel));
        }

        public static Bitmap LegacyHairNormalToDawntrailNormal(Bitmap legacyMulti, Bitmap legacyNormal) {
            return MergeGrayscalesToRGBA(ExtractRed(legacyNormal), ExtractGreen(legacyNormal), ExtractAlpha(legacyMulti), ExtractAlpha(legacyNormal));
        }

        public static void ClothingBaseToClothingMultiAndNormalMaps(string filename) {
            Bitmap image = TexIO.ResolveBitmap(filename);
            Bitmap rgb = ImageManipulation.ExtractRGB(image);
            Bitmap alpha = ImageManipulation.ExtractAlpha(image);
            Bitmap clothingNormalConversion = Normal.Calculate(rgb);
            Bitmap clothingNormalFinal = ImageManipulation.MergeAlphaToRGB(Grayscale.MakeGrayscale(image), clothingNormalConversion);

            Bitmap clothingMultiGreyscale = ImageManipulation.BoostAboveThreshold(Grayscale.MakeGrayscale(image), 160);
            Bitmap clothingMultiGreyscale2 = ImageManipulation.BoostAboveThreshold(Grayscale.MakeGrayscale(image), 140);
            Bitmap blank = new Bitmap(clothingMultiGreyscale.Width, clothingMultiGreyscale.Height);
            Graphics graphics = Graphics.FromImage(blank);
            graphics.Clear(Color.White);
            Bitmap blank2 = new Bitmap(blank);
            Bitmap clothingMultiConversion = ImageManipulation.MergeGrayscalesToRGBA(clothingMultiGreyscale, blank, clothingMultiGreyscale2, blank2);

            clothingMultiGreyscale.Save(ImageManipulation.ReplaceExtension(ImageManipulation.AddSuffix(filename, "_normp1"), ".png"), ImageFormat.Png);
            clothingMultiGreyscale2.Save(ImageManipulation.ReplaceExtension(ImageManipulation.AddSuffix(filename, "_normp2"), ".png"), ImageFormat.Png);

            clothingNormalFinal.Save(ImageManipulation.ReplaceExtension(ImageManipulation.AddSuffix(filename, "_norm"), ".png"), ImageFormat.Png);
            clothingMultiConversion.Save(ImageManipulation.ReplaceExtension(ImageManipulation.AddSuffix(filename, "_mask"), ".png"), ImageFormat.Png);
        }
        public static Bitmap MergeAlphaToRGB(Bitmap alpha, Bitmap rgb) {
            Bitmap d3d11 = TryD3D11(() => D3D11Backend.MergeAlphaToRGB(alpha, rgb));
            if (d3d11 != null) return d3d11;
            try {
                return ComputeSharpImageManipulation.MergeAlphaToRGBGpu(alpha, rgb);
            } catch (Exception ex) {
                System.Diagnostics.Debug.WriteLine($"[ImageManipulation.MergeAlphaToRGB] GPU failed, falling back to CPU: {ex.Message}");
            }
            Bitmap image = TexIO.NewBitmap(rgb.Width, rgb.Height);
            Graphics.FromImage(image).Clear(Color.Transparent);
            LockBitmap destination = new LockBitmap(image);
            LockBitmap alphaBits = new LockBitmap(alpha);
            LockBitmap rgbBits = new LockBitmap(rgb);
            alphaBits.LockBits();
            rgbBits.LockBits();
            destination.LockBits();
             int __safe_width_image = image.Width;
             int __safe_height_image = image.Height;
            System.Threading.Tasks.Parallel.For(0, __safe_height_image, y => {
                for (int x = 0; x < __safe_width_image; x++) {
                    try {
                        Color alphaPixel = new Color();
                        try {
                            alphaPixel = alphaBits.GetPixel(x, y);
                        } catch {

                        }
                        Color rgbPixel = new Color();
                        try {
                            rgbPixel = rgbBits.GetPixel(x, y);
                        } catch {

                        }
                        Color col = Color.FromArgb(alphaPixel.R, rgbPixel.R, rgbPixel.G, rgbPixel.B);
                        destination.SetPixel(x, y, col);
                    } catch {
                        break;
                    }
                }
            });
            ;
            alphaBits.UnlockBits();
            rgbBits.UnlockBits();
            destination.UnlockBits();
            return image;
        }
        //public static Image<Rgba32> MergeAlphaToRGB(Bitmap alpha, Bitmap rgb) {
        //    Bitmap image = TexIO.NewBitmap(rgb.Width, rgb.Height);
        //    Graphics.FromImage(image).Clear(Color.Transparent);
        //    LockBitmap destination = new LockBitmap(image);
        //    LockBitmap alphaBits = new LockBitmap(alpha);
        //    LockBitmap rgbBits = new LockBitmap(rgb);
        //    alphaBits.LockBits();
        //    rgbBits.LockBits();
        //    destination.LockBits();
        //    System.Threading.Tasks.Parallel.For(0, image.Height, y => {
        //        for (int x = 0; x < image.Width; x++) {
        //            try {
        //                Color alphaPixel = new Color();
        //                try {
        //                    alphaPixel = alphaBits.GetPixel(x, y);
        //                } catch {

        //                }
        //                Color rgbPixel = new Color();
        //                try {
        //                    rgbPixel = rgbBits.GetPixel(x, y);
        //                } catch {

        //                }
        //                Color col = Color.FromArgb(alphaPixel.R, rgbPixel.R, rgbPixel.G, rgbPixel.B);
        //                destination.SetPixel(x, y, col);
        //            } catch {
        //                break;
        //            }
        //        }
        //    });;
        //    alphaBits.UnlockBits();
        //    rgbBits.UnlockBits();
        //    destination.UnlockBits();
        //    return image;
        //}

        public static Bitmap SeperateTattoo(Bitmap tattoo) {
            Bitmap alphaMap = InvertImage(Brightness.BrightenImage(Grayscale.MakeGrayscale(tattoo), 1, 1.9f));
            return MergeAlphaToRGB(alphaMap, tattoo);
        }

        public static Bitmap SeperateTattooByDifference(Bitmap tattoo, SkinType skinType = null, string baseDirectory = null, bool raen = false) {
            var value = FemaleBodyUVClassifier(tattoo);
            var uvMapType = UVMapTypeClassifier(tattoo);
            string underlayDifferentiator = "";
            string mapName = "";
            switch (uvMapType) {
                case UVMapType.Base:
                    mapName = raen ? "diffuseRaen.ltct" : "diffuse.ltct";
                    break;
                case UVMapType.Normal:
                    mapName = "normal.ltct";
                    break;
            }
            switch (value) {
                case BodyUVType.Bibo:
                    underlayDifferentiator = Path.Combine(!string.IsNullOrEmpty(baseDirectory) ? baseDirectory :
                    GlobalPathStorage.OriginalBaseDirectory,
                    (skinType != null ? (mapName.Contains("normal") ? skinType.BackupTextures[0].Normal :
                    (!raen ? skinType.BackupTextures[0].Base : skinType.BackupTextures[0].BaseSecondary)
                    ) : ("res\\textures\\bibo\\bibo\\" + mapName)));
                    break;
                case BodyUVType.Gen3:
                    underlayDifferentiator = Path.Combine(!string.IsNullOrEmpty(baseDirectory) ? baseDirectory :
                    GlobalPathStorage.OriginalBaseDirectory,
                    (skinType != null ? (mapName.Contains("normal") ? skinType.BackupTextures[1].Normal :
                    (!raen ? skinType.BackupTextures[1].Base : skinType.BackupTextures[1].BaseSecondary)
                    ) : ("res\\textures\\gen3\\gen3\\" + mapName)));
                    break;
                case BodyUVType.Gen2:
                    underlayDifferentiator = Path.Combine(!string.IsNullOrEmpty(baseDirectory) ? baseDirectory :
                    GlobalPathStorage.OriginalBaseDirectory,
                    (skinType != null ? (mapName.Contains("normal") ? skinType.BackupTextures[2].Normal :
                    (!raen ? skinType.BackupTextures[2].Base : skinType.BackupTextures[2].BaseSecondary)
                    ) : ("res\\textures\\gen3\\gen2\\" + mapName)));
                    break;
            }
            if (!string.IsNullOrEmpty(underlayDifferentiator)) {
                return SeperateByDifference(tattoo, TexIO.ResolveBitmap(underlayDifferentiator));
            }
            return new Bitmap(tattoo.Width, tattoo.Height);
        }
        public static Bitmap SeperateByDifference(Bitmap tattoo, Bitmap underlay) {
            Bitmap d3d11 = TryD3D11(() => D3D11Backend.SeperateByDifference(tattoo, underlay));
            if (d3d11 != null) return d3d11;
            try {
                return ComputeSharpUnderlay.SeperateByDifferenceGpu(tattoo, underlay);
            } catch (Exception ex) {
                System.Diagnostics.Debug.WriteLine($"[ImageManipulation.SeperateByDifference] GPU failed, falling back to CPU: {ex.Message}");
            }
            ImageBlender imageBlender = new ImageBlender();
            Bitmap canvas = Resize(underlay, tattoo.Width, tattoo.Height);
            imageBlender.BlendImages(canvas, tattoo, ImageBlender.BlendOperation.Blend_Difference);
            Bitmap alphaMap = Grayscale.MakeGrayscale(canvas);
            BoostAlpha(alphaMap);
            return MergeAlphaToRGB(alphaMap, tattoo);
        }
        public static void BoostAlpha(Bitmap bitmap) {
            LockBitmap alphaBits = new LockBitmap(bitmap);
            alphaBits.LockBits();
             int __safe_width_bitmap = bitmap.Width;
             int __safe_height_bitmap = bitmap.Height;
            System.Threading.Tasks.Parallel.For(0, __safe_height_bitmap, y => {
                for (int x = 0; x < __safe_width_bitmap; x++) {
                    Color alphaPixel = alphaBits.GetPixel(x, y);
                    if (alphaPixel.R > 5) {
                        Color col = Color.FromArgb(255, 255, 255, 255);
                        alphaBits.SetPixel(x, y, col);
                    }
                }
            });
            ;
            alphaBits.UnlockBits();
        }
        public static Bitmap MergeNormals(string inputFile, Bitmap baseTexture, Bitmap canvasImage, Bitmap normalMask, string baseTextureNormal) {
            using (Graphics g = Graphics.FromImage(canvasImage)) {
                g.Clear(Color.Transparent);
            }
            using (Bitmap drawnCanvas = ImageManipulation.DrawImage(canvasImage, baseTexture, 0, 0, baseTexture.Width, baseTexture.Height)) {
                Bitmap normal = Normal.Calculate(drawnCanvas, normalMask);
                using (Bitmap originalNormal = TexIO.ResolveBitmap(inputFile)) {
                    try {
                        using (Bitmap resize = ImageManipulation.DrawImage(originalNormal, normal, 0, 0, originalNormal.Width, originalNormal.Height)) {
                            using (Bitmap extAlpha = ImageManipulation.ExtractAlpha(originalNormal)) {
                                return ImageManipulation.MergeAlphaToRGB(extAlpha, resize);
                            }
                        }
                    } catch {
                        return normal;
                    }
                }
            }
        }

        public static Bitmap MaxImages(Bitmap bottomLayer, Bitmap topLayer) {
            Bitmap image;
            try {
                image = ComputeSharpLayering.MaxImagesGpu(bottomLayer, topLayer);
            } catch (Exception ex) {
                System.Diagnostics.Debug.WriteLine($"[ImageManipulation.MaxImages] GPU failed, falling back to CPU: {ex.Message}");
                image = new Bitmap(bottomLayer.Width, bottomLayer.Height, PixelFormat.Format32bppArgb);
                using (var lockBottom = new LockBitmap(bottomLayer))
                using (var lockTop = new LockBitmap(topLayer))
                using (var lockOutput = new LockBitmap(image)) {
                    lockBottom.LockBits();
                    lockTop.LockBits();
                    lockOutput.LockBits();

                    for (int y = 0; y < bottomLayer.Height; y++) {
                        for (int x = 0; x < bottomLayer.Width; x++) {
                            Color bottomPixel = lockBottom.GetPixel(x, y);
                            
                            int topX = x;
                            int topY = y;
                            if (topLayer.Width != bottomLayer.Width || topLayer.Height != bottomLayer.Height) {
                                float widthRatio = (float)topLayer.Height / bottomLayer.Height;
                                int scaledTopWidth = (int)(bottomLayer.Height * widthRatio);
                                float srcXf = (float)x / scaledTopWidth * topLayer.Width;
                                float srcYf = (float)y / bottomLayer.Height * topLayer.Height;
                                
                                topX = Math.Clamp((int)srcXf, 0, topLayer.Width - 1);
                                topY = Math.Clamp((int)srcYf, 0, topLayer.Height - 1);
                            }
                            
                            Color topPixel = lockTop.GetPixel(topX, topY);
                            
                            Color newPixel = Color.FromArgb(
                                Math.Max(bottomPixel.A, topPixel.A),
                                Math.Max(bottomPixel.R, topPixel.R),
                                Math.Max(bottomPixel.G, topPixel.G),
                                Math.Max(bottomPixel.B, topPixel.B)
                            );
                            lockOutput.SetPixel(x, y, newPixel);
                        }
                    }

                    lockBottom.UnlockBits();
                    lockTop.UnlockBits();
                    lockOutput.UnlockBits();
                }
            }
            return image;
        }

        private static Bitmap TryD3D11LayerImages(Bitmap bottom, Bitmap top) {
            if (!D3D11Backend.Enabled) return null;
            try {
                return D3D11Backend.LayerImages(bottom, top);
            } catch (Exception ex) {
                System.Diagnostics.Debug.WriteLine($"[ImageManipulation.LayerImages] D3D11 path failed, falling back: {ex.Message}");
                return null;
            }
        }

        private static Bitmap TryD3D11MergeMultiple(List<string> paths, int width, int height, List<System.Numerics.Vector4> tints, List<int> blendModes) {
            if (!D3D11Backend.Enabled) return null;
            try {
                return D3D11Backend.MergeMultipleImages(paths, width, height, tints, blendModes);
            } catch (Exception ex) {
                System.Diagnostics.Debug.WriteLine($"[ImageManipulation.MergeImageLayers] D3D11 merge failed, falling back: {ex.Message}");
                return null;
            }
        }

        private static Bitmap TryD3D11(Func<Bitmap> op) {
            if (!D3D11Backend.Enabled) return null;
            try {
                return op();
            } catch (Exception ex) {
                System.Diagnostics.Debug.WriteLine($"[ImageManipulation] D3D11 op failed, falling back: {ex.Message}");
                return null;
            }
        }

        public static Bitmap LayerImages(Bitmap bottomLayer, Bitmap topLayer, string alphaOverride = "", bool invertAlpha = false, bool dontInvertAlphaOverride = false) {
            Bitmap image = TryD3D11LayerImages(bottomLayer, topLayer);
            if (image == null) {
                try {
                    image = ComputeSharpLayering.LayerImagesGpu(bottomLayer, topLayer);
                } catch (Exception ex) {
                    System.Diagnostics.Debug.WriteLine($"[ImageManipulation.LayerImages] GPU failed, falling back to CPU: {ex.Message}");
                    using (Bitmap rgb = ImageManipulation.ExtractRGB(bottomLayer)) {
                        using (Bitmap step1 = ImageManipulation.DrawImage(rgb, bottomLayer, 0, 0, bottomLayer.Width, bottomLayer.Height)) {
                            float widthRatio = (float)topLayer.Width / (float)topLayer.Height;
                            image = ImageManipulation.DrawImage(step1, topLayer, 0, 0, (int)(bottomLayer.Height * widthRatio), bottomLayer.Height);
                        }
                    }
                }
            }

            if (!string.IsNullOrEmpty(alphaOverride)) {
                Bitmap currentAlpha = ImageManipulation.ExtractAlpha(bottomLayer);
                using (Bitmap overrideBmp = TexIO.ResolveBitmap(alphaOverride)) {
                    using (Bitmap value = Grayscale.MakeGrayscale(overrideBmp)) {
                        using (Bitmap invAlpha = invertAlpha ? ImageManipulation.InvertImage(currentAlpha) : null) {
                            using (Bitmap invValue = dontInvertAlphaOverride ? null : ImageManipulation.InvertImage(value)) {
                                Bitmap newAlpha = LayerImages(invAlpha ?? currentAlpha, invValue ?? value);
                                Bitmap finalResult = ImageManipulation.MergeAlphaToRGB(newAlpha, image);
                                currentAlpha.Dispose();
                                newAlpha.Dispose();
                                image.Dispose();
                                return finalResult;
                            }
                        }
                    }
                }
            }

            return image;
        }

        public static Bitmap MergeNormals(Bitmap inputFile, Bitmap baseTexture, Bitmap canvasImage, Bitmap normalMask, string baseTextureNormal, bool modifier) {
            using (Graphics g = Graphics.FromImage(canvasImage)) {
                g.Clear(Color.Transparent);
            }
            using (Bitmap drawnCanvas = ImageManipulation.DrawImage(canvasImage, baseTexture, 0, 0, baseTexture.Width, baseTexture.Height)) {
                using (Bitmap toCalculate = modifier ? ImageManipulation.InvertImage(drawnCanvas) : null) {
                    Bitmap normal = Normal.Calculate(toCalculate ?? drawnCanvas, normalMask);
                    try {
                        using (Bitmap resize = ImageManipulation.LayerImages(inputFile, normal)) {
                            using (Bitmap extAlpha = ImageManipulation.ExtractAlpha(inputFile)) {
                                Bitmap finalBmp = ImageManipulation.MergeAlphaToRGB(extAlpha, resize);
                                normal.Dispose();
                                return finalBmp;
                            }
                        }
                    } catch {
                        return normal;
                    }
                }
            }
        }

        public static Bitmap MirrorAndDuplicate(Bitmap file) {
            Bitmap canvas = TexIO.NewBitmap(file.Width * 2, file.Height);
            Graphics graphics = Graphics.FromImage(canvas);
            graphics.DrawImage(file, new Point(file.Width, 0));
            canvas.RotateFlip(RotateFlipType.RotateNoneFlipX);
            graphics = Graphics.FromImage(canvas);
            graphics.DrawImage(file, new Point(file.Width, 0));
            return canvas;
        }

        public static Bitmap MirrorX(Bitmap file) {
            Bitmap canvas = TexIO.NewBitmap(file);
            canvas.RotateFlip(RotateFlipType.RotateNoneFlipX);
            return canvas;
        }

        public static Bitmap SideBySide(Bitmap left, Bitmap right) {
            Bitmap canvas = new Bitmap(left.Width * 2, left.Height);
            Graphics graphics = Graphics.FromImage(canvas);
            graphics.DrawImage(left, new Point(0, 0));
            graphics.DrawImage(new Bitmap(right, left.Width, left.Height), new Point(left.Width, 0));
            return canvas;
        }

        public static Bitmap ImageToCatchlightLegacy(Bitmap file, string baseDirectory = null) {
            string catchlightTemplate = Path.Combine(!string.IsNullOrEmpty(baseDirectory) ? baseDirectory
                : GlobalPathStorage.OriginalBaseDirectory, "res\\textures\\eyes\\catchlight.png");
            Bitmap catchlight = Brightness.BrightenImage(Grayscale.MakeGrayscale(file), 0.6f, 1.5f, 1);
            Graphics graphics = Graphics.FromImage(catchlight);
            graphics.DrawImage(new Bitmap(new Bitmap(catchlightTemplate), catchlight.Width, catchlight.Height), 0, 0);
            return catchlight;
        }

        public static Bitmap ImageToEyeNormal(Bitmap file, string baseDirectory = null) {
            Bitmap newFile = TexIO.NewBitmap(file);
            string normalTemplate = Path.Combine(!string.IsNullOrEmpty(baseDirectory) ? baseDirectory
                : GlobalPathStorage.OriginalBaseDirectory, "res\\textures\\eyes\\normal.png");
            Bitmap normal = Normal.Calculate(InvertImage(Brightness.BrightenImage(Grayscale.MakeGrayscale(newFile), 0.8f, 1.5f, 1)));
            Graphics graphics = Graphics.FromImage(normal);
            graphics.DrawImage(new Bitmap(new Bitmap(normalTemplate), file.Width, file.Height), 0, 0);
            return normal;
        }

        public static Bitmap ConvertBaseToDawntrailSkinMulti(Bitmap image) {
            Bitmap output = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppArgb);
            
            Rectangle rect = new Rectangle(0, 0, image.Width, image.Height);
            System.Drawing.Imaging.BitmapData srcData = image.LockBits(rect, System.Drawing.Imaging.ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            System.Drawing.Imaging.BitmapData dstData = output.LockBits(rect, System.Drawing.Imaging.ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);

            unsafe {
                byte* srcPtr = (byte*)srcData.Scan0;
                byte* dstPtr = (byte*)dstData.Scan0;
                int bytes = Math.Abs(srcData.Stride) * image.Height;
                
                // Format32bppArgb is actually BGRA in memory (Blue, Green, Red, Alpha)
                for (int i = 0; i < bytes; i += 4) {
                    byte b = srcPtr[i];
                    byte r = srcPtr[i + 2];
                    
                    dstPtr[i] = 152;            // Blue = 152
                    dstPtr[i + 1] = (byte)(255 - b); // Green = Inverted Blue
                    dstPtr[i + 2] = r;          // Red = Original Red
                    dstPtr[i + 3] = 255;        // Alpha = 255
                }
            }
            
            image.UnlockBits(srcData);
            output.UnlockBits(dstData);
            
            return output;
        }

        public static void ConvertImageToAsymEyeMaps(string filename1, string filename2, string output) {
            Bitmap image = TexIO.ResolveBitmap(filename1);
            Bitmap eyeMulti = BitmapToEyeMulti(image);
            Bitmap eyeGlow = GrayscaleToAlpha(eyeMulti);
            Bitmap catchLight = ImageToCatchlightLegacy(eyeMulti);
            Bitmap normal = ImageToEyeNormal(eyeMulti);

            if (filename1 != filename2) {
                Bitmap image2 = TexIO.ResolveBitmap(filename2);
                Bitmap eyeMulti2 = BitmapToEyeMulti(image2);
                Bitmap eyeGlow2 = GrayscaleToAlpha(eyeMulti2);
                Bitmap catchLight2 = ImageToCatchlightLegacy(eyeMulti2);
                Bitmap normal2 = ImageToEyeNormal(eyeMulti2);

                SideBySide(eyeMulti, eyeMulti2).Save(ReplaceExtension(AddSuffix(output, "_eye_maskulti_asym"), ".png"), ImageFormat.Png);
                SideBySide(eyeGlow, eyeGlow2).Save(ReplaceExtension(AddSuffix(output, "_eye_glow_asym"), ".png"), ImageFormat.Png);
                SideBySide(catchLight, catchLight2).Save(ReplaceExtension(AddSuffix(output, "_eye_catchlight_asym"), ".png"), ImageFormat.Png);
                SideBySide(normal, normal2).Save(ReplaceExtension(AddSuffix(output, "_eye_normormal_asym"), ".png"), ImageFormat.Png);
            } else {
                SideBySide(eyeMulti, eyeMulti).Save(ReplaceExtension(AddSuffix(output, "_eye_maskulti_asym"), ".png"), ImageFormat.Png);
                SideBySide(eyeGlow, eyeGlow).Save(ReplaceExtension(AddSuffix(output, "_eye_glow_asym"), ".png"), ImageFormat.Png);
                SideBySide(catchLight, catchLight).Save(ReplaceExtension(AddSuffix(output, "_eye_catchlight_asym"), ".png"), ImageFormat.Png);
                SideBySide(normal, normal).Save(ReplaceExtension(AddSuffix(output, "_eye_normormal_asym"), ".png"), ImageFormat.Png);
            }
        }
        public static void ConvertImageToEyeMapsLegacy(string filename, string baseDirectory = null) {
            Bitmap image = TexIO.ResolveBitmap(filename);
            Bitmap eyeMulti = BitmapToEyeMulti(image, baseDirectory);
            Bitmap eyeGlow = GrayscaleToAlpha(eyeMulti);
            Bitmap catchLight = ImageToCatchlightLegacy(eyeMulti, baseDirectory);
            Bitmap normal = ImageToEyeNormal(eyeMulti, baseDirectory);

            TexIO.SaveBitmap(eyeMulti, ReplaceExtension(AddSuffix(filename, "_eye_maskulti"), ".png"));
            TexIO.SaveBitmap(eyeGlow, ReplaceExtension(AddSuffix(filename, "_eye_glow"), ".png"));
            TexIO.SaveBitmap(catchLight, ReplaceExtension(AddSuffix(filename, "_eye_catchlight"), ".png"));
            TexIO.SaveBitmap(normal, ReplaceExtension(AddSuffix(filename, "_eye_normormal"), ".png"));
        }
        public static string[] ConvertImageToEyeMapsDawntrail(string filename, bool scaleTexture, string baseDirectory = null,
            bool ignoreIfExists = false, bool wasEyeMulti = false) {
            string[] strings = new string[] {
                ReplaceExtension(AddSuffix(filename, "_eye_base"), ".png"),
                ReplaceExtension(AddSuffix(filename, "_eye_norm"), ".png"),
                ReplaceExtension(AddSuffix(filename, "_eye_mask"), ".png")
            };
            if (!ignoreIfExists || !FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(strings[0])) {
                Bitmap image = !wasEyeMulti ? TexIO.ResolveBitmap(filename) : ExtractRed(TexIO.ResolveBitmap(filename));
                Bitmap eyeBase = BitmapToEyeBaseDawntrail(image, scaleTexture, baseDirectory);
                Bitmap eyeMulti = BitmapToEyeMaskDawntrail(image, scaleTexture, baseDirectory);
                Bitmap normal = ImageToEyeNormalDawntrail(image, scaleTexture, baseDirectory);
                image.Dispose();
                TexIO.SaveBitmap(eyeBase, strings[0]);
                TexIO.SaveBitmap(normal, strings[1]);
                TexIO.SaveBitmap(eyeMulti, strings[2]);
                eyeBase.Dispose();
                normal.Dispose();
                eyeMulti.Dispose();
            }
            return strings;
        }

        public static void ConvertOldEyeMultiToDawntrailEyeMaps(string filename, bool scaleTexture, string baseDirectory = null) {
            Bitmap image = ExtractRed(TexIO.ResolveBitmap(filename));
            Bitmap eyeBase = BitmapToEyeBaseDawntrail(image, scaleTexture, baseDirectory);
            Bitmap eyeMulti = BitmapToEyeMaskDawntrail(image, scaleTexture, baseDirectory);
            Bitmap normal = ImageToEyeNormalDawntrail(image, scaleTexture, baseDirectory);
            image.Dispose();
            TexIO.SaveBitmap(eyeBase, ReplaceExtension(AddSuffix(filename, "_eye_base"), ".png"));
            TexIO.SaveBitmap(normal, ReplaceExtension(AddSuffix(filename, "_eye_norm"), ".png"));
            TexIO.SaveBitmap(eyeMulti, ReplaceExtension(AddSuffix(filename, "_eye_mask"), ".png"));
            eyeBase.Dispose();
            normal.Dispose();
            eyeMulti.Dispose();
        }

        private static Bitmap ImageToEyeNormalDawntrail(Bitmap image, bool scaleTexture, string baseDirectory) {
            int enforcedSize = 2048;
            string template = Path.Combine(!string.IsNullOrEmpty(baseDirectory) ? baseDirectory
                : GlobalPathStorage.OriginalBaseDirectory, "res\\textures\\eyes\\normaldt.png");
            if (!File.Exists(template)) {
                throw new FileNotFoundException(
                    $"Eye normal template not found at '{template}'. " +
                    "Please ensure the application's 'res' folder is intact.", template);
            }
            Bitmap canvas = new Bitmap(enforcedSize, enforcedSize, PixelFormat.Format32bppArgb);
            using (Bitmap brightened = Brightness.BrightenImage(Grayscale.MakeGrayscale(image), 0.8f, 1.5f, 1))
            using (Bitmap inverted = InvertImage(brightened))
            using (Bitmap normal = Normal.Calculate(inverted)) {
                using (Graphics graphics = Graphics.FromImage(canvas)) {
                    graphics.Clear(Color.Black);
                }
                float size = scaleTexture ? ((float)enforcedSize * 0.4096f) : enforcedSize;
                using (Bitmap normalCopy = TexIO.NewBitmap(normal))
                using (Bitmap templateBitmap = TexIO.ResolveBitmap(template))
                using (Graphics graphics = Graphics.FromImage(canvas)) {
                    graphics.DrawImage(normalCopy,
                       (enforcedSize / 2) - (size / 2), (enforcedSize / 2) - (size / 2),
                        size, size);
                    graphics.DrawImage(templateBitmap, 0, 0, enforcedSize, enforcedSize);
                }
            }
            return canvas;
        }

        public static string ReplaceExtension(string path, string extension) {
            return Path.ChangeExtension(path, extension);
        }
        public static string AddSuffix(string filename, string suffix) {
            string fDir = Path.GetDirectoryName(filename);
            string fName = Path.GetFileNameWithoutExtension(filename);
            string fExt = Path.GetExtension(filename);
            return !string.IsNullOrEmpty(filename) ? Path.Combine(fDir,
                String.Concat(fName, suffix, fExt)) : "";
        }
        public static Bitmap DrawImage(Bitmap destinationImage, Bitmap sourceImage, int x, int y, int width, int height) {
            using (var destination = TexIO.BitmapToImageSharp(destinationImage)) {
                using (var source = TexIO.BitmapToImageSharp(sourceImage)) {
                    source.Mutate(ctx => ctx.Resize(width, height));
                    destination.Mutate(ctx => ctx.DrawImage(source, new SixLabors.ImageSharp.Rectangle(x, y, width, height), 1));
                    return TexIO.ImageSharpToBitmap(destination);
                }
            }
        }
        public static void EraseTeeth(Bitmap bitmap) {
            LockBitmap source = new LockBitmap(bitmap);
            source.LockBits();
            for (int y = 0; y < bitmap.Height; y++) {
                if (y < ((float)bitmap.Height * 0.1372549019607843f)) {
                    for (int x = 0; x < bitmap.Width; x++) {
                        Color sourcePixel = source.GetPixel(x, y);
                        if (x < ((float)bitmap.Height * 0.24853515625f)) {
                            Color col = Color.FromArgb(0, 0, 0, 0);
                            source.SetPixel(x, y, col);
                        }
                    }
                } else {
                    break;
                }
            }
            ;
            source.UnlockBits();
        }
        public static void EraseSection(Bitmap bitmap, Vector2 startPoint, Vector2 size) {
            LockBitmap source = new LockBitmap(bitmap);
            source.LockBits();
             int __safe_width_bitmap = bitmap.Width;
             int __safe_height_bitmap = bitmap.Height;
            System.Threading.Tasks.Parallel.For(0, __safe_height_bitmap, y => {
                if (y >= startPoint.Y && y < startPoint.Y + size.Y) {
                    for (int x = 0; x < __safe_width_bitmap; x++) {
                        Color sourcePixel = source.GetPixel(x, y);
                        if (x >= startPoint.X && x < startPoint.X + size.X) {
                            Color col = Color.FromArgb(0, 0, 0, 0);
                            source.SetPixel(x, y, col);
                        }
                    }
                }
            });
            ;
            source.UnlockBits();
        }

        public static Bitmap ClearOldHorns(Bitmap bitmap) {
            return TexIO.Clone(bitmap, new Rectangle(0, 0, bitmap.Width / 2, bitmap.Height));
        }

        public static void ConvertTextureToTex(string fileName) {
            TexIO.SaveBitmap(TexIO.ResolveBitmap(fileName), ImageManipulation.ReplaceExtension(fileName, ".tex"));
        }

        public static string[] SplitRGBAndAlphaToFile(string item) {
            Bitmap image = TexIO.ResolveBitmap(item);
            string path1 = ImageManipulation.ReplaceExtension(ImageManipulation.AddSuffix(item, "_RGB."), ".png");
            string path2 = ImageManipulation.ReplaceExtension(ImageManipulation.AddSuffix(item, "_Alpha."), ".png");
            TexIO.SaveBitmap(ImageManipulation.ExtractRGB(image), path1);
            TexIO.SaveBitmap(ImageManipulation.ExtractAlpha(image), path2);
            return new string[] {
                path1,
                path2
            };
        }
        public static Bitmap[] SplitRGBAndAlpha(Bitmap image) {
            return new Bitmap[] { ImageManipulation.ExtractRGB(image), ImageManipulation.ExtractAlpha(image) };
        }

        public static void SplitImageToRGBA(string fileName) {
            Bitmap image = TexIO.ResolveBitmap(fileName);
            TexIO.SaveBitmap(ImageManipulation.ExtractRed(image), ImageManipulation.ReplaceExtension(ImageManipulation.AddSuffix(fileName, "_R."), ".png"));
            TexIO.SaveBitmap(ImageManipulation.ExtractGreen(image), ImageManipulation.ReplaceExtension(ImageManipulation.AddSuffix(fileName, "_G."), ".png"));
            TexIO.SaveBitmap(ImageManipulation.ExtractBlue(image), ImageManipulation.ReplaceExtension(ImageManipulation.AddSuffix(fileName, "_B."), ".png"));
            TexIO.SaveBitmap(ImageManipulation.ExtractAlpha(image), ImageManipulation.ReplaceExtension(ImageManipulation.AddSuffix(fileName, "_A."), ".png"));
        }

        public static void CreateContact(string baseBath, string path, bool useFastUVTransfer = true) {
            string input = Path.Combine(GlobalPathStorage.OriginalBaseDirectory, "res\\model\\eyes\\eye_map_baking\\EyeInputLayout.fbx");
            string output = Path.Combine(GlobalPathStorage.OriginalBaseDirectory, "res\\model\\eyes\\eye_map_baking\\EyeOutputLayout.fbx");
            if (useFastUVTransfer) {
                FastUVTransfer.PerformModularTransfer(input, output, path, ImageManipulation.AddSuffix(path, "_contactBase"), "eye_contact_transfer.tif");
            } else {
                XNormal.CallXNormal(input, output, path, ImageManipulation.AddSuffix(path, "_contactBase"), false, 2048, 2048, false);
            }
        }

        public static string MergeImageLayers(List<string> images, string ouputPath) {
            return MergeImageLayers(images, new List<string>(), "", ouputPath);
        }

        public static Bitmap MergeImageLayers(List<Bitmap> images) {
            if (images == null || images.Count == 0) return null;

            if (images.Count == 1) {
                return new Bitmap(images[0]);
            }

            int maxX = 0;
            int maxY = 0;
            List<Bitmap> validImages = new List<Bitmap>();
            foreach (var img in images) {
                if (img == null) continue;
                validImages.Add(img);
                if (img.Width > maxX) maxX = img.Width;
                if (img.Height > maxY) maxY = img.Height;
            }

            if (validImages.Count == 0 || maxX == 0 || maxY == 0) return null;

            if (validImages.Count == 1) {
                return new Bitmap(validImages[0]);
            }

            return ComputeSharpLayering.MergeMultipleImagesGpu(validImages.ToArray(), maxX, maxY);
        }

        /// <summary>Resolves a layer's art into the target UV space, reusing the conversion cache and converting on first use.</summary>
        internal static string ResolveLayerPathForTargetUV(string image, string sourceUV, string targetUV) {
            if (string.IsNullOrEmpty(image)) return image;
            if (string.IsNullOrEmpty(sourceUV) || string.IsNullOrEmpty(targetUV) || sourceUV.ToLower() == targetUV.ToLower()) return image;

            string fileHash = LooseTextureCompilerCore.LtcUtility.GetMD5HashFromFile(image);

            string ext = FFXIVLooseTextureCompiler.ImageProcessing.UVTransferMap.UseGPUAcceleration ? ".raw" : ".png";
            string prefix = (FFXIVLooseTextureCompiler.ImageProcessing.UVTransferMap.UseGPUAcceleration && FFXIVLooseTextureCompiler.PathOrganization.UniversalTextureSetCreator.UseMemoryCache) ? "memory:\\" : "";

            string cachedPath;
            if (!string.IsNullOrEmpty(prefix)) {
                string baseDir = image.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase) ? "" : (Path.GetDirectoryName(image) ?? "");
                cachedPath = prefix + Path.Combine(baseDir, fileHash + $"_from_{sourceUV.ToLower()}_to_{targetUV.ToLower()}" + ext);
            } else {
                // Converted art lives in the dedicated cache location instead of beside the source.
                cachedPath = LooseTextureCompilerCore.SetCacheStore.Combine(fileHash + $"_from_{sourceUV.ToLower()}_to_{targetUV.ToLower()}" + ext);
            }

            if (!FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(cachedPath) && !TexIO.VirtualFileSystem.ContainsKey(cachedPath)) {
                string conversionKey = sourceUV.ToLower() + "to" + targetUV.ToLower();
                try {
                    switch (conversionKey) {
                        case "bibotogen2": FastUVTransfer.BiboToGen2(image, cachedPath); break;
                        case "bibotogen3": FastUVTransfer.BiboToGen3(image, cachedPath); break;
                        case "gen3togen2": FastUVTransfer.Gen3ToGen2(image, cachedPath); break;
                        case "gen3tobibo": FastUVTransfer.Gen3ToBibo(image, cachedPath); break;
                        case "gen2tobibo": FastUVTransfer.Gen2ToBibo(image, cachedPath); break;
                        case "gen2togen3": FastUVTransfer.Gen2ToGen3(image, cachedPath); break;
                        case "otopoptovanillalala": FastUVTransfer.OtopopToVanillaLala(image, cachedPath); break;
                        case "vanillalalatootopop": FastUVTransfer.VanillaLalaToOtopop(image, cachedPath); break;
                        case "vanillalalatoasymlala": FastUVTransfer.VanillaLalaToAsymLala(image, cachedPath); break;
                        case "asymlalatovanillalala": FastUVTransfer.AsymLalaToVanillaLala(image, cachedPath); break;
                        case "asymlalatootopop": FastUVTransfer.AsymLalaToOtopop(image, cachedPath); break;
                        case "otopoptoasymlala": FastUVTransfer.OtopopToAsymLala(image, cachedPath); break;
                        // Cross-gender routes convert through the bibo/TBSE maps, leaving the layer unconverted while a map is missing.
                        case "bibototbse":
                        case "gen3totbse":
                        case "gen2totbse":
                        case "tcbetobibo":
                        case "tcbetogen3":
                        case "tcbetogen2":
                        case "tcbetovanillamale":
                        case "bibotovanillamale":
                        case "gen3tovanillamale":
                        case "gen2tovanillamale":
                            FastUVTransfer.ConvertSheet(image, cachedPath, sourceUV, targetUV); break;
                    }
                } catch { }
            }
            if (FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(cachedPath) || TexIO.VirtualFileSystem.ContainsKey(cachedPath)) {
                return cachedPath;
            }
            return image;
        }

        public static string MergeImageLayers(List<string> images, List<string> uvs, string targetUV, string ouputPath, float scale = 1.0f, System.Collections.Generic.List<System.Numerics.Vector4> tints = null, System.Collections.Generic.List<int> blendModes = null) {
            int maxX = 0;
            int maxY = 0;
            List<string> validPaths = new List<string>();
            List<System.Numerics.Vector4> validTints = new List<System.Numerics.Vector4>();
            List<int> validBlendModes = new List<int>();
            for (int i = 0; i < images.Count; i++) {
                var image = images[i];
                if (!string.IsNullOrEmpty(image) && (FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(image) || image.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase))) {
                    string pathToLoad = ResolveLayerPathForTargetUV(image, (uvs != null && i < uvs.Count) ? uvs[i] : null, targetUV);

                    validPaths.Add(pathToLoad);
                    if (tints != null && i < tints.Count) {
                        validTints.Add(tints[i]);
                    } else if (tints != null) {
                        validTints.Add(System.Numerics.Vector4.One);
                    }
                    if (blendModes != null && i < blendModes.Count) {
                        validBlendModes.Add(blendModes[i]);
                    } else if (blendModes != null) {
                        validBlendModes.Add(0);
                    }
                                        int width = 0, height = 0;
                    if (pathToLoad.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase)) {
                        if (TexIO.VirtualFileSystem.TryGetValue(pathToLoad, out var memFile)) {
                            width = memFile.Width;
                            height = memFile.Height;
                        }
                    } else if (pathToLoad.EndsWith(".tex", StringComparison.OrdinalIgnoreCase)) {
                        try {
                            using (var stream = new FileStream(pathToLoad, FileMode.Open, FileAccess.Read)) {
                                var scratch = global::Penumbra.LTCImport.Textures.PenumbraTexFileParser.Parse(stream);
                                width = scratch.Meta.Width;
                                height = scratch.Meta.Height;
                            }
                        } catch {}
                    } else {
                        try {
                            var cachedDims = ComputeSharpLayering.GetDimensions(pathToLoad);
                            if (cachedDims.Width > 0 && cachedDims.Height > 0) {
                                width = cachedDims.Width;
                                height = cachedDims.Height;
                            } else {
                                var info = SixLabors.ImageSharp.Image.Identify(pathToLoad);
                                if (info != null) {
                                    width = info.Width;
                                    height = info.Height;
                                }
                            }
                        } catch {}
                    }
                    if (width == 0 || height == 0) {
                        using (var bitmap = TexIO.ResolveBitmap(pathToLoad)) {
                            width = bitmap.Width;
                            height = bitmap.Height;
                        }
                    }

                    if (width > maxX) maxX = width;
                    if (height > maxY) maxY = height;
                }
            }

            if (validPaths.Count == 0) return ouputPath;

            if (scale > 0.0f && scale < 1.0f) {
                maxX = Math.Max(1, (int)(maxX * scale));
                maxY = Math.Max(1, (int)(maxY * scale));
            }

            bool hasTints = false;
            if (tints != null) {
                tints = validTints;
                for (int t = 0; t < tints.Count && t < validPaths.Count; t++) {
                    if (tints[t] != System.Numerics.Vector4.One) { hasTints = true; break; }
                }
            }

            bool hasBlendModes = false;
            if (blendModes != null) {
                blendModes = validBlendModes;
                for (int b = 0; b < blendModes.Count && b < validPaths.Count; b++) {
                    if (blendModes[b] != 0) { hasBlendModes = true; break; }
                }
            }

            if (validPaths.Count == 1 && (scale == 1.0f || scale <= 0.0f) && !hasTints && !hasBlendModes) {
                // Fast path for single images with no scaling and no tinting - bypass entirely!
                return validPaths[0];
            } else {
                bool gpuSuccess = false;
                try {
                    System.Text.StringBuilder bench = new System.Text.StringBuilder();
                    bench.AppendLine($"--- MergeImageLayers Benchmark ({validPaths.Count} layers) ---");
                    System.Diagnostics.Stopwatch totalTimer = System.Diagnostics.Stopwatch.StartNew();

                    System.Diagnostics.Stopwatch gpuTimer = System.Diagnostics.Stopwatch.StartNew();
                    Bitmap outputBitmap = TryD3D11MergeMultiple(validPaths, maxX, maxY, tints, blendModes)
                        ?? ComputeSharpLayering.MergeMultipleImagesGpuFromPaths(validPaths, maxX, maxY, tints, false, blendModes);
                    gpuTimer.Stop();
                    bench.AppendLine($"GPU Load+Merge (unified): {gpuTimer.ElapsedMilliseconds}ms");
                    
                    System.Diagnostics.Stopwatch saveTimer = System.Diagnostics.Stopwatch.StartNew();
                    if (!ouputPath.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase)) {
                        string dir = Path.GetDirectoryName(ouputPath);
                        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    }
                    TexIO.SaveBitmapFast(outputBitmap, ouputPath);
                    ComputeSharpLayering.InvalidateCache(ouputPath);
                    string saveMode = ouputPath.StartsWith("memory:\\") ? "Memory Dump" : (ouputPath.EndsWith(".raw") ? "Raw Dump" : "PNG Encode");
                    bench.AppendLine($"SaveBitmapFast ({saveMode} + IO): {saveTimer.ElapsedMilliseconds}ms");
                    
                    outputBitmap.Dispose();
                    gpuSuccess = true;
                    
                    totalTimer.Stop();
                    bench.AppendLine($"Total MergeImageLayers Time: {totalTimer.ElapsedMilliseconds}ms\n");
                    try { System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "GPU_Benchmark.txt"), bench.ToString()); } catch {}

                } catch (Exception ex) {
                    try { System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "GPU_Fallback_Error.txt"), ex.ToString()); } catch {}
                    System.Diagnostics.Debug.WriteLine($"[ImageManipulation.MergeImageLayers] GPU failed, falling back to ImageSharp: {ex.Message}");
                    gpuSuccess = false;
                }

                if (!gpuSuccess) {
                    using (var outputImage = new SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>(maxX, maxY)) {
                        int t = 0;
                        foreach (var image in validPaths) {
                            using (var bitmap = TexIO.ResolveBitmap(image)) {
                                using (var layer = TexIO.BitmapToImageSharp(bitmap)) {
                                    if (layer.Width != maxX || layer.Height != maxY) {
                                        layer.Mutate(o => o.Resize(new SixLabors.ImageSharp.Size(maxX, maxY)));
                                    }
                                    if (tints != null && t < tints.Count && tints[t] != System.Numerics.Vector4.One) {
                                        var tint = tints[t];
                                        layer.ProcessPixelRows(accessor => {
                                            for (int y = 0; y < accessor.Height; y++) {
                                                var row = accessor.GetRowSpan(y);
                                                for (int x = 0; x < row.Length; x++) {
                                                    var pixel = row[x];
                                                    float r = (pixel.R / 255f) * tint.X;
                                                    float g = (pixel.G / 255f) * tint.Y;
                                                    float b = (pixel.B / 255f) * tint.Z;
                                                    float a = (pixel.A / 255f) * tint.W;
                                                    row[x] = new SixLabors.ImageSharp.PixelFormats.Rgba32(
                                                        (byte)Math.Clamp(r * 255f, 0, 255),
                                                        (byte)Math.Clamp(g * 255f, 0, 255),
                                                        (byte)Math.Clamp(b * 255f, 0, 255),
                                                        (byte)Math.Clamp(a * 255f, 0, 255));
                                                }
                                            }
                                        });
                                    }
                                    outputImage.Mutate(o => o.DrawImage(layer, new SixLabors.ImageSharp.Point(0, 0), PixelColorBlendingMode.Normal, 1f));
                                }
                            }
                            t++;
                        }
                        var encoder = new SixLabors.ImageSharp.Formats.Png.PngEncoder() {
                            TransparentColorMode = SixLabors.ImageSharp.Formats.Png.PngTransparentColorMode.Preserve,
                            ColorType = SixLabors.ImageSharp.Formats.Png.PngColorType.RgbWithAlpha,
                        };
                        if (ouputPath.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase)) {
                            using (var bitmap = TexIO.ImageSharpToBitmap(outputImage)) {
                                TexIO.SaveBitmapFast(bitmap, ouputPath);
                            }
                        } else {
                            string dir = Path.GetDirectoryName(ouputPath);
                            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                            outputImage.SaveAsPng(ouputPath, encoder);
                        }
                        ComputeSharpLayering.InvalidateCache(ouputPath);
                    }
                }
                return ouputPath;
            }
        }

        public static Image<Rgba32> RGBFriendlyTransparentResize(Image<Rgba32> source, int width, int height) {
            var values = SplitRGBAndAlpha(TexIO.ImageSharpToBitmap(source));
            var rgb = TexIO.Resize(values[0], width, height);
            var alpha = TexIO.Resize(values[1], width, height);
            var mergedResult = MergeAlphaToRGB(alpha, rgb);
            return TexIO.BitmapToImageSharp(mergedResult);
        }
        private static void BlendImageOnto(Image<Rgba32> srcImage, Image<Rgba32> dstImage) {
            var srcFrame = srcImage.Frames.RootFrame;
            var dstFrame = dstImage.Frames.RootFrame;

            int height = Math.Min(srcFrame.Height, dstFrame.Height);
            int width = Math.Min(srcFrame.Width, dstFrame.Width);

            // Buffer to store source rows temporarily
            Rgba32[][] srcRows = new Rgba32[height][];

            // Step 1: Extract source rows to buffer
            srcFrame.ProcessPixelRows(srcAccessor =>
            {
                for (int y = 0; y < height; y++) {
                    var srcRowSpan = srcAccessor.GetRowSpan(y);
                    srcRows[y] = srcRowSpan.Slice(0, width).ToArray(); // Crop to width
                }
            });

            // Step 2: Process destination rows and blend with source rows
            dstFrame.ProcessPixelRows(dstAccessor =>
            {
                for (int y = 0; y < height; y++) {
                    var dstRowSpan = dstAccessor.GetRowSpan(y);
                    var srcRow = srcRows[y];

                    for (int x = 0; x < width; x++) {
                        dstRowSpan[x] = BlendPixel(srcRow[x], dstRowSpan[x]);
                    }
                }
            });
        }


        private static Rgba32 BlendPixel(Rgba32 src, Rgba32 dst) {
            if (src.A == 0) {
                return dst; // Keep destination unchanged if source is fully transparent
            }

            float srcA = src.A / 255f;
            float dstA = dst.A / 255f;
            float outA = srcA + dstA * (1 - srcA);

            byte outR = (byte)((src.R * srcA + dst.R * dstA * (1 - srcA)) / (outA > 0 ? outA : 1));
            byte outG = (byte)((src.G * srcA + dst.G * dstA * (1 - srcA)) / (outA > 0 ? outA : 1));
            byte outB = (byte)((src.B * srcA + dst.B * dstA * (1 - srcA)) / (outA > 0 ? outA : 1));
            byte outAlpha = (byte)(outA * 255);

            return new Rgba32(outR, outG, outB, outAlpha);
        }

        public static void ConvertLegacyAuRaTail(string inputTexture, int tailNumber, bool gender, string baseDirectory = "", bool useFastUVTransfer = true) {
            string pathInput = Path.Combine(string.IsNullOrEmpty(baseDirectory) ? GlobalPathStorage.OriginalBaseDirectory : baseDirectory,
                $"res\\model\\tail\\input\\{(gender ? "AuRa_Female" : "AuRa_Male")}\\{tailNumber}\\3D\\c1401t000{tailNumber}_til.fbx");
            string outputInput = Path.Combine(string.IsNullOrEmpty(baseDirectory) ? GlobalPathStorage.OriginalBaseDirectory : baseDirectory,
                $"res\\model\\tail\\output\\{(gender ? "AuRa_Female" : "AuRa_Male")}\\{tailNumber}\\3D\\c1401t000{tailNumber}_til.fbx");
            if (useFastUVTransfer) {
                string mapName = $"tail_{(gender ? "female" : "male")}_{tailNumber}_transfer.tif";
                FastUVTransfer.PerformModularTransfer(pathInput, outputInput, inputTexture, ImageManipulation.AddSuffix(inputTexture, "_dawntrail"), mapName);
            } else {
                XNormal.CallXNormal(pathInput, outputInput, inputTexture, ImageManipulation.AddSuffix(inputTexture, "_dawntrail"), false, 1024, 2048, true);
            }
        }
    }
}






