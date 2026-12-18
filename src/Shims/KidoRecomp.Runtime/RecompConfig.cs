using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace KidoRecomp.Runtime
{
    public static class RecompLog
    {
        private static readonly object LogLock = new object();
        private static string _logFilePath;

        private static string GetLogPath()
        {
            if (_logFilePath != null) return _logFilePath;

            string dataRoot = RecompConfig.GetDataRoot();
            string logsDir = Path.Combine(dataRoot, "logs");
            try
            {
                if (!Directory.Exists(logsDir))
                {
                    Directory.CreateDirectory(logsDir);
                }
            }
            catch { }
            _logFilePath = Path.Combine(logsDir, "kido_runtime.log");
            return _logFilePath;
        }

        public static void Info(string message)
        {
            Write("INFO", message);
            Debug.Log("[KidoRecomp] " + message);
        }

        public static void Warn(string message)
        {
            Write("WARN", message);
            Debug.LogWarning("[KidoRecomp] " + message);
        }

        public static void Error(string message)
        {
            Write("ERROR", message);
            Debug.LogError("[KidoRecomp] " + message);
        }

        private static void Write(string level, string message)
        {
            lock (LogLock)
            {
                try
                {
                    string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)
                        + " [" + level + "] " + message + Environment.NewLine;
                    File.AppendAllText(GetLogPath(), line, Encoding.UTF8);
                }
                catch { }
            }
        }
    }

    public enum PromptDeviceStyle
    {
        KeyboardMouse = 0,
        Xbox = 1,
        PlayStation = 2,
        Switch = 3
    }

    public enum PromptModeSetting
    {
        Auto = 0,
        KeyboardMouse = 1,
        Xbox = 2,
        PlayStation = 3,
        Switch = 4
    }

    public static class RecompConfig
    {
        public static bool Fullscreen { get; set; } = false;
        public static int Width { get; set; } = 1920;
        public static int Height { get; set; } = 1080;
        public static int TargetFps { get; set; } = 60;
        public static int VSyncCount { get; set; } = 1;
        public static bool VibrationEnabled { get; set; } = true;
        public static PromptModeSetting PromptMode { get; set; } = PromptModeSetting.Auto;
        public static bool SwapConfirmCancel { get; set; } = false;
        public static bool TrainerEnabled { get; set; } = true;
        public static bool StartWithGodMode { get; set; } = false;
        public static bool StartWithInfiniteSkills { get; set; } = false;
        public static bool StartWithAllWeapons { get; set; } = false;
        public static int PreferredPadIndex { get; private set; } = 0;
        public static PromptDeviceStyle? LauncherPadHint { get; private set; }
        public static bool IsBigPictureMode { get; private set; }

        public static KeyCode[] AttackKeys { get; private set; } = new[] { KeyCode.Mouse0, KeyCode.J };
        public static KeyCode[] Skill1Keys { get; private set; } = new[] { KeyCode.Alpha1, KeyCode.U };
        public static KeyCode[] Skill2Keys { get; private set; } = new[] { KeyCode.Alpha2, KeyCode.I };
        public static KeyCode[] Skill3Keys { get; private set; } = new[] { KeyCode.Alpha3, KeyCode.O };
        public static KeyCode[] Skill4Keys { get; private set; } = new[] { KeyCode.Alpha4, KeyCode.K };
        public static KeyCode[] DashKeys { get; private set; } = new[] { KeyCode.Space, KeyCode.L, KeyCode.LeftShift };
        public static KeyCode[] Weapon1Keys { get; private set; } = new[] { KeyCode.Q };
        public static KeyCode[] Weapon2Keys { get; private set; } = new[] { KeyCode.E };

        private static bool _loaded;

        private static string _cachedDataRoot;

        public static string GetDataRoot()
        {
            string dataRoot = Environment.GetEnvironmentVariable("KIDO_RECOMP_DATA");
            if (!string.IsNullOrEmpty(dataRoot)) return dataRoot;

            dataRoot = Environment.GetEnvironmentVariable("RECOMPLAUNCHER_DATA");
            if (!string.IsNullOrEmpty(dataRoot)) return dataRoot;

            if (!string.IsNullOrEmpty(_cachedDataRoot)) return _cachedDataRoot;

            // Unity 2017 embedded Mono returns null for AppDomain.CurrentDomain.BaseDirectory.
            // When KidoPlayer.exe is launched directly from <data>/build/, resolve <data> from
            // Application.dataPath or the shim assembly location (<data>/build/KidoPlayer_Data/Managed/).
            string resolved = ResolveFallbackDataRoot();
            _cachedDataRoot = resolved;
            return resolved;
        }

        private static string ResolveFallbackDataRoot()
        {
            try
            {
                string dp = Application.dataPath;
                if (!string.IsNullOrEmpty(dp))
                {
                    string buildDir = Path.GetDirectoryName(dp.TrimEnd('/', '\\'));
                    string fromBuild = MapDirToDataRoot(buildDir);
                    if (!string.IsNullOrEmpty(fromBuild)) return fromBuild;
                }
            }
            catch { }

            try
            {
                string asmLoc = typeof(RecompConfig).Assembly.Location;
                if (!string.IsNullOrEmpty(asmLoc))
                {
                    string managedDir = Path.GetDirectoryName(asmLoc);
                    string dataDir = !string.IsNullOrEmpty(managedDir) ? Path.GetDirectoryName(managedDir) : null;
                    string buildDir = !string.IsNullOrEmpty(dataDir) ? Path.GetDirectoryName(dataDir) : null;
                    string fromBuild = MapDirToDataRoot(buildDir);
                    if (!string.IsNullOrEmpty(fromBuild)) return fromBuild;
                }
            }
            catch { }

            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                if (!string.IsNullOrEmpty(baseDir))
                {
                    string fromBase = MapDirToDataRoot(baseDir);
                    if (!string.IsNullOrEmpty(fromBase)) return fromBase;
                }
            }
            catch { }

            try
            {
                string cwd = Environment.CurrentDirectory;
                if (!string.IsNullOrEmpty(cwd))
                {
                    string fromCwd = MapDirToDataRoot(cwd);
                    if (!string.IsNullOrEmpty(fromCwd)) return fromCwd;
                }
            }
            catch { }

            return "recompdata";
        }

        private static string MapDirToDataRoot(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return null;
            string trimmed = dir.TrimEnd('/', '\\');
            if (string.Equals(Path.GetFileName(trimmed), "build", StringComparison.OrdinalIgnoreCase))
            {
                string parent = Path.GetDirectoryName(trimmed);
                if (!string.IsNullOrEmpty(parent)) return parent;
            }
            return Path.Combine(trimmed, "recompdata");
        }

        public static void Load()
        {
            if (_loaded) return;
            _loaded = true;

            try
            {
                string padEnv = Environment.GetEnvironmentVariable("RECOMPLAUNCHER_PAD");
                if (!string.IsNullOrEmpty(padEnv))
                {
                    string pv = padEnv.Trim().ToLowerInvariant();
                    int padIdx;
                    if (pv == "playstation" || pv == "ps4" || pv == "ps5")
                    {
                        LauncherPadHint = PromptDeviceStyle.PlayStation;
                    }
                    else if (pv == "xbox")
                    {
                        LauncherPadHint = PromptDeviceStyle.Xbox;
                    }
                    else if (pv == "switch" || pv == "nintendo")
                    {
                        LauncherPadHint = PromptDeviceStyle.Switch;
                    }
                    else if (int.TryParse(pv, NumberStyles.Integer, CultureInfo.InvariantCulture, out padIdx) && padIdx >= 0 && padIdx <= 3)
                    {
                        PreferredPadIndex = padIdx;
                    }
                }

                Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                string iniPath = Path.Combine(GetDataRoot(), "settings.ini");
                if (File.Exists(iniPath))
                {
                    string[] lines = File.ReadAllLines(iniPath, Encoding.UTF8);
                    string currentSection = "";
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i].Trim();
                        if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
                        if (line[0] == '[' && line[line.Length - 1] == ']')
                        {
                            currentSection = line.Substring(1, line.Length - 2).Trim();
                            continue;
                        }
                        int eq = line.IndexOf('=');
                        if (eq > 0)
                        {
                            string k = line.Substring(0, eq).Trim();
                            string v = line.Substring(eq + 1).Trim();
                            string fullKey = currentSection.Length > 0 ? (currentSection + "/" + k) : k;
                            values[fullKey] = v;
                        }
                    }
                }

                string fsVal;
                if (values.TryGetValue("Display/Fullscreen", out fsVal))
                {
                    Fullscreen = string.Equals(fsVal, "true", StringComparison.OrdinalIgnoreCase) || fsVal == "1";
                }

                string modeEnv = Environment.GetEnvironmentVariable("RECOMPLAUNCHER_MODE");
                if (!string.IsNullOrEmpty(modeEnv) && string.Equals(modeEnv.Trim(), "bigpicture", StringComparison.OrdinalIgnoreCase))
                {
                    IsBigPictureMode = true;
                    if (!values.ContainsKey("Display/Fullscreen"))
                    {
                        Fullscreen = true;
                    }
                }

                string resVal;
                if (values.TryGetValue("Display/Resolution", out resVal))
                {
                    int xIdx = resVal.IndexOf('x');
                    if (xIdx < 0) xIdx = resVal.IndexOf('X');
                    if (xIdx > 0)
                    {
                        int w, h;
                        if (int.TryParse(resVal.Substring(0, xIdx).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out w) &&
                            int.TryParse(resVal.Substring(xIdx + 1).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out h) &&
                            w >= 640 && h >= 360)
                        {
                            Width = w;
                            Height = h;
                        }
                    }
                }

                string fpsVal;
                if (values.TryGetValue("Display/TargetFPS", out fpsVal))
                {
                    int fps;
                    if (int.TryParse(fpsVal, NumberStyles.Integer, CultureInfo.InvariantCulture, out fps))
                    {
                        TargetFps = fps <= 0 ? -1 : fps;
                    }
                }

                string vsyncVal;
                if (values.TryGetValue("Display/VSync", out vsyncVal))
                {
                    int vs;
                    if (int.TryParse(vsyncVal, NumberStyles.Integer, CultureInfo.InvariantCulture, out vs))
                    {
                        VSyncCount = vs > 0 ? 1 : 0;
                    }
                }

                string vibVal;
                if (values.TryGetValue("Input/Vibration", out vibVal))
                {
                    VibrationEnabled = string.Equals(vibVal, "true", StringComparison.OrdinalIgnoreCase) || vibVal == "1";
                }

                string promptVal;
                if (values.TryGetValue("Input/Prompts", out promptVal) && !string.IsNullOrEmpty(promptVal))
                {
                    string pv = promptVal.Trim().ToLowerInvariant();
                    if (pv == "kbm" || pv == "keyboard" || pv == "mouse")
                        PromptMode = PromptModeSetting.KeyboardMouse;
                    else if (pv == "xbox" || pv == "xinput")
                        PromptMode = PromptModeSetting.Xbox;
                    else if (pv == "ps" || pv == "ps4" || pv == "ps5" || pv == "playstation" || pv == "dualshock" || pv == "dualsense")
                        PromptMode = PromptModeSetting.PlayStation;
                    else if (pv == "switch" || pv == "nintendo" || pv == "nx")
                        PromptMode = PromptModeSetting.Switch;
                    else
                        PromptMode = PromptModeSetting.Auto;
                }

                string swapVal;
                if (values.TryGetValue("Input/SwapConfirmCancel", out swapVal))
                {
                    SwapConfirmCancel = string.Equals(swapVal, "true", StringComparison.OrdinalIgnoreCase) || swapVal == "1";
                }

                string trainerVal;
                if (values.TryGetValue("Trainer/Enabled", out trainerVal))
                {
                    TrainerEnabled = !(string.Equals(trainerVal, "false", StringComparison.OrdinalIgnoreCase) || trainerVal == "0");
                }

                string godVal;
                if (values.TryGetValue("Trainer/GodMode", out godVal))
                {
                    StartWithGodMode = string.Equals(godVal, "true", StringComparison.OrdinalIgnoreCase) || godVal == "1";
                }

                string infSkillVal;
                if (values.TryGetValue("Trainer/InfiniteSkills", out infSkillVal))
                {
                    StartWithInfiniteSkills = string.Equals(infSkillVal, "true", StringComparison.OrdinalIgnoreCase) || infSkillVal == "1";
                }

                string allWepVal;
                if (values.TryGetValue("Trainer/UnlockAllWeapons", out allWepVal))
                {
                    StartWithAllWeapons = string.Equals(allWepVal, "true", StringComparison.OrdinalIgnoreCase) || allWepVal == "1";
                }

                AttackKeys = ParseKeyList(values, "Key/Attack", AttackKeys);
                Skill1Keys = ParseKeyList(values, "Key/Skill1", Skill1Keys);
                Skill2Keys = ParseKeyList(values, "Key/Skill2", Skill2Keys);
                Skill3Keys = ParseKeyList(values, "Key/Skill3", Skill3Keys);
                Skill4Keys = ParseKeyList(values, "Key/Skill4", Skill4Keys);
                DashKeys = ParseKeyList(values, "Key/Dash", DashKeys);
                Weapon1Keys = ParseKeyList(values, "Key/Weapon1", Weapon1Keys);
                Weapon2Keys = ParseKeyList(values, "Key/Weapon2", Weapon2Keys);
            }
            catch (Exception ex)
            {
                RecompLog.Warn("Failed to parse settings.ini: " + ex.Message);
            }
        }

        private static KeyCode[] ParseKeyList(Dictionary<string, string> values, string keyName, KeyCode[] fallback)
        {
            string raw;
            if (!values.TryGetValue(keyName, out raw) || string.IsNullOrEmpty(raw))
            {
                return fallback;
            }

            string[] tokens = raw.Split('|', ',');
            List<KeyCode> parsed = new List<KeyCode>();
            for (int i = 0; i < tokens.Length; i++)
            {
                string tok = tokens[i].Trim();
                if (tok.Length == 0) continue;
                KeyCode kc = ParseSingleKeyToken(tok);
                if (kc != KeyCode.None) parsed.Add(kc);
            }
            return parsed.Count > 0 ? parsed.ToArray() : fallback;
        }

        private static KeyCode ParseSingleKeyToken(string tok)
        {
            if (tok.Length == 1 && tok[0] >= '0' && tok[0] <= '9')
            {
                return (KeyCode)((int)KeyCode.Alpha0 + (tok[0] - '0'));
            }

            switch (tok.ToLowerInvariant())
            {
                case "mouse left":
                case "mouseleft":
                case "lmb":
                    return KeyCode.Mouse0;
                case "mouse right":
                case "mouseright":
                case "rmb":
                    return KeyCode.Mouse1;
                case "mouse middle":
                case "mousemiddle":
                case "mmb":
                    return KeyCode.Mouse2;
                case "mouse 4":
                    return KeyCode.Mouse3;
                case "mouse 5":
                    return KeyCode.Mouse4;
                case "enter":
                    return KeyCode.Return;
                case "shift":
                    return KeyCode.LeftShift;
                case "ctrl":
                case "control":
                    return KeyCode.LeftControl;
                case "alt":
                    return KeyCode.LeftAlt;
                case "up":
                    return KeyCode.UpArrow;
                case "down":
                    return KeyCode.DownArrow;
                case "left":
                    return KeyCode.LeftArrow;
                case "right":
                    return KeyCode.RightArrow;
            }

            try
            {
                return (KeyCode)Enum.Parse(typeof(KeyCode), tok, true);
            }
            catch
            {
                return KeyCode.None;
            }
        }
    }
}
