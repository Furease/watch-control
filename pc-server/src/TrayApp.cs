using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WatchControlServer
{
    public class TrayAppContext : ApplicationContext
    {
        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool DestroyIcon(IntPtr handle);

        private static readonly double[] SensitivitySteps = new double[] { 0.6, 0.8, 1.0, 1.4, 1.8, 2.4 };

        private readonly AppSettings _settings;
        private readonly string _settingsPath;
        private readonly GyroProcessor _gyro;
        private readonly VrMotionHub _vrHub;
        private readonly PacketDispatcher _dispatcher;

        private BleGattServer _server;
        private VrMonitorForm _vrForm;
        private readonly NotifyIcon _notifyIcon;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _statusItem;
        private readonly ToolStripMenuItem _lastEventItem;
        private readonly ToolStripMenuItem _copyMacItem;
        private readonly ToolStripMenuItem _slimeVrItem;
        private readonly ToolStripMenuItem _openTrackItem;
        private readonly ToolStripMenuItem _sensMenu;
        private readonly ToolStripMenuItem _invertXItem;
        private readonly ToolStripMenuItem _invertYItem;
        private readonly ToolStripMenuItem _autoStartItem;
        private readonly System.Windows.Forms.Timer _uiTimer;
        private readonly System.Windows.Forms.Timer _startupTimer;
        private SynchronizationContext _uiSync;

        private Icon _iconIdle;
        private Icon _iconActive;
        private Icon _iconError;
        private string _lastErrorMessage;
        private bool _bleRunning;
        private bool _bleStarting;
        private bool _exiting;
        private bool _showingLiveGreen;

        public TrayAppContext(AppSettings settings, string settingsPath, IInputInjector injector, bool openMonitorOnStart)
        {
            _settings = settings;
            _settingsPath = settingsPath;
            _gyro = new GyroProcessor
            {
                Sensitivity = settings.Sensitivity,
                DeadzoneDps = settings.DeadzoneDps,
                InvertX = settings.InvertX,
                InvertY = settings.InvertY
            };
            _vrHub = new VrMotionHub(
                settings.EnableSlimeVr,
                settings.EnableOpenTrack,
                settings.VrVerticalMount,
                settings.ArmPivotEnabled,
                settings.ArmLengthCm,
                settings.CompassFusionEnabled
            );
            _dispatcher = new PacketDispatcher(injector, _gyro, _vrHub);
            _lastErrorMessage = "";

            _iconIdle = CreateTrayIcon(Color.FromArgb(255, 92, 0));     // Signal Orange: BLE advertising ready
            _iconActive = CreateTrayIcon(Color.FromArgb(48, 209, 88));  // Crisp OLED Green: Watch actively streaming
            _iconError = CreateTrayIcon(Color.FromArgb(110, 110, 118)); // Muted Gray: BLE stopped/error

            _menu = new ContextMenuStrip();

            _statusItem = new ToolStripMenuItem("Watch Control · Starting...");
            _statusItem.Enabled = false;
            _menu.Items.Add(_statusItem);

            _lastEventItem = new ToolStripMenuItem("Menunggu koneksi jam");
            _lastEventItem.Enabled = false;
            _menu.Items.Add(_lastEventItem);

            _menu.Items.Add(new ToolStripSeparator());

            var vrMonitorItem = new ToolStripMenuItem("Open 3D VR Motion Monitor", null, OnOpenVrMonitor);
            vrMonitorItem.Font = new Font(vrMonitorItem.Font, FontStyle.Bold);
            _menu.Items.Add(vrMonitorItem);

            _slimeVrItem = new ToolStripMenuItem("SlimeVR UDP (:6969)", null, OnToggleSlimeVr);
            _slimeVrItem.Checked = _settings.EnableSlimeVr;
            _menu.Items.Add(_slimeVrItem);

            _openTrackItem = new ToolStripMenuItem("OpenTrack UDP (:4242)", null, OnToggleOpenTrack);
            _openTrackItem.Checked = _settings.EnableOpenTrack;
            _menu.Items.Add(_openTrackItem);

            var resetYawItem = new ToolStripMenuItem("Reset VR Yaw (Recenter)", null, delegate { _vrHub.ResetYaw(); });
            _menu.Items.Add(resetYawItem);

            _menu.Items.Add(new ToolStripSeparator());

            _copyMacItem = new ToolStripMenuItem("Copy Bluetooth MAC", null, OnCopyMac);
            _menu.Items.Add(_copyMacItem);

            _sensMenu = new ToolStripMenuItem("Sensitivity");
            for (int i = 0; i < SensitivitySteps.Length; i++)
            {
                double stepVal = SensitivitySteps[i];
                string label = string.Format(CultureInfo.InvariantCulture, "{0:F1}x", stepVal);
                var item = new ToolStripMenuItem(label);
                item.Tag = stepVal;
                item.Click += OnSensitivitySelected;
                _sensMenu.DropDownItems.Add(item);
            }
            _menu.Items.Add(_sensMenu);

            _invertXItem = new ToolStripMenuItem("Invert Gyro X", null, OnToggleInvertX);
            _invertXItem.Checked = _settings.InvertX;
            _menu.Items.Add(_invertXItem);

            _invertYItem = new ToolStripMenuItem("Invert Gyro Y", null, OnToggleInvertY);
            _invertYItem.Checked = _settings.InvertY;
            _menu.Items.Add(_invertYItem);

            _menu.Items.Add(new ToolStripSeparator());

            _autoStartItem = new ToolStripMenuItem("Start with Windows", null, OnToggleAutoStart);
            _autoStartItem.Checked = AutoStartManager.IsEnabled();
            _menu.Items.Add(_autoStartItem);

            var restartItem = new ToolStripMenuItem("Restart BLE Server", null, OnRestartBle);
            _menu.Items.Add(restartItem);

            _menu.Items.Add(new ToolStripSeparator());

            var exitItem = new ToolStripMenuItem("Exit", null, OnExit);
            _menu.Items.Add(exitItem);

            _menu.Opening += OnMenuOpening;

            _notifyIcon = new NotifyIcon
            {
                Icon = _iconError,
                Text = "Watch Control · Starting...",
                ContextMenuStrip = _menu,
                Visible = true
            };
            _notifyIcon.DoubleClick += OnCopyMac;

            UpdateSensitivityChecks();

            _uiTimer = new System.Windows.Forms.Timer();
            _uiTimer.Interval = 1000;
            _uiTimer.Tick += OnUiTimerTick;
            _uiTimer.Start();

            // Defer BLE startup by 50ms so Application.Run() is already pumping messages (zero spin cursor)
            _startupTimer = new System.Windows.Forms.Timer();
            _startupTimer.Interval = 50;
            _startupTimer.Tick += delegate
            {
                _startupTimer.Stop();
                _uiSync = SynchronizationContext.Current;
                BeginStartBleServer(true);
                if (openMonitorOnStart)
                {
                    OpenVrMonitorWindow();
                }
            };
            _startupTimer.Start();
        }

        private void BeginStartBleServer(bool showBalloonOnStart)
        {
            if (_bleStarting || _exiting) return;
            _bleStarting = true;
            StopBleServer();
            _lastErrorMessage = "";
            RefreshTrayVisuals();

            var nextServer = new BleGattServer(_dispatcher);
            string capturedError = "";
            nextServer.OnLog += delegate(string msg)
            {
                if (msg.StartsWith("ERROR:"))
                {
                    capturedError = msg;
                }
            };
            nextServer.OnAdvertisingChanged += delegate(bool isAdv, string statusText)
            {
                Action update = delegate
                {
                    if (_server == nextServer && !_exiting)
                    {
                        _bleRunning = isAdv;
                        if (!isAdv)
                        {
                            _lastErrorMessage = "BLE Advertising: " + statusText;
                        }
                        else
                        {
                            _lastErrorMessage = "";
                        }
                        RefreshTrayVisuals();
                    }
                };
                if (_uiSync != null) _uiSync.Post(delegate { update(); }, null);
            };

            Task.Run(async delegate
            {
                bool ok = false;
                try
                {
                    ok = await nextServer.StartAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    ok = false;
                    capturedError = ex.Message;
                }

                Action finishOnUi = delegate
                {
                    _bleStarting = false;
                    if (_exiting)
                    {
                        try { nextServer.Dispose(); } catch { }
                        return;
                    }

                    if (ok && nextServer.IsAdvertising)
                    {
                        _server = nextServer;
                        _bleRunning = true;
                        _lastErrorMessage = "";
                    }
                    else if (ok)
                    {
                        _server = nextServer;
                        _bleRunning = false;
                        _lastErrorMessage = "BLE Advertising: " + nextServer.AdvertisementStatus;
                    }
                    else
                    {
                        try { nextServer.Dispose(); } catch { }
                        _server = null;
                        _bleRunning = false;
                        _lastErrorMessage = capturedError;
                    }

                    RefreshTrayVisuals();

                    if (_bleRunning && showBalloonOnStart)
                    {
                        _notifyIcon.ShowBalloonTip(
                            2500,
                            "Watch Control aktif",
                            string.Format("BLE siap (MAC: {0}). Buka Watch Control di Amazfit Active 2.", _server.AdapterMacAddress),
                            ToolTipIcon.Info
                        );
                    }
                    else if (!_bleRunning)
                    {
                        _notifyIcon.ShowBalloonTip(
                            4000,
                            "Watch Control — BLE gagal dimulai",
                            string.IsNullOrEmpty(_lastErrorMessage)
                                ? "Pastikan Bluetooth Windows aktif, lalu klik kanan -> Restart BLE Server."
                                : _lastErrorMessage,
                            ToolTipIcon.Warning
                        );
                    }
                };

                if (_uiSync != null)
                {
                    _uiSync.Post(delegate { finishOnUi(); }, null);
                }
                else
                {
                    finishOnUi();
                }
            });
        }

        private void StopBleServer()
        {
            _bleRunning = false;
            if (_server != null)
            {
                try
                {
                    _server.Dispose();
                }
                catch
                {
                }
                _server = null;
            }
        }

        private void OnUiTimerTick(object sender, EventArgs e)
        {
            _vrHub.TickMaintenance();
            RefreshTrayVisuals();
        }

        private void RefreshTrayVisuals()
        {
            bool watchActiveRecently = _bleRunning &&
                _dispatcher.LastPacketUtc != DateTime.MinValue &&
                (DateTime.UtcNow - _dispatcher.LastPacketUtc).TotalSeconds < 8.0;

            if (_bleStarting)
            {
                _notifyIcon.Icon = _iconError;
                _notifyIcon.Text = "Watch Control · Starting BLE...";
                _showingLiveGreen = false;
            }
            else if (!_bleRunning)
            {
                _notifyIcon.Icon = _iconError;
                _notifyIcon.Text = "Watch Control · BLE Offline";
                _showingLiveGreen = false;
            }
            else if (watchActiveRecently)
            {
                if (!_showingLiveGreen)
                {
                    _notifyIcon.Icon = _iconActive;
                    _showingLiveGreen = true;
                }
                string tip = string.Format("Watch Control · Active ({0})", _server.AdapterMacAddress);
                _notifyIcon.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
            }
            else
            {
                if (_showingLiveGreen || _notifyIcon.Icon != _iconIdle)
                {
                    _notifyIcon.Icon = _iconIdle;
                    _showingLiveGreen = false;
                }
                string tip = string.Format("Watch Control · Ready ({0})", _server.AdapterMacAddress);
                _notifyIcon.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
            }
        }

        private void OnMenuOpening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            _autoStartItem.Checked = AutoStartManager.IsEnabled();
            _invertXItem.Checked = _gyro.InvertX;
            _invertYItem.Checked = _gyro.InvertY;
            _slimeVrItem.Checked = _vrHub.SlimeVrEnabled;
            _openTrackItem.Checked = _vrHub.OpenTrackEnabled;
            UpdateSensitivityChecks();

            if (_bleStarting)
            {
                _statusItem.Text = "Starting BLE GATT Server...";
                _copyMacItem.Enabled = false;
            }
            else if (_bleRunning && _server != null)
            {
                _statusItem.Text = string.Format("BLE Ready · {0}", _server.AdapterMacAddress);
                _copyMacItem.Enabled = true;
            }
            else
            {
                _statusItem.Text = string.IsNullOrEmpty(_lastErrorMessage)
                    ? "BLE Offline (cek Bluetooth Windows)"
                    : _lastErrorMessage;
                _copyMacItem.Enabled = false;
            }

            _lastEventItem.Text = string.Format("Last: {0} ({1} pkt)", _dispatcher.LastEventSummary, _dispatcher.TotalPackets);
        }

        private void UpdateSensitivityChecks()
        {
            for (int i = 0; i < _sensMenu.DropDownItems.Count; i++)
            {
                var item = _sensMenu.DropDownItems[i] as ToolStripMenuItem;
                if (item != null && item.Tag is double)
                {
                    double v = (double)item.Tag;
                    item.Checked = Math.Abs(_gyro.Sensitivity - v) < 0.05;
                }
            }
        }

        private void OnCopyMac(object sender, EventArgs e)
        {
            if (_server != null && !string.IsNullOrEmpty(_server.AdapterMacAddress) && _server.AdapterMacAddress != "UNKNOWN")
            {
                try
                {
                    Clipboard.SetText(_server.AdapterMacAddress);
                    _notifyIcon.ShowBalloonTip(1800, "Bluetooth MAC disalin", _server.AdapterMacAddress, ToolTipIcon.Info);
                }
                catch
                {
                }
            }
        }

        private void OnSensitivitySelected(object sender, EventArgs e)
        {
            var item = sender as ToolStripMenuItem;
            if (item != null && item.Tag is double)
            {
                double val = (double)item.Tag;
                _gyro.Sensitivity = val;
                _settings.Sensitivity = val;
                _settings.Save(_settingsPath);
                UpdateSensitivityChecks();
            }
        }

        private void OnToggleInvertX(object sender, EventArgs e)
        {
            _gyro.InvertX = !_gyro.InvertX;
            _settings.InvertX = _gyro.InvertX;
            _invertXItem.Checked = _gyro.InvertX;
            _settings.Save(_settingsPath);
        }

        private void OnToggleInvertY(object sender, EventArgs e)
        {
            _gyro.InvertY = !_gyro.InvertY;
            _settings.InvertY = _gyro.InvertY;
            _invertYItem.Checked = _gyro.InvertY;
            _settings.Save(_settingsPath);
        }

        private void OnToggleAutoStart(object sender, EventArgs e)
        {
            bool next = !AutoStartManager.IsEnabled();
            string exePath = Assembly.GetExecutingAssembly().Location;
            if (AutoStartManager.SetEnabled(next, exePath))
            {
                _autoStartItem.Checked = next;
                _notifyIcon.ShowBalloonTip(
                    2000,
                    "Start with Windows",
                    next ? "Aktif — Watch Control akan berjalan otomatis saat login Windows." : "Dinonaktifkan.",
                    ToolTipIcon.Info
                );
            }
        }

        private void OnOpenVrMonitor(object sender, EventArgs e)
        {
            OpenVrMonitorWindow();
        }

        private void OpenVrMonitorWindow()
        {
            if (_vrForm == null || _vrForm.IsDisposed)
            {
                _vrForm = new VrMonitorForm(_vrHub, delegate(bool slimeOn, bool otOn, bool vertMount, bool armPivot, double armLen, bool compassOn)
                {
                    _settings.EnableSlimeVr = slimeOn;
                    _settings.EnableOpenTrack = otOn;
                    _settings.VrVerticalMount = vertMount;
                    _settings.ArmPivotEnabled = armPivot;
                    _settings.ArmLengthCm = armLen;
                    _settings.CompassFusionEnabled = compassOn;
                    _settings.Save(_settingsPath);
                });
            }
            if (!_vrForm.Visible)
            {
                _vrForm.Show();
            }
            if (_vrForm.WindowState == FormWindowState.Minimized)
            {
                _vrForm.WindowState = FormWindowState.Normal;
            }
            _vrForm.BringToFront();
            _vrForm.Activate();
        }

        private void OnToggleSlimeVr(object sender, EventArgs e)
        {
            bool next = !_vrHub.SlimeVrEnabled;
            _vrHub.SetSlimeVrEnabled(next);
            _settings.EnableSlimeVr = next;
            _slimeVrItem.Checked = next;
            _settings.Save(_settingsPath);
        }

        private void OnToggleOpenTrack(object sender, EventArgs e)
        {
            bool next = !_vrHub.OpenTrackEnabled;
            _vrHub.SetOpenTrackEnabled(next);
            _settings.EnableOpenTrack = next;
            _openTrackItem.Checked = next;
            _settings.Save(_settingsPath);
        }

        private void OnRestartBle(object sender, EventArgs e)
        {
            BeginStartBleServer(true);
        }

        private void OnExit(object sender, EventArgs e)
        {
            _exiting = true;
            ExitThread();
        }

        protected override void ExitThreadCore()
        {
            _exiting = true;
            if (_startupTimer != null)
            {
                _startupTimer.Stop();
                _startupTimer.Dispose();
            }
            if (_uiTimer != null)
            {
                _uiTimer.Stop();
                _uiTimer.Dispose();
            }
            StopBleServer();
            if (_vrForm != null && !_vrForm.IsDisposed)
            {
                try { _vrForm.Close(); _vrForm.Dispose(); } catch { }
            }
            if (_vrHub != null)
            {
                try { _vrHub.Dispose(); } catch { }
            }
            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
            }
            DisposeIconSafe(_iconIdle);
            DisposeIconSafe(_iconActive);
            DisposeIconSafe(_iconError);
            base.ExitThreadCore();
        }

        private static void DisposeIconSafe(Icon icon)
        {
            if (icon != null)
            {
                IntPtr h = icon.Handle;
                icon.Dispose();
                DestroyIcon(h);
            }
        }

        private static Icon CreateTrayIcon(Color accentColor)
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                // Matte obsidian disc + subtle hairline ring
                using (var bgBrush = new SolidBrush(Color.FromArgb(18, 18, 22)))
                using (var ringPen = new Pen(Color.FromArgb(58, 58, 68), 1.5f))
                {
                    g.FillEllipse(bgBrush, 1, 1, 29, 29);
                    g.DrawEllipse(ringPen, 1.5f, 1.5f, 28, 28);
                }

                // Crisp white pointer triangle in center
                PointF[] pointer = new PointF[]
                {
                    new PointF(11f, 9f),
                    new PointF(22f, 16.5f),
                    new PointF(16.2f, 17.8f),
                    new PointF(13.2f, 22.8f)
                };
                using (var inkBrush = new SolidBrush(Color.FromArgb(245, 245, 247)))
                {
                    g.FillPolygon(inkBrush, pointer);
                }

                // Live status micro-pip at top-right
                using (var pipBrush = new SolidBrush(accentColor))
                using (var pipOutline = new Pen(Color.FromArgb(18, 18, 22), 1.5f))
                {
                    g.FillEllipse(pipBrush, 20, 2, 9, 9);
                    g.DrawEllipse(pipOutline, 20, 2, 9, 9);
                }

                IntPtr hIcon = bmp.GetHicon();
                return Icon.FromHandle(hIcon);
            }
        }
    }
}
