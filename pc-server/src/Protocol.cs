using System;

namespace WatchControlServer
{
    public enum WatchOpcode : byte
    {
        MouseMove = 0x01,
        MouseButton = 0x02,
        MouseScroll = 0x03,
        PresentCmd = 0x04,
        MediaCmd = 0x05,
        GyroDelta = 0x06,
        Imu6Dof = 0x07,
        Ping = 0x0F
    }

    public enum MouseButtonId : byte
    {
        Left = 0,
        Right = 1,
        Middle = 2
    }

    public enum MouseButtonAction : byte
    {
        Click = 0,
        Down = 1,
        Up = 2,
        DoubleClick = 3
    }

    public enum PresentCommand : byte
    {
        NextSlide = 0x01,
        PrevSlide = 0x02,
        StartSlideshow = 0x03,
        StartFromCurrent = 0x04,
        ExitSlideshow = 0x05,
        BlackScreen = 0x06
    }

    public enum MediaCommand : byte
    {
        PlayPause = 0x01,
        NextTrack = 0x02,
        PrevTrack = 0x03,
        VolumeUp = 0x04,
        VolumeDown = 0x05,
        Mute = 0x06
    }

    public struct WatchPacket
    {
        public byte Seq;
        public WatchOpcode Opcode;
        public short Arg1;
        public short Arg2;
        public byte Byte1;
        public byte Byte2;
        // 6-DoF IMU fields (Opcode 0x07)
        public short Ax;
        public short Ay;
        public short Az;
        public short Gx10;
        public short Gy10;
        public short Gz10;
        public byte DtMs;
        public bool HasCompass;
        public ushort Heading10;
    }

    public static class Protocol
    {
        public static readonly Guid ServiceUuid = new Guid("7a657070-5743-4f4e-5452-4f4c00000001");
        public static readonly Guid CommandCharUuid = new Guid("7a657070-5743-4f4e-5452-4f4c00000002");
        public static readonly Guid StatusCharUuid = new Guid("7a657070-5743-4f4e-5452-4f4c00000003");

        public static bool TryParse(byte[] data, out WatchPacket packet)
        {
            packet = new WatchPacket();
            if (data == null || data.Length < 2)
            {
                return false;
            }

            packet.Seq = data[0];
            byte rawOp = data[1];
            packet.Opcode = (WatchOpcode)rawOp;

            switch (packet.Opcode)
            {
                case WatchOpcode.MouseMove:
                    if (data.Length < 6) return false;
                    packet.Arg1 = ReadInt16LE(data, 2); // dx
                    packet.Arg2 = ReadInt16LE(data, 4); // dy
                    return true;

                case WatchOpcode.MouseButton:
                    if (data.Length < 4) return false;
                    if (data[2] > (byte)MouseButtonId.Middle) return false;
                    if (data[3] > (byte)MouseButtonAction.DoubleClick) return false;
                    packet.Byte1 = data[2]; // button
                    packet.Byte2 = data[3]; // action
                    return true;

                case WatchOpcode.MouseScroll:
                    if (data.Length < 6) return false;
                    packet.Arg1 = ReadInt16LE(data, 2); // vertical
                    packet.Arg2 = ReadInt16LE(data, 4); // horizontal
                    return true;

                case WatchOpcode.PresentCmd:
                    if (data.Length < 3) return false;
                    if (data[2] < (byte)PresentCommand.NextSlide || data[2] > (byte)PresentCommand.BlackScreen) return false;
                    packet.Byte1 = data[2];
                    return true;

                case WatchOpcode.MediaCmd:
                    if (data.Length < 3) return false;
                    if (data[2] < (byte)MediaCommand.PlayPause || data[2] > (byte)MediaCommand.Mute) return false;
                    packet.Byte1 = data[2];
                    return true;

                case WatchOpcode.GyroDelta:
                    if (data.Length < 7) return false;
                    packet.Arg1 = ReadInt16LE(data, 2); // yawDps * 10
                    packet.Arg2 = ReadInt16LE(data, 4); // pitchDps * 10
                    packet.Byte1 = data[6];             // flags (bit 0 = recenter)
                    return true;

                case WatchOpcode.Imu6Dof:
                    if (data.Length < 16) return false;
                    packet.Ax = ReadInt16LE(data, 2);   // cm/s^2
                    packet.Ay = ReadInt16LE(data, 4);   // cm/s^2
                    packet.Az = ReadInt16LE(data, 6);   // cm/s^2
                    packet.Gx10 = ReadInt16LE(data, 8); // DPS * 10
                    packet.Gy10 = ReadInt16LE(data, 10);// DPS * 10
                    packet.Gz10 = ReadInt16LE(data, 12);// DPS * 10
                    packet.DtMs = data[14];             // 1..255 ms
                    packet.Byte1 = data[15];            // flags (bit 0 = reset yaw, bit 1 = compass valid)
                    if (data.Length >= 18 && (packet.Byte1 & 0x02) != 0)
                    {
                        packet.HasCompass = true;
                        packet.Heading10 = (ushort)(data[16] | (data[17] << 8));
                    }
                    return true;

                case WatchOpcode.Ping:
                    return true;

                default:
                    return false;
            }
        }

        public static short ReadInt16LE(byte[] data, int offset)
        {
            return (short)(data[offset] | (data[offset + 1] << 8));
        }

        public static string FormatMacAddress(ulong address)
        {
            return string.Format(
                "{0:X2}:{1:X2}:{2:X2}:{3:X2}:{4:X2}:{5:X2}",
                (address >> 40) & 0xFF,
                (address >> 32) & 0xFF,
                (address >> 24) & 0xFF,
                (address >> 16) & 0xFF,
                (address >> 8) & 0xFF,
                address & 0xFF
            );
        }
    }

    public class SequenceDeduplicator
    {
        private bool _hasLast;
        private byte _lastSeq;
        private DateTime _lastTimeUtc;
        private readonly int _windowMs;

        public SequenceDeduplicator(int windowMs)
        {
            _windowMs = windowMs;
        }

        public bool IsDuplicate(byte seq, DateTime nowUtc)
        {
            if (_hasLast && _lastSeq == seq && (nowUtc - _lastTimeUtc).TotalMilliseconds < _windowMs)
            {
                return true;
            }
            _hasLast = true;
            _lastSeq = seq;
            _lastTimeUtc = nowUtc;
            return false;
        }

        public void Reset()
        {
            _hasLast = false;
        }
    }
}
