using System;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.UI;

namespace KidoRecomp.Runtime
{
    public static class TrainerOverlay
    {
        private const int PanelW = 540;
        private const int PanelH = 548;
        private const int ToastW = 380;
        private const int ToastH = 52;

        private const float MarginX = 26f;
        private const float MarginY = 26f;
        private const int RowCount = 9;
        private const int RowStartY = 86;
        private const int RowHeight = 46;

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
        private const int FW_semibold = 600;
        private const int FW_BOLD = 700;
        private const int FW_EXTRABOLD = 800;
        private const uint ANTIALIASED_QUALITY = 4;
        private const uint DT_LEFT = 0x0000;
        private const uint DT_CENTER = 0x0001;
        private const uint DT_RIGHT = 0x0002;
        private const uint DT_VCENTER = 0x0004;
        private const uint DT_SINGLELINE = 0x0020;
        private const uint DT_NOPREFIX = 0x0800;

        public static bool IsMenuOpen { get; private set; }
        public static bool IsPointerInsideMenu { get; private set; }

        private static GameObject _canvasRoot;
        private static GameObject _panelGo;
        private static RectTransform _panelRt;
        private static RawImage _panelImage;
        private static Texture2D _panelTex;
        private static Color32[] _panelTopDown;
        private static Color32[] _panelBottomUp;

        private static GameObject _toastGo;
        private static RectTransform _toastRt;
        private static RawImage _toastImage;
        private static Texture2D _toastTex;
        private static Color32[] _toastTopDown;
        private static Color32[] _toastBottomUp;

        private static int _selectedRow;
        private static bool _panelDirty = true;
        private static int _lastCoinsSnapshot = -2;
        private static TrainerLanguage _lastEffectiveLang = (TrainerLanguage)(-1);
        private static float _nextCoinPollTime;

        private static string _toastMessage = string.Empty;
        private static float _toastExpireTime;
        private static int _lastScreenW;
        private static int _lastScreenH;

        public static void SetMenuOpenForTest(bool open)
        {
            if (!TrainerState.TrainerEnabled) return;
            EnsureCanvasCreated();
            IsMenuOpen = open;
            _panelDirty = true;
            if (_panelGo != null) _panelGo.SetActive(open);
        }

        public static void UpdateOverlay()
        {
            if (!TrainerState.TrainerEnabled)
            {
                if (IsMenuOpen)
                {
                    IsMenuOpen = false;
                    IsPointerInsideMenu = false;
                    if (_panelGo != null) _panelGo.SetActive(false);
                }
                return;
            }

            // 1. Toggle Trainer Menu on F1 or Insert
            if (Input.GetKeyDown(KeyCode.F1) || Input.GetKeyDown(KeyCode.Insert))
            {
                EnsureCanvasCreated();
                IsMenuOpen = !IsMenuOpen;
                _panelDirty = true;
                if (_panelGo != null) _panelGo.SetActive(IsMenuOpen);
                if (!IsMenuOpen) IsPointerInsideMenu = false;
            }

            // 2. Global Function-Key Hotkeys (work anytime, with or without menu open!)
            HandleGlobalHotkeys();

            // 3. Enforce Game Speed safely (only during active live gameplay when not paused/frozen)
            UpdateGameSpeedTimeScale();

            // 4. Update layout scale if resolution changed
            if (_canvasRoot != null && (Screen.width != _lastScreenW || Screen.height != _lastScreenH))
            {
                UpdateRectLayout();
            }

            // 5. Handle open menu interaction & lazy texture redraw
            if (IsMenuOpen)
            {
                EnsureCanvasCreated();
                HandleOpenMenuInteraction();

                if (Time.unscaledTime >= _nextCoinPollTime)
                {
                    _nextCoinPollTime = Time.unscaledTime + 0.5f;
                    int coins = TrainerState.GetCurrentCoinsOrNegative();
                    TrainerLanguage curLang = TrainerState.EffectiveLanguage;
                    if (coins != _lastCoinsSnapshot || curLang != _lastEffectiveLang)
                    {
                        _lastCoinsSnapshot = coins;
                        _lastEffectiveLang = curLang;
                        _panelDirty = true;
                    }
                }

                if (_panelDirty)
                {
                    _panelDirty = false;
                    RedrawPanelTexture();
                }
            }
            else
            {
                IsPointerInsideMenu = false;
            }

            // 6. Auto-hide toast notification after expiry
            if (_toastGo != null && _toastGo.activeSelf && Time.unscaledTime >= _toastExpireTime)
            {
                _toastGo.SetActive(false);
            }
        }

