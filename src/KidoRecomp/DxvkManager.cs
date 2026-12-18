using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace KidoRecomp;

[SupportedOSPlatform("windows")]
public static class DxvkManager
{
    public const string DxvkVersion = "3.2.1";
    private const string DxvkTarGzUrl = "https://github.com/doitsujin/dxvk/releases/download/v3.2.1/dxvk-3.2.1.tar.gz";
    private const string ExpectedSha256 = "18798917339c189a6b310f7f72a52fb85bbffc3b2c947b7934b5d271e522405c";
    private const string ManagedMarkerFile = ".kido-dxvk-managed";

    private const uint VendorIdAmd = 0x1002;
    private const uint VendorIdMicrosoft = 0x1414;
    private const uint DxgiAdapterFlagSoftware = 2;

    private static readonly Guid IidIdxgifactory1 = new("770aae78-f26f-4dba-a829-253c83d1b387");

    public sealed record GpuInfo(bool IsAmdPrimary, uint VendorId, string AdapterName, ulong DedicatedVramBytes);

    public static (bool UseDxvk, string Reason) ResolveRenderer(string settingValue)
    {
        string mode = (settingValue ?? "auto").Trim().ToLowerInvariant();
        if (mode is "d3d11" or "dx11" or "native")
        {
            return (false, "Renderer=d3d11 (user selected native Direct3D 11)");
        }
        if (mode is "dxvk" or "vulkan" or "vk")
        {
            return (true, "Renderer=dxvk (user selected Vulkan via DXVK)");
        }

        if (IsRunningUnderWine())
        {
            return (false, "Renderer=auto (Wine/Proton detected; using host D3D11/DXVK)");
        }
        if (!HasSystemVulkanLoader())
        {
            return (false, "Renderer=auto (vulkan-1.dll not found; using native Direct3D 11)");
        }

        GpuInfo gpu = DetectPrimaryHardwareGpu();
        if (gpu.IsAmdPrimary)
        {
            return (true, $"Renderer=auto (AMD GPU '{gpu.AdapterName}' detected; using Vulkan via DXVK to avoid amdxx64.dll DX11 crash)");
        }

        return (false, $"Renderer=auto (primary GPU '{gpu.AdapterName}', vendor 0x{gpu.VendorId:X4}; using native Direct3D 11)");
    }

