using System;
using System.Globalization;
using System.IO;
using Microsoft.Win32;

namespace WatchControlServer
{
    public class AppSettings
    {
        public double Sensitivity { get; set; }
        public double DeadzoneDps { get; set; }
        public bool InvertX { get; set; }
        public bool InvertY { get; set; }
        public bool EnableSlimeVr { get; set; }
        public bool EnableOpenTrack { get; set; }
        public bool VrVerticalMount { get; set; }
        public bool ArmPivotEnabled { get; set; }
        public double ArmLengthCm { get; set; }
        public bool CompassFusionEnabled { get; set; }

        public AppSettings()
        {
            Sensitivity = 1.0;
            DeadzoneDps = 3.5;
            InvertX = false;
            InvertY = false;
            EnableSlimeVr = true;
            EnableOpenTrack = false;
            VrVerticalMount = false;
            ArmPivotEnabled = true;
            ArmLengthCm = 40.0;
            CompassFusionEnabled = true;
        }

        public static string GetDefaultPath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(Path.Combine(appData, "WatchControl"), "settings.ini");
        }

        public static AppSettings Load(string path)
        {
            var settings = new AppSettings();
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return settings;
            }

            try
            {
                string[] lines = File.ReadAllLines(path);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;

                    string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                    string val = line.Substring(eq + 1).Trim();

                    if (key == "sensitivity")
                    {
                        double d;
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d >= 0.2 && d <= 10.0)
                        {
                            settings.Sensitivity = d;
                        }
                    }
                    else if (key == "deadzone")
                    {
                        double d;
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d >= 0.0 && d <= 30.0)
                        {
                            settings.DeadzoneDps = d;
                        }
                    }
                    else if (key == "invertx")
                    {
                        settings.InvertX = (val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase));
                    }
                    else if (key == "inverty")
                    {
                        settings.InvertY = (val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase));
                    }
                    else if (key == "enableslimevr")
                    {
                        settings.EnableSlimeVr = (val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase));
                    }
                    else if (key == "enableopentrack")
                    {
                        settings.EnableOpenTrack = (val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase));
                    }
                    else if (key == "vrverticalmount")
                    {
                        settings.VrVerticalMount = (val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase));
                    }
                    else if (key == "armpivotenabled")
                    {
                        settings.ArmPivotEnabled = (val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase));
                    }
                    else if (key == "armlengthcm")
                    {
                        double d;
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d >= 15.0 && d <= 90.0)
                        {
                            settings.ArmLengthCm = d;
                        }
                    }
                    else if (key == "compassfusionenabled")
                    {
                        settings.CompassFusionEnabled = (val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase));
                    }
                }
            }
            catch
            {
            }

            return settings;
        }

        public void Save(string path)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string content = string.Format(
                    CultureInfo.InvariantCulture,
                    "# Watch Control PC Server Settings\r\nsensitivity={0:F2}\r\ndeadzone={1:F1}\r\ninvertX={2}\r\ninvertY={3}\r\nenableSlimeVr={4}\r\nenableOpenTrack={5}\r\nvrVerticalMount={6}\r\narmPivotEnabled={7}\r\narmLengthCm={8:F1}\r\ncompassFusionEnabled={9}\r\n",
                    Sensitivity,
                    DeadzoneDps,
                    InvertX ? "true" : "false",
                    InvertY ? "true" : "false",
                    EnableSlimeVr ? "true" : "false",
                    EnableOpenTrack ? "true" : "false",
                    VrVerticalMount ? "true" : "false",
                    ArmPivotEnabled ? "true" : "false",
                    ArmLengthCm,
                    CompassFusionEnabled ? "true" : "false"
                );
                File.WriteAllText(path, content);
            }
            catch
            {
            }
        }
    }

    public static class AutoStartManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppValueName = "WatchControlServer";

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(AppValueName);
                    return val != null && val.ToString().Length > 0;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool SetEnabled(bool enable, string exePath)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null) return false;
                    if (enable)
                    {
                        key.SetValue(AppValueName, "\"" + exePath + "\"");
                    }
                    else
                    {
                        if (key.GetValue(AppValueName) != null)
                        {
                            key.DeleteValue(AppValueName, false);
                        }
                    }
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
