using System.Globalization;
using System.Text;

namespace KidoRecomp;

public sealed class IniFile
{
    private readonly Dictionary<string, string> _entries = new(StringComparer.OrdinalIgnoreCase);

    public string Get(string key, string fallback = "")
    {
        return _entries.TryGetValue(key, out string val) ? val : fallback;
    }

    public bool GetBool(string key, bool fallback = false)
    {
        if (!_entries.TryGetValue(key, out string val)) return fallback;
        return val.Equals("true", StringComparison.OrdinalIgnoreCase) || val == "1";
    }

    public int GetInt(string key, int fallback = 0)
    {
        if (!_entries.TryGetValue(key, out string val)) return fallback;
        return int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : fallback;
    }

    public (int Width, int Height) GetResolution(string key, int defaultWidth = 1920, int defaultHeight = 1080)
    {
        if (_entries.TryGetValue(key, out string val))
        {
            int idx = val.IndexOf('x', StringComparison.OrdinalIgnoreCase);
            if (idx > 0 &&
                int.TryParse(val[..idx].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int w) &&
                int.TryParse(val[(idx + 1)..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int h) &&
                w >= 640 && h >= 360)
            {
                return (w, h);
            }
        }
        return (defaultWidth, defaultHeight);
    }

    public static IniFile LoadOrCreateDefault(string path)
    {
        if (!File.Exists(path))
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, GetDefaultIniContent(), new UTF8Encoding(false));
        }

        IniFile ini = new();
        string currentSection = "";
        foreach (string rawLine in File.ReadAllLines(path, Encoding.UTF8))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
            if (line[0] == '[' && line[^1] == ']')
            {
                currentSection = line[1..^1].Trim();
                continue;
            }
            int eq = line.IndexOf('=');
            if (eq > 0)
            {
                string k = line[..eq].Trim();
                string v = line[(eq + 1)..].Trim();
                string full = currentSection.Length > 0 ? $"{currentSection}/{k}" : k;
                ini._entries[full] = v;
            }
        }
        return ini;
    }

    private static string GetDefaultIniContent() => """
        [Display]
        Fullscreen=false
        Resolution=1920x1080
        TargetFPS=60
        VSync=1
        Renderer=auto

        [Input]
        Vibration=true
        Prompts=auto
        SwapConfirmCancel=false

        [Key]
        Attack=Mouse0|J
        Skill1=Alpha1|U
        Skill2=Alpha2|I
        Skill3=Alpha3|O
        Skill4=Alpha4|K
        Dash=Space|L
        Weapon1=Q
        Weapon2=E

        [Trainer]
        Enabled=true
        GodMode=false
        InfiniteSkills=false
        UnlockAllWeapons=false
        """;
}
