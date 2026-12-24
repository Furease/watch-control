using System;
using System.Collections.Generic;
using System.IO;

namespace WatchControlServer
{
    public static class Tests
    {
        private class MockInjector : IInputInjector
        {
            public readonly List<string> Calls = new List<string>();

            public void MoveMouseRelative(int dx, int dy)
            {
                Calls.Add(string.Format("MOVE:{0},{1}", dx, dy));
            }

            public void SendMouseButton(MouseButtonId button, MouseButtonAction action)
            {
                Calls.Add(string.Format("BTN:{0},{1}", button, action));
            }

            public void SendMouseScroll(int vertical, int horizontal)
            {
                Calls.Add(string.Format("SCROLL:{0},{1}", vertical, horizontal));
            }

            public void SendPresentationCommand(PresentCommand cmd)
            {
                Calls.Add(string.Format("PRESENT:{0}", cmd));
            }

            public void SendMediaCommand(MediaCommand cmd)
            {
                Calls.Add(string.Format("MEDIA:{0}", cmd));
            }
        }

        private static int _passed;
        private static int _failed;

        public static int RunAll()
        {
            _passed = 0;
            _failed = 0;

            Console.WriteLine("=== Running WatchControlServer Unit Tests ===");

            RunTest("Win32 INPUT struct size matches platform ABI", TestInputStructSize);
            RunTest("Parse MOUSE_MOVE with positive & negative int16", TestParseMouseMove);
            RunTest("Parse MOUSE_BUTTON and reject out-of-range values", TestParseMouseButton);
            RunTest("Parse MOUSE_SCROLL vertical & horizontal", TestParseMouseScroll);
            RunTest("Parse PRESENT_CMD & MEDIA_CMD", TestParsePresentAndMedia);
            RunTest("Parse GYRO_DELTA & PING", TestParseGyroAndPing);
            RunTest("Reject truncated / unknown packets", TestRejectInvalidPackets);
            RunTest("Format Bluetooth MAC address", TestFormatMac);
            RunTest("GyroProcessor deadzone, movement, and recenter", TestGyroProcessor);
            RunTest("PacketDispatcher deduplication for discrete clicks", TestDispatcherDedup);
            RunTest("AppSettings save & load round-trip", TestSettingsRoundTrip);
            RunTest("Parse IMU_6DOF 16-byte packet", TestParseImu6Dof);
            RunTest("Parse IMU_6DOF 18-byte packet with Compass & verify anti-drift Yaw Lock", TestCompassYawFusion);
            RunTest("MadgwickAhrs 6-DoF convergence, yaw integration & ResetYaw", TestMadgwickAhrs);
            RunTest("Arm-Pivot 3D Position kinematics & twist invariance", TestArmPivotKinematics);
            RunTest("SlimeVR Big-Endian & OpenTrack 48-byte UDP packet encoders", TestVrUdpEncoders);

            Console.WriteLine(string.Format("=== Results: {0} passed, {1} failed ===", _passed, _failed));
            return _failed == 0 ? 0 : 1;
        }

