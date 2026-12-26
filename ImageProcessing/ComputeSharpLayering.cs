using ComputeSharp;
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace FFXIVLooseTextureCompiler.ImageProcessing {

    [ThreadGroupSize(1024, 1, 1)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct LayerImagesShader : IComputeShader {
        public readonly ReadOnlyTexture2D<Bgra32, float4> BottomLayer;
        public readonly ReadOnlyTexture2D<Bgra32, float4> TopLayer;
        public readonly ReadWriteTexture2D<Bgra32, float4> Output;
        public readonly int DestWidth;
        public readonly int DestHeight;
        public readonly int SrcWidth;
        public readonly int SrcHeight;

        public LayerImagesShader(
            ReadOnlyTexture2D<Bgra32, float4> bottomLayer, 
            ReadOnlyTexture2D<Bgra32, float4> topLayer, 
            ReadWriteTexture2D<Bgra32, float4> output, 
            int destWidth, int destHeight, int srcWidth, int srcHeight) {
            BottomLayer = bottomLayer;
            TopLayer = topLayer;
            Output = output;
            DestWidth = destWidth;
            DestHeight = destHeight;
            SrcWidth = srcWidth;
            SrcHeight = srcHeight;
        }

        public void Execute() {
            int idx = ThreadIds.X;
            if (idx >= DestWidth * DestHeight) return;

            int y = idx / DestWidth;
            int x = idx % DestWidth;
            int2 pos = new int2(x, y);

            float4 bottomPixel = BottomLayer[pos];

            float srcAspect = (float)SrcWidth / (float)SrcHeight;
            float scaledWidth = (float)DestHeight * srcAspect;
            float scaledHeight = (float)DestHeight;
            
            float srcXf = (float)x / scaledWidth * SrcWidth;
            float srcYf = (float)y / scaledHeight * SrcHeight;

            float4 topPixel = float4.Zero;
            
            if (srcXf >= 0.0f && srcXf < (float)SrcWidth && srcYf >= 0.0f && srcYf < (float)SrcHeight) {
                int srcX = Hlsl.Clamp((int)srcXf, 0, SrcWidth - 1);
                int srcY = Hlsl.Clamp((int)srcYf, 0, SrcHeight - 1);
                topPixel = TopLayer[new int2(srcX, srcY)];
            }

            // Alpha composite topLayer over bottomLayer's RGB (which is bottomPixel with Alpha=1.0)
            float topA = topPixel.W;
            
            float outR = topPixel.Z * topA + bottomPixel.Z * (1.0f - topA);
            float outG = topPixel.Y * topA + bottomPixel.Y * (1.0f - topA);
            float outB = topPixel.X * topA + bottomPixel.X * (1.0f - topA);
            
            // The alpha of the final image should remain the alpha of the bottom layer
            float outA = bottomPixel.W;

            Output[pos] = new float4(outB, outG, outR, outA);
        }
    }

    [ThreadGroupSize(1024, 1, 1)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct MaxImagesShader : IComputeShader {
        public readonly ReadOnlyTexture2D<Bgra32, float4> BottomLayer;
        public readonly ReadOnlyTexture2D<Bgra32, float4> TopLayer;
        public readonly ReadWriteTexture2D<Bgra32, float4> Output;
        public readonly int DestWidth;
        public readonly int DestHeight;
        public readonly int SrcWidth;
        public readonly int SrcHeight;

        public MaxImagesShader(
            ReadOnlyTexture2D<Bgra32, float4> bottomLayer, 
            ReadOnlyTexture2D<Bgra32, float4> topLayer, 
            ReadWriteTexture2D<Bgra32, float4> output, 
            int destWidth, int destHeight, int srcWidth, int srcHeight) {
            BottomLayer = bottomLayer;
            TopLayer = topLayer;
            Output = output;
            DestWidth = destWidth;
            DestHeight = destHeight;
            SrcWidth = srcWidth;
            SrcHeight = srcHeight;
        }

        public void Execute() {
            int idx = ThreadIds.X;

            if (idx >= DestWidth * DestHeight) {
                return;
            }

            int x = idx % DestWidth;
            int y = idx / DestWidth;
            int2 pos = new int2(x, y);

            float4 bottomPixel = BottomLayer[pos];
            
            float widthRatio = (float)SrcHeight / DestHeight;
            int scaledTopWidth = (int)(DestHeight * widthRatio);
            
            float srcXf = (float)x / scaledTopWidth * SrcWidth;
            float srcYf = (float)y / DestHeight * SrcHeight;

            float4 topPixel = float4.Zero;
            
            if (x < scaledTopWidth && srcXf < SrcWidth && srcYf < SrcHeight) {
                int srcX = Hlsl.Clamp((int)srcXf, 0, SrcWidth - 1);
                int srcY = Hlsl.Clamp((int)srcYf, 0, SrcHeight - 1);
                topPixel = TopLayer[new int2(srcX, srcY)];
            }

            float outR = Hlsl.Max(topPixel.Z, bottomPixel.Z);
            float outG = Hlsl.Max(topPixel.Y, bottomPixel.Y);
            float outB = Hlsl.Max(topPixel.X, bottomPixel.X);
            
            float outA = Hlsl.Max(topPixel.W, bottomPixel.W);

            Output[pos] = new float4(outB, outG, outR, outA);
        }
    }

    [ThreadGroupSize(1024, 1, 1)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct MergeImagesShader : IComputeShader {
        public readonly ReadOnlyTexture2D<Bgra32, float4> BottomLayer;
        public readonly ReadOnlyTexture2D<Bgra32, float4> TopLayer;
        public readonly ReadWriteTexture2D<Bgra32, float4> Output;
        public readonly int DestWidth;
        public readonly int DestHeight;
        public readonly int SrcWidth;
        public readonly int SrcHeight;

        public MergeImagesShader(
            ReadOnlyTexture2D<Bgra32, float4> bottomLayer, 
            ReadOnlyTexture2D<Bgra32, float4> topLayer, 
            ReadWriteTexture2D<Bgra32, float4> output, 
            int destWidth, int destHeight, int srcWidth, int srcHeight) {
            BottomLayer = bottomLayer;
            TopLayer = topLayer;
            Output = output;
            DestWidth = destWidth;
            DestHeight = destHeight;
            SrcWidth = srcWidth;
            SrcHeight = srcHeight;
        }

        public void Execute() {
            int idx = ThreadIds.X;
            if (idx >= DestWidth * DestHeight) return;

            int y = idx / DestWidth;
            int x = idx % DestWidth;
            int2 pos = new int2(x, y);

            float4 bottomPixel = BottomLayer[pos];
            float srcAspect = (float)SrcWidth / (float)SrcHeight;
            float scaledWidth = (float)DestHeight * srcAspect;
            float scaledHeight = (float)DestHeight;
            
            float srcXf = (float)x / scaledWidth * SrcWidth;
            float srcYf = (float)y / scaledHeight * SrcHeight;

            float4 topPixel = float4.Zero;
            
            if (srcXf >= 0.0f && srcXf < (float)SrcWidth && srcYf >= 0.0f && srcYf < (float)SrcHeight) {
                int srcX = Hlsl.Clamp((int)srcXf, 0, SrcWidth - 1);
                int srcY = Hlsl.Clamp((int)srcYf, 0, SrcHeight - 1);
                topPixel = TopLayer[new int2(srcX, srcY)];
            }

            float topA = topPixel.W;
            float bottomA = bottomPixel.W;
            float outA = topA + bottomA * (1.0f - topA);
            
            float outR = 0;
            float outG = 0;
            float outB = 0;
            
            if (outA > 0) {
                outR = (topPixel.Z * topA + bottomPixel.Z * bottomA * (1.0f - topA)) / outA;
                outG = (topPixel.Y * topA + bottomPixel.Y * bottomA * (1.0f - topA)) / outA;
                outB = (topPixel.X * topA + bottomPixel.X * bottomA * (1.0f - topA)) / outA;
            }

            Output[pos] = new float4(outB, outG, outR, outA);
        }
    }

    [ThreadGroupSize(1024, 1, 1)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct DawntrailSkinMultiShader : IComputeShader {
        public readonly ReadOnlyTexture2D<Bgra32, float4> Input;
        public readonly ReadWriteTexture2D<Bgra32, float4> Output;
        public readonly int Width;
        public readonly int Height;

        public DawntrailSkinMultiShader(
            ReadOnlyTexture2D<Bgra32, float4> input, 
            ReadWriteTexture2D<Bgra32, float4> output, 
            int width, int height) {
            Input = input;
            Output = output;
            Width = width;
            Height = height;
        }

        public void Execute() {
            int idx = ThreadIds.X;
            if (idx >= Width * Height) return;

            int y = idx / Width;
            int x = idx % Width;
            int2 pos = new int2(x, y);

            float4 pixel = Input[pos];
            
            float r = pixel.X;
            float b = pixel.Z;

            float outR = r;
            float outG = 1.0f - b;
            float outB = 152.0f / 255.0f;
            float outA = 1.0f;

            Output[pos] = new float4(outR, outG, outB, outA);
        }
    }

    [ThreadGroupSize(1024, 1, 1)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct MergeImagesPingPongShader : IComputeShader {
        public readonly ReadWriteTexture2D<Bgra32, float4> BottomLayer;
        public readonly ReadOnlyTexture2D<Bgra32, float4> TopLayer;
        public readonly ReadWriteTexture2D<Bgra32, float4> Output;
        public readonly int DestWidth;
        public readonly int DestHeight;
        public readonly int SrcWidth;
        public readonly int SrcHeight;

        public MergeImagesPingPongShader(
            ReadWriteTexture2D<Bgra32, float4> bottomLayer, 
            ReadOnlyTexture2D<Bgra32, float4> topLayer, 
            ReadWriteTexture2D<Bgra32, float4> output, 
            int destWidth, int destHeight, int srcWidth, int srcHeight) {
            BottomLayer = bottomLayer;
            TopLayer = topLayer;
            Output = output;
            DestWidth = destWidth;
            DestHeight = destHeight;
            SrcWidth = srcWidth;
            SrcHeight = srcHeight;
        }

        public void Execute() {
            int idx = ThreadIds.X;
            if (idx >= DestWidth * DestHeight) return;

            int y = idx / DestWidth;
            int x = idx % DestWidth;
            int2 pos = new int2(x, y);

            float4 bottomPixel = BottomLayer[pos];
            float srcAspect = (float)SrcWidth / (float)SrcHeight;
            float scaledWidth = (float)DestHeight * srcAspect;
            float scaledHeight = (float)DestHeight;
            
            float srcXf = (float)x / scaledWidth * SrcWidth;
            float srcYf = (float)y / scaledHeight * SrcHeight;

            float4 topPixel = float4.Zero;
            
            if (srcXf >= 0.0f && srcXf < (float)SrcWidth && srcYf >= 0.0f && srcYf < (float)SrcHeight) {
                int srcX = Hlsl.Clamp((int)srcXf, 0, SrcWidth - 1);
                int srcY = Hlsl.Clamp((int)srcYf, 0, SrcHeight - 1);
                topPixel = TopLayer[new int2(srcX, srcY)];
            }

            float topA = topPixel.W;
            float bottomA = bottomPixel.W;
            float outA = topA + bottomA * (1.0f - topA);
            
            float outR = 0;
            float outG = 0;
            float outB = 0;
            
            if (outA > 0) {
                outR = (topPixel.Z * topA + bottomPixel.Z * bottomA * (1.0f - topA)) / outA;
                outG = (topPixel.Y * topA + bottomPixel.Y * bottomA * (1.0f - topA)) / outA;
                outB = (topPixel.X * topA + bottomPixel.X * bottomA * (1.0f - topA)) / outA;
            }

            Output[pos] = new float4(outB, outG, outR, outA);
        }
    }

    [ThreadGroupSize(1024, 1, 1)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct MergeImagesPingPongTintedShader : IComputeShader {
        public readonly ReadWriteTexture2D<Bgra32, float4> BottomLayer;
        public readonly ReadOnlyTexture2D<Bgra32, float4> TopLayer;
        public readonly ReadWriteTexture2D<Bgra32, float4> Output;
        public readonly int DestWidth;
        public readonly int DestHeight;
        public readonly int SrcWidth;
        public readonly int SrcHeight;
        public readonly float4 Tint;
        public readonly int BlendMode;

        public MergeImagesPingPongTintedShader(
            ReadWriteTexture2D<Bgra32, float4> bottomLayer, 
            ReadOnlyTexture2D<Bgra32, float4> topLayer, 
            ReadWriteTexture2D<Bgra32, float4> output, 
            int destWidth, int destHeight, int srcWidth, int srcHeight, float4 tint, int blendMode = 0) {
            BottomLayer = bottomLayer;
            TopLayer = topLayer;
            Output = output;
            DestWidth = destWidth;
            DestHeight = destHeight;
            SrcWidth = srcWidth;
            SrcHeight = srcHeight;
            Tint = tint;
            BlendMode = blendMode;
        }

        private float BlendChannel(float b, float t) {
            if (BlendMode == 1) return b * t; // Multiply
            if (BlendMode == 2) return 1.0f - (1.0f - b) * (1.0f - t); // Screen
            if (BlendMode == 3) return b < 0.5f ? 2.0f * b * t : 1.0f - 2.0f * (1.0f - b) * (1.0f - t); // Overlay
            if (BlendMode == 4) {
                return t < 0.5f
                    ? 2.0f * b * t + b * b * (1.0f - 2.0f * t)
                    : Hlsl.Sqrt(b) * (2.0f * t - 1.0f) + 2.0f * b * (1.0f - t); // Soft Light
            }
            if (BlendMode == 5) return t < 0.5f ? 2.0f * b * t : 1.0f - 2.0f * (1.0f - b) * (1.0f - t); // Hard Light
            if (BlendMode == 6) return t >= 1.0f ? 1.0f : Hlsl.Min(1.0f, b / Hlsl.Max(1e-6f, 1.0f - t)); // Color Dodge
            if (BlendMode == 7) return t <= 0.0f ? 0.0f : Hlsl.Max(0.0f, 1.0f - (1.0f - b) / Hlsl.Max(1e-6f, t)); // Color Burn
            if (BlendMode == 8) return Hlsl.Min(b, t); // Darken
            if (BlendMode == 9) return Hlsl.Max(b, t); // Lighten
            if (BlendMode == 10) return Hlsl.Abs(b - t); // Difference
            if (BlendMode == 11) return b + t - 2.0f * b * t; // Exclusion
            if (BlendMode == 12) return Hlsl.Min(1.0f, b + t); // Add
            return t; // Normal
        }

        public void Execute() {
            int idx = ThreadIds.X;
            if (idx >= DestWidth * DestHeight) return;

            int y = idx / DestWidth;
            int x = idx % DestWidth;
            int2 pos = new int2(x, y);

            float4 bottomPixel = BottomLayer[pos];
            float srcAspect = (float)SrcWidth / (float)SrcHeight;
            float scaledWidth = (float)DestHeight * srcAspect;
            float scaledHeight = (float)DestHeight;
            
            float srcXf = (float)x / scaledWidth * SrcWidth;
            float srcYf = (float)y / scaledHeight * SrcHeight;

            float4 topPixel = float4.Zero;
            
            if (srcXf >= 0.0f && srcXf < (float)SrcWidth && srcYf >= 0.0f && srcYf < (float)SrcHeight) {
                int srcX = Hlsl.Clamp((int)srcXf, 0, SrcWidth - 1);
                int srcY = Hlsl.Clamp((int)srcYf, 0, SrcHeight - 1);
                topPixel = TopLayer[new int2(srcX, srcY)] * Tint;
            }

            float topA = topPixel.W;
            float bottomA = bottomPixel.W;
            float outA = topA + bottomA * (1.0f - topA);
            
            float outR = 0;
            float outG = 0;
            float outB = 0;
            
            if (outA > 0) {
                float bottomR = bottomPixel.Z;
                float bottomG = bottomPixel.Y;
                float bottomB = bottomPixel.X;
                float topR = topPixel.Z;
                float topG = topPixel.Y;
                float topB = topPixel.X;

                float blendedR = BlendMode == 0 ? topR : BlendChannel(bottomR, topR);
                float blendedG = BlendMode == 0 ? topG : BlendChannel(bottomG, topG);
                float blendedB = BlendMode == 0 ? topB : BlendChannel(bottomB, topB);

                outR = (blendedR * topA + bottomR * bottomA * (1.0f - topA)) / outA;
                outG = (blendedG * topA + bottomG * bottomA * (1.0f - topA)) / outA;
                outB = (blendedB * topA + bottomB * bottomA * (1.0f - topA)) / outA;
            }

            Output[pos] = new float4(outB, outG, outR, outA);
        }
    }

    [ThreadGroupSize(1024, 1, 1)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct MergeGlowImagesPingPongShader : IComputeShader {
        public readonly ReadWriteTexture2D<Bgra32, float4> BottomLayer;
        public readonly ReadOnlyTexture2D<Bgra32, float4> TopLayer;
        public readonly ReadWriteTexture2D<Bgra32, float4> Output;
        public readonly int DestWidth;
        public readonly int DestHeight;
        public readonly int SrcWidth;
        public readonly int SrcHeight;

        public MergeGlowImagesPingPongShader(
            ReadWriteTexture2D<Bgra32, float4> bottomLayer, 
            ReadOnlyTexture2D<Bgra32, float4> topLayer, 
            ReadWriteTexture2D<Bgra32, float4> output, 
            int destWidth, int destHeight, int srcWidth, int srcHeight) {
            BottomLayer = bottomLayer;
            TopLayer = topLayer;
            Output = output;
            DestWidth = destWidth;
            DestHeight = destHeight;
            SrcWidth = srcWidth;
            SrcHeight = srcHeight;
        }

        public void Execute() {
            int idx = ThreadIds.X;
            if (idx >= DestWidth * DestHeight) return;

            int y = idx / DestWidth;
            int x = idx % DestWidth;
            int2 pos = new int2(x, y);

            float4 bottomPixel = BottomLayer[pos];
            float srcAspect = (float)SrcWidth / (float)SrcHeight;
            float scaledWidth = (float)DestHeight * srcAspect;
            float scaledHeight = (float)DestHeight;
            
            float srcXf = (float)x / scaledWidth * SrcWidth;
            float srcYf = (float)y / scaledHeight * SrcHeight;

            float4 topPixel = float4.Zero;
            
            if (srcXf >= 0.0f && srcXf < (float)SrcWidth && srcYf >= 0.0f && srcYf < (float)SrcHeight) {
                int srcX = Hlsl.Clamp((int)srcXf, 0, SrcWidth - 1);
                int srcY = Hlsl.Clamp((int)srcYf, 0, SrcHeight - 1);
                topPixel = TopLayer[new int2(srcX, srcY)];
            }

            // Glow blending: pick the brightest pixel instead of alpha blending
            float outB = Hlsl.Max(bottomPixel.X, topPixel.X);
            float outG = Hlsl.Max(bottomPixel.Y, topPixel.Y);
            float outR = Hlsl.Max(bottomPixel.Z, topPixel.Z);
            float outA = 1.0f; // Glow maps are opaque

            Output[pos] = new float4(outB, outG, outR, outA);
        }
    }

    [ThreadGroupSize(1024, 1, 1)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct MergeGlowImagesPingPongTintedShader : IComputeShader {
        public readonly ReadWriteTexture2D<Bgra32, float4> BottomLayer;
        public readonly ReadOnlyTexture2D<Bgra32, float4> TopLayer;
        public readonly ReadWriteTexture2D<Bgra32, float4> Output;
        public readonly int DestWidth;
        public readonly int DestHeight;
        public readonly int SrcWidth;
        public readonly int SrcHeight;
        public readonly float4 Tint;

        public MergeGlowImagesPingPongTintedShader(
            ReadWriteTexture2D<Bgra32, float4> bottomLayer, 
            ReadOnlyTexture2D<Bgra32, float4> topLayer, 
            ReadWriteTexture2D<Bgra32, float4> output, 
            int destWidth, int destHeight, int srcWidth, int srcHeight, float4 tint) {
            BottomLayer = bottomLayer;
            TopLayer = topLayer;
            Output = output;
            DestWidth = destWidth;
            DestHeight = destHeight;
            SrcWidth = srcWidth;
            SrcHeight = srcHeight;
            Tint = tint;
        }

        public void Execute() {
            int idx = ThreadIds.X;
            if (idx >= DestWidth * DestHeight) return;

            int y = idx / DestWidth;
            int x = idx % DestWidth;
            int2 pos = new int2(x, y);

            float4 bottomPixel = BottomLayer[pos];
            float srcAspect = (float)SrcWidth / (float)SrcHeight;
            float scaledWidth = (float)DestHeight * srcAspect;
            float scaledHeight = (float)DestHeight;
            
            float srcXf = (float)x / scaledWidth * SrcWidth;
            float srcYf = (float)y / scaledHeight * SrcHeight;

            float4 topPixel = float4.Zero;
            
            if (srcXf >= 0.0f && srcXf < (float)SrcWidth && srcYf >= 0.0f && srcYf < (float)SrcHeight) {
                int srcX = Hlsl.Clamp((int)srcXf, 0, SrcWidth - 1);
                int srcY = Hlsl.Clamp((int)srcYf, 0, SrcHeight - 1);
                topPixel = TopLayer[new int2(srcX, srcY)] * Tint;
            }

            // Glow blending: pick the brightest pixel instead of alpha blending
            float outB = Hlsl.Max(bottomPixel.X, topPixel.X);
            float outG = Hlsl.Max(bottomPixel.Y, topPixel.Y);
            float outR = Hlsl.Max(bottomPixel.Z, topPixel.Z);
            float outA = 1.0f; // Glow maps are opaque

            Output[pos] = new float4(outB, outG, outR, outA);
        }
    }

    [ThreadGroupSize(1024, 1, 1)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct CopyShader : IComputeShader {
        public readonly ReadOnlyTexture2D<Bgra32, float4> Source;
        public readonly ReadWriteTexture2D<Bgra32, float4> Destination;
        public readonly int Width;
        public readonly int Height;

        public CopyShader(ReadOnlyTexture2D<Bgra32, float4> source, ReadWriteTexture2D<Bgra32, float4> destination, int width, int height) {
            Source = source;
            Destination = destination;
            Width = width;
            Height = height;
        }

        public void Execute() {
            int idx = ThreadIds.X;
            if (idx >= Width * Height) return;

            int y = idx / Width;
            int x = idx % Width;
            int2 pos = new int2(x, y);

            Destination[pos] = Source[pos];
        }
    }

    [ThreadGroupSize(1024, 1, 1)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct MergeAlphaToRGBScalingShader : IComputeShader {
        public readonly ReadOnlyTexture2D<Bgra32, float4> Rgb;
        public readonly ReadOnlyTexture2D<Bgra32, float4> Alpha;
        public readonly ReadWriteTexture2D<Bgra32, float4> Output;
        public readonly int DestWidth;
        public readonly int DestHeight;
        public readonly int AlphaWidth;
        public readonly int AlphaHeight;
        public readonly int InvertAlpha;

        public MergeAlphaToRGBScalingShader(ReadOnlyTexture2D<Bgra32, float4> rgb, ReadOnlyTexture2D<Bgra32, float4> alpha, ReadWriteTexture2D<Bgra32, float4> output, int destWidth, int destHeight, int alphaWidth, int alphaHeight, int invertAlpha) {
            Rgb = rgb;
            Alpha = alpha;
            Output = output;
            DestWidth = destWidth;
            DestHeight = destHeight;
            AlphaWidth = alphaWidth;
            AlphaHeight = alphaHeight;
            InvertAlpha = invertAlpha;
        }

        public void Execute() {
            int idx = ThreadIds.X;
            if (idx >= DestWidth * DestHeight) return;

            int y = idx / DestWidth;
            int x = idx % DestWidth;
            int2 pos = new int2(x, y);

            float4 rgbPixel = Rgb[pos];
            
            float alphaXf = (float)x / DestWidth * AlphaWidth;
            float alphaYf = (float)y / DestHeight * AlphaHeight;
            int alphaX = Hlsl.Clamp((int)alphaXf, 0, AlphaWidth - 1);
            int alphaY = Hlsl.Clamp((int)alphaYf, 0, AlphaHeight - 1);
            float4 alphaPixel = Alpha[new int2(alphaX, alphaY)];
            
            float alphaVal = alphaPixel.Z;
            if (InvertAlpha == 1) {
                alphaVal = 1.0f - alphaVal;
            }

            Output[pos] = new float4(rgbPixel.X, rgbPixel.Y, rgbPixel.Z, alphaVal);
        }
    }

    [ThreadGroupSize(1024, 1, 1)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct MergeAlphaChannelToRGBScalingShader : IComputeShader {
        public readonly ReadOnlyTexture2D<Bgra32, float4> Rgb;
        public readonly ReadOnlyTexture2D<Bgra32, float4> Alpha;
        public readonly ReadWriteTexture2D<Bgra32, float4> Output;
        public readonly int DestWidth;
        public readonly int DestHeight;
        public readonly int AlphaWidth;
        public readonly int AlphaHeight;
        public readonly int InvertAlpha;

        public MergeAlphaChannelToRGBScalingShader(ReadOnlyTexture2D<Bgra32, float4> rgb, ReadOnlyTexture2D<Bgra32, float4> alpha, ReadWriteTexture2D<Bgra32, float4> output, int destWidth, int destHeight, int alphaWidth, int alphaHeight, int invertAlpha) {
            Rgb = rgb;
            Alpha = alpha;
            Output = output;
            DestWidth = destWidth;
            DestHeight = destHeight;
            AlphaWidth = alphaWidth;
            AlphaHeight = alphaHeight;
            InvertAlpha = invertAlpha;
        }

        public void Execute() {
            int idx = ThreadIds.X;
            if (idx >= DestWidth * DestHeight) return;

            int y = idx / DestWidth;
            int x = idx % DestWidth;
            int2 pos = new int2(x, y);

            float4 rgbPixel = Rgb[pos];
            
            float alphaXf = (float)x / DestWidth * AlphaWidth;
            float alphaYf = (float)y / DestHeight * AlphaHeight;
            int alphaX = Hlsl.Clamp((int)alphaXf, 0, AlphaWidth - 1);
            int alphaY = Hlsl.Clamp((int)alphaYf, 0, AlphaHeight - 1);
            float4 alphaPixel = Alpha[new int2(alphaX, alphaY)];
            
            float alphaVal = alphaPixel.W;
            if (InvertAlpha == 1) {
                alphaVal = 1.0f - alphaVal;
            }

            Output[pos] = new float4(rgbPixel.X, rgbPixel.Y, rgbPixel.Z, alphaVal);
        }
    }

    // Restores the base (underlay) layer's alpha channel onto the merged RGB result.
    // Used as a final pass in the ping-pong merge pipeline to preserve authoritative
    // alpha data (e.g. lip colour influence on face normals).
    [ThreadGroupSize(1024, 1, 1)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct RestoreBaseAlphaShader : IComputeShader {
        public readonly ReadWriteTexture2D<Bgra32, float4> Source;
        public readonly ReadOnlyTexture2D<Bgra32, float4> BaseLayer;
        public readonly ReadWriteTexture2D<Bgra32, float4> Output;
        public readonly int DestWidth;
        public readonly int DestHeight;
        public readonly int BaseWidth;
        public readonly int BaseHeight;

        public RestoreBaseAlphaShader(
            ReadWriteTexture2D<Bgra32, float4> source,
            ReadOnlyTexture2D<Bgra32, float4> baseLayer,
            ReadWriteTexture2D<Bgra32, float4> output,
            int destWidth, int destHeight, int baseWidth, int baseHeight) {
            Source = source;
            BaseLayer = baseLayer;
            Output = output;
            DestWidth = destWidth;
            DestHeight = destHeight;
            BaseWidth = baseWidth;
            BaseHeight = baseHeight;
        }

        public void Execute() {
            int idx = ThreadIds.X;
            if (idx >= DestWidth * DestHeight) return;

            int y = idx / DestWidth;
            int x = idx % DestWidth;
            int2 pos = new int2(x, y);

            float4 mergedPixel = Source[pos];

            // Sample the base layer's alpha at the corresponding position
            float baseXf = (float)x / DestWidth * BaseWidth;
            float baseYf = (float)y / DestHeight * BaseHeight;
            int baseX = Hlsl.Clamp((int)baseXf, 0, BaseWidth - 1);
            int baseY = Hlsl.Clamp((int)baseYf, 0, BaseHeight - 1);
            float4 basePixel = BaseLayer[new int2(baseX, baseY)];

            Output[pos] = new float4(mergedPixel.X, mergedPixel.Y, mergedPixel.Z, basePixel.W);
        }
    }

    /// <summary>
    /// Copies a source texture's RGB to the output with alpha forced to 1.0.
    /// Used as the first step when preserveBaseAlpha is true — the base layer's RGB
    /// must survive compositing even when its alpha is near-zero (e.g. face normals
    /// where alpha encodes lip colour influence, not transparency).
    /// </summary>
    [ThreadGroupSize(1024, 1, 1)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct CopyForceOpaqueShader : IComputeShader {
        public readonly ReadOnlyTexture2D<Bgra32, float4> Source;
        public readonly ReadWriteTexture2D<Bgra32, float4> Output;
        public readonly int DestWidth;
        public readonly int DestHeight;
        public readonly int SrcWidth;
        public readonly int SrcHeight;

        public CopyForceOpaqueShader(
            ReadOnlyTexture2D<Bgra32, float4> source,
            ReadWriteTexture2D<Bgra32, float4> output,
            int destWidth, int destHeight, int srcWidth, int srcHeight) {
            Source = source;
            Output = output;
            DestWidth = destWidth;
            DestHeight = destHeight;
            SrcWidth = srcWidth;
            SrcHeight = srcHeight;
        }

        public void Execute() {
            int idx = ThreadIds.X;
            if (idx >= DestWidth * DestHeight) return;

            int y = idx / DestWidth;
            int x = idx % DestWidth;
            int2 pos = new int2(x, y);

            // Map destination pixel to source coordinates
            float srcXf = (float)x / DestWidth * SrcWidth;
            float srcYf = (float)y / DestHeight * SrcHeight;
            int srcX = Hlsl.Clamp((int)srcXf, 0, SrcWidth - 1);
            int srcY = Hlsl.Clamp((int)srcYf, 0, SrcHeight - 1);
            float4 pixel = Source[new int2(srcX, srcY)];

            // Copy RGB, force alpha to 1.0 so compositing doesn't discard low-alpha RGB data
            Output[pos] = new float4(pixel.X, pixel.Y, pixel.Z, 1.0f);
        }
    }

    [ThreadGroupSize(1024, 1, 1)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct ClearShader : IComputeShader {
        public readonly ReadWriteTexture2D<Bgra32, float4> Output;
        public readonly int Width;
        public readonly int Height;

        public ClearShader(ReadWriteTexture2D<Bgra32, float4> output, int width, int height) {
            Output = output;
            Width = width;
            Height = height;
        }

        public void Execute() {
            int idx = ThreadIds.X;
            if (idx >= Width * Height) return;

            int y = idx / Width;
            int x = idx % Width;
            int2 pos = new int2(x, y);

            Output[pos] = new float4(0, 0, 0, 0);
        }
    }

    // Single-dispatch shader that composites ALL layers in one pass
    // Layer metadata layout in metaBuffer: [layerCount, destW, destH, <padding>,
    //                                       layer0_width, layer0_height, layer0_pixelOffset, <padding>,
    //                                       layer1_width, layer1_height, layer1_pixelOffset, <padding>, ...]
    [ThreadGroupSize(1024, 1, 1)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct MultiLayerMergeShader : IComputeShader {
        public readonly ReadOnlyBuffer<uint> AllPixels;
        public readonly ReadOnlyBuffer<int> Meta;
        public readonly ReadWriteTexture2D<Bgra32, float4> Output;

        public MultiLayerMergeShader(
            ReadOnlyBuffer<uint> allPixels,
            ReadOnlyBuffer<int> meta,
            ReadWriteTexture2D<Bgra32, float4> output) {
            AllPixels = allPixels;
            Meta = meta;
            Output = output;
        }

        public void Execute() {
            int layerCount = Meta[0];
            int destW = Meta[1];
            int destH = Meta[2];

            int idx = ThreadIds.X;
            if (idx >= destW * destH) return;

            int y = idx / destW;
            int x = idx % destW;

            // Accumulate: start transparent
            float accR = 0, accG = 0, accB = 0, accA = 0;

            for (int layer = 0; layer < layerCount; layer++) {
                int metaBase = 4 + layer * 4;
                int srcW = Meta[metaBase];
                int srcH = Meta[metaBase + 1];
                int pixelOffset = Meta[metaBase + 2];

                float srcAspect = (float)srcW / (float)srcH;
                float scaledWidth = (float)destH * srcAspect;
                float scaledHeight = (float)destH;
                
                float srcXf = (float)x / scaledWidth * srcW;
                float srcYf = (float)y / scaledHeight * srcH;

                if (srcXf >= 0.0f && srcXf < (float)srcW && srcYf >= 0.0f && srcYf < (float)srcH) {
                    int srcX = Hlsl.Clamp((int)srcXf, 0, srcW - 1);
                    int srcY = Hlsl.Clamp((int)srcYf, 0, srcH - 1);

                    uint packed = AllPixels[pixelOffset + srcY * srcW + srcX];
                    // BGRA byte order: B=byte0, G=byte1, R=byte2, A=byte3
                    float topB = (float)(packed & 0xFF) / 255.0f;
                    float topG = (float)((packed >> 8) & 0xFF) / 255.0f;
                    float topR = (float)((packed >> 16) & 0xFF) / 255.0f;
                    float topA = (float)((packed >> 24) & 0xFF) / 255.0f;

                    if (topA > 0) {
                        float outA = topA + accA * (1.0f - topA);
                        if (outA > 0) {
                            accR = (topR * topA + accR * accA * (1.0f - topA)) / outA;
                            accG = (topG * topA + accG * accA * (1.0f - topA)) / outA;
                            accB = (topB * topA + accB * accA * (1.0f - topA)) / outA;
                        }
                        accA = outA;
                    }
                }
            }

            Output[new int2(x, y)] = new float4(accB, accG, accR, accA);
        }
    }

    public static class ComputeSharpLayering {
        
        private static System.Collections.Concurrent.ConcurrentDictionary<string, (ReadOnlyTexture2D<Bgra32, float4> Texture, int Width, int Height)> _vramCache = new();
        private static System.Collections.Concurrent.ConcurrentDictionary<string, (byte[] Pixels, int Width, int Height)> _cpuPixelCache = new();
        private static long _cpuPixelBytes;
        private static long _cpuPixelBudget;
        private static readonly object _cpuPixelBudgetLock = new object();
        private static System.Collections.Concurrent.ConcurrentDictionary<string, System.IO.FileSystemWatcher> _watchers = new();
        private static System.Collections.Concurrent.ConcurrentDictionary<string, byte> _invalidatedPaths = new();
        private static System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> _lastAccess = new();
        // Cache depth scales with available RAM so low-memory machines keep smaller caches.
        // Sampled once per session so a growing export heap cannot shrink the limit mid-run.
        private static readonly object _cacheLimitLock = new object();
        private static int _cacheEntryLimit;
        private static int MAX_CACHE_SIZE {
            get {
                if (_cacheEntryLimit == 0) {
                    lock (_cacheLimitLock) {
                        if (_cacheEntryLimit == 0) _cacheEntryLimit = Math.Max(1, FFXIVLooseTextureCompiler.Export.MemoryHelper.GetAdaptiveCacheEntries());
                    }
                }
                return _cacheEntryLimit;
            }
        }

        /// <summary>Session-frozen cache entry limit shared with the export bitmap caches.</summary>
        public static int CacheEntryLimit => MAX_CACHE_SIZE;

        /// <summary>Pixel bytes currently held by the CPU pixel cache.</summary>
        public static long CpuPixelBytes => Interlocked.Read(ref _cpuPixelBytes);

        /// <summary>Session-frozen byte budget for the CPU pixel cache, derived from free RAM.</summary>
        public static long CpuPixelBudget => EnsureCpuPixelBudget();

        private static long EnsureCpuPixelBudget() {
            if (Interlocked.Read(ref _cpuPixelBudget) == 0) {
                lock (_cpuPixelBudgetLock) {
                    if (Interlocked.Read(ref _cpuPixelBudget) == 0)
                        Interlocked.Exchange(ref _cpuPixelBudget, ComputeCpuPixelBudget());
                }
            }
            return Interlocked.Read(ref _cpuPixelBudget);
        }

        // A quarter of free RAM clamped like the other tiers so the pixel cache fits the working set without crowding the game.
        private static long ComputeCpuPixelBudget() {
            ulong available = FFXIVLooseTextureCompiler.Export.MemoryHelper.GetAvailablePhysicalMemoryBytes();
            if (available == 0) available = FFXIVLooseTextureCompiler.Export.MemoryHelper.GetTotalPhysicalMemoryBytes();
            if (available == 0) return 512L * 1024 * 1024;
            long quarter = (long)(available / 4);
            return Math.Clamp(quarter, 512L * 1024 * 1024, 2L * 1024 * 1024 * 1024);
        }

        private static void PutCpuPixels(string path, byte[] pixels, int width, int height) {
            if (_cpuPixelCache.TryGetValue(path, out var old))
                Interlocked.Add(ref _cpuPixelBytes, -(old.Pixels?.LongLength ?? 0));
            _cpuPixelCache[path] = (pixels, width, height);
            Interlocked.Add(ref _cpuPixelBytes, pixels?.LongLength ?? 0);
        }

        private static readonly object _gpuLock = new object();

        /// <summary>True when the RAM pixel cache already holds this path uninvalidated.</summary>
        public static bool HasCpuPixels(string path) {
            return _cpuPixelCache.ContainsKey(path) && !_invalidatedPaths.ContainsKey(path);
        }

        /// <summary>Core DLC assets stay resident preferentially over project assets when trimming.</summary>
        private static bool IsCoreAsset(string path) {
            if (string.IsNullOrEmpty(path) || path.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase)) return false;
            string root = LooseTextureCompilerCore.GlobalPathStorage.OriginalBaseDirectory;
            if (!string.IsNullOrEmpty(root) && path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return true;
            if (path.Contains("\\res\\textures\\", StringComparison.OrdinalIgnoreCase)) return true;
            if (path.StartsWith("chara\\", StringComparison.OrdinalIgnoreCase) || path.StartsWith("chara/", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static int EvictionRank(System.Collections.Generic.KeyValuePair<string, System.DateTime> kvp) {
            return IsCoreAsset(kvp.Key) ? 1 : 0;
        }

        public static void AuditVram() {
            if (_vramCache.Count > MAX_CACHE_SIZE) {
                var oldest = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Select(System.Linq.Enumerable.Take(System.Linq.Enumerable.OrderBy(_lastAccess, EvictionRank).ThenBy(kvp => kvp.Value), _vramCache.Count - MAX_CACHE_SIZE), kvp => kvp.Key));
                foreach (var path in oldest) {
                    if (_vramCache.TryRemove(path, out var entry)) {
                        lock (_gpuLock) {
                            entry.Texture.Dispose();
                        }
                    }
                    if (_cpuPixelCache.TryRemove(path, out var pairedPixels))
                        Interlocked.Add(ref _cpuPixelBytes, -(pairedPixels.Pixels?.LongLength ?? 0));
                    _lastAccess.TryRemove(path, out _);
                }
            }
            // The pixel cache trims by byte budget in LRU order instead of a fixed entry count.
            if (Interlocked.Read(ref _cpuPixelBytes) > EnsureCpuPixelBudget()) {
                foreach (var kvp in System.Linq.Enumerable.OrderBy(_lastAccess, EvictionRank).ThenBy(k => k.Value)) {
                    if (Interlocked.Read(ref _cpuPixelBytes) <= EnsureCpuPixelBudget()) break;
                    if (_cpuPixelCache.TryGetValue(kvp.Key, out var entry)) {
                        if (_cpuPixelCache.TryRemove(kvp.Key, out _)) {
                            Interlocked.Add(ref _cpuPixelBytes, -(entry.Pixels?.LongLength ?? 0));
                            _lastAccess.TryRemove(kvp.Key, out _);
                        }
                    }
                }
            }
        }

        // Cached working surfaces — reused across merge calls to avoid GPU alloc/dealloc churn
        private static ReadWriteTexture2D<Bgra32, float4> _cachedPing;
        private static ReadWriteTexture2D<Bgra32, float4> _cachedPong;
        private static int _cachedWidth;
        private static int _cachedHeight;
        private static byte[] _cachedResultBuffer;

        private static int _invalidationCount = 0;
        private static void OnFileChanged(object sender, System.IO.FileSystemEventArgs e) {
            var fullPath = e.FullPath;
            InvalidateCache(fullPath);
        }

        public static void InvalidateCache(string fullPath) {
            // Only invalidate if this file is actually in one of our caches
            bool wasCached = false;
            if (_vramCache.TryRemove(fullPath, out var entry)) {
                lock (_gpuLock) {
                    entry.Texture.Dispose();
                }
                wasCached = true;
            }
            if (_cpuPixelCache.TryRemove(fullPath, out var removedPixels)) {
                Interlocked.Add(ref _cpuPixelBytes, -(removedPixels.Pixels?.LongLength ?? 0));
                wasCached = true;
            }
            if (wasCached) {
                _invalidatedPaths[fullPath] = 0;
                _invalidationCount++;
                try { System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "GPU_Benchmark.txt"), 
                    $"  [CACHE INVALIDATED #{_invalidationCount}] System IO Event: {System.IO.Path.GetFileName(fullPath)}\r\n"); } catch {}
            }
        }

        private static void WatchDirectory(string filePath) {
            var dir = System.IO.Path.GetDirectoryName(filePath);
            if (string.IsNullOrEmpty(dir) || _watchers.ContainsKey(dir))
                return;
            // The cache store is content addressed so watching it would only churn on self writes.
            if (string.Equals(dir, LooseTextureCompilerCore.SetCacheStore.CacheDirectory, System.StringComparison.OrdinalIgnoreCase))
                return;

            try {
                var watcher = new System.IO.FileSystemWatcher(dir) {
                    NotifyFilter = System.IO.NotifyFilters.LastWrite | System.IO.NotifyFilters.FileName,
                    IncludeSubdirectories = false,
                    EnableRaisingEvents = true
                };
                watcher.Changed += OnFileChanged;
                watcher.Renamed += (s, e) => OnFileChanged(s, e);
                watcher.Deleted += OnFileChanged;
                _watchers[dir] = watcher;
            } catch {
                // Directory may not exist or be inaccessible — silently skip
            }
        }

        public static void ClearCache() {
            lock (_gpuLock) {
                foreach (var kvp in _vramCache) {
                    kvp.Value.Texture.Dispose();
                }
                _vramCache.Clear();
                _cpuPixelCache.Clear();
                Interlocked.Exchange(ref _cpuPixelBytes, 0);
                // Next session resamples the pixel budget against current free RAM.
                Interlocked.Exchange(ref _cpuPixelBudget, 0);
                _invalidatedPaths.Clear();
                foreach (var kvp in _watchers) {
                    kvp.Value.Dispose();
                }
                _watchers.Clear();
                _cachedPing?.Dispose();
                _cachedPong?.Dispose();
                _cachedPing = null;
                _cachedPong = null;
                _cachedResultBuffer = null;
                // Next session resamples the entry limit against current free RAM.
                _cacheEntryLimit = 0;
            }
            ReleaseStampResources();
        }

        // CPU-only pixel loading (thread-safe, parallelizable)
        private struct CpuLayerData {
            public byte[] Pixels;
            public int Width;
            public int Height;
            public string Path;
            public bool IsPhysicalFile;
            public bool CacheHit;
        }

        public static (int Width, int Height) GetDimensions(string path) {
            if (string.IsNullOrEmpty(path)) return (0, 0);
            if (_cpuPixelCache.TryGetValue(path, out var cpuCached)) {
                return (cpuCached.Width, cpuCached.Height);
            }
            if (_vramCache.TryGetValue(path, out var vramCached)) {
                return (vramCached.Width, vramCached.Height);
            }
            return (0, 0);
        }

        private static CpuLayerData LoadPixelsCpu(string path) {
            var result = new CpuLayerData { Path = path };
            if (string.IsNullOrEmpty(path))
                return result;

            result.IsPhysicalFile = !path.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase);

            // RAM-first underlay tier serves export underlays without churning the pixel cache.
            if (result.IsPhysicalFile && UnderlayCache.TryGet(path, out byte[] underlayPixels, out int underlayWidth, out int underlayHeight)) {
                result.CacheHit = true;
                result.Pixels = underlayPixels;
                result.Width = underlayWidth;
                result.Height = underlayHeight;
                return result;
            }

            // Fast path: if file is in CPU pixel cache and not invalidated, return cached pixels
            if (FFXIVLooseTextureCompiler.PathOrganization.UniversalTextureSetCreator.UseMemoryCache) {
                bool inCache = _cpuPixelCache.TryGetValue(path, out var cpuCached);
                bool invalidated = _invalidatedPaths.ContainsKey(path);
                if (inCache && !invalidated) {
                    _lastAccess[path] = DateTime.UtcNow;
                    result.CacheHit = true;
                    result.Pixels = cpuCached.Pixels;
                    result.Width = cpuCached.Width;
                    result.Height = cpuCached.Height;
                    return result;
                }
                if (!inCache && _cpuPixelCache.Count > 0 && result.IsPhysicalFile) {
                    // Find if same filename exists under a different full path
                    string lookupName = System.IO.Path.GetFileName(path);
                    string matchingCachedPath = "";
                    foreach (var k in _cpuPixelCache.Keys) {
                        if (System.IO.Path.GetFileName(k) == lookupName) { matchingCachedPath = k; break; }
                    }
                    string pathSuffix = path.Length > 80 ? "..." + path.Substring(path.Length - 80) : path;
                    string matchSuffix = string.IsNullOrEmpty(matchingCachedPath) ? "NOT_FOUND" : 
                        (matchingCachedPath.Length > 80 ? "..." + matchingCachedPath.Substring(matchingCachedPath.Length - 80) : matchingCachedPath);
                    try { System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "GPU_Benchmark.txt"), 
                        $"  [CACHE MISS] lookup=\"{pathSuffix}\" cachedAs=\"{matchSuffix}\"\r\n"); } catch {}
                }
                // Clear invalidation flag — we're about to reload
                _invalidatedPaths.TryRemove(path, out _);
            }

            // Direct memory file fast path: read directly from VirtualFileSystem and bypass all file check/GDI+ decode routines
            if (!result.IsPhysicalFile) {
                if (TexIO.VirtualFileSystem.TryGetValue(path, out var file)) {
                    if (file.Data != null && file.Width > 0 && file.Height > 0) {
                        result.Pixels = new byte[file.Data.Length];
                        Array.Copy(file.Data, result.Pixels, file.Data.Length);
                        result.Width = file.Width;
                        result.Height = file.Height;
                        if (FFXIVLooseTextureCompiler.PathOrganization.UniversalTextureSetCreator.UseMemoryCache) {
                            PutCpuPixels(path, result.Pixels, result.Width, result.Height);
                            _lastAccess[path] = DateTime.UtcNow;
                        }
                        return result;
                    }
                }
            }

            // Cache miss or invalidated — validate file exists before decoding
            if (!TexIO.Exists(path))
                return result;

            var (decodedWidth, decodedHeight, decodedPixels) = DecodeCache.GetOrDecode(path, () => DecodeFileBytes(path));
            result.Pixels = decodedPixels;
            result.Width = decodedWidth;
            result.Height = decodedHeight;

            // Store in CPU pixel cache for fast buffer packing on future calls
            if (result.Pixels != null && FFXIVLooseTextureCompiler.PathOrganization.UniversalTextureSetCreator.UseMemoryCache) {
                PutCpuPixels(path, result.Pixels, result.Width, result.Height);
                _lastAccess[path] = DateTime.UtcNow;
                if (result.IsPhysicalFile) WatchDirectory(path);
            }

            return result;
        }

        // Cache miss — decode pixels on CPU
        // .tex/.dds: load raw RGBA bytes directly from OtterTex, bypassing GDI Bitmap
        // entirely to avoid premultiplied alpha corruption on low-alpha textures (e.g. face normals).
        internal static (int Width, int Height, byte[] Pixels) DecodeFileBytes(string path) {
            int width;
            int height;
            byte[] pixels;
            if (path.EndsWith(".tex", StringComparison.OrdinalIgnoreCase)) {
                while (TexIO.IsFileLocked(path)) { System.Threading.Thread.Sleep(100); }
                var kv = TexIO.TexToBytes(path);
                pixels = kv.Value;
                width = kv.Key.Width;
                height = kv.Key.Height;
                // Swizzle RGBA → BGRA (pipeline uses Bgra32 throughout)
                for (int i = 0; i < pixels.Length; i += 4) {
                    byte tmp = pixels[i];
                    pixels[i] = pixels[i + 2];
                    pixels[i + 2] = tmp;
                }
            } else if (path.EndsWith(".dds", StringComparison.OrdinalIgnoreCase)) {
                while (TexIO.IsFileLocked(path)) { System.Threading.Thread.Sleep(100); }
                var kv = TexIO.DDSToBytes(path);
                pixels = kv.Value;
                width = kv.Key.Width;
                height = kv.Key.Height;
                // Swizzle RGBA → BGRA
                for (int i = 0; i < pixels.Length; i += 4) {
                    byte tmp = pixels[i];
                    pixels[i] = pixels[i + 2];
                    pixels[i + 2] = tmp;
                }
            } else if (path.EndsWith(".ltct", StringComparison.OrdinalIgnoreCase) ||
                       path.EndsWith(".raw", StringComparison.OrdinalIgnoreCase)) {
                // .ltct/.raw: keep GDI path (these don't carry face-normal-style alpha data)
                using (var bitmap = TexIO.ResolveBitmap(path)) {
                    Bitmap safe = bitmap.PixelFormat == PixelFormat.Format32bppArgb ? bitmap : bitmap.Clone(new Rectangle(0, 0, bitmap.Width, bitmap.Height), PixelFormat.Format32bppArgb);
                    var bmpData = safe.LockBits(new Rectangle(0, 0, safe.Width, safe.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    pixels = new byte[safe.Width * safe.Height * 4];
                    Marshal.Copy(bmpData.Scan0, pixels, 0, pixels.Length);
                    safe.UnlockBits(bmpData);
                    if (safe != bitmap) safe.Dispose();
                    width = safe.Width;
                    height = safe.Height;
                }
            } else {
                while (TexIO.IsFileLocked(path)) { System.Threading.Thread.Sleep(100); }
                using (var ms = new System.IO.MemoryStream()) {
                    using (var fs = new System.IO.FileStream(path, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.Read)) {
                        fs.CopyTo(ms);
                    }
                    ms.Position = 0;
                    using (var image = SixLabors.ImageSharp.Image.Load<SixLabors.ImageSharp.PixelFormats.Bgra32>(ms)) {
                        pixels = new byte[image.Width * image.Height * 4];
                        image.CopyPixelDataTo(pixels);
                        width = image.Width;
                        height = image.Height;
                    }
                }
            }
            return (width, height, pixels);
        }

        // Phase 2: GPU upload (must be called sequentially on a single thread)
        private static (ReadOnlyTexture2D<Bgra32, float4> Texture, bool IsCached, int Width, int Height) UploadToVram(GraphicsDevice device, CpuLayerData cpuData) {
            if (string.IsNullOrEmpty(cpuData.Path))
                return (null, false, 0, 0);

            // Fast path: check VRAM cache directly
            if (_vramCache.TryGetValue(cpuData.Path, out var cached) && !_invalidatedPaths.ContainsKey(cpuData.Path)) {
                _lastAccess[cpuData.Path] = DateTime.UtcNow;
                return (cached.Texture, true, cached.Width, cached.Height);
            }

            // Slow path: cache miss — dispose stale entry if present
            if (FFXIVLooseTextureCompiler.PathOrganization.UniversalTextureSetCreator.UseMemoryCache) {
                if (_vramCache.TryRemove(cpuData.Path, out var staleEntry)) {
                    staleEntry.Texture.Dispose();
                }
            }

            if (cpuData.Pixels == null) return (null, false, 0, 0);

            // Allocate and upload to GPU (single-threaded, no driver contention)
            var texture = device.AllocateReadOnlyTexture2D<Bgra32, float4>(cpuData.Width, cpuData.Height);
            texture.CopyFrom(MemoryMarshal.Cast<byte, Bgra32>(cpuData.Pixels));

            if (FFXIVLooseTextureCompiler.PathOrganization.UniversalTextureSetCreator.UseMemoryCache) {
                _vramCache[cpuData.Path] = (texture, cpuData.Width, cpuData.Height);
                _lastAccess[cpuData.Path] = DateTime.UtcNow;
                if (cpuData.IsPhysicalFile) WatchDirectory(cpuData.Path);
                return (texture, true, cpuData.Width, cpuData.Height);
            }

            return (texture, false, cpuData.Width, cpuData.Height);
        }

        private static bool _gpuUnavailable = false;

        private static int GetLayerBlendMode(System.Collections.Generic.List<int> blendModes, int layerIndex) {
            if (blendModes != null && layerIndex >= 0 && layerIndex < blendModes.Count) {
                return blendModes[layerIndex];
            }
            return 0;
        }

        private static void CompositeCpuPixel(byte[] buffer, int destIdx, float accR, float accG, float accB, float accA,
            float topR, float topG, float topB, float topA, int layerBlend) {
            if (topA <= 0f) return;
            LayerBlendMath.CompositePixel(layerBlend, accR, accG, accB, accA, topR, topG, topB, topA,
                out float outR, out float outG, out float outB, out float outA);
            if (outA > 0f) {
                buffer[destIdx] = (byte)Math.Clamp((int)(outB * 255f + 0.5f), 0, 255);
                buffer[destIdx + 1] = (byte)Math.Clamp((int)(outG * 255f + 0.5f), 0, 255);
                buffer[destIdx + 2] = (byte)Math.Clamp((int)(outR * 255f + 0.5f), 0, 255);
                buffer[destIdx + 3] = (byte)Math.Clamp((int)(outA * 255f + 0.5f), 0, 255);
            }
        }

        public static Bitmap MergeMultipleImagesGpuFromPaths(System.Collections.Generic.List<string> paths, int width, int height, System.Collections.Generic.List<System.Numerics.Vector4> tints = null, bool preserveBaseAlpha = false, System.Collections.Generic.List<int> blendModes = null) {
            if (width <= 0 || height <= 0) {
                System.Diagnostics.Debug.WriteLine($"[MergeMultipleImagesGpuFromPaths] Invalid dimensions: {width}x{height}. Clearing cache and returning 1x1 fallback.");
                ClearCache();
                return new Bitmap(1, 1, PixelFormat.Format32bppArgb);
            }
            int totalPixels = width * height;
            var sw = System.Diagnostics.Stopwatch.StartNew();

            long[] cpuTimes = new long[paths.Count];
            long[] vramTimes = new long[paths.Count];

            // Phase 1: Load/cache all layer pixels on CPU (parallel for cache misses)
            var cpuLayers = new CpuLayerData[paths.Count];
            bool allCached = true;
            for (int i = 0; i < paths.Count; i++) {
                bool isLoaded = false;
                if (FFXIVLooseTextureCompiler.PathOrganization.UniversalTextureSetCreator.UseMemoryCache) {
                    bool inCpuCache = _cpuPixelCache.ContainsKey(paths[i]) && !_invalidatedPaths.ContainsKey(paths[i]);
                    if (inCpuCache) {
                        cpuLayers[i] = LoadPixelsCpu(paths[i]);
                        isLoaded = true;
                    }
                }
                if (!isLoaded) {
                    allCached = false;
                }
            }

            if (!allCached) {
                System.Threading.Tasks.Parallel.For(0, paths.Count, i => {
                    if (cpuLayers[i].Pixels == null) {
                        var layerSw = System.Diagnostics.Stopwatch.StartNew();
                        cpuLayers[i] = LoadPixelsCpu(paths[i]);
                        cpuTimes[i] = layerSw.ElapsedMilliseconds;
                    }
                });
            }
            long phase1Ms = sw.ElapsedMilliseconds;
            int cpuHits = 0, cpuMisses = 0, memoryPaths = 0;
            for (int i = 0; i < cpuLayers.Length; i++) {
                if (string.IsNullOrEmpty(cpuLayers[i].Path)) continue;
                if (!cpuLayers[i].IsPhysicalFile) memoryPaths++;
                if (cpuLayers[i].CacheHit) cpuHits++; else cpuMisses++;
            }
            sw.Restart();

            // Skip GPU entirely if we already know it's unavailable (e.g. Linux/Wine)
            if (_gpuUnavailable) {
                return MergeLayersCpuFallback(cpuLayers, width, height, tints, preserveBaseAlpha, blendModes);
            }

            try {
                var device = GraphicsDevice.GetDefault();

                // All GPU work serialized
                lock (_gpuLock) {
                    // Phase 2: Upload to VRAM (sequential, single-threaded)
                    var textures = new (ReadOnlyTexture2D<Bgra32, float4> Tex, bool IsCached, int Width, int Height)[paths.Count];
                    int vramHits = 0, vramMisses = 0;
                    for (int i = 0; i < paths.Count; i++) {
                        var layerSw = System.Diagnostics.Stopwatch.StartNew();
                        textures[i] = UploadToVram(device, cpuLayers[i]);
                        vramTimes[i] = layerSw.ElapsedMilliseconds;
                        
                        if (textures[i].IsCached && cpuLayers[i].CacheHit) vramHits++; 
                        else if (textures[i].Tex != null) vramMisses++;
                    }
                    long phase2Ms = sw.ElapsedMilliseconds;
                    sw.Restart();

                    // Evict stale VRAM entries before allocating ping/pong working surfaces
                    AuditVram();

                    // Reuse cached ping/pong working textures if dimensions match
                    if (_cachedPing == null || _cachedWidth != width || _cachedHeight != height) {
                        _cachedPing?.Dispose();
                        _cachedPong?.Dispose();
                        _cachedPing = device.AllocateReadWriteTexture2D<Bgra32, float4>(width, height);
                        _cachedPong = device.AllocateReadWriteTexture2D<Bgra32, float4>(width, height);
                        _cachedWidth = width;
                        _cachedHeight = height;
                        _cachedResultBuffer = new byte[totalPixels * 4];
                    }
                    var ping = _cachedPing;
                    var pong = _cachedPong;

                    // Phase 3: Batched GPU merge — all dispatches recorded into one command list
                    bool isPing = true;
                    using (var context = device.CreateComputeContext()) {
                        // Initialize base layer
                        if (textures.Length > 0 && textures[0].Tex != null) {
                            var ld = textures[0];
                            float4 tint = tints != null && 0 < tints.Count ? new float4(tints[0].X, tints[0].Y, tints[0].Z, tints[0].W) : new float4(1,1,1,1);
                            int layerBlend = GetLayerBlendMode(blendModes, 0);
                            if (preserveBaseAlpha) {
                                context.For(totalPixels, new CopyForceOpaqueShader(ld.Tex, pong, width, height, ld.Width, ld.Height));
                            } else {
                                context.For(totalPixels, new ClearShader(ping, width, height));
                                context.For(totalPixels, new MergeImagesPingPongTintedShader(ping, ld.Tex, pong, width, height, ld.Width, ld.Height, tint, layerBlend));
                            }
                            isPing = false;
                        }

                        // Merge remaining layers — all recorded, no fence waits between them
                        for (int i = 1; i < textures.Length; i++) {
                            var ld = textures[i];
                            if (ld.Tex == null) continue;

                            float4 tint = tints != null && i < tints.Count ? new float4(tints[i].X, tints[i].Y, tints[i].Z, tints[i].W) : new float4(1,1,1,1);
                            int layerBlend = GetLayerBlendMode(blendModes, i);
                            if (isPing) {
                                context.For(totalPixels, new MergeImagesPingPongTintedShader(ping, ld.Tex, pong, width, height, ld.Width, ld.Height, tint, layerBlend));
                            } else {
                                context.For(totalPixels, new MergeImagesPingPongTintedShader(pong, ld.Tex, ping, width, height, ld.Width, ld.Height, tint, layerBlend));
                            }
                            isPing = !isPing;
                        }

                        // Final pass: restore the base layer's alpha channel.
                        // The underlay's alpha is authoritative (e.g. lip colour on face normals).
                        if (preserveBaseAlpha && textures.Length > 0 && textures[0].Tex != null) {
                            var baseTex = textures[0];
                            if (isPing) {
                                context.For(totalPixels, new RestoreBaseAlphaShader(ping, baseTex.Tex, pong, width, height, baseTex.Width, baseTex.Height));
                            } else {
                                context.For(totalPixels, new RestoreBaseAlphaShader(pong, baseTex.Tex, ping, width, height, baseTex.Width, baseTex.Height));
                            }
                            isPing = !isPing;
                        }
                    } // ComputeContext disposes here — submits ALL dispatches as one command list, ONE fence wait
                    long phase3Ms = sw.ElapsedMilliseconds;
                    sw.Restart();

                    // Dispose non-cached textures
                    for (int i = 0; i < textures.Length; i++) {
                        if (!textures[i].IsCached && textures[i].Tex != null)
                            textures[i].Tex.Dispose();
                    }

                    // Only GPU→CPU transfer: the final merged result (unavoidable for disk write)
                    if (isPing) {
                        ping.CopyTo(MemoryMarshal.Cast<byte, Bgra32>(_cachedResultBuffer));
                    } else {
                        pong.CopyTo(MemoryMarshal.Cast<byte, Bgra32>(_cachedResultBuffer));
                    }
                    long phase4Ms = sw.ElapsedMilliseconds;
                    AuditVram();
                    sw.Restart();

                    var detailedLog = new System.Text.StringBuilder();
                    detailedLog.AppendLine($"--- Detailed GPU Merge Benchmark ({paths.Count} layers) ---");
                    detailedLog.AppendLine($"Total Phase 1 (CPU Load): {phase1Ms}ms");
                    for (int i = 0; i < paths.Count; i++) {
                        if (string.IsNullOrEmpty(paths[i])) continue;
                        string hitMiss = cpuLayers[i].CacheHit ? "HIT" : "MISS";
                        string pName = System.IO.Path.GetFileName(paths[i]);
                        detailedLog.AppendLine($"  [{i:D2}] CPU Load ({hitMiss}): {cpuTimes[i]}ms - {pName}");
                    }
                    detailedLog.AppendLine($"Total Phase 2 (VRAM Upload): {phase2Ms}ms");
                    for (int i = 0; i < paths.Count; i++) {
                        if (string.IsNullOrEmpty(paths[i])) continue;
                        string hitMiss = (textures[i].IsCached && cpuLayers[i].CacheHit) ? "HIT" : "MISS";
                        string pName = System.IO.Path.GetFileName(paths[i]);
                        detailedLog.AppendLine($"  [{i:D2}] VRAM Upload ({hitMiss}): {vramTimes[i]}ms - {pName}");
                    }
                    detailedLog.AppendLine($"Phase 3 (GPU Merge Dispatches): {phase3Ms}ms");
                    detailedLog.AppendLine($"Phase 4 (Readback to CPU): {phase4Ms}ms");
                    detailedLog.AppendLine($"Cache State: CPU={_cpuPixelCache.Count}, VRAM={_vramCache.Count}");
                    detailedLog.AppendLine();

                    // Safe to do inside _gpuLock because it guarantees serial writes from this method
                    try { 
                        string logPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "GPU_Benchmark.txt");
                        bool locked = true;
                        int retries = 5;
                        while (locked && retries > 0) {
                            try {
                                System.IO.File.AppendAllText(logPath, detailedLog.ToString());
                                locked = false;
                            } catch (System.IO.IOException) {
                                System.Threading.Thread.Sleep(5);
                                retries--;
                            }
                        }
                    } catch {}
                } // release GPU lock

                Bitmap result = new Bitmap(width, height, PixelFormat.Format32bppArgb);
                var bmpDataResult = result.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                Marshal.Copy(_cachedResultBuffer, 0, bmpDataResult.Scan0, _cachedResultBuffer.Length);
                result.UnlockBits(bmpDataResult);

                return result;
            } catch (OutOfMemoryException oomEx) {
                // System RAM exhausted — the GPU itself is likely fine, do NOT blacklist it.
                // This typically means the _cachedResultBuffer or Bitmap allocation failed on the managed heap,
                // not that DirectX 12 compute is unavailable.
                string oomLog;
                try {
                    var memInfo = GC.GetGCMemoryInfo();
                    oomLog = $"[OOM IN GPU PATH - NOT A GPU FAILURE] System RAM exhausted during GPU compositing.\r\n" +
                        $"  Heap: {memInfo.HeapSizeBytes / (1024*1024)}MB, Available: {memInfo.TotalAvailableMemoryBytes / (1024*1024)}MB\r\n" +
                        $"  Buffer needed: {(long)totalPixels * 4 / (1024*1024)}MB, Layers: {paths.Count}, Resolution: {width}x{height}\r\n" +
                        $"  CPU cache entries: {_cpuPixelCache.Count}, VRAM cache entries: {_vramCache.Count}\r\n" +
                        $"  Exception: {oomEx.Message}\r\n" +
                        $"  Stack: {oomEx.StackTrace}\r\n";
                } catch {
                    oomLog = $"[OOM IN GPU PATH - NOT A GPU FAILURE] {oomEx.Message}\r\n  Stack: {oomEx.StackTrace}\r\n";
                }
                System.Diagnostics.Debug.WriteLine(oomLog);
                try { System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "GPU_Benchmark.txt"), oomLog); } catch {}

                // Free what we can to make room for the low-memory CPU fallback
                _cachedResultBuffer = null;
                try { GC.Collect(2, GCCollectionMode.Aggressive, true, true); } catch {}

                return MergeLayersCpuLowMemory(cpuLayers, width, height, tints, preserveBaseAlpha, blendModes);
            } catch (Exception ex) {
                // Genuine GPU failure (e.g. Linux/Wine without DirectX 12 compute, driver crash, etc.)
                _gpuUnavailable = true;
                string exType = ex.GetType().FullName;
                string gpuLog = $"[GPU FAILURE - {exType}] Permanent fallback to CPU compositing.\r\n" +
                    $"  Message: {ex.Message}\r\n" +
                    $"  Layers: {paths.Count}, Resolution: {width}x{height}\r\n" +
                    $"  Stack: {ex.StackTrace}\r\n";
                System.Diagnostics.Debug.WriteLine(gpuLog);
                try { System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "GPU_Benchmark.txt"), gpuLog); } catch {}
                return MergeLayersCpuFallback(cpuLayers, width, height, tints, preserveBaseAlpha, blendModes);
            }
        }

        /// <summary>
        /// Same compositing pipeline as MergeMultipleImagesGpuFromPaths, but returns raw BGRA bytes
        /// instead of a GDI Bitmap. This avoids GDI+'s premultiplied alpha round-trip that destroys
        /// low-alpha RGB data (e.g. face normal maps where alpha encodes lip colour influence).
        /// </summary>
        public static (byte[] BgraPixels, int Width, int Height) MergeMultipleImagesGpuFromPathsRaw(
            System.Collections.Generic.List<string> paths, int width, int height,
            System.Collections.Generic.List<System.Numerics.Vector4> tints = null, bool preserveBaseAlpha = false, System.Collections.Generic.List<int> blendModes = null) {

            if (width <= 0 || height <= 0) {
                return (new byte[4], 1, 1);
            }
            int totalPixels = width * height;

            // Phase 1: Load CPU pixels (reuses same cache as the Bitmap variant)
            var cpuLayers = new CpuLayerData[paths.Count];
            for (int i = 0; i < paths.Count; i++) {
                if (FFXIVLooseTextureCompiler.PathOrganization.UniversalTextureSetCreator.UseMemoryCache) {
                    bool inCpuCache = _cpuPixelCache.ContainsKey(paths[i]) && !_invalidatedPaths.ContainsKey(paths[i]);
                    if (inCpuCache) {
                        cpuLayers[i] = LoadPixelsCpu(paths[i]);
                        continue;
                    }
                }
                cpuLayers[i] = LoadPixelsCpu(paths[i]);
            }

            // Skip GPU if unavailable
            if (_gpuUnavailable) {
                return MergeLayersCpuFallbackRaw(cpuLayers, width, height, tints, preserveBaseAlpha, blendModes);
            }

            try {
                var device = GraphicsDevice.GetDefault();

                lock (_gpuLock) {
                    // Phase 2: Upload to VRAM
                    var textures = new (ReadOnlyTexture2D<Bgra32, float4> Tex, bool IsCached, int Width, int Height)[paths.Count];
                    for (int i = 0; i < paths.Count; i++) {
                        textures[i] = UploadToVram(device, cpuLayers[i]);
                    }

                    // Reuse cached ping/pong
                    if (_cachedPing == null || _cachedWidth != width || _cachedHeight != height) {
                        _cachedPing?.Dispose();
                        _cachedPong?.Dispose();
                        _cachedPing = device.AllocateReadWriteTexture2D<Bgra32, float4>(width, height);
                        _cachedPong = device.AllocateReadWriteTexture2D<Bgra32, float4>(width, height);
                        _cachedWidth = width;
                        _cachedHeight = height;
                        _cachedResultBuffer = new byte[totalPixels * 4];
                    }
                    var ping = _cachedPing;
                    var pong = _cachedPong;

                    // Phase 3: GPU merge
                    bool isPing = true;
                    using (var context = device.CreateComputeContext()) {
                        if (textures.Length > 0 && textures[0].Tex != null) {
                            var ld = textures[0];
                            float4 tint = tints != null && 0 < tints.Count ? new float4(tints[0].X, tints[0].Y, tints[0].Z, tints[0].W) : new float4(1,1,1,1);
                            int layerBlend = GetLayerBlendMode(blendModes, 0);
                            if (preserveBaseAlpha) {
                                // Force alpha=1.0 on the base layer so its RGB survives compositing
                                // even when its alpha is near-zero (e.g. face normals).
                                // RestoreBaseAlphaShader will put the real alpha back at the end.
                                context.For(totalPixels, new CopyForceOpaqueShader(ld.Tex, pong, width, height, ld.Width, ld.Height));
                            } else {
                                context.For(totalPixels, new ClearShader(ping, width, height));
                                context.For(totalPixels, new MergeImagesPingPongTintedShader(ping, ld.Tex, pong, width, height, ld.Width, ld.Height, tint, layerBlend));
                            }
                            isPing = false;
                        }

                        for (int i = 1; i < textures.Length; i++) {
                            var ld = textures[i];
                            if (ld.Tex == null) continue;
                            float4 tint = tints != null && i < tints.Count ? new float4(tints[i].X, tints[i].Y, tints[i].Z, tints[i].W) : new float4(1,1,1,1);
                            int layerBlend = GetLayerBlendMode(blendModes, i);
                            if (isPing) {
                                context.For(totalPixels, new MergeImagesPingPongTintedShader(ping, ld.Tex, pong, width, height, ld.Width, ld.Height, tint, layerBlend));
                            } else {
                                context.For(totalPixels, new MergeImagesPingPongTintedShader(pong, ld.Tex, ping, width, height, ld.Width, ld.Height, tint, layerBlend));
                            }
                            isPing = !isPing;
                        }

                        if (preserveBaseAlpha && textures.Length > 0 && textures[0].Tex != null) {
                            var baseTex = textures[0];
                            if (isPing) {
                                context.For(totalPixels, new RestoreBaseAlphaShader(ping, baseTex.Tex, pong, width, height, baseTex.Width, baseTex.Height));
                            } else {
                                context.For(totalPixels, new RestoreBaseAlphaShader(pong, baseTex.Tex, ping, width, height, baseTex.Width, baseTex.Height));
                            }
                            isPing = !isPing;
                        }
                    }

                    // Dispose non-cached textures
                    for (int i = 0; i < textures.Length; i++) {
                        if (!textures[i].IsCached && textures[i].Tex != null)
                            textures[i].Tex.Dispose();
                    }

                    // GPU→CPU readback
                    if (isPing) {
                        ping.CopyTo(MemoryMarshal.Cast<byte, Bgra32>(_cachedResultBuffer));
                    } else {
                        pong.CopyTo(MemoryMarshal.Cast<byte, Bgra32>(_cachedResultBuffer));
                    }
                    AuditVram();
                } // release GPU lock

                // Return a COPY of the raw BGRA bytes (no GDI Bitmap!)
                byte[] rawOutput = new byte[totalPixels * 4];
                Array.Copy(_cachedResultBuffer, rawOutput, rawOutput.Length);
                return (rawOutput, width, height);

            } catch (OutOfMemoryException) {
                _cachedResultBuffer = null;
                try { GC.Collect(2, GCCollectionMode.Aggressive, true, true); } catch {}
                return MergeLayersCpuFallbackRaw(cpuLayers, width, height, tints, preserveBaseAlpha, blendModes);
            } catch {
                _gpuUnavailable = true;
                return MergeLayersCpuFallbackRaw(cpuLayers, width, height, tints, preserveBaseAlpha, blendModes);
            }
        }

        /// <summary>
        /// CPU fallback that returns raw BGRA bytes instead of a GDI Bitmap.
        /// </summary>
        private static (byte[] BgraPixels, int Width, int Height) MergeLayersCpuFallbackRaw(
            CpuLayerData[] cpuLayers, int width, int height,
            System.Collections.Generic.List<System.Numerics.Vector4> tints, bool preserveBaseAlpha = false, System.Collections.Generic.List<int> blendModes = null) {

            long requiredBytes = (long)width * height * 4;
            byte[] output;
            try {
                output = new byte[requiredBytes];
            } catch (OutOfMemoryException) {
                // If we can't even allocate the output, return a minimal fallback
                return (new byte[4], 1, 1);
            }

            for (int layerIdx = 0; layerIdx < cpuLayers.Length; layerIdx++) {
                var layer = cpuLayers[layerIdx];
                if (layer.Pixels == null || layer.Width <= 0 || layer.Height <= 0) continue;

                float tR = 1f, tG = 1f, tB = 1f, tA = 1f;
                if (tints != null && layerIdx < tints.Count) {
                    tR = tints[layerIdx].X; tG = tints[layerIdx].Y; tB = tints[layerIdx].Z; tA = tints[layerIdx].W;
                }
                int layerBlend = GetLayerBlendMode(blendModes, layerIdx);

                float scaleX = (float)layer.Width / width;
                float scaleY = (float)layer.Height / height;

                // When preserveBaseAlpha is set and this is the base layer, copy its RGB directly
                // with alpha=255 so compositing doesn't discard low-alpha RGB data.
                if (preserveBaseAlpha && layerIdx == 0) {
                    System.Threading.Tasks.Parallel.For(0, height, y => {
                        int srcY = Math.Clamp((int)(y * scaleY), 0, layer.Height - 1);
                        for (int x = 0; x < width; x++) {
                            int srcX = Math.Clamp((int)(x * scaleX), 0, layer.Width - 1);
                            int destIdx = (y * width + x) * 4;
                            int srcIdx = (srcY * layer.Width + srcX) * 4;
                            output[destIdx] = layer.Pixels[srcIdx];         // B
                            output[destIdx + 1] = layer.Pixels[srcIdx + 1]; // G
                            output[destIdx + 2] = layer.Pixels[srcIdx + 2]; // R
                            output[destIdx + 3] = 255;                       // A forced opaque
                        }
                    });
                    continue;
                }

                System.Threading.Tasks.Parallel.For(0, height, y => {
                    int srcY = Math.Clamp((int)(y * scaleY), 0, layer.Height - 1);
                    for (int x = 0; x < width; x++) {
                        int srcX = Math.Clamp((int)(x * scaleX), 0, layer.Width - 1);

                        int destIdx = (y * width + x) * 4;
                        int srcIdx = (srcY * layer.Width + srcX) * 4;

                        float topB = (layer.Pixels[srcIdx] / 255f) * tB;
                        float topG = (layer.Pixels[srcIdx + 1] / 255f) * tG;
                        float topR = (layer.Pixels[srcIdx + 2] / 255f) * tR;
                        float topA = (layer.Pixels[srcIdx + 3] / 255f) * tA;

                        CompositeCpuPixel(output, destIdx,
                            output[destIdx + 2] / 255f, output[destIdx + 1] / 255f, output[destIdx] / 255f, output[destIdx + 3] / 255f,
                            topR, topG, topB, topA, layerBlend);
                    }
                });
            }

            // Restore base layer's alpha if requested
            if (preserveBaseAlpha && cpuLayers.Length > 0 && cpuLayers[0].Pixels != null) {
                var baseLayer = cpuLayers[0];
                float scaleX = (float)baseLayer.Width / width;
                float scaleY = (float)baseLayer.Height / height;
                System.Threading.Tasks.Parallel.For(0, height, y => {
                    int srcY = Math.Clamp((int)(y * scaleY), 0, baseLayer.Height - 1);
                    for (int x = 0; x < width; x++) {
                        int srcX = Math.Clamp((int)(x * scaleX), 0, baseLayer.Width - 1);
                        int destIdx = (y * width + x) * 4;
                        int srcIdx = (srcY * baseLayer.Width + srcX) * 4;
                        output[destIdx + 3] = baseLayer.Pixels[srcIdx + 3];
                    }
                });
            }

            return (output, width, height);
        }

        /// <summary>
        /// CPU-based alpha composite fallback for systems without DirectX 12 compute (Linux/Wine).
        /// Uses pre-loaded CpuLayerData from phase 1 — no extra file I/O needed.
        /// Proactively detects low-memory conditions and falls back to stripe-based processing
        /// to avoid OutOfMemoryException on machines with limited RAM.
        /// </summary>
        private static Bitmap MergeLayersCpuFallback(CpuLayerData[] cpuLayers, int width, int height, System.Collections.Generic.List<System.Numerics.Vector4> tints, bool preserveBaseAlpha = false, System.Collections.Generic.List<int> blendModes = null) {
            long requiredBytes = (long)width * height * 4;

            // Proactive memory pressure check — if available memory is tight, skip the
            // monolithic allocation entirely and go straight to the stripe-based path.
            bool lowMemory = false;
            try {
                var memInfo = GC.GetGCMemoryInfo();
                long available = memInfo.TotalAvailableMemoryBytes - memInfo.HeapSizeBytes;
                if (available < requiredBytes * 2) {
                    lowMemory = true;
                    System.Diagnostics.Debug.WriteLine(
                        $"[MergeLayersCpuFallback] Low memory detected (available={available / (1024*1024)}MB, " +
                        $"needed={requiredBytes / (1024*1024)}MB). Using stripe-based fallback.");
                    try { System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "GPU_Benchmark.txt"),
                        $"[LOW MEMORY] Stripe fallback triggered: available={available / (1024*1024)}MB, needed={requiredBytes / (1024*1024)}MB\r\n"); } catch {}
                }
            } catch {
                // GC.GetGCMemoryInfo() may not be available on all runtimes
            }

            if (lowMemory) {
                return MergeLayersCpuLowMemory(cpuLayers, width, height, tints, preserveBaseAlpha, blendModes);
            }

            // Standard full-buffer path — wrapped in OOM catch as a safety net
            byte[] output;
            try {
                output = new byte[requiredBytes];
            } catch (OutOfMemoryException) {
                System.Diagnostics.Debug.WriteLine(
                    $"[MergeLayersCpuFallback] OOM on output buffer ({requiredBytes / (1024*1024)}MB). Using stripe-based fallback.");
                try { System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "GPU_Benchmark.txt"),
                    $"[OOM CAUGHT] Stripe fallback triggered: buffer size={requiredBytes / (1024*1024)}MB\r\n"); } catch {}
                return MergeLayersCpuLowMemory(cpuLayers, width, height, tints, preserveBaseAlpha, blendModes);
            }

            for (int layerIdx = 0; layerIdx < cpuLayers.Length; layerIdx++) {
                var layer = cpuLayers[layerIdx];
                if (layer.Pixels == null || layer.Width <= 0 || layer.Height <= 0) continue;

                float tR = 1f, tG = 1f, tB = 1f, tA = 1f;
                if (tints != null && layerIdx < tints.Count) {
                    tR = tints[layerIdx].X; tG = tints[layerIdx].Y; tB = tints[layerIdx].Z; tA = tints[layerIdx].W;
                }
                int layerBlend = GetLayerBlendMode(blendModes, layerIdx);

                float scaleX = (float)layer.Width / width;
                float scaleY = (float)layer.Height / height;

                // When preserveBaseAlpha is set and this is the base layer, copy its RGB directly
                // with alpha=255 so compositing doesn't discard low-alpha RGB data.
                if (preserveBaseAlpha && layerIdx == 0) {
                    System.Threading.Tasks.Parallel.For(0, height, y => {
                        int srcY = Math.Clamp((int)(y * scaleY), 0, layer.Height - 1);
                        for (int x = 0; x < width; x++) {
                            int srcX = Math.Clamp((int)(x * scaleX), 0, layer.Width - 1);
                            int destIdx = (y * width + x) * 4;
                            int srcIdx = (srcY * layer.Width + srcX) * 4;
                            output[destIdx] = layer.Pixels[srcIdx];         // B
                            output[destIdx + 1] = layer.Pixels[srcIdx + 1]; // G
                            output[destIdx + 2] = layer.Pixels[srcIdx + 2]; // R
                            output[destIdx + 3] = 255;                       // A forced opaque
                        }
                    });
                    continue;
                }

                System.Threading.Tasks.Parallel.For(0, height, y => {
                    int srcY = Math.Clamp((int)(y * scaleY), 0, layer.Height - 1);
                    for (int x = 0; x < width; x++) {
                        int srcX = Math.Clamp((int)(x * scaleX), 0, layer.Width - 1);

                        int destIdx = (y * width + x) * 4;
                        int srcIdx = (srcY * layer.Width + srcX) * 4;

                        float topB = (layer.Pixels[srcIdx] / 255f) * tB;
                        float topG = (layer.Pixels[srcIdx + 1] / 255f) * tG;
                        float topR = (layer.Pixels[srcIdx + 2] / 255f) * tR;
                        float topA = (layer.Pixels[srcIdx + 3] / 255f) * tA;

                        CompositeCpuPixel(output, destIdx,
                            output[destIdx + 2] / 255f, output[destIdx + 1] / 255f, output[destIdx] / 255f, output[destIdx + 3] / 255f,
                            topR, topG, topB, topA, layerBlend);
                    }
                });
            }

            // Restore base layer's alpha if requested
            if (preserveBaseAlpha && cpuLayers.Length > 0 && cpuLayers[0].Pixels != null) {
                var baseLayer = cpuLayers[0];
                float scaleX = (float)baseLayer.Width / width;
                float scaleY = (float)baseLayer.Height / height;
                System.Threading.Tasks.Parallel.For(0, height, y => {
                    int srcY = Math.Clamp((int)(y * scaleY), 0, baseLayer.Height - 1);
                    for (int x = 0; x < width; x++) {
                        int srcX = Math.Clamp((int)(x * scaleX), 0, baseLayer.Width - 1);
                        int destIdx = (y * width + x) * 4;
                        int srcIdx = (srcY * baseLayer.Width + srcX) * 4;
                        output[destIdx + 3] = baseLayer.Pixels[srcIdx + 3]; // BGRA: alpha is byte 3
                    }
                });
            }

            Bitmap result = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            var bmpData = result.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(output, 0, bmpData.Scan0, output.Length);
            result.UnlockBits(bmpData);
            return result;
        }

        /// <summary>
        /// Low-memory stripe-based CPU fallback. Processes the image in horizontal bands
        /// of STRIPE_HEIGHT rows at a time, capping managed heap usage to width × STRIPE_HEIGHT × 4
        /// bytes per stripe instead of the full width × height × 4 output buffer.
        /// Produces identical output to the standard MergeLayersCpuFallback path.
        /// </summary>
        private static Bitmap MergeLayersCpuLowMemory(CpuLayerData[] cpuLayers, int width, int height, System.Collections.Generic.List<System.Numerics.Vector4> tints, bool preserveBaseAlpha = false, System.Collections.Generic.List<int> blendModes = null) {
            const int STRIPE_HEIGHT = 256;

            Bitmap result = new Bitmap(width, height, PixelFormat.Format32bppArgb);

            for (int stripeY = 0; stripeY < height; stripeY += STRIPE_HEIGHT) {
                int stripeH = Math.Min(STRIPE_HEIGHT, height - stripeY);
                byte[] stripe = new byte[width * stripeH * 4];

                // Composite all layers for this stripe
                for (int layerIdx = 0; layerIdx < cpuLayers.Length; layerIdx++) {
                    var layer = cpuLayers[layerIdx];
                    if (layer.Pixels == null || layer.Width <= 0 || layer.Height <= 0) continue;

                    float tR = 1f, tG = 1f, tB = 1f, tA = 1f;
                    if (tints != null && layerIdx < tints.Count) {
                        tR = tints[layerIdx].X; tG = tints[layerIdx].Y; tB = tints[layerIdx].Z; tA = tints[layerIdx].W;
                    }
                    int layerBlend = GetLayerBlendMode(blendModes, layerIdx);

                    float scaleX = (float)layer.Width / width;
                    float scaleY = (float)layer.Height / height;

                    // When preserveBaseAlpha is set and this is the base layer, copy its RGB directly
                    // with alpha=255 so compositing doesn't discard low-alpha RGB data.
                    if (preserveBaseAlpha && layerIdx == 0) {
                        System.Threading.Tasks.Parallel.For(0, stripeH, localY => {
                            int globalY = stripeY + localY;
                            int srcY = Math.Clamp((int)(globalY * scaleY), 0, layer.Height - 1);
                            for (int x = 0; x < width; x++) {
                                int srcX = Math.Clamp((int)(x * scaleX), 0, layer.Width - 1);
                                int destIdx = (localY * width + x) * 4;
                                int srcIdx = (srcY * layer.Width + srcX) * 4;
                                stripe[destIdx] = layer.Pixels[srcIdx];         // B
                                stripe[destIdx + 1] = layer.Pixels[srcIdx + 1]; // G
                                stripe[destIdx + 2] = layer.Pixels[srcIdx + 2]; // R
                                stripe[destIdx + 3] = 255;                       // A forced opaque
                            }
                        });
                        continue;
                    }

                    System.Threading.Tasks.Parallel.For(0, stripeH, localY => {
                        int globalY = stripeY + localY;
                        int srcY = Math.Clamp((int)(globalY * scaleY), 0, layer.Height - 1);
                        for (int x = 0; x < width; x++) {
                            int srcX = Math.Clamp((int)(x * scaleX), 0, layer.Width - 1);

                            int destIdx = (localY * width + x) * 4;
                            int srcIdx = (srcY * layer.Width + srcX) * 4;

                            float topB = (layer.Pixels[srcIdx] / 255f) * tB;
                            float topG = (layer.Pixels[srcIdx + 1] / 255f) * tG;
                            float topR = (layer.Pixels[srcIdx + 2] / 255f) * tR;
                            float topA = (layer.Pixels[srcIdx + 3] / 255f) * tA;

                            CompositeCpuPixel(stripe, destIdx,
                                stripe[destIdx + 2] / 255f, stripe[destIdx + 1] / 255f, stripe[destIdx] / 255f, stripe[destIdx + 3] / 255f,
                                topR, topG, topB, topA, layerBlend);
                        }
                    });
                }

                // Restore base layer's alpha for this stripe if requested
                if (preserveBaseAlpha && cpuLayers.Length > 0 && cpuLayers[0].Pixels != null) {
                    var baseLayer = cpuLayers[0];
                    float scaleX = (float)baseLayer.Width / width;
                    float scaleY = (float)baseLayer.Height / height;
                    System.Threading.Tasks.Parallel.For(0, stripeH, localY => {
                        int globalY = stripeY + localY;
                        int srcY = Math.Clamp((int)(globalY * scaleY), 0, baseLayer.Height - 1);
                        for (int x = 0; x < width; x++) {
                            int srcX = Math.Clamp((int)(x * scaleX), 0, baseLayer.Width - 1);
                            int destIdx = (localY * width + x) * 4;
                            int srcIdx = (srcY * baseLayer.Width + srcX) * 4;
                            stripe[destIdx + 3] = baseLayer.Pixels[srcIdx + 3]; // BGRA: alpha is byte 3
                        }
                    });
                }

                // Write this stripe directly into the result Bitmap
                var bmpData = result.LockBits(new Rectangle(0, stripeY, width, stripeH), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                Marshal.Copy(stripe, 0, bmpData.Scan0, stripe.Length);
                result.UnlockBits(bmpData);
            }

            return result;
        }

        public static Bitmap MergeAlphaToRGBGpuFromPaths(string rgbPath, string alphaPath, int destWidth, int destHeight, bool invertAlpha) {
            if (destWidth <= 0 || destHeight <= 0) {
                System.Diagnostics.Debug.WriteLine($"[MergeAlphaToRGBGpuFromPaths] Invalid dimensions: {destWidth}x{destHeight}. Clearing cache and returning 1x1 fallback.");
                ClearCache();
                return new Bitmap(1, 1, PixelFormat.Format32bppArgb);
            }
            var device = GraphicsDevice.GetDefault();
            int totalPixels = destWidth * destHeight;

            var cpuRgb = LoadPixelsCpu(rgbPath);
            var cpuAlpha = LoadPixelsCpu(alphaPath);

            lock (_gpuLock) {
                try {
                    var rgbTex = UploadToVram(device, cpuRgb);
                    var alphaTex = UploadToVram(device, cpuAlpha);

                    if (_cachedPing == null || _cachedWidth != destWidth || _cachedHeight != destHeight) {
                        _cachedPing?.Dispose();
                        _cachedPong?.Dispose();
                        _cachedPing = device.AllocateReadWriteTexture2D<Bgra32, float4>(destWidth, destHeight);
                        _cachedPong = device.AllocateReadWriteTexture2D<Bgra32, float4>(destWidth, destHeight);
                        _cachedWidth = destWidth;
                        _cachedHeight = destHeight;
                        _cachedResultBuffer = new byte[totalPixels * 4];
                    }
                    var output = _cachedPing;

                    using (var context = device.CreateComputeContext()) {
                        context.For(totalPixels, new MergeAlphaToRGBScalingShader(
                            rgbTex.Texture, alphaTex.Texture, output, 
                            destWidth, destHeight, 
                            alphaTex.Width, alphaTex.Height, 
                            invertAlpha ? 1 : 0));
                    }

                    if (!rgbTex.IsCached && rgbTex.Texture != null) rgbTex.Texture.Dispose();
                    if (!alphaTex.IsCached && alphaTex.Texture != null) alphaTex.Texture.Dispose();

                    output.CopyTo(MemoryMarshal.Cast<byte, Bgra32>(_cachedResultBuffer));
                    AuditVram();
                } catch (Exception ex) {
                    System.Diagnostics.Debug.WriteLine($"[MergeAlphaToRGBGpuFromPaths] GPU failed, CPU fallback: {ex.Message}");
                    if (_cachedResultBuffer == null || _cachedResultBuffer.Length < totalPixels * 4) {
                        _cachedResultBuffer = new byte[totalPixels * 4];
                    }
                    if (cpuRgb.Pixels != null && cpuAlpha.Pixels != null) {
                        float sX = (float)cpuRgb.Width / destWidth;
                        float sY = (float)cpuRgb.Height / destHeight;
                        float aX = (float)cpuAlpha.Width / destWidth;
                        float aY = (float)cpuAlpha.Height / destHeight;
                        
                        System.Threading.Tasks.Parallel.For(0, destHeight, y => {
                            int rY = Math.Clamp((int)(y * sY), 0, cpuRgb.Height - 1);
                            int alY = Math.Clamp((int)(y * aY), 0, cpuAlpha.Height - 1);
                            for (int x = 0; x < destWidth; x++) {
                                int rX = Math.Clamp((int)(x * sX), 0, cpuRgb.Width - 1);
                                int alX = Math.Clamp((int)(x * aX), 0, cpuAlpha.Width - 1);
                                
                                int destIdx = (y * destWidth + x) * 4;
                                int rgbIdx = (rY * cpuRgb.Width + rX) * 4;
                                int alphaIdx = (alY * cpuAlpha.Width + alX) * 4;
                                
                                _cachedResultBuffer[destIdx] = cpuRgb.Pixels[rgbIdx];     // B
                                _cachedResultBuffer[destIdx+1] = cpuRgb.Pixels[rgbIdx+1]; // G
                                _cachedResultBuffer[destIdx+2] = cpuRgb.Pixels[rgbIdx+2]; // R
                                
                                byte alphaVal = cpuAlpha.Pixels[alphaIdx + 2]; // Red channel as Alpha
                                if (invertAlpha) alphaVal = (byte)(255 - alphaVal);
                                _cachedResultBuffer[destIdx+3] = alphaVal;
                            }
                        });
                    }
                }
            }

            Bitmap result = new Bitmap(destWidth, destHeight, PixelFormat.Format32bppArgb);
            var bmpDataResult = result.LockBits(new Rectangle(0, 0, destWidth, destHeight), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(_cachedResultBuffer, 0, bmpDataResult.Scan0, _cachedResultBuffer.Length);
            result.UnlockBits(bmpDataResult);

            return result;
        }

        public static Bitmap MergeAlphaChannelToRGBGpuFromPaths(string rgbPath, string alphaPath, int destWidth, int destHeight, bool invertAlpha) {
            if (destWidth <= 0 || destHeight <= 0) {
                System.Diagnostics.Debug.WriteLine($"[MergeAlphaChannelToRGBGpuFromPaths] Invalid dimensions: {destWidth}x{destHeight}. Clearing cache and returning 1x1 fallback.");
                ClearCache();
                return new Bitmap(1, 1, PixelFormat.Format32bppArgb);
            }
            var device = GraphicsDevice.GetDefault();
            int totalPixels = destWidth * destHeight;

            var cpuRgb = LoadPixelsCpu(rgbPath);
            var cpuAlpha = LoadPixelsCpu(alphaPath);

            lock (_gpuLock) {
                try {
                    var rgbTex = UploadToVram(device, cpuRgb);
                    var alphaTex = UploadToVram(device, cpuAlpha);

                    if (_cachedPing == null || _cachedWidth != destWidth || _cachedHeight != destHeight) {
                        _cachedPing?.Dispose();
                        _cachedPong?.Dispose();
                        _cachedPing = device.AllocateReadWriteTexture2D<Bgra32, float4>(destWidth, destHeight);
                        _cachedPong = device.AllocateReadWriteTexture2D<Bgra32, float4>(destWidth, destHeight);
                        _cachedWidth = destWidth;
                        _cachedHeight = destHeight;
                        _cachedResultBuffer = new byte[totalPixels * 4];
                    }
                    var output = _cachedPing;

                    using (var context = device.CreateComputeContext()) {
                        context.For(totalPixels, new MergeAlphaChannelToRGBScalingShader(
                            rgbTex.Texture, alphaTex.Texture, output, 
                            destWidth, destHeight, 
                            alphaTex.Width, alphaTex.Height, 
                            invertAlpha ? 1 : 0));
                    }

                    if (!rgbTex.IsCached && rgbTex.Texture != null) rgbTex.Texture.Dispose();
                    if (!alphaTex.IsCached && alphaTex.Texture != null) alphaTex.Texture.Dispose();

                    output.CopyTo(MemoryMarshal.Cast<byte, Bgra32>(_cachedResultBuffer));
                    AuditVram();
                } catch (Exception ex) {
                    System.Diagnostics.Debug.WriteLine($"[MergeAlphaChannelToRGBGpuFromPaths] GPU failed, CPU fallback: {ex.Message}");
                    if (_cachedResultBuffer == null || _cachedResultBuffer.Length < totalPixels * 4) {
                        _cachedResultBuffer = new byte[totalPixels * 4];
                    }
                    if (cpuRgb.Pixels != null && cpuAlpha.Pixels != null) {
                        float sX = (float)cpuRgb.Width / destWidth;
                        float sY = (float)cpuRgb.Height / destHeight;
                        float aX = (float)cpuAlpha.Width / destWidth;
                        float aY = (float)cpuAlpha.Height / destHeight;
                        
                        System.Threading.Tasks.Parallel.For(0, destHeight, y => {
                            int rY = Math.Clamp((int)(y * sY), 0, cpuRgb.Height - 1);
                            int alY = Math.Clamp((int)(y * aY), 0, cpuAlpha.Height - 1);
                            for (int x = 0; x < destWidth; x++) {
                                int rX = Math.Clamp((int)(x * sX), 0, cpuRgb.Width - 1);
                                int alX = Math.Clamp((int)(x * aX), 0, cpuAlpha.Width - 1);
                                
                                int destIdx = (y * destWidth + x) * 4;
                                int rgbIdx = (rY * cpuRgb.Width + rX) * 4;
                                int alphaIdx = (alY * cpuAlpha.Width + alX) * 4;
                                
                                _cachedResultBuffer[destIdx] = cpuRgb.Pixels[rgbIdx];     // B
                                _cachedResultBuffer[destIdx+1] = cpuRgb.Pixels[rgbIdx+1]; // G
                                _cachedResultBuffer[destIdx+2] = cpuRgb.Pixels[rgbIdx+2]; // R
                                
                                byte alphaVal = cpuAlpha.Pixels[alphaIdx + 3]; // Alpha channel as Alpha
                                if (invertAlpha) alphaVal = (byte)(255 - alphaVal);
                                _cachedResultBuffer[destIdx+3] = alphaVal;
                            }
                        });
                    }
                }
            }

            Bitmap result = new Bitmap(destWidth, destHeight, PixelFormat.Format32bppArgb);
            var bmpDataResult = result.LockBits(new Rectangle(0, 0, destWidth, destHeight), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(_cachedResultBuffer, 0, bmpDataResult.Scan0, _cachedResultBuffer.Length);
            result.UnlockBits(bmpDataResult);

            return result;
        }

        public static (int Width, int Height) GetImageDimensions(string path) {
            if (string.IsNullOrEmpty(path)) return (0, 0);
            if (path.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase)) {
                if (TexIO.VirtualFileSystem.TryGetValue(path, out var memFile)) {
                    return (memFile.Width, memFile.Height);
                }
            } else if (path.EndsWith(".tex", StringComparison.OrdinalIgnoreCase)) {
                try {
                    using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read)) {
                        var scratch = global::Penumbra.LTCImport.Textures.PenumbraTexFileParser.Parse(stream);
                        return (scratch.Meta.Width, scratch.Meta.Height);
                    }
                } catch {}
            } else {
                try {
                    var cachedDims = GetDimensions(path);
                    if (cachedDims.Width > 0 && cachedDims.Height > 0) {
                        return cachedDims;
                    }
                    var info = SixLabors.ImageSharp.Image.Identify(path);
                    if (info != null) {
                        return (info.Width, info.Height);
                    }
                } catch {}
            }
            try {
                using (var bitmap = TexIO.ResolveBitmap(path)) {
                    return (bitmap.Width, bitmap.Height);
                }
            } catch {
                return (0, 0);
            }
        }

        public static Bitmap MergeMultipleImagesGpu(Bitmap[] layers, int width, int height, System.Collections.Generic.List<System.Numerics.Vector4> tints = null) {
            var device = GraphicsDevice.GetDefault();
            int totalPixels = width * height;

            using var ping = device.AllocateReadWriteTexture2D<Bgra32, float4>(width, height);
            using var pong = device.AllocateReadWriteTexture2D<Bgra32, float4>(width, height);
            
            if (layers.Length > 0 && layers[0] != null) {
                Bitmap layer0 = layers[0];
                Bitmap safe0 = layer0.PixelFormat == PixelFormat.Format32bppArgb ? layer0 : layer0.Clone(new Rectangle(0, 0, layer0.Width, layer0.Height), PixelFormat.Format32bppArgb);
                
                var bmpData0 = safe0.LockBits(new Rectangle(0, 0, safe0.Width, safe0.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                unsafe {
                    var span = new ReadOnlySpan<Bgra32>((void*)bmpData0.Scan0, safe0.Width * safe0.Height);
                    ping.CopyFrom(span);
                }
                safe0.UnlockBits(bmpData0);
                
                if (safe0 != layer0) safe0.Dispose();
            } else {
                byte[] blankPixels = new byte[totalPixels * 4];
                ping.CopyFrom(MemoryMarshal.Cast<byte, Bgra32>(blankPixels));
            }
            
            bool isPing = true;

            for (int i = 1; i < layers.Length; i++) {
                Bitmap topLayer = layers[i];
                if (topLayer == null) continue;
                
                Bitmap safeTop = topLayer.PixelFormat == PixelFormat.Format32bppArgb ? topLayer : topLayer.Clone(new Rectangle(0, 0, topLayer.Width, topLayer.Height), PixelFormat.Format32bppArgb);
                
                using (var gpuTop = device.AllocateReadOnlyTexture2D<Bgra32, float4>(topLayer.Width, topLayer.Height)) {
                    var bmpDataTop = safeTop.LockBits(new Rectangle(0, 0, safeTop.Width, safeTop.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    unsafe {
                        var span = new ReadOnlySpan<Bgra32>((void*)bmpDataTop.Scan0, safeTop.Width * safeTop.Height);
                        gpuTop.CopyFrom(span);
                    }
                    safeTop.UnlockBits(bmpDataTop);
                    if (safeTop != topLayer) safeTop.Dispose();

                    float4 tint = tints != null && i < tints.Count ? new float4(tints[i].X, tints[i].Y, tints[i].Z, tints[i].W) : new float4(1,1,1,1);
                    bool hasTint = (tint.X != 1.0f || tint.Y != 1.0f || tint.Z != 1.0f || tint.W != 1.0f);
                    if (!hasTint) {
                        if (isPing) {
                            device.For(totalPixels, new MergeImagesPingPongShader(ping, gpuTop, pong, width, height, topLayer.Width, topLayer.Height));
                        } else {
                            device.For(totalPixels, new MergeImagesPingPongShader(pong, gpuTop, ping, width, height, topLayer.Width, topLayer.Height));
                        }
                    } else {
                        if (isPing) {
                            device.For(totalPixels, new MergeImagesPingPongTintedShader(ping, gpuTop, pong, width, height, topLayer.Width, topLayer.Height, tint));
                        } else {
                            device.For(totalPixels, new MergeImagesPingPongTintedShader(pong, gpuTop, ping, width, height, topLayer.Width, topLayer.Height, tint));
                        }
                    }
                }
                isPing = !isPing;
            }

            byte[] resultPixels = new byte[totalPixels * 4];
            if (isPing) {
                ping.CopyTo(MemoryMarshal.Cast<byte, Bgra32>(resultPixels));
            } else {
                pong.CopyTo(MemoryMarshal.Cast<byte, Bgra32>(resultPixels));
            }

            Bitmap result = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            var bmpDataResult = result.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(resultPixels, 0, bmpDataResult.Scan0, resultPixels.Length);
            result.UnlockBits(bmpDataResult);

            return result;
        }
        public static Bitmap ConvertBaseToDawntrailSkinMultiGpu(Bitmap image) {
            try {
                int width = image.Width;
                int height = image.Height;

                Bitmap safeImage = image.PixelFormat == PixelFormat.Format32bppArgb ? image : image.Clone(new Rectangle(0, 0, width, height), PixelFormat.Format32bppArgb);

                using (var device = GraphicsDevice.GetDefault()) {
                    using (var lockImage = new LockBitmap(safeImage)) {
                        lockImage.LockBits();
                        byte[] imageBytes = lockImage.Pixels;
                        lockImage.UnlockBits();
                        
                        if (safeImage != image) safeImage.Dispose();
                        
                        using (var inputTex = device.AllocateReadOnlyTexture2D<Bgra32, float4>(width, height)) {
                            inputTex.CopyFrom(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, Bgra32>(imageBytes));

                            using (var outputTex = device.AllocateReadWriteTexture2D<Bgra32, float4>(width, height)) {
                                using (var context = device.CreateComputeContext()) {
                                    context.For(width * height, new DawntrailSkinMultiShader(inputTex, outputTex, width, height));
                                }

                                byte[] resultPixels = new byte[width * height * 4];
                                outputTex.CopyTo(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, Bgra32>(resultPixels));

                                Bitmap result = new Bitmap(width, height, PixelFormat.Format32bppArgb);
                                var bd = result.LockBits(new Rectangle(0, 0, width, height), System.Drawing.Imaging.ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                                System.Runtime.InteropServices.Marshal.Copy(resultPixels, 0, bd.Scan0, resultPixels.Length);
                                result.UnlockBits(bd);
                                return result;
                            }
                        }
                    }
                }
            } catch (Exception ex) {
                System.Diagnostics.Debug.WriteLine($"[GPU] ConvertBaseToDawntrailSkinMultiGpu failed: {ex.Message}");
                return ImageManipulation.ConvertBaseToDawntrailSkinMulti(image);
            }
        }

        public static Bitmap LayerImagesGpu(Bitmap bottomLayer, Bitmap topLayer) {
            var device = GraphicsDevice.GetDefault();
            int width = bottomLayer.Width;
            int height = bottomLayer.Height;
            int totalPixels = width * height;

            Bitmap safeBottom = bottomLayer.PixelFormat == PixelFormat.Format32bppArgb ? bottomLayer : bottomLayer.Clone(new Rectangle(0, 0, bottomLayer.Width, bottomLayer.Height), PixelFormat.Format32bppArgb);
            Bitmap safeTop = topLayer.PixelFormat == PixelFormat.Format32bppArgb ? topLayer : topLayer.Clone(new Rectangle(0, 0, topLayer.Width, topLayer.Height), PixelFormat.Format32bppArgb);

            byte[] bottomPixels;
            using (var lockBottom = new LockBitmap(safeBottom)) {
                lockBottom.LockBits();
                bottomPixels = new byte[lockBottom.Pixels.Length];
                Array.Copy(lockBottom.Pixels, bottomPixels, bottomPixels.Length);
            }

            byte[] topPixels;
            using (var lockTop = new LockBitmap(safeTop)) {
                lockTop.LockBits();
                topPixels = new byte[lockTop.Pixels.Length];
                Array.Copy(lockTop.Pixels, topPixels, topPixels.Length);
            }

            if (safeBottom != bottomLayer) safeBottom.Dispose();
            if (safeTop != topLayer) safeTop.Dispose();

            using var gpuBottom = device.AllocateReadOnlyTexture2D<Bgra32, float4>(width, height);
            using var gpuTop = device.AllocateReadOnlyTexture2D<Bgra32, float4>(topLayer.Width, topLayer.Height);
            using var gpuOutput = device.AllocateReadWriteTexture2D<Bgra32, float4>(width, height);

            gpuBottom.CopyFrom(MemoryMarshal.Cast<byte, Bgra32>(bottomPixels));
            gpuTop.CopyFrom(MemoryMarshal.Cast<byte, Bgra32>(topPixels));

            device.For(totalPixels, new LayerImagesShader(gpuBottom, gpuTop, gpuOutput, width, height, topLayer.Width, topLayer.Height));

            byte[] resultPixels = new byte[totalPixels * 4];
            gpuOutput.CopyTo(MemoryMarshal.Cast<byte, Bgra32>(resultPixels));

            Bitmap result = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            var bmpData = result.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(resultPixels, 0, bmpData.Scan0, resultPixels.Length);
            result.UnlockBits(bmpData);

            return result;
        }

        public static Bitmap MaxImagesGpu(Bitmap bottomLayer, Bitmap topLayer) {
            var device = GraphicsDevice.GetDefault();
            int width = bottomLayer.Width;
            int height = bottomLayer.Height;
            int totalPixels = width * height;

            Bitmap safeBottom = bottomLayer.PixelFormat == PixelFormat.Format32bppArgb ? bottomLayer : bottomLayer.Clone(new Rectangle(0, 0, bottomLayer.Width, bottomLayer.Height), PixelFormat.Format32bppArgb);
            Bitmap safeTop = topLayer.PixelFormat == PixelFormat.Format32bppArgb ? topLayer : topLayer.Clone(new Rectangle(0, 0, topLayer.Width, topLayer.Height), PixelFormat.Format32bppArgb);

            byte[] bottomPixels;
            using (var lockBottom = new LockBitmap(safeBottom)) {
                lockBottom.LockBits();
                bottomPixels = new byte[lockBottom.Pixels.Length];
                Array.Copy(lockBottom.Pixels, bottomPixels, bottomPixels.Length);
            }

            byte[] topPixels;
            using (var lockTop = new LockBitmap(safeTop)) {
                lockTop.LockBits();
                topPixels = new byte[lockTop.Pixels.Length];
                Array.Copy(lockTop.Pixels, topPixels, topPixels.Length);
            }

            if (safeBottom != bottomLayer) safeBottom.Dispose();
            if (safeTop != topLayer) safeTop.Dispose();

            using var gpuBottom = device.AllocateReadOnlyTexture2D<Bgra32, float4>(width, height);
            using var gpuTop = device.AllocateReadOnlyTexture2D<Bgra32, float4>(topLayer.Width, topLayer.Height);
            using var gpuOutput = device.AllocateReadWriteTexture2D<Bgra32, float4>(width, height);

            gpuBottom.CopyFrom(MemoryMarshal.Cast<byte, Bgra32>(bottomPixels));
            gpuTop.CopyFrom(MemoryMarshal.Cast<byte, Bgra32>(topPixels));

            device.For(totalPixels, new MaxImagesShader(gpuBottom, gpuTop, gpuOutput, width, height, topLayer.Width, topLayer.Height));

            byte[] resultPixels = new byte[totalPixels * 4];
            gpuOutput.CopyTo(MemoryMarshal.Cast<byte, Bgra32>(resultPixels));

            Bitmap result = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            var bmpData = result.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(resultPixels, 0, bmpData.Scan0, resultPixels.Length);
            result.UnlockBits(bmpData);

            return result;
        }

        public static Bitmap MergeImagesGpu(Bitmap bottomLayer, Bitmap topLayer) {
            var device = GraphicsDevice.GetDefault();
            int width = bottomLayer.Width;
            int height = bottomLayer.Height;
            int totalPixels = width * height;

            Bitmap safeBottom = bottomLayer.PixelFormat == PixelFormat.Format32bppArgb ? bottomLayer : bottomLayer.Clone(new Rectangle(0, 0, bottomLayer.Width, bottomLayer.Height), PixelFormat.Format32bppArgb);
            Bitmap safeTop = topLayer.PixelFormat == PixelFormat.Format32bppArgb ? topLayer : topLayer.Clone(new Rectangle(0, 0, topLayer.Width, topLayer.Height), PixelFormat.Format32bppArgb);

            byte[] bottomPixels;
            using (var lockBottom = new LockBitmap(safeBottom)) {
                lockBottom.LockBits();
                bottomPixels = new byte[lockBottom.Pixels.Length];
                Array.Copy(lockBottom.Pixels, bottomPixels, bottomPixels.Length);
            }

            byte[] topPixels;
            using (var lockTop = new LockBitmap(safeTop)) {
                lockTop.LockBits();
                topPixels = new byte[lockTop.Pixels.Length];
                Array.Copy(lockTop.Pixels, topPixels, topPixels.Length);
            }

            if (safeBottom != bottomLayer) safeBottom.Dispose();
            if (safeTop != topLayer) safeTop.Dispose();

            using var gpuBottom = device.AllocateReadOnlyTexture2D<Bgra32, float4>(width, height);
            using var gpuTop = device.AllocateReadOnlyTexture2D<Bgra32, float4>(topLayer.Width, topLayer.Height);
            using var gpuOutput = device.AllocateReadWriteTexture2D<Bgra32, float4>(width, height);

            gpuBottom.CopyFrom(MemoryMarshal.Cast<byte, Bgra32>(bottomPixels));
            gpuTop.CopyFrom(MemoryMarshal.Cast<byte, Bgra32>(topPixels));

            device.For(totalPixels, new MergeImagesShader(gpuBottom, gpuTop, gpuOutput, width, height, topLayer.Width, topLayer.Height));

            byte[] resultPixels = new byte[totalPixels * 4];
            gpuOutput.CopyTo(MemoryMarshal.Cast<byte, Bgra32>(resultPixels));

            Bitmap result = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            var bmpData = result.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(resultPixels, 0, bmpData.Scan0, resultPixels.Length);
            result.UnlockBits(bmpData);

            return result;
        }

        /// <summary>
        /// GPU-accelerated frame compositing for animated layers.
        /// Stamps a frame image onto a base texture at a specific pixel position with opacity,
        /// and returns raw BGRA pixel bytes suitable for direct .tex file writing.
        /// GPU textures are cached and reused across consecutive calls for maximum throughput.
        /// </summary>
        private static ReadOnlyTexture2D<Bgra32, float4> _stampBase;
        private static ReadOnlyTexture2D<Bgra32, float4> _stampFrame;
        private static ReadWriteTexture2D<Bgra32, float4> _stampOutput;
        private static int _stampBaseW, _stampBaseH, _stampFrameW, _stampFrameH;
        private static bool _stampBaseUploaded;
        private static readonly object _stampLock = new object();

        public static byte[] CompositeFrameGpu(
            byte[] basePixels, int baseW, int baseH,
            byte[] framePixels, int frameW, int frameH,
            int stampX, int stampY, int stampW, int stampH,
            float opacity)
        {
            lock (_stampLock)
            {
                var device = GraphicsDevice.GetDefault();
                int totalPixels = baseW * baseH;

                // Allocate/reallocate base + output only when dimensions change
                if (_stampBase == null || _stampBaseW != baseW || _stampBaseH != baseH)
                {
                    _stampBase?.Dispose();
                    _stampOutput?.Dispose();
                    _stampBase = device.AllocateReadOnlyTexture2D<Bgra32, float4>(baseW, baseH);
                    _stampOutput = device.AllocateReadWriteTexture2D<Bgra32, float4>(baseW, baseH);
                    _stampBaseW = baseW;
                    _stampBaseH = baseH;
                    _stampBaseUploaded = false;
                }

                // Upload base only once (it's the same for every frame in a sequence)
                if (!_stampBaseUploaded)
                {
                    _stampBase.CopyFrom(MemoryMarshal.Cast<byte, Bgra32>(basePixels));
                    _stampBaseUploaded = true;
                }

                // Allocate/reallocate frame texture only when frame dimensions change
                if (_stampFrame == null || _stampFrameW != frameW || _stampFrameH != frameH)
                {
                    _stampFrame?.Dispose();
                    _stampFrame = device.AllocateReadOnlyTexture2D<Bgra32, float4>(frameW, frameH);
                    _stampFrameW = frameW;
                    _stampFrameH = frameH;
                }

                // Upload frame pixels
                _stampFrame.CopyFrom(MemoryMarshal.Cast<byte, Bgra32>(framePixels));

                // Dispatch shader
                device.For(totalPixels, new StampFrameShader(
                    _stampBase, _stampFrame, _stampOutput,
                    baseW, baseH, frameW, frameH,
                    stampX, stampY, stampW, stampH, opacity));

                // Read back
                byte[] result = new byte[totalPixels * 4];
                _stampOutput.CopyTo(MemoryMarshal.Cast<byte, Bgra32>(result));
                return result;
            }
        }

        /// <summary>
        /// Call after a batch of CompositeFrameGpu calls to release cached GPU resources.
        /// </summary>
        public static void ReleaseStampResources()
        {
            lock (_stampLock)
            {
                _stampBase?.Dispose(); _stampBase = null;
                _stampFrame?.Dispose(); _stampFrame = null;
                _stampOutput?.Dispose(); _stampOutput = null;
                _stampBaseUploaded = false;
            }
        }
    }

    /// <summary>
    /// GPU shader that stamps a source frame onto a base texture at a specific pixel position.
    /// Supports opacity and bilinear-ish nearest-neighbor scaling of the frame to the stamp region.
    /// </summary>
    [ThreadGroupSize(1024, 1, 1)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct StampFrameShader : IComputeShader {
        public readonly ReadOnlyTexture2D<Bgra32, float4> Base;
        public readonly ReadOnlyTexture2D<Bgra32, float4> Frame;
        public readonly ReadWriteTexture2D<Bgra32, float4> Output;
        public readonly int BaseW;
        public readonly int BaseH;
        public readonly int FrameW;
        public readonly int FrameH;
        public readonly int StampX;
        public readonly int StampY;
        public readonly int StampW;
        public readonly int StampH;
        public readonly float Opacity;

        public StampFrameShader(
            ReadOnlyTexture2D<Bgra32, float4> baseT,
            ReadOnlyTexture2D<Bgra32, float4> frame,
            ReadWriteTexture2D<Bgra32, float4> output,
            int baseW, int baseH, int frameW, int frameH,
            int stampX, int stampY, int stampW, int stampH,
            float opacity) {
            Base = baseT;
            Frame = frame;
            Output = output;
            BaseW = baseW;
            BaseH = baseH;
            FrameW = frameW;
            FrameH = frameH;
            StampX = stampX;
            StampY = stampY;
            StampW = stampW;
            StampH = stampH;
            Opacity = opacity;
        }

        public void Execute() {
            int idx = ThreadIds.X;
            if (idx >= BaseW * BaseH) return;

            int y = idx / BaseW;
            int x = idx % BaseW;
            int2 pos = new int2(x, y);

            float4 basePixel = Base[pos];

            // Check if this pixel is inside the stamp region
            if (x >= StampX && x < StampX + StampW && y >= StampY && y < StampY + StampH) {
                // Map to frame coordinates
                float u = (float)(x - StampX) / (float)StampW;
                float v = (float)(y - StampY) / (float)StampH;
                int srcX = Hlsl.Clamp((int)(u * FrameW), 0, FrameW - 1);
                int srcY = Hlsl.Clamp((int)(v * FrameH), 0, FrameH - 1);

                float4 framePixel = Frame[new int2(srcX, srcY)];
                float topA = framePixel.W * Opacity;

                // Alpha composite: frame over base
                float outB = framePixel.X * topA + basePixel.X * (1.0f - topA);
                float outG = framePixel.Y * topA + basePixel.Y * (1.0f - topA);
                float outR = framePixel.Z * topA + basePixel.Z * (1.0f - topA);
                float outA = basePixel.W; // Preserve base alpha

                Output[pos] = new float4(outB, outG, outR, outA);
            } else {
                // Outside stamp region: pass through base
                Output[pos] = basePixel;
            }
        }
    }
}

