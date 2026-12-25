namespace LooseTextureCompilerCore {
    internal static class LtcUtility {
        public static string CreateMD5(string input) {
            // Use input string to calculate MD5 hash
            using (System.Security.Cryptography.MD5 md5 = System.Security.Cryptography.MD5.Create()) {
                byte[] inputBytes = System.Text.Encoding.ASCII.GetBytes(input);
                byte[] hashBytes = md5.ComputeHash(inputBytes);

                return Convert.ToHexString(hashBytes);
            }
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _identifierCache = new System.Collections.Concurrent.ConcurrentDictionary<string, string>();

        private static string FileIdentityOrNull(string path) {
            if (string.IsNullOrEmpty(path) || path.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase)) return null;
            try {
                var info = new System.IO.FileInfo(path);
                if (!info.Exists) return "";
                return info.LastWriteTimeUtc.Ticks + "|" + info.Length;
            } catch {
                return null;
            }
        }

        public static string CreateIdentifier(string path, List<string> list) {
            string pathIdentity = FileIdentityOrNull(path);
            if (pathIdentity == null) return ComputeIdentifierLogged(path, list);
            string cacheKey = path + "|" + pathIdentity;
            foreach (string value in list) {
                string valueIdentity = FileIdentityOrNull(value);
                if (valueIdentity == null) return ComputeIdentifierLogged(path, list);
                cacheKey += "|" + value + "|" + valueIdentity;
            }
            if (_identifierCache.TryGetValue(cacheKey, out string cached)) return cached;
            string computed = ComputeIdentifierLogged(path, list);
            _identifierCache[cacheKey] = computed;
            return computed;
        }

        // Logs only slow computes so memo hits stay silent.
        private static string ComputeIdentifierLogged(string path, List<string> list) {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            string result = ComputeIdentifier(path, list);
            long ms = sw.ElapsedMilliseconds;
            if (ms > 5) {
                string suffix = string.IsNullOrEmpty(path) || path.Length <= 60 ? path : "..." + path.Substring(path.Length - 60);
                FFXIVLooseTextureCompiler.PerfLog.Line($"identifier compute {ms}ms overlays={(list == null ? 0 : list.Count)} path={suffix}");
            }
            return result;
        }

        private static string ComputeIdentifier(string path, List<string> list) {
            string values = path;
            string basePathHash = GetMD5HashFromFile(path);
            if (!string.IsNullOrEmpty(basePathHash)) {
                values += basePathHash;
            }
            foreach (string value in list) {
                values += value;
                string valueHash = GetMD5HashFromFile(value);
                if (!string.IsNullOrEmpty(valueHash)) {
                    values += valueHash;
                }
            }
            return CreateMD5(values);
        }

        // Hash memo keyed by file identity so unchanged files never re-hash.
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _fileHashCache = new System.Collections.Concurrent.ConcurrentDictionary<string, string>();

        public static void InvalidateFileHashCache(string fileName) {
            if (string.IsNullOrEmpty(fileName)) return;
            _fileHashCache.TryRemove("mem|" + fileName, out _);
            foreach (string key in _fileHashCache.Keys) {
                if (key.StartsWith(fileName + "|", StringComparison.OrdinalIgnoreCase)) _fileHashCache.TryRemove(key, out _);
            }
        }

        public static string GetMD5HashFromFile(string fileName) {
            if (string.IsNullOrEmpty(fileName)) return "";
            if (fileName.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase)) {
                string memKey = "mem|" + fileName;
                if (_fileHashCache.TryGetValue(memKey, out string cachedMem)) return cachedMem;
                if (FFXIVLooseTextureCompiler.ImageProcessing.TexIO.VirtualFileSystem.TryGetValue(fileName, out var memFile)) {
                    using (var md5 = System.Security.Cryptography.MD5.Create()) {
                        string hash = Convert.ToHexString(md5.ComputeHash(memFile.Data));
                        _fileHashCache[memKey] = hash;
                        return hash;
                    }
                }
            } else if (System.IO.File.Exists(fileName)) {
                string identity = FileIdentityOrNull(fileName);
                if (!string.IsNullOrEmpty(identity)) {
                    string cacheKey = fileName + "|" + identity;
                    if (_fileHashCache.TryGetValue(cacheKey, out string cached)) return cached;
                    using (var md5 = System.Security.Cryptography.MD5.Create()) {
                        using (var stream = System.IO.File.OpenRead(fileName)) {
                            string hash = Convert.ToHexString(md5.ComputeHash(stream));
                            _fileHashCache[cacheKey] = hash;
                            return hash;
                        }
                    }
                }
                using (var md5 = System.Security.Cryptography.MD5.Create()) {
                    using (var stream = System.IO.File.OpenRead(fileName)) {
                        return Convert.ToHexString(md5.ComputeHash(stream));
                    }
                }
            }
            return "";
        }
    }
}