        private static void HandleGlobalHotkeys()
        {
            if (Input.GetKeyDown(KeyCode.F2))
            {
                ToggleRowAction(0, +1);
            }
            else if (Input.GetKeyDown(KeyCode.F3))
            {
                ToggleRowAction(1, +1);
            }
            else if (Input.GetKeyDown(KeyCode.F4))
            {
                ToggleRowAction(2, +1);
            }
            else if (Input.GetKeyDown(KeyCode.F5))
            {
                ToggleRowAction(3, +1);
            }
            else if (Input.GetKeyDown(KeyCode.F6))
            {
                ToggleRowAction(4, +1);
            }
            else if (Input.GetKeyDown(KeyCode.F7))
            {
                ToggleRowAction(5, +1);
            }
            else if (Input.GetKeyDown(KeyCode.F8))
            {
                bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                ToggleRowAction(6, shift ? 99 : +1);
            }
            else if (Input.GetKeyDown(KeyCode.F9))
            {
                ToggleRowAction(7, +1);
            }
        }

        private static void HandleOpenMenuInteraction()
        {
            // Close on Backspace if user wants quick dismiss (leave Esc for game pause unless desired)
            float uiScale = GetUiScale();
            Vector3 mp = Input.mousePosition;
            float localX = (mp.x - MarginX) / uiScale;
            float localY = ((Screen.height - mp.y) - MarginY) / uiScale;

            bool inside = localX >= 0f && localX <= PanelW && localY >= 0f && localY <= PanelH;
            IsPointerInsideMenu = inside;

            // Mouse hover & click
            if (inside)
            {
                // Header Language button hit-test: x in [366..482], y in [12..54]
                if (Input.GetMouseButtonDown(0) && localX >= 366f && localX <= 482f && localY >= 10f && localY <= 54f)
                {
                    TrainerState.CycleLanguageMode();
                    _lastEffectiveLang = TrainerState.EffectiveLanguage;
                    _panelDirty = true;
                    return;
                }

                // Header close [X] button hit-test (top-right of panel: x in [484..532], y in [10..54])
                if (Input.GetMouseButtonDown(0) && localX >= 484f && localX <= 532f && localY >= 10f && localY <= 54f)
                {
                    IsMenuOpen = false;
                    IsPointerInsideMenu = false;
                    if (_panelGo != null) _panelGo.SetActive(false);
                    return;
                }

                int hovered = -1;
                if (localY >= RowStartY && localY < RowStartY + RowCount * RowHeight)
                {
                    hovered = (int)((localY - RowStartY) / RowHeight);
                    if (hovered >= 0 && hovered < RowCount && hovered != _selectedRow)
                    {
                        _selectedRow = hovered;
                        _panelDirty = true;
                    }
                }

                if (hovered >= 0 && hovered < RowCount && Input.GetMouseButtonDown(0))
                {
                    // For multi-choice rows (3=Damage, 4=Speed, 6=Coins), check left vs right half of the control area [320..520]
                    int dir = +1;
                    if ((hovered == 3 || hovered == 4) && localX >= 320f && localX < 420f)
                    {
                        dir = -1;
                    }
                    else if (hovered == 6 && localX >= 425f)
                    {
                        dir = 99; // Max 999,999 button!
                    }
                    ToggleRowAction(hovered, dir);
                }
            }

            // Keyboard arrow navigation when menu is open
            if (Input.GetKeyDown(KeyCode.UpArrow))
            {
                _selectedRow = (_selectedRow - 1 + RowCount) % RowCount;
                _panelDirty = true;
            }
            else if (Input.GetKeyDown(KeyCode.DownArrow))
            {
                _selectedRow = (_selectedRow + 1) % RowCount;
                _panelDirty = true;
            }
            else if (Input.GetKeyDown(KeyCode.LeftArrow))
            {
                ToggleRowAction(_selectedRow, -1);
            }
            else if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                ToggleRowAction(_selectedRow, +1);
            }
        }

