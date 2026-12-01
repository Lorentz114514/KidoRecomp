using System;
using UnityEngine;

namespace KidoRecomp.Runtime
{
    public static class HybridInput
    {
        // Elen.eInputEvent indices:
        private const int IDX_SUBMIT = 0;
        private const int IDX_CANCEL = 1;
        private const int IDX_CROSS = 2;     // Attack
        private const int IDX_CIRCLE = 3;    // Skill_3
        private const int IDX_SQUARE = 4;    // Skill_1
        private const int IDX_TRIANGLE = 5;  // Skill_2
        private const int IDX_L1 = 6;        // Skill_4
        private const int IDX_R1 = 7;        // Dash
        private const int IDX_L2 = 8;        // WeaponSwitch_1
        private const int IDX_R2 = 9;        // WeaponSwitch_2
        private const int IDX_OPTION = 10;   // Pause / Skip Cutscene
        private const int IDX_LEFT = 11;
        private const int IDX_RIGHT = 12;
        private const int IDX_UP = 13;
        private const int IDX_DOWN = 14;
        private const int IDX_LEFT_D = 15;
        private const int IDX_RIGHT_D = 16;
        private const int IDX_UP_D = 17;
        private const int IDX_DOWN_D = 18;
        private const int IDX_FUNCTION = 21; // Equip / Delete Save in menus
        private const int IDX_CHEAT = 22;

        // Context states passed by patched Elen.InputManager.Update():
        public const int CTX_MENU_OR_OPENING = 0;
        public const int CTX_GAMEPLAY = 1;
        public const int CTX_PAUSED = 2;
        public const int CTX_CUTSCENE = 3;
        public const int CTX_TUTORIAL = 4;

        private const short STICK_DEADZONE = 11500; // ~0.35 of 32767
        private const byte TRIGGER_DEADZONE = 76;   // ~0.30 of 255

        public static int ActivePadIndex { get; private set; }
        public static bool UsingController { get; private set; }
        public static bool IsGameplayContextActive { get; private set; }
        public static PromptDeviceStyle LastDetectedControllerStyle { get; private set; } = PromptDeviceStyle.Xbox;
        public static PromptDeviceStyle? ForcedStyleOverride { get; set; }

        private static Vector3 _lastMousePos;
        private static bool _mousePosInitialized;
        private static readonly int[] _simulatedPulseFrames = new int[23];
        private static int _lastLoggedContextState = -1;

        public static PromptDeviceStyle EffectivePromptStyle
        {
            get
            {
                if (ForcedStyleOverride.HasValue) return ForcedStyleOverride.Value;

                switch (RecompConfig.PromptMode)
                {
                    case PromptModeSetting.KeyboardMouse:
                        return PromptDeviceStyle.KeyboardMouse;
                    case PromptModeSetting.Xbox:
                        return PromptDeviceStyle.Xbox;
                    case PromptModeSetting.PlayStation:
                        return PromptDeviceStyle.PlayStation;
                    case PromptModeSetting.Switch:
                        return PromptDeviceStyle.Switch;
                    default:
                        return UsingController ? LastDetectedControllerStyle : PromptDeviceStyle.KeyboardMouse;
                }
            }
        }

        public static void PulseVirtualInput(int eventIndex, int frames = 3)
        {
            if (eventIndex >= 0 && eventIndex < _simulatedPulseFrames.Length)
            {
                _simulatedPulseFrames[eventIndex] = frames;
            }
        }

        static HybridInput()
        {
            RecompConfig.Load();
            ActivePadIndex = RecompConfig.PreferredPadIndex;
            if (RecompConfig.LauncherPadHint.HasValue)
            {
                LastDetectedControllerStyle = RecompConfig.LauncherPadHint.Value;
                UsingController = true;
            }
            else if (RecompConfig.IsBigPictureMode)
            {
                LastDetectedControllerStyle = GamepadDetector.DetectedControllerStyle;
                UsingController = true;
            }
        }

