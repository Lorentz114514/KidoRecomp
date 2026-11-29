using System.Diagnostics;
using System.Security.Cryptography;

namespace KidoRecomp;

public sealed class MissingUnityRuntimeException : Exception
{
    public MissingUnityRuntimeException(string message) : base(message) { }
}

public static class UnityRuntimeFetcher
{
    private const string UnitySetupUrl = "https://download.unity3d.com/download_unity/05307cddbb71/Windows64EditorInstaller/UnitySetup64.exe";
    private const string ExpectedUnityMd5 = "872b91f5af2e5cce7c4745f6e3eb1d45";
    private const string SevenZipStandaloneUrl = "https://www.7-zip.org/a/7zr.exe";

    public sealed record RuntimePaths(
        string VariationDir,
        string Mono20BclDir,
        string MonoEtcDir,
        string UnityUiDllPath,
        string UnityNetworkingDllPath);

    public static async Task<RuntimePaths> EnsureUnityRuntimeAsync(
        string dataDir,
        bool allowDownload,
        bool acceptedLicense,
        Action<double, string> reportProgress)
    {
        string cacheDir = Path.Combine(dataDir, "cache");
        Directory.CreateDirectory(cacheDir);

        string extractRoot = Path.Combine(cacheDir, "unity-2017.4.17f1");
        RuntimePaths paths = BuildRuntimePaths(extractRoot);

        if (IsExtractedRuntimeComplete(paths))
        {
            reportProgress(0.15, "Using cached Unity 2017.4.17f1 Windows x64 runtime");
            return paths;
        }

        string installerPath = Path.Combine(cacheDir, "UnitySetup64.exe");
        if (!File.Exists(installerPath) || new FileInfo(installerPath).Length < 500_000_000)
        {
            if (!allowDownload || !acceptedLicense)
            {
                throw new MissingUnityRuntimeException(
                    "Unity 2017.4.17f1 runtime is not cached. Pass --fetch-unity-runtime --accept-unity-license or enable the option in RecompLauncher.");
            }

            reportProgress(0.02, "Downloading official Unity 2017.4.17f1 runtime (~515 MB)...");
            await DownloadFileWithProgressAsync(UnitySetupUrl, installerPath, (frac) =>
            {
                reportProgress(0.02 + frac * 0.16, $"Downloading Unity 2017.4.17f1 runtime ({frac * 100:0}%)");
            });

            reportProgress(0.18, "Verifying Unity 2017.4.17f1 archive checksum");
            string md5 = ComputeMd5Hex(installerPath);
            if (!md5.Equals(ExpectedUnityMd5, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(installerPath);
                throw new InvalidDataException($"Downloaded UnitySetup64.exe MD5 mismatch (expected {ExpectedUnityMd5}, got {md5}).");
            }
        }

        string sevenZipExe = await EnsureSevenZipAsync(cacheDir, allowDownload);
        reportProgress(0.20, "Extracting Unity 2017.4.17f1 Windows x64 Standalone runtime");
        Directory.CreateDirectory(extractRoot);

        string[] extractFilters =
        [
            @"Editor\Data\PlaybackEngines\windowsstandalonesupport\Variations\win64_nondevelopment_mono\*",
            @"Editor\Data\Mono\lib\mono\2.0\*.dll",
            @"Editor\Data\Mono\etc\*",
            @"Editor\Data\UnityExtensions\Unity\GUISystem\Standalone\UnityEngine.UI.dll",
            @"Editor\Data\UnityExtensions\Unity\Networking\Standalone\UnityEngine.Networking.dll"
        ];

        ProcessStartInfo psi = new()
        {
            FileName = sevenZipExe,
            WorkingDirectory = cacheDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        psi.ArgumentList.Add("x");
        psi.ArgumentList.Add(installerPath);
        foreach (string f in extractFilters) psi.ArgumentList.Add(f);
        psi.ArgumentList.Add($"-o{extractRoot}");
        psi.ArgumentList.Add("-y");

        using Process proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start 7-Zip extractor.");
        string stdOut = await proc.StandardOutput.ReadToEndAsync();
        string stdErr = await proc.StandardError.ReadToEndAsync();
        await proc.WaitForExitAsync();

        if (proc.ExitCode != 0 || !IsExtractedRuntimeComplete(paths))
        {
            throw new InvalidOperationException($"7-Zip extraction failed (exit code {proc.ExitCode}): {stdErr}\n{stdOut}");
        }

        reportProgress(0.25, "Unity 2017.4.17f1 Windows x64 runtime ready");
        return paths;
    }

    private static RuntimePaths BuildRuntimePaths(string extractRoot)
    {
        string editorData = Path.Combine(extractRoot, "Editor", "Data");
        return new RuntimePaths(
            VariationDir: Path.Combine(editorData, "PlaybackEngines", "windowsstandalonesupport", "Variations", "win64_nondevelopment_mono"),
            Mono20BclDir: Path.Combine(editorData, "Mono", "lib", "mono", "2.0"),
            MonoEtcDir: Path.Combine(editorData, "Mono", "etc"),
            UnityUiDllPath: Path.Combine(editorData, "UnityExtensions", "Unity", "GUISystem", "Standalone", "UnityEngine.UI.dll"),
            UnityNetworkingDllPath: Path.Combine(editorData, "UnityExtensions", "Unity", "Networking", "Standalone", "UnityEngine.Networking.dll"));
    }

    private static bool IsExtractedRuntimeComplete(RuntimePaths p)
    {
        return File.Exists(Path.Combine(p.VariationDir, "WindowsPlayer.exe")) &&
               File.Exists(Path.Combine(p.VariationDir, "UnityPlayer.dll")) &&
               File.Exists(Path.Combine(p.VariationDir, "Data", "Mono", "EmbedRuntime", "mono.dll")) &&
               File.Exists(Path.Combine(p.VariationDir, "Data", "Managed", "UnityEngine.CoreModule.dll")) &&
               File.Exists(Path.Combine(p.VariationDir, "Data", "Resources", "unity default resources")) &&
               File.Exists(Path.Combine(p.Mono20BclDir, "mscorlib.dll")) &&
               File.Exists(p.UnityUiDllPath) &&
               File.Exists(p.UnityNetworkingDllPath);
    }

    private static async Task<string> EnsureSevenZipAsync(string cacheDir, bool allowDownload)
    {
        string[] candidates =
        [
            Path.Combine(cacheDir, "7zip", "7z.exe"),
            Path.Combine(cacheDir, "7zip", "7zr.exe"),
            Path.Combine(AppContext.BaseDirectory, "tools", "7z.exe"),
            @"C:\Program Files\7-Zip\7z.exe",
            @"C:\Program Files (x86)\7-Zip\7z.exe"
        ];

        foreach (string c in candidates)
        {
            if (File.Exists(c)) return c;
        }

        string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (string dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate = Path.Combine(dir, "7z.exe");
            if (File.Exists(candidate)) return candidate;
        }

        if (!allowDownload)
        {
            throw new InvalidOperationException("7-Zip (7z.exe) is required to extract UnitySetup64.exe. Install 7-Zip or pass --fetch-unity-runtime.");
        }

        string sevenZipDir = Path.Combine(cacheDir, "7zip");
        Directory.CreateDirectory(sevenZipDir);
        string target7zr = Path.Combine(sevenZipDir, "7zr.exe");
        await DownloadFileWithProgressAsync(SevenZipStandaloneUrl, target7zr, null);
        return target7zr;
    }

    private static async Task DownloadFileWithProgressAsync(string url, string destinationPath, Action<double> onProgress)
    {
        using HttpClient client = new() { Timeout = TimeSpan.FromMinutes(30) };
        using HttpResponseMessage response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();

        long? totalLen = response.Content.Headers.ContentLength;
        string tmpPath = destinationPath + ".part";

        await using (Stream netStream = await response.Content.ReadAsStreamAsync())
        await using (FileStream outStream = new(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 131072, useAsync: true))
        {
            byte[] buffer = new byte[131072];
            long downloaded = 0;
            long lastReportBytes = 0;
            int read;
            while ((read = await netStream.ReadAsync(buffer)) > 0)
            {
                await outStream.WriteAsync(buffer.AsMemory(0, read));
                downloaded += read;
                if (onProgress != null && totalLen is > 0 && (downloaded - lastReportBytes >= 4_194_304 || downloaded == totalLen.Value))
                {
                    lastReportBytes = downloaded;
                    onProgress(Math.Clamp((double)downloaded / totalLen.Value, 0.0, 1.0));
                }
            }
        }

        File.Move(tmpPath, destinationPath, overwrite: true);
    }

    private static string ComputeMd5Hex(string filePath)
    {
        using FileStream fs = File.OpenRead(filePath);
        byte[] hash = MD5.HashData(fs);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
