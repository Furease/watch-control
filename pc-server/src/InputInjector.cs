using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace WatchControlServer
{
    public interface IInputInjector
    {
        void MoveMouseRelative(int dx, int dy);
        void SendMouseButton(MouseButtonId button, MouseButtonAction action);
        void SendMouseScroll(int vertical, int horizontal);
        void SendPresentationCommand(PresentCommand cmd);
        void SendMediaCommand(MediaCommand cmd);
    }

    public class Win32InputInjector : IInputInjector
    {
        private const uint INPUT_MOUSE = 0;
        private const uint INPUT_KEYBOARD = 1;

        private const uint MOUSEEVENTF_MOVE = 0x0001;
        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const uint MOUSEEVENTF_LEFTUP = 0x0004;
        private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        private const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
        private const uint MOUSEEVENTF_MIDDLEUP = 0x0040;
        private const uint MOUSEEVENTF_WHEEL = 0x0800;
        private const uint MOUSEEVENTF_HWHEEL = 0x1000;

        private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        private const uint KEYEVENTF_KEYUP = 0x0002;

        // Virtual Key Codes
        private const ushort VK_SHIFT = 0x10;
        private const ushort VK_ESCAPE = 0x1B;
        private const ushort VK_LEFT = 0x25;
        private const ushort VK_RIGHT = 0x27;
        private const ushort VK_B = 0x42;
        private const ushort VK_F5 = 0x74;
        private const ushort VK_VOLUME_MUTE = 0xAD;
        private const ushort VK_VOLUME_DOWN = 0xAE;
        private const ushort VK_VOLUME_UP = 0xAF;
        private const ushort VK_MEDIA_NEXT_TRACK = 0xB0;
        private const ushort VK_MEDIA_PREV_TRACK = 0xB1;
        private const ushort VK_MEDIA_PLAY_PAUSE = 0xB3;

        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT
        {
            public uint type;
            public InputUnion u;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        private static readonly int InputSize = Marshal.SizeOf(typeof(INPUT));

        public static int GetNativeInputStructSize()
        {
            return InputSize;
        }

        public void MoveMouseRelative(int dx, int dy)
        {
            if (dx == 0 && dy == 0) return;
            INPUT[] inputs = new INPUT[1];
            inputs[0].type = INPUT_MOUSE;
            inputs[0].u.mi.dx = dx;
            inputs[0].u.mi.dy = dy;
            inputs[0].u.mi.dwFlags = MOUSEEVENTF_MOVE;
            SendInput(1, inputs, InputSize);
        }

        public void SendMouseButton(MouseButtonId button, MouseButtonAction action)
        {
            uint downFlag;
            uint upFlag;
            switch (button)
            {
                case MouseButtonId.Right:
                    downFlag = MOUSEEVENTF_RIGHTDOWN;
                    upFlag = MOUSEEVENTF_RIGHTUP;
                    break;
                case MouseButtonId.Middle:
                    downFlag = MOUSEEVENTF_MIDDLEDOWN;
                    upFlag = MOUSEEVENTF_MIDDLEUP;
                    break;
                default:
                    downFlag = MOUSEEVENTF_LEFTDOWN;
                    upFlag = MOUSEEVENTF_LEFTUP;
                    break;
            }

            switch (action)
            {
                case MouseButtonAction.Down:
                    SendMouseFlag(downFlag);
                    break;
                case MouseButtonAction.Up:
                    SendMouseFlag(upFlag);
                    break;
                case MouseButtonAction.Click:
                    SendMouseClickPair(downFlag, upFlag);
                    break;
                case MouseButtonAction.DoubleClick:
                    SendMouseClickPair(downFlag, upFlag);
                    Thread.Sleep(35);
                    SendMouseClickPair(downFlag, upFlag);
                    break;
            }
        }

        public void SendMouseScroll(int vertical, int horizontal)
        {
            if (vertical != 0)
            {
                INPUT[] inputs = new INPUT[1];
                inputs[0].type = INPUT_MOUSE;
                inputs[0].u.mi.mouseData = unchecked((uint)vertical);
                inputs[0].u.mi.dwFlags = MOUSEEVENTF_WHEEL;
                SendInput(1, inputs, InputSize);
            }
            if (horizontal != 0)
            {
                INPUT[] inputs = new INPUT[1];
                inputs[0].type = INPUT_MOUSE;
                inputs[0].u.mi.mouseData = unchecked((uint)horizontal);
                inputs[0].u.mi.dwFlags = MOUSEEVENTF_HWHEEL;
                SendInput(1, inputs, InputSize);
            }
        }

        public void SendPresentationCommand(PresentCommand cmd)
        {
            switch (cmd)
            {
                case PresentCommand.NextSlide:
                    TapKey(VK_RIGHT, true);
                    break;
                case PresentCommand.PrevSlide:
                    TapKey(VK_LEFT, true);
                    break;
                case PresentCommand.StartSlideshow:
                    TapKey(VK_F5, false);
                    break;
                case PresentCommand.StartFromCurrent:
                    TapKeyCombo(VK_SHIFT, VK_F5);
                    break;
                case PresentCommand.ExitSlideshow:
                    TapKey(VK_ESCAPE, false);
                    break;
                case PresentCommand.BlackScreen:
                    TapKey(VK_B, false);
                    break;
            }
        }

        public void SendMediaCommand(MediaCommand cmd)
        {
            switch (cmd)
            {
                case MediaCommand.PlayPause:
                    TapKey(VK_MEDIA_PLAY_PAUSE, true);
                    break;
                case MediaCommand.NextTrack:
                    TapKey(VK_MEDIA_NEXT_TRACK, true);
                    break;
                case MediaCommand.PrevTrack:
                    TapKey(VK_MEDIA_PREV_TRACK, true);
                    break;
                case MediaCommand.VolumeUp:
                    TapKey(VK_VOLUME_UP, true);
                    break;
                case MediaCommand.VolumeDown:
                    TapKey(VK_VOLUME_DOWN, true);
                    break;
                case MediaCommand.Mute:
                    TapKey(VK_VOLUME_MUTE, true);
                    break;
            }
        }

        private void SendMouseFlag(uint flag)
        {
            INPUT[] inputs = new INPUT[1];
            inputs[0].type = INPUT_MOUSE;
            inputs[0].u.mi.dwFlags = flag;
            SendInput(1, inputs, InputSize);
        }

        private void SendMouseClickPair(uint downFlag, uint upFlag)
        {
            INPUT[] inputs = new INPUT[2];
            inputs[0].type = INPUT_MOUSE;
            inputs[0].u.mi.dwFlags = downFlag;
            inputs[1].type = INPUT_MOUSE;
            inputs[1].u.mi.dwFlags = upFlag;
            SendInput(2, inputs, InputSize);
        }

        private void TapKey(ushort vk, bool extended)
        {
            uint ext = extended ? KEYEVENTF_EXTENDEDKEY : 0;
            INPUT[] inputs = new INPUT[2];
            inputs[0].type = INPUT_KEYBOARD;
            inputs[0].u.ki.wVk = vk;
            inputs[0].u.ki.dwFlags = ext;
            inputs[1].type = INPUT_KEYBOARD;
            inputs[1].u.ki.wVk = vk;
            inputs[1].u.ki.dwFlags = ext | KEYEVENTF_KEYUP;
            SendInput(2, inputs, InputSize);
        }

        private void TapKeyCombo(ushort modifierVk, ushort keyVk)
        {
            INPUT[] inputs = new INPUT[4];
            inputs[0].type = INPUT_KEYBOARD;
            inputs[0].u.ki.wVk = modifierVk;
            inputs[1].type = INPUT_KEYBOARD;
            inputs[1].u.ki.wVk = keyVk;
            inputs[2].type = INPUT_KEYBOARD;
            inputs[2].u.ki.wVk = keyVk;
            inputs[2].u.ki.dwFlags = KEYEVENTF_KEYUP;
            inputs[3].type = INPUT_KEYBOARD;
            inputs[3].u.ki.wVk = modifierVk;
            inputs[3].u.ki.dwFlags = KEYEVENTF_KEYUP;
            SendInput(4, inputs, InputSize);
        }
    }

    public class DryRunInputInjector : IInputInjector
    {
        public void MoveMouseRelative(int dx, int dy)
        {
            Console.WriteLine(string.Format("[DRY-RUN] MoveMouseRelative({0}, {1})", dx, dy));
        }

        public void SendMouseButton(MouseButtonId button, MouseButtonAction action)
        {
            Console.WriteLine(string.Format("[DRY-RUN] MouseButton({0}, {1})", button, action));
        }

        public void SendMouseScroll(int vertical, int horizontal)
        {
            Console.WriteLine(string.Format("[DRY-RUN] MouseScroll(v={0}, h={1})", vertical, horizontal));
        }

        public void SendPresentationCommand(PresentCommand cmd)
        {
            Console.WriteLine(string.Format("[DRY-RUN] Presentation({0})", cmd));
        }

        public void SendMediaCommand(MediaCommand cmd)
        {
            Console.WriteLine(string.Format("[DRY-RUN] Media({0})", cmd));
        }
    }
}
