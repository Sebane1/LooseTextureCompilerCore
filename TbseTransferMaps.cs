using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace LooseTextureCompilerCore
{
    /// <summary>
    /// Downloads the bibo/TBSE cross-gender transfer maps published by Solona for Proteus,
    /// pinned by size and SHA-256.
    /// </summary>
    public static class TbseTransferMaps
    {
        /// <summary>Carries women's art onto a man's body.</summary>
        public const string BiboToTbseFile = "bibo_to_tbse_transfer.tif";
        /// <summary>Carries men's art onto a women's body.</summary>
        public const string TbseToBiboFile = "tbse_to_bibo_transfer.tif";

        /// <summary>Bump only when Solona publishes a revised pair under a new tag.</summary>
        private const string ReleaseTag = "uvmaps-v3";
        private const string ReleaseBase = "https://github.com/solona-m/proteus/releases/download/" + ReleaseTag + "/";

        private const long BiboToTbseBytes = 11_834_120L;
        private const string BiboToTbseSha256 = "559efe148403b12c168f20b41dd614952708933f4404fedc98c7ab79a6a36ca1";
        private const long TbseToBiboBytes = 13_027_942L;
        private const string TbseToBiboSha256 = "820fd4c1cb38930698a12daba7bd624ddc43a5e417d53436b34a165d14a6f227";

        private sealed record MapFile(string Name, long Bytes, string Sha256);

        private static readonly MapFile[] Files =
        {
            new(BiboToTbseFile, BiboToTbseBytes, BiboToTbseSha256),
            new(TbseToBiboFile, TbseToBiboBytes, TbseToBiboSha256),
        };

        /// <summary>Raised with the missing file name when a conversion needs a map that is not on disk.</summary>
        public static event Action<string> MapsMissing;

        internal static void RaiseMapsMissing(string fileName)
        {
            try { MapsMissing?.Invoke(fileName); } catch { }
        }

        /// <summary>Whether both maps are on disk at their pinned sizes.</summary>
        public static bool AreTbseMapsPresent(string modDirectoryHint = null)
        {
            foreach (var file in Files)
                if (!FindPresent(file, modDirectoryHint))
                    return false;
            return true;
        }

        private static bool FindPresent(MapFile file, string modDirectoryHint)
        {
            foreach (string baseDir in GlobalPathStorage.GetResourceBaseCandidates(modDirectoryHint))
            {
                string path = Path.Combine(baseDir, "res", "fastuvtransfer", "body", file.Name);
                if (File.Exists(path) && new FileInfo(path).Length == file.Bytes)
                    return true;
            }
            return false;
        }

        /// <summary>Serialises fetches so concurrent conversions download only once.</summary>
        private static readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

        /// <summary>
        /// Downloads the missing or stale maps and returns true when both are present afterwards.
        /// </summary>
        /// <param name="log">Optional diagnostic sink.</param>
        /// <param name="progress">Optional overall progress, 0-1.</param>
        /// <param name="modDirectoryHint">Penumbra mod directory used to locate the DLC folder.</param>
        public static async Task<bool> EnsureTbseMapsAsync(
            Action<string> log = null,
            IProgress<double> progress = null,
            CancellationToken cancellationToken = default,
            string modDirectoryHint = null)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await EnsureCoreAsync(log, progress, cancellationToken, modDirectoryHint).ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }
        }

        private static async Task<bool> EnsureCoreAsync(
            Action<string> log,
            IProgress<double> progress,
            CancellationToken cancellationToken,
            string modDirectoryHint)
        {
            try
            {
                string targetDir = ResolveTargetDirectory(modDirectoryHint);
                if (targetDir == null)
                {
                    log?.Invoke("[TbseTransferMaps] No resource folder found. Cannot install the cross-body maps.");
                    return false;
                }

                var missing = new List<MapFile>();
                foreach (var file in Files)
                {
                    string path = Path.Combine(targetDir, file.Name);
                    if (!File.Exists(path) || new FileInfo(path).Length != file.Bytes)
                        missing.Add(file);
                }
                if (missing.Count == 0)
                    return true;

                log?.Invoke($"[TbseTransferMaps] Fetching {missing.Count} cross-body transfer map(s) ({ReleaseTag}) from the Proteus release channel...");

                using HttpClient client = new HttpClient();
                client.DefaultRequestHeaders.UserAgent.ParseAdd("DragAndDropTexturing/1.0");
                client.Timeout = TimeSpan.FromMinutes(5);

                long doneBytes = 0;
                long totalBytes = 0;
                foreach (var file in missing) totalBytes += file.Bytes;

                foreach (var file in missing)
                {
                    string destPath = Path.Combine(targetDir, file.Name);
                    string tempPath = destPath + ".download";
                    try
                    {
                        File.WriteAllBytes(tempPath, await DownloadVerifiedAsync(client, file,
                            loaded =>
                            {
                                long overall = doneBytes + loaded;
                                progress?.Report(totalBytes > 0 ? (double)overall / totalBytes : 0);
                            },
                            cancellationToken));

                        File.Move(tempPath, destPath, overwrite: true);
                        doneBytes += file.Bytes;
                        log?.Invoke($"[TbseTransferMaps] Installed {file.Name}.");
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        TryDelete(tempPath);
                        return false;
                    }
                    catch (Exception ex)
                    {
                        TryDelete(tempPath);
                        log?.Invoke($"[TbseTransferMaps] Failed to fetch {file.Name}: {ex.Message}");
                        return false;
                    }
                }

                progress?.Report(1);
                return true;
            }
            catch (Exception ex)
            {
                log?.Invoke($"[TbseTransferMaps] Unexpected failure: {ex.Message}");
                return false;
            }
        }

        private static async Task<byte[]> DownloadVerifiedAsync(HttpClient client, MapFile file,
            Action<long> onBytes, CancellationToken cancellationToken)
        {
            using HttpResponseMessage response = await client.GetAsync(ReleaseBase + file.Name,
                HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();

            long? totalBytes = response.Content.Headers.ContentLength;
            if (totalBytes.HasValue && totalBytes.Value != file.Bytes)
                throw new InvalidDataException($"Expected {file.Bytes} bytes but the server announced {totalBytes.Value}.");

            using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var ms = new MemoryStream((int)Math.Min(file.Bytes, int.MaxValue));
            byte[] buffer = new byte[81920];
            long totalRead = 0;
            int bytesRead;
            while ((bytesRead = await stream.ReadAsync(buffer, 0, buffer.Length, cancellationToken)) > 0)
            {
                ms.Write(buffer, 0, bytesRead);
                totalRead += bytesRead;
                onBytes(totalRead);
            }

            if (totalRead != file.Bytes)
                throw new InvalidDataException($"Expected {file.Bytes} bytes but read {totalRead}.");

            byte[] data = ms.ToArray();
            using SHA256 sha = SHA256.Create();
            string hash = BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
            if (!string.Equals(hash, file.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"SHA-256 mismatch for {file.Name} (got {hash}).");

            return data;
        }

        /// <summary>The resource folder to install into, or null when there is nowhere to write.</summary>
        private static string ResolveTargetDirectory(string modDirectoryHint)
        {
            string existing = GlobalPathStorage.ResolveResourceBaseDirectory(modDirectoryHint);
            string existingTree = Path.Combine(existing, "res", "fastuvtransfer", "body");
            if (Directory.Exists(existingTree))
                return existingTree;

            if (!string.IsNullOrWhiteSpace(modDirectoryHint))
            {
                string dlcTree = Path.Combine(modDirectoryHint, "LooseTextureCompilerDLC", "res", "fastuvtransfer", "body");
                Directory.CreateDirectory(dlcTree);
                return dlcTree;
            }

            return null;
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }
}