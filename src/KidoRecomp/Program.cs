using System.Globalization;
using System.Runtime.Versioning;
using System.Text.Json;

namespace KidoRecomp;

[SupportedOSPlatform("windows")]
public static class Program
{
    public const int ExitOk = 0;
    public const int ExitWrongGame = 10;
    public const int ExitNotPrepared = 11;
    public const int ExitMissingUnityRuntime = 12;

    private const int BuildPipelineVersion = 3;

    private sealed record BuildStamp(
        int PipelineVersion,
        string RecompVersion,
        string TitleId,
        string SourcePath,
        long SourceSize,
        DateTime PreparedUtc);

    public static async Task<int> Main(string[] args)
    {
        bool prepareMode = false;
        bool forceRebuild = false;
        bool fetchUnity = false;
        bool fetchDxvk = false;
        bool acceptUnityLicense = false;
        string gamePath = null;
        string dataDir = null;
        List<string> passthroughArgs = new();

        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            if (a.Equals("--prepare", StringComparison.OrdinalIgnoreCase))
            {
                prepareMode = true;
            }
            else if (a.Equals("--force", StringComparison.OrdinalIgnoreCase))
            {
                forceRebuild = true;
            }
            else if (a.Equals("--fetch-unity-runtime", StringComparison.OrdinalIgnoreCase))
            {
                fetchUnity = true;
            }
            else if (a.Equals("--fetch-dxvk", StringComparison.OrdinalIgnoreCase))
            {
                fetchDxvk = true;
            }
            else if (a.Equals("--accept-unity-license", StringComparison.OrdinalIgnoreCase))
            {
                acceptUnityLicense = true;
            }
            else if (a.StartsWith("--game=", StringComparison.OrdinalIgnoreCase))
            {
                gamePath = a["--game=".Length..].Trim('"');
            }
            else if (a.Equals("--game", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                gamePath = args[++i].Trim('"');
            }
            else if (a.StartsWith("--data=", StringComparison.OrdinalIgnoreCase))
            {
                dataDir = a["--data=".Length..].Trim('"');
            }
            else if (a.Equals("--data", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                dataDir = args[++i].Trim('"');
            }
            else if (a.Equals("--help", StringComparison.OrdinalIgnoreCase) || a.Equals("-h", StringComparison.OrdinalIgnoreCase))
            {
                PrintHelp();
                return ExitOk;
            }
            else
            {
                passthroughArgs.Add(a);
            }
        }

        if (string.IsNullOrWhiteSpace(dataDir))
        {
            string launcherData = Environment.GetEnvironmentVariable("RECOMPLAUNCHER_DATA");
            dataDir = !string.IsNullOrWhiteSpace(launcherData)
                ? launcherData.Trim('"')
                : Path.Combine(AppContext.BaseDirectory, "recompdata");
        }
        dataDir = Path.GetFullPath(dataDir);

        try
        {
            if (prepareMode)
            {
                return await RunPrepareAsync(gamePath, dataDir, forceRebuild, fetchUnity, fetchDxvk, acceptUnityLicense);
            }

            return await GameLauncher.RunAsync(dataDir, passthroughArgs);
        }
        catch (WrongGameException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return ExitWrongGame;
        }
        catch (MissingUnityRuntimeException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return ExitMissingUnityRuntime;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Fatal error: {ex.Message}");
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static async Task<int> RunPrepareAsync(
        string gamePath,
        string dataDir,
        bool forceRebuild,
        bool fetchUnity,
        bool fetchDxvk,
        bool acceptUnityLicense)
    {
        string buildDir = Path.Combine(dataDir, "build");
        string stampPath = Path.Combine(buildDir, "build-stamp.json");
        string playerExe = Path.Combine(buildDir, "KidoPlayer.exe");
        string keptDataMarker = Path.Combine(buildDir, "KidoPlayer_Data", "globalgamemanagers");
        string keptCSharpPath = Path.Combine(buildDir, "KidoPlayer_Data", "Managed", "Assembly-CSharp.dll");
        string currentRecompVer = typeof(Program).Assembly.GetName().Version?.ToString() ?? "1.1.0";

        bool hasGameArg = !string.IsNullOrWhiteSpace(gamePath);
        bool canRebuildFromKeptCopy = !hasGameArg && File.Exists(keptDataMarker) && File.Exists(keptCSharpPath);

        if (!hasGameArg && !canRebuildFromKeptCopy)
        {
            Console.Error.WriteLine("Missing required --game=<path> argument for --prepare (no kept build found).");
            return ExitWrongGame;
        }

        if (hasGameArg)
        {
            gamePath = Path.GetFullPath(gamePath);
        }

        long sourceSize = (hasGameArg && File.Exists(gamePath)) ? new FileInfo(gamePath).Length : 0L;
        string prevSourceName = "kept-copy";
        long prevSourceSize = 0L;
        int prevPipelineVersion = 0;

        if (File.Exists(stampPath))
        {
            try
            {
                BuildStamp existing = JsonSerializer.Deserialize<BuildStamp>(File.ReadAllText(stampPath));
                if (existing != null)
                {
                    if (!string.IsNullOrEmpty(existing.SourcePath)) prevSourceName = existing.SourcePath;
                    prevSourceSize = existing.SourceSize;
                    prevPipelineVersion = existing.PipelineVersion;

                    if (!forceRebuild &&
                        File.Exists(playerExe) &&
                        existing.PipelineVersion == BuildPipelineVersion &&
                        existing.RecompVersion == currentRecompVer &&
                        existing.TitleId == PkgExtractor.ExpectedTitleId &&
                        (sourceSize == 0 || existing.SourceSize == sourceSize))
                    {
                        ReportProgress(1.0, "Already built and up to date");
                        return ExitOk;
                    }
                }
            }
            catch { }
        }

        // Remove completion stamp before modifying build folder so an interrupted build never looks complete
        if (File.Exists(stampPath))
        {
            File.Delete(stampPath);
        }

        ReportProgress(0.01, "Preparing KIDO: Ride ON Time recompilation workspace");
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(Path.Combine(dataDir, "saves"));
        Directory.CreateDirectory(Path.Combine(dataDir, "logs"));
        IniFile.LoadOrCreateDefault(Path.Combine(dataDir, "settings.ini"));

        // 1. Ensure Unity 2017.4.17f1 Windows x64 Standalone runtime
        var runtimePaths = await UnityRuntimeFetcher.EnsureUnityRuntimeAsync(
            dataDir, fetchUnity, acceptUnityLicense, ReportProgress);

        string shimsDir = Path.Combine(AppContext.BaseDirectory, "shims");
        string classDataPath = Path.Combine(AppContext.BaseDirectory, "assets", "classdata.tpk");

        if (canRebuildFromKeptCopy)
        {
            // Fast rebuild from kept copy (keeps_copy: true) when updating KidoRecomp without the original PKG
            ReportProgress(0.60, "Updating Windows x64 Standalone runtime and PS4 shims from kept build");
            PkgExtractor.AssembleWindowsRuntime(buildDir, runtimePaths, shimsDir);

            if (prevPipelineVersion < BuildPipelineVersion)
            {
                ReportProgress(0.75, "Updating scene lighting metadata for AMD/D3D11 stability");
                AssetsPatcher.PatchAllSceneLighting(buildDir, classDataPath);
            }
        }
        else
        {
            // 2. Extract PS4 PKG / folder & assemble Windows Standalone layout
            PkgExtractor.ExtractAndAssembleBuild(gamePath, buildDir, runtimePaths, shimsDir, ReportProgress);

            // 3. Patch serialized assets & compile D3D11 shaders
            AssetsPatcher.PatchAllSerializedAssets(buildDir, classDataPath, ReportProgress);
        }

        // 4. Patch Assembly-CSharp.dll & MKGlowSystem.dll via Mono.Cecil
        ReportProgress(0.95, "Patching CIL assemblies for hybrid PC input and PS4 runtime shims");
        AssemblyPatcher.PatchGameAssemblies(Path.Combine(buildDir, "KidoPlayer_Data", "Managed"));

        // 5. Pre-cache DXVK if explicitly requested or needed for AMD GPU compatibility
        IniFile ini = IniFile.LoadOrCreateDefault(Path.Combine(dataDir, "settings.ini"));
        var (useDxvk, _) = DxvkManager.ResolveRenderer(ini.Get("Display/Renderer", "auto"));
        if (fetchDxvk || (useDxvk && fetchUnity))
        {
            try
            {
                await DxvkManager.EnsureCachedAsync(dataDir, ReportProgress);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Warning: failed to pre-download DXVK ({ex.Message}). Native D3D11 will be used as fallback.");
            }
        }

        // 6. Write completion build stamp
        BuildStamp stamp = new(
            PipelineVersion: BuildPipelineVersion,
            RecompVersion: currentRecompVer,
            TitleId: PkgExtractor.ExpectedTitleId,
            SourcePath: hasGameArg ? Path.GetFileName(gamePath) : prevSourceName,
            SourceSize: hasGameArg ? sourceSize : prevSourceSize,
            PreparedUtc: DateTime.UtcNow);

        File.WriteAllText(
            stampPath,
            JsonSerializer.Serialize(stamp, new JsonSerializerOptions { WriteIndented = true }));

        ReportProgress(1.0, "Build complete");
        return ExitOk;
    }

    public static void ReportProgress(double value, string step)
    {
        string formatted = Math.Clamp(value, 0.0, 1.0).ToString("0.###", CultureInfo.InvariantCulture);
        Console.WriteLine($"progress {formatted} {step}");
        Console.Out.Flush();
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
            KidoRecomp — Native Windows x64 RecompLauncher Port for KIDO: Ride ON Time (CUSA05942)

            Usage:
              Prepare Mode:
                KidoRecomp.exe --prepare --game=<CUSA05942.pkg|folder> [--data=<dir>] [--fetch-unity-runtime --accept-unity-license] [--fetch-dxvk] [--force]

              Play Mode:
                KidoRecomp.exe [--data=<dir>]
            """);
    }
}
