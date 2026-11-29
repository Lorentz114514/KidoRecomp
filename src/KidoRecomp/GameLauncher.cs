using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace KidoRecomp;

[SupportedOSPlatform("windows")]
public static class GameLauncher
{
    public static int Run(string dataDir, IReadOnlyList<string> passthroughArgs)
    {
        string buildDir = Path.Combine(dataDir, "build");
        string stampPath = Path.Combine(buildDir, "build-stamp.json");
        string playerExe = Path.Combine(buildDir, "KidoPlayer.exe");

        if (!File.Exists(stampPath) || !File.Exists(playerExe))
        {
            Console.Error.WriteLine("Game files have not been built yet. Run KidoRecomp.exe --prepare --game=<path> first.");
            return Program.ExitNotPrepared;
        }

        string savesDir = Path.Combine(dataDir, "saves");
        string logsDir = Path.Combine(dataDir, "logs");
        Directory.CreateDirectory(savesDir);
        Directory.CreateDirectory(logsDir);

        string settingsPath = Path.Combine(dataDir, "settings.ini");
        IniFile ini = IniFile.LoadOrCreateDefault(settingsPath);

        (int width, int height) = ini.GetResolution("Display/Resolution", 1920, 1080);
        bool fullscreen = ini.GetBool("Display/Fullscreen", false);

        string modeEnv = Environment.GetEnvironmentVariable("RECOMPLAUNCHER_MODE");
        if (string.Equals(modeEnv, "bigpicture", StringComparison.OrdinalIgnoreCase))
        {
            fullscreen = true;
        }

        string playerLogPath = Path.Combine(logsDir, "unity_player.log");

        ProcessStartInfo psi = new()
        {
            FileName = playerExe,
            WorkingDirectory = buildDir,
            UseShellExecute = false
        };

        psi.Environment["KIDO_RECOMP_DATA"] = Path.GetFullPath(dataDir);

        psi.ArgumentList.Add("-silent-crashes");
        psi.ArgumentList.Add("-screen-width");
        psi.ArgumentList.Add(width.ToString());
        psi.ArgumentList.Add("-screen-height");
        psi.ArgumentList.Add(height.ToString());
        psi.ArgumentList.Add("-screen-fullscreen");
        psi.ArgumentList.Add(fullscreen ? "1" : "0");
        psi.ArgumentList.Add("-logFile");
        psi.ArgumentList.Add(playerLogPath);

        foreach (string extra in passthroughArgs)
        {
            psi.ArgumentList.Add(extra);
        }

        using Process proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to launch KidoPlayer.exe.");
        using IntPtrHolder jobHandle = TryAssignKillOnCloseJob(proc.Handle);

        proc.WaitForExit();
        return proc.ExitCode;
    }

    private sealed class IntPtrHolder(IntPtr handle) : IDisposable
    {
        public void Dispose()
        {
            if (handle != IntPtr.Zero) CloseHandle(handle);
        }
    }

    private static IntPtrHolder TryAssignKillOnCloseJob(IntPtr processHandle)
    {
        if (!OperatingSystem.IsWindows()) return new IntPtrHolder(IntPtr.Zero);

        IntPtr job = CreateJobObjectW(IntPtr.Zero, null);
        if (job == IntPtr.Zero) return new IntPtrHolder(IntPtr.Zero);

        JOBOBJECT_EXTENDED_LIMIT_INFORMATION info = new();
        info.BasicLimitInformation.LimitFlags = 0x00002000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE

        int length = Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
        if (SetInformationJobObject(job, 9, ref info, (uint)length))
        {
            AssignProcessToJobObject(job, processHandle);
        }

        return new IntPtrHolder(job);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize;
        public nuint MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_COUNTERS
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
        public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public nuint ProcessMemoryLimit;
        public nuint JobMemoryLimit;
        public nuint PeakProcessMemoryUsed;
        public nuint PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObjectW(IntPtr lpJobAttributes, string lpName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(IntPtr hJob, int infoClass, ref JOBOBJECT_EXTENDED_LIMIT_INFORMATION lpJobObjectInfo, uint cbJobObjectInfoLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);
}
