using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace KidoRecomp.Runtime
{
    internal static class PromptSpriteGenerator
    {
        private static readonly Dictionary<string, Sprite> SpriteCache = new Dictionary<string, Sprite>(StringComparer.Ordinal);

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER pbmi, uint iUsage, out IntPtr ppvBits, IntPtr hSection, uint dwOffset);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern int SetBkMode(IntPtr hdc, int iBkMode);

        [DllImport("gdi32.dll")]
        private static extern uint SetTextColor(IntPtr hdc, uint crColor);

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateFontW(
            int nHeight, int nWidth, int nEscapement, int nOrientation, int fnWeight,
            uint fdwItalic, uint fdwUnderline, uint fdwStrikeOut, uint fdwCharSet,
            uint fdwOutputPrecision, uint fdwClipPrecision, uint fdwQuality,
            uint fdwPitchAndFamily, string lpszFace);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int DrawTextW(IntPtr hDC, string lpchText, int nCount, ref RECT lpRect, uint uFormat);

        private const int TRANSPARENT = 1;
        private const int FW_BOLD = 700;
        private const int FW_EXTRABOLD = 800;
        private const uint ANTIALIASED_QUALITY = 4;
        private const uint DT_CENTER = 0x0001;
        private const uint DT_VCENTER = 0x0004;
        private const uint DT_SINGLELINE = 0x0020;
        private const uint DT_NOPREFIX = 0x0800;

        public static Sprite GetXboxFace(char letter, Color32 fill)
        {
            string key = string.Format("xbox_face_{0}_{1:X2}{2:X2}{3:X2}", letter, fill.r, fill.g, fill.b);
            Sprite cached;
            if (SpriteCache.TryGetValue(key, out cached) && cached != null) return cached;

            // 128x128 (256x256 supersampled)
            int outW = 128, outH = 128;
            int ssW = 256, ssH = 256;
            Color32[] ss = new Color32[ssW * ssH];

            DrawCircleSs(ss, ssW, ssH, 128f, 128f, 112f, new Color32(18, 20, 24, 235));
            DrawCircleSs(ss, ssW, ssH, 128f, 128f, 102f, fill);
            // Subtle upper gloss highlight
            DrawCircleRingSs(ss, ssW, ssH, 128f, 128f, 99f, 5f, new Color32(255, 255, 255, 70));

            CompositeGdiTextSs(ss, ssW, ssH, letter.ToString(), 126, FW_EXTRABOLD, 0, 0, ssW, ssH, new Color32(255, 255, 255, 255));

            Sprite sp = BuildDownsampledSprite(key, ss, ssW, ssH, outW, outH);
            SpriteCache[key] = sp;
            return sp;
        }

        public static Sprite GetSwitchFace(char letter)
        {
            string key = "switch_face_" + letter;
            Sprite cached;
            if (SpriteCache.TryGetValue(key, out cached) && cached != null) return cached;

            int outW = 128, outH = 128;
            int ssW = 256, ssH = 256;
            Color32[] ss = new Color32[ssW * ssH];

            DrawCircleSs(ss, ssW, ssH, 128f, 128f, 110f, new Color32(235, 240, 246, 245));
            DrawCircleSs(ss, ssW, ssH, 128f, 128f, 98f, new Color32(38, 42, 48, 250));

            CompositeGdiTextSs(ss, ssW, ssH, letter.ToString(), 120, FW_BOLD, 0, 0, ssW, ssH, new Color32(248, 250, 252, 255));

            Sprite sp = BuildDownsampledSprite(key, ss, ssW, ssH, outW, outH);
            SpriteCache[key] = sp;
            return sp;
        }

        public static Sprite GetControllerMenuIcon(bool isSwitchPlus)
        {
            string key = isSwitchPlus ? "switch_plus" : "xbox_menu";
            Sprite cached;
            if (SpriteCache.TryGetValue(key, out cached) && cached != null) return cached;

            int outW = 128, outH = 128;
            int ssW = 256, ssH = 256;
            Color32[] ss = new Color32[ssW * ssH];

            DrawCircleSs(ss, ssW, ssH, 128f, 128f, 108f, new Color32(230, 236, 244, 240));
            DrawCircleSs(ss, ssW, ssH, 128f, 128f, 97f, new Color32(34, 38, 46, 248));

            Color32 white = new Color32(250, 252, 255, 255);
            if (isSwitchPlus)
            {
                // Crisp '+' cross
                DrawRoundedRectSs(ss, ssW, ssH, 74f, 116f, 182f, 140f, 10f, white);
                DrawRoundedRectSs(ss, ssW, ssH, 116f, 74f, 140f, 182f, 10f, white);
            }
            else
            {
                // Xbox 3-line Menu hamburger icon
                DrawRoundedRectSs(ss, ssW, ssH, 74f, 84f, 182f, 100f, 8f, white);
                DrawRoundedRectSs(ss, ssW, ssH, 74f, 120f, 182f, 136f, 8f, white);
                DrawRoundedRectSs(ss, ssW, ssH, 74f, 156f, 182f, 172f, 8f, white);
            }

            Sprite sp = BuildDownsampledSprite(key, ss, ssW, ssH, outW, outH);
            SpriteCache[key] = sp;
            return sp;
        }

        public static Sprite GetShoulderPill(string label, bool lightTheme)
        {
            string key = "shoulder_" + label + (lightTheme ? "_light" : "_dark");
            Sprite cached;
            if (SpriteCache.TryGetValue(key, out cached) && cached != null) return cached;

            // 2:1 aspect ratio matching PS4 Btn_L1 / Btn_R1 / BtnL2 / BtnR2 (99x48)
            int outW = 192, outH = 96;
            int ssW = 384, ssH = 192;
            Color32[] ss = new Color32[ssW * ssH];

            Color32 border = lightTheme ? new Color32(255, 255, 255, 250) : new Color32(226, 232, 242, 245);
            Color32 body = lightTheme ? new Color32(236, 240, 246, 248) : new Color32(36, 40, 48, 248);
            Color32 textCol = lightTheme ? new Color32(28, 32, 38, 255) : new Color32(250, 252, 255, 255);

            DrawRoundedRectSs(ss, ssW, ssH, 16f, 18f, 368f, 174f, 44f, border);
            DrawRoundedRectSs(ss, ssW, ssH, 26f, 28f, 358f, 164f, 36f, body);

            int fontPx = label.Length <= 1 ? 104 : 92;
            CompositeGdiTextSs(ss, ssW, ssH, label, fontPx, FW_EXTRABOLD, 20, 20, 364, 172, textCol);

            Sprite sp = BuildDownsampledSprite(key, ss, ssW, ssH, outW, outH);
            SpriteCache[key] = sp;
            return sp;
        }

        public static Sprite GetKeyboardKeySprite(KeyCode kc, bool wideSlot2x1)
        {
            // Special sleek vector mouse icon for Mouse0 / Mouse1 / Mouse2!
            if (kc == KeyCode.Mouse0 || kc == KeyCode.Mouse1 || kc == KeyCode.Mouse2)
            {
                return GetMouseButtonSprite(kc, wideSlot2x1);
            }

            string label = FormatKeyLabel(kc);
            string key = string.Format("kbm_{0}_{1}", label, wideSlot2x1 ? "2x1" : "1x1");
            Sprite cached;
            if (SpriteCache.TryGetValue(key, out cached) && cached != null) return cached;

            int outW = wideSlot2x1 ? 192 : 128;
            int outH = wideSlot2x1 ? 96 : 128;
            int ssW = outW * 2;
            int ssH = outH * 2;
            Color32[] ss = new Color32[ssW * ssH];

            bool useWideCap = wideSlot2x1 && label.Length >= 3;
            float left, top, right, bottom, radius;

            if (wideSlot2x1 && !useWideCap)
            {
                // Center a 1:1 square mechanical keycap inside the 2:1 slot so 'Q', 'E', '4' never stretch!
                left = 104f; top = 8f; right = 280f; bottom = 184f; radius = 30f;
            }
            else if (wideSlot2x1)
            {
                // Full-width spacebar / modifier keycap inside 2:1 slot
                left = 14f; top = 16f; right = 370f; bottom = 176f; radius = 28f;
            }
            else
            {
                // 1:1 square mechanical keycap
                left = 16f; top = 16f; right = 240f; bottom = 240f; radius = 36f;
            }

            // Outer bright rim + dark 3D key skirt + raised inner keytop
            DrawRoundedRectSs(ss, ssW, ssH, left, top, right, bottom, radius, new Color32(226, 232, 242, 248));
            DrawRoundedRectSs(ss, ssW, ssH, left + 6f, top + 6f, right - 6f, bottom - 6f, radius - 5f, new Color32(26, 30, 38, 252));
            DrawRoundedRectSs(ss, ssW, ssH, left + 12f, top + 10f, right - 12f, bottom - 22f, radius - 10f, new Color32(52, 59, 72, 255));

            int boxW = (int)(right - left - 24f);
            int fontPx;
            if (label.Length == 1) fontPx = wideSlot2x1 ? 96 : 122;
            else if (label.Length == 2) fontPx = wideSlot2x1 ? 80 : 96;
            else if (label.Length == 3) fontPx = useWideCap ? 74 : 74;
            else fontPx = useWideCap ? 64 : 52;

            // Prevent wide text overflow on square caps
            if (!useWideCap && label.Length >= 5 && boxW < 210) fontPx = 46;

            CompositeGdiTextSs(
                ss, ssW, ssH,
                label, fontPx, FW_EXTRABOLD,
                (int)(left + 12f), (int)(top + 8f), (int)(right - 12f), (int)(bottom - 22f),
                new Color32(252, 253, 255, 255));

            Sprite sp = BuildDownsampledSprite(key, ss, ssW, ssH, outW, outH);
            SpriteCache[key] = sp;
            return sp;
        }

        private static Sprite GetMouseButtonSprite(KeyCode mouseBtn, bool wideSlot2x1)
        {
            string key = string.Format("mouse_{0}_{1}", mouseBtn, wideSlot2x1 ? "2x1" : "1x1");
            Sprite cached;
            if (SpriteCache.TryGetValue(key, out cached) && cached != null) return cached;

            int outW = wideSlot2x1 ? 192 : 128;
            int outH = wideSlot2x1 ? 96 : 128;
            int ssW = outW * 2;
            int ssH = outH * 2;
            Color32[] ss = new Color32[ssW * ssH];

            float cx = ssW * 0.5f;
            float cy = ssH * 0.5f;
            float halfW = wideSlot2x1 ? 58f : 72f;
            float halfH = wideSlot2x1 ? 82f : 104f;
            float rad = halfW;

            float left = cx - halfW;
            float right = cx + halfW;
            float top = cy - halfH;
            float bottom = cy + halfH;
            float splitY = top + (bottom - top) * 0.44f;

            Color32 outline = new Color32(238, 242, 248, 250);
            Color32 bodyDark = new Color32(34, 39, 48, 252);
            Color32 accentOrange = new Color32(255, 138, 24, 255); // KIDO signature orange!

            // Outer mouse shell + dark interior
            DrawRoundedRectSs(ss, ssW, ssH, left, top, right, bottom, rad, outline);
            DrawRoundedRectSs(ss, ssW, ssH, left + 8f, top + 8f, right - 8f, bottom - 8f, rad - 7f, bodyDark);

            // Highlight active mouse button (Left = Mouse0, Right = Mouse1, Middle wheel = Mouse2)
            if (mouseBtn == KeyCode.Mouse0)
            {
                HighlightMouseHalfSs(ss, ssW, ssH, left + 10f, top + 10f, cx - 4f, splitY - 3f, left + 8f, top + 8f, right - 8f, bottom - 8f, rad - 7f, accentOrange);
            }
            else if (mouseBtn == KeyCode.Mouse1)
            {
                HighlightMouseHalfSs(ss, ssW, ssH, cx + 4f, top + 10f, right - 10f, splitY - 3f, left + 8f, top + 8f, right - 8f, bottom - 8f, rad - 7f, accentOrange);
            }

            // Divider seams + scroll wheel
            DrawRoundedRectSs(ss, ssW, ssH, left + 8f, splitY - 3f, right - 8f, splitY + 3f, 2f, outline);
            DrawRoundedRectSs(ss, ssW, ssH, cx - 3f, top + 8f, cx + 3f, splitY, 2f, outline);

            Color32 wheelCol = mouseBtn == KeyCode.Mouse2 ? accentOrange : outline;
            DrawRoundedRectSs(ss, ssW, ssH, cx - 9f, top + 24f, cx + 9f, splitY - 14f, 8f, wheelCol);

            Sprite sp = BuildDownsampledSprite(key, ss, ssW, ssH, outW, outH);
            SpriteCache[key] = sp;
            return sp;
        }

        public static string FormatKeyLabel(KeyCode kc)
        {
            if (kc >= KeyCode.Alpha0 && kc <= KeyCode.Alpha9)
                return ((int)(kc - KeyCode.Alpha0)).ToString();
            if (kc >= KeyCode.A && kc <= KeyCode.Z)
                return kc.ToString().ToUpperInvariant();
            if (kc >= KeyCode.F1 && kc <= KeyCode.F12)
                return kc.ToString().ToUpperInvariant();

            switch (kc)
            {
                case KeyCode.Return:
                case KeyCode.KeypadEnter:
                    return "ENT";
                case KeyCode.Escape:
                    return "ESC";
                case KeyCode.Space:
                    return "SPACE";
                case KeyCode.Backspace:
                    return "BKSP";
                case KeyCode.Tab:
                    return "TAB";
                case KeyCode.LeftShift:
                case KeyCode.RightShift:
                    return "SHIFT";
                case KeyCode.LeftControl:
                case KeyCode.RightControl:
                    return "CTRL";
                case KeyCode.LeftAlt:
                case KeyCode.RightAlt:
                    return "ALT";
                case KeyCode.Delete:
                    return "DEL";
                case KeyCode.UpArrow:
                    return "UP";
                case KeyCode.DownArrow:
                    return "DN";
                case KeyCode.LeftArrow:
                    return "LEFT";
                case KeyCode.RightArrow:
                    return "RGHT";
                default:
                    string s = kc.ToString().ToUpperInvariant();
                    return s.Length > 5 ? s.Substring(0, 5) : s;
            }
        }

        private static Sprite BuildDownsampledSprite(string name, Color32[] ss, int ssW, int ssH, int outW, int outH)
        {
            Color32[] dst = new Color32[outW * outH];
            for (int oy = 0; oy < outH; oy++)
            {
                // Flip top-down supersampled canvas into Unity's bottom-up Texture2D row order
                int sy0 = (outH - 1 - oy) * 2;
                int sy1 = sy0 + 1;
                int dstRow = oy * outW;

                for (int ox = 0; ox < outW; ox++)
                {
                    int sx0 = ox * 2;
                    Color32 p00 = ss[sy0 * ssW + sx0];
                    Color32 p10 = ss[sy0 * ssW + sx0 + 1];
                    Color32 p01 = ss[sy1 * ssW + sx0];
                    Color32 p11 = ss[sy1 * ssW + sx0 + 1];

                    int aSum = p00.a + p10.a + p01.a + p11.a;
                    if (aSum == 0)
                    {
                        dst[dstRow + ox] = new Color32(0, 0, 0, 0);
                    }
                    else
                    {
                        // Alpha-weighted RGB average prevents dark fringes on transparent edges!
                        int r = (p00.r * p00.a + p10.r * p10.a + p01.r * p01.a + p11.r * p11.a + (aSum >> 1)) / aSum;
                        int g = (p00.g * p00.a + p10.g * p10.a + p01.g * p01.a + p11.g * p11.a + (aSum >> 1)) / aSum;
                        int b = (p00.b * p00.a + p10.b * p10.a + p01.b * p01.a + p11.b * p11.a + (aSum >> 1)) / aSum;
                        int a = (aSum + 2) >> 2;
                        dst[dstRow + ox] = new Color32((byte)r, (byte)g, (byte)b, (byte)a);
                    }
                }
            }

            Texture2D tex = new Texture2D(outW, outH, TextureFormat.RGBA32, false);
            tex.name = "KidoPromptTex_" + name;
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.SetPixels32(dst);
            tex.Apply(false, false);

            Sprite sp = Sprite.Create(tex, new Rect(0f, 0f, outW, outH), new Vector2(0.5f, 0.5f), 100f);
            sp.name = "KidoPrompt_" + name;
            sp.hideFlags = HideFlags.HideAndDontSave;
            return sp;
        }

        private static void CompositeGdiTextSs(
            Color32[] ss, int ssW, int ssH,
            string text, int fontPx, int weight,
            int rcLeft, int rcTop, int rcRight, int rcBottom,
            Color32 color)
        {
            IntPtr hdc = IntPtr.Zero;
            IntPtr hDib = IntPtr.Zero;
            IntPtr hOldBmp = IntPtr.Zero;
            IntPtr hFont = IntPtr.Zero;
            IntPtr hOldFont = IntPtr.Zero;

            try
            {
                hdc = CreateCompatibleDC(IntPtr.Zero);
                if (hdc == IntPtr.Zero) return;

                BITMAPINFOHEADER bmi = new BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER)),
                    biWidth = ssW,
                    biHeight = -ssH, // Top-down DIB
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = 0
                };

                IntPtr bits;
                hDib = CreateDIBSection(hdc, ref bmi, 0u, out bits, IntPtr.Zero, 0u);
                if (hDib == IntPtr.Zero || bits == IntPtr.Zero) return;

                hOldBmp = SelectObject(hdc, hDib);
                hFont = CreateFontW(
                    -fontPx, 0, 0, 0, weight,
                    0u, 0u, 0u, 1u, 0u, 0u, ANTIALIASED_QUALITY, 0u, "Segoe UI");
                if (hFont != IntPtr.Zero)
                {
                    hOldFont = SelectObject(hdc, hFont);
                }

                SetBkMode(hdc, TRANSPARENT);
                SetTextColor(hdc, 0x00FFFFFFu);

                RECT rc = new RECT { Left = rcLeft, Top = rcTop, Right = rcRight, Bottom = rcBottom };
                DrawTextW(hdc, text, -1, ref rc, DT_CENTER | DT_VCENTER | DT_SINGLELINE | DT_NOPREFIX);

                byte[] raw = new byte[ssW * ssH * 4];
                Marshal.Copy(bits, raw, 0, raw.Length);

                int yMin = rcTop < 0 ? 0 : rcTop;
                int yMax = rcBottom > ssH ? ssH : rcBottom;
                int xMin = rcLeft < 0 ? 0 : rcLeft;
                int xMax = rcRight > ssW ? ssW : rcRight;

                for (int y = yMin; y < yMax; y++)
                {
                    int row = y * ssW;
                    for (int x = xMin; x < xMax; x++)
                    {
                        int idx = row + x;
                        byte cov = raw[idx * 4 + 1]; // Green channel grayscale coverage
                        if (cov == 0) continue;
                        int alpha = (cov * color.a + 127) / 255;
                        BlendPixel(ref ss[idx], color.r, color.g, color.b, alpha);
                    }
                }
            }
            catch
            {
            }
            finally
            {
                if (hOldFont != IntPtr.Zero && hdc != IntPtr.Zero) SelectObject(hdc, hOldFont);
                if (hFont != IntPtr.Zero) DeleteObject(hFont);
                if (hOldBmp != IntPtr.Zero && hdc != IntPtr.Zero) SelectObject(hdc, hOldBmp);
                if (hDib != IntPtr.Zero) DeleteObject(hDib);
                if (hdc != IntPtr.Zero) DeleteDC(hdc);
            }
        }

        private static void DrawCircleSs(Color32[] ss, int w, int h, float cx, float cy, float radius, Color32 col)
        {
            int x0 = Math.Max(0, (int)(cx - radius - 2f));
            int x1 = Math.Min(w - 1, (int)(cx + radius + 2f));
            int y0 = Math.Max(0, (int)(cy - radius - 2f));
            int y1 = Math.Min(h - 1, (int)(cy + radius + 2f));

            for (int y = y0; y <= y1; y++)
            {
                float dy = (y + 0.5f) - cy;
                int row = y * w;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = (x + 0.5f) - cx;
                    float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                    float cov = Clamp01(radius + 0.7f - dist);
                    if (cov <= 0f) continue;
                    int a = (int)(col.a * cov + 0.5f);
                    BlendPixel(ref ss[row + x], col.r, col.g, col.b, a);
                }
            }
        }

        private static void DrawCircleRingSs(Color32[] ss, int w, int h, float cx, float cy, float radius, float thickness, Color32 col)
        {
            float halfT = thickness * 0.5f;
            int x0 = Math.Max(0, (int)(cx - radius - halfT - 2f));
            int x1 = Math.Min(w - 1, (int)(cx + radius + halfT + 2f));
            int y0 = Math.Max(0, (int)(cy - radius - halfT - 2f));
            int y1 = Math.Min(h - 1, (int)(cy + radius + halfT + 2f));

            for (int y = y0; y <= y1; y++)
            {
                float dy = (y + 0.5f) - cy;
                int row = y * w;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = (x + 0.5f) - cx;
                    float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                    float ringDist = Math.Abs(dist - radius);
                    float cov = Clamp01(halfT + 0.7f - ringDist);
                    if (cov <= 0f) continue;
                    int a = (int)(col.a * cov + 0.5f);
                    BlendPixel(ref ss[row + x], col.r, col.g, col.b, a);
                }
            }
        }

        private static void DrawRoundedRectSs(Color32[] ss, int w, int h, float left, float top, float right, float bottom, float radius, Color32 col)
        {
            float cx = (left + right) * 0.5f;
            float cy = (top + bottom) * 0.5f;
            float hx = (right - left) * 0.5f - radius;
            float hy = (bottom - top) * 0.5f - radius;
            if (hx < 0f) hx = 0f;
            if (hy < 0f) hy = 0f;

            int x0 = Math.Max(0, (int)(left - 2f));
            int x1 = Math.Min(w - 1, (int)(right + 2f));
            int y0 = Math.Max(0, (int)(top - 2f));
            int y1 = Math.Min(h - 1, (int)(bottom + 2f));

            for (int y = y0; y <= y1; y++)
            {
                float qy = Math.Abs((y + 0.5f) - cy) - hy;
                int row = y * w;
                for (int x = x0; x <= x1; x++)
                {
                    float qx = Math.Abs((x + 0.5f) - cx) - hx;
                    float ox = qx > 0f ? qx : 0f;
                    float oy = qy > 0f ? qy : 0f;
                    float outside = (float)Math.Sqrt(ox * ox + oy * oy);
                    float inside = Math.Min(Math.Max(qx, qy), 0f);
                    float sdf = outside + inside - radius;
                    float cov = Clamp01(0.7f - sdf);
                    if (cov <= 0f) continue;
                    int a = (int)(col.a * cov + 0.5f);
                    BlendPixel(ref ss[row + x], col.r, col.g, col.b, a);
                }
            }
        }

        private static void HighlightMouseHalfSs(
            Color32[] ss, int w, int h,
            float clipL, float clipT, float clipR, float clipB,
            float bodyL, float bodyT, float bodyR, float bodyB, float radius,
            Color32 col)
        {
            float cx = (bodyL + bodyR) * 0.5f;
            float cy = (bodyT + bodyB) * 0.5f;
            float hx = (bodyR - bodyL) * 0.5f - radius;
            float hy = (bodyB - bodyT) * 0.5f - radius;

            int x0 = Math.Max(0, (int)clipL);
            int x1 = Math.Min(w - 1, (int)clipR);
            int y0 = Math.Max(0, (int)clipT);
            int y1 = Math.Min(h - 1, (int)clipB);

            for (int y = y0; y <= y1; y++)
            {
                float qy = Math.Abs((y + 0.5f) - cy) - hy;
                int row = y * w;
                for (int x = x0; x <= x1; x++)
                {
                    float qx = Math.Abs((x + 0.5f) - cx) - hx;
                    float ox = qx > 0f ? qx : 0f;
                    float oy = qy > 0f ? qy : 0f;
                    float sdf = (float)Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(qx, qy), 0f) - radius;
                    float cov = Clamp01(0.7f - sdf);
                    if (cov <= 0f) continue;
                    int a = (int)(col.a * cov + 0.5f);
                    BlendPixel(ref ss[row + x], col.r, col.g, col.b, a);
                }
            }
        }

        private static void BlendPixel(ref Color32 dst, byte sr, byte sg, byte sb, int sa)
        {
            if (sa <= 0) return;
            if (sa >= 255 || dst.a == 0)
            {
                dst.r = sr;
                dst.g = sg;
                dst.b = sb;
                dst.a = (byte)(sa >= 255 ? 255 : Math.Max((int)dst.a, sa));
                return;
            }

            int invA = 255 - sa;
            int outA = sa + (dst.a * invA + 127) / 255;
            if (outA <= 0) return;

            int outR = (sr * sa * 255 + dst.r * dst.a * invA) / (outA * 255);
            int outG = (sg * sa * 255 + dst.g * dst.a * invA) / (outA * 255);
            int outB = (sb * sa * 255 + dst.b * dst.a * invA) / (outA * 255);

            dst.r = (byte)(outR > 255 ? 255 : outR);
            dst.g = (byte)(outG > 255 ? 255 : outG);
            dst.b = (byte)(outB > 255 ? 255 : outB);
            dst.a = (byte)(outA > 255 ? 255 : outA);
        }

        private static float Clamp01(float v)
        {
            if (v <= 0f) return 0f;
            if (v >= 1f) return 1f;
            return v;
        }
    }
}
