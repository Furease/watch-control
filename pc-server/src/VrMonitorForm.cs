using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace WatchControlServer
{
    public class VrMonitorForm : Form
    {
        private class ViewportPanel : Panel
        {
            public ViewportPanel()
            {
                this.DoubleBuffered = true;
                this.ResizeRedraw = true;
            }
        }

        private readonly VrMotionHub _hub;
        private readonly Action<bool, bool, bool, bool, double, bool> _onSettingsChanged;
        private readonly ViewportPanel _viewport;
        private readonly System.Windows.Forms.Timer _renderTimer;

        private readonly Label _lblStream;
        private readonly Label _lblEuler;
        private readonly Label _lblPos;
        private readonly Label _lblQuat;
        private readonly Label _lblAccel;
        private readonly Label _lblCompassStatus;
        private readonly Label _lblSlimeStatus;
        private readonly CheckBox _chkArmPivot;
        private readonly CheckBox _chkCompass;
        private readonly NumericUpDown _numArmLen;
        private readonly CheckBox _chkSlime;
        private readonly CheckBox _chkOpenTrack;
        private readonly CheckBox _chkVertical;
        private bool _updatingControls;

        private VrTelemetrySnapshot _snap;

        public VrMonitorForm(VrMotionHub hub, Action<bool, bool, bool, bool, double, bool> onSettingsChanged)
        {
            _hub = hub;
            _onSettingsChanged = onSettingsChanged;
            _snap = hub.GetSnapshot();

            this.Text = "Watch Control · 3D VR Motion Monitor";
            this.Size = new Size(820, 625);
            this.MinimumSize = new Size(720, 585);
            this.BackColor = Color.FromArgb(14, 14, 17);
            this.ForeColor = Color.FromArgb(245, 245, 247);
            this.Font = new Font("Segoe UI", 9.0f, FontStyle.Regular);
            this.StartPosition = FormStartPosition.CenterScreen;

            _viewport = new ViewportPanel();
            _viewport.Dock = DockStyle.Fill;
            _viewport.BackColor = Color.FromArgb(11, 11, 14);
            _viewport.Paint += OnViewportPaint;

            var sidebar = new Panel();
            sidebar.Dock = DockStyle.Right;
            sidebar.Width = 282;
            sidebar.BackColor = Color.FromArgb(18, 18, 22);
            sidebar.Padding = new Padding(16);

            int y = 14;

            sidebar.Controls.Add(MakeLabel("6-DoF VR MOTION", 16, y, 250, 22, 10.5f, FontStyle.Bold, Color.FromArgb(245, 245, 247)));
            y += 22;

            _lblStream = MakeLabel("Standby · Buka mode VR di jam", 16, y, 250, 20, 8.5f, FontStyle.Regular, Color.FromArgb(142, 142, 147));
            sidebar.Controls.Add(_lblStream);
            y += 26;

            sidebar.Controls.Add(MakeDivider(16, y, 250));
            y += 10;

            sidebar.Controls.Add(MakeLabel("POSITION 3D (ARM-PIVOT)", 16, y, 250, 16, 7.8f, FontStyle.Bold, Color.FromArgb(255, 130, 60)));
            y += 18;
            _lblPos = MakeLabel("X (R)   +0.0 cm\r\nY (Fwd) +0.0 cm\r\nZ (Up)  +0.0 cm", 16, y, 250, 52, 9.2f, FontStyle.Regular, Color.FromArgb(245, 245, 247));
            _lblPos.Font = new Font("Consolas", 9.2f);
            sidebar.Controls.Add(_lblPos);
            y += 56;

            sidebar.Controls.Add(MakeLabel("ORIENTATION (EULER)", 16, y, 250, 16, 7.8f, FontStyle.Bold, Color.FromArgb(120, 120, 128)));
            y += 18;
            _lblEuler = MakeLabel("Yaw    0.0°\r\nPitch  0.0°\r\nRoll   0.0°", 16, y, 250, 52, 9.2f, FontStyle.Regular, Color.FromArgb(245, 245, 247));
            _lblEuler.Font = new Font("Consolas", 9.2f);
            sidebar.Controls.Add(_lblEuler);
            y += 56;

            sidebar.Controls.Add(MakeLabel("QUATERNION", 16, y, 250, 16, 7.8f, FontStyle.Bold, Color.FromArgb(120, 120, 128)));
            y += 18;
            _lblQuat = MakeLabel("W 1.000  X 0.000\r\nY 0.000  Z 0.000", 16, y, 250, 34, 8.8f, FontStyle.Regular, Color.FromArgb(184, 184, 192));
            _lblQuat.Font = new Font("Consolas", 8.8f);
            sidebar.Controls.Add(_lblQuat);
            y += 38;

            _lblAccel = MakeLabel("Accel: 1.00 G  |  Lin: (0.0, 0.0, 0.0)", 16, y, 250, 18, 8.2f, FontStyle.Regular, Color.FromArgb(142, 142, 147));
            sidebar.Controls.Add(_lblAccel);
            y += 24;

            sidebar.Controls.Add(MakeDivider(16, y, 250));
            y += 10;

            sidebar.Controls.Add(MakeLabel("ARM-PIVOT REFERENCE", 16, y, 250, 16, 7.8f, FontStyle.Bold, Color.FromArgb(120, 120, 128)));
            y += 20;

            _chkArmPivot = new CheckBox();
            _chkArmPivot.Text = "Arm-Pivot 3D Position";
            _chkArmPivot.Location = new Point(16, y);
            _chkArmPivot.Size = new Size(155, 22);
            _chkArmPivot.ForeColor = Color.FromArgb(245, 245, 247);
            _chkArmPivot.Checked = _snap.ArmPivotEnabled;
            _chkArmPivot.CheckedChanged += OnBridgeToggled;
            sidebar.Controls.Add(_chkArmPivot);

            _numArmLen = new NumericUpDown();
            _numArmLen.Location = new Point(176, y - 1);
            _numArmLen.Size = new Size(56, 22);
            _numArmLen.Minimum = 15;
            _numArmLen.Maximum = 85;
            _numArmLen.Increment = 5;
            _numArmLen.Value = (decimal)Math.Max(15.0, Math.Min(85.0, _snap.ArmLengthCm));
            _numArmLen.BackColor = Color.FromArgb(28, 28, 34);
            _numArmLen.ForeColor = Color.FromArgb(245, 245, 247);
            _numArmLen.ValueChanged += OnBridgeToggled;
            sidebar.Controls.Add(_numArmLen);

            sidebar.Controls.Add(MakeLabel("cm", 236, y + 2, 30, 18, 8.5f, FontStyle.Regular, Color.FromArgb(142, 142, 147)));
            y += 26;

            _chkCompass = new CheckBox();
            _chkCompass.Text = "Compass Yaw Lock (Anti-Drift)";
            _chkCompass.Location = new Point(16, y);
            _chkCompass.Size = new Size(250, 22);
            _chkCompass.ForeColor = Color.FromArgb(245, 245, 247);
            _chkCompass.Checked = _snap.CompassFusionEnabled;
            _chkCompass.CheckedChanged += OnBridgeToggled;
            sidebar.Controls.Add(_chkCompass);
            y += 20;

            _lblCompassStatus = MakeLabel("Compass: waiting...", 34, y, 232, 18, 8.0f, FontStyle.Regular, Color.FromArgb(142, 142, 147));
            sidebar.Controls.Add(_lblCompassStatus);
            y += 22;

            sidebar.Controls.Add(MakeDivider(16, y, 250));
            y += 10;

            sidebar.Controls.Add(MakeLabel("VR OUTPUT BRIDGES", 16, y, 250, 16, 7.8f, FontStyle.Bold, Color.FromArgb(120, 120, 128)));
            y += 20;

            _chkSlime = new CheckBox();
            _chkSlime.Text = "SlimeVR UDP (127.0.0.1:6969)";
            _chkSlime.Location = new Point(16, y);
            _chkSlime.Size = new Size(250, 22);
            _chkSlime.ForeColor = Color.FromArgb(245, 245, 247);
            _chkSlime.Checked = _snap.SlimeVrEnabled;
            _chkSlime.CheckedChanged += OnBridgeToggled;
            sidebar.Controls.Add(_chkSlime);
            y += 20;

            _lblSlimeStatus = MakeLabel("Off", 34, y, 232, 18, 8.0f, FontStyle.Regular, Color.FromArgb(142, 142, 147));
            sidebar.Controls.Add(_lblSlimeStatus);
            y += 22;

            _chkOpenTrack = new CheckBox();
            _chkOpenTrack.Text = "OpenTrack 6-DoF UDP (:4242)";
            _chkOpenTrack.Location = new Point(16, y);
            _chkOpenTrack.Size = new Size(250, 22);
            _chkOpenTrack.ForeColor = Color.FromArgb(245, 245, 247);
            _chkOpenTrack.Checked = _snap.OpenTrackEnabled;
            _chkOpenTrack.CheckedChanged += OnBridgeToggled;
            sidebar.Controls.Add(_chkOpenTrack);
            y += 24;

            _chkVertical = new CheckBox();
            _chkVertical.Text = "Vertical Mount (Dada / Tegak)";
            _chkVertical.Location = new Point(16, y);
            _chkVertical.Size = new Size(250, 22);
            _chkVertical.ForeColor = Color.FromArgb(184, 184, 192);
            _chkVertical.Checked = _snap.VerticalMount;
            _chkVertical.CheckedChanged += OnBridgeToggled;
            sidebar.Controls.Add(_chkVertical);
            y += 30;

            var btnReset = new Button();
            btnReset.Text = "Set Reference Pose (Zero XYZ & Yaw)";
            btnReset.Location = new Point(16, y);
            btnReset.Size = new Size(250, 36);
            btnReset.FlatStyle = FlatStyle.Flat;
            btnReset.BackColor = Color.FromArgb(255, 92, 0);
            btnReset.ForeColor = Color.White;
            btnReset.Font = new Font("Segoe UI", 9.0f, FontStyle.Bold);
            btnReset.FlatAppearance.BorderSize = 0;
            btnReset.Click += delegate { _hub.ResetYaw(); };
            sidebar.Controls.Add(btnReset);

            this.Controls.Add(_viewport);
            this.Controls.Add(sidebar);

            _renderTimer = new System.Windows.Forms.Timer();
            _renderTimer.Interval = 16;
            _renderTimer.Tick += OnRenderTick;
            _renderTimer.Start();
        }

        private void OnBridgeToggled(object sender, EventArgs e)
        {
            if (_updatingControls) return;
            double len = (double)_numArmLen.Value;
            _hub.SetSlimeVrEnabled(_chkSlime.Checked);
            _hub.SetOpenTrackEnabled(_chkOpenTrack.Checked);
            _hub.VerticalMount = _chkVertical.Checked;
            _hub.ArmPivotEnabled = _chkArmPivot.Checked;
            _hub.ArmLengthCm = len;
            _hub.CompassFusionEnabled = _chkCompass.Checked;
            if (_onSettingsChanged != null)
            {
                _onSettingsChanged(_chkSlime.Checked, _chkOpenTrack.Checked, _chkVertical.Checked, _chkArmPivot.Checked, len, _chkCompass.Checked);
            }
        }

        private void OnRenderTick(object sender, EventArgs e)
        {
            _hub.TickMaintenance();
            _snap = _hub.GetSnapshot();

            _updatingControls = true;
            if (_chkSlime.Checked != _snap.SlimeVrEnabled) _chkSlime.Checked = _snap.SlimeVrEnabled;
            if (_chkOpenTrack.Checked != _snap.OpenTrackEnabled) _chkOpenTrack.Checked = _snap.OpenTrackEnabled;
            if (_chkVertical.Checked != _snap.VerticalMount) _chkVertical.Checked = _snap.VerticalMount;
            if (_chkArmPivot.Checked != _snap.ArmPivotEnabled) _chkArmPivot.Checked = _snap.ArmPivotEnabled;
            if (_chkCompass.Checked != _snap.CompassFusionEnabled) _chkCompass.Checked = _snap.CompassFusionEnabled;
            _updatingControls = false;

            if (_snap.StreamActive)
            {
                _lblStream.Text = string.Format(CultureInfo.InvariantCulture, "LIVE · {0:F0} Hz ({1} pkt)", _snap.RateHz, _snap.TotalImuPackets);
                _lblStream.ForeColor = Color.FromArgb(48, 209, 88);
            }
            else
            {
                _lblStream.Text = "Standby · Buka mode VR di jam";
                _lblStream.ForeColor = Color.FromArgb(142, 142, 147);
            }

            _lblPos.Text = FormatPositionText(_snap.PosXCm, _snap.PosYCm, _snap.PosZCm);

            _lblEuler.Text = string.Format(
                CultureInfo.InvariantCulture,
                "Yaw   {0,7:F1}°\r\nPitch {1,7:F1}°\r\nRoll  {2,7:F1}°",
                _snap.YawDeg, _snap.PitchDeg, _snap.RollDeg
            );

            QuaternionF q = _snap.Orientation;
            _lblQuat.Text = string.Format(
                CultureInfo.InvariantCulture,
                "W {0,6:F3}  X {1,6:F3}\r\nY {2,6:F3}  Z {3,6:F3}",
                q.W, q.X, q.Y, q.Z
            );

            _lblAccel.Text = string.Format(
                CultureInfo.InvariantCulture,
                "Accel: {0:F2} G  |  Lin: ({1:F1}, {2:F1}, {3:F1})",
                _snap.AccelG, _snap.LinAx, _snap.LinAy, _snap.LinAz
            );

            if (!_snap.CompassFusionEnabled)
            {
                _lblCompassStatus.Text = "Off (6-DoF Accel + Gyro)";
                _lblCompassStatus.ForeColor = Color.FromArgb(120, 120, 128);
            }
            else if (_snap.CompassHeadingDeg >= 0.0 && _snap.CompassLocked)
            {
                _lblCompassStatus.Text = string.Format(CultureInfo.InvariantCulture, "LOCKED · {0:F1}° (9-DoF)", _snap.CompassHeadingDeg);
                _lblCompassStatus.ForeColor = Color.FromArgb(48, 209, 88);
            }
            else if (_snap.CompassHeadingDeg >= 0.0)
            {
                _lblCompassStatus.Text = string.Format(CultureInfo.InvariantCulture, "Tilt > 55° · {0:F1}° (hold)", _snap.CompassHeadingDeg);
                _lblCompassStatus.ForeColor = Color.FromArgb(255, 149, 0);
            }
            else
            {
                _lblCompassStatus.Text = "Belum terkalibrasi (putar angka 8)";
                _lblCompassStatus.ForeColor = Color.FromArgb(142, 142, 147);
            }

            _lblSlimeStatus.Text = _snap.SlimeVrStatus;
            _lblSlimeStatus.ForeColor = _snap.SlimeVrConnected
                ? Color.FromArgb(48, 209, 88)
                : (_snap.SlimeVrEnabled ? Color.FromArgb(255, 149, 0) : Color.FromArgb(120, 120, 128));

            _viewport.Invalidate();
        }

        private void OnViewportPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int vw = _viewport.ClientSize.Width;
            int vh = _viewport.ClientSize.Height;
            float cx = vw * 0.5f;
            float cy = vh * 0.54f;
            float scale = Math.Min(vw, vh) * 0.62f;

            const float floorZ = -0.95f;

            // Reference floor grid (world space)
            using (var gridPen = new Pen(Color.FromArgb(28, 28, 34), 1f))
            {
                for (int i = -3; i <= 3; i++)
                {
                    float v = i * 0.45f;
                    g.DrawLine(gridPen, ProjectWorld(v, -1.35f, floorZ, cx, cy, scale), ProjectWorld(v, 1.35f, floorZ, cx, cy, scale));
                    g.DrawLine(gridPen, ProjectWorld(-1.35f, v, floorZ, cx, cy, scale), ProjectWorld(1.35f, v, floorZ, cx, cy, scale));
                }
            }

            QuaternionF q = _snap.Orientation;

            // Compute 3D watch center in scene units (normalized around arm pivot)
            float watchOx = 0f;
            float watchOy = 0f;
            float watchOz = 0f;

            if (_snap.ArmPivotEnabled)
            {
                // Pivot sits slightly behind center so the arm reaches into the center of the viewport
                const float pivotX = 0f;
                const float pivotY = -0.82f;
                const float pivotZ = -0.05f;
                const float visualArmLen = 0.85f;
                float normScale = (float)(visualArmLen / Math.Max(15.0, _snap.ArmLengthCm));

                watchOx = pivotX + (float)(_snap.TipXCm * normScale);
                watchOy = pivotY + (float)(_snap.TipYCm * normScale);
                watchOz = pivotZ + (float)(_snap.TipZCm * normScale);

                PointF pivotPt = ProjectWorld(pivotX, pivotY, pivotZ, cx, cy, scale);
                PointF pivotShadow = ProjectWorld(pivotX, pivotY, floorZ, cx, cy, scale);
                PointF tipPt = ProjectWorld(watchOx, watchOy, watchOz, cx, cy, scale);
                PointF tipShadow = ProjectWorld(watchOx, watchOy, floorZ, cx, cy, scale);

                // Drop lines to floor grid for unmistakable 3D spatial depth
                using (var dropPen = new Pen(Color.FromArgb(65, 65, 78), 1f))
                {
                    dropPen.DashStyle = DashStyle.Dot;
                    g.DrawLine(dropPen, pivotPt, pivotShadow);
                    g.DrawLine(dropPen, tipPt, tipShadow);
                }

                // Floor shadow markers
                using (var shadowPivot = new SolidBrush(Color.FromArgb(65, 65, 75)))
                using (var shadowTip = new SolidBrush(Color.FromArgb(140, 255, 92, 0)))
                {
                    g.FillEllipse(shadowPivot, pivotShadow.X - 4f, pivotShadow.Y - 2.5f, 8f, 5f);
                    g.FillEllipse(shadowTip, tipShadow.X - 6f, tipShadow.Y - 3.5f, 12f, 7f);
                }

                // Arm segment rod from elbow/shoulder pivot to watch
                using (var armPen = new Pen(Color.FromArgb(95, 95, 110), 4.0f))
                using (var jointBrush = new SolidBrush(Color.FromArgb(184, 184, 192)))
                {
                    armPen.StartCap = LineCap.Round;
                    armPen.EndCap = LineCap.Round;
                    g.DrawLine(armPen, pivotPt, tipPt);
                    g.FillEllipse(jointBrush, pivotPt.X - 6f, pivotPt.Y - 6f, 12f, 12f);
                }
            }

            float watchScale = _snap.ArmPivotEnabled ? 0.62f : 1.0f;

            // Watch Straps
            DrawRotatedBox(g, q, watchOx, watchOy, watchOz, 0f, 0.78f * watchScale, 0f, 0.22f * watchScale, 0.34f * watchScale, 0.05f * watchScale, cx, cy, scale, Color.FromArgb(30, 30, 36), Color.FromArgb(62, 62, 72));
            DrawRotatedBox(g, q, watchOx, watchOy, watchOz, 0f, -0.78f * watchScale, 0f, 0.22f * watchScale, 0.34f * watchScale, 0.05f * watchScale, cx, cy, scale, Color.FromArgb(30, 30, 36), Color.FromArgb(62, 62, 72));

            // 3D Round Watch Body
            const int segs = 18;
            float rad = 0.52f * watchScale;
            float halfH = 0.11f * watchScale;
            PointF[] topPts = new PointF[segs];
            PointF[] botPts = new PointF[segs];
            for (int i = 0; i < segs; i++)
            {
                double ang = (2.0 * Math.PI * i) / segs;
                float lx = (float)(Math.Cos(ang) * rad);
                float ly = (float)(Math.Sin(ang) * rad);
                topPts[i] = ProjectLocal(q, watchOx, watchOy, watchOz, lx, ly, halfH, cx, cy, scale);
                botPts[i] = ProjectLocal(q, watchOx, watchOy, watchOz, lx, ly, -halfH, cx, cy, scale);
            }

            using (var caseFill = new SolidBrush(Color.FromArgb(24, 24, 30)))
            using (var topFill = new SolidBrush(Color.FromArgb(16, 16, 20)))
            using (var rimPen = new Pen(Color.FromArgb(95, 95, 110), 1.5f))
            using (var sidePen = new Pen(Color.FromArgb(48, 48, 56), 1f))
            {
                g.FillPolygon(caseFill, botPts);
                for (int i = 0; i < segs; i += 2) g.DrawLine(sidePen, botPts[i], topPts[i]);
                g.FillPolygon(topFill, topPts);
                g.DrawPolygon(rimPen, topPts);
            }

            // Signal Orange 12-o'clock forward marker (+Y)
            PointF dialCenter = ProjectLocal(q, watchOx, watchOy, watchOz, 0f, 0f, halfH + 0.01f, cx, cy, scale);
            PointF dial12 = ProjectLocal(q, watchOx, watchOy, watchOz, 0f, 0.40f * watchScale, halfH + 0.01f, cx, cy, scale);
            using (var ptrPen = new Pen(Color.FromArgb(255, 92, 0), 2.8f))
            using (var pipBrush = new SolidBrush(Color.FromArgb(255, 92, 0)))
            {
                g.DrawLine(ptrPen, dialCenter, dial12);
                g.FillEllipse(pipBrush, dial12.X - 4.5f, dial12.Y - 4.5f, 9f, 9f);
            }

            // Local 3D Axis Triad anchored at watch
            float axisLen = 0.72f * watchScale;
            PointF origin = ProjectLocal(q, watchOx, watchOy, watchOz, 0f, 0f, 0f, cx, cy, scale);
            DrawAxis(g, origin, ProjectLocal(q, watchOx, watchOy, watchOz, axisLen, 0f, 0f, cx, cy, scale), Color.FromArgb(239, 68, 68), "X");
            DrawAxis(g, origin, ProjectLocal(q, watchOx, watchOy, watchOz, 0f, axisLen, 0f, cx, cy, scale), Color.FromArgb(48, 209, 88), "Y");
            DrawAxis(g, origin, ProjectLocal(q, watchOx, watchOy, watchOz, 0f, 0f, axisLen, cx, cy, scale), Color.FromArgb(56, 189, 248), "Z");

            using (var capBrush = new SolidBrush(Color.FromArgb(108, 108, 117)))
            {
                string cap = _snap.ArmPivotEnabled
                    ? "Arm-Pivot 3D Position  ·  Arahkan lengan ke depan lalu tekan Reset / Tombol Bawah Jam"
                    : "3D Orientation Only  ·  Aktifkan Arm-Pivot untuk estimasi posisi X/Y/Z";
                g.DrawString(cap, this.Font, capBrush, 14f, vh - 26f);
            }
        }

        private void DrawRotatedBox(Graphics g, QuaternionF q, float bx, float by, float bz, float ox, float oy, float oz, float hx, float hy, float hz, float cx, float cy, float scale, Color fill, Color stroke)
        {
            PointF[] face = new PointF[]
            {
                ProjectLocal(q, bx, by, bz, ox - hx, oy - hy, oz + hz, cx, cy, scale),
                ProjectLocal(q, bx, by, bz, ox + hx, oy - hy, oz + hz, cx, cy, scale),
                ProjectLocal(q, bx, by, bz, ox + hx, oy + hy, oz + hz, cx, cy, scale),
                ProjectLocal(q, bx, by, bz, ox - hx, oy + hy, oz + hz, cx, cy, scale)
            };
            using (var b = new SolidBrush(fill))
            using (var p = new Pen(stroke, 1.2f))
            {
                g.FillPolygon(b, face);
                g.DrawPolygon(p, face);
            }
        }

        private void DrawAxis(Graphics g, PointF a, PointF b, Color color, string label)
        {
            using (var pen = new Pen(color, 1.8f))
            using (var brush = new SolidBrush(color))
            {
                g.DrawLine(pen, a, b);
                g.DrawString(label, this.Font, brush, b.X + 4f, b.Y - 8f);
            }
        }

        private static PointF ProjectLocal(QuaternionF q, float ox, float oy, float oz, float lx, float ly, float lz, float cx, float cy, float scale)
        {
            double rx, ry, rz;
            QuaternionF.RotateVector(q, lx, ly, lz, out rx, out ry, out rz);
            return ProjectWorld(ox + (float)rx, oy + (float)ry, oz + (float)rz, cx, cy, scale);
        }

        private static PointF ProjectWorld(float wx, float wy, float wz, float cx, float cy, float scale)
        {
            const float tiltSin = 0.40f;
            const float tiltCos = 0.916f;

            float camX = wx;
            float camY = wy * tiltCos - wz * tiltSin;
            float camZ = wy * tiltSin + wz * tiltCos;

            float depth = 3.4f + camY;
            if (depth < 0.5f) depth = 0.5f;
            float factor = scale / depth;

            return new PointF(cx + camX * factor, cy - camZ * factor);
        }

        public static string FormatPositionText(double xCm, double yCm, double zCm)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "X (R)   {0,6:+0.0;-0.0;0.0} cm\r\nY (Fwd) {1,6:+0.0;-0.0;0.0} cm\r\nZ (Up)  {2,6:+0.0;-0.0;0.0} cm",
                xCm, yCm, zCm
            );
        }

        private static Label MakeLabel(string text, int x, int y, int w, int h, float size, FontStyle style, Color color)
        {
            return new Label
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                Font = new Font("Segoe UI", size, style),
                ForeColor = color
            };
        }

        private static Panel MakeDivider(int x, int y, int w)
        {
            return new Panel
            {
                Location = new Point(x, y),
                Size = new Size(w, 1),
                BackColor = Color.FromArgb(42, 42, 50)
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _renderTimer != null)
            {
                _renderTimer.Stop();
                _renderTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
