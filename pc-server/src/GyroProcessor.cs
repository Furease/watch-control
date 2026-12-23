using System;

namespace WatchControlServer
{
    public class GyroProcessor
    {
        private double _emaX;
        private double _emaY;
        private double _accumX;
        private double _accumY;

        public double Sensitivity { get; set; }
        public double DeadzoneDps { get; set; }
        public double SmoothingAlpha { get; set; }
        public bool InvertX { get; set; }
        public bool InvertY { get; set; }

        public GyroProcessor()
        {
            Sensitivity = 1.0;
            DeadzoneDps = 3.5;
            SmoothingAlpha = 0.45;
            InvertX = false;
            InvertY = false;
        }

        public void Reset()
        {
            _emaX = 0.0;
            _emaY = 0.0;
            _accumX = 0.0;
            _accumY = 0.0;
        }

        public void Process(short yawDpsX10, short pitchDpsX10, byte flags, out int dx, out int dy)
        {
            if ((flags & 0x01) != 0)
            {
                Reset();
                dx = 0;
                dy = 0;
                return;
            }

            double yawDps = yawDpsX10 / 10.0;
            double pitchDps = pitchDpsX10 / 10.0;

            if (InvertX) yawDps = -yawDps;
            if (InvertY) pitchDps = -pitchDps;

            yawDps = ApplyDeadzone(yawDps, DeadzoneDps);
            pitchDps = ApplyDeadzone(pitchDps, DeadzoneDps);

            // Exponential Moving Average low-pass filter
            _emaX = (SmoothingAlpha * yawDps) + ((1.0 - SmoothingAlpha) * _emaX);
            _emaY = (SmoothingAlpha * pitchDps) + ((1.0 - SmoothingAlpha) * _emaY);

            // Non-linear pointer acceleration: smooth precision for slow wrist movement, fast travel for flicks
            double speed = Math.Sqrt((_emaX * _emaX) + (_emaY * _emaY));
            double accel = 1.0 + Math.Min(speed / 65.0, 2.2);

            // Base scale tuned for ~30-40Hz packet cadence
            const double basePixelsPerDps = 0.22;
            double deltaX = _emaX * basePixelsPerDps * Sensitivity * accel;
            double deltaY = _emaY * basePixelsPerDps * Sensitivity * accel;

            _accumX += deltaX;
            _accumY += deltaY;

            dx = (int)Math.Truncate(_accumX);
            dy = (int)Math.Truncate(_accumY);

            _accumX -= dx;
            _accumY -= dy;

            // Clamp extreme jumps (e.g. abrupt wrist flick)
            if (dx > 120) dx = 120;
            if (dx < -120) dx = -120;
            if (dy > 120) dy = 120;
            if (dy < -120) dy = -120;
        }

        private static double ApplyDeadzone(double value, double deadzone)
        {
            double abs = Math.Abs(value);
            if (abs <= deadzone)
            {
                return 0.0;
            }
            return Math.Sign(value) * (abs - deadzone);
        }
    }
}
