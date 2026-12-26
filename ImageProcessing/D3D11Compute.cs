using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace FFXIVLooseTextureCompiler.ImageProcessing {
    // D3D11 samples B8G8R8A8_UNorm as float4(R,G,B,A), matching ModelRenderer's .rgb usage.
    internal static class D3D11ShaderSources {
        public const string LayerImages = @"
cbuffer LayerParams : register(b0)
{
    uint DestWidth;
    uint DestHeight;
    uint SrcWidth;
    uint SrcHeight;
};
Texture2D<float4> BottomLayer : register(t0);
Texture2D<float4> TopLayer : register(t1);
RWTexture2D<float4> Output : register(u0);

[numthreads(16, 16, 1)]
void CSLayerImages(uint3 id : SV_DispatchThreadID)
{
    uint w = DestWidth;
    uint h = DestHeight;
    if (id.x >= w || id.y >= h) return;

    float4 bottom = BottomLayer[id.xy];

    // Aspect-fit the source into the destination, mirroring the ComputeSharp LayerImagesShader.
    float srcAspect = (float)SrcWidth / (float)SrcHeight;
    float scaledWidth = (float)DestHeight * srcAspect;
    float scaledHeight = (float)DestHeight;
    float srcXf = (float)id.x / scaledWidth * SrcWidth;
    float srcYf = (float)id.y / scaledHeight * SrcHeight;

    float4 top = float4(0.0f, 0.0f, 0.0f, 0.0f);
    if (srcXf >= 0.0f && srcXf < (float)SrcWidth && srcYf >= 0.0f && srcYf < (float)SrcHeight) {
        int srcX = clamp((int)srcXf, 0, (int)SrcWidth - 1);
        int srcY = clamp((int)srcYf, 0, (int)SrcHeight - 1);
        top = TopLayer[int2(srcX, srcY)];
    }

    // Base alpha is preserved and the top contributes RGB weighted by its own alpha.
    float topA = top.w;
    float outR = top.x * topA + bottom.x * (1.0f - topA);
    float outG = top.y * topA + bottom.y * (1.0f - topA);
    float outB = top.z * topA + bottom.z * (1.0f - topA);
    float outA = bottom.w;
    Output[id.xy] = float4(outR, outG, outB, outA);
}";

        // ComputeSharp Bgra32 vectors sample RGBA-ordered so tint multiplies component-wise like the CPU path.
        public const string MergePingPongTinted = @"
cbuffer MergeParams : register(b0)
{
    uint DestWidth;
    uint DestHeight;
    uint SrcWidth;
    uint SrcHeight;
    float4 Tint;
    int BlendMode;
    int _pad0;
    int _pad1;
    int _pad2;
};
Texture2D<float4> BottomLayer : register(t0);
Texture2D<float4> TopLayer : register(t1);
RWTexture2D<float4> Output : register(u0);

float BlendChannel(float b, float t) {
    if (BlendMode == 1) return b * t;
    if (BlendMode == 2) return 1.0 - (1.0 - b) * (1.0 - t);
    if (BlendMode == 3) return b < 0.5 ? 2.0 * b * t : 1.0 - 2.0 * (1.0 - b) * (1.0 - t);
    if (BlendMode == 4) return t < 0.5 ? 2.0 * b * t + b * b * (1.0 - 2.0 * t) : sqrt(b) * (2.0 * t - 1.0) + 2.0 * b * (1.0 - t);
    if (BlendMode == 5) return t < 0.5 ? 2.0 * b * t : 1.0 - 2.0 * (1.0 - b) * (1.0 - t);
    if (BlendMode == 6) return t >= 1.0 ? 1.0 : min(1.0, b / max(1e-6, 1.0 - t));
    if (BlendMode == 7) return t <= 0.0 ? 0.0 : max(0.0, 1.0 - (1.0 - b) / max(1e-6, t));
    if (BlendMode == 8) return min(b, t);
    if (BlendMode == 9) return max(b, t);
    if (BlendMode == 10) return abs(b - t);
    if (BlendMode == 11) return b + t - 2.0 * b * t;
    if (BlendMode == 12) return min(1.0, b + t);
    return t;
}

[numthreads(16, 16, 1)]
void CMergePingPong(uint3 id : SV_DispatchThreadID)
{
    uint w = DestWidth;
    uint h = DestHeight;
    if (id.x >= w || id.y >= h) return;

    float4 bottom = BottomLayer[id.xy];

    float srcAspect = (float)SrcWidth / (float)SrcHeight;
    float scaledWidth = (float)DestHeight * srcAspect;
    float scaledHeight = (float)DestHeight;
    float srcXf = (float)id.x / scaledWidth * SrcWidth;
    float srcYf = (float)id.y / scaledHeight * SrcHeight;

    float4 top = float4(0.0f, 0.0f, 0.0f, 0.0f);
    if (srcXf >= 0.0f && srcXf < (float)SrcWidth && srcYf >= 0.0f && srcYf < (float)SrcHeight) {
        int srcX = clamp((int)srcXf, 0, (int)SrcWidth - 1);
        int srcY = clamp((int)srcYf, 0, (int)SrcHeight - 1);
        top = TopLayer[int2(srcX, srcY)];
    }

    top = top * Tint;

    float topA = top.w;
    float bottomA = bottom.w;
    float outA = topA + bottomA * (1.0f - topA);
    float outR = 0.0f;
    float outG = 0.0f;
    float outB = 0.0f;
    if (outA > 0.0f) {
        float bottomR = bottom.x, bottomG = bottom.y, bottomB = bottom.z;
        float topR = top.x, topG = top.y, topB = top.z;
        float blendedR = BlendMode == 0 ? topR : BlendChannel(bottomR, topR);
        float blendedG = BlendMode == 0 ? topG : BlendChannel(bottomG, topG);
        float blendedB = BlendMode == 0 ? topB : BlendChannel(bottomB, topB);
        outR = (blendedR * topA + bottomR * bottomA * (1.0f - topA)) / outA;
        outG = (blendedG * topA + bottomG * bottomA * (1.0f - topA)) / outA;
        outB = (blendedB * topA + bottomB * bottomA * (1.0f - topA)) / outA;
    }
    Output[id.xy] = float4(outR, outG, outB, outA);
}";

        public const string Clear = @"
RWTexture2D<float4> Output : register(u0);

[numthreads(16, 16, 1)]
void CClear(uint3 id : SV_DispatchThreadID)
{
    uint2 dims;
    Output.GetDimensions(dims.x, dims.y);
    if (id.x >= dims.x || id.y >= dims.y) return;
    Output[id.xy] = float4(0.0f, 0.0f, 0.0f, 0.0f);
}";

        public const string Invert = @"
Texture2D<float4> Input : register(t0);
RWTexture2D<float4> Output : register(u0);

[numthreads(16, 16, 1)]
void CInvert(uint3 id : SV_DispatchThreadID)
{
    uint2 dims;
    Output.GetDimensions(dims.x, dims.y);
    if (id.x >= dims.x || id.y >= dims.y) return;
    float4 c = Input[id.xy];
    Output[id.xy] = float4(1.0 - c.x, 1.0 - c.y, 1.0 - c.z, c.w);
}";

        public const string ExtractAlpha = @"
Texture2D<float4> Input : register(t0);
RWTexture2D<float4> Output : register(u0);

[numthreads(16, 16, 1)]
void CExtractAlpha(uint3 id : SV_DispatchThreadID)
{
    uint2 dims;
    Output.GetDimensions(dims.x, dims.y);
    if (id.x >= dims.x || id.y >= dims.y) return;
    float4 c = Input[id.xy];
    Output[id.xy] = float4(c.w, c.w, c.w, 1.0);
}";

        public const string MergeAlphaToRGB = @"
Texture2D<float4> AlphaLayer : register(t0);
Texture2D<float4> RgbLayer : register(t1);
RWTexture2D<float4> Output : register(u0);

[numthreads(16, 16, 1)]
void CMergeAlphaToRGB(uint3 id : SV_DispatchThreadID)
{
    uint2 dims;
    Output.GetDimensions(dims.x, dims.y);
    if (id.x >= dims.x || id.y >= dims.y) return;
    float4 a = AlphaLayer[id.xy];
    float4 rgb = RgbLayer[id.xy];
    Output[id.xy] = float4(rgb.x, rgb.y, rgb.z, a.x);
}";

        // Single-channel extraction to grayscale, opaque. D3D11 samples RGBA so .x=R, .y=G, .z=B.
        public const string ExtractRed = @"
Texture2D<float4> Input : register(t0);
RWTexture2D<float4> Output : register(u0);
[numthreads(16, 16, 1)]
void CExtractRed(uint3 id : SV_DispatchThreadID) {
    uint2 dims; Output.GetDimensions(dims.x, dims.y);
    if (id.x >= dims.x || id.y >= dims.y) return;
    float4 c = Input[id.xy];
    Output[id.xy] = float4(c.x, c.x, c.x, 1.0);
}";

        public const string ExtractGreen = @"
Texture2D<float4> Input : register(t0);
RWTexture2D<float4> Output : register(u0);
[numthreads(16, 16, 1)]
void CExtractGreen(uint3 id : SV_DispatchThreadID) {
    uint2 dims; Output.GetDimensions(dims.x, dims.y);
    if (id.x >= dims.x || id.y >= dims.y) return;
    float4 c = Input[id.xy];
    Output[id.xy] = float4(c.y, c.y, c.y, 1.0);
}";

        public const string ExtractBlue = @"
Texture2D<float4> Input : register(t0);
RWTexture2D<float4> Output : register(u0);
[numthreads(16, 16, 1)]
void CExtractBlue(uint3 id : SV_DispatchThreadID) {
    uint2 dims; Output.GetDimensions(dims.x, dims.y);
    if (id.x >= dims.x || id.y >= dims.y) return;
    float4 c = Input[id.xy];
    Output[id.xy] = float4(c.z, c.z, c.z, 1.0);
}";

        public const string ExtractRGB = @"
Texture2D<float4> Input : register(t0);
RWTexture2D<float4> Output : register(u0);
[numthreads(16, 16, 1)]
void CExtractRGB(uint3 id : SV_DispatchThreadID) {
    uint2 dims; Output.GetDimensions(dims.x, dims.y);
    if (id.x >= dims.x || id.y >= dims.y) return;
    float4 c = Input[id.xy];
    Output[id.xy] = float4(c.x, c.y, c.z, 1.0);
}";

        // The CPU reference drives all four channels from the red channel.
        public const string GrayscaleToAlpha = @"
Texture2D<float4> Input : register(t0);
RWTexture2D<float4> Output : register(u0);
[numthreads(16, 16, 1)]
void CGrayscaleToAlpha(uint3 id : SV_DispatchThreadID) {
    uint2 dims; Output.GetDimensions(dims.x, dims.y);
    if (id.x >= dims.x || id.y >= dims.y) return;
    float4 c = Input[id.xy];
    Output[id.xy] = float4(c.x, c.x, c.x, c.x);
}";

        // Zero the alpha where the source was not fully opaque (CPU: A < 255).
        public const string SanitizeArtifacts = @"
Texture2D<float4> Input : register(t0);
RWTexture2D<float4> Output : register(u0);
[numthreads(16, 16, 1)]
void CSanitizeArtifacts(uint3 id : SV_DispatchThreadID) {
    uint2 dims; Output.GetDimensions(dims.x, dims.y);
    if (id.x >= dims.x || id.y >= dims.y) return;
    float4 c = Input[id.xy];
    Output[id.xy] = float4(c.x, c.y, c.z, c.w < 0.999 ? 0.0 : c.w);
}";

        // Fused normal generation: brightness map inline for the Sobel neighborhood, then contrast,
        // overlay self-blend, and alpha from the unflipped original at the mirrored X. Matches
        // ComputeSharpNormal's two-pass result in one dispatch since brightness is per-pixel.
        public const string NormalMap = @"
Texture2D<float4> FlippedSource : register(t0);
Texture2D<float4> Original : register(t1);
Texture2D<float4> MaskTex : register(t2);
RWTexture2D<float4> Output : register(u0);
cbuffer NormalParams : register(b0) {
    uint HasMask;
    uint _p0;
    uint _p1;
    uint _p2;
};

float BrightnessAt(int2 p) {
    float4 c = FlippedSource[p];
    float mx = max(c.x, max(c.y, c.z));
    float mn = min(c.x, min(c.y, c.z));
    return (mx + mn) * 0.5;
}

[numthreads(16, 16, 1)]
void CNormalMap(uint3 id : SV_DispatchThreadID) {
    uint2 dims; Output.GetDimensions(dims.x, dims.y);
    uint w = dims.x, h = dims.y;
    if (id.x >= w || id.y >= h) return;
    int x = (int)id.x, y = (int)id.y;

    if (HasMask == 1) {
        float4 mp = MaskTex[int2(x, y)];
        if (mp.w > 0.0) { Output[id.xy] = float4(0.502, 0.498, 1.0, 1.0); return; }
    }

    int2 pos = int2(x, y);
    float center = BrightnessAt(pos);
    float l = (x > 0) ? BrightnessAt(int2(x - 1, y)) : center;
    float r = (x < (int)w - 1) ? BrightnessAt(int2(x + 1, y)) : center;
    float u = (y > 0) ? BrightnessAt(int2(x, y - 1)) : center;
    float d = (y < (int)h - 1) ? BrightnessAt(int2(x, y + 1)) : center;

    float xv = ((l - r) + 1.0) * 0.5;
    float yv = ((u - d) + 1.0) * 0.5;
    float nR = xv, nG = yv, nB = 1.0;

    const float ContrastValue = 4.84;
    float contR = clamp((nR - 0.5) * ContrastValue + 0.5, 0.0, 1.0);
    float contG = clamp((nG - 0.5) * ContrastValue + 0.5, 0.0, 1.0);
    float contB = clamp((nB - 0.5) * ContrastValue + 0.5, 0.0, 1.0);

    float blendR = nR < 0.5 ? 2.0 * nR * contR : 1.0 - 2.0 * (1.0 - nR) * (1.0 - contR);
    float blendG = nG < 0.5 ? 2.0 * nG * contG : 1.0 - 2.0 * (1.0 - nG) * (1.0 - contG);
    float blendB = nB < 0.5 ? 2.0 * nB * contB : 1.0 - 2.0 * (1.0 - nB) * (1.0 - contB);
    blendR = clamp(blendR, 0.0, 1.0); blendG = clamp(blendG, 0.0, 1.0); blendB = clamp(blendB, 0.0, 1.0);

    int flippedX = (int)w - 1 - x;
    float4 orig = Original[int2(flippedX, y)];
    Output[id.xy] = float4(blendR, blendG, blendB, orig.w);
}";

        // CalculateBase: multiply file by glow, then composite by glow-alpha thresholds.
        public const string CalculateBase = @"
Texture2D<float4> FileTex : register(t0);
Texture2D<float4> GlowTex : register(t1);
RWTexture2D<float4> Output : register(u0);
[numthreads(16, 16, 1)]
void CCalculateBase(uint3 id : SV_DispatchThreadID) {
    uint2 dims; Output.GetDimensions(dims.x, dims.y);
    if (id.x >= dims.x || id.y >= dims.y) return;
    float4 file = FileTex[id.xy];
    float4 glow = GlowTex[id.xy];
    float mergedR = file.x * glow.x;
    float mergedG = file.y * glow.y;
    float mergedB = file.z * glow.z;
    float mergedA = file.w;
    float srcA = glow.w;
    float compR = glow.x > 0.353 ? glow.x : 0.0;
    float compG = glow.y > 0.353 ? glow.y : 0.0;
    float compB = glow.z > 0.353 ? glow.z : 0.0;
    float outR, outG, outB, outA;
    if (!(compR == 0.0 && compG == 0.0 && compB == 0.0)) {
        if (srcA > 0.078) { outR = glow.x; outG = glow.y; outB = glow.z; outA = 1.0 - srcA; }
        else if (srcA > 0.039) { outR = mergedR; outG = mergedG; outB = mergedB; outA = 1.0 - srcA; }
        else { outR = mergedR; outG = mergedG; outB = mergedB; outA = mergedA; }
    } else {
        outR = mergedR; outG = mergedG; outB = mergedB; outA = mergedA;
    }
    Output[id.xy] = float4(outR, outG, outB, outA);
}";

        // CalculateMulti puts glow alpha into the blue channel where it exceeds 20/255.
        public const string CalculateMulti = @"
Texture2D<float4> FileTex : register(t0);
Texture2D<float4> GlowTex : register(t1);
RWTexture2D<float4> Output : register(u0);
[numthreads(16, 16, 1)]
void CCalculateMulti(uint3 id : SV_DispatchThreadID) {
    uint2 dims; Output.GetDimensions(dims.x, dims.y);
    if (id.x >= dims.x || id.y >= dims.y) return;
    float4 file = FileTex[id.xy];
    float4 glow = GlowTex[id.xy];
    if (glow.w > 0.078) {
        Output[id.xy] = float4(file.x, file.y, glow.w, file.w);
    } else {
        Output[id.xy] = file;
    }
}";

        // CalculateEyeMulti: where glow alpha is positive, alpha becomes 1 minus glow alpha.
        public const string CalculateEyeMulti = @"
Texture2D<float4> FileTex : register(t0);
Texture2D<float4> GlowTex : register(t1);
RWTexture2D<float4> Output : register(u0);
[numthreads(16, 16, 1)]
void CCalculateEyeMulti(uint3 id : SV_DispatchThreadID) {
    uint2 dims; Output.GetDimensions(dims.x, dims.y);
    if (id.x >= dims.x || id.y >= dims.y) return;
    float4 file = FileTex[id.xy];
    float4 glow = GlowTex[id.xy];
    if (glow.w > 0.0) {
        Output[id.xy] = float4(file.x, file.y, file.z, 1.0 - glow.w);
    } else {
        Output[id.xy] = file;
    }
}";

        // TransplantData: glow replaces file wherever glow alpha is positive.
        public const string TransplantData = @"
Texture2D<float4> FileTex : register(t0);
Texture2D<float4> GlowTex : register(t1);
RWTexture2D<float4> Output : register(u0);
[numthreads(16, 16, 1)]
void CTransplantData(uint3 id : SV_DispatchThreadID) {
    uint2 dims; Output.GetDimensions(dims.x, dims.y);
    if (id.x >= dims.x || id.y >= dims.y) return;
    float4 glow = GlowTex[id.xy];
    Output[id.xy] = glow.w > 0.0 ? glow : FileTex[id.xy];
}";

        // BoostAboveThreshold flattens each colour channel toward the threshold and floors the result to match the CPU truncation.
        public const string BoostAboveThreshold = @"
cbuffer BoostParams : register(b0)
{
    float Threshold;
    float3 _pad0;
};
Texture2D<float4> SourceTex : register(t0);
RWTexture2D<float4> Output : register(u0);

float Flatten(float colourValue) {
    float nextPixel = (colourValue * (255.0 - Threshold)) + Threshold;
    if (nextPixel > 255.0) {
        nextPixel = (nextPixel - 255.0) + Threshold;
    }
    return floor(nextPixel) / 255.0;
}

[numthreads(16, 16, 1)]
void CBoostAboveThreshold(uint3 id : SV_DispatchThreadID) {
    uint2 dims; Output.GetDimensions(dims.x, dims.y);
    if (id.x >= dims.x || id.y >= dims.y) return;
    float4 pixel = SourceTex[id.xy];
    Output[id.xy] = float4(Flatten(pixel.x), Flatten(pixel.y), Flatten(pixel.z), pixel.w);
}";

        // SeperateByDifference mirrors the ComputeSharp fused shader component for component.
        public const string SeperateByDifference = @"
Texture2D<float4> TattooTex : register(t0);
Texture2D<float4> UnderlayTex : register(t1);
RWTexture2D<float4> Output : register(u0);
[numthreads(16, 16, 1)]
void CSeperateByDifference(uint3 id : SV_DispatchThreadID) {
    uint2 dims; Output.GetDimensions(dims.x, dims.y);
    if (id.x >= dims.x || id.y >= dims.y) return;
    float4 tattooPixel = TattooTex[id.xy];
    float4 underlayPixel = UnderlayTex[id.xy];
    float diffR = abs(underlayPixel.z - tattooPixel.z);
    float diffG = abs(underlayPixel.y - tattooPixel.y);
    float diffB = abs(underlayPixel.x - tattooPixel.x);
    float gray = (0.299f * diffR) + (0.587f * diffG) + (0.114f * diffB);
    float threshold = 5.0f / 255.0f;
    float finalAlpha;
    if (gray > threshold) {
        finalAlpha = 1.0f;
    } else {
        finalAlpha = gray;
    }
    Output[id.xy] = float4(tattooPixel.x, tattooPixel.y, tattooPixel.z, finalAlpha);
}";

        // UvTransferWarp samples the source through the coordinate map into the RGB and alpha destinations.
        public const string UvTransferWarp = @"
cbuffer UvWarpParams : register(b0)
{
    int SourceWidth;
    int SourceHeight;
    int UseBilinear;
    int _pad0;
};
Texture2D<float4> SourceTex : register(t0);
Texture2D<float4> MapTex : register(t1);
RWTexture2D<float4> DestinationRgb : register(u0);
RWTexture2D<float4> DestinationAlpha : register(u1);
[numthreads(16, 16, 1)]
void CUvTransferWarp(uint3 id : SV_DispatchThreadID) {
    uint2 dims; DestinationRgb.GetDimensions(dims.x, dims.y);
    if (id.x >= dims.x || id.y >= dims.y) return;
    int2 pos = int2((int)id.x, (int)id.y);
    float4 mapPixel = MapTex[pos];
    if (mapPixel.w < 0.999f) {
        DestinationRgb[pos] = float4(0.0f, 0.0f, 0.0f, 0.0f);
        DestinationAlpha[pos] = float4(0.0f, 0.0f, 0.0f, 0.0f);
        return;
    }
    float srcXf = mapPixel.x * (float)(SourceWidth - 1);
    float srcYf = mapPixel.y * (float)(SourceHeight - 1);
    float4 resultColor;
    if (UseBilinear == 1) {
        int x1 = (int)floor(srcXf);
        int y1 = (int)floor(srcYf);
        x1 = clamp(x1, 0, SourceWidth - 1);
        y1 = clamp(y1, 0, SourceHeight - 1);
        int x2 = min(x1 + 1, SourceWidth - 1);
        int y2 = min(y1 + 1, SourceHeight - 1);
        float dx = srcXf - x1;
        float dy = srcYf - y1;
        float4 color11 = SourceTex[int2(x1, y1)];
        float4 color21 = SourceTex[int2(x2, y1)];
        float4 color12 = SourceTex[int2(x1, y2)];
        float4 color22 = SourceTex[int2(x2, y2)];
        float w11 = (1.0f - dx) * (1.0f - dy);
        float w21 = dx * (1.0f - dy);
        float w12 = (1.0f - dx) * dy;
        float w22 = dx * dy;
        resultColor = color11 * w11 + color21 * w21 + color12 * w12 + color22 * w22;
    } else {
        int srcXi = (int)round(srcXf);
        int srcYi = (int)round(srcYf);
        srcXi = clamp(srcXi, 0, SourceWidth - 1);
        srcYi = clamp(srcYi, 0, SourceHeight - 1);
        resultColor = SourceTex[int2(srcXi, srcYi)];
    }
    DestinationRgb[pos] = float4(resultColor.x, resultColor.y, resultColor.z, 1.0f);
    DestinationAlpha[pos] = float4(resultColor.w, resultColor.w, resultColor.w, 1.0f);
}";

        // UvTransferHeal carves seam pixels where the map jumps or touches empty space.
        public const string UvTransferHeal = @"
cbuffer UvHealParams : register(b0)
{
    int SourceWidth;
    int SourceHeight;
    int DestWidth;
    int DestHeight;
};
Texture2D<float4> MapTex : register(t0);
RWTexture2D<float4> DestinationRgb : register(u0);
RWTexture2D<float4> DestinationAlpha : register(u1);
[numthreads(16, 16, 1)]
void CUvTransferHeal(uint3 id : SV_DispatchThreadID) {
    if (id.x >= (uint)DestWidth || id.y >= (uint)DestHeight) return;
    int2 pos = int2((int)id.x, (int)id.y);
    float4 mapPixel = MapTex[pos];
    if (mapPixel.w < 0.999f) return;
    float srcX = mapPixel.x * (float)SourceWidth;
    float srcY = mapPixel.y * (float)SourceHeight;
    bool isSeam = false;
    for (int dy = -1; dy <= 1; dy++) {
        for (int dx = -1; dx <= 1; dx++) {
            if (dx == 0 && dy == 0) continue;
            int nx = pos.x + dx;
            int ny = pos.y + dy;
            if (nx >= 0 && nx < DestWidth && ny >= 0 && ny < DestHeight) {
                float4 nMap = MapTex[int2(nx, ny)];
                if (nMap.w < 0.999f) {
                    isSeam = true;
                    break;
                } else {
                    float nSrcX = nMap.x * (float)SourceWidth;
                    float nSrcY = nMap.y * (float)SourceHeight;
                    float distSq = (srcX - nSrcX) * (srcX - nSrcX) + (srcY - nSrcY) * (srcY - nSrcY);
                    if (distSq > 16.0f) {
                        isSeam = true;
                        break;
                    }
                }
            } else {
                isSeam = true;
                break;
            }
        }
        if (isSeam) break;
    }
    if (isSeam) {
        DestinationRgb[pos] = float4(0.0f, 0.0f, 0.0f, 0.0f);
        DestinationAlpha[pos] = float4(0.0f, 0.0f, 0.0f, 0.0f);
    }
}";

        // UvTransferDilate grows filled pixels into empty neighbors for one iteration.
        public const string UvTransferDilate = @"
Texture2D<float4> SourceTex : register(t0);
RWTexture2D<float4> Destination : register(u0);
[numthreads(16, 16, 1)]
void CUvTransferDilate(uint3 id : SV_DispatchThreadID) {
    uint2 dims; SourceTex.GetDimensions(dims.x, dims.y);
    if (id.x >= dims.x || id.y >= dims.y) return;
    int2 pos = int2((int)id.x, (int)id.y);
    float4 center = SourceTex[pos];
    if (center.w > 0.0f) {
        Destination[pos] = center;
        return;
    }
    float4 sum = float4(0.0f, 0.0f, 0.0f, 0.0f);
    int count = 0;
    for (int dy = -1; dy <= 1; dy++) {
        for (int dx = -1; dx <= 1; dx++) {
            if (dx == 0 && dy == 0) continue;
            int2 nPos = int2(pos.x + dx, pos.y + dy);
            if (nPos.x >= 0 && nPos.x < (int)dims.x && nPos.y >= 0 && nPos.y < (int)dims.y) {
                float4 neighbor = SourceTex[nPos];
                if (neighbor.w > 0.0f) {
                    sum += neighbor;
                    count++;
                }
            }
        }
    }
    if (count > 0) {
        float4 result = sum / count;
        result.w = 1.0f;
        Destination[pos] = result;
    } else {
        Destination[pos] = float4(0.0f, 0.0f, 0.0f, 0.0f);
    }
}";
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct LayerDims {
        public uint DestWidth;
        public uint DestHeight;
        public uint SrcWidth;
        public uint SrcHeight;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MergeDims {
        public uint DestWidth;
        public uint DestHeight;
        public uint SrcWidth;
        public uint SrcHeight;
        public Vector4 Tint;
        public int BlendMode;
        public int _pad0;
        public int _pad1;
        public int _pad2;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NormalParams {
        public uint HasMask;
        public uint _p0;
        public uint _p1;
        public uint _p2;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BoostParams {
        public float Threshold;
        public float _p0;
        public float _p1;
        public float _p2;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct UvWarpParams {
        public int SourceWidth;
        public int SourceHeight;
        public int UseBilinear;
        public int _pad0;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct UvHealParams {
        public int SourceWidth;
        public int SourceHeight;
        public int DestWidth;
        public int DestHeight;
    }

    /// <summary>A texture that lives in VRAM, uploaded once and bound by reference thereafter.</summary>
    public sealed class VramTexture : IDisposable {
        public string Key { get; }
        public int Width { get; }
        public int Height { get; }
        public ID3D11Texture2D Texture { get; }
        public ID3D11ShaderResourceView Srv { get; }
        public ID3D11UnorderedAccessView Uav { get; }
        public long Bytes => (long)Width * Height * 4;
        internal long LastAccessTicks { get; set; }

        internal VramTexture(string key, ID3D11Texture2D texture, ID3D11ShaderResourceView srv, ID3D11UnorderedAccessView uav, int width, int height) {
            Key = key;
            Texture = texture;
            Srv = srv;
            Uav = uav;
            Width = width;
            Height = height;
            LastAccessTicks = DateTime.UtcNow.Ticks;
        }

        public void Dispose() {
            Uav?.Dispose();
            Srv?.Dispose();
            Texture?.Dispose();
        }
    }

    /// <summary>
    /// Keyed VRAM texture store. Upload once, bind by reference, evict least-recently-used under a byte budget.
    /// </summary>
    public sealed class VramTextureCache : IDisposable {
        private readonly D3D11ComputeContext _context;
        private readonly ConcurrentDictionary<string, VramTexture> _byKey = new ConcurrentDictionary<string, VramTexture>();
        private readonly HashSet<string> _pinned = new HashSet<string>();
        private readonly long _budgetBytes;
        private readonly object _evictLock = new object();

        public long BudgetBytes => _budgetBytes;
        public int Count => _byKey.Count;
        public long ResidentBytes { get { long t = 0; foreach (var v in _byKey.Values) t += v.Bytes; return t; } }

        private long _hits;
        private long _misses;
        public long HitCount => System.Threading.Interlocked.Read(ref _hits);
        public long MissCount => System.Threading.Interlocked.Read(ref _misses);

        public VramTextureCache(D3D11ComputeContext context, long budgetBytes = 0) {
            _context = context;
            _budgetBytes = budgetBytes > 0 ? budgetBytes : context.ComputeAdaptiveBudget();
        }

        /// <summary>Returns the cached texture for the key, uploading it only on a miss.</summary>
        public VramTexture GetOrUpload(string key, byte[] bgraPixels, int width, int height) {
            if (_byKey.TryGetValue(key, out VramTexture existing)) {
                existing.LastAccessTicks = DateTime.UtcNow.Ticks;
                System.Threading.Interlocked.Increment(ref _hits);
                return existing;
            }
            System.Threading.Interlocked.Increment(ref _misses);
            (ID3D11Texture2D textureRes, ID3D11ShaderResourceView srv, ID3D11UnorderedAccessView uav) = _context.CreateVramResources(bgraPixels, width, height);
            VramTexture texture = new VramTexture(key, textureRes, srv, uav, width, height);
            VramTexture stored = _byKey.GetOrAdd(key, texture);
            if (!ReferenceEquals(stored, texture)) {
                // Another thread won the race, keep theirs and drop ours.
                texture.Dispose();
                return stored;
            }
            texture.LastAccessTicks = DateTime.UtcNow.Ticks;
            EvictIfNeeded();
            return texture;
        }

        /// <summary>True when the key is already resident, so a later dispatch binds without uploading.</summary>
        public bool IsResident(string key) {
            return _byKey.ContainsKey(key);
        }

        public VramTexture Peek(string key) {
            if (_byKey.TryGetValue(key, out VramTexture texture)) {
                texture.LastAccessTicks = DateTime.UtcNow.Ticks;
                System.Threading.Interlocked.Increment(ref _hits);
                return texture;
            }
            return null;
        }

        /// <summary>Protects an entry from eviction while the caller holds its texture.</summary>
        public void Pin(string key) {
            lock (_evictLock) _pinned.Add(key);
        }

        /// <summary>Releases a pin so the entry can be evicted again.</summary>
        public void Unpin(string key) {
            lock (_evictLock) _pinned.Remove(key);
        }

        private void EvictIfNeeded() {
            lock (_evictLock) {
                while (ResidentBytes > _budgetBytes && _byKey.Count > 0) {
                    string oldestKey = null;
                    long oldestTicks = long.MaxValue;
                    foreach (var pair in _byKey) {
                        if (_pinned.Contains(pair.Key)) continue;
                        if (pair.Value.LastAccessTicks < oldestTicks) {
                            oldestTicks = pair.Value.LastAccessTicks;
                            oldestKey = pair.Key;
                        }
                    }
                    if (oldestKey == null) break;
                    if (_byKey.TryRemove(oldestKey, out VramTexture evicted)) {
                        evicted.Dispose();
                    }
                }
            }
        }

        public void Dispose() {
            foreach (var texture in _byKey.Values) texture.Dispose();
            _byKey.Clear();
            lock (_evictLock) _pinned.Clear();
        }
    }

    /// <summary>
    /// Own D3D11 device and immediate context for batch bake compute, with a WARP fallback so the path
    /// still runs where no hardware device is available.
    /// </summary>
    public sealed class D3D11ComputeContext : IDisposable {
        private ID3D11Device _device;
        private ID3D11DeviceContext _context;
        private readonly Dictionary<string, ID3D11ComputeShader> _shaders = new Dictionary<string, ID3D11ComputeShader>();
        private readonly object _shaderLock = new object();
        private readonly Dictionary<(int, int), ID3D11Texture2D> _stagingPool = new Dictionary<(int, int), ID3D11Texture2D>();
        private static readonly FeatureLevel[] FeatureLevels = {
            FeatureLevel.Level_11_1,
            FeatureLevel.Level_11_0,
        };

        public bool Available { get; private set; }
        public bool UsingWarp { get; private set; }
        public long DedicatedVramBytes { get; private set; }

        public bool Initialize() {
            try {
                SharpGen.Runtime.Result result = Vortice.Direct3D11.D3D11.D3D11CreateDevice(
                    null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, FeatureLevels,
                    out ID3D11Device device, out _, out ID3D11DeviceContext context);
                if (result.Failure) {
                    result = Vortice.Direct3D11.D3D11.D3D11CreateDevice(
                        IntPtr.Zero, DriverType.Warp, DeviceCreationFlags.BgraSupport, FeatureLevels,
                        out device, out _, out context);
                    UsingWarp = true;
                }
                result.CheckError();
                _device = device;
                _context = context;
                Available = true;
                DedicatedVramBytes = QueryDedicatedVramBytes();
                return true;
            } catch (Exception ex) {
                System.Diagnostics.Debug.WriteLine($"[D3D11ComputeContext] init failed: {ex.Message}");
                Available = false;
                return false;
            }
        }

        private long QueryDedicatedVramBytes() {
            try {
                using IDXGIDevice dxgiDevice = _device.QueryInterface<IDXGIDevice>();
                using IDXGIAdapter adapter = dxgiDevice.GetAdapter();
                using IDXGIAdapter1 adapter1 = adapter.QueryInterface<IDXGIAdapter1>();
                return (long)adapter1.Description.DedicatedVideoMemory;
            } catch {
                return 0;
            }
        }

        /// <summary>Adaptive VRAM budget where discrete GPUs use dedicated headroom capped by system RAM and shared or APU memory uses a conservative RAM fraction.</summary>
        public long ComputeAdaptiveBudget() {
            long available = (long)FFXIVLooseTextureCompiler.Export.MemoryHelper.GetAvailablePhysicalMemoryBytes();
            return ComputeVramBudget(DedicatedVramBytes, available);
        }

        /// <summary>Pure budget math testable without real hardware, taking half of dedicated VRAM or a quarter of available RAM whichever is smaller and clamping to 64 MiB through 4 GiB.</summary>
        public static long ComputeVramBudget(long dedicatedVramBytes, long availableRamBytes) {
            long budget;
            if (dedicatedVramBytes > 0) {
                budget = Math.Min(dedicatedVramBytes / 2, availableRamBytes / 4);
            } else {
                budget = availableRamBytes / 4;
            }
            budget = Math.Max(budget, 64L * 1024 * 1024);
            budget = Math.Min(budget, 4L * 1024 * 1024 * 1024);
            return budget;
        }

        internal (ID3D11Texture2D Texture, ID3D11ShaderResourceView Srv, ID3D11UnorderedAccessView Uav) CreateVramResources(byte[] bgraPixels, int width, int height) {
            var desc = new Texture2DDescription {
                Width = width,
                Height = height,
                MipLevels = 1,
                ArraySize = 1,
                Format = Format.B8G8R8A8_UNorm,
                SampleDescription = new SampleDescription(1, 0),
                Usage = ResourceUsage.Default,
                BindFlags = BindFlags.ShaderResource | BindFlags.UnorderedAccess,
                CPUAccessFlags = CpuAccessFlags.None,
            };
            GCHandle handle = GCHandle.Alloc(bgraPixels, GCHandleType.Pinned);
            try {
                ID3D11Texture2D texture = _device.CreateTexture2D(desc, new SubresourceData(handle.AddrOfPinnedObject(), width * 4));
                ID3D11ShaderResourceView srv = _device.CreateShaderResourceView(texture);
                ID3D11UnorderedAccessView uav = _device.CreateUnorderedAccessView(texture);
                return (texture, srv, uav);
            } finally {
                handle.Free();
            }
        }

        internal (ID3D11Texture2D Texture, ID3D11ShaderResourceView Srv) CreateMapResources(byte[] pixels, int width, int height) {
            var desc = new Texture2DDescription {
                Width = width,
                Height = height,
                MipLevels = 1,
                ArraySize = 1,
                Format = Format.R16G16B16A16_UNorm,
                SampleDescription = new SampleDescription(1, 0),
                Usage = ResourceUsage.Default,
                BindFlags = BindFlags.ShaderResource,
                CPUAccessFlags = CpuAccessFlags.None,
            };
            GCHandle handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try {
                ID3D11Texture2D texture = _device.CreateTexture2D(desc, new SubresourceData(handle.AddrOfPinnedObject(), width * 8));
                ID3D11ShaderResourceView srv = _device.CreateShaderResourceView(texture);
                return (texture, srv);
            } finally {
                handle.Free();
            }
        }

        private ID3D11ComputeShader GetComputeShader(string source, string entry) {
            lock (_shaderLock) {
                if (_shaders.TryGetValue(entry, out ID3D11ComputeShader cached)) return cached;
                ReadOnlyMemory<byte> blob = Vortice.D3DCompiler.Compiler.Compile(source, entry, entry + ".hlsl", "cs_5_0");
                ID3D11ComputeShader shader = _device.CreateComputeShader(blob.Span);
                _shaders[entry] = shader;
                return shader;
            }
        }

        /// <summary>Compiles every known compute shader so the first dispatch does not pay for JIT.</summary>
        public void WarmShaders() {
            GetComputeShader(D3D11ShaderSources.LayerImages, "CSLayerImages");
            GetComputeShader(D3D11ShaderSources.MergePingPongTinted, "CMergePingPong");
            GetComputeShader(D3D11ShaderSources.Clear, "CClear");
            GetComputeShader(D3D11ShaderSources.BoostAboveThreshold, "CBoostAboveThreshold");
            GetComputeShader(D3D11ShaderSources.UvTransferWarp, "CUvTransferWarp");
            GetComputeShader(D3D11ShaderSources.UvTransferHeal, "CUvTransferHeal");
            GetComputeShader(D3D11ShaderSources.UvTransferDilate, "CUvTransferDilate");
            GetComputeShader(D3D11ShaderSources.MergeAlphaToRGB, "CMergeAlphaToRGB");
            GetComputeShader(D3D11ShaderSources.NormalMap, "CNormalMap");
            GetComputeShader(D3D11ShaderSources.Invert, "CInvert");
            GetComputeShader(D3D11ShaderSources.ExtractAlpha, "CExtractAlpha");
            GetComputeShader(D3D11ShaderSources.ExtractRed, "CExtractRed");
            GetComputeShader(D3D11ShaderSources.ExtractGreen, "CExtractGreen");
            GetComputeShader(D3D11ShaderSources.ExtractBlue, "CExtractBlue");
            GetComputeShader(D3D11ShaderSources.ExtractRGB, "CExtractRGB");
            GetComputeShader(D3D11ShaderSources.GrayscaleToAlpha, "CGrayscaleToAlpha");
            GetComputeShader(D3D11ShaderSources.SanitizeArtifacts, "CSanitizeArtifacts");
            GetComputeShader(D3D11ShaderSources.CalculateBase, "CCalculateBase");
            GetComputeShader(D3D11ShaderSources.CalculateMulti, "CCalculateMulti");
            GetComputeShader(D3D11ShaderSources.CalculateEyeMulti, "CCalculateEyeMulti");
            GetComputeShader(D3D11ShaderSources.TransplantData, "CTransplantData");
            GetComputeShader(D3D11ShaderSources.SeperateByDifference, "CSeperateByDifference");
        }

        /// <summary>Composites the top texture over the bottom texture into the output texture.</summary>
        public void DispatchLayerImages(VramTexture bottom, VramTexture top, VramTexture output, int srcWidth, int srcHeight) {
            ID3D11ComputeShader shader = GetComputeShader(D3D11ShaderSources.LayerImages, "CSLayerImages");
            var dims = new LayerDims {
                DestWidth = (uint)output.Width,
                DestHeight = (uint)output.Height,
                SrcWidth = (uint)srcWidth,
                SrcHeight = (uint)srcHeight,
            };
            using ID3D11Buffer cb = _device.CreateBuffer(new BufferDescription {
                ByteWidth = Marshal.SizeOf<LayerDims>(),
                Usage = ResourceUsage.Default,
                BindFlags = BindFlags.ConstantBuffer,
            });
            _context.UpdateSubresource(dims, cb);

            _context.CSSetShader(shader);
            _context.CSSetConstantBuffer(0, cb);
            _context.CSSetShaderResource(0, bottom.Srv);
            _context.CSSetShaderResource(1, top.Srv);
            _context.CSSetUnorderedAccessView(0, output.Uav);
            int groupsX = (output.Width + 15) / 16;
            int groupsY = (output.Height + 15) / 16;
            _context.Dispatch(groupsX, groupsY, 1);
            _context.CSSetUnorderedAccessView(0, (ID3D11UnorderedAccessView)null);
            _context.CSSetShaderResource(0, (ID3D11ShaderResourceView)null);
            _context.CSSetShaderResource(1, (ID3D11ShaderResourceView)null);
            _context.CSSetShader(null);
        }

        /// <summary>Composites the top texture over the bottom working texture into the output working texture, with per-layer tint and blend mode.</summary>
        public void DispatchMerge(VramTexture bottom, VramTexture top, VramTexture output, int srcWidth, int srcHeight, Vector4 tint, int blendMode) {
            ID3D11ComputeShader shader = GetComputeShader(D3D11ShaderSources.MergePingPongTinted, "CMergePingPong");
            var dims = new MergeDims {
                DestWidth = (uint)output.Width,
                DestHeight = (uint)output.Height,
                SrcWidth = (uint)srcWidth,
                SrcHeight = (uint)srcHeight,
                Tint = tint,
                BlendMode = blendMode,
            };
            using ID3D11Buffer cb = _device.CreateBuffer(new BufferDescription {
                ByteWidth = Marshal.SizeOf<MergeDims>(),
                Usage = ResourceUsage.Default,
                BindFlags = BindFlags.ConstantBuffer,
            });
            _context.UpdateSubresource(dims, cb);
            _context.CSSetShader(shader);
            _context.CSSetConstantBuffer(0, cb);
            _context.CSSetShaderResource(0, bottom.Srv);
            _context.CSSetShaderResource(1, top.Srv);
            _context.CSSetUnorderedAccessView(0, output.Uav);
            _context.Dispatch((output.Width + 15) / 16, (output.Height + 15) / 16, 1);
            _context.CSSetUnorderedAccessView(0, (ID3D11UnorderedAccessView)null);
            _context.CSSetShaderResource(0, (ID3D11ShaderResourceView)null);
            _context.CSSetShaderResource(1, (ID3D11ShaderResourceView)null);
            _context.CSSetShader(null);
        }

        /// <summary>Zeroes a working texture so the first ping-pong merge starts from transparency.</summary>
        public void DispatchClear(VramTexture target) {
            ID3D11ComputeShader shader = GetComputeShader(D3D11ShaderSources.Clear, "CClear");
            _context.CSSetShader(shader);
            _context.CSSetUnorderedAccessView(0, target.Uav);
            _context.Dispatch((target.Width + 15) / 16, (target.Height + 15) / 16, 1);
            _context.CSSetUnorderedAccessView(0, (ID3D11UnorderedAccessView)null);
            _context.CSSetShader(null);
        }

        /// <summary>Dispatches a single-input, single-output per-pixel shader such as Invert or ExtractAlpha.</summary>
        public void DispatchSimple(string shaderSource, string entry, VramTexture input, VramTexture output) {
            ID3D11ComputeShader shader = GetComputeShader(shaderSource, entry);
            _context.CSSetShader(shader);
            _context.CSSetShaderResource(0, input.Srv);
            _context.CSSetUnorderedAccessView(0, output.Uav);
            _context.Dispatch((output.Width + 15) / 16, (output.Height + 15) / 16, 1);
            _context.CSSetUnorderedAccessView(0, (ID3D11UnorderedAccessView)null);
            _context.CSSetShaderResource(0, (ID3D11ShaderResourceView)null);
            _context.CSSetShader(null);
        }

        /// <summary>Dispatches BoostAboveThreshold with the threshold packed in a constant buffer.</summary>
        public void DispatchBoost(VramTexture input, VramTexture output, float threshold) {
            ID3D11ComputeShader shader = GetComputeShader(D3D11ShaderSources.BoostAboveThreshold, "CBoostAboveThreshold");
            var ps = new BoostParams { Threshold = threshold };
            using ID3D11Buffer cb = _device.CreateBuffer(new BufferDescription {
                ByteWidth = Marshal.SizeOf<BoostParams>(),
                Usage = ResourceUsage.Default,
                BindFlags = BindFlags.ConstantBuffer,
            });
            _context.UpdateSubresource(ps, cb);
            _context.CSSetShader(shader);
            _context.CSSetConstantBuffer(0, cb);
            _context.CSSetShaderResource(0, input.Srv);
            _context.CSSetUnorderedAccessView(0, output.Uav);
            _context.Dispatch((output.Width + 15) / 16, (output.Height + 15) / 16, 1);
            _context.CSSetUnorderedAccessView(0, (ID3D11UnorderedAccessView)null);
            _context.CSSetShaderResource(0, (ID3D11ShaderResourceView)null);
            _context.CSSetShader(null);
        }

        /// <summary>Warps the source through the coordinate map into the RGB and alpha destinations.</summary>
        public void DispatchUvWarp(VramTexture source, VramTexture map, VramTexture destRgb, VramTexture destAlpha, int srcWidth, int srcHeight, bool useBilinear) {
            ID3D11ComputeShader shader = GetComputeShader(D3D11ShaderSources.UvTransferWarp, "CUvTransferWarp");
            var ps = new UvWarpParams { SourceWidth = srcWidth, SourceHeight = srcHeight, UseBilinear = useBilinear ? 1 : 0 };
            using ID3D11Buffer cb = _device.CreateBuffer(new BufferDescription {
                ByteWidth = Marshal.SizeOf<UvWarpParams>(),
                Usage = ResourceUsage.Default,
                BindFlags = BindFlags.ConstantBuffer,
            });
            _context.UpdateSubresource(ps, cb);
            _context.CSSetShader(shader);
            _context.CSSetConstantBuffer(0, cb);
            _context.CSSetShaderResource(0, source.Srv);
            _context.CSSetShaderResource(1, map.Srv);
            _context.CSSetUnorderedAccessView(0, destRgb.Uav);
            _context.CSSetUnorderedAccessView(1, destAlpha.Uav);
            _context.Dispatch((destRgb.Width + 15) / 16, (destRgb.Height + 15) / 16, 1);
            _context.CSSetUnorderedAccessView(1, (ID3D11UnorderedAccessView)null);
            _context.CSSetUnorderedAccessView(0, (ID3D11UnorderedAccessView)null);
            _context.CSSetShaderResource(1, (ID3D11ShaderResourceView)null);
            _context.CSSetShaderResource(0, (ID3D11ShaderResourceView)null);
            _context.CSSetShader(null);
        }

        /// <summary>Carves seam pixels out of the warped destinations where the map jumps or touches empty space.</summary>
        public void DispatchUvHeal(VramTexture map, VramTexture destRgb, VramTexture destAlpha, int srcWidth, int srcHeight) {
            ID3D11ComputeShader shader = GetComputeShader(D3D11ShaderSources.UvTransferHeal, "CUvTransferHeal");
            var ps = new UvHealParams {
                SourceWidth = srcWidth,
                SourceHeight = srcHeight,
                DestWidth = destRgb.Width,
                DestHeight = destRgb.Height,
            };
            using ID3D11Buffer cb = _device.CreateBuffer(new BufferDescription {
                ByteWidth = Marshal.SizeOf<UvHealParams>(),
                Usage = ResourceUsage.Default,
                BindFlags = BindFlags.ConstantBuffer,
            });
            _context.UpdateSubresource(ps, cb);
            _context.CSSetShader(shader);
            _context.CSSetConstantBuffer(0, cb);
            _context.CSSetShaderResource(0, map.Srv);
            _context.CSSetUnorderedAccessView(0, destRgb.Uav);
            _context.CSSetUnorderedAccessView(1, destAlpha.Uav);
            _context.Dispatch((destRgb.Width + 15) / 16, (destRgb.Height + 15) / 16, 1);
            _context.CSSetUnorderedAccessView(1, (ID3D11UnorderedAccessView)null);
            _context.CSSetUnorderedAccessView(0, (ID3D11UnorderedAccessView)null);
            _context.CSSetShaderResource(0, (ID3D11ShaderResourceView)null);
            _context.CSSetShader(null);
        }

        /// <summary>Runs one dilation iteration copying filled pixels and averaging into empty ones.</summary>
        public void DispatchUvDilate(VramTexture source, VramTexture dest) {
            ID3D11ComputeShader shader = GetComputeShader(D3D11ShaderSources.UvTransferDilate, "CUvTransferDilate");
            _context.CSSetShader(shader);
            _context.CSSetShaderResource(0, source.Srv);
            _context.CSSetUnorderedAccessView(0, dest.Uav);
            _context.Dispatch((source.Width + 15) / 16, (source.Height + 15) / 16, 1);
            _context.CSSetUnorderedAccessView(0, (ID3D11UnorderedAccessView)null);
            _context.CSSetShaderResource(0, (ID3D11ShaderResourceView)null);
            _context.CSSetShader(null);
        }

        /// <summary>Dispatches MergeAlphaToRGB with alpha on t0, rgb on t1, and the result on u0.</summary>
        public void DispatchMergeAlphaToRGB(VramTexture alpha, VramTexture rgb, VramTexture output) {
            ID3D11ComputeShader shader = GetComputeShader(D3D11ShaderSources.MergeAlphaToRGB, "CMergeAlphaToRGB");
            _context.CSSetShader(shader);
            _context.CSSetShaderResource(0, alpha.Srv);
            _context.CSSetShaderResource(1, rgb.Srv);
            _context.CSSetUnorderedAccessView(0, output.Uav);
            _context.Dispatch((output.Width + 15) / 16, (output.Height + 15) / 16, 1);
            _context.CSSetUnorderedAccessView(0, (ID3D11UnorderedAccessView)null);
            _context.CSSetShaderResource(0, (ID3D11ShaderResourceView)null);
            _context.CSSetShaderResource(1, (ID3D11ShaderResourceView)null);
            _context.CSSetShader(null);
        }

        /// <summary>Generates a normal map from the flipped source and unflipped original, with an optional flipped mask.</summary>
        public void DispatchNormalMap(VramTexture flippedSource, VramTexture original, VramTexture mask, VramTexture output, bool hasMask) {
            ID3D11ComputeShader shader = GetComputeShader(D3D11ShaderSources.NormalMap, "CNormalMap");
            var ps = new NormalParams { HasMask = hasMask ? 1u : 0u };
            using ID3D11Buffer cb = _device.CreateBuffer(new BufferDescription {
                ByteWidth = Marshal.SizeOf<NormalParams>(),
                Usage = ResourceUsage.Default,
                BindFlags = BindFlags.ConstantBuffer,
            });
            _context.UpdateSubresource(ps, cb);
            _context.CSSetShader(shader);
            _context.CSSetConstantBuffer(0, cb);
            _context.CSSetShaderResource(0, flippedSource.Srv);
            _context.CSSetShaderResource(1, original.Srv);
            _context.CSSetShaderResource(2, mask.Srv);
            _context.CSSetUnorderedAccessView(0, output.Uav);
            _context.Dispatch((output.Width + 15) / 16, (output.Height + 15) / 16, 1);
            _context.CSSetUnorderedAccessView(0, (ID3D11UnorderedAccessView)null);
            _context.CSSetShaderResource(0, (ID3D11ShaderResourceView)null);
            _context.CSSetShaderResource(1, (ID3D11ShaderResourceView)null);
            _context.CSSetShaderResource(2, (ID3D11ShaderResourceView)null);
            _context.CSSetShader(null);
        }

        /// <summary>Dispatches a two-input, one-output per-pixel shader such as the MapWriting ops.</summary>
        public void DispatchTwoInput(string shaderSource, string entry, VramTexture file, VramTexture glow, VramTexture output) {
            ID3D11ComputeShader shader = GetComputeShader(shaderSource, entry);
            _context.CSSetShader(shader);
            _context.CSSetShaderResource(0, file.Srv);
            _context.CSSetShaderResource(1, glow.Srv);
            _context.CSSetUnorderedAccessView(0, output.Uav);
            _context.Dispatch((output.Width + 15) / 16, (output.Height + 15) / 16, 1);
            _context.CSSetUnorderedAccessView(0, (ID3D11UnorderedAccessView)null);
            _context.CSSetShaderResource(0, (ID3D11ShaderResourceView)null);
            _context.CSSetShaderResource(1, (ID3D11ShaderResourceView)null);
            _context.CSSetShader(null);
        }

        /// <summary>Copies a VRAM texture back to system memory as BGRA bytes.</summary>
        public byte[] Readback(VramTexture texture) {
            ID3D11Texture2D staging;
            var stagingKey = (texture.Width, texture.Height);
            lock (_stagingPool) {
                if (!_stagingPool.TryGetValue(stagingKey, out staging)) {
                    staging = _device.CreateTexture2D(new Texture2DDescription {
                        Width = texture.Width,
                        Height = texture.Height,
                        MipLevels = 1,
                        ArraySize = 1,
                        Format = Format.B8G8R8A8_UNorm,
                        SampleDescription = new SampleDescription(1, 0),
                        Usage = ResourceUsage.Staging,
                        BindFlags = BindFlags.None,
                        CPUAccessFlags = CpuAccessFlags.Read,
                    });
                    _stagingPool[stagingKey] = staging;
                }
            }
            _context.CopyResource(staging, texture.Texture);
            MappedSubresource mapped = _context.Map(staging, 0, MapMode.Read);
            try {
                byte[] result = new byte[texture.Width * texture.Height * 4];
                int rowBytes = texture.Width * 4;
                IntPtr source = mapped.DataPointer;
                for (int y = 0; y < texture.Height; y++) {
                    IntPtr rowPtr = source + y * mapped.RowPitch;
                    Marshal.Copy(rowPtr, result, y * rowBytes, rowBytes);
                }
                return result;
            } finally {
                _context.Unmap(staging, 0);
            }
        }

        public void Dispose() {
            lock (_shaderLock) {
                foreach (var shader in _shaders.Values) shader.Dispose();
                _shaders.Clear();
            }
            lock (_stagingPool) {
                foreach (var staging in _stagingPool.Values) staging?.Dispose();
                _stagingPool.Clear();
            }
            _context?.Dispose();
            _device?.Dispose();
            Available = false;
        }
    }

    /// <summary>
    /// Uploads upcoming textures into the VRAM cache ahead of dispatch so the compute path runs as cache hits
    /// and the GPU is never left waiting on an upload.
    /// </summary>
    public sealed class PrefetchScheduler {
        private readonly VramTextureCache _cache;
        private readonly List<(string Key, byte[] Pixels, int Width, int Height)> _lookahead = new List<(string, byte[], int, int)>();

        public long PrefetchUploads { get; private set; }
        public long DispatchMisses { get; private set; }

        public PrefetchScheduler(VramTextureCache cache) {
            _cache = cache;
        }

        public void Schedule(string key, byte[] pixels, int width, int height) {
            _lookahead.Add((key, pixels, width, height));
        }

        public int PrefetchAhead(int depth) {
            int uploaded = 0;
            int limit = Math.Min(depth, _lookahead.Count);
            for (int i = 0; i < limit; i++) {
                var (key, pixels, width, height) = _lookahead[i];
                if (!_cache.IsResident(key)) {
                    _cache.GetOrUpload(key, pixels, width, height);
                    uploaded++;
                    PrefetchUploads++;
                }
            }
            return uploaded;
        }

        public VramTexture ResolveForDispatch(string key, byte[] pixels, int width, int height) {
            bool resident = _cache.IsResident(key);
            VramTexture texture = _cache.GetOrUpload(key, pixels, width, height);
            if (!resident) DispatchMisses++;
            return texture;
        }

        public void Release(string key) {
            _lookahead.RemoveAll(item => item.Key == key);
        }

        public void ResetStats() {
            PrefetchUploads = 0;
            DispatchMisses = 0;
        }
    }

    /// <summary>
    /// Live entry point that routes a two-layer composite through D3D11, with a flag so the legacy path stays the default.
    /// </summary>
    public static class D3D11Backend {
        private static D3D11ComputeContext _context;
        private static VramTextureCache _layerCache;
        private static readonly object _lock = new object();
        // Mirrors the ComputeSharp GPU lock so concurrent workers never share the immediate context.
        private static readonly object _gpuLock = new object();

        private sealed class MergeSurfaces {
            public VramTexture Ping;
            public VramTexture Pong;
            public bool Pooled;
            public bool InUse;
        }

        private sealed class TransferSurfaces {
            public VramTexture DestRgb;
            public VramTexture DestAlpha;
            public VramTexture PingRgb;
            public VramTexture PingAlpha;
            public bool Pooled;
            public bool InUse;
        }

        private static readonly Dictionary<(int, int), MergeSurfaces> _mergePool = new Dictionary<(int, int), MergeSurfaces>();
        private static readonly Dictionary<(int, int), TransferSurfaces> _transferPool = new Dictionary<(int, int), TransferSurfaces>();
        private static readonly object _poolLock = new object();

        // Set by Shutdown so a background PreWarm task or an in-flight bake cannot resurrect the
        // device after the plugin disposed it (Vortice wrappers have no finalizers, so a
        // resurrected device would strand its COM references until process exit).
        // Rearmed by PreWarm()/Enabled when a live session starts again.
        private static volatile bool _shutDown;

        /// <summary>Releases every static D3D11 resource so a plugin reload does not leak VRAM.</summary>
        public static void Shutdown() {
            lock (_lock) {
                _shutDown = true;
                ClearPools();
                lock (_uvMapLock) {
                    foreach (VramTexture map in _uvMapCache.Values) map?.Dispose();
                    _uvMapCache.Clear();
                    _uvMapPinned.Clear();
                }
                _layerCache?.Dispose();
                _layerCache = null;
                _context?.Dispose();
                _context = null;
            }
        }

        /// <summary>Disposes every pooled working surface so the next call allocates fresh ones.</summary>
        public static void ClearPools() {
            lock (_poolLock) {
                foreach (MergeSurfaces s in _mergePool.Values) {
                    s.Ping?.Dispose();
                    s.Pong?.Dispose();
                }
                _mergePool.Clear();
                foreach (TransferSurfaces s in _transferPool.Values) {
                    s.DestRgb?.Dispose();
                    s.DestAlpha?.Dispose();
                    s.PingRgb?.Dispose();
                    s.PingAlpha?.Dispose();
                }
                _transferPool.Clear();
            }
        }

        private static bool _enabled;
        /// <summary>When true, ImageManipulation.LayerImages tries the D3D11 path first and falls back to legacy on any failure.</summary>
        public static bool Enabled {
            get => _enabled;
            set {
                _enabled = value;
                // Enabling marks a live session (plugin init or user toggle), so re-arm
                // initialization in case a previous shutdown disarmed the backend.
                if (value) _shutDown = false;
            }
        }

        /// <summary>The layer VRAM cache that keeps decoded textures resident across merges.</summary>
        public static VramTextureCache LayerCache => _layerCache;

        public static bool EnsureInitialized() {
            if (_shutDown) return false;
            if (_context != null && _context.Available) return true;
            lock (_lock) {
                if (_shutDown) return false;
                _layerCache?.Dispose();
                _layerCache = null;
                _context?.Dispose();
                _context = new D3D11ComputeContext();
                if (!_context.Initialize()) return false;
                _layerCache = new VramTextureCache(_context);
                return true;
            }
        }

        /// <summary>Initializes the device and compiles shaders on a background thread so the first compile does not pay for it.</summary>
        public static void PreWarm() {
            // A fresh plugin instance is starting; re-arm initialization after any previous shutdown.
            _shutDown = false;
            System.Threading.Tasks.Task.Run(() => {
                try {
                    if (!EnsureInitialized()) return;
                    _context.WarmShaders();
                } catch {
                    // Lazy init still covers any pre-warm failure.
                }
            });
        }

        /// <summary>Composites top over bottom through D3D11, returning null when the backend is unavailable.</summary>
        public static Bitmap LayerImages(Bitmap bottom, Bitmap top) {
            if (!EnsureInitialized()) return null;
            int destW = bottom.Width, destH = bottom.Height;
            int srcW = top.Width, srcH = top.Height;
            byte[] bottomPix = ToBgra(bottom);
            byte[] topPix = ToBgra(top);

            VramTexture bTex = null, tTex = null, oTex = null;
            try {
                var (bt, bs, bu) = _context.CreateVramResources(bottomPix, destW, destH);
                bTex = new VramTexture("bottom", bt, bs, bu, destW, destH);
                var (tt, ts, tu) = _context.CreateVramResources(topPix, srcW, srcH);
                tTex = new VramTexture("top", tt, ts, tu, srcW, srcH);
                var (ot, osv, ou) = _context.CreateVramResources(new byte[destW * destH * 4], destW, destH);
                oTex = new VramTexture("output", ot, osv, ou, destW, destH);

                byte[] result;
                lock (_gpuLock) {
                    _context.DispatchLayerImages(bTex, tTex, oTex, srcW, srcH);
                    result = _context.Readback(oTex);
                }
                return BgraToBitmap(result, destW, destH);
            } finally {
                bTex?.Dispose();
                tTex?.Dispose();
                oTex?.Dispose();
            }
        }

        /// <summary>
        /// Composites already-resolved layer paths through the D3D11 ping-pong merge, returning null when unavailable so the caller falls back.
        /// </summary>
        public static Bitmap MergeMultipleImages(List<string> paths, int width, int height, List<Vector4> tints, List<int> blendModes) {
            if (!EnsureInitialized()) return null;
            if (width <= 0 || height <= 0 || paths == null || paths.Count == 0) return null;

            MergeSurfaces surfaces = null;
            // A layer texture created outside the VRAM cache (memory:\ paths have no cache key)
            // is owned by this merge and must be released once the dispatch that binds it completes.
            VramTexture ownedTopTex = null;
            var pinnedKeys = new List<string>();
            int releasesDone = 0;
            var mergeSw = System.Diagnostics.Stopwatch.StartNew();
            long decodeMs = 0;
            long uploadMs = 0;
            long dispatchMs = 0;
            var phaseSw = System.Diagnostics.Stopwatch.StartNew();
            try {
                lock (_poolLock) {
                    var key = (width, height);
                    if (_mergePool.TryGetValue(key, out MergeSurfaces pooled) && !pooled.InUse) {
                        pooled.InUse = true;
                        surfaces = pooled;
                    } else {
                        surfaces = new MergeSurfaces();
                        var (pt, ps, pu) = _context.CreateVramResources(new byte[width * height * 4], width, height);
                        surfaces.Ping = new VramTexture("ping", pt, ps, pu, width, height);
                        var (qt, qs, qu) = _context.CreateVramResources(new byte[width * height * 4], width, height);
                        surfaces.Pong = new VramTexture("pong", qt, qs, qu, width, height);
                        if (!_mergePool.ContainsKey(key)) {
                            surfaces.Pooled = true;
                            _mergePool[key] = surfaces;
                        } else {
                            surfaces.InUse = true;
                        }
                    }
                }
                VramTexture ping = surfaces.Ping;
                VramTexture pong = surfaces.Pong;

                lock (_gpuLock) {
                    _context.DispatchClear(ping);
                }

                // Phase one pins cacheable layers, resolves hits, and collects misses.
                var cacheKeys = new string[paths.Count];
                var hitTex = new VramTexture[paths.Count];
                var missIndexes = new List<int>();
                for (int i = 0; i < paths.Count; i++) {
                    string path = paths[i];
                    if (string.IsNullOrEmpty(path)) continue;
                    string cacheKey = BuildLayerCacheKey(path);
                    cacheKeys[i] = cacheKey;
                    if (cacheKey != null && _layerCache != null) {
                        // Pinning up front keeps a hit texture and the upload slot resident through the decode window.
                        _layerCache.Pin(cacheKey);
                        pinnedKeys.Add(cacheKey);
                        VramTexture peeked = _layerCache.Peek(cacheKey);
                        if (peeked != null) hitTex[i] = peeked;
                        else missIndexes.Add(i);
                    } else {
                        missIndexes.Add(i);
                    }
                }

                // Phase one continues by decoding the distinct missed layers in parallel.
                var uniqueMisses = new List<string>();
                var seenMiss = new HashSet<string>();
                var missUseCache = new Dictionary<string, bool>();
                foreach (int mi in missIndexes) {
                    string p = paths[mi];
                    missUseCache[p] = cacheKeys[mi] != null && DecodeCache.Enabled;
                    if (seenMiss.Add(p)) uniqueMisses.Add(p);
                }
                var decoded = new ConcurrentDictionary<string, (byte[] Pix, int Width, int Height, bool Skip)>();
                int decodeParallelism = 1;
                phaseSw.Restart();
                if (uniqueMisses.Count == 1) {
                    decoded[uniqueMisses[0]] = DecodeMergeLayer(uniqueMisses[0], missUseCache[uniqueMisses[0]]);
                } else if (uniqueMisses.Count > 1) {
                    Exception firstDecodeError = null;
                    var errorLock = new object();
                    int parallelism = Math.Max(1, Math.Min(uniqueMisses.Count, FFXIVLooseTextureCompiler.Export.MemoryHelper.GetMaxSafeThreadsBasedOnRAM()));
                    decodeParallelism = parallelism;
                    // The decode cache gates per path so distinct layers decode concurrently.
                    System.Threading.Tasks.Parallel.ForEach(uniqueMisses,
                        new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = parallelism },
                        p => {
                            try {
                                decoded[p] = DecodeMergeLayer(p, missUseCache[p]);
                            } catch (Exception ex) {
                                lock (errorLock) {
                                    if (firstDecodeError == null) firstDecodeError = ex;
                                }
                            }
                        });
                    if (firstDecodeError != null) throw firstDecodeError;
                }
                phaseSw.Stop();
                decodeMs = phaseSw.ElapsedMilliseconds;

                // Phase two uploads and dispatches sequentially so the ping-pong order is unchanged.
                bool bottomIsPing = true;
                VramTexture result = null;
                for (int i = 0; i < paths.Count; i++) {
                    string path = paths[i];
                    if (string.IsNullOrEmpty(path)) continue;

                    string cacheKey = cacheKeys[i];
                    if (cacheKey != null && _layerCache != null) {
                        // Re-pin per iteration so a duplicate layer stays protected after an earlier unpin.
                        _layerCache.Pin(cacheKey);
                    }
                    VramTexture topTex = hitTex[i];
                    int layerWidth = 0;
                    int layerHeight = 0;
                    if (topTex == null) {
                        var d = decoded[path];
                        if (d.Skip) {
                            if (cacheKey != null && _layerCache != null) {
                                _layerCache.Unpin(cacheKey);
                                releasesDone++;
                            }
                            continue;
                        }
                        byte[] pix = d.Pix;
                        layerWidth = d.Width;
                        layerHeight = d.Height;
                        phaseSw.Restart();
                        if (cacheKey != null && _layerCache != null) {
                            topTex = _layerCache.GetOrUpload(cacheKey, pix, layerWidth, layerHeight);
                        } else {
                            // No cache key (memory:\ layers, missing files): this texture is owned by the merge, not the cache.
                            var (tex, srv, uav) = _context.CreateVramResources(pix, layerWidth, layerHeight);
                            ownedTopTex = new VramTexture(path, tex, srv, uav, layerWidth, layerHeight);
                            topTex = ownedTopTex;
                        }
                        phaseSw.Stop();
                        uploadMs += phaseSw.ElapsedMilliseconds;
                    } else {
                        layerWidth = topTex.Width;
                        layerHeight = topTex.Height;
                    }

                    Vector4 tint = tints != null && i < tints.Count ? tints[i] : Vector4.One;
                    int blend = blendModes != null && i < blendModes.Count ? blendModes[i] : 0;
                    VramTexture bottomTex = bottomIsPing ? ping : pong;
                    VramTexture outputTex = bottomIsPing ? pong : ping;
                    phaseSw.Restart();
                    lock (_gpuLock) {
                        _context.DispatchMerge(bottomTex, topTex, outputTex, layerWidth, layerHeight, tint, blend);
                    }
                    phaseSw.Stop();
                    dispatchMs += phaseSw.ElapsedMilliseconds;
                    // The merge-owned texture has served its dispatch; release it so repeated merges of
                    // memory:\ layers do not accumulate VRAM.
                    ownedTopTex?.Dispose();
                    ownedTopTex = null;
                    if (cacheKey != null && _layerCache != null) {
                        _layerCache.Unpin(cacheKey);
                        releasesDone++;
                    }
                    result = outputTex;
                    bottomIsPing = !bottomIsPing;
                }

                if (result == null) return null;
                byte[] finalBytes;
                phaseSw.Restart();
                lock (_gpuLock) {
                    finalBytes = _context.Readback(result);
                }
                phaseSw.Stop();
                long readbackMs = phaseSw.ElapsedMilliseconds;
                mergeSw.Stop();
                PerfLog.Line($"d3d11 merge {width}x{height} paths={paths.Count} {mergeSw.ElapsedMilliseconds}ms decode={decodeMs}ms({uniqueMisses.Count} tasks par={decodeParallelism}) upload={uploadMs}ms dispatch={dispatchMs}ms readback={readbackMs}ms layerHits={_layerCache?.HitCount ?? 0} layerMisses={_layerCache?.MissCount ?? 0}");
                return BgraToBitmap(finalBytes, width, height);
            } finally {
                // Covers exceptions raised between texture creation and the post-dispatch release.
                ownedTopTex?.Dispose();
                if (surfaces != null) {
                    lock (_poolLock) {
                        if (surfaces.Pooled) {
                            surfaces.InUse = false;
                        } else {
                            surfaces.Ping?.Dispose();
                            surfaces.Pong?.Dispose();
                        }
                    }
                }
                // Release any pins whose dispatch never ran because of an exception.
                while (releasesDone < pinnedKeys.Count) {
                    _layerCache?.Unpin(pinnedKeys[releasesDone]);
                    releasesDone++;
                }
            }
        }

        // Decodes one merge layer with the same cache-first then GDI fallback as the sequential path.
        private static (byte[] Pix, int Width, int Height, bool Skip) DecodeMergeLayer(string path, bool useDecodeCache) {
            // memory:\ entries already store decoded BGRA so the upload binds them with no bitmap round trip.
            if (path.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase)
                && TexIO.VirtualFileSystem.TryGetValue(path, out TexIO.MemoryFile memFile)
                && memFile.Width > 0 && memFile.Height > 0
                && memFile.Data != null && memFile.Data.Length == memFile.Width * memFile.Height * 4) {
                return (memFile.Data, memFile.Width, memFile.Height, false);
            }
            byte[] pix = null;
            int layerWidth = 0;
            int layerHeight = 0;
            if (useDecodeCache) {
                var (cachedWidth, cachedHeight, cachedPixels) = DecodeCache.GetOrDecode(path, () => ComputeSharpLayering.DecodeFileBytes(path));
                pix = cachedPixels;
                layerWidth = cachedWidth;
                layerHeight = cachedHeight;
            }
            if (pix == null || layerWidth <= 0 || layerHeight <= 0) {
                using (Bitmap bmp = TexIO.ResolveBitmap(path)) {
                    if (bmp == null) return (null, 0, 0, true);
                    pix = ToBgra(bmp);
                    layerWidth = bmp.Width;
                    layerHeight = bmp.Height;
                }
            }
            return (pix, layerWidth, layerHeight, false);
        }

        private static string BuildLayerCacheKey(string path) {
            if (path.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase)) return null;
            try {
                System.IO.FileInfo info = new System.IO.FileInfo(path);
                if (!info.Exists) return null;
                return path + "|" + info.LastWriteTimeUtc.Ticks + "|" + info.Length;
            } catch {
                return null;
            }
        }

        private static byte[] ToBgra(Bitmap bmp) {
            if (bmp.PixelFormat == PixelFormat.Format32bppArgb) {
                using (LockBitmap lb = new LockBitmap(bmp)) {
                    return (byte[])lb.Pixels.Clone();
                }
            }
            using (Bitmap converted = new Bitmap(bmp.Width, bmp.Height, PixelFormat.Format32bppArgb)) {
                using (Graphics g = Graphics.FromImage(converted)) {
                    g.DrawImage(bmp, 0, 0, bmp.Width, bmp.Height);
                }
                using (LockBitmap lb = new LockBitmap(converted)) {
                    return (byte[])lb.Pixels.Clone();
                }
            }
        }

        /// <summary>Inverts RGB and preserves alpha, matching the CPU fallback.</summary>
        public static Bitmap InvertImage(Bitmap file) {
            return SimplePixelOp(D3D11ShaderSources.Invert, "CInvert", file, file.Width, file.Height);
        }

        /// <summary>Copies alpha into RGB and forces opaque, matching the CPU fallback.</summary>
        public static Bitmap ExtractAlpha(Bitmap file) {
            return SimplePixelOp(D3D11ShaderSources.ExtractAlpha, "CExtractAlpha", file, file.Width, file.Height);
        }

        public static Bitmap ExtractRed(Bitmap file) {
            return SimplePixelOp(D3D11ShaderSources.ExtractRed, "CExtractRed", file, file.Width, file.Height);
        }

        public static Bitmap ExtractGreen(Bitmap file) {
            return SimplePixelOp(D3D11ShaderSources.ExtractGreen, "CExtractGreen", file, file.Width, file.Height);
        }

        public static Bitmap ExtractBlue(Bitmap file) {
            return SimplePixelOp(D3D11ShaderSources.ExtractBlue, "CExtractBlue", file, file.Width, file.Height);
        }

        public static Bitmap ExtractRGB(Bitmap file) {
            return SimplePixelOp(D3D11ShaderSources.ExtractRGB, "CExtractRGB", file, file.Width, file.Height);
        }

        public static Bitmap GrayscaleToAlpha(Bitmap file) {
            return SimplePixelOp(D3D11ShaderSources.GrayscaleToAlpha, "CGrayscaleToAlpha", file, file.Width, file.Height);
        }

        public static Bitmap SanitizeArtifacts(Bitmap file) {
            return SimplePixelOp(D3D11ShaderSources.SanitizeArtifacts, "CSanitizeArtifacts", file, file.Width, file.Height);
        }

        /// <summary>Generates a normal map from a height source, reproducing the CPU flip semantics (flip input, compute in flipped space, alpha from the unflipped original, flip result back).</summary>
        public static Bitmap CalculateNormal(Bitmap file, Bitmap normalMask) {
            if (!EnsureInitialized()) return null;
            int w = file.Width, h = file.Height;
            if (w <= 0 || h <= 0) return null;

            byte[] flipped = ToBgra(file);
            FlipHorizontalBgra(flipped, w, h);
            byte[] original = ToBgra(file);

            bool hasMask = normalMask != null;
            byte[] maskBytes;
            if (hasMask) {
                using (Bitmap scaled = new Bitmap(normalMask, w, h)) {
                    maskBytes = ToBgra(scaled);
                }
                FlipHorizontalBgra(maskBytes, w, h);
            } else {
                maskBytes = new byte[w * h * 4];
            }

            VramTexture srcTex = null, origTex = null, maskTex = null, outTex = null;
            try {
                var (st, ss, su) = _context.CreateVramResources(flipped, w, h);
                srcTex = new VramTexture("src", st, ss, su, w, h);
                var (ort, ors, oru) = _context.CreateVramResources(original, w, h);
                origTex = new VramTexture("orig", ort, ors, oru, w, h);
                var (mt, ms, mu) = _context.CreateVramResources(maskBytes, w, h);
                maskTex = new VramTexture("mask", mt, ms, mu, w, h);
                var (xt, xs, xu) = _context.CreateVramResources(new byte[w * h * 4], w, h);
                outTex = new VramTexture("out", xt, xs, xu, w, h);

                byte[] result;
                lock (_gpuLock) {
                    _context.DispatchNormalMap(srcTex, origTex, maskTex, outTex, hasMask);
                    result = _context.Readback(outTex);
                }
                FlipHorizontalBgra(result, w, h);
                return BgraToBitmap(result, w, h);
            } finally {
                srcTex?.Dispose();
                origTex?.Dispose();
                maskTex?.Dispose();
                outTex?.Dispose();
            }
        }

        public static Bitmap CalculateBase(Bitmap file, Bitmap glow) {
            return TwoInputOp(D3D11ShaderSources.CalculateBase, "CCalculateBase", file, glow);
        }

        public static Bitmap CalculateMulti(Bitmap file, Bitmap glow) {
            return TwoInputOp(D3D11ShaderSources.CalculateMulti, "CCalculateMulti", file, glow);
        }

        public static Bitmap CalculateEyeMulti(Bitmap file, Bitmap glow) {
            return TwoInputOp(D3D11ShaderSources.CalculateEyeMulti, "CCalculateEyeMulti", file, glow);
        }

        public static Bitmap TransplantData(Bitmap file, Bitmap glow) {
            return TwoInputOp(D3D11ShaderSources.TransplantData, "CTransplantData", file, glow);
        }

        /// <summary>Flattens each colour channel toward the threshold byte like the CPU path.</summary>
        public static Bitmap BoostAboveThreshold(Bitmap file, int threshold) {
            if (!EnsureInitialized()) return null;
            int w = file.Width, h = file.Height;
            if (w <= 0 || h <= 0) return null;
            byte[] pix = ToBgra(file);
            VramTexture input = null, output = null;
            try {
                var (it, isrv, iuav) = _context.CreateVramResources(pix, w, h);
                input = new VramTexture("in", it, isrv, iuav, w, h);
                var (ot, osrv, ouav) = _context.CreateVramResources(new byte[w * h * 4], w, h);
                output = new VramTexture("out", ot, osrv, ouav, w, h);
                byte[] result;
                lock (_gpuLock) {
                    _context.DispatchBoost(input, output, threshold);
                    result = _context.Readback(output);
                }
                return BgraToBitmap(result, w, h);
            } finally {
                input?.Dispose();
                output?.Dispose();
            }
        }

        /// <summary>Fuses difference, grayscale, alpha boost and colour merge into one dispatch like the ComputeSharp underlay path.</summary>
        public static Bitmap SeperateByDifference(Bitmap tattoo, Bitmap underlay) {
            return TwoInputOp(D3D11ShaderSources.SeperateByDifference, "CSeperateByDifference", tattoo, underlay, ImageManipulation.Resize);
        }

        private static Bitmap TwoInputOp(string shaderSource, string entry, Bitmap file, Bitmap glow, Func<Bitmap, int, int, Bitmap> resizer = null) {
            if (!EnsureInitialized()) return null;
            int w = file.Width, h = file.Height;
            if (w <= 0 || h <= 0 || glow == null) return null;
            byte[] filePix = ToBgra(file);
            byte[] glowPix;
            if (glow.Width == w && glow.Height == h) {
                glowPix = ToBgra(glow);
            } else {
                using (Bitmap scaled = resizer != null ? resizer(glow, w, h) : new Bitmap(glow, w, h)) {
                    glowPix = ToBgra(scaled);
                }
            }
            VramTexture fTex = null, gTex = null, oTex = null;
            try {
                var (ft, fs, fu) = _context.CreateVramResources(filePix, w, h);
                fTex = new VramTexture("file", ft, fs, fu, w, h);
                var (gt, gs, gu) = _context.CreateVramResources(glowPix, w, h);
                gTex = new VramTexture("glow", gt, gs, gu, w, h);
                var (ot, osrv, ou) = _context.CreateVramResources(new byte[w * h * 4], w, h);
                oTex = new VramTexture("out", ot, osrv, ou, w, h);
                byte[] result;
                lock (_gpuLock) {
                    _context.DispatchTwoInput(shaderSource, entry, fTex, gTex, oTex);
                    result = _context.Readback(oTex);
                }
                return BgraToBitmap(result, w, h);
            } finally {
                fTex?.Dispose();
                gTex?.Dispose();
                oTex?.Dispose();
            }
        }

        private static void FlipHorizontalBgra(byte[] bgra, int width, int height) {
            for (int y = 0; y < height; y++) {
                int rowStart = y * width * 4;
                for (int x = 0; x < width / 2; x++) {
                    int a = rowStart + x * 4;
                    int b = rowStart + (width - 1 - x) * 4;
                    for (int c = 0; c < 4; c++) {
                        byte tmp = bgra[a + c];
                        bgra[a + c] = bgra[b + c];
                        bgra[b + c] = tmp;
                    }
                }
            }
        }

        /// <summary>Combines the alpha bitmap's red channel with the rgb bitmap's colour, matching the CPU fallback.</summary>
        public static Bitmap MergeAlphaToRGB(Bitmap alpha, Bitmap rgb) {
            if (!EnsureInitialized()) return null;
            int w = rgb.Width, h = rgb.Height;
            if (w <= 0 || h <= 0 || alpha == null || alpha.Width != w || alpha.Height != h) return null;
            byte[] alphaPix = ToBgra(alpha);
            byte[] rgbPix = ToBgra(rgb);
            VramTexture aTex = null, rTex = null, oTex = null;
            try {
                var (at, asrv, auav) = _context.CreateVramResources(alphaPix, w, h);
                aTex = new VramTexture("alpha", at, asrv, auav, w, h);
                var (rt, rsrv, ruav) = _context.CreateVramResources(rgbPix, w, h);
                rTex = new VramTexture("rgb", rt, rsrv, ruav, w, h);
                var (ot, osrv, ouav) = _context.CreateVramResources(new byte[w * h * 4], w, h);
                oTex = new VramTexture("out", ot, osrv, ouav, w, h);
                byte[] result;
                lock (_gpuLock) {
                    _context.DispatchMergeAlphaToRGB(aTex, rTex, oTex);
                    result = _context.Readback(oTex);
                }
                return BgraToBitmap(result, w, h);
            } finally {
                aTex?.Dispose();
                rTex?.Dispose();
                oTex?.Dispose();
            }
        }

        // Bounded LRU cache for 16-bit UV transfer maps. Maps are R16G16B16A16 (8 bytes/px) while
        // VramTexture.Bytes reports 4 bytes/px, so eviction accounting doubles Bytes. Without a
        // ceiling every distinct map path seen in a session pins VRAM until plugin unload.
        private const long UvMapCacheMaxBytes = 512L * 1024 * 1024;
        private static readonly object _uvMapLock = new object();
        private static readonly Dictionary<string, VramTexture> _uvMapCache = new Dictionary<string, VramTexture>();
        private static readonly HashSet<string> _uvMapPinned = new HashSet<string>();

        private static void PinUvMap(string path) {
            lock (_uvMapLock) _uvMapPinned.Add(path);
        }

        private static void UnpinUvMap(string path) {
            lock (_uvMapLock) _uvMapPinned.Remove(path);
        }

        /// <summary>Evicts least-recently-used, unpinned maps until the cache fits its byte ceiling. Caller holds _uvMapLock.</summary>
        private static void EvictUvMapsLocked() {
            long total = 0;
            foreach (VramTexture map in _uvMapCache.Values) total += map.Bytes * 2;
            if (total <= UvMapCacheMaxBytes) return;
            var ordered = new List<KeyValuePair<string, VramTexture>>(_uvMapCache);
            ordered.Sort((a, b) => a.Value.LastAccessTicks.CompareTo(b.Value.LastAccessTicks));
            foreach (var kvp in ordered) {
                if (total <= UvMapCacheMaxBytes) break;
                if (_uvMapPinned.Contains(kvp.Key)) continue;
                if (_uvMapCache.Remove(kvp.Key)) {
                    total -= kvp.Value.Bytes * 2;
                    kvp.Value.Dispose();
                }
            }
        }

        private static VramTexture GetUvMap(string transferMapPath) {
            lock (_uvMapLock) {
                if (_uvMapCache.TryGetValue(transferMapPath, out VramTexture cached)) {
                    cached.LastAccessTicks = DateTime.UtcNow.Ticks;
                    return cached;
                }
            }
            VramTexture created;
            using (var mapImage = SixLabors.ImageSharp.Image.Load<SixLabors.ImageSharp.PixelFormats.Rgba64>(transferMapPath)) {
                int w = mapImage.Width;
                int h = mapImage.Height;
                byte[] pixels = new byte[w * h * 8];
                mapImage.CopyPixelDataTo(pixels);
                var (tex, srv) = _context.CreateMapResources(pixels, w, h);
                created = new VramTexture(transferMapPath, tex, srv, null, w, h);
            }
            lock (_uvMapLock) {
                if (_uvMapCache.TryGetValue(transferMapPath, out VramTexture existing)) {
                    // Another thread loaded the same map first; keep theirs and drop ours.
                    existing.LastAccessTicks = DateTime.UtcNow.Ticks;
                    created.Dispose();
                    return existing;
                }
                _uvMapCache[transferMapPath] = created;
                created.LastAccessTicks = DateTime.UtcNow.Ticks;
                EvictUvMapsLocked();
                return created;
            }
        }

        private static byte[] TransferCore(byte[] srcPixels, int srcWidth, int srcHeight, VramTexture map, bool useBilinear) {
            int destWidth = map.Width;
            int destHeight = map.Height;
            VramTexture srcTex = null;
            TransferSurfaces surfaces = null;
            try {
                var (st, ss, su) = _context.CreateVramResources(srcPixels, srcWidth, srcHeight);
                srcTex = new VramTexture("src", st, ss, su, srcWidth, srcHeight);
                lock (_poolLock) {
                    var key = (destWidth, destHeight);
                    if (_transferPool.TryGetValue(key, out TransferSurfaces pooled) && !pooled.InUse) {
                        pooled.InUse = true;
                        surfaces = pooled;
                    } else {
                        surfaces = new TransferSurfaces();
                        var (rt, rs, ru) = _context.CreateVramResources(new byte[destWidth * destHeight * 4], destWidth, destHeight);
                        surfaces.DestRgb = new VramTexture("destRgb", rt, rs, ru, destWidth, destHeight);
                        var (at, asrv, auav) = _context.CreateVramResources(new byte[destWidth * destHeight * 4], destWidth, destHeight);
                        surfaces.DestAlpha = new VramTexture("destAlpha", at, asrv, auav, destWidth, destHeight);
                        var (prt, prs, pru) = _context.CreateVramResources(new byte[destWidth * destHeight * 4], destWidth, destHeight);
                        surfaces.PingRgb = new VramTexture("pingRgb", prt, prs, pru, destWidth, destHeight);
                        var (pat, pas, pau) = _context.CreateVramResources(new byte[destWidth * destHeight * 4], destWidth, destHeight);
                        surfaces.PingAlpha = new VramTexture("pingAlpha", pat, pas, pau, destWidth, destHeight);
                        if (!_transferPool.ContainsKey(key)) {
                            surfaces.Pooled = true;
                            _transferPool[key] = surfaces;
                        } else {
                            surfaces.InUse = true;
                        }
                    }
                }
                VramTexture destRgb = surfaces.DestRgb;
                VramTexture destAlpha = surfaces.DestAlpha;
                VramTexture pingRgb = surfaces.PingRgb;
                VramTexture pingAlpha = surfaces.PingAlpha;

                byte[] result;
                lock (_gpuLock) {
                    _context.DispatchUvWarp(srcTex, map, destRgb, destAlpha, srcWidth, srcHeight, useBilinear);
                    _context.DispatchUvHeal(map, destRgb, destAlpha, srcWidth, srcHeight);
                    for (int i = 0; i < UVTransferMap.EdgePadding; i++) {
                        if (i % 2 == 0) {
                            _context.DispatchUvDilate(destRgb, pingRgb);
                            _context.DispatchUvDilate(destAlpha, pingAlpha);
                        } else {
                            _context.DispatchUvDilate(pingRgb, destRgb);
                            _context.DispatchUvDilate(pingAlpha, destAlpha);
                        }
                    }
                    _context.DispatchMergeAlphaToRGB(destAlpha, destRgb, pingRgb);
                    result = _context.Readback(pingRgb);
                }
                return result;
            } finally {
                srcTex?.Dispose();
                if (surfaces != null) {
                    lock (_poolLock) {
                        if (surfaces.Pooled) {
                            surfaces.InUse = false;
                        } else {
                            surfaces.DestRgb?.Dispose();
                            surfaces.DestAlpha?.Dispose();
                            surfaces.PingRgb?.Dispose();
                            surfaces.PingAlpha?.Dispose();
                        }
                    }
                }
            }
        }

        /// <summary>Warps a source texture through a 16-bit coordinate map with seam healing and edge dilation.</summary>
        public static Bitmap ApplyTransferMap(Bitmap sourceTexture, string transferMapPath, bool useBilinear) {
            if (!EnsureInitialized()) return null;
            int w = sourceTexture.Width;
            int h = sourceTexture.Height;
            if (w <= 0 || h <= 0 || string.IsNullOrEmpty(transferMapPath)) return null;
            // Pin so a concurrent GetUvMap eviction cannot dispose the map while TransferCore dispatches with it.
            PinUvMap(transferMapPath);
            try {
                VramTexture map = GetUvMap(transferMapPath);
                byte[] result = TransferCore(ToBgra(sourceTexture), w, h, map, useBilinear);
                return BgraToBitmap(result, map.Width, map.Height);
            } finally {
                UnpinUvMap(transferMapPath);
            }
        }

        /// <summary>Runs the bitmap-free file transfer mirroring the ComputeSharp TransferFile host logic.</summary>
        public static bool TransferFile(string inputPath, string outputPath, string transferMapPath, bool useBilinear = true) {
            if (!EnsureInitialized()) return false;
            var transferSw = System.Diagnostics.Stopwatch.StartNew();
            var loadSw = System.Diagnostics.Stopwatch.StartNew();
            string ext = System.IO.Path.GetExtension(inputPath).ToLowerInvariant();
            if (ext == ".tex" || ext == ".dds" || ext == ".ltct") return false;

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
                var (cachedWidth, cachedHeight, cachedPixels) = DecodeCache.GetOrDecode(inputPath, () => {
                    using (var srcImage = SixLabors.ImageSharp.Image.Load<SixLabors.ImageSharp.PixelFormats.Bgra32>(inputPath)) {
                        int w = srcImage.Width;
                        int h = srcImage.Height;
                        byte[] p = new byte[w * h * 4];
                        srcImage.CopyPixelDataTo(p);
                        return (w, h, p);
                    }
                });
                srcWidth = cachedWidth;
                srcHeight = cachedHeight;
                srcPixels = cachedPixels;
            }

            loadSw.Stop();
            var mapSw = System.Diagnostics.Stopwatch.StartNew();
            var coreSw = System.Diagnostics.Stopwatch.StartNew();
            // Pin so a concurrent GetUvMap eviction cannot dispose the map while TransferCore dispatches with it.
            PinUvMap(transferMapPath);
            int destWidth, destHeight;
            byte[] resultPixels;
            try {
                VramTexture map = GetUvMap(transferMapPath);
                mapSw.Stop();
                destWidth = map.Width;
                destHeight = map.Height;
                resultPixels = TransferCore(srcPixels, srcWidth, srcHeight, map, useBilinear);
                coreSw.Stop();
            } finally {
                UnpinUvMap(transferMapPath);
            }
            var saveSw = System.Diagnostics.Stopwatch.StartNew();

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
            saveSw.Stop();
            transferSw.Stop();
            PerfLog.Line($"transfer {System.IO.Path.GetFileName(inputPath)}: load={loadSw.ElapsedMilliseconds} map={mapSw.ElapsedMilliseconds} core={coreSw.ElapsedMilliseconds} save={saveSw.ElapsedMilliseconds} total={transferSw.ElapsedMilliseconds}ms bilinear={useBilinear}");
            return true;
        }

        private static Bitmap SimplePixelOp(string shaderSource, string entry, Bitmap file, int w, int h) {
            if (!EnsureInitialized()) return null;
            if (w <= 0 || h <= 0) return null;
            byte[] pix = ToBgra(file);
            VramTexture input = null, output = null;
            try {
                var (it, isrv, iuav) = _context.CreateVramResources(pix, w, h);
                input = new VramTexture("in", it, isrv, iuav, w, h);
                var (ot, osrv, ouav) = _context.CreateVramResources(new byte[w * h * 4], w, h);
                output = new VramTexture("out", ot, osrv, ouav, w, h);
                byte[] result;
                lock (_gpuLock) {
                    _context.DispatchSimple(shaderSource, entry, input, output);
                    result = _context.Readback(output);
                }
                return BgraToBitmap(result, w, h);
            } finally {
                input?.Dispose();
                output?.Dispose();
            }
        }

        private static Bitmap BgraToBitmap(byte[] bgra, int w, int h) {
            Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (LockBitmap lb = new LockBitmap(bmp)) {
                Array.Copy(bgra, lb.Pixels, bgra.Length);
            }
            return bmp;
        }
    }
}