        private static void ToggleRowAction(int row, int dir)
        {
            _panelDirty = true;
            TrainerLanguage lang = TrainerState.EffectiveLanguage;
            string[] rowNames = TrainerI18n.GetRowTitles(lang, _lastCoinsSnapshot);

            switch (row)
            {
                case 0:
                    TrainerState.GodMode = !TrainerState.GodMode;
                    if (TrainerState.GodMode) TrainerState.RequestInstantHeal();
                    ShowToast(TrainerI18n.FormatToastToggle(lang, 0, TrainerState.GodMode));
                    break;

                case 1:
                    TrainerState.NoCooldown = !TrainerState.NoCooldown;
                    ShowToast(TrainerI18n.FormatToastToggle(lang, 1, TrainerState.NoCooldown));
                    break;

                case 2:
                    TrainerState.InfiniteSp = !TrainerState.InfiniteSp;
                    ShowToast(TrainerI18n.FormatToastToggle(lang, 2, TrainerState.InfiniteSp));
                    break;

                case 3:
                    TrainerState.CycleDamagePreset(dir >= 0 ? +1 : -1);
                    ShowToast(rowNames[3] + " : " + TrainerState.CurrentDamageLabel);
                    break;

                case 4:
                    TrainerState.CycleSpeedPreset(dir >= 0 ? +1 : -1);
                    ShowToast(rowNames[4] + " : " + TrainerState.CurrentSpeedLabel);
                    break;

                case 5:
                    TrainerState.UnlockAllWeapons = !TrainerState.UnlockAllWeapons;
                    ShowToast(TrainerI18n.FormatToastToggle(lang, 5, TrainerState.UnlockAllWeapons));
                    break;

                case 6:
                    int newCoins;
                    bool setMax = (dir == 99);
                    bool coinsOk = TrainerState.TryAddCoins(10000, setMax, out newCoins);
                    if (coinsOk) _lastCoinsSnapshot = newCoins;
                    ShowToast(TrainerI18n.FormatToastCoins(lang, setMax, newCoins, coinsOk));
                    break;

                case 7:
                    ShowToast(TrainerI18n.FormatToastActionDone(lang, true, TrainerState.TryMaxAllCodeGears()));
                    break;

                case 8:
                    ShowToast(TrainerI18n.FormatToastActionDone(lang, false, TrainerState.TryUnlockAllStages()));
                    break;
            }
        }

        private static void UpdateGameSpeedTimeScale()
        {
            float targetSpeed = TrainerState.CurrentGameSpeed;
            if (HybridInput.IsGameplayContextActive)
            {
                if (Time.timeScale > 0.01f && Math.Abs(Time.timeScale - targetSpeed) > 0.01f)
                {
                    Time.timeScale = targetSpeed;
                }
            }
            else
            {
                // Restore 1.0f if leaving gameplay while timeScale was modified (never touch 0.0f pause/tutorial freeze!)
                if (Time.timeScale > 0.01f && Math.Abs(targetSpeed - 1.0f) > 0.01f && Math.Abs(Time.timeScale - targetSpeed) < 0.05f)
                {
                    Time.timeScale = 1.0f;
                }
            }
        }

        public static void ShowToast(string message)
        {
            EnsureCanvasCreated();
            if (_toastGo == null) return;

            _toastMessage = message ?? string.Empty;
            _toastExpireTime = Time.unscaledTime + 2.4f;
            RedrawToastTexture(_toastMessage);
            _toastGo.SetActive(true);
        }

        private static float GetUiScale()
        {
            float s = Screen.height / 1080f;
            if (s < 0.70f) s = 0.70f;
            if (s > 2.25f) s = 2.25f;
            return s;
        }

