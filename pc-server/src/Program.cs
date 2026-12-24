using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace WatchControlServer
{
    public static class Program
    {
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        private const int ATTACH_PARENT_PROCESS = -1;

        [STAThread]
        public static int Main(string[] args)
        {
            bool runTests = false;
            bool consoleMode = false;
            bool dryRun = false;
            bool showHelp = false;
            bool openVrMonitor = false;

            string settingsPath = AppSettings.GetDefaultPath();
            AppSettings settings = AppSettings.Load(settingsPath);

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (arg == "--test")
                {
                    runTests = true;
                }
                else if (arg == "--console")
                {
                    consoleMode = true;
                }
                else if (arg == "--vr-monitor")
                {
                    openVrMonitor = true;
                }
                else if (arg == "--dry-run")
                {
                    dryRun = true;
                    consoleMode = true;
                }
                else if (arg == "--invert-x")
                {
                    settings.InvertX = true;
                }
                else if (arg == "--invert-y")
                {
                    settings.InvertY = true;
                }
                else if (arg == "--sensitivity" && i + 1 < args.Length)
                {
                    double val;
                    if (double.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out val) && val > 0.1 && val <= 10.0)
                    {
                        settings.Sensitivity = val;
                    }
                }
                else if (arg == "--deadzone" && i + 1 < args.Length)
                {
                    double val;
                    if (double.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out val) && val >= 0.0 && val <= 30.0)
                    {
                        settings.DeadzoneDps = val;
                    }
                }
                else if (arg == "--help" || arg == "-h")
                {
                    showHelp = true;
                }
            }

            if (runTests || consoleMode || showHelp)
            {
                if (!Console.IsOutputRedirected)
                {
                    AttachConsole(ATTACH_PARENT_PROCESS);
                }
            }

            if (showHelp)
            {
                PrintUsage();
                return 0;
            }

            if (runTests)
            {
                return Tests.RunAll();
            }

            if (consoleMode)
            {
                return RunConsoleServer(settings, dryRun);
            }

            // Default mode: silent Windows System Tray app with single-instance guard
            bool createdNew;
            using (var mutex = new Mutex(true, @"Local\WatchControlServer_DirectBLE_SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show(
                        "Watch Control sudah berjalan di System Tray (pojok kanan bawah taskbar).",
                        "Watch Control",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information
                    );
                    return 0;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayAppContext(settings, settingsPath, new Win32InputInjector(), openVrMonitor));
                return 0;
            }
        }

        private static int RunConsoleServer(AppSettings settings, bool dryRun)
        {
            IInputInjector injector = dryRun ? (IInputInjector)new DryRunInputInjector() : new Win32InputInjector();
            var gyro = new GyroProcessor
            {
                Sensitivity = settings.Sensitivity,
                DeadzoneDps = settings.DeadzoneDps,
                InvertX = settings.InvertX,
                InvertY = settings.InvertY
            };
            using (var vrHub = new VrMotionHub(
                settings.EnableSlimeVr,
                settings.EnableOpenTrack,
                settings.VrVerticalMount,
                settings.ArmPivotEnabled,
                settings.ArmLengthCm,
                settings.CompassFusionEnabled
            ))
            {
                var dispatcher = new PacketDispatcher(injector, gyro, vrHub);

                using (var server = new BleGattServer(dispatcher))
            {
                server.OnLog += delegate(string msg)
                {
                    Console.WriteLine(string.Format("[{0:HH:mm:ss}] {1}", DateTime.Now, msg));
                };

                Console.WriteLine();
                Console.WriteLine("Watch Control  ·  Direct BLE Server");
                Console.WriteLine("-----------------------------------");

                bool started;
                try
                {
                    started = server.StartAsync().GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    Console.WriteLine("Error: " + ex.Message);
                    return 1;
                }

                if (!started)
                {
                    return 1;
                }

                Console.WriteLine(string.Format("  Host        {0}", Environment.MachineName));
                Console.WriteLine(string.Format("  BT MAC      {0}", server.AdapterMacAddress));
                Console.WriteLine(string.Format("  Service     {0}", Protocol.ServiceUuid));
                Console.WriteLine(string.Format("  Input       {0}", dryRun ? "dry-run" : "win32 SendInput"));
                Console.WriteLine(string.Format("  Tuning      {0:F2}x · deadzone {1:F1} dps", gyro.Sensitivity, gyro.DeadzoneDps));
                Console.WriteLine("-----------------------------------");
                Console.WriteLine("  Keys: [+] [-] sensitivity · [Q] quit");
                Console.WriteLine();

                bool running = true;
                Console.CancelKeyPress += delegate(object s, ConsoleCancelEventArgs e)
                {
                    e.Cancel = true;
                    running = false;
                };

                long prevPackets = 0;
                DateTime lastTick = DateTime.UtcNow;

                while (running)
                {
                    if (!Console.IsInputRedirected && Console.KeyAvailable)
                    {
                        ConsoleKeyInfo key = Console.ReadKey(true);
                        if (key.Key == ConsoleKey.Q || key.Key == ConsoleKey.Escape)
                        {
                            running = false;
                            break;
                        }
                        else if (key.Key == ConsoleKey.Add || key.Key == ConsoleKey.OemPlus)
                        {
                            gyro.Sensitivity = Math.Min(4.0, Math.Round(gyro.Sensitivity + 0.2, 2));
                            Console.WriteLine(string.Format("[{0:HH:mm:ss}] Sensitivitas: {1:F2}x", DateTime.Now, gyro.Sensitivity));
                        }
                        else if (key.Key == ConsoleKey.Subtract || key.Key == ConsoleKey.OemMinus)
                        {
                            gyro.Sensitivity = Math.Max(0.2, Math.Round(gyro.Sensitivity - 0.2, 2));
                            Console.WriteLine(string.Format("[{0:HH:mm:ss}] Sensitivitas: {1:F2}x", DateTime.Now, gyro.Sensitivity));
                        }
                    }

                    DateTime now = DateTime.UtcNow;
                    if ((now - lastTick).TotalMilliseconds >= 1000)
                    {
                        long curPackets = dispatcher.TotalPackets;
                        long hz = curPackets - prevPackets;
                        prevPackets = curPackets;
                        lastTick = now;

                        if (hz > 0)
                        {
                            Console.WriteLine(string.Format(
                                "[{0:HH:mm:ss}] Rate: {1,3} pkt/s | Total: {2} | Last: {3}",
                                DateTime.Now, hz, curPackets, dispatcher.LastEventSummary
                            ));
                        }
                    }

                    Thread.Sleep(50);
                }

                Console.WriteLine("\nMenghentikan BLE GATT Server...");
                server.Stop();
                Console.WriteLine("Selesai.");
                }
            }

            return 0;
        }

        private static void PrintUsage()
        {
            Console.WriteLine("WatchControlServer.exe [options]");
            Console.WriteLine("  (tanpa argumen)        Jalankan di Windows System Tray (tanpa jendela terminal)");
            Console.WriteLine("  --vr-monitor           Buka jendela 3D VR Motion Monitor saat startup");
            Console.WriteLine("  --console              Jalankan dengan log terminal interaktif");
            Console.WriteLine("  --test                 Jalankan automated unit test");
            Console.WriteLine("  --dry-run              Log perintah BLE tanpa menggerakkan kursor/keyboard");
            Console.WriteLine("  --sensitivity <float>  Pengali sensitivitas kursor (default: 1.0)");
            Console.WriteLine("  --deadzone <float>     Deadzone gyro dalam DPS (default: 3.5)");
            Console.WriteLine("  --invert-x             Balik sumbu horizontal gyro");
            Console.WriteLine("  --invert-y             Balik sumbu vertikal gyro");
        }
    }
}
