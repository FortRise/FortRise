using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace FortRise;

public partial class RiseCore
{
    public static partial class UpdateChecks
    {
        internal static JsonSerializerOptions UpdaterInfoOptions = new();

        [GeneratedRegex(@"(\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?)$")]
        private static partial Regex LatestTagRegex();

        private const string ReleaseUrl = "https://github.com/FortRise/FortRise/releases";
        private static string version;
        private static string downloadUrl;
        public static bool FortRiseUpdateAvailable;
        public static SemanticVersion? LatestFortRiseVersion { get; private set; }
        public static volatile bool FortRiseCheckFinished;
        public static volatile bool ModChecksFinished;
        public static HashSet<ModuleMetadata> HasUpdates = new HashSet<ModuleMetadata>();

        // FortLauncher looks for this exact path on startup to install the update
        private static string UpdateDirectory => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "FortRiseUpdate");
        private static string PendingUpdatePath => Path.Combine(UpdateDirectory, "update.zip");
        public static bool FortRiseUpdatePending => File.Exists(PendingUpdatePath);

        static UpdateChecks()
        {
            UpdaterInfoOptions.Converters.Add(new SemanticVersionConverter());
        }


        public static bool IsUpdateAvailable(ModuleMetadata metadata)
        {
            return HasUpdates.Contains(metadata);
        }

        public static async Task<Result<bool, string>> CheckModUpdate(ModuleMetadata metadata)
        {
            if (metadata.Update is null)
            {
                return false;
            }

            Result<bool, string> results = false;

            if (metadata.Update.GH != null && !string.IsNullOrEmpty(metadata.Update.GH.Repository))
            {
                results = await Github.CheckModUpdate(metadata);
            }

            if (metadata.Update.GB != null && metadata.Update.GB.ID != null)
            {
                results = await GameBanana.CheckModUpdate(metadata);
            }
            return results;

        }

        public static async Task<Result<bool, string>> DownloadUpdate(ModuleMetadata metadata, Action<long, long> onProgress = null, CancellationToken token = default)
        {
            if (GameBanana.MetadataGBUpdates.Contains(metadata))
            {
                return await GameBanana.DownloadUpdate(metadata, onProgress, token);
            }
            if (Github.MetadataGHUpdates.Contains(metadata))
            {
                return await Github.DownloadUpdate(metadata, onProgress, token);
            }

            return false;
        }

        internal static async Task DownloadTo(HttpClient client, string url, Stream destination, Action<long, long> onProgress, CancellationToken token)
        {
            using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
            response.EnsureSuccessStatusCode();

            var total = response.Content.Headers.ContentLength ?? -1;
            using var source = await response.Content.ReadAsStreamAsync(token);

            var buffer = new byte[81920];
            long copied = 0;
            int read;

            onProgress?.Invoke(0, total);
            while ((read = await source.ReadAsync(buffer, token)) > 0)
            {
                await destination.WriteAsync(buffer.AsMemory(0, read), token);
                copied += read;
                onProgress?.Invoke(copied, total);
            }
        }

        internal static async Task<byte[]> DownloadBytes(HttpClient client, string url, Action<long, long> onProgress, CancellationToken token)
        {
            using var ms = new MemoryStream();
            await DownloadTo(client, url, ms, onProgress, token);
            return ms.ToArray();
        }

        internal static void AddToUpdaterList(ModuleMetadata metadata, string updatePath, SemanticVersion updateVersion)
        {
            var updaterListFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ModUpdater", "updater.json");
            List<UpdaterInfo> updaterInfo;
            if (!File.Exists(updaterListFile))
            {
                updaterInfo = [];
            }
            else
            {
                string jsonInput = File.ReadAllText(updaterListFile);
                updaterInfo = JsonSerializer.Deserialize<List<UpdaterInfo>>(jsonInput, UpdaterInfoOptions);
            }

            string path;

            if (metadata.IsZipped)
            {
                path = metadata.PathZip;
            }
            else
            {
                path = metadata.PathDirectory;
            }

            var fortrise = metadata.GetFortRiseMetadata();

            if (fortrise is null)
            {
                throw new Exception($"Invalid mod: {metadata.Name} found on update list.");
            }

            updaterInfo.Add(new UpdaterInfo(metadata.Name, metadata.Version, fortrise.Version, updateVersion, path, updatePath, metadata.IsZipped));

            string json = JsonSerializer.Serialize(updaterInfo, UpdaterInfoOptions);
            File.WriteAllText(updaterListFile, json);
        }

