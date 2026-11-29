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

            string dataRoot = Environment.GetEnvironmentVariable("KIDO_RECOMP_DATA");
            if (string.IsNullOrEmpty(dataRoot))
            {
                dataRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "recompdata");
            }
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

    public static class RecompConfig
    {
        public static bool Fullscreen { get; set; } = false;
        public static int Width { get; set; } = 1920;
        public static int Height { get; set; } = 1080;
        public static int TargetFps { get; set; } = 60;
        public static int VSyncCount { get; set; } = 1;
        public static bool VibrationEnabled { get; set; } = true;
        public static int PreferredPadIndex { get; private set; } = 0;

        public static KeyCode[] AttackKeys { get; private set; } = new[] { KeyCode.Mouse0, KeyCode.J };
        public static KeyCode[] Skill1Keys { get; private set; } = new[] { KeyCode.Alpha1, KeyCode.U };
        public static KeyCode[] Skill2Keys { get; private set; } = new[] { KeyCode.Alpha2, KeyCode.I };
        public static KeyCode[] Skill3Keys { get; private set; } = new[] { KeyCode.Alpha3, KeyCode.O };
        public static KeyCode[] Skill4Keys { get; private set; } = new[] { KeyCode.Alpha4, KeyCode.K };
        public static KeyCode[] DashKeys { get; private set; } = new[] { KeyCode.Space, KeyCode.L, KeyCode.LeftShift };
        public static KeyCode[] Weapon1Keys { get; private set; } = new[] { KeyCode.Q };
        public static KeyCode[] Weapon2Keys { get; private set; } = new[] { KeyCode.E };

        private static bool _loaded;

        public static string GetDataRoot()
        {
            string dataRoot = Environment.GetEnvironmentVariable("KIDO_RECOMP_DATA");
            if (string.IsNullOrEmpty(dataRoot))
            {
                dataRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "recompdata");
            }
            return dataRoot;
        }

        public static void Load()
        {
            if (_loaded) return;
            _loaded = true;

            try
            {
                string padEnv = Environment.GetEnvironmentVariable("RECOMPLAUNCHER_PAD");
                int padIdx;
                if (!string.IsNullOrEmpty(padEnv) && int.TryParse(padEnv.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out padIdx))
                {
                    if (padIdx >= 0 && padIdx <= 3) PreferredPadIndex = padIdx;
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
                try
                {
                    KeyCode kc = (KeyCode)Enum.Parse(typeof(KeyCode), tok, true);
                    if (kc != KeyCode.None) parsed.Add(kc);
                }
                catch { }
            }
            return parsed.Count > 0 ? parsed.ToArray() : fallback;
        }
    }
}