    public static async Task<bool> ApplyToBuildAsync(
        string dataDir,
        string buildDir,
        bool useDxvk,
        bool allowDownload,
        Action<string> log)
    {
        string dstD3d11 = Path.Combine(buildDir, "d3d11.dll");
        string dstDxgi = Path.Combine(buildDir, "dxgi.dll");
        string markerPath = Path.Combine(buildDir, ManagedMarkerFile);
        bool isManaged = File.Exists(markerPath);

        if (!useDxvk)
        {
            if (isManaged)
            {
                TryDeleteFile(dstD3d11);
                TryDeleteFile(dstDxgi);
                TryDeleteFile(markerPath);
                log?.Invoke("Removed managed DXVK DLLs from build folder; using native Direct3D 11.");
            }
            return File.Exists(dstD3d11) && File.Exists(dstDxgi);
        }

        if (!isManaged && File.Exists(dstD3d11) && File.Exists(dstDxgi))
        {
            log?.Invoke("Using existing user-provided d3d11.dll / dxgi.dll in build folder.");
            return true;
        }

        string cacheDir = GetCacheDir(dataDir);
        string srcD3d11 = Path.Combine(cacheDir, "d3d11.dll");
        string srcDxgi = Path.Combine(cacheDir, "dxgi.dll");

        if (!IsCacheComplete(srcD3d11, srcDxgi))
        {
            if (!allowDownload)
            {
                log?.Invoke("DXVK is not cached and download is disabled; falling back to native Direct3D 11.");
                return false;
            }

            log?.Invoke($"Downloading DXVK v{DxvkVersion} from GitHub...");
            bool ok = await EnsureCachedAsync(dataDir);
            if (!ok)
            {
                log?.Invoke("DXVK cache incomplete after download; falling back to native Direct3D 11.");
                return false;
            }
        }

        bool needsCopy = !isManaged || !File.Exists(dstD3d11) || !File.Exists(dstDxgi);
        if (!needsCopy)
        {
            try
            {
                string installedVer = File.ReadAllText(markerPath, Encoding.UTF8).Trim();
                needsCopy = !string.Equals(installedVer, DxvkVersion, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                needsCopy = true;
            }
        }

        if (needsCopy)
        {
            File.Copy(srcD3d11, dstD3d11, overwrite: true);
            File.Copy(srcDxgi, dstDxgi, overwrite: true);
            File.WriteAllText(markerPath, DxvkVersion, new UTF8Encoding(false));
            log?.Invoke($"Installed managed DXVK v{DxvkVersion} (d3d11.dll + dxgi.dll) into {buildDir}");
        }

        return true;
    }

    public static async Task<bool> EnsureCachedAsync(string dataDir, Action<double, string> reportProgress = null)
    {
        string cacheDir = GetCacheDir(dataDir);
        string dstD3d11 = Path.Combine(cacheDir, "d3d11.dll");
        string dstDxgi = Path.Combine(cacheDir, "dxgi.dll");
        if (IsCacheComplete(dstD3d11, dstDxgi))
        {
            return true;
        }

        Directory.CreateDirectory(cacheDir);
        string archivePath = Path.Combine(dataDir, "cache", $"dxvk-{DxvkVersion}.tar.gz");
        string partPath = archivePath + ".part";

        reportProgress?.Invoke(0.96, $"Downloading DXVK v{DxvkVersion} Vulkan compatibility layer (~18 MB)");
        using (HttpClient client = new() { Timeout = TimeSpan.FromMinutes(10) })
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"KidoRecomp/{DxvkVersion}");
            using HttpResponseMessage response = await client.GetAsync(DxvkTarGzUrl, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();

            await using Stream netStream = await response.Content.ReadAsStreamAsync();
            await using FileStream outStream = new(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 131072, useAsync: true);
            await netStream.CopyToAsync(outStream);
        }

        reportProgress?.Invoke(0.98, $"Verifying DXVK v{DxvkVersion} SHA-256 checksum");
        string actualSha = ComputeSha256Hex(partPath);
        if (!actualSha.Equals(ExpectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            TryDeleteFile(partPath);
            throw new InvalidDataException($"DXVK v{DxvkVersion} SHA-256 mismatch (expected {ExpectedSha256}, got {actualSha}).");
        }

        File.Move(partPath, archivePath, overwrite: true);

        reportProgress?.Invoke(0.99, $"Extracting DXVK v{DxvkVersion} x64 DLLs");
        bool gotD3d11 = false;
        bool gotDxgi = false;
        await using (FileStream fs = File.OpenRead(archivePath))
        await using (GZipStream gz = new(fs, CompressionMode.Decompress))
        await using (TarReader tar = new(gz))
        {
            TarEntry entry;
            while ((entry = await tar.GetNextEntryAsync()) != null)
            {
                if (entry.EntryType != TarEntryType.RegularFile && entry.EntryType != TarEntryType.V7RegularFile)
                {
                    continue;
                }
                string normalized = (entry.Name ?? "").Replace('\\', '/');
                if (normalized.EndsWith("/x64/d3d11.dll", StringComparison.OrdinalIgnoreCase))
                {
                    await entry.ExtractToFileAsync(dstD3d11 + ".tmp", overwrite: true);
                    File.Move(dstD3d11 + ".tmp", dstD3d11, overwrite: true);
                    gotD3d11 = true;
                }
                else if (normalized.EndsWith("/x64/dxgi.dll", StringComparison.OrdinalIgnoreCase))
                {
                    await entry.ExtractToFileAsync(dstDxgi + ".tmp", overwrite: true);
                    File.Move(dstDxgi + ".tmp", dstDxgi, overwrite: true);
                    gotDxgi = true;
                }
                if (gotD3d11 && gotDxgi) break;
            }
        }

        TryDeleteFile(archivePath);
        return IsCacheComplete(dstD3d11, dstDxgi);
    }

    public static unsafe GpuInfo DetectPrimaryHardwareGpu()
    {
        nint dxgiLib = 0;
        nint factory = 0;
        try
        {
            string sysDxgi = Path.Combine(Environment.SystemDirectory, "dxgi.dll");
            if (!NativeLibrary.TryLoad(sysDxgi, out dxgiLib) ||
                !NativeLibrary.TryGetExport(dxgiLib, "CreateDXGIFactory1", out nint createFnPtr))
            {
                return new GpuInfo(false, 0, "unknown", 0);
            }

            Guid iid = IidIdxgifactory1;
            var createFactory = (delegate* unmanaged[Stdcall]<Guid*, nint*, int>)createFnPtr;
            if (createFactory(&iid, &factory) < 0 || factory == 0)
            {
                return new GpuInfo(false, 0, "unknown", 0);
            }

            nint* factoryVtbl = *(nint**)factory;
            var enumAdapters1 = (delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)factoryVtbl[12];

            uint bestVendor = 0;
            string bestName = "unknown";
            ulong bestVram = 0;
            bool foundAny = false;

            byte* descBuf = stackalloc byte[312]; // sizeof(DXGI_ADAPTER_DESC1) on x64
            for (uint i = 0; i < 16; i++)
            {
                nint adapter = 0;
                if (enumAdapters1(factory, i, &adapter) < 0 || adapter == 0) break;

                try
                {
                    nint* adapterVtbl = *(nint**)adapter;
                    var getDesc1 = (delegate* unmanaged[Stdcall]<nint, void*, int>)adapterVtbl[10];
                    if (getDesc1(adapter, descBuf) >= 0)
                    {
                        uint vendorId = *(uint*)(descBuf + 0x100);
                        ulong dedicatedVram = *(ulong*)(descBuf + 0x110);
                        uint flags = *(uint*)(descBuf + 0x130);

                        if ((flags & DxgiAdapterFlagSoftware) != 0 || vendorId == VendorIdMicrosoft)
                        {
                            continue;
                        }

                        if (!foundAny || dedicatedVram > bestVram)
                        {
                            foundAny = true;
                            bestVendor = vendorId;
                            bestVram = dedicatedVram;
                            bestName = (Marshal.PtrToStringUni((nint)descBuf, 128) ?? "unknown").TrimEnd('\0');
                        }
                    }
                }
                finally
                {
                    nint* adapterVtbl = *(nint**)adapter;
                    var release = (delegate* unmanaged[Stdcall]<nint, uint>)adapterVtbl[2];
                    release(adapter);
                }
            }

            return new GpuInfo(bestVendor == VendorIdAmd, bestVendor, bestName.Trim(), bestVram);
        }
        catch
        {
            return new GpuInfo(false, 0, "unknown", 0);
        }
        finally
        {
            if (factory != 0)
            {
                nint* factoryVtbl = *(nint**)factory;
                var release = (delegate* unmanaged[Stdcall]<nint, uint>)factoryVtbl[2];
                release(factory);
            }
            if (dxgiLib != 0)
            {
                NativeLibrary.Free(dxgiLib);
            }
        }
    }

    private static bool IsRunningUnderWine()
    {
        try
        {
            if (NativeLibrary.TryLoad("ntdll.dll", out nint ntdll))
            {
                try
                {
                    return NativeLibrary.TryGetExport(ntdll, "wine_get_version", out _);
                }
                finally
                {
                    NativeLibrary.Free(ntdll);
                }
            }
        }
        catch { }
        return false;
    }

    private static bool HasSystemVulkanLoader()
    {
        try
        {
            return File.Exists(Path.Combine(Environment.SystemDirectory, "vulkan-1.dll"));
        }
        catch
        {
            return false;
        }
    }

    private static string GetCacheDir(string dataDir) => Path.Combine(dataDir, "cache", $"dxvk-{DxvkVersion}");

    private static bool IsCacheComplete(string d3d11Path, string dxgiPath)
    {
        return File.Exists(d3d11Path) && new FileInfo(d3d11Path).Length > 100_000 &&
               File.Exists(dxgiPath) && new FileInfo(dxgiPath).Length > 100_000;
    }

    private static string ComputeSha256Hex(string filePath)
    {
        using FileStream fs = File.OpenRead(filePath);
        byte[] hash = SHA256.HashData(fs);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch { }
    }
}