        public static void OpenGithubURL(string repo)
        {
            OpenURL($"https://github.com/{repo}");
        }

        public static void OpenGamebananaURL(int id)
        {
            OpenURL($"https://gamebanana.com/mods/{id}");
        }

        internal static bool ValidateReleaseByte(byte[] data, out SemanticVersion version)
        {
            try
            {
                using var ms = new MemoryStream(data);
                using var zip = new ZipArchive(ms);
                var entry = zip.GetEntry("meta.json");

                version = default;
                if (entry == null)
                {
                    return false;
                }

                using var jsonMs = entry.ExtractStream();
                if (!ModuleMetadata.ParseMetadata(null, jsonMs).Check(out ModuleMetadata m, out string err))
                {
                    Logger.Error(err);
                    return false;
                }

                version = m.Version;

                return true;
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
                version = default;
                return false;
            }
        }

        internal static async Task DownloadFortRise(Action<long, long> onProgress, CancellationToken token)
        {
            Directory.CreateDirectory(UpdateDirectory);
            string partPath = PendingUpdatePath + ".part";

            try
            {
                using var client = new HttpClient();
                client.DefaultRequestHeaders.Add("User-Agent", "FortRise/" + FortRiseVersion.ToString());

                using (var destination = File.Create(partPath))
                {
                    await DownloadTo(client, downloadUrl, destination, onProgress, token);
                }

                File.Move(partPath, PendingUpdatePath, true);
            }
            catch
            {
                if (File.Exists(partPath))
                {
                    File.Delete(partPath);
                }
                throw;
            }
        }

        internal static async Task<Result<SemanticVersion, string>> CheckFortRiseUpdate()
        {
            try
            {
                using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
                client.DefaultRequestHeaders.Add("User-Agent", "FortRise/" + FortRiseVersion.ToString());

                using var request = new HttpRequestMessage(HttpMethod.Head, $"{ReleaseUrl}/latest");
                using var response = await client.SendAsync(request);

                var location = response.Headers.Location?.OriginalString;
                var match = location != null ? LatestTagRegex().Match(location) : null;

                if (match is null or { Success: false })
                {
                    return $"Could not resolve the latest release: {(int)response.StatusCode}, location: {location ?? "none"}";
                }

                var version = match.Groups[1].Value;

                string platform = "win";
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    platform = "win";
                }
                else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                {
                    platform = "linux";
                }
                else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                {
                    platform = "osx";
                }

                downloadUrl = $"{ReleaseUrl}/download/{version}/FortRise.v{version}-{platform}-x64.zip";

                return new SemanticVersion(version);
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
                return "Could not get an update to FortRise.";
            }
        }

        internal static void UpdateFortRiseConfirm(SemanticVersion version)
        {
            LatestFortRiseVersion = version;
            if (version > FortRiseVersion)
            {
                FortRiseUpdateAvailable = true;
            }
        }

        internal static void OpenFortRiseUpdateURL()
        {
            string url;
            if (version == null)
            {
                url = $"https://github.com/Terria-K/FortRise/releases";
            }
            else
            {
                url = $"https://github.com/Terria-K/FortRise/releases/tag/{version}";
            }
            OpenURL(url);
        }

        internal static void OpenURL(string url)
        {
            try
            {
                Process.Start(url);
            }
            catch
            {
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    url = url.Replace("&", "^&");
                    Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                }
                else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                {
                    Process.Start("xdg-open", url);
                }
                else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                {
                    Process.Start("open", url);
                }
                else
                {
                    throw;
                }
            }
        }

        internal static ReadOnlySpan<char> TrimUrl(ReadOnlySpan<char> url)
        {
            int index = url.LastIndexOf('/');
            return url[(index + 1)..];
        }

        public struct UpdaterInfo(
            string modName,
            SemanticVersion version,
            SemanticVersion updateVersion,
            SemanticVersion fortriseVersion,
            string modPath,
            string updateModPath,
            bool isZipped
        )
        {
            public string ModName { get; set; } = modName;
            public SemanticVersion Version { get; set; } = version;
            public SemanticVersion UpdateVersion { get; set; } = updateVersion;
            public SemanticVersion FortRiseRequiredVersion { get; set; } = fortriseVersion;
            public string ModPath { get; set; } = modPath;
            public string UpdateModPath { get; set; } = updateModPath;
            public bool IsZipped { get; set; } = isZipped;
        }
    }
}
