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

    private const int BuildPipelineVersion = 1;

    private sealed record BuildStamp(
        int PipelineVersion,
        string TitleId,
        string SourcePath,
        long SourceSize,
        DateTime PreparedUtc);

    public static async Task<int> Main(string[] args)
    {
        bool prepareMode = false;
        bool forceRebuild = false;
        bool fetchUnity = false;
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
            dataDir = Path.Combine(AppContext.BaseDirectory, "recompdata");
        }
        dataDir = Path.GetFullPath(dataDir);

        try
        {
            if (prepareMode)
            {
                return await RunPrepareAsync(gamePath, dataDir, forceRebuild, fetchUnity, acceptUnityLicense);
            }

            return GameLauncher.Run(dataDir, passthroughArgs);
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
        bool acceptUnityLicense)
    {
        if (string.IsNullOrWhiteSpace(gamePath))
        {
            Console.Error.WriteLine("Missing required --game=<path> argument for --prepare.");
            return ExitWrongGame;
        }

        gamePath = Path.GetFullPath(gamePath);
        string buildDir = Path.Combine(dataDir, "build");
        string stampPath = Path.Combine(buildDir, "build-stamp.json");
        string playerExe = Path.Combine(buildDir, "KidoPlayer.exe");

        long sourceSize = File.Exists(gamePath) ? new FileInfo(gamePath).Length : 0L;

        if (!forceRebuild && File.Exists(stampPath) && File.Exists(playerExe))
        {
            try
            {
                BuildStamp existing = JsonSerializer.Deserialize<BuildStamp>(File.ReadAllText(stampPath));
                if (existing != null &&
                    existing.PipelineVersion == BuildPipelineVersion &&
                    existing.TitleId == PkgExtractor.ExpectedTitleId &&
                    (sourceSize == 0 || existing.SourceSize == sourceSize))
                {
                    ReportProgress(1.0, "Already built and up to date");
                    return ExitOk;
                }
            }
            catch { }
        }

        ReportProgress(0.01, "Preparing KIDO: Ride ON Time recompilation workspace");
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(Path.Combine(dataDir, "saves"));
        Directory.CreateDirectory(Path.Combine(dataDir, "logs"));
        IniFile.LoadOrCreateDefault(Path.Combine(dataDir, "settings.ini"));

        // 1. Ensure Unity 2017.4.17f1 Windows x64 Standalone runtime
        var runtimePaths = await UnityRuntimeFetcher.EnsureUnityRuntimeAsync(
            dataDir, fetchUnity, acceptUnityLicense, ReportProgress);

        // 2. Extract PS4 PKG / folder & assemble Windows Standalone layout
        string shimsDir = Path.Combine(AppContext.BaseDirectory, "shims");
        string classDataPath = Path.Combine(AppContext.BaseDirectory, "assets", "classdata.tpk");

        PkgExtractor.ExtractAndAssembleBuild(gamePath, buildDir, runtimePaths, shimsDir, ReportProgress);

        // 3. Patch serialized assets & compile D3D11 shaders
        AssetsPatcher.PatchAllSerializedAssets(buildDir, classDataPath, ReportProgress);

        // 4. Patch Assembly-CSharp.dll via Mono.Cecil
        ReportProgress(0.95, "Patching CIL assemblies for hybrid PC input and PS4 runtime shims");
        AssemblyPatcher.PatchGameAssemblies(Path.Combine(buildDir, "KidoPlayer_Data", "Managed"));

        // 5. Write completion build stamp
        BuildStamp stamp = new(
            PipelineVersion: BuildPipelineVersion,
            TitleId: PkgExtractor.ExpectedTitleId,
            SourcePath: Path.GetFileName(gamePath),
            SourceSize: sourceSize,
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
                KidoRecomp.exe --prepare --game=<CUSA05942.pkg|folder> [--data=<dir>] [--fetch-unity-runtime --accept-unity-license] [--force]

              Play Mode:
                KidoRecomp.exe [--data=<dir>]
            """);
    }
}