        public static int CheckTitleStartPressed()
        {
            for (int i = 0; i < 4; i++)
            {
                XInputNative.XINPUT_STATE st;
                if (XInputNative.TryGetState(i, out st))
                {
                    ushort b = st.Gamepad.wButtons;
                    if ((b & (XInputNative.BUTTON_A | XInputNative.BUTTON_B | XInputNative.START | XInputNative.BUTTON_X | XInputNative.BUTTON_Y)) != 0)
                    {
                        ActivePadIndex = i;
                        UsingController = true;
                        LastDetectedControllerStyle = GamepadDetector.DetectedControllerStyle;
                        return i;
                    }
                }
            }

            GamepadDetector.DirectPadSample dSample;
            PromptDeviceStyle dStyle;
            if (GamepadDetector.TryPollDirectInputFallback(out dSample, out dStyle))
            {
                if (dSample.BottomFace || dSample.RightFace || dSample.StartOptions || dSample.LeftFace || dSample.TopFace)
                {
                    UsingController = true;
                    LastDetectedControllerStyle = dStyle;
                    return 0;
                }
            }

            if (Input.GetKey(KeyCode.Return) ||
                Input.GetKey(KeyCode.KeypadEnter) ||
                Input.GetKey(KeyCode.Space) ||
                Input.GetKey(KeyCode.J) ||
                (Application.isFocused && Input.GetMouseButtonDown(0)))
            {
                UsingController = false;
                return 0;
            }

            return -1;
        }

        public static void UpdateInput(bool[] currPressed, bool[] prevPressed, bool isGameplayActive)
        {
            UpdateInputEx(currPressed, prevPressed, isGameplayActive ? CTX_GAMEPLAY : CTX_MENU_OR_OPENING);
        }

