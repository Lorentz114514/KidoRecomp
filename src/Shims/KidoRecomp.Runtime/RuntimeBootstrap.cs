using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KidoRecomp.Runtime
{
    public static class RuntimeBootstrap
    {
        private static bool _initialized;
        private static bool _exiting;
        internal static bool BootstrapperAlive;
        internal static string CurrentSceneName = string.Empty;

        [DllImport("kernel32.dll")]
        private static extern void ExitProcess(uint uExitCode);

        public static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;
            BootstrapperAlive = true;

            try
            {
                RecompConfig.Load();
                TrainerState.ApplyStartupConfig();
                RecompLog.Info(string.Format(
                    "Initializing KidoRecomp Runtime (Resolution={0}x{1}, Fullscreen={2}, TargetFPS={3}, VSync={4}, Vibration={5})",
                    RecompConfig.Width, RecompConfig.Height, RecompConfig.Fullscreen,
                    RecompConfig.TargetFps, RecompConfig.VSyncCount, RecompConfig.VibrationEnabled));

                ApplyDisplaySettings(applyResolution: true);
                SceneManager.sceneLoaded += OnSceneLoaded;

                GameObject host = new GameObject("KidoRecompHost");
                host.hideFlags = HideFlags.HideAndDontSave;
                UnityEngine.Object.DontDestroyOnLoad(host);
                host.AddComponent<KidoRecompBehaviour>();
            }
            catch (Exception ex)
            {
                RecompLog.Error("RuntimeBootstrap.Initialize exception: " + ex);
            }
        }

        public static void FlushAndCleanExit()
        {
            if (_exiting) return;
            _exiting = true;
            try
            {
                XInputNative.StopAllVibration();
                RecompLog.Info("Application quitting cleanly after save flush.");
            }
            catch
            {
            }

            // Terminate cleanly with exit code 0 before Unity 2017.4's legacy D3D11 swapchain
            // teardown faults inside Windows 11 24H2 d3d11!D3DKMTOpenResource.
            ExitProcess(0u);
        }

        internal static void ApplyDisplaySettings(bool applyResolution)
        {
            Application.runInBackground = true;
            QualitySettings.vSyncCount = RecompConfig.VSyncCount;
            Application.targetFrameRate = RecompConfig.TargetFps;

            if (applyResolution)
            {
                if (Screen.width != RecompConfig.Width || Screen.height != RecompConfig.Height || Screen.fullScreen != RecompConfig.Fullscreen)
                {
                    Screen.SetResolution(RecompConfig.Width, RecompConfig.Height, RecompConfig.Fullscreen);
                }
            }
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            try
            {
                CurrentSceneName = scene.name ?? string.Empty;
                RecompLog.Info("Scene loaded: '" + CurrentSceneName + "' (buildIndex=" + scene.buildIndex + ")");
                ApplyDisplaySettings(applyResolution: false);
                DisableUnsupportedPostEffects();
                SyncSceneMaterialProperties();
                PromptManager.NotifySceneChanged();
            }
            catch (Exception ex)
            {
                RecompLog.Warn("OnSceneLoaded warning: " + ex.Message);
            }
        }

        internal static void DisableUnsupportedPostEffects()
        {
            MonoBehaviour[] behaviours = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>();
            if (behaviours == null) return;

            for (int i = 0; i < behaviours.Length; i++)
            {
                MonoBehaviour mb = behaviours[i];
                if (mb == null || !mb.enabled) continue;
                string typeName = mb.GetType().FullName;
                if (typeName == "MKGlowSystem.MKGlow" ||
                    typeName == "SSAOPro" ||
                    typeName == "AmplifyColorEffect" ||
                    typeName == "AmplifyColorBase")
                {
                    mb.enabled = false;
                }
            }
        }

        internal static void SyncSceneMaterialProperties()
        {
            // When custom particle/FX shaders (which used _Color) are remapped to built-in D3D11
            // particle shaders (which use _TintColor), copy _Color -> _TintColor (or vice versa)
            // so particle transparency and tinting match the original PS4 look.
            Renderer[] renderers = UnityEngine.Object.FindObjectsOfType<Renderer>();
            if (renderers == null) return;

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                Material[] mats = r.sharedMaterials;
                if (mats == null) continue;

                for (int j = 0; j < mats.Length; j++)
                {
                    Material m = mats[j];
                    if (m == null) continue;
                    bool hasColor = m.HasProperty("_Color");
                    bool hasTint = m.HasProperty("_TintColor");
                    if (hasTint && hasColor)
                    {
                        Color c = m.GetColor("_Color");
                        Color t = m.GetColor("_TintColor");
                        if (t.r == 0.5f && t.g == 0.5f && t.b == 0.5f && t.a == 0.5f &&
                            (c.r != 1f || c.g != 1f || c.b != 1f || c.a != 1f))
                        {
                            m.SetColor("_TintColor", new Color(c.r * 0.5f, c.g * 0.5f, c.b * 0.5f, c.a * 0.5f));
                        }
                    }
                }
            }
        }
    }

    public sealed class KidoRecompBehaviour : MonoBehaviour
    {
        private int _frameCounter;
        private bool _autoTestStarted;
        private bool _pendingCleanQuit;

        private void Start()
        {
            string autoEnv = Environment.GetEnvironmentVariable("KIDO_RECOMP_AUTOTEST");
            if (string.Equals(autoEnv, "1", StringComparison.OrdinalIgnoreCase))
            {
                _autoTestStarted = true;
                StartCoroutine(RunAutoTestSequence());
            }
        }

        private void Update()
        {
            if (_pendingCleanQuit)
            {
                _pendingCleanQuit = false;
                Application.Quit();
                return;
            }

            _frameCounter++;
            if (_frameCounter <= 10)
            {
                // GameSystem.Awake() hardcodes QualitySettings.vSyncCount = 1 on startup;
                // re-apply user preferences during initial boot frames.
                QualitySettings.vSyncCount = RecompConfig.VSyncCount;
                Application.targetFrameRate = RecompConfig.TargetFps;
            }

            // Toggle fullscreen on F11 or Alt+Enter
            bool altEnter = (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) && Input.GetKeyDown(KeyCode.Return);
            if (Input.GetKeyDown(KeyCode.F11) || altEnter)
            {
                RecompConfig.Fullscreen = !Screen.fullScreen;
                Screen.SetResolution(RecompConfig.Width, RecompConfig.Height, RecompConfig.Fullscreen);
                RecompLog.Info("Toggled Fullscreen -> " + RecompConfig.Fullscreen);
            }

            // Cycle button prompt style live on F10: Auto -> KeyboardMouse -> Xbox -> PlayStation -> Switch
            if (Input.GetKeyDown(KeyCode.F10))
            {
                int next = ((int)RecompConfig.PromptMode + 1) % 5;
                RecompConfig.PromptMode = (PromptModeSetting)next;
                PromptManager.RequestImmediateRefresh();
                RecompLog.Info("Switched Button Prompt Mode -> " + RecompConfig.PromptMode);
            }

            // Capture screenshot on F12
            if (Input.GetKeyDown(KeyCode.F12) && !_autoTestStarted)
            {
                string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                StartCoroutine(CaptureBmpCoroutine("screenshot_" + stamp + ".bmp"));
            }
        }

        private void LateUpdate()
        {
            PromptManager.UpdatePrompts();
            TrainerOverlay.UpdateOverlay();
        }

        private System.Collections.IEnumerator RunAutoTestSequence()
        {
            RecompLog.Info("AutoTest sequence started.");
            yield return WaitForScene("TitlePS4", 20.0f);
            yield return WaitUnscaled(2.2f);
            yield return CaptureBmpCoroutine("autotest_1_title.bmp");

            // Press Submit (0) on TitlePS4 to open SaveDataPanelPS4
            HybridInput.PulseVirtualInput(0, 4);
            yield return WaitUnscaled(2.2f);

            // Verify all 4 prompt styles on SaveDataPanelPS4 (Confirm / Back / Delete)
            HybridInput.ForcedStyleOverride = PromptDeviceStyle.KeyboardMouse;
            PromptManager.RequestImmediateRefresh();
            yield return null;
            yield return CaptureBmpCoroutine("prompt_menu_kbm.bmp");

            HybridInput.ForcedStyleOverride = PromptDeviceStyle.Xbox;
            PromptManager.RequestImmediateRefresh();
            yield return null;
            yield return CaptureBmpCoroutine("prompt_menu_xbox.bmp");

            HybridInput.ForcedStyleOverride = PromptDeviceStyle.Switch;
            PromptManager.RequestImmediateRefresh();
            yield return null;
            yield return CaptureBmpCoroutine("prompt_menu_switch.bmp");

            HybridInput.ForcedStyleOverride = null;
            PromptManager.RequestImmediateRefresh();

            // Press Submit (0) on SaveDataPanelPS4 to launch new game (OpenningPs4) or enter MainMenuPS4
            HybridInput.PulseVirtualInput(0, 4);
            yield return WaitUnscaled(2.5f);

            if (string.Equals(RuntimeBootstrap.CurrentSceneName, "MainMenuPS4", StringComparison.OrdinalIgnoreCase))
            {
                yield return WaitUnscaled(2.2f);
                // 1) Press Submit (0) on Panel_MainMenu ("選擇關卡") to open Panel_StagePS4
                HybridInput.PulseVirtualInput(0, 4);
                yield return WaitUnscaled(1.5f);
                // 2) Press Submit (0) on Panel_StagePS4 to launch Stage 1 (Level_Ch01_PS4)!
                HybridInput.PulseVirtualInput(0, 4);
                yield return WaitForGameplayStage(25.0f);
            }
            else
            {
                yield return WaitForScene("OpenningPs4", 15.0f);
                yield return WaitUnscaled(11.2f);
                HybridInput.ForcedStyleOverride = PromptDeviceStyle.KeyboardMouse;
                PromptManager.RequestImmediateRefresh();
                yield return null;
                yield return CaptureBmpCoroutine("autotest_3_opening.bmp");

                // Press Option (10) on OpenningPs4 ("按鈕跳過。") -> Panel_End triggers OnExit after 3.0s
                HybridInput.PulseVirtualInput(10, 6);
                yield return WaitForGameplayStage(25.0f);
            }

            yield return WaitUnscaled(5.5f);
            HybridInput.ForcedStyleOverride = PromptDeviceStyle.KeyboardMouse;
            PromptManager.RequestImmediateRefresh();
            yield return null;
            yield return CaptureBmpCoroutine("stage1_cutscene_kbm.bmp");

            // Skip the in-engine Stage 1 intro cutscene (Option = 10) to enter live Combat HUD!
            HybridInput.PulseVirtualInput(10, 6);
            yield return WaitUnscaled(3.8f);

            HybridInput.ForcedStyleOverride = PromptDeviceStyle.KeyboardMouse;
            PromptManager.RequestImmediateRefresh();
            yield return null;
            yield return CaptureBmpCoroutine("prompt_hud_kbm.bmp");

            HybridInput.ForcedStyleOverride = PromptDeviceStyle.Xbox;
            PromptManager.RequestImmediateRefresh();
            yield return null;
            yield return CaptureBmpCoroutine("prompt_hud_xbox.bmp");

            HybridInput.ForcedStyleOverride = PromptDeviceStyle.Switch;
            PromptManager.RequestImmediateRefresh();
            yield return null;
            yield return CaptureBmpCoroutine("prompt_hud_switch.bmp");

            HybridInput.ForcedStyleOverride = PromptDeviceStyle.PlayStation;
            PromptManager.RequestImmediateRefresh();
            yield return null;
            yield return CaptureBmpCoroutine("prompt_hud_ps4.bmp");

            // Open Pause Menu (Panel_ExitPopUp) and verify prompt icons (no PS4 OPTIONS icon on KBM/Xbox!)
            HybridInput.ForcedStyleOverride = PromptDeviceStyle.KeyboardMouse;
            HybridInput.PulseVirtualInput(10, 4);
            yield return WaitUnscaled(1.2f);
            PromptManager.RequestImmediateRefresh();
            yield return null;
            yield return CaptureBmpCoroutine("prompt_pause_kbm.bmp");

            HybridInput.ForcedStyleOverride = PromptDeviceStyle.Xbox;
            PromptManager.RequestImmediateRefresh();
            yield return null;
            yield return CaptureBmpCoroutine("prompt_pause_xbox.bmp");

            // Resume from Pause Menu (Option = 10)
            HybridInput.ForcedStyleOverride = PromptDeviceStyle.KeyboardMouse;
            HybridInput.PulseVirtualInput(10, 4);
            yield return WaitUnscaled(0.8f);

            // Activate Stage 1 Tutorial1 panel directly to visually verify all Tutorial1 prompt icons
            Transform tut1Tr = null;
            Transform[] allTrs = UnityEngine.Object.FindObjectsOfType<Transform>();
            if (allTrs != null)
            {
                for (int ti = 0; ti < allTrs.Length; ti++)
                {
                    Transform t = allTrs[ti];
                    if (t != null && string.Equals(t.name, "Panel_Tutorial", StringComparison.OrdinalIgnoreCase))
                    {
                        for (int ci = 0; ci < t.childCount; ci++)
                        {
                            Transform ch = t.GetChild(ci);
                            if (ch != null && string.Equals(ch.name, "Tutorial1", StringComparison.OrdinalIgnoreCase))
                            {
                                tut1Tr = ch;
                                break;
                            }
                        }
                        if (tut1Tr != null) break;
                    }
                }
            }
            if (tut1Tr != null && tut1Tr.gameObject != null)
            {
                tut1Tr.gameObject.SetActive(true);
                yield return WaitUnscaled(1.2f);
                HybridInput.ForcedStyleOverride = PromptDeviceStyle.KeyboardMouse;
                PromptManager.RequestImmediateRefresh();
                yield return null;
                yield return CaptureBmpCoroutine("prompt_tutorial1_kbm.bmp");

                HybridInput.ForcedStyleOverride = PromptDeviceStyle.Xbox;
                PromptManager.RequestImmediateRefresh();
                yield return null;
                yield return CaptureBmpCoroutine("prompt_tutorial1_xbox.bmp");

                tut1Tr.gameObject.SetActive(false);
                yield return null;
            }

            // Verify F1 In-Game Trainer Overlay + Infinite SP HUD + Hammer Weapon Switch in Stage 1!
            HybridInput.ForcedStyleOverride = PromptDeviceStyle.KeyboardMouse;
            TrainerState.GodMode = true;
            TrainerState.NoCooldown = true;
            TrainerState.InfiniteSp = true;
            TrainerState.UnlockAllWeapons = true;
            TrainerState.DamagePresetIndex = 2; // 5x Damage
            TrainerOverlay.SetMenuOpenForTest(true);
            TrainerOverlay.ShowToast("无敌模式 / 无限技能与全武器已开启！");
            yield return WaitUnscaled(0.4f);

            // Switch to Hammer (Weapon1 = L2 = index 8) right inside Stage 1!
            HybridInput.PulseVirtualInput(8, 4);
            yield return WaitUnscaled(0.8f);
            yield return CaptureBmpCoroutine("trainer_overlay_stage1.bmp");

            // Reset test trainer state cleanly
            TrainerOverlay.SetMenuOpenForTest(false);
            TrainerState.ApplyStartupConfig();
            TrainerState.DamagePresetIndex = 0;
            TrainerState.SpeedPresetIndex = 2;
            HybridInput.ForcedStyleOverride = null;

            yield return null;
            yield return null;
            RecompLog.Info("AutoTest sequence completed successfully; scheduling clean quit.");
            _pendingCleanQuit = true;
        }

        private static System.Collections.IEnumerator WaitForScene(string sceneName, float timeoutSeconds)
        {
            float deadline = Time.unscaledTime + timeoutSeconds;
            while (Time.unscaledTime < deadline)
            {
                if (string.Equals(RuntimeBootstrap.CurrentSceneName, sceneName, StringComparison.OrdinalIgnoreCase))
                {
                    yield break;
                }
                yield return null;
            }
            RecompLog.Warn("WaitForScene timed out waiting for: " + sceneName);
        }

        private static System.Collections.IEnumerator WaitForGameplayStage(float timeoutSeconds)
        {
            float deadline = Time.unscaledTime + timeoutSeconds;
            while (Time.unscaledTime < deadline)
            {
                string active = RuntimeBootstrap.CurrentSceneName;
                if (!string.IsNullOrEmpty(active) &&
                    active.StartsWith("Level_", StringComparison.OrdinalIgnoreCase))
                {
                    yield break;
                }
                yield return null;
            }
            RecompLog.Warn("WaitForGameplayStage timed out; active scene=" + RuntimeBootstrap.CurrentSceneName);
        }

        private static System.Collections.IEnumerator WaitUnscaled(float seconds)
        {
            float end = Time.unscaledTime + seconds;
            while (Time.unscaledTime < end)
            {
                yield return null;
            }
        }

        private static System.Collections.IEnumerator CaptureBmpCoroutine(string fileName)
        {
            yield return new WaitForEndOfFrame();
            try
            {
                int w = Screen.width;
                int h = Screen.height;
                Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0f, 0f, w, h), 0, 0);
                tex.Apply();
                Color32[] pixels = tex.GetPixels32();
                UnityEngine.Object.Destroy(tex);

                string dir = System.IO.Path.Combine(System.IO.Path.Combine(RecompConfig.GetDataRoot(), "logs"), "screenshots");
                if (!System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir);
                string outPath = System.IO.Path.Combine(dir, fileName);
                WriteBmp24(outPath, w, h, pixels);
                RecompLog.Info("Saved screenshot: " + outPath);
            }
            catch (Exception ex)
            {
                RecompLog.Warn("CaptureBmpCoroutine failed: " + ex.Message);
            }
        }

        private static void WriteBmp24(string path, int w, int h, Color32[] pixels)
        {
            int rowStride = (w * 3 + 3) & ~3;
            int imageSize = rowStride * h;
            byte[] bmp = new byte[54 + imageSize];

            bmp[0] = (byte)'B';
            bmp[1] = (byte)'M';
            WriteInt32LE(bmp, 2, 54 + imageSize);
            WriteInt32LE(bmp, 10, 54);
            WriteInt32LE(bmp, 14, 40);
            WriteInt32LE(bmp, 18, w);
            WriteInt32LE(bmp, 22, h); // bottom-up matches Unity's bottom-up Color32[] directly!
            bmp[26] = 1;
            bmp[28] = 24;
            WriteInt32LE(bmp, 34, imageSize);

            for (int y = 0; y < h; y++)
            {
                int srcRow = y * w;
                int dstRow = 54 + y * rowStride;
                for (int x = 0; x < w; x++)
                {
                    Color32 c = pixels[srcRow + x];
                    int p = dstRow + x * 3;
                    bmp[p] = c.b;
                    bmp[p + 1] = c.g;
                    bmp[p + 2] = c.r;
                }
            }
            System.IO.File.WriteAllBytes(path, bmp);
        }

        private static void WriteInt32LE(byte[] buf, int offset, int value)
        {
            buf[offset] = (byte)(value & 0xFF);
            buf[offset + 1] = (byte)((value >> 8) & 0xFF);
            buf[offset + 2] = (byte)((value >> 16) & 0xFF);
            buf[offset + 3] = (byte)((value >> 24) & 0xFF);
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
            {
                XInputNative.StopAllVibration();
            }
        }

        private void OnApplicationQuit()
        {
            XInputNative.StopAllVibration();
            if (!RuntimeBootstrap.BootstrapperAlive)
            {
                RuntimeBootstrap.FlushAndCleanExit();
            }
        }
    }
}
