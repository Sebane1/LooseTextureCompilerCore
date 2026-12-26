using System;
using System.IO;

namespace LooseTextureCompilerCore {
    /// <summary>Dedicated cache location for derived texture set artifacts so mod directories stay clean.</summary>
    public static class SetCacheStore {
        private static string _cacheDirectory;

        /// <summary>Cache directory, defaults to a folder under the system temp path and is redirectable like the decode cache.</summary>
        public static string CacheDirectory {
            get {
                if (_cacheDirectory == null) {
                    lock (typeof(SetCacheStore)) {
                        if (_cacheDirectory == null) _cacheDirectory = Path.Combine(Path.GetTempPath(), "ddt-set-cache");
                    }
                }
                return _cacheDirectory;
            }
            set {
                lock (typeof(SetCacheStore)) {
                    _cacheDirectory = value;
                }
            }
        }

        /// <summary>Ensures the cache directory exists.</summary>
        public static void EnsureDirectory() {
            try {
                Directory.CreateDirectory(CacheDirectory);
            } catch {
                // Writers fail soft elsewhere, a missing directory just costs a decode.
            }
        }

        /// <summary>Combines a content-keyed file name into the cache directory.</summary>
        public static string Combine(string fileName) {
            EnsureDirectory();
            return Path.Combine(CacheDirectory, fileName);
        }
    }
}
