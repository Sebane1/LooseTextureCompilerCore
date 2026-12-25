using System;
using System.Runtime.InteropServices;

namespace FFXIVLooseTextureCompiler.Export {
    public static class MemoryHelper {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private class MEMORYSTATUSEX {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
            public MEMORYSTATUSEX() {
                this.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        /// <summary>
        /// Returns the available physical memory in bytes.
        /// </summary>
        public static ulong GetAvailablePhysicalMemoryBytes() {
            var stat = new MEMORYSTATUSEX();
            if (GlobalMemoryStatusEx(stat)) {
                return stat.ullAvailPhys;
            }
            return 0;
        }

        /// <summary>Returns the total physical memory in bytes.</summary>
        public static ulong GetTotalPhysicalMemoryBytes() {
            var stat = new MEMORYSTATUSEX();
            if (GlobalMemoryStatusEx(stat)) {
                return stat.ullTotalPhys;
            }
            return 0;
        }

        /// <summary>
        /// Calculates the maximum number of safe concurrent threads based on available RAM,
        /// assuming roughly 640MB (0.625 GB) is used per thread.
        /// It reserves at least 1GB of system RAM to prevent out-of-memory crashes.
        /// </summary>
        public static int GetMaxSafeThreadsBasedOnRAM() {
            ulong availableBytes = GetAvailablePhysicalMemoryBytes();
            
            // Reserve 1 GB (1024 * 1024 * 1024 bytes) for the OS and other apps
            ulong reservedBytes = 1073741824UL; 
            
            if (availableBytes <= reservedBytes) {
                return 1; // Always allow at least 1 thread to make progress
            }

            ulong usableBytes = availableBytes - reservedBytes;
            
            // 0.625 GB per thread = 671,088,640 bytes
            ulong bytesPerThread = 671088640UL;
            
            int safeThreads = (int)(usableBytes / bytesPerThread);
            
            // Return at least 1, but cap at processor count to avoid context switching overhead
            return Math.Clamp(safeThreads, 1, Environment.ProcessorCount);
        }

        /// <summary>
        /// Scales cache entry counts with free machine RAM so a busy machine keeps smaller caches.
        /// </summary>
        public static int GetAdaptiveCacheEntries() {
            ulong availableBytes = GetAvailablePhysicalMemoryBytes();
            if (availableBytes == 0) availableBytes = GetTotalPhysicalMemoryBytes();
            if (availableBytes == 0) return 16;
            double availableGb = availableBytes / (1024.0 * 1024.0 * 1024.0);
            // Two entries per GB of free RAM mirrors the free/8 byte budget at roughly 32 MB per entry.
            return Math.Clamp((int)Math.Floor(availableGb * 2.0), 8, 128);
        }
    }
}
