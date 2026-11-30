using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace KidoRecomp.Runtime
{
    public static class GamepadDetector
    {
        private const uint RIM_TYPEHID = 2u;
        private const uint RIDI_DEVICEINFO = 0x2000000Bu;

        private const uint VID_SONY = 0x054Cu;
        private const uint VID_NINTENDO = 0x057Eu;
        private const uint VID_MICROSOFT = 0x045Eu;

        [StructLayout(LayoutKind.Sequential)]
        private struct RAWINPUTDEVICELIST
        {
            public IntPtr hDevice;
            public uint dwType;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetRawInputDeviceList(
            [Out] RAWINPUTDEVICELIST[] pRawInputDeviceList,
            ref uint puiNumDevices,
            uint cbSize);

        [DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW", SetLastError = true)]
        private static extern uint GetRawInputDeviceInfo(
            IntPtr hDevice,
            uint uiCommand,
            byte[] pData,
            ref uint pcbSize);

        private static float _nextScanTime = -10f;
        private static PromptDeviceStyle _detectedControllerStyle = PromptDeviceStyle.Xbox;
        private static bool _hasDirectInputSony;
        private static bool _hasDirectInputSwitch;

        public static PromptDeviceStyle DetectedControllerStyle
        {
            get
            {
                RefreshIfNeeded();
                return _detectedControllerStyle;
            }
        }

        public static bool HasDirectInputController
        {
            get
            {
                RefreshIfNeeded();
                return _hasDirectInputSony || _hasDirectInputSwitch;
            }
        }

        public static void RefreshIfNeeded()
        {
            float now = Time.unscaledTime;
            if (now >= 0f && now < _nextScanTime) return;
            _nextScanTime = now + 2.0f;

            bool foundXbox = false;
            bool foundSony = false;
            bool foundSwitch = false;

            // 1. Query Win32 RawInput HID device table for exact USB/Bluetooth Vendor IDs
            try
            {
                uint count = 0;
                uint listStride = (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICELIST));
                if (GetRawInputDeviceList(null, ref count, listStride) == 0 && count > 0)
                {
                    RAWINPUTDEVICELIST[] list = new RAWINPUTDEVICELIST[count];
                    uint fetched = GetRawInputDeviceList(list, ref count, listStride);
                    if (fetched != 0xFFFFFFFFu)
                    {
                        byte[] infoBuf = new byte[32];
                        for (int i = 0; i < fetched && i < list.Length; i++)
                        {
                            if (list[i].dwType != RIM_TYPEHID) continue;
                            uint cbSize = 32u;
                            infoBuf[0] = 32; infoBuf[1] = 0; infoBuf[2] = 0; infoBuf[3] = 0;
                            uint written = GetRawInputDeviceInfo(list[i].hDevice, RIDI_DEVICEINFO, infoBuf, ref cbSize);
                            if (written == 0xFFFFFFFFu || written < 24u) continue;

                            ushort usagePage = (ushort)(infoBuf[20] | (infoBuf[21] << 8));
                            ushort usage = (ushort)(infoBuf[22] | (infoBuf[23] << 8));
                            // Generic Desktop (0x01) -> Joystick (0x04) or GamePad (0x05)
                            if (usagePage != 0x0001 || (usage != 0x0004 && usage != 0x0005)) continue;

                            uint vid = (uint)(infoBuf[8] | (infoBuf[9] << 8) | (infoBuf[10] << 16) | (infoBuf[11] << 24));
                            if (vid == VID_SONY) foundSony = true;
                            else if (vid == VID_NINTENDO) foundSwitch = true;
                            else if (vid == VID_MICROSOFT) foundXbox = true;
                        }
                    }
                }
            }
            catch
            {
            }

            // 2. Also inspect UnityEngine.Input.GetJoystickNames() for Bluetooth / wrapper names
            try
            {
                string[] names = Input.GetJoystickNames();
                if (names != null)
                {
                    for (int i = 0; i < names.Length; i++)
                    {
                        string n = names[i];
                        if (string.IsNullOrEmpty(n)) continue;
                        string lower = n.ToLowerInvariant();
                        if (lower.Contains("dualsense") || lower.Contains("dualshock") ||
                            lower.Contains("wireless controller") || lower.Contains("playstation") ||
                            lower.Contains("ps4") || lower.Contains("ps5"))
                        {
                            foundSony = true;
                        }
                        else if (lower.Contains("pro controller") || lower.Contains("joy-con") ||
                                 lower.Contains("nintendo") || lower.Contains("switch"))
                        {
                            foundSwitch = true;
                        }
                        else if (lower.Contains("xbox") || lower.Contains("xinput"))
                        {
                            foundXbox = true;
                        }
                    }
                }
            }
            catch
            {
            }

            _hasDirectInputSony = foundSony;
            _hasDirectInputSwitch = foundSwitch;

            // Prefer specific non-Xbox physical hardware if detected (even when wrapped via Steam Input/DS4Windows)
            if (foundSony)
                _detectedControllerStyle = PromptDeviceStyle.PlayStation;
            else if (foundSwitch)
                _detectedControllerStyle = PromptDeviceStyle.Switch;
            else if (foundXbox)
                _detectedControllerStyle = PromptDeviceStyle.Xbox;
            else
                _detectedControllerStyle = PromptDeviceStyle.Xbox;
        }

        public struct DirectPadSample
        {
            public bool AnyActive;
            public bool BottomFace; // PS Cross / Switch B
            public bool RightFace;  // PS Circle / Switch A
            public bool LeftFace;   // PS Square / Switch Y
            public bool TopFace;    // PS Triangle / Switch X
            public bool LeftBumper;
            public bool RightBumper;
            public bool LeftTrigger;
            public bool RightTrigger;
            public bool StartOptions;
            public bool Left;
            public bool Right;
            public bool Up;
            public bool Down;
        }

        public static bool TryPollDirectInputFallback(out DirectPadSample sample, out PromptDeviceStyle style)
        {
            sample = default(DirectPadSample);
            style = _detectedControllerStyle;
            RefreshIfNeeded();
            if (!_hasDirectInputSony && !_hasDirectInputSwitch) return false;

            if (_hasDirectInputSony)
            {
                style = PromptDeviceStyle.PlayStation;
                // Standard DualShock 4 / DualSense DirectInput button indices:
                // 0 = Square, 1 = Cross, 2 = Circle, 3 = Triangle, 4 = L1, 5 = R1, 6 = L2, 7 = R2, 9 = Options
                sample.LeftFace = Input.GetKey(KeyCode.JoystickButton0);
                sample.BottomFace = Input.GetKey(KeyCode.JoystickButton1);
                sample.RightFace = Input.GetKey(KeyCode.JoystickButton2);
                sample.TopFace = Input.GetKey(KeyCode.JoystickButton3);
                sample.LeftBumper = Input.GetKey(KeyCode.JoystickButton4);
                sample.RightBumper = Input.GetKey(KeyCode.JoystickButton5);
                sample.LeftTrigger = Input.GetKey(KeyCode.JoystickButton6);
                sample.RightTrigger = Input.GetKey(KeyCode.JoystickButton7);
                sample.StartOptions = Input.GetKey(KeyCode.JoystickButton9);
            }
            else
            {
                style = PromptDeviceStyle.Switch;
                // Nintendo Switch Pro DirectInput button indices:
                // 0 = B (bottom), 1 = A (right), 2 = Y (left), 3 = X (top), 4 = L, 5 = R, 6 = ZL, 7 = ZR, 9 = +
                sample.BottomFace = Input.GetKey(KeyCode.JoystickButton0);
                sample.RightFace = Input.GetKey(KeyCode.JoystickButton1);
                sample.LeftFace = Input.GetKey(KeyCode.JoystickButton2);
                sample.TopFace = Input.GetKey(KeyCode.JoystickButton3);
                sample.LeftBumper = Input.GetKey(KeyCode.JoystickButton4);
                sample.RightBumper = Input.GetKey(KeyCode.JoystickButton5);
                sample.LeftTrigger = Input.GetKey(KeyCode.JoystickButton6);
                sample.RightTrigger = Input.GetKey(KeyCode.JoystickButton7);
                sample.StartOptions = Input.GetKey(KeyCode.JoystickButton9);
            }

            try
            {
                float hx = Input.GetAxisRaw("Horizontal");
                float vy = Input.GetAxisRaw("Vertical");
                if (hx < -0.4f) sample.Left = true;
                if (hx > 0.4f) sample.Right = true;
                if (vy > 0.4f) sample.Up = true;
                if (vy < -0.4f) sample.Down = true;
            }
            catch { }

            sample.AnyActive =
                sample.BottomFace || sample.RightFace || sample.LeftFace || sample.TopFace ||
                sample.LeftBumper || sample.RightBumper || sample.LeftTrigger || sample.RightTrigger ||
                sample.StartOptions || sample.Left || sample.Right || sample.Up || sample.Down;

            return sample.AnyActive;
        }
    }
}
