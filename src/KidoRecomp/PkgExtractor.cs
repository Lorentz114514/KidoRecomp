using System.IO.MemoryMappedFiles;
using LibOrbisPkg.PFS;
using LibOrbisPkg.PKG;
using LibOrbisPkg.SFO;
using LibOrbisPkg.Util;

namespace KidoRecomp;

public sealed class WrongGameException : Exception
{
    public WrongGameException(string message) : base(message) { }
}

public static class PkgExtractor
{
    public const string ExpectedTitleId = "CUSA05942";

    // Only keep pure CIL game scripts from PS4 Managed; BCL + UnityEngine + Sony shims come from Win64 runtime & KidoRecomp shims.
    private static readonly HashSet<string> AllowedGameManagedDlls = new(StringComparer.OrdinalIgnoreCase)
    {
        "Assembly-CSharp.dll",
        "Assembly-CSharp-firstpass.dll",
        "Assembly-UnityScript.dll",
        "AmplifyColor.dll",
        "MKGlowSystem.dll"
    };

    public static void ExtractAndAssembleBuild(
        string gameInputPath,
        string buildDir,
        UnityRuntimeFetcher.RuntimePaths runtime,
        string shimsDir,
        Action<double, string> reportProgress)
    {
        if (File.Exists(gameInputPath))
        {
            ExtractFromPkg(gameInputPath, buildDir, reportProgress);
        }
        else if (Directory.Exists(gameInputPath))
        {
            ExtractFromFolder(gameInputPath, buildDir, reportProgress);
        }
        else
        {
            throw new WrongGameException($"Input path does not exist: {gameInputPath}");
        }

        reportProgress(0.62, "Assembling Windows x64 Standalone player and Mono runtime");
        AssembleWindowsRuntime(buildDir, runtime, shimsDir);
    }

    private static void ExtractFromPkg(string pkgPath, string buildDir, Action<double, string> reportProgress)
    {
        Pkg pkg;
        using (FileStream fs = File.OpenRead(pkgPath))
        {
            try
            {
                pkg = new PkgReader(fs).ReadPkg();
            }
            catch (Exception ex)
            {
                throw new WrongGameException($"Not a valid PS4 PKG archive: {ex.Message}");
            }
        }

        string titleId = pkg.ParamSfo?.ParamSfo?.GetValueByName("TITLE_ID")?.ToString()?.Trim('\0', ' ');
        if (string.IsNullOrEmpty(titleId) && !string.IsNullOrEmpty(pkg.Header.content_id) && pkg.Header.content_id.Length >= 16)
        {
            titleId = pkg.Header.content_id.Substring(7, 9);
        }

        if (!string.Equals(titleId, ExpectedTitleId, StringComparison.OrdinalIgnoreCase))
        {
            throw new WrongGameException($"Unexpected PS4 Title ID '{titleId ?? "unknown"}' (expected {ExpectedTitleId}).");
        }

        reportProgress(0.28, $"Verified {ExpectedTitleId} PKG; mounting encrypted PFS image");

        byte[] ekpfs = Crypto.ComputeKeys(pkg.Header.content_id, "00000000000000000000000000000000", 1);
        using MemoryMappedFile mmf = MemoryMappedFile.CreateFromFile(pkgPath, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
        using var outerView = new MemoryMappedViewAccessor_(
            mmf.CreateViewAccessor((long)pkg.Header.pfs_image_offset, (long)pkg.Header.pfs_image_size, MemoryMappedFileAccess.Read),
            shouldDispose: true);
        PfsReader outerPfs = new(outerView, pkg.Header.pfs_flags, ekpfs);

        var innerPfsDat = outerPfs.GetFile("pfs_image.dat")
            ?? throw new InvalidDataException("Inner pfs_image.dat not found inside PKG.");
        PFSCReader pfsc = new(innerPfsDat.GetView());
        PfsReader innerPfs = new(pfsc);

        string dataOutDir = Path.Combine(buildDir, "KidoPlayer_Data");
        Directory.CreateDirectory(dataOutDir);

        List<PfsReader.File> mediaFiles = new();
        CollectMediaFiles(innerPfs.GetURoot(), "", mediaFiles);

        if (mediaFiles.Count == 0)
        {
            throw new WrongGameException("No /uroot/Media files found inside PKG.");
        }

        long totalBytes = mediaFiles.Sum(f => f.size);
        long extractedBytes = 0;
        long lastProgressBytes = 0;

        foreach (PfsReader.File file in mediaFiles)
        {
            string relMediaPath = GetRelativeMediaPath(file);
            if (!ShouldIncludeMediaFile(relMediaPath))
            {
                extractedBytes += file.size;
                continue;
            }

            string outPath = Path.Combine(dataOutDir, relMediaPath.Replace('/', Path.DirectorySeparatorChar));
            string outParent = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrEmpty(outParent)) Directory.CreateDirectory(outParent);

            file.Save(outPath, decompress: false);

            extractedBytes += file.size;
            if (totalBytes > 0 && (extractedBytes - lastProgressBytes >= 16_777_216 || extractedBytes == totalBytes))
            {
                lastProgressBytes = extractedBytes;
                double frac = Math.Clamp((double)extractedBytes / totalBytes, 0.0, 1.0);
                reportProgress(0.30 + frac * 0.30, $"Extracting PS4 game assets ({frac * 100:0}%)");
            }
        }
    }

