using System;
using System.Runtime.InteropServices;
using KidoRecomp.Runtime;

namespace KidoRecomp.Runtime
{
    public static class XInputNative
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct XINPUT_GAMEPAD
        {
            public ushort wButtons;
            public byte bLeftTrigger;
            public byte bRightTrigger;
            public short sThumbLX;
            public short sThumbLY;
            public short sThumbRX;
            public short sThumbRY;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct XINPUT_STATE
        {
            public uint dwPacketNumber;
            public XINPUT_GAMEPAD Gamepad;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct XINPUT_VIBRATION
        {
            public ushort wLeftMotorSpeed;
            public ushort wRightMotorSpeed;
        }

        public const ushort DPAD_UP = 0x0001;
        public const ushort DPAD_DOWN = 0x0002;
        public const ushort DPAD_LEFT = 0x0004;
        public const ushort DPAD_RIGHT = 0x0008;
        public const ushort START = 0x0010;
        public const ushort BACK = 0x0020;
        public const ushort LEFT_THUMB = 0x0040;
        public const ushort RIGHT_THUMB = 0x0080;
        public const ushort LEFT_SHOULDER = 0x0100;
        public const ushort RIGHT_SHOULDER = 0x0200;
        public const ushort BUTTON_A = 0x1000;
        public const ushort BUTTON_B = 0x2000;
        public const ushort BUTTON_X = 0x4000;
        public const ushort BUTTON_Y = 0x8000;

        private static int _dllVariant; // 0 = xinput1_4, 1 = xinput1_3, 2 = xinput9_1_0, 3 = disabled

        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
        private static extern uint XInputGetState_14(uint dwUserIndex, out XINPUT_STATE pState);

        [DllImport("xinput1_4.dll", EntryPoint = "XInputSetState")]
        private static extern uint XInputSetState_14(uint dwUserIndex, ref XINPUT_VIBRATION pVibration);

        [DllImport("xinput1_3.dll", EntryPoint = "XInputGetState")]
        private static extern uint XInputGetState_13(uint dwUserIndex, out XINPUT_STATE pState);

        [DllImport("xinput1_3.dll", EntryPoint = "XInputSetState")]
        private static extern uint XInputSetState_13(uint dwUserIndex, ref XINPUT_VIBRATION pVibration);

        [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")]
        private static extern uint XInputGetState_910(uint dwUserIndex, out XINPUT_STATE pState);

        [DllImport("xinput9_1_0.dll", EntryPoint = "XInputSetState")]
        private static extern uint XInputSetState_910(uint dwUserIndex, ref XINPUT_VIBRATION pVibration);

        public static bool TryGetState(int userIndex, out XINPUT_STATE state)
        {
            state = default(XINPUT_STATE);
            if (userIndex < 0 || userIndex > 3 || _dllVariant >= 3) return false;

            while (_dllVariant < 3)
            {
                try
                {
                    uint res;
                    if (_dllVariant == 0) res = XInputGetState_14((uint)userIndex, out state);
                    else if (_dllVariant == 1) res = XInputGetState_13((uint)userIndex, out state);
                    else res = XInputGetState_910((uint)userIndex, out state);
                    return res == 0u;
                }
                catch (DllNotFoundException)
                {
                    _dllVariant++;
                }
                catch (EntryPointNotFoundException)
                {
                    _dllVariant++;
                }
                catch
                {
                    _dllVariant = 3;
                    return false;
                }
            }
            return false;
        }

        public static void SetVibration(int userIndex, int largeMotor255, int smallMotor255)
        {
            if (userIndex < 0 || userIndex > 3 || _dllVariant >= 3) return;
            if (!RecompConfig.VibrationEnabled)
            {
                largeMotor255 = 0;
                smallMotor255 = 0;
            }

            if (largeMotor255 < 0) largeMotor255 = 0;
            if (largeMotor255 > 255) largeMotor255 = 255;
            if (smallMotor255 < 0) smallMotor255 = 0;
            if (smallMotor255 > 255) smallMotor255 = 255;

            XINPUT_VIBRATION vib = new XINPUT_VIBRATION
            {
                wLeftMotorSpeed = (ushort)(largeMotor255 * 257),
                wRightMotorSpeed = (ushort)(smallMotor255 * 257)
            };

            try
            {
                if (_dllVariant == 0) XInputSetState_14((uint)userIndex, ref vib);
                else if (_dllVariant == 1) XInputSetState_13((uint)userIndex, ref vib);
                else if (_dllVariant == 2) XInputSetState_910((uint)userIndex, ref vib);
            }
            catch { }
        }

        public static void StopAllVibration()
        {
            XINPUT_VIBRATION zero = default(XINPUT_VIBRATION);
            for (uint i = 0; i < 4; i++)
            {
                try
                {
                    if (_dllVariant == 0) XInputSetState_14(i, ref zero);
                    else if (_dllVariant == 1) XInputSetState_13(i, ref zero);
                    else if (_dllVariant == 2) XInputSetState_910(i, ref zero);
                }
                catch { }
            }
        }
    }
}

namespace UnityEngine.PS4
{
    public sealed class PS4Input
    {
        public enum ConnectionType
        {
            Local,
            RemoteVita,
            RemoteDualshock4
        }

        public enum DeviceClass
        {
            Standard,
            Guitar,
            Drum,
            DjTurntable,
            Dancemat,
            Navigation,
            SteeringWheel,
            Stick,
            FlightStick,
            Gun
        }

        public delegate void UserServiceEventDelegate(uint eventtype, uint userid);

        public enum OnlineStatus
        {
            Unknown,
            NotSignedUp,
            UserSignedOut,
            SignedIn
        }

        public struct LoggedInUser
        {
            public int status;
            public bool primaryUser;
            public int userId;
            public int color;
            public string userName;
            public int padHandle;
            public int aimHandle;
            public int move0Handle;
            public int move1Handle;
            public long accountId;
            public OnlineStatus onlineStatus;
        }

        public static UserServiceEventDelegate OnUserServiceEvent;

        private PS4Input() { }

        public static bool PadIsConnected(int id)
        {
            if (id == 0) return true; // Keep slot 0 available for Keyboard/Mouse + primary pad
            XInputNative.XINPUT_STATE state;
            return XInputNative.TryGetState(id, out state);
        }

        public static void PadSetVibration(int id, int largeMotor, int smallMotor)
        {
            int targetPad = (id >= 0 && id <= 3) ? id : HybridInput.ActivePadIndex;
            XInputNative.SetVibration(targetPad, largeMotor, smallMotor);
        }

        public static void PadSetLightBar(int id, int red, int green, int blue) { }
        public static void PadResetLightBar(int id) { }
        public static void PadResetOrientation(int id) { }
        public static void PadSetMotionSensorState(int id, bool bEnable) { }
        public static void PadSetTiltCorrectionState(int id, bool bEnable) { }
        public static void PadSetAngularVelocityDeadbandState(int id, bool bEnable) { }

        public static Vector3 PadGetLastAcceleration(int id) => default(Vector3);
        public static Vector3 PadGetLastGyro(int id) => default(Vector3);
        public static Vector4 PadGetLastOrientation(int id) => new Vector4(0f, 0f, 0f, 1f);

        public static LoggedInUser GetUsersDetails(int slot)
        {
            return BuildLocalUser(slot);
        }

        public static LoggedInUser RefreshUsersDetails(int slot)
        {
            return BuildLocalUser(slot);
        }

        private static LoggedInUser BuildLocalUser(int slot)
        {
            return new LoggedInUser
            {
                status = 1,
                primaryUser = (slot <= 1),
                userId = 1,
                color = 0,
                userName = Environment.UserName ?? "Player",
                padHandle = 1,
                aimHandle = -1,
                move0Handle = -1,
                move1Handle = -1,
                accountId = 1L,
                onlineStatus = OnlineStatus.SignedIn
            };
        }
    }

    public sealed class Utility
    {
        public enum SystemServiceFlag
        {
            SystemUiOverlaid,
            InBackgroundExecution,
            CpuMode7CpuNormal,
            GameLiveStreamingOnAir,
            OutOfVrPlayArea
        }

        public enum sceSystemServiceEventType
        {
            ON_RESUME = 268435456,
            OPEN_SHARE_MENU = 805306368
        }

        public delegate void SystemServiceEventDelegate(sceSystemServiceEventType type);
        public delegate void SystemServiceFlagEventDelegate(SystemServiceFlag flagindex, bool newValue);

        public static bool isSystemUiOverlaid => false;
        public static bool isInBackgroundExecution => false;
    }
}