        private static void RunTest(string name, Action body)
        {
            try
            {
                body();
                _passed++;
                Console.WriteLine("[PASS] " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("[FAIL] " + name + " -> " + ex.Message);
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
            {
                throw new Exception(message);
            }
        }

        private static void TestInputStructSize()
        {
            int expected = IntPtr.Size == 8 ? 40 : 28;
            int actual = Win32InputInjector.GetNativeInputStructSize();
            Assert(actual == expected, string.Format("Expected INPUT size {0}, got {1}", expected, actual));
        }

        private static void TestParseMouseMove()
        {
            // seq=42, op=0x01, dx=-15 (0xFFF1 -> F1 FF), dy=320 (0x0140 -> 40 01)
            byte[] buf = new byte[] { 42, 0x01, 0xF1, 0xFF, 0x40, 0x01 };
            WatchPacket pkt;
            Assert(Protocol.TryParse(buf, out pkt), "TryParse should succeed");
            Assert(pkt.Seq == 42, "Seq mismatch");
            Assert(pkt.Opcode == WatchOpcode.MouseMove, "Opcode mismatch");
            Assert(pkt.Arg1 == -15, string.Format("Expected dx=-15, got {0}", pkt.Arg1));
            Assert(pkt.Arg2 == 320, string.Format("Expected dy=320, got {0}", pkt.Arg2));
        }

        private static void TestParseMouseButton()
        {
            byte[] ok = new byte[] { 7, 0x02, 1, 3 }; // Right, DoubleClick
            WatchPacket pkt;
            Assert(Protocol.TryParse(ok, out pkt), "Valid button packet should parse");
            Assert(pkt.Byte1 == 1 && pkt.Byte2 == 3, "Button/Action mismatch");

            byte[] badBtn = new byte[] { 8, 0x02, 9, 0 };
            Assert(!Protocol.TryParse(badBtn, out pkt), "Out-of-range button must fail");
        }

        private static void TestParseMouseScroll()
        {
            // v=-120 (0xFF88 -> 88 FF), h=60 (0x003C -> 3C 00)
            byte[] buf = new byte[] { 99, 0x03, 0x88, 0xFF, 0x3C, 0x00 };
            WatchPacket pkt;
            Assert(Protocol.TryParse(buf, out pkt), "Valid scroll packet should parse");
            Assert(pkt.Arg1 == -120 && pkt.Arg2 == 60, "Scroll delta mismatch");
        }

        private static void TestParsePresentAndMedia()
        {
            WatchPacket pkt;
            Assert(Protocol.TryParse(new byte[] { 1, 0x04, 0x06 }, out pkt), "Present BlackScreen should parse");
            Assert(pkt.Byte1 == (byte)PresentCommand.BlackScreen, "Present cmd mismatch");

            Assert(Protocol.TryParse(new byte[] { 2, 0x05, 0x04 }, out pkt), "Media VolumeUp should parse");
            Assert(pkt.Byte1 == (byte)MediaCommand.VolumeUp, "Media cmd mismatch");

            Assert(!Protocol.TryParse(new byte[] { 3, 0x05, 0x99 }, out pkt), "Unknown media cmd must fail");
        }

        private static void TestParseGyroAndPing()
        {
            // yaw=-25.5 dps (-255 = 0xFF01 -> 01 FF), pitch=12.0 dps (120 = 0x0078 -> 78 00), flags=0
            WatchPacket pkt;
            Assert(Protocol.TryParse(new byte[] { 10, 0x06, 0x01, 0xFF, 0x78, 0x00, 0x00 }, out pkt), "Gyro packet should parse");
            Assert(pkt.Arg1 == -255 && pkt.Arg2 == 120 && pkt.Byte1 == 0, "Gyro fields mismatch");

            Assert(Protocol.TryParse(new byte[] { 11, 0x0F }, out pkt), "Ping packet should parse");
            Assert(pkt.Opcode == WatchOpcode.Ping, "Ping opcode mismatch");
        }

        private static void TestRejectInvalidPackets()
        {
            WatchPacket pkt;
            Assert(!Protocol.TryParse(null, out pkt), "Null must fail");
            Assert(!Protocol.TryParse(new byte[] { 0x01 }, out pkt), "1-byte packet must fail");
            Assert(!Protocol.TryParse(new byte[] { 1, 0x01, 0x00 }, out pkt), "Truncated move must fail");
            Assert(!Protocol.TryParse(new byte[] { 1, 0xEE, 0x00 }, out pkt), "Unknown opcode must fail");
        }

        private static void TestFormatMac()
        {
            string formatted = Protocol.FormatMacAddress(0xA8934A1234F6UL);
            Assert(formatted == "A8:93:4A:12:34:F6", "MAC formatting mismatch: " + formatted);
        }

        private static void TestGyroProcessor()
        {
            var gp = new GyroProcessor { Sensitivity = 1.0, DeadzoneDps = 3.5 };
            int dx;
            int dy;

            // Noise inside deadzone (+/- 2.0 dps) must produce zero movement
            gp.Process(20, -20, 0, out dx, out dy);
            Assert(dx == 0 && dy == 0, string.Format("Expected 0 movement inside deadzone, got ({0},{1})", dx, dy));

            // Clear motion (+40 dps yaw, -30 dps pitch) must move cursor in expected signs
            gp.Process(400, -300, 0, out dx, out dy);
            Assert(dx > 0 && dy < 0, string.Format("Expected (+,-) movement, got ({0},{1})", dx, dy));

            // Recenter flag resets filter and outputs (0, 0)
            gp.Process(500, 500, 0x01, out dx, out dy);
            Assert(dx == 0 && dy == 0, "Recenter flag must reset and emit (0,0)");
        }

        private static void TestDispatcherDedup()
        {
            var mock = new MockInjector();
            var dispatcher = new PacketDispatcher(mock, new GyroProcessor());

            byte[] clickPkt = new byte[] { 55, 0x02, 0, 0 }; // seq=55, Left Click
            Assert(dispatcher.Dispatch(clickPkt), "First click dispatch should succeed");
            Assert(dispatcher.Dispatch(clickPkt), "Duplicate seq should be swallowed safely");
            Assert(mock.Calls.Count == 1, string.Format("Expected 1 click call after dedup, got {0}", mock.Calls.Count));

            byte[] nextClick = new byte[] { 56, 0x02, 1, 0 }; // seq=56, Right Click
            Assert(dispatcher.Dispatch(nextClick), "Next seq click should succeed");
            Assert(mock.Calls.Count == 2, string.Format("Expected 2 calls total, got {0}", mock.Calls.Count));
            Assert(mock.Calls[1] == "BTN:Right,Click", "Second call mismatch: " + mock.Calls[1]);
        }

        private static void TestSettingsRoundTrip()
        {
            string tmpPath = Path.Combine(Path.GetTempPath(), "wc_test_settings_" + Guid.NewGuid().ToString("N") + ".ini");
            try
            {
                var s = new AppSettings
                {
                    Sensitivity = 1.8,
                    DeadzoneDps = 4.5,
                    InvertX = true,
                    InvertY = false,
                    EnableSlimeVr = true,
                    EnableOpenTrack = true,
                    VrVerticalMount = true
                };
                s.Save(tmpPath);

                AppSettings loaded = AppSettings.Load(tmpPath);
                Assert(Math.Abs(loaded.Sensitivity - 1.8) < 0.01, "Sensitivity round-trip mismatch");
                Assert(Math.Abs(loaded.DeadzoneDps - 4.5) < 0.01, "Deadzone round-trip mismatch");
                Assert(loaded.InvertX && !loaded.InvertY, "Invert flags mismatch");
                Assert(loaded.EnableSlimeVr && loaded.EnableOpenTrack && loaded.VrVerticalMount, "VR settings mismatch");
            }
            finally
            {
                if (File.Exists(tmpPath)) File.Delete(tmpPath);
            }
        }

        private static void TestParseImu6Dof()
        {
            // seq=12, op=0x07, ax=-100 (9C FF), ay=250 (FA 00), az=981 (D5 03),
            // gx10=-155 (65 FF), gy10=420 (A4 01), gz10=900 (84 03), dtMs=25, flags=1
            byte[] buf = new byte[]
            {
                12, 0x07,
                0x9C, 0xFF, 0xFA, 0x00, 0xD5, 0x03,
                0x65, 0xFF, 0xA4, 0x01, 0x84, 0x03,
                25, 0x01
            };
            WatchPacket pkt;
            Assert(Protocol.TryParse(buf, out pkt), "IMU_6DOF 16-byte packet should parse");
            Assert(pkt.Opcode == WatchOpcode.Imu6Dof, "Opcode mismatch");
            Assert(pkt.Ax == -100 && pkt.Ay == 250 && pkt.Az == 981, "Accel mismatch");
            Assert(pkt.Gx10 == -155 && pkt.Gy10 == 420 && pkt.Gz10 == 900, "Gyro mismatch");
            Assert(pkt.DtMs == 25 && pkt.Byte1 == 1, "dtMs/flags mismatch");

            // Truncated 15-byte IMU packet must fail
            byte[] shortBuf = new byte[15];
            shortBuf[1] = 0x07;
            Assert(!Protocol.TryParse(shortBuf, out pkt), "Truncated IMU packet must fail");
        }

        private static void TestCompassYawFusion()
        {
            // 18-byte packet with COMPASS_VALID flag (0x02) and heading 142.5 deg (1425 = 0x0591 -> 91 05)
            byte[] buf = new byte[]
            {
                15, 0x07,
                0x00, 0x00, 0x00, 0x00, 0xD5, 0x03,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                25, 0x02,
                0x91, 0x05
            };
            WatchPacket pkt;
            Assert(Protocol.TryParse(buf, out pkt), "18-byte IMU+Compass packet should parse");
            Assert(pkt.HasCompass && pkt.Heading10 == 1425, "Compass heading mismatch");

            var ahrs = new MadgwickAhrs(0.08);
            // Establish initial flat pose and lock compass at 90.0 deg East (raw yaw = -90), then zero user forward yaw
            ahrs.Update(0, 0, 981, 0, 0, 0, 0.025);
            ahrs.ApplyCompassHeading(90.0, 0.30, true, 0.0);
            ahrs.ResetYaw();

            // Simulate artificial gyro yaw drift (+15 deg/s) while real compass stays fixed at 90.0 deg
            // After drift stops, 3Hz compass fusion pulls yaw smoothly back near 0
            for (int i = 0; i < 40; i++)
            {
                ahrs.Update(0, 0, 981, 0, 0, 15.0, 0.025);
            }
            for (int i = 0; i < 40; i++)
            {
                ahrs.Update(0, 0, 981, 0, 0, 0.0, 0.025);
                if (i % 4 == 0) ahrs.ApplyCompassHeading(90.0, 0.30, true, 0.0);
            }
            double yaw, pitch, roll;
            ahrs.GetEulerDegrees(false, out yaw, out pitch, out roll);
            Assert(ahrs.CompassLocked, "Compass should stay locked when level");
            Assert(Math.Abs(yaw) < 4.5, string.Format("Compass yaw lock should pull drift back near 0 deg, got {0:F2}", yaw));
        }

        private static void TestMadgwickAhrs()
        {
            var ahrs = new MadgwickAhrs(0.08);
            // Stationary flat watch (gravity +981 cm/s^2 on Z) -> Pitch/Roll near 0, LinAccel near 0
            for (int i = 0; i < 20; i++)
            {
                ahrs.Update(0, 0, 981, 0, 0, 0, 0.025);
            }
            double yaw, pitch, roll;
            ahrs.GetEulerDegrees(false, out yaw, out pitch, out roll);
            Assert(Math.Abs(pitch) < 1.0 && Math.Abs(roll) < 1.0, string.Format("Flat watch tilt error: p={0:F2} r={1:F2}", pitch, roll));
            Assert(Math.Abs(ahrs.LinAz) < 0.2f, string.Format("Linear accel Z should be ~0, got {0:F2}", ahrs.LinAz));

            // Rotate around +Z at +90 deg/sec for 1.0 second (40 steps * 0.025s) -> Yaw should reach ~+90 deg
            for (int i = 0; i < 40; i++)
            {
                ahrs.Update(0, 0, 981, 0, 0, 90.0, 0.025);
            }
            ahrs.GetEulerDegrees(false, out yaw, out pitch, out roll);
            Assert(yaw > 80.0 && yaw < 100.0, string.Format("Expected yaw ~90 deg, got {0:F2}", yaw));

            QuaternionF q = ahrs.GetOrientation(false);
            double qLen = Math.Sqrt(q.W * q.W + q.X * q.X + q.Y * q.Y + q.Z * q.Z);
            Assert(Math.Abs(qLen - 1.0) < 0.001, "Quaternion must stay unit-length");

            // ResetYaw must zero horizontal yaw immediately
            ahrs.ResetYaw();
            ahrs.GetEulerDegrees(false, out yaw, out pitch, out roll);
            Assert(Math.Abs(yaw) < 1.0, string.Format("ResetYaw should zero yaw, got {0:F2}", yaw));
        }

        private static void TestArmPivotKinematics()
        {
            var ahrs = new MadgwickAhrs(0.08);
            for (int i = 0; i < 20; i++) ahrs.Update(0, 0, 981, 0, 0, 0, 0.025);
            ahrs.ResetYaw();

            double tipX, tipY, tipZ, dx, dy, dz;
            ahrs.GetArmPivotPositionCm(40.0, out tipX, out tipY, out tipZ, out dx, out dy, out dz);
            Assert(Math.Abs(dx) < 0.5 && Math.Abs(dy) < 0.5 && Math.Abs(dz) < 0.5, "At reference pose delta must be (0,0,0)");
            Assert(Math.Abs(tipY - 40.0) < 0.5, "At reference pose tipY must equal arm length 40cm");

            // Swing arm right (-30 deg around +Z over 0.5s at -60 DPS) -> tipX > 0 (~+20cm)
            for (int i = 0; i < 20; i++) ahrs.Update(0, 0, 981, 0, 0, -60.0, 0.025);
            ahrs.GetArmPivotPositionCm(40.0, out tipX, out tipY, out tipZ, out dx, out dy, out dz);
            Assert(dx > 16.0 && dx < 24.0, string.Format("Expected right swing dx ~+20cm, got {0:F2}", dx));

            // Reset reference, then twist wrist around forearm axis (+Y) -> hand tip position must stay ~0!
            ahrs.ResetYaw();
            for (int i = 0; i < 20; i++) ahrs.Update(0, 0, 981, 0, 60.0, 0, 0.025);
            ahrs.GetArmPivotPositionCm(40.0, out tipX, out tipY, out tipZ, out dx, out dy, out dz);
            Assert(Math.Abs(dx) < 2.0 && Math.Abs(dz) < 2.0, string.Format("Forearm twist should not displace hand tip significantly, got dx={0:F2}, dz={1:F2}", dx, dz));

            string posText = VrMonitorForm.FormatPositionText(12.3, -4.5, 0.0);
            Assert(posText.Contains("+12.3") && posText.Contains("-4.5"), "Position text formatting failed: " + posText);
        }

        private static void TestVrUdpEncoders()
        {
            byte[] hs = VrPacketEncoder.BuildSlimeHandshake(1, "WatchControl-Active2", new byte[] { 1, 2, 3, 4, 5, 6 });
            // Header int32 BE == 3
            Assert(hs[0] == 0 && hs[1] == 0 && hs[2] == 0 && hs[3] == 3, "Handshake packet type mismatch");
            Assert(hs.Length == 41 + "WatchControl-Active2".Length + 6, "Handshake length mismatch");

            byte[] si = VrPacketEncoder.BuildSlimeSensorInfo(2, 0, 1, 0);
            Assert(si.Length == 15 && si[3] == 15 && si[12] == 0 && si[13] == 1, "SensorInfo layout mismatch");

            byte[] rot = VrPacketEncoder.BuildSlimeRotationData(3, 0, QuaternionF.Identity);
            Assert(rot.Length == 31 && rot[3] == 17 && rot[12] == 0 && rot[13] == 1, "RotationData layout mismatch");
            // Last quaternion float is W = 1.0f -> 0x3F800000 in Big-Endian at offsets 26..29
            Assert(rot[26] == 0x3F && rot[27] == 0x80 && rot[28] == 0x00 && rot[29] == 0x00, "Quaternion W Big-Endian mismatch");

            byte[] acc = VrPacketEncoder.BuildSlimeAccel(4, 0, 0f, 1f, 0f);
            Assert(acc.Length == 25 && acc[3] == 4 && acc[24] == 0, "Accel packet layout mismatch");

            byte[] ot = VrPacketEncoder.BuildOpenTrackPacket(0, 0, 0, 45.5, -12.25, 3.0);
            Assert(ot.Length == 48, "OpenTrack packet must be 48 bytes");
            Assert(Math.Abs(BitConverter.ToDouble(ot, 24) - 45.5) < 1e-6, "OpenTrack Yaw mismatch");
            Assert(Math.Abs(BitConverter.ToDouble(ot, 32) - (-12.25)) < 1e-6, "OpenTrack Pitch mismatch");
            Assert(Math.Abs(BitConverter.ToDouble(ot, 40) - 3.0) < 1e-6, "OpenTrack Roll mismatch");
        }
    }
}
