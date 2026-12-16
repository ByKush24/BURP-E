// SPDX-License-Identifier: Apache-2.0
using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace ByKush.BURPE
{
    // A report, not a promise of support. Each backend needs its own GPU tests.
    public static class BurpeCapabilities
    {
        public static bool CanRunIndexedDiagnostic(out string reason)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                reason = "No graphics device (do not use -nographics for GPU tests).";
            else if (!SystemInfo.supportsComputeShaders || SystemInfo.graphicsShaderLevel < 45)
                reason = "Compute shaders / shader model 4.5 required.";
            else if (SystemInfo.maxComputeBufferInputsCompute < 2)
                reason = "At least two compute buffer inputs required.";
            else { reason = ""; return true; }
            return false;
        }

        public static string Describe()
        {
            string status = CanRunIndexedDiagnostic(out string reason) ? "eligible for diagnostic" : reason;
            return $"Unity {Application.unityVersion}\n" +
                   $"API: {SystemInfo.graphicsDeviceType}; GPU: {SystemInfo.graphicsDeviceName}\n" +
                   $"Driver: {SystemInfo.graphicsDeviceVersion}; VRAM reported: {SystemInfo.graphicsMemorySize} MiB\n" +
                   $"Compute: {SystemInfo.supportsComputeShaders}; shader level: {SystemInfo.graphicsShaderLevel}; " +
                   $"3D textures: {SystemInfo.supports3DTextures}; max 3D size: {SystemInfo.maxTexture3DSize}\n" +
                   $"R32 uint UAV: {SystemInfo.IsFormatSupported(GraphicsFormat.R32_UInt, GraphicsFormatUsage.LoadStore)}; " +
                   $"RGBA16F UAV: {SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormatUsage.LoadStore)}\n" +
                   $"Max graphics buffer bytes: {SystemInfo.maxGraphicsBufferSize}; Indexed mesh: {status}; " +
                   $"color render targets: {SystemInfo.supportedRenderTargetCount}";
        }

        public static void CheckStructuredBuffer(int count, int stride)
        {
            if (count <= 0 || stride <= 0 || stride % 4 != 0 || stride >= 2048)
                throw new ArgumentOutOfRangeException(nameof(count), "Invalid structured buffer shape.");
            long bytes = checked((long)count * stride);
            if (bytes > SystemInfo.maxGraphicsBufferSize)
                throw new InvalidOperationException($"Buffer request {bytes} exceeds device limit.");
        }
    }
}