        private static void EnsureCanvasCreated()
        {
            if (_canvasRoot != null) return;

            try
            {
                _canvasRoot = new GameObject("KidoTrainerOverlayCanvas");
                _canvasRoot.hideFlags = HideFlags.HideAndDontSave;
                UnityEngine.Object.DontDestroyOnLoad(_canvasRoot);

                Type canvasType = Type.GetType("UnityEngine.Canvas, UnityEngine.UIModule");
                if (canvasType == null)
                {
                    RecompLog.Warn("UnityEngine.Canvas not found; Trainer UI disabled.");
                    return;
                }

                Component canvas = _canvasRoot.AddComponent(canvasType);
                PropertyInfo piRenderMode = canvasType.GetProperty("renderMode");
                PropertyInfo piSortOrder = canvasType.GetProperty("sortingOrder");
                if (piRenderMode != null) piRenderMode.SetValue(canvas, 0, null); // ScreenSpaceOverlay
                if (piSortOrder != null) piSortOrder.SetValue(canvas, 30000, null);

                // 1. Main Trainer Panel
                _panelGo = new GameObject("TrainerPanel");
                _panelGo.transform.SetParent(_canvasRoot.transform, false);
                _panelImage = _panelGo.AddComponent<RawImage>();
                _panelImage.raycastTarget = false;
                _panelRt = _panelImage.rectTransform;

                _panelTex = new Texture2D(PanelW, PanelH, TextureFormat.ARGB32, false);
                _panelTex.filterMode = FilterMode.Bilinear;
                _panelTex.wrapMode = TextureWrapMode.Clamp;
                _panelTopDown = new Color32[PanelW * PanelH];
                _panelBottomUp = new Color32[PanelW * PanelH];
                _panelImage.texture = _panelTex;
                _panelGo.SetActive(false);

                // 2. Top-Right Toast Banner
                _toastGo = new GameObject("TrainerToast");
                _toastGo.transform.SetParent(_canvasRoot.transform, false);
                _toastImage = _toastGo.AddComponent<RawImage>();
                _toastImage.raycastTarget = false;
                _toastRt = _toastImage.rectTransform;

                _toastTex = new Texture2D(ToastW, ToastH, TextureFormat.ARGB32, false);
                _toastTex.filterMode = FilterMode.Bilinear;
                _toastTex.wrapMode = TextureWrapMode.Clamp;
                _toastTopDown = new Color32[ToastW * ToastH];
                _toastBottomUp = new Color32[ToastW * ToastH];
                _toastImage.texture = _toastTex;
                _toastGo.SetActive(false);

                UpdateRectLayout();
            }
            catch (Exception ex)
            {
                RecompLog.Error("TrainerOverlay.EnsureCanvasCreated failed: " + ex);
            }
        }

        private static void UpdateRectLayout()
        {
            _lastScreenW = Screen.width;
            _lastScreenH = Screen.height;
            float scale = GetUiScale();

            if (_panelRt != null)
            {
                _panelRt.anchorMin = new Vector2(0f, 1f);
                _panelRt.anchorMax = new Vector2(0f, 1f);
                _panelRt.pivot = new Vector2(0f, 1f);
                _panelRt.anchoredPosition = new Vector2(MarginX, -MarginY);
                _panelRt.sizeDelta = new Vector2(PanelW * scale, PanelH * scale);
            }

            if (_toastRt != null)
            {
                _toastRt.anchorMin = new Vector2(1f, 1f);
                _toastRt.anchorMax = new Vector2(1f, 1f);
                _toastRt.pivot = new Vector2(1f, 1f);
                _toastRt.anchoredPosition = new Vector2(-MarginX, -MarginY);
                _toastRt.sizeDelta = new Vector2(ToastW * scale, ToastH * scale);
            }
        }