        public static void UpdateInputEx(bool[] currPressed, bool[] prevPressed, int contextState)
        {
            bool isGameplayActive = (contextState == CTX_GAMEPLAY);
            IsGameplayContextActive = isGameplayActive;

            if (contextState != _lastLoggedContextState)
            {
                _lastLoggedContextState = contextState;
                RecompLog.Info("Input context state -> " + contextState);
            }

            if (currPressed == null || prevPressed == null) return;
            int len = currPressed.Length < 23 ? currPressed.Length : 23;

            for (int i = 0; i < len; i++)
            {
                prevPressed[i] = currPressed[i];
                currPressed[i] = false;
            }

            // Detect significant mouse movement in menus/gameplay to switch prompt icons back to KBM smoothly
            if (Application.isFocused)
            {
                Vector3 mp = Input.mousePosition;
                if (!_mousePosInitialized)
                {
                    _lastMousePos = mp;
                    _mousePosInitialized = true;
                }
                else
                {
                    float dx = mp.x - _lastMousePos.x;
                    float dy = mp.y - _lastMousePos.y;
                    if ((dx * dx + dy * dy) > 64f) // > 8px movement
                    {
                        UsingController = false;
                        _lastMousePos = mp;
                    }
                }
            }

            bool swapMenuButtons = RecompConfig.SwapConfirmCancel;

            // 1. Poll XInput controllers (prefer ActivePadIndex, auto-switch on button press)
            XInputNative.XINPUT_STATE padState = default(XInputNative.XINPUT_STATE);
            bool hasPad = XInputNative.TryGetState(ActivePadIndex, out padState);

            for (int i = 0; i < 4; i++)
            {
                if (i == ActivePadIndex && hasPad) continue;
                XInputNative.XINPUT_STATE other;
                if (XInputNative.TryGetState(i, out other))
                {
                    if (other.Gamepad.wButtons != 0 || other.Gamepad.bLeftTrigger > TRIGGER_DEADZONE || other.Gamepad.bRightTrigger > TRIGGER_DEADZONE)
                    {
                        ActivePadIndex = i;
                        padState = other;
                        hasPad = true;
                        break;
                    }
                    if (!hasPad)
                    {
                        ActivePadIndex = i;
                        padState = other;
                        hasPad = true;
                    }
                }
            }

            if (hasPad)
            {
                ushort btns = padState.Gamepad.wButtons;
                short lx = padState.Gamepad.sThumbLX;
                short ly = padState.Gamepad.sThumbLY;

                bool padAny = btns != 0 ||
                              padState.Gamepad.bLeftTrigger > TRIGGER_DEADZONE ||
                              padState.Gamepad.bRightTrigger > TRIGGER_DEADZONE ||
                              lx < -STICK_DEADZONE || lx > STICK_DEADZONE ||
                              ly < -STICK_DEADZONE || ly > STICK_DEADZONE;
                if (padAny)
                {
                    UsingController = true;
                    LastDetectedControllerStyle = GamepadDetector.DetectedControllerStyle;
                }

                if ((btns & XInputNative.BUTTON_A) != 0)
                {
                    currPressed[swapMenuButtons ? IDX_CANCEL : IDX_SUBMIT] = true;
                    currPressed[IDX_CROSS] = true;
                }
                if ((btns & XInputNative.BUTTON_B) != 0)
                {
                    currPressed[swapMenuButtons ? IDX_SUBMIT : IDX_CANCEL] = true;
                    currPressed[IDX_CIRCLE] = true;
                }
                if ((btns & XInputNative.BUTTON_X) != 0)
                {
                    currPressed[IDX_SQUARE] = true;
                }
                if ((btns & XInputNative.BUTTON_Y) != 0)
                {
                    currPressed[IDX_TRIANGLE] = true;
                    currPressed[IDX_FUNCTION] = true;
                }
                if ((btns & XInputNative.LEFT_SHOULDER) != 0) currPressed[IDX_L1] = true;
                if ((btns & XInputNative.RIGHT_SHOULDER) != 0) currPressed[IDX_R1] = true;
                if (padState.Gamepad.bLeftTrigger > TRIGGER_DEADZONE) currPressed[IDX_L2] = true;
                if (padState.Gamepad.bRightTrigger > TRIGGER_DEADZONE) currPressed[IDX_R2] = true;
                if ((btns & XInputNative.START) != 0) currPressed[IDX_OPTION] = true;

                bool dLeft = (btns & XInputNative.DPAD_LEFT) != 0;
                bool dRight = (btns & XInputNative.DPAD_RIGHT) != 0;
                bool dUp = (btns & XInputNative.DPAD_UP) != 0;
                bool dDown = (btns & XInputNative.DPAD_DOWN) != 0;

                bool sLeft = lx < -STICK_DEADZONE;
                bool sRight = lx > STICK_DEADZONE;
                bool sUp = ly > STICK_DEADZONE;
                bool sDown = ly < -STICK_DEADZONE;

                if (dLeft || sLeft) { currPressed[IDX_LEFT] = true; currPressed[IDX_LEFT_D] = true; }
                if (dRight || sRight) { currPressed[IDX_RIGHT] = true; currPressed[IDX_RIGHT_D] = true; }
                if (dUp || sUp) { currPressed[IDX_UP] = true; currPressed[IDX_UP_D] = true; }
                if (dDown || sDown) { currPressed[IDX_DOWN] = true; currPressed[IDX_DOWN_D] = true; }
            }
            else
            {
                // 1b. DirectInput fallback for native DualShock 4 / DualSense / Switch Pro without XInput wrapper
                GamepadDetector.DirectPadSample dSample;
                PromptDeviceStyle dStyle;
                if (GamepadDetector.TryPollDirectInputFallback(out dSample, out dStyle))
                {
                    UsingController = true;
                    LastDetectedControllerStyle = dStyle;

                    if (dSample.BottomFace)
                    {
                        currPressed[swapMenuButtons ? IDX_CANCEL : IDX_SUBMIT] = true;
                        currPressed[IDX_CROSS] = true;
                    }
                    if (dSample.RightFace)
                    {
                        currPressed[swapMenuButtons ? IDX_SUBMIT : IDX_CANCEL] = true;
                        currPressed[IDX_CIRCLE] = true;
                    }
                    if (dSample.LeftFace) currPressed[IDX_SQUARE] = true;
                    if (dSample.TopFace) { currPressed[IDX_TRIANGLE] = true; currPressed[IDX_FUNCTION] = true; }
                    if (dSample.LeftBumper) currPressed[IDX_L1] = true;
                    if (dSample.RightBumper) currPressed[IDX_R1] = true;
                    if (dSample.LeftTrigger) currPressed[IDX_L2] = true;
                    if (dSample.RightTrigger) currPressed[IDX_R2] = true;
                    if (dSample.StartOptions) currPressed[IDX_OPTION] = true;
                    if (dSample.Left) { currPressed[IDX_LEFT] = true; currPressed[IDX_LEFT_D] = true; }
                    if (dSample.Right) { currPressed[IDX_RIGHT] = true; currPressed[IDX_RIGHT_D] = true; }
                    if (dSample.Up) { currPressed[IDX_UP] = true; currPressed[IDX_UP_D] = true; }
                    if (dSample.Down) { currPressed[IDX_DOWN] = true; currPressed[IDX_DOWN_D] = true; }
                }
            }

            // 2. Poll Keyboard & Mouse (skip Alt+Enter so fullscreen toggle doesn't click UI)
            bool trainerMenuOpen = TrainerOverlay.IsMenuOpen;
            bool allowMouseCombat = !TrainerOverlay.IsPointerInsideMenu;

            bool altHeld = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            bool enterPressed = !trainerMenuOpen && !altHeld && (Input.GetKey(KeyCode.Return) || Input.GetKey(KeyCode.KeypadEnter));
            bool escPressed = Input.GetKey(KeyCode.Escape);

            bool kLeft = Input.GetKey(KeyCode.A) || (!trainerMenuOpen && Input.GetKey(KeyCode.LeftArrow));
            bool kRight = Input.GetKey(KeyCode.D) || (!trainerMenuOpen && Input.GetKey(KeyCode.RightArrow));
            bool kUp = Input.GetKey(KeyCode.W) || (!trainerMenuOpen && Input.GetKey(KeyCode.UpArrow));
            bool kDown = Input.GetKey(KeyCode.S) || (!trainerMenuOpen && Input.GetKey(KeyCode.DownArrow));

            if (kLeft) { currPressed[IDX_LEFT] = true; currPressed[IDX_LEFT_D] = true; UsingController = false; }
            if (kRight) { currPressed[IDX_RIGHT] = true; currPressed[IDX_RIGHT_D] = true; UsingController = false; }
            if (kUp) { currPressed[IDX_UP] = true; currPressed[IDX_UP_D] = true; UsingController = false; }
            if (kDown) { currPressed[IDX_DOWN] = true; currPressed[IDX_DOWN_D] = true; UsingController = false; }

            if (Application.isFocused && (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1)))
            {
                UsingController = false;
            }