    private static void CollectMediaFiles(PfsReader.Dir dir, string currentPath, List<PfsReader.File> results)
    {
        if (dir == null) return;
        foreach (PfsReader.Node child in dir.children)
        {
            string childPath = string.IsNullOrEmpty(currentPath) ? child.name : $"{currentPath}/{child.name}";
            if (child is PfsReader.Dir subDir)
            {
                CollectMediaFiles(subDir, childPath, results);
            }
            else if (child is PfsReader.File f && childPath.StartsWith("Media/", StringComparison.OrdinalIgnoreCase))
            {
                results.Add(f);
            }
        }
    }

    private static string GetRelativeMediaPath(PfsReader.File f)
    {
        string full = f.FullName.Replace('\\', '/').TrimStart('/');
        const string urootPrefix = "uroot/Media/";
        const string mediaPrefix = "Media/";
        if (full.StartsWith(urootPrefix, StringComparison.OrdinalIgnoreCase))
            return full[urootPrefix.Length..];
        if (full.StartsWith(mediaPrefix, StringComparison.OrdinalIgnoreCase))
            return full[mediaPrefix.Length..];
        return f.name;
    }

    private static void ExtractFromFolder(string inputFolder, string buildDir, Action<double, string> reportProgress)
    {
        // Support either root CUSA05942 folder (containing sce_sys/param.sfo + Media) or Image0/uroot folder
        string sfoPath = FindFileUpOrDown(inputFolder, Path.Combine("sce_sys", "param.sfo"));
        if (sfoPath != null)
        {
            using FileStream fs = File.OpenRead(sfoPath);
            ParamSfo sfo = ParamSfo.FromStream(fs);
            string titleId = sfo.GetValueByName("TITLE_ID")?.ToString()?.Trim('\0', ' ');
            if (!string.Equals(titleId, ExpectedTitleId, StringComparison.OrdinalIgnoreCase))
            {
                throw new WrongGameException($"Unexpected PS4 Title ID '{titleId ?? "unknown"}' in param.sfo (expected {ExpectedTitleId}).");
            }
        }

        string mediaRoot = Path.Combine(inputFolder, "Media");
        if (!Directory.Exists(mediaRoot))
        {
            string urootMedia = Path.Combine(inputFolder, "uroot", "Media");
            if (Directory.Exists(urootMedia)) mediaRoot = urootMedia;
        }

        if (!Directory.Exists(mediaRoot) || !File.Exists(Path.Combine(mediaRoot, "globalgamemanagers")))
        {
            throw new WrongGameException($"Folder does not contain valid {ExpectedTitleId} Media/globalgamemanagers data.");
        }

        string dataOutDir = Path.Combine(buildDir, "KidoPlayer_Data");
        Directory.CreateDirectory(dataOutDir);

        string[] allFiles = Directory.GetFiles(mediaRoot, "*", SearchOption.AllDirectories);
        for (int i = 0; i < allFiles.Length; i++)
        {
            string src = allFiles[i];
            string rel = Path.GetRelativePath(mediaRoot, src).Replace('\\', '/');
            if (!ShouldIncludeMediaFile(rel)) continue;

            string dst = Path.Combine(dataOutDir, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            File.Copy(src, dst, overwrite: true);

            if (i % 100 == 0 || i == allFiles.Length - 1)
            {
                double frac = (double)(i + 1) / allFiles.Length;
                reportProgress(0.30 + frac * 0.30, $"Copying PS4 game assets ({frac * 100:0}%)");
            }
        }
    }

    private static string FindFileUpOrDown(string folder, string relativeSubPath)
    {
        string direct = Path.Combine(folder, relativeSubPath);
        if (File.Exists(direct)) return direct;
        string uroot = Path.Combine(folder, "uroot", relativeSubPath);
        if (File.Exists(uroot)) return uroot;
        return null;
    }

    private static bool ShouldIncludeMediaFile(string relMediaPath)
    {
        if (relMediaPath.StartsWith("Modules/", StringComparison.OrdinalIgnoreCase) ||
            relMediaPath.StartsWith("Plugins/", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (relMediaPath.Equals("Resources/unity default resources", StringComparison.OrdinalIgnoreCase))
        {
            // Replaced with official Windows Standalone unity default resources
            return false;
        }

        if (relMediaPath.StartsWith("Managed/", StringComparison.OrdinalIgnoreCase))
        {
            string sub = relMediaPath["Managed/".Length..];
            if (sub.Contains('/')) return false;
            return AllowedGameManagedDlls.Contains(sub);
        }

        return true;
    }

    private static void AssembleWindowsRuntime(string buildDir, UnityRuntimeFetcher.RuntimePaths runtime, string shimsDir)
    {
        Directory.CreateDirectory(buildDir);
        string dataDir = Path.Combine(buildDir, "KidoPlayer_Data");
        string managedDir = Path.Combine(dataDir, "Managed");
        string resourcesDir = Path.Combine(dataDir, "Resources");
        string monoEmbedDir = Path.Combine(dataDir, "Mono", "EmbedRuntime");
        string monoEtcDest = Path.Combine(dataDir, "Mono", "etc");

        Directory.CreateDirectory(managedDir);
        Directory.CreateDirectory(resourcesDir);
        Directory.CreateDirectory(monoEmbedDir);
        Directory.CreateDirectory(monoEtcDest);

        // 1. Native Windows x64 Player & UnityPlayer.dll
        File.Copy(Path.Combine(runtime.VariationDir, "WindowsPlayer.exe"), Path.Combine(buildDir, "KidoPlayer.exe"), overwrite: true);
        File.Copy(Path.Combine(runtime.VariationDir, "UnityPlayer.dll"), Path.Combine(buildDir, "UnityPlayer.dll"), overwrite: true);

        string pixPath = Path.Combine(runtime.VariationDir, "WinPixEventRuntime.dll");
        if (File.Exists(pixPath))
        {
            File.Copy(pixPath, Path.Combine(buildDir, "WinPixEventRuntime.dll"), overwrite: true);
        }

        // 2. Embedded Mono 2.0 runtime + machine.config
        foreach (string f in Directory.GetFiles(Path.Combine(runtime.VariationDir, "Data", "Mono", "EmbedRuntime"), "*.dll"))
        {
            File.Copy(f, Path.Combine(monoEmbedDir, Path.GetFileName(f)), overwrite: true);
        }
        CopyDirectoryRecursive(runtime.MonoEtcDir, monoEtcDest);

        // 3. Windows Unity default resources
        File.Copy(
            Path.Combine(runtime.VariationDir, "Data", "Resources", "unity default resources"),
            Path.Combine(resourcesDir, "unity default resources"),
            overwrite: true);

        // 4. Windows UnityEngine*.dll modules
        foreach (string dll in Directory.GetFiles(Path.Combine(runtime.VariationDir, "Data", "Managed"), "*.dll"))
        {
            File.Copy(dll, Path.Combine(managedDir, Path.GetFileName(dll)), overwrite: true);
        }

        // 5. Standalone UnityEngine.UI.dll & UnityEngine.Networking.dll
        File.Copy(runtime.UnityUiDllPath, Path.Combine(managedDir, "UnityEngine.UI.dll"), overwrite: true);
        File.Copy(runtime.UnityNetworkingDllPath, Path.Combine(managedDir, "UnityEngine.Networking.dll"), overwrite: true);

        // 6. Windows Mono 2.0 / 3.5 BCL assemblies
        string[] neededBcl =
        [
            "mscorlib.dll",
            "System.dll",
            "System.Core.dll",
            "System.Xml.dll",
            "System.Configuration.dll",
            "System.Security.dll",
            "Mono.Security.dll",
            "Mono.Posix.dll"
        ];
        foreach (string bcl in neededBcl)
        {
            string src = Path.Combine(runtime.Mono20BclDir, bcl);
            if (File.Exists(src))
            {
                File.Copy(src, Path.Combine(managedDir, bcl), overwrite: true);
            }
        }

        // 7. Clean-room net35 shims (SonyNP, SonyPS4SavedGames, KidoRecomp.Runtime)
        string[] shims = ["SonyNP.dll", "SonyPS4SavedGames.dll", "KidoRecomp.Runtime.dll"];
        foreach (string shim in shims)
        {
            string src = Path.Combine(shimsDir, shim);
            if (!File.Exists(src))
            {
                throw new FileNotFoundException($"Missing required runtime shim DLL: {src}");
            }
            File.Copy(src, Path.Combine(managedDir, shim), overwrite: true);
        }

        // 8. Clean boot.config for Windows x64 Standalone
        File.WriteAllText(Path.Combine(dataDir, "boot.config"), "gfx-enable-gfx-jobs=0\n");
    }

    private static void CopyDirectoryRecursive(string sourceDir, string destDir)
    {
        if (!Directory.Exists(sourceDir)) return;
        Directory.CreateDirectory(destDir);
        foreach (string file in Directory.GetFiles(sourceDir))
        {
            File.Copy(file, Path.Combine(destDir, Path.GetFileName(file)), overwrite: true);
        }
        foreach (string sub in Directory.GetDirectories(sourceDir))
        {
            CopyDirectoryRecursive(sub, Path.Combine(destDir, Path.GetFileName(sub)));
        }
    }
}
