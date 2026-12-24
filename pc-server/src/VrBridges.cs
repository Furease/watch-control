using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace WatchControlServer
{
    public struct VrTelemetrySnapshot
    {
        public QuaternionF Orientation;
        public double YawDeg;
        public double PitchDeg;
        public double RollDeg;
        public double PosXCm;
        public double PosYCm;
        public double PosZCm;
        public double TipXCm;
        public double TipYCm;
        public double TipZCm;
        public double ArmLengthCm;
        public bool ArmPivotEnabled;
        public bool CompassFusionEnabled;
        public bool CompassLocked;
        public double CompassHeadingDeg;
        public float LinAx;
        public float LinAy;
        public float LinAz;
        public float AccelG;
        public double RateHz;
        public long TotalImuPackets;
        public bool StreamActive;
        public bool SlimeVrEnabled;
        public bool SlimeVrConnected;
        public string SlimeVrStatus;
        public bool OpenTrackEnabled;
        public bool VerticalMount;
    }

    public static class VrPacketEncoder
    {
        public const int SlimePacketHeartbeat = 0;
        public const int SlimePacketHandshake = 3;
        public const int SlimePacketAccel = 4;
        public const int SlimePacketPingPong = 10;
        public const int SlimePacketSensorInfo = 15;
        public const int SlimePacketRotationData = 17;

        public static byte[] BuildSlimeHandshake(long packetNum, string firmwareName, byte[] mac6)
        {
            byte[] fwBytes = Encoding.ASCII.GetBytes(firmwareName ?? "WatchControl-Active2");
            if (fwBytes.Length > 255) Array.Resize(ref fwBytes, 255);
            byte[] mac = (mac6 != null && mac6.Length == 6) ? mac6 : new byte[] { 0x57, 0x43, 0x41, 0x32, 0x00, 0x01 };

            // Header(12) + board(4) + imu(4) + mcu(4) + imuInfo(12) + protoVer(4) + fwLen(1) + fw + mac(6)
            byte[] buf = new byte[41 + fwBytes.Length + 6];
            int pos = 0;
            WriteInt32BE(buf, ref pos, SlimePacketHandshake);
            WriteInt64BE(buf, ref pos, packetNum);
            WriteInt32BE(buf, ref pos, 0);  // BoardType: Unknown/Custom
            WriteInt32BE(buf, ref pos, 0);  // ImuType: Unknown/Generic 6-DoF
            WriteInt32BE(buf, ref pos, 0);  // McuType: Unknown
            WriteInt32BE(buf, ref pos, 0);  // imuInfo[0]
            WriteInt32BE(buf, ref pos, 0);  // imuInfo[1]
            WriteInt32BE(buf, ref pos, 0);  // imuInfo[2]
            WriteInt32BE(buf, ref pos, 17); // Protocol version 17
            buf[pos++] = (byte)fwBytes.Length;
            Buffer.BlockCopy(fwBytes, 0, buf, pos, fwBytes.Length);
            pos += fwBytes.Length;
            Buffer.BlockCopy(mac, 0, buf, pos, 6);
            return buf;
        }

        public static byte[] BuildSlimeSensorInfo(long packetNum, byte sensorId, byte sensorStatus, byte sensorType)
        {
            byte[] buf = new byte[15];
            int pos = 0;
            WriteInt32BE(buf, ref pos, SlimePacketSensorInfo);
            WriteInt64BE(buf, ref pos, packetNum);
            buf[pos++] = sensorId;
            buf[pos++] = sensorStatus; // 1 = OK
            buf[pos++] = sensorType;   // 0 = Generic IMU
            return buf;
        }

        public static byte[] BuildSlimeRotationData(long packetNum, byte sensorId, QuaternionF q)
        {
            // 12-byte header + sensorId(1) + dataType(1) + 4 floats(16) + accuracy(1) = 31 bytes
            byte[] buf = new byte[31];
            int pos = 0;
            WriteInt32BE(buf, ref pos, SlimePacketRotationData);
            WriteInt64BE(buf, ref pos, packetNum);
            buf[pos++] = sensorId;
            buf[pos++] = 1; // DataType: NORMAL
            WriteFloatBE(buf, ref pos, q.X);
            WriteFloatBE(buf, ref pos, q.Y);
            WriteFloatBE(buf, ref pos, q.Z);
            WriteFloatBE(buf, ref pos, q.W);
            buf[pos++] = 0; // accuracyInfo
            return buf;
        }

        public static byte[] BuildSlimeAccel(long packetNum, byte sensorId, float ax, float ay, float az)
        {
            // 12-byte header + 3 floats(12) + sensorId(1) = 25 bytes
            byte[] buf = new byte[25];
            int pos = 0;
            WriteInt32BE(buf, ref pos, SlimePacketAccel);
            WriteInt64BE(buf, ref pos, packetNum);
            WriteFloatBE(buf, ref pos, ax);
            WriteFloatBE(buf, ref pos, ay);
            WriteFloatBE(buf, ref pos, az);
            buf[pos++] = sensorId;
            return buf;
        }

        public static byte[] BuildSlimeHeartbeat(long packetNum)
        {
            byte[] buf = new byte[12];
            int pos = 0;
            WriteInt32BE(buf, ref pos, SlimePacketHeartbeat);
            WriteInt64BE(buf, ref pos, packetNum);
            return buf;
        }

        /// <summary>
        /// OpenTrack UDP protocol: 6 IEEE-754 little-endian doubles (48 bytes)
        /// [x, y, z, yaw, pitch, roll]
        /// </summary>
        public static byte[] BuildOpenTrackPacket(double x, double y, double z, double yawDeg, double pitchDeg, double rollDeg)
        {
            byte[] buf = new byte[48];
            WriteDoubleLE(buf, 0, x);
            WriteDoubleLE(buf, 8, y);
            WriteDoubleLE(buf, 16, z);
            WriteDoubleLE(buf, 24, yawDeg);
            WriteDoubleLE(buf, 32, pitchDeg);
            WriteDoubleLE(buf, 40, rollDeg);
            return buf;
        }

        private static void WriteInt32BE(byte[] buf, ref int pos, int val)
        {
            buf[pos++] = (byte)((val >> 24) & 0xFF);
            buf[pos++] = (byte)((val >> 16) & 0xFF);
            buf[pos++] = (byte)((val >> 8) & 0xFF);
            buf[pos++] = (byte)(val & 0xFF);
        }

        private static void WriteInt64BE(byte[] buf, ref int pos, long val)
        {
            buf[pos++] = (byte)((val >> 56) & 0xFF);
            buf[pos++] = (byte)((val >> 48) & 0xFF);
            buf[pos++] = (byte)((val >> 40) & 0xFF);
            buf[pos++] = (byte)((val >> 32) & 0xFF);
            buf[pos++] = (byte)((val >> 24) & 0xFF);
            buf[pos++] = (byte)((val >> 16) & 0xFF);
            buf[pos++] = (byte)((val >> 8) & 0xFF);
            buf[pos++] = (byte)(val & 0xFF);
        }

        private static void WriteFloatBE(byte[] buf, ref int pos, float val)
        {
            byte[] b = BitConverter.GetBytes(val);
            if (BitConverter.IsLittleEndian)
            {
                buf[pos++] = b[3];
                buf[pos++] = b[2];
                buf[pos++] = b[1];
                buf[pos++] = b[0];
            }
            else
            {
                Buffer.BlockCopy(b, 0, buf, pos, 4);
                pos += 4;
            }
        }

        private static void WriteDoubleLE(byte[] buf, int offset, double val)
        {
            byte[] b = BitConverter.GetBytes(val);
            if (!BitConverter.IsLittleEndian) Array.Reverse(b);
            Buffer.BlockCopy(b, 0, buf, offset, 8);
        }
    }

    public class SlimeVrUdpClient : IDisposable
    {
        private readonly string _host;
        private readonly int _port;
        private readonly byte[] _trackerMac;
        private UdpClient _udp;
        private IPEndPoint _serverEndPoint;
        private Thread _rxThread;
        private volatile bool _running;
        private volatile bool _connected;
        private long _packetSeq;
        private DateTime _lastHandshakeSentUtc = DateTime.MinValue;
        private DateTime _lastHeartbeatSentUtc = DateTime.MinValue;
        private DateTime _lastServerRxUtc = DateTime.MinValue;
        private readonly object _txLock = new object();

        public bool IsEnabled { get { return _running; } }
        public bool IsConnected { get { return _running && _connected; } }
        public string StatusText
        {
            get
            {
                if (!_running) return "Off";
                if (_connected) return "Handshake OK (127.0.0.1:" + _port + ")";
                return "Waiting for SlimeVR Server (:" + _port + ")...";
            }
        }

        public SlimeVrUdpClient(string host, int port, byte[] trackerMac)
        {
            _host = host;
            _port = port;
            _trackerMac = trackerMac;
        }

        public void Start()
        {
            if (_running) return;
            try
            {
                _serverEndPoint = new IPEndPoint(IPAddress.Parse(_host), _port);
                _udp = new UdpClient(0);
                _udp.Client.ReceiveTimeout = 250;
                _connected = false;
                _running = true;
                _lastHandshakeSentUtc = DateTime.MinValue;
                _lastHeartbeatSentUtc = DateTime.MinValue;

                _rxThread = new Thread(ReceiveLoop);
                _rxThread.IsBackground = true;
                _rxThread.Start();

                MaintainConnection();
            }
            catch
            {
                Stop();
            }
        }

        public void Stop()
        {
            _running = false;
            _connected = false;
            if (_udp != null)
            {
                try { _udp.Close(); } catch { }
                _udp = null;
            }
        }

        public void MaintainConnection()
        {
            if (!_running || _udp == null) return;
            DateTime now = DateTime.UtcNow;

            // Timeout back to handshake if server stopped responding for > 8s
            if (_connected && _lastServerRxUtc != DateTime.MinValue && (now - _lastServerRxUtc).TotalSeconds > 8.0)
            {
                _connected = false;
            }

            if (!_connected)
            {
                if ((now - _lastHandshakeSentUtc).TotalMilliseconds >= 1500)
                {
                    _lastHandshakeSentUtc = now;
                    SendBytes(VrPacketEncoder.BuildSlimeHandshake(NextSeq(), "WatchControl-Active2", _trackerMac));
                }
            }
            else if ((now - _lastHeartbeatSentUtc).TotalMilliseconds >= 850)
            {
                _lastHeartbeatSentUtc = now;
                SendBytes(VrPacketEncoder.BuildSlimeHeartbeat(NextSeq()));
            }
        }

        public void SendImuState(QuaternionF orientation, float linAx, float linAy, float linAz)
        {
            if (!_running || _udp == null) return;
            MaintainConnection();
            if (!_connected) return;

            SendBytes(VrPacketEncoder.BuildSlimeRotationData(NextSeq(), 0, orientation));
            SendBytes(VrPacketEncoder.BuildSlimeAccel(NextSeq(), 0, linAx, linAy, linAz));
        }

        private void ReceiveLoop()
        {
            while (_running && _udp != null)
            {
                try
                {
                    IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                    byte[] data = _udp.Receive(ref remote);
                    if (data == null || data.Length == 0) continue;

                    _lastServerRxUtc = DateTime.UtcNow;

                    // Handshake ack starts with byte 3 + "Hey OVR =D"
                    if (data[0] == 3)
                    {
                        bool wasConnected = _connected;
                        _connected = true;
                        if (!wasConnected)
                        {
                            SendBytes(VrPacketEncoder.BuildSlimeSensorInfo(NextSeq(), 0, 1, 0));
                        }
                    }
                    // Ping-pong (int32 BE == 10): echo exact payload back immediately
                    else if (data.Length >= 4 && data[0] == 0 && data[1] == 0 && data[2] == 0 && data[3] == 10)
                    {
                        SendBytes(data);
                    }
                }
                catch (SocketException)
                {
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch
                {
                }
            }
        }

        private long NextSeq()
        {
            return Interlocked.Increment(ref _packetSeq);
        }

        private void SendBytes(byte[] data)
        {
            lock (_txLock)
            {
                if (_udp == null || !_running) return;
                try
                {
                    _udp.Send(data, data.Length, _serverEndPoint);
                }
                catch
                {
                }
            }
        }

        public void Dispose()
        {
            Stop();
        }
    }

    public class OpenTrackUdpSender : IDisposable
    {
        private readonly IPEndPoint _target;
        private UdpClient _udp;
        private volatile bool _enabled;

        public bool IsEnabled { get { return _enabled; } }

        public OpenTrackUdpSender(string host, int port)
        {
            _target = new IPEndPoint(IPAddress.Parse(host), port);
        }

        public void SetEnabled(bool enable)
        {
            if (enable == _enabled) return;
            _enabled = enable;
            if (enable)
            {
                if (_udp == null) _udp = new UdpClient();
            }
            else
            {
                if (_udp != null)
                {
                    try { _udp.Close(); } catch { }
                    _udp = null;
                }
            }
        }

        public void SendPose(double xCm, double yCm, double zCm, double yawDeg, double pitchDeg, double rollDeg)
        {
            if (!_enabled || _udp == null) return;
            try
            {
                byte[] pkt = VrPacketEncoder.BuildOpenTrackPacket(xCm, yCm, zCm, yawDeg, pitchDeg, rollDeg);
                _udp.Send(pkt, pkt.Length, _target);
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            SetEnabled(false);
        }
    }

    public class VrMotionHub : IDisposable
    {
        private readonly MadgwickAhrs _ahrs = new MadgwickAhrs(0.08);
        private readonly SlimeVrUdpClient _slime;
        private readonly OpenTrackUdpSender _openTrack;
        private readonly object _lock = new object();

        private long _totalImuPackets;
        private long _windowPackets;
        private DateTime _windowStartUtc = DateTime.UtcNow;
        private DateTime _lastImuUtc = DateTime.MinValue;
        private double _rateHz;
        private bool _verticalMount;
        private bool _armPivotEnabled;
        private double _armLengthCm;
        private bool _compassFusionEnabled;

        public VrMotionHub(bool enableSlimeVr, bool enableOpenTrack, bool verticalMount, bool armPivotEnabled, double armLengthCm, bool compassFusionEnabled)
        {
            _verticalMount = verticalMount;
            _armPivotEnabled = armPivotEnabled;
            _armLengthCm = (armLengthCm >= 15.0 && armLengthCm <= 90.0) ? armLengthCm : 40.0;
            _compassFusionEnabled = compassFusionEnabled;
            // Deterministic virtual tracker MAC so SlimeVR keeps the slot assignment across restarts
            byte[] mac = new byte[] { 0x57, 0x43, 0x41, 0x32, 0x56, 0x52 };
            _slime = new SlimeVrUdpClient("127.0.0.1", 6969, mac);
            _openTrack = new OpenTrackUdpSender("127.0.0.1", 4242);

            if (enableSlimeVr) _slime.Start();
            if (enableOpenTrack) _openTrack.SetEnabled(true);
        }

        public bool SlimeVrEnabled { get { return _slime.IsEnabled; } }
        public bool OpenTrackEnabled { get { return _openTrack.IsEnabled; } }
        public bool VerticalMount
        {
            get { lock (_lock) { return _verticalMount; } }
            set { lock (_lock) { _verticalMount = value; } }
        }
        public bool ArmPivotEnabled
        {
            get { lock (_lock) { return _armPivotEnabled; } }
            set { lock (_lock) { _armPivotEnabled = value; } }
        }
        public double ArmLengthCm
        {
            get { lock (_lock) { return _armLengthCm; } }
            set
            {
                if (value >= 15.0 && value <= 90.0)
                {
                    lock (_lock) { _armLengthCm = value; }
                }
            }
        }
        public bool CompassFusionEnabled
        {
            get { lock (_lock) { return _compassFusionEnabled; } }
            set { lock (_lock) { _compassFusionEnabled = value; } }
        }

        public void SetSlimeVrEnabled(bool enable)
        {
            if (enable) _slime.Start();
            else _slime.Stop();
        }

        public void SetOpenTrackEnabled(bool enable)
        {
            _openTrack.SetEnabled(enable);
        }

        public void ResetYaw()
        {
            lock (_lock)
            {
                _ahrs.ResetYaw();
            }
        }

        public void TickMaintenance()
        {
            _slime.MaintainConnection();
        }

        public void OnImuSample(short ax, short ay, short az, short gx10, short gy10, short gz10, byte dtMs, byte flags, bool hasCompass, ushort heading10)
        {
            QuaternionF q;
            double yaw, pitch, roll;
            double posX, posY, posZ;
            bool sendPos;
            float lax, lay, laz;

            lock (_lock)
            {
                double dt = dtMs > 0 ? (dtMs / 1000.0) : 0.025;
                _ahrs.Update(ax, ay, az, gx10 / 10.0, gy10 / 10.0, gz10 / 10.0, dt);

                if (hasCompass && heading10 <= 3600)
                {
                    // Compass samples arrive ~3 Hz (300ms window); pass effective 0.3s fusion window & current yaw spin
                    _ahrs.ApplyCompassHeading(heading10 / 10.0, 0.30, _compassFusionEnabled, gz10 / 10.0);
                }

                if ((flags & 0x01) != 0)
                {
                    _ahrs.ResetYaw();
                }

                q = _ahrs.GetOrientation(_verticalMount);
                _ahrs.GetEulerDegrees(_verticalMount, out yaw, out pitch, out roll);
                double tipX, tipY, tipZ;
                _ahrs.GetArmPivotPositionCm(_armLengthCm, out tipX, out tipY, out tipZ, out posX, out posY, out posZ);
                sendPos = _armPivotEnabled;
                lax = _ahrs.LinAx;
                lay = _ahrs.LinAy;
                laz = _ahrs.LinAz;

                DateTime now = DateTime.UtcNow;
                _totalImuPackets++;
                _windowPackets++;
                _lastImuUtc = now;

                double elapsed = (now - _windowStartUtc).TotalSeconds;
                if (elapsed >= 0.5)
                {
                    _rateHz = _windowPackets / elapsed;
                    _windowPackets = 0;
                    _windowStartUtc = now;
                }
            }

            _slime.SendImuState(q, lax, lay, laz);
            // OpenTrack convention: X=Right, Y=Up (our Z), Z=Forward/Back (our Y)
            if (sendPos)
            {
                _openTrack.SendPose(posX, posZ, posY, yaw, pitch, roll);
            }
            else
            {
                _openTrack.SendPose(0.0, 0.0, 0.0, yaw, pitch, roll);
            }
        }

        public VrTelemetrySnapshot GetSnapshot()
        {
            lock (_lock)
            {
                DateTime now = DateTime.UtcNow;
                bool active = _lastImuUtc != DateTime.MinValue && (now - _lastImuUtc).TotalSeconds < 2.0;
                double yaw, pitch, roll;
                _ahrs.GetEulerDegrees(_verticalMount, out yaw, out pitch, out roll);
                double tipX, tipY, tipZ, posX, posY, posZ;
                _ahrs.GetArmPivotPositionCm(_armLengthCm, out tipX, out tipY, out tipZ, out posX, out posY, out posZ);

                return new VrTelemetrySnapshot
                {
                    Orientation = _ahrs.GetOrientation(_verticalMount),
                    YawDeg = yaw,
                    PitchDeg = pitch,
                    RollDeg = roll,
                    PosXCm = posX,
                    PosYCm = posY,
                    PosZCm = posZ,
                    TipXCm = tipX,
                    TipYCm = tipY,
                    TipZCm = tipZ,
                    ArmLengthCm = _armLengthCm,
                    ArmPivotEnabled = _armPivotEnabled,
                    CompassFusionEnabled = _compassFusionEnabled,
                    CompassLocked = _ahrs.CompassLocked,
                    CompassHeadingDeg = _ahrs.LastCompassHeadingDeg,
                    LinAx = _ahrs.LinAx,
                    LinAy = _ahrs.LinAy,
                    LinAz = _ahrs.LinAz,
                    AccelG = _ahrs.AccelG,
                    RateHz = active ? _rateHz : 0.0,
                    TotalImuPackets = _totalImuPackets,
                    StreamActive = active,
                    SlimeVrEnabled = _slime.IsEnabled,
                    SlimeVrConnected = _slime.IsConnected,
                    SlimeVrStatus = _slime.StatusText,
                    OpenTrackEnabled = _openTrack.IsEnabled,
                    VerticalMount = _verticalMount
                };
            }
        }

        public void Dispose()
        {
            _slime.Dispose();
            _openTrack.Dispose();
        }
    }
}
