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
                    InvertY = false
                };
                s.Save(tmpPath);

                AppSettings loaded = AppSettings.Load(tmpPath);
                Assert(Math.Abs(loaded.Sensitivity - 1.8) < 0.01, "Sensitivity round-trip mismatch");
                Assert(Math.Abs(loaded.DeadzoneDps - 4.5) < 0.01, "Deadzone round-trip mismatch");
                Assert(loaded.InvertX && !loaded.InvertY, "Invert flags mismatch");
            }
            finally
            {
                if (File.Exists(tmpPath)) File.Delete(tmpPath);
            }
        }
    }
}
