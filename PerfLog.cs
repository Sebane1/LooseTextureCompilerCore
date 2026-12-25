using System;
using System.IO;

namespace FFXIVLooseTextureCompiler {
    /// <summary>Appends timestamped pipeline timing lines to a dedicated audit log for performance analysis.</summary>
    public static class PerfLog {
        private static readonly object _logLock = new object();
        private static readonly string _logPath = Path.Combine(Path.GetTempPath(), "ddt-perf-audit.log");
        private static readonly DateTime _startUtc = DateTime.UtcNow;

        public static string LogPath => _logPath;

        public static void Line(string message) {
            try {
                lock (_logLock) {
                    File.AppendAllText(_logPath, $"[{(DateTime.UtcNow - _startUtc).TotalMilliseconds,10:N0}ms] {message}{Environment.NewLine}");
                }
            } catch {
                // Audit logging must never break the pipeline.
            }
        }

        public static void Reset() {
            try {
                lock (_logLock) {
                    if (File.Exists(_logPath)) File.Delete(_logPath);
                }
            } catch { }
        }
    }
}
