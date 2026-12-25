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
            if (pathIdentity == null) return ComputeIdentifier(path, list);
            string cacheKey = path + "|" + pathIdentity;
            foreach (string value in list) {
                string valueIdentity = FileIdentityOrNull(value);
                if (valueIdentity == null) return ComputeIdentifier(path, list);
                cacheKey += "|" + value + "|" + valueIdentity;
            }
            if (_identifierCache.TryGetValue(cacheKey, out string cached)) return cached;
            string computed = ComputeIdentifier(path, list);
            _identifierCache[cacheKey] = computed;
            return computed;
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

        public static string GetMD5HashFromFile(string fileName) {
            if (string.IsNullOrEmpty(fileName)) return "";
            if (fileName.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase)) {
                if (FFXIVLooseTextureCompiler.ImageProcessing.TexIO.VirtualFileSystem.TryGetValue(fileName, out var memFile)) {
                    using (var md5 = System.Security.Cryptography.MD5.Create()) {
                        return Convert.ToHexString(md5.ComputeHash(memFile.Data));
                    }
                }
            } else if (System.IO.File.Exists(fileName)) {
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