        private static void RedrawPanelTexture()
        {
            if (_panelTex == null) return;

            Array.Clear(_panelTopDown, 0, _panelTopDown.Length);

            Color32 borderOuter = new Color32(255, 138, 24, 235);  // KIDO signature orange
            Color32 bgBody = new Color32(18, 22, 30, 242);         // Deep slate cyber glass
            Color32 bgHeader = new Color32(28, 34, 46, 250);
            Color32 rowHover = new Color32(42, 50, 68, 245);
            Color32 rowEven = new Color32(23, 28, 38, 242);
            Color32 pillOn = new Color32(255, 132, 18, 255);
            Color32 pillOff = new Color32(52, 60, 76, 255);
            Color32 pillAction = new Color32(38, 128, 218, 255);
            Color32 pillSubtle = new Color32(44, 52, 66, 255);
            Color32 textBright = new Color32(248, 250, 255, 255);
            Color32 textMuted = new Color32(168, 178, 196, 255);
            Color32 textDark = new Color32(18, 20, 24, 255);

            // Outer frame & interior card
            FillRoundedRect(_panelTopDown, PanelW, PanelH, 0, 0, PanelW, PanelH, 14f, borderOuter);
            FillRoundedRect(_panelTopDown, PanelW, PanelH, 2, 2, PanelW - 2, PanelH - 2, 12f, bgBody);

            // Header bar + KIDO orange left accent stripe
            FillRoundedRect(_panelTopDown, PanelW, PanelH, 2, 2, PanelW - 2, 68, 12f, bgHeader);
            FillRect(_panelTopDown, PanelW, PanelH, 2, 54, PanelW - 2, 68, bgHeader);
            FillRoundedRect(_panelTopDown, PanelW, PanelH, 14, 16, 20, 54, 3f, pillOn);

            // Language [Lang] pill + Close [X] button in header
            FillRoundedRect(_panelTopDown, PanelW, PanelH, 368, 16, 480, 52, 8f, pillSubtle);
            FillRoundedRect(_panelTopDown, PanelW, PanelH, 488, 16, 524, 52, 8f, pillSubtle);

            TrainerLanguage effLang = TrainerState.EffectiveLanguage;
            _lastEffectiveLang = effLang;
            string fontFace = TrainerI18n.GetFontFace(effLang);

            string[] hotkeys = { "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "—" };
            string[] titles = TrainerI18n.GetRowTitles(effLang, _lastCoinsSnapshot);

            for (int r = 0; r < RowCount; r++)
            {
                int y0 = RowStartY + r * RowHeight;
                int y1 = y0 + RowHeight - 4;

                if (r == _selectedRow)
                {
                    FillRoundedRect(_panelTopDown, PanelW, PanelH, 12, y0, PanelW - 12, y1, 8f, rowHover);
                    FillRoundedRect(_panelTopDown, PanelW, PanelH, 12, y0 + 6, 16, y1 - 6, 2f, pillOn);
                }
                else if ((r & 1) == 1)
                {
                    FillRoundedRect(_panelTopDown, PanelW, PanelH, 12, y0, PanelW - 12, y1, 8f, rowEven);
                }

                // Hotkey badge [F2..F9]
                FillRoundedRect(_panelTopDown, PanelW, PanelH, 24, y0 + 8, 66, y1 - 8, 6f, pillSubtle);

                // Right-side status / control widget
                if (r == 0 || r == 1 || r == 2 || r == 5)
                {
                    bool isOn = (r == 0 && TrainerState.GodMode) ||
                                (r == 1 && TrainerState.NoCooldown) ||
                                (r == 2 && TrainerState.InfiniteSp) ||
                                (r == 5 && TrainerState.UnlockAllWeapons);
                    FillRoundedRect(_panelTopDown, PanelW, PanelH, 408, y0 + 7, 516, y1 - 7, 14f, isOn ? pillOn : pillOff);
                }
                else if (r == 3 || r == 4)
                {
                    bool modified = (r == 3 && TrainerState.DamagePresetIndex != 0) ||
                                    (r == 4 && TrainerState.SpeedPresetIndex != 2);
                    FillRoundedRect(_panelTopDown, PanelW, PanelH, 336, y0 + 7, 516, y1 - 7, 10f, modified ? pillOn : pillOff);
                }
                else if (r == 6)
                {
                    FillRoundedRect(_panelTopDown, PanelW, PanelH, 336, y0 + 7, 424, y1 - 7, 8f, pillAction);
                    FillRoundedRect(_panelTopDown, PanelW, PanelH, 430, y0 + 7, 516, y1 - 7, 8f, pillOn);
                }
                else
                {
                    FillRoundedRect(_panelTopDown, PanelW, PanelH, 386, y0 + 7, 516, y1 - 7, 8f, pillAction);
                }
            }

            // Composite all GDI texts in a single DC pass for blazing-fast rendering!
            IntPtr hdc = CreateCompatibleDC(IntPtr.Zero);
            if (hdc != IntPtr.Zero)
            {
                try
                {
                    BITMAPINFOHEADER bmi = new BITMAPINFOHEADER();
                    bmi.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
                    bmi.biWidth = PanelW;
                    bmi.biHeight = -PanelH; // top-down DIB
                    bmi.biPlanes = 1;
                    bmi.biBitCount = 32;

                    IntPtr bits;
                    IntPtr hDib = CreateDIBSection(hdc, ref bmi, 0, out bits, IntPtr.Zero, 0);
                    if (hDib != IntPtr.Zero)
                    {
                        IntPtr oldBmp = SelectObject(hdc, hDib);
                        SetBkMode(hdc, TRANSPARENT);
                        SetTextColor(hdc, 0x00FFFFFF);

                        IntPtr fontTitle = CreateUiFont(20, FW_EXTRABOLD, fontFace);
                        IntPtr fontSub = CreateUiFont(12, FW_semibold, fontFace);
                        IntPtr fontRow = CreateUiFont(15, FW_BOLD, fontFace);
                        IntPtr fontBadge = CreateUiFont(12, FW_EXTRABOLD, fontFace);

                        // Draw white mask text onto black DIB, then alpha-blend per label color
                        DrawTextItem(hdc, bits, _panelTopDown, PanelW, PanelH, fontTitle, TrainerI18n.GetHeaderTitle(effLang), 28, 11, 362, 39, DT_LEFT, textBright);
                        DrawTextItem(hdc, bits, _panelTopDown, PanelW, PanelH, fontSub, TrainerI18n.GetHeaderSubtitle(effLang), 28, 40, 362, 62, DT_LEFT, textMuted);
                        DrawTextItem(hdc, bits, _panelTopDown, PanelW, PanelH, fontBadge, TrainerI18n.GetLangButtonTag(TrainerState.LanguageMode, effLang), 368, 16, 480, 52, DT_CENTER, borderOuter);
                        DrawTextItem(hdc, bits, _panelTopDown, PanelW, PanelH, fontRow, "✕", 488, 16, 524, 52, DT_CENTER, textBright);

                        for (int r = 0; r < RowCount; r++)
                        {
                            int y0 = RowStartY + r * RowHeight;
                            int y1 = y0 + RowHeight - 4;

                            DrawTextItem(hdc, bits, _panelTopDown, PanelW, PanelH, fontBadge, hotkeys[r], 24, y0 + 8, 66, y1 - 8, DT_CENTER, borderOuter);
                            DrawTextItem(hdc, bits, _panelTopDown, PanelW, PanelH, fontRow, titles[r], 76, y0, 332, y1, DT_LEFT, textBright);

                            if (r == 0 || r == 1 || r == 2 || r == 5)
                            {
                                bool isOn = (r == 0 && TrainerState.GodMode) ||
                                            (r == 1 && TrainerState.NoCooldown) ||
                                            (r == 2 && TrainerState.InfiniteSp) ||
                                            (r == 5 && TrainerState.UnlockAllWeapons);
                                DrawTextItem(hdc, bits, _panelTopDown, PanelW, PanelH, fontBadge,
                                    TrainerI18n.GetTogglePillText(effLang, isOn),
                                    408, y0 + 7, 516, y1 - 7, DT_CENTER, isOn ? textDark : textMuted);
                            }
                            else if (r == 3)
                            {
                                bool mod = TrainerState.DamagePresetIndex != 0;
                                DrawTextItem(hdc, bits, _panelTopDown, PanelW, PanelH, fontBadge,
                                    "◄  " + TrainerState.CurrentDamageLabel + "  ►",
                                    336, y0 + 7, 516, y1 - 7, DT_CENTER, mod ? textDark : textBright);
                            }
                            else if (r == 4)
                            {
                                bool mod = TrainerState.SpeedPresetIndex != 2;
                                DrawTextItem(hdc, bits, _panelTopDown, PanelW, PanelH, fontBadge,
                                    "◄  " + TrainerState.CurrentSpeedLabel + "  ►",
                                    336, y0 + 7, 516, y1 - 7, DT_CENTER, mod ? textDark : textBright);
                            }
                            else if (r == 6)
                            {
                                DrawTextItem(hdc, bits, _panelTopDown, PanelW, PanelH, fontBadge, "+10,000", 336, y0 + 7, 424, y1 - 7, DT_CENTER, textBright);
                                DrawTextItem(hdc, bits, _panelTopDown, PanelW, PanelH, fontBadge, TrainerI18n.GetMaxCoinsBtn(effLang), 430, y0 + 7, 516, y1 - 7, DT_CENTER, textDark);
                            }
                            else if (r == 7)
                            {
                                DrawTextItem(hdc, bits, _panelTopDown, PanelW, PanelH, fontBadge, TrainerI18n.GetMaxGearsBtn(effLang), 386, y0 + 7, 516, y1 - 7, DT_CENTER, textBright);
                            }
                            else if (r == 8)
                            {
                                DrawTextItem(hdc, bits, _panelTopDown, PanelW, PanelH, fontBadge, TrainerI18n.GetUnlockStagesBtn(effLang), 386, y0 + 7, 516, y1 - 7, DT_CENTER, textBright);
                            }
                        }

                        // Footer hint bar
                        DrawTextItem(hdc, bits, _panelTopDown, PanelW, PanelH, fontSub,
                            TrainerI18n.GetFooterHint(effLang),
                            18, PanelH - 36, PanelW - 18, PanelH - 10, DT_CENTER, textMuted);

                        SelectObject(hdc, oldBmp);
                        DeleteObject(fontTitle);
                        DeleteObject(fontSub);
                        DeleteObject(fontRow);
                        DeleteObject(fontBadge);
                        DeleteObject(hDib);
                    }
                }
                finally
                {
                    DeleteDC(hdc);
                }
            }

            UploadTopDownToTexture(_panelTopDown, _panelBottomUp, PanelW, PanelH, _panelTex);
        }

        private static void RedrawToastTexture(string msg)
        {
            if (_toastTex == null) return;

            Array.Clear(_toastTopDown, 0, _toastTopDown.Length);

            Color32 borderOrange = new Color32(255, 138, 24, 240);
            Color32 bgDark = new Color32(20, 24, 34, 244);
            Color32 textBright = new Color32(250, 252, 255, 255);

            FillRoundedRect(_toastTopDown, ToastW, ToastH, 0, 0, ToastW, ToastH, 10f, borderOrange);
            FillRoundedRect(_toastTopDown, ToastW, ToastH, 2, 2, ToastW - 2, ToastH - 2, 8f, bgDark);
            FillRoundedRect(_toastTopDown, ToastW, ToastH, 10, 10, 15, ToastH - 10, 2f, borderOrange);

            IntPtr hdc = CreateCompatibleDC(IntPtr.Zero);
            if (hdc != IntPtr.Zero)
            {
                try
                {
                    BITMAPINFOHEADER bmi = new BITMAPINFOHEADER();
                    bmi.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
                    bmi.biWidth = ToastW;
                    bmi.biHeight = -ToastH;
                    bmi.biPlanes = 1;
                    bmi.biBitCount = 32;

                    IntPtr bits;
                    IntPtr hDib = CreateDIBSection(hdc, ref bmi, 0, out bits, IntPtr.Zero, 0);
                    if (hDib != IntPtr.Zero)
                    {
                        IntPtr oldBmp = SelectObject(hdc, hDib);
                        SetBkMode(hdc, TRANSPARENT);
                        SetTextColor(hdc, 0x00FFFFFF);

                        string toastFace = TrainerI18n.GetFontFace(TrainerState.EffectiveLanguage);
                        IntPtr font = CreateUiFont(15, FW_BOLD, toastFace);
                        DrawTextItem(hdc, bits, _toastTopDown, ToastW, ToastH, font, msg, 24, 0, ToastW - 14, ToastH, DT_LEFT, textBright);

                        SelectObject(hdc, oldBmp);
                        DeleteObject(font);
                        DeleteObject(hDib);
                    }
                }
                finally
                {
                    DeleteDC(hdc);
                }
            }

            UploadTopDownToTexture(_toastTopDown, _toastBottomUp, ToastW, ToastH, _toastTex);
        }

        private static IntPtr CreateUiFont(int pixelHeight, int weight, string fontFace)
        {
            return CreateFontW(
                -pixelHeight, 0, 0, 0, weight,
                0, 0, 0, 1, 0, 0, ANTIALIASED_QUALITY, 0, fontFace ?? "Microsoft YaHei UI");
        }

        private static void DrawTextItem(
            IntPtr hdc, IntPtr dibBits, Color32[] canvas, int w, int h,
            IntPtr hFont, string text, int left, int top, int right, int bottom, uint alignFlag, Color32 color)
        {
            if (string.IsNullOrEmpty(text)) return;

            int x0 = Math.Max(0, left);
            int y0 = Math.Max(0, top);
            int x1 = Math.Min(w, right);
            int y1 = Math.Min(h, bottom);
            if (x1 <= x0 || y1 <= y0) return;

            // Clear only the target bounding box in the scratch DIB
            byte[] zeroRow = new byte[(x1 - x0) * 4];
            for (int y = y0; y < y1; y++)
            {
                IntPtr rowPtr = new IntPtr(dibBits.ToInt64() + (y * w + x0) * 4);
                Marshal.Copy(zeroRow, 0, rowPtr, zeroRow.Length);
            }

            IntPtr oldFont = SelectObject(hdc, hFont);
            RECT rc = new RECT { Left = left, Top = top, Right = right, Bottom = bottom };
            DrawTextW(hdc, text, text.Length, ref rc, alignFlag | DT_VCENTER | DT_SINGLELINE | DT_NOPREFIX);
            SelectObject(hdc, oldFont);

            byte[] rowBytes = new byte[(x1 - x0) * 4];
            for (int y = y0; y < y1; y++)
            {
                IntPtr rowPtr = new IntPtr(dibBits.ToInt64() + (y * w + x0) * 4);
                Marshal.Copy(rowPtr, rowBytes, 0, rowBytes.Length);
                int dstBase = y * w + x0;
                for (int i = 0; i < (x1 - x0); i++)
                {
                    int b = rowBytes[i * 4];
                    int g = rowBytes[i * 4 + 1];
                    int r = rowBytes[i * 4 + 2];
                    int lum = (r + g + b) / 3;
                    if (lum <= 2) continue;

                    float a = (lum / 255f) * (color.a / 255f);
                    BlendPixel(ref canvas[dstBase + i], color, a);
                }
            }
        }

        private static void UploadTopDownToTexture(Color32[] topDown, Color32[] bottomUp, int w, int h, Texture2D tex)
        {
            for (int y = 0; y < h; y++)
            {
                Array.Copy(topDown, y * w, bottomUp, (h - 1 - y) * w, w);
            }
            tex.SetPixels32(bottomUp);
            tex.Apply(false, false);
        }

        private static void FillRect(Color32[] buf, int w, int h, int x0, int y0, int x1, int y1, Color32 col)
        {
            int sx = Math.Max(0, x0);
            int sy = Math.Max(0, y0);
            int ex = Math.Min(w, x1);
            int ey = Math.Min(h, y1);
            float a = col.a / 255f;
            for (int y = sy; y < ey; y++)
            {
                int row = y * w;
                for (int x = sx; x < ex; x++)
                {
                    BlendPixel(ref buf[row + x], col, a);
                }
            }
        }

        private static void FillRoundedRect(Color32[] buf, int w, int h, float left, float top, float right, float bottom, float radius, Color32 col)
        {
            int x0 = Math.Max(0, (int)Math.Floor(left - 1f));
            int x1 = Math.Min(w - 1, (int)Math.Ceiling(right + 1f));
            int y0 = Math.Max(0, (int)Math.Floor(top - 1f));
            int y1 = Math.Min(h - 1, (int)Math.Ceiling(bottom + 1f));

            float innerL = left + radius;
            float innerR = right - radius;
            float innerT = top + radius;
            float innerB = bottom - radius;

            for (int y = y0; y <= y1; y++)
            {
                float py = y + 0.5f;
                int row = y * w;
                for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f;
                    float dx = 0f;
                    if (px < innerL) dx = innerL - px;
                    else if (px > innerR) dx = px - innerR;

                    float dy = 0f;
                    if (py < innerT) dy = innerT - py;
                    else if (py > innerB) dy = py - innerB;

                    float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                    float cov = radius + 0.5f - dist;
                    if (cov <= 0f) continue;
                    if (cov > 1f) cov = 1f;

                    BlendPixel(ref buf[row + x], col, cov * (col.a / 255f));
                }
            }
        }

        private static void BlendPixel(ref Color32 dst, Color32 src, float srcAlpha)
        {
            if (srcAlpha <= 0f) return;
            if (srcAlpha >= 0.999f && dst.a == 255)
            {
                dst.r = src.r;
                dst.g = src.g;
                dst.b = src.b;
                return;
            }

            float dstA = dst.a / 255f;
            float outA = srcAlpha + dstA * (1f - srcAlpha);
            if (outA <= 0.0001f) return;

            float invOut = 1f / outA;
            dst.r = (byte)Math.Min(255, (int)((src.r * srcAlpha + dst.r * dstA * (1f - srcAlpha)) * invOut + 0.5f));
            dst.g = (byte)Math.Min(255, (int)((src.g * srcAlpha + dst.g * dstA * (1f - srcAlpha)) * invOut + 0.5f));
            dst.b = (byte)Math.Min(255, (int)((src.b * srcAlpha + dst.b * dstA * (1f - srcAlpha)) * invOut + 0.5f));
            dst.a = (byte)Math.Min(255, (int)(outA * 255f + 0.5f));
        }
    }
}