            if (Input.GetKey(KeyCode.F) || Input.GetKey(KeyCode.Delete))
            {
                currPressed[IDX_FUNCTION] = true;
                UsingController = false;
            }

            // 3. State-specific Keyboard & Mouse disambiguation:
            switch (contextState)
            {
                case CTX_GAMEPLAY:
                    if (escPressed || Input.GetKey(KeyCode.Tab))
                    {
                        currPressed[IDX_OPTION] = true;
                        currPressed[IDX_CANCEL] = true;
                        UsingController = false;
                    }
                    if (enterPressed)
                    {
                        currPressed[IDX_SUBMIT] = true;
                        UsingController = false;
                    }
                    if (AnyKeyHeld(RecompConfig.AttackKeys, allowMouseCombat)) { currPressed[IDX_CROSS] = true; UsingController = false; }
                    if (AnyKeyHeld(RecompConfig.Skill1Keys, allowMouseCombat)) { currPressed[IDX_SQUARE] = true; UsingController = false; }
                    if (AnyKeyHeld(RecompConfig.Skill2Keys, allowMouseCombat)) { currPressed[IDX_TRIANGLE] = true; UsingController = false; }
                    if (AnyKeyHeld(RecompConfig.Skill3Keys, allowMouseCombat)) { currPressed[IDX_CIRCLE] = true; UsingController = false; }
                    if (AnyKeyHeld(RecompConfig.Skill4Keys, allowMouseCombat)) { currPressed[IDX_L1] = true; UsingController = false; }
                    if (AnyKeyHeld(RecompConfig.DashKeys, allowMouseCombat)) { currPressed[IDX_R1] = true; UsingController = false; }
                    if (AnyKeyHeld(RecompConfig.Weapon1Keys, allowMouseCombat)) { currPressed[IDX_L2] = true; UsingController = false; }
                    if (AnyKeyHeld(RecompConfig.Weapon2Keys, allowMouseCombat)) { currPressed[IDX_R2] = true; UsingController = false; }
                    break;

                case CTX_PAUSED:
                    // Pause Menu (Panel_ExitPopUp): Submit=0 selects item, Option=10 resumes game
                    if (enterPressed || Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.J))
                    {
                        currPressed[IDX_SUBMIT] = true;
                        UsingController = false;
                    }
                    if (escPressed || Input.GetKey(KeyCode.Backspace) || Input.GetKey(KeyCode.Tab))
                    {
                        currPressed[IDX_OPTION] = true;
                        currPressed[IDX_CANCEL] = true;
                        UsingController = false;
                    }
                    break;

