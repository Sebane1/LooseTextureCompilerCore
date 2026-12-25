using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading.Tasks;

namespace FFXIVLooseTextureCompiler.ImageProcessing {
    /// <summary>One diffuse layer's claim on suppression, with its art already resolved to the target UV.</summary>
    public sealed class SkinToneSuppressionLayer {
        public string ArtPath { get; set; }

        /// <summary>Proteus SkinToneMask semantics from 0 to 1, where 0 lets the skin tone through untouched.</summary>
        public float Mask { get; set; } = 1f;
    }

    /// <summary>
    /// Fades the normal map's blue channel, which skin.shpk reads as skin colour influence, under each diffuse layer's
    /// coverage so opaque art keeps its authored colour on any skin tone.
    /// </summary>
    public static class SkinToneSuppressor {
        /// <summary>Global strength multiplier mirroring Proteus's SkinColorSuppression setting, where 0 disables suppression.</summary>
        public static float GlobalStrength { get; set; } = 1f;

        /// <summary>Fades the output normal's blue channel in place, layer by layer, weighted by coverage and diffuse luminance.</summary>
        public static void Suppress(Bitmap normal, List<SkinToneSuppressionLayer> layers, Bitmap luminanceSource) {
            if (normal == null || layers == null || layers.Count == 0 || GlobalStrength <= 0f) return;
            if (normal.PixelFormat != PixelFormat.Format32bppArgb) {
                System.Diagnostics.Debug.WriteLine($"[SkinToneSuppressor] skipped, unexpected pixel format {normal.PixelFormat}");
                return;
            }

            int width = normal.Width;
            int height = normal.Height;

            Bitmap luminance = null;
            if (luminanceSource != null)
                luminance = ResizeTo(luminanceSource, width, height);

            try {
                for (int i = 0; i < layers.Count; i++) {
                    var layer = layers[i];
                    float strength = GlobalStrength * Math.Clamp(layer.Mask, 0f, 1f);
                    if (strength <= 0f || string.IsNullOrEmpty(layer.ArtPath)) continue;

                    Bitmap coverage;
                    using (Bitmap art = TexIO.ResolveBitmap(layer.ArtPath)) {
                        if (art == null) continue;
                        coverage = ResizeTo(art, width, height);
                    }

                    FadeLayer(normal, coverage, luminance, strength);
                    coverage.Dispose();
                }
            } finally {
                luminance?.Dispose();
            }
        }

        private static void FadeLayer(Bitmap normal, Bitmap coverage, Bitmap luminance, float strength) {
            int width = normal.Width;
            int height = normal.Height;

            LockBitmap normalBits = new LockBitmap(normal);
            LockBitmap coverageBits = new LockBitmap(coverage);
            LockBitmap luminanceBits = luminance != null ? new LockBitmap(luminance) : null;
            normalBits.LockBits();
            coverageBits.LockBits();
            luminanceBits?.LockBits();

            byte[] normalPixels = normalBits.Pixels;
            byte[] coveragePixels = coverageBits.Pixels;
            byte[] luminancePixels = luminanceBits?.Pixels;

            Parallel.For(0, height, y => {
                int row = y * width * 4;
                for (int x = 0; x < width; x++) {
                    int p = row + x * 4;
                    float a = coveragePixels[p + 3] / 255f * strength;
                    if (a <= 0f) continue;
                    if (luminancePixels != null) {
                        float lum = (0.299f * luminancePixels[p + 2] + 0.587f * luminancePixels[p + 1] + 0.114f * luminancePixels[p + 0]) / 255f;
                        a *= lum;
                        if (a <= 0f) continue;
                    }
                    if (a > 1f) a = 1f;
                    // BGRA order puts blue first.
                    normalPixels[p + 0] = (byte)(normalPixels[p + 0] * (1f - a));
                }
            });

            normalBits.UnlockBits();
            coverageBits.UnlockBits();
            luminanceBits?.UnlockBits();
        }

        private static Bitmap ResizeTo(Bitmap source, int width, int height) {
            Bitmap target = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            return ImageManipulation.DrawImage(target, source, 0, 0, width, height);
        }
    }
}