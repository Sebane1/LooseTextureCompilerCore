using System;
using System.Runtime.InteropServices;

namespace Penumbra.LTCImport.Dds;

public static class Direct3D11Helper
{
    [DllImport("d3d11.dll", CallingConvention = CallingConvention.StdCall)]
    private static extern int D3D11CreateDevice(
        IntPtr pAdapter,
        int driverType,
        IntPtr software,
        uint flags,
        IntPtr pFeatureLevels,
        uint featureLevels,
        uint sdkVersion,
        out IntPtr ppDevice,
        out int pFeatureLevel,
        out IntPtr ppImmediateContext);

    private static IntPtr _device = IntPtr.Zero;
    private static IntPtr _context = IntPtr.Zero;
    private static volatile bool _initialized = false;
    private static readonly object _lock = new object();

    public static IntPtr GetDevice()
    {
        if (_initialized) return _device;

        lock (_lock)
        {
            if (_initialized) return _device;

            int hr = D3D11CreateDevice(
                IntPtr.Zero,
                1, // D3D_DRIVER_TYPE_HARDWARE
                IntPtr.Zero,
                0, // flags
                IntPtr.Zero,
                0, // featureLevels array size
                7, // D3D11_SDK_VERSION
                out _device,
                out _,
                out _context);

            if (hr < 0)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to create D3D11 device. HRESULT: {hr:X}");
                _device = IntPtr.Zero;
                _context = IntPtr.Zero;
            }

            _initialized = true;
            return _device;
        }
    }

    /// <summary>
    /// Releases the native device and immediate context COM references. These are raw pointers
    /// with no finalizers, so without this call every plugin unload strands one device for the
    /// life of the process. Call from plugin dispose; callers must not be mid-compression.
    /// </summary>
    public static void Release() {
        lock (_lock) {
            _initialized = false;
            if (_context != IntPtr.Zero) {
                Marshal.Release(_context);
                _context = IntPtr.Zero;
            }
            if (_device != IntPtr.Zero) {
                Marshal.Release(_device);
                _device = IntPtr.Zero;
            }
        }
    }
}
