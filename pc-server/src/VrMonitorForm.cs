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
        private readonly Action<bool, bool, bool> _onSettingsChanged;
        private readonly ViewportPanel _viewport;
        private readonly System.Windows.Forms.Timer _renderTimer;

        private readonly Label _lblStream;
        private readonly Label _lblEuler;
        private readonly Label _lblQuat;
        private readonly Label _lblAccel;
        private readonly Label _lblSlimeStatus;
        private readonly CheckBox _chkSlime;
        private readonly CheckBox _chkOpenTrack;
        private readonly CheckBox _chkVertical;
        private bool _updatingControls;

        private VrTelemetrySnapshot _snap;

        public VrMonitorForm(VrMotionHub hub, Action<bool, bool, bool> onSettingsChanged)
        {
            _hub = hub;
            _onSettingsChanged = onSettingsChanged;
            _snap = hub.GetSnapshot();

            this.Text = "Watch Control · 3D VR Motion Monitor";
            this.Size = new Size(760, 490);
            this.MinimumSize = new Size(680, 440);
            this.BackColor = Color.FromArgb(14, 14, 17);
            this.ForeColor = Color.FromArgb(245, 245, 247);
            this.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            this.StartPosition = FormStartPosition.CenterScreen;

            // Left 3D perspective viewport
            _viewport = new ViewportPanel();
            _viewport.Dock = DockStyle.Fill;
            _viewport.BackColor = Color.FromArgb(11, 11, 14);
            _viewport.Paint += OnViewportPaint;

            // Right telemetry & controls sidebar
            var sidebar = new Panel();
            sidebar.Dock = DockStyle.Right;
            sidebar.Width = 268;
            sidebar.BackColor = Color.FromArgb(18, 18, 22);
            sidebar.Padding = new Padding(16);

            int y = 16;

            var lblTitle = MakeLabel("6-DoF VR MOTION", 16, y, 236, 22, 10.5f, FontStyle.Bold, Color.FromArgb(245, 245, 247));
            sidebar.Controls.Add(lblTitle);
            y += 24;

            _lblStream = MakeLabel("Standby · Buka mode VR di jam", 16, y, 236, 20, 8.8f, FontStyle.Regular, Color.FromArgb(142, 142, 147));
            sidebar.Controls.Add(_lblStream);
            y += 30;

            sidebar.Controls.Add(MakeDivider(16, y, 236));
            y += 14;

            sidebar.Controls.Add(MakeLabel("ORIENTATION (EULER)", 16, y, 236, 18, 8.0f, FontStyle.Bold, Color.FromArgb(120, 120, 128)));
            y += 20;
            _lblEuler = MakeLabel("Yaw    0.0°\r\nPitch  0.0°\r\nRoll   0.0°", 16, y, 236, 56, 9.5f, FontStyle.Regular, Color.FromArgb(245, 245, 247));
            _lblEuler.Font = new Font("Consolas", 9.5f);
            sidebar.Controls.Add(_lblEuler);
            y += 62;

            sidebar.Controls.Add(MakeLabel("QUATERNION", 16, y, 236, 18, 8.0f, FontStyle.Bold, Color.FromArgb(120, 120, 128)));
            y += 20;
            _lblQuat = MakeLabel("W 1.000  X 0.000\r\nY 0.000  Z 0.000", 16, y, 236, 38, 9.0f, FontStyle.Regular, Color.FromArgb(184, 184, 192));
            _lblQuat.Font = new Font("Consolas", 9.0f);
            sidebar.Controls.Add(_lblQuat);
            y += 44;

            _lblAccel = MakeLabel("Accel: 1.00 G  |  Rate: 0 Hz", 16, y, 236, 20, 8.5f, FontStyle.Regular, Color.FromArgb(142, 142, 147));
            sidebar.Controls.Add(_lblAccel);
            y += 28;

            sidebar.Controls.Add(MakeDivider(16, y, 236));
            y += 14;

            sidebar.Controls.Add(MakeLabel("VR OUTPUT BRIDGES", 16, y, 236, 18, 8.0f, FontStyle.Bold, Color.FromArgb(120, 120, 128)));
            y += 22;

            _chkSlime = new CheckBox();
            _chkSlime.Text = "SlimeVR UDP (127.0.0.1:6969)";
            _chkSlime.Location = new Point(16, y);
            _chkSlime.Size = new Size(236, 22);
            _chkSlime.ForeColor = Color.FromArgb(245, 245, 247);
            _chkSlime.Checked = _snap.SlimeVrEnabled;
            _chkSlime.CheckedChanged += OnBridgeToggled;
            sidebar.Controls.Add(_chkSlime);
            y += 22;

            _lblSlimeStatus = MakeLabel("Off", 34, y, 218, 18, 8.0f, FontStyle.Regular, Color.FromArgb(142, 142, 147));
            sidebar.Controls.Add(_lblSlimeStatus);
            y += 24;

            _chkOpenTrack = new CheckBox();
            _chkOpenTrack.Text = "OpenTrack UDP (127.0.0.1:4242)";
            _chkOpenTrack.Location = new Point(16, y);
            _chkOpenTrack.Size = new Size(236, 22);
            _chkOpenTrack.ForeColor = Color.FromArgb(245, 245, 247);
            _chkOpenTrack.Checked = _snap.OpenTrackEnabled;
            _chkOpenTrack.CheckedChanged += OnBridgeToggled;
            sidebar.Controls.Add(_chkOpenTrack);
            y += 28;

            _chkVertical = new CheckBox();
            _chkVertical.Text = "Vertical Mount (Dada / Lengan Tegak)";
            _chkVertical.Location = new Point(16, y);
            _chkVertical.Size = new Size(236, 22);
            _chkVertical.ForeColor = Color.FromArgb(184, 184, 192);
            _chkVertical.Checked = _snap.VerticalMount;
            _chkVertical.CheckedChanged += OnBridgeToggled;
            sidebar.Controls.Add(_chkVertical);
            y += 36;

            var btnReset = new Button();
            btnReset.Text = "Reset Yaw (Recenter)";
            btnReset.Location = new Point(16, y);
            btnReset.Size = new Size(236, 36);
            btnReset.FlatStyle = FlatStyle.Flat;
            btnReset.BackColor = Color.FromArgb(255, 92, 0);
            btnReset.ForeColor = Color.White;
            btnReset.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnReset.FlatAppearance.BorderSize = 0;
            btnReset.Click += delegate { _hub.ResetYaw(); };
            sidebar.Controls.Add(btnReset);

            this.Controls.Add(_viewport);
            this.Controls.Add(sidebar);

            _renderTimer = new System.Windows.Forms.Timer();
            _renderTimer.Interval = 16; // ~60 FPS smooth 3D viewport
            _renderTimer.Tick += OnRenderTick;
            _renderTimer.Start();
        }

        private void OnBridgeToggled(object sender, EventArgs e)
        {
            if (_updatingControls) return;
            _hub.SetSlimeVrEnabled(_chkSlime.Checked);
            _hub.SetOpenTrackEnabled(_chkOpenTrack.Checked);
            _hub.VerticalMount = _chkVertical.Checked;
            if (_onSettingsChanged != null)
            {
                _onSettingsChanged(_chkSlime.Checked, _chkOpenTrack.Checked, _chkVertical.Checked);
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
            float cy = vh * 0.52f;
            float scale = Math.Min(vw, vh) * 0.62f;

            // Subtle reference floor grid (world space, slightly below watch center)
            using (var gridPen = new Pen(Color.FromArgb(28, 28, 34), 1f))
            {
                for (int i = -3; i <= 3; i++)
                {
                    float v = i * 0.45f;
                    PointF a1 = ProjectWorld(v, -1.35f, -0.75f, cx, cy, scale);
                    PointF a2 = ProjectWorld(v, 1.35f, -0.75f, cx, cy, scale);
                    g.DrawLine(gridPen, a1, a2);

                    PointF b1 = ProjectWorld(-1.35f, v, -0.75f, cx, cy, scale);
                    PointF b2 = ProjectWorld(1.35f, v, -0.75f, cx, cy, scale);
                    g.DrawLine(gridPen, b1, b2);
                }
            }

            QuaternionF q = _snap.Orientation;

            // Draw 3D Watch Strap bars (+Y / -Y in local watch coordinates)
            DrawRotatedBox(g, q, 0f, 0.78f, 0f, 0.22f, 0.34f, 0.05f, cx, cy, scale, Color.FromArgb(30, 30, 36), Color.FromArgb(62, 62, 72));
            DrawRotatedBox(g, q, 0f, -0.78f, 0f, 0.22f, 0.34f, 0.05f, cx, cy, scale, Color.FromArgb(30, 30, 36), Color.FromArgb(62, 62, 72));

            // Draw 3D Cylindrical Round Watch Body (16-sided prism top & bottom)
            const int segs = 18;
            const float rad = 0.52f;
            const float halfH = 0.11f;
            PointF[] topPts = new PointF[segs];
            PointF[] botPts = new PointF[segs];
            for (int i = 0; i < segs; i++)
            {
                double ang = (2.0 * Math.PI * i) / segs;
                float lx = (float)(Math.Cos(ang) * rad);
                float ly = (float)(Math.Sin(ang) * rad);
                topPts[i] = ProjectLocal(q, lx, ly, halfH, cx, cy, scale);
                botPts[i] = ProjectLocal(q, lx, ly, -halfH, cx, cy, scale);
            }

            using (var caseFill = new SolidBrush(Color.FromArgb(24, 24, 30)))
            using (var topFill = new SolidBrush(Color.FromArgb(16, 16, 20)))
            using (var rimPen = new Pen(Color.FromArgb(85, 85, 98), 1.5f))
            using (var sidePen = new Pen(Color.FromArgb(48, 48, 56), 1f))
            {
                g.FillPolygon(caseFill, botPts);
                for (int i = 0; i < segs; i += 2)
                {
                    g.DrawLine(sidePen, botPts[i], topPts[i]);
                }
                g.FillPolygon(topFill, topPts);
                g.DrawPolygon(rimPen, topPts);
            }

            // Signal Orange 12-o'clock forward marker on watch dial (+Y)
            PointF dialCenter = ProjectLocal(q, 0f, 0f, halfH + 0.01f, cx, cy, scale);
            PointF dial12 = ProjectLocal(q, 0f, 0.40f, halfH + 0.01f, cx, cy, scale);
            using (var ptrPen = new Pen(Color.FromArgb(255, 92, 0), 3.0f))
            using (var pipBrush = new SolidBrush(Color.FromArgb(255, 92, 0)))
            {
                g.DrawLine(ptrPen, dialCenter, dial12);
                g.FillEllipse(pipBrush, dial12.X - 5f, dial12.Y - 5f, 10f, 10f);
            }

            // Local 3D Axis Triad (X=Red, Y=Green/Forward, Z=Cyan/Up)
            PointF origin = ProjectLocal(q, 0f, 0f, 0f, cx, cy, scale);
            DrawAxis(g, origin, ProjectLocal(q, 0.92f, 0f, 0f, cx, cy, scale), Color.FromArgb(239, 68, 68), "X");
            DrawAxis(g, origin, ProjectLocal(q, 0f, 0.92f, 0f, cx, cy, scale), Color.FromArgb(48, 209, 88), "Y");
            DrawAxis(g, origin, ProjectLocal(q, 0f, 0f, 0.85f, cx, cy, scale), Color.FromArgb(56, 189, 248), "Z");

            // Subtle viewport caption
            using (var capBrush = new SolidBrush(Color.FromArgb(108, 108, 117)))
            {
                g.DrawString("3D Orientation Preview  ·  Orange = 12 o'clock (+Y Forward)", this.Font, capBrush, 14f, vh - 26f);
            }
        }

        private void DrawRotatedBox(Graphics g, QuaternionF q, float ox, float oy, float oz, float hx, float hy, float hz, float cx, float cy, float scale, Color fill, Color stroke)
        {
            PointF[] face = new PointF[]
            {
                ProjectLocal(q, ox - hx, oy - hy, oz + hz, cx, cy, scale),
                ProjectLocal(q, ox + hx, oy - hy, oz + hz, cx, cy, scale),
                ProjectLocal(q, ox + hx, oy + hy, oz + hz, cx, cy, scale),
                ProjectLocal(q, ox - hx, oy + hy, oz + hz, cx, cy, scale)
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
            using (var pen = new Pen(color, 2.0f))
            using (var brush = new SolidBrush(color))
            {
                g.DrawLine(pen, a, b);
                g.DrawString(label, this.Font, brush, b.X + 4f, b.Y - 8f);
            }
        }

        private static PointF ProjectLocal(QuaternionF q, float lx, float ly, float lz, float cx, float cy, float scale)
        {
            // Rotate local vector v by quaternion q: v' = q * v * conj(q)
            float tx = 2f * (q.Y * lz - q.Z * ly);
            float ty = 2f * (q.Z * lx - q.X * lz);
            float tz = 2f * (q.X * ly - q.Y * lx);

            float wx = lx + q.W * tx + (q.Y * tz - q.Z * ty);
            float wy = ly + q.W * ty + (q.Z * tx - q.X * tz);
            float wz = lz + q.W * tz + (q.X * ty - q.Y * tx);

            return ProjectWorld(wx, wy, wz, cx, cy, scale);
        }

        private static PointF ProjectWorld(float wx, float wy, float wz, float cx, float cy, float scale)
        {
            // Camera looking slightly downward from front-above (-Y looking toward +Y)
            const float tiltSin = 0.42f; // ~25 deg elevation
            const float tiltCos = 0.907f;

            float camX = wx;
            float camY = wy * tiltCos - wz * tiltSin;
            float camZ = wy * tiltSin + wz * tiltCos;

            float depth = 3.2f + camY;
            if (depth < 0.5f) depth = 0.5f;
            float factor = scale / depth;

            return new PointF(cx + camX * factor, cy - camZ * factor);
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
