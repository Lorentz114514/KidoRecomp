using System.Runtime.Versioning;
using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace KidoRecomp;

[SupportedOSPlatform("windows")]
public static class AssetsPatcher
{
    private const uint TargetPlatformStandaloneWin64 = 19u;
    private const int ClassIdShader = 48;
    private const int ClassIdPlayerSettings = 129;
    private const int ClassIdUnityConnectSettings = 310;

    public static void PatchAllSerializedAssets(string buildDir, string classDataTpkPath, Action<double, string> reportProgress)
    {
        string dataDir = Path.Combine(buildDir, "KidoPlayer_Data");
        if (!File.Exists(classDataTpkPath))
        {
            throw new FileNotFoundException($"classdata.tpk not found at {classDataTpkPath}");
        }

        List<string> targetFiles = new();
        string ggm = Path.Combine(dataDir, "globalgamemanagers");
        string ggmAssets = Path.Combine(dataDir, "globalgamemanagers.assets");
        string resAssets = Path.Combine(dataDir, "resources.assets");
        string ube = Path.Combine(dataDir, "Resources", "unity_builtin_extra");

        if (File.Exists(ggm)) targetFiles.Add(ggm);
        if (File.Exists(ggmAssets)) targetFiles.Add(ggmAssets);
        if (File.Exists(ube)) targetFiles.Add(ube);
        if (File.Exists(resAssets)) targetFiles.Add(resAssets);

        foreach (string f in Directory.GetFiles(dataDir, "level*"))
        {
            string name = Path.GetFileName(f);
            if (!name.EndsWith(".resS", StringComparison.OrdinalIgnoreCase) &&
                !name.EndsWith(".resource", StringComparison.OrdinalIgnoreCase))
            {
                targetFiles.Add(f);
            }
        }

        foreach (string f in Directory.GetFiles(dataDir, "sharedassets*.assets"))
        {
            targetFiles.Add(f);
        }

        int patchedShadersTotal = 0;
        for (int i = 0; i < targetFiles.Count; i++)
        {
            string filePath = targetFiles[i];
            string shortName = Path.GetFileName(filePath);
            double frac = (double)i / targetFiles.Count;
            reportProgress(0.66 + frac * 0.26, $"Patching {shortName} for Windows x64 D3D11");

            patchedShadersTotal += PatchSingleSerializedFile(filePath, classDataTpkPath);
        }

        reportProgress(0.93, $"Patched {targetFiles.Count} asset containers and compiled {patchedShadersTotal} D3D11 shaders");
    }

    private static int PatchSingleSerializedFile(string filePath, string classDataTpkPath)
    {
        AssetsManager am = new();
        am.LoadClassPackage(classDataTpkPath);

        int shadersPatched = 0;
        string tmpPath = filePath + ".win64tmp";

        try
        {
            AssetsFileInstance inst = am.LoadAssetsFile(filePath, loadDeps: false);
            AssetsFile afile = inst.file;
            am.LoadClassDatabaseFromPackage(afile.Metadata.UnityVersion);

            afile.Metadata.TargetPlatform = TargetPlatformStandaloneWin64;

            // 1. Patch PlayerSettings (in globalgamemanagers)
            foreach (AssetFileInfo psInfo in afile.GetAssetsOfType(ClassIdPlayerSettings))
            {
                AssetTypeValueField ps = am.GetBaseField(inst, psInfo);
                SetIfPresent(ps, "displayResolutionDialog", 0);
                SetIfPresent(ps, "resizableWindow", true);
                SetIfPresent(ps, "runInBackground", true);
                SetIfPresent(ps, "visibleInBackground", true);
                SetIfPresent(ps, "allowFullscreenSwitch", true);
                SetIfPresent(ps, "d3d11FullscreenMode", 1); // Fullscreen Window (borderless)
                SetIfPresent(ps, "defaultIsNativeResolution", false);
                SetIfPresent(ps, "defaultScreenWidth", 1920);
                SetIfPresent(ps, "defaultScreenHeight", 1080);
                SetIfPresent(ps, "usePlayerLog", true);
                psInfo.SetNewData(ps);
            }

            // 2. Rebuild UnityConnectSettings (stripped to 16 bytes on PS4, larger on StandaloneWindows64)
            foreach (AssetFileInfo ucInfo in afile.GetAssetsOfType(ClassIdUnityConnectSettings))
            {
                AssetTypeTemplateField tmpl = am.CreateTemplateBaseField(inst, ClassIdUnityConnectSettings);
                AssetTypeValueField freshUc = ValueBuilder.DefaultValueFieldFromTemplate(tmpl);
                SetIfPresent(freshUc, "m_Enabled", false);
                ucInfo.SetNewData(freshUc);
            }

            // 3. Patch all Shaders (compile native D3D11 DXBC + 2017.4 ShaderSubProgram metadata)
            foreach (AssetFileInfo shaderInfo in afile.GetAssetsOfType(ClassIdShader))
            {
                AssetTypeValueField shaderBase = am.GetBaseField(inst, shaderInfo);
                D3D11ShaderCompiler.PatchShaderAsset(shaderBase);
                shaderInfo.SetNewData(shaderBase);
                shadersPatched++;
            }

            using (FileStream outFs = new(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 131072))
            using (AssetsFileWriter writer = new(outFs))
            {
                afile.Write(writer, 0);
            }
        }
        finally
        {
            am.UnloadAll(unloadClassData: true);
        }

        File.Move(tmpPath, filePath, overwrite: true);
        return shadersPatched;
    }

    private static void SetIfPresent(AssetTypeValueField parent, string fieldName, int value)
    {
        var f = parent[fieldName];
        if (!f.IsDummy) f.AsInt = value;
    }

    private static void SetIfPresent(AssetTypeValueField parent, string fieldName, bool value)
    {
        var f = parent[fieldName];
        if (!f.IsDummy) f.AsBool = value;
    }
}