                case CTX_CUTSCENE:
                    // In-Stage Story Cutscene: Esc/Tab triggers Option=10 to skip; Click/J/Enter/Space advances dialogue
                    if (escPressed || Input.GetKey(KeyCode.Tab))
                    {
                        currPressed[IDX_OPTION] = true;
                        UsingController = false;
                    }
                    if (enterPressed || Input.GetKey(KeyCode.Space))
                    {
                        currPressed[IDX_SUBMIT] = true;
                        currPressed[IDX_CROSS] = true;
                        UsingController = false;
                    }
                    if (AnyKeyHeld(RecompConfig.AttackKeys, allowMouseButtons: true))
                    {
                        currPressed[IDX_CROSS] = true;
                        UsingController = false;
                    }
                    break;

                case CTX_TUTORIAL:
                    // In-Stage Tutorial Popup (Tutorial1..5): closes on DEFAULT_ATTACK (IDX_CROSS = 2).
                    // Allow AttackKeys (Mouse0 Left-Click / J) AND Enter / Space / Esc to close cleanly.
                    if (AnyKeyHeld(RecompConfig.AttackKeys, allowMouseButtons: true) ||
                        enterPressed ||
                        Input.GetKey(KeyCode.Space) ||
                        escPressed ||
                        Input.GetKey(KeyCode.Backspace))
                    {
                        currPressed[IDX_CROSS] = true;
                        currPressed[IDX_SUBMIT] = true;
                        UsingController = false;
                    }
                    break;

                case CTX_MENU_OR_OPENING:
                default:
                    bool isOpening = string.Equals(RuntimeBootstrap.CurrentSceneName, "OpenningPs4", StringComparison.OrdinalIgnoreCase);
                    if (enterPressed || Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.J))
                    {
                        currPressed[IDX_SUBMIT] = true;
                        if (isOpening) currPressed[IDX_OPTION] = true;
                        UsingController = false;
                    }
                    if (escPressed || Input.GetKey(KeyCode.Backspace))
                    {
                        currPressed[IDX_CANCEL] = true;
                        currPressed[IDX_OPTION] = true;
                        UsingController = false;
                    }
                    if (Input.GetKey(KeyCode.Tab))
                    {
                        currPressed[IDX_OPTION] = true;
                        UsingController = false;
                    }
                    break;
            }

            for (int i = 0; i < len && i < _simulatedPulseFrames.Length; i++)
            {
                if (_simulatedPulseFrames[i] > 0)
                {
                    currPressed[i] = true;
                    _simulatedPulseFrames[i]--;
                }
            }
        }

        private static bool AnyKeyHeld(KeyCode[] keys, bool allowMouseButtons)
        {
            if (keys == null) return false;
            for (int i = 0; i < keys.Length; i++)
            {
                KeyCode k = keys[i];
                if (k >= KeyCode.Mouse0 && k <= KeyCode.Mouse4)
                {
                    if (!allowMouseButtons || !Application.isFocused) continue;
                }
                if (Input.GetKey(k)) return true;
            }
            return false;
        }
    }
}
