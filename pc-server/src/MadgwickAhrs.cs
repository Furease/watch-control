using System;

namespace WatchControlServer
{
    public struct QuaternionF
    {
        public float W;
        public float X;
        public float Y;
        public float Z;

        public QuaternionF(float w, float x, float y, float z)
        {
            W = w;
            X = x;
            Y = y;
            Z = z;
        }

        public static QuaternionF Identity
        {
            get { return new QuaternionF(1f, 0f, 0f, 0f); }
        }

        public static QuaternionF Multiply(QuaternionF a, QuaternionF b)
        {
            return new QuaternionF(
                a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z,
                a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
                a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
                a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W
            );
        }

        public static QuaternionF Normalize(QuaternionF q)
        {
            double n = Math.Sqrt(q.W * q.W + q.X * q.X + q.Y * q.Y + q.Z * q.Z);
            if (n < 1e-9) return Identity;
            float inv = (float)(1.0 / n);
            return new QuaternionF(q.W * inv, q.X * inv, q.Y * inv, q.Z * inv);
        }

        public static QuaternionF Conjugate(QuaternionF q)
        {
            return new QuaternionF(q.W, -q.X, -q.Y, -q.Z);
        }

        public static void RotateVector(QuaternionF q, double vx, double vy, double vz, out double ox, out double oy, out double oz)
        {
            double tx = 2.0 * (q.Y * vz - q.Z * vy);
            double ty = 2.0 * (q.Z * vx - q.X * vz);
            double tz = 2.0 * (q.X * vy - q.Y * vx);

            ox = vx + q.W * tx + (q.Y * tz - q.Z * ty);
            oy = vy + q.W * ty + (q.Z * tx - q.X * tz);
            oz = vz + q.W * tz + (q.X * ty - q.Y * tx);
        }
    }

    /// <summary>
    /// 6-DoF Sebastian Madgwick AHRS gradient-descent sensor fusion filter.
    /// Fuses watch Accelerometer (cm/s^2) and Gyroscope (DPS) into a unit Quaternion,
    /// Euler angles (degrees), and gravity-free linear acceleration (m/s^2).
    /// </summary>
    public class MadgwickAhrs
    {
        private const double DegToRad = Math.PI / 180.0;
        private const double RadToDeg = 180.0 / Math.PI;
        private const double GravityMs2 = 9.80665;

        private double _q0 = 1.0;
        private double _q1 = 0.0;
        private double _q2 = 0.0;
        private double _q3 = 0.0;

        // Horizontal yaw zeroing offset (radians) applied on top of raw quaternion
        private double _yawOffsetRad = 0.0;
        private bool _initializedFromGravity = false;

        // Arm-pivot unit vector in watch-local coordinates captured at ResetReference()
        // Maps whatever physical watch axis points forward down the arm to world +Y (0, 1, 0)
        private double _armLocalX = 0.0;
        private double _armLocalY = 1.0;
        private double _armLocalZ = 0.0;
        private bool _hasArmReference = false;

        public double Beta { get; set; }
        public double CompassGain { get; set; }

        public float LinAx { get; private set; }
        public float LinAy { get; private set; }
        public float LinAz { get; private set; }
        public float AccelG { get; private set; }
        public bool CompassLocked { get; private set; }
        public double LastCompassHeadingDeg { get; private set; }

        public MadgwickAhrs(double beta)
        {
            Beta = beta;
            CompassGain = 0.45;
            CompassLocked = false;
            LastCompassHeadingDeg = -1.0;
        }

        public MadgwickAhrs() : this(0.08)
        {
        }

        public void ResetAll()
        {
            _q0 = 1.0;
            _q1 = 0.0;
            _q2 = 0.0;
            _q3 = 0.0;
            _yawOffsetRad = 0.0;
            _initializedFromGravity = false;
            _armLocalX = 0.0;
            _armLocalY = 1.0;
            _armLocalZ = 0.0;
            _hasArmReference = false;
            CompassLocked = false;
            LastCompassHeadingDeg = -1.0;
            LinAx = 0f;
            LinAy = 0f;
            LinAz = 0f;
            AccelG = 1f;
        }

        /// <summary>
        /// Zeroes current horizontal yaw heading AND captures the current watch orientation as
        /// the Arm-Pivot forward reference pose (world +Y = straight ahead, delta pos = 0,0,0).
        /// </summary>
        public void ResetYaw()
        {
            double rawYaw = ComputeYawRad(_q0, _q1, _q2, _q3);
            _yawOffsetRad = rawYaw;

            QuaternionF qNow = GetOrientation(false);
            QuaternionF qInv = QuaternionF.Conjugate(qNow);
            QuaternionF.RotateVector(qInv, 0.0, 1.0, 0.0, out _armLocalX, out _armLocalY, out _armLocalZ);
            _hasArmReference = true;
        }

        /// <summary>
        /// Computes 3D hand tip position in centimeters relative to the shoulder/elbow pivot (0,0,0)
        /// and relative displacement (deltaX=Right, deltaY=Forward, deltaZ=Up) from reference pose.
        /// </summary>
        public void GetArmPivotPositionCm(double armLengthCm, out double tipX, out double tipY, out double tipZ, out double deltaX, out double deltaY, out double deltaZ)
        {
            if (!_hasArmReference)
            {
                QuaternionF qInit = GetOrientation(false);
                QuaternionF qInv = QuaternionF.Conjugate(qInit);
                QuaternionF.RotateVector(qInv, 0.0, 1.0, 0.0, out _armLocalX, out _armLocalY, out _armLocalZ);
                _hasArmReference = true;
            }

            QuaternionF q = GetOrientation(false);
            double dx, dy, dz;
            QuaternionF.RotateVector(q, _armLocalX, _armLocalY, _armLocalZ, out dx, out dy, out dz);

            tipX = dx * armLengthCm;
            tipY = dy * armLengthCm;
            tipZ = dz * armLengthCm;

            deltaX = tipX;
            deltaY = tipY - armLengthCm;
            deltaZ = tipZ;
        }

        /// <summary>
        /// Updates the 6-DoF orientation estimate with one sample.
        /// Accelerometer units: cm/s^2 (1g ~= 981). Gyroscope units: degrees per second.
        /// </summary>
        public void Update(double axCmS2, double ayCmS2, double azCmS2, double gxDps, double gyDps, double gzDps, double dtSeconds)
        {
            if (dtSeconds < 0.002) dtSeconds = 0.002;
            if (dtSeconds > 0.25) dtSeconds = 0.25;

            double axMs2 = axCmS2 / 100.0;
            double ayMs2 = ayCmS2 / 100.0;
            double azMs2 = azCmS2 / 100.0;

            double aNorm = Math.Sqrt(axMs2 * axMs2 + ayMs2 * ayMs2 + azMs2 * azMs2);
            AccelG = (float)(aNorm / GravityMs2);

            // Snap initial tilt immediately from gravity on the first valid sample so there's zero startup lag
            if (!_initializedFromGravity && aNorm > 2.0 && aNorm < 25.0)
            {
                double nx = axMs2 / aNorm;
                double ny = ayMs2 / aNorm;
                double nz = azMs2 / aNorm;
                double initRoll = Math.Atan2(ny, nz);
                double initPitch = Math.Atan2(-nx, Math.Sqrt(ny * ny + nz * nz));
                SetFromEulerRad(0.0, initPitch, initRoll);
                _yawOffsetRad = 0.0;
                _initializedFromGravity = true;
            }

            double gx = gxDps * DegToRad;
            double gy = gyDps * DegToRad;
            double gz = gzDps * DegToRad;

            double q0 = _q0;
            double q1 = _q1;
            double q2 = _q2;
            double q3 = _q3;

            // Rate of change of quaternion from gyroscope
            double qDot1 = 0.5 * (-q1 * gx - q2 * gy - q3 * gz);
            double qDot2 = 0.5 * (q0 * gx + q2 * gz - q3 * gy);
            double qDot3 = 0.5 * (q0 * gy - q1 * gz + q3 * gx);
            double qDot4 = 0.5 * (q0 * gz + q1 * gy - q2 * gx);

            // Apply accelerometer gradient-descent correction when acceleration is reasonable (avoid extreme impact distortion)
            if (aNorm > 1.0 && aNorm < 35.0)
            {
                double recipNorm = 1.0 / aNorm;
                double ax = axMs2 * recipNorm;
                double ay = ayMs2 * recipNorm;
                double az = azMs2 * recipNorm;

                double _2q0 = 2.0 * q0;
                double _2q1 = 2.0 * q1;
                double _2q2 = 2.0 * q2;
                double _2q3 = 2.0 * q3;
                double _4q0 = 4.0 * q0;
                double _4q1 = 4.0 * q1;
                double _4q2 = 4.0 * q2;
                double _8q1 = 8.0 * q1;
                double _8q2 = 8.0 * q2;
                double q0q0 = q0 * q0;
                double q1q1 = q1 * q1;
                double q2q2 = q2 * q2;
                double q3q3 = q3 * q3;

                double s0 = _4q0 * q2q2 + _2q2 * ax + _4q0 * q1q1 - _2q1 * ay;
                double s1 = _4q1 * q3q3 - _2q3 * ax + 4.0 * q0q0 * q1 - _2q0 * ay - _4q1 + _8q1 * q1q1 + _8q1 * q2q2 + _4q1 * az;
                double s2 = 4.0 * q0q0 * q2 + _2q0 * ax + _4q2 * q3q3 - _2q3 * ay - _4q2 + _8q2 * q1q1 + _8q2 * q2q2 + _4q2 * az;
                double s3 = 4.0 * q1q1 * q3 - _2q1 * ax + 4.0 * q2q2 * q3 - _2q2 * ay;

                double sNorm = Math.Sqrt(s0 * s0 + s1 * s1 + s2 * s2 + s3 * s3);
                if (sNorm > 1e-12)
                {
                    double invS = 1.0 / sNorm;
                    // Reduce accelerometer gain slightly during fast linear movement away from 1g
                    double gDiff = Math.Abs(AccelG - 1.0);
                    double effectiveBeta = gDiff > 0.35 ? Beta * 0.25 : Beta;

                    qDot1 -= effectiveBeta * (s0 * invS);
                    qDot2 -= effectiveBeta * (s1 * invS);
                    qDot3 -= effectiveBeta * (s2 * invS);
                    qDot4 -= effectiveBeta * (s3 * invS);
                }
            }

            // Integrate quaternion rate
            q0 += qDot1 * dtSeconds;
            q1 += qDot2 * dtSeconds;
            q2 += qDot3 * dtSeconds;
            q3 += qDot4 * dtSeconds;

            double qNorm = Math.Sqrt(q0 * q0 + q1 * q1 + q2 * q2 + q3 * q3);
            if (qNorm > 1e-12)
            {
                double invQ = 1.0 / qNorm;
                _q0 = q0 * invQ;
                _q1 = q1 * invQ;
                _q2 = q2 * invQ;
                _q3 = q3 * invQ;
            }

            // Compute gravity-free linear acceleration in sensor frame (m/s^2)
            double gxPred = 2.0 * (_q1 * _q3 - _q0 * _q2);
            double gyPred = 2.0 * (_q0 * _q1 + _q2 * _q3);
            double gzPred = _q0 * _q0 - _q1 * _q1 - _q2 * _q2 + _q3 * _q3;

            LinAx = (float)(axMs2 - gxPred * GravityMs2);
            LinAy = (float)(ayMs2 - gyPred * GravityMs2);
            LinAz = (float)(azMs2 - gzPred * GravityMs2);
        }

        /// <summary>
        /// Applies gentle complementary yaw fusion using calibrated watch compass heading (0..360 deg clockwise from North).
        /// Skips correction during rapid yaw spin (|gzDps| >= 18 DPS) so lagged firmware compass never causes rubber-band delay.
        /// </summary>
        public void ApplyCompassHeading(double headingDegClockwise, double dtSeconds, bool enabled, double yawSpinDps)
        {
            if (headingDegClockwise < 0.0 || headingDegClockwise > 360.0)
            {
                CompassLocked = false;
                return;
            }

            LastCompassHeadingDeg = headingDegClockwise;
            if (!enabled)
            {
                CompassLocked = false;
                return;
            }

            if (dtSeconds < 0.002) dtSeconds = 0.002;
            if (dtSeconds > 0.5) dtSeconds = 0.5;

            // Only trust 2D watch compass heading when tilt is away from vertical gimbal lock (< 55 deg)
            double rawYaw, rawPitch, rawRoll;
            GetRawEulerDeg(out rawYaw, out rawPitch, out rawRoll);
            if (Math.Abs(rawPitch) > 55.0 || Math.Abs(rawRoll) > 55.0)
            {
                CompassLocked = false;
                return;
            }

            // Clockwise heading from North maps to negative right-handed Z yaw
            double targetYawRad = -headingDegClockwise * DegToRad;
            double currentYawRad = ComputeYawRad(_q0, _q1, _q2, _q3);

            if (!CompassLocked)
            {
                // On first lock, shift raw quaternion yaw & yawOffset together so user's ResetYaw forward pose never jumps
                double delta = WrapPi(targetYawRad - currentYawRad);
                RotateRawYaw(delta);
                _yawOffsetRad = WrapPi(_yawOffsetRad + delta);
                CompassLocked = true;
                return;
            }

            // During fast wrist movement, let pure Gyroscope drive Yaw with zero compass lag
            if (Math.Abs(yawSpinDps) >= 18.0)
            {
                return;
            }

            double err = WrapPi(targetYawRad - currentYawRad);
            // Smooth drift pull capped at 14 deg/sec so sudden magnetic interference cannot jerk the tracker
            double maxStep = 14.0 * DegToRad * dtSeconds;
            double step = err * Math.Min(1.0, CompassGain * dtSeconds);
            if (step > maxStep) step = maxStep;
            if (step < -maxStep) step = -maxStep;

            RotateRawYaw(step);
        }

        private void RotateRawYaw(double deltaRad)
        {
            double half = 0.5 * deltaRad;
            double cw = Math.Cos(half);
            double cz = Math.Sin(half);
            // Left-multiply by world-Z rotation (cw, 0, 0, cz)
            double nq0 = cw * _q0 - cz * _q3;
            double nq1 = cw * _q1 - cz * _q2;
            double nq2 = cw * _q2 + cz * _q1;
            double nq3 = cw * _q3 + cz * _q0;
            double norm = Math.Sqrt(nq0 * nq0 + nq1 * nq1 + nq2 * nq2 + nq3 * nq3);
            if (norm > 1e-12)
            {
                double inv = 1.0 / norm;
                _q0 = nq0 * inv;
                _q1 = nq1 * inv;
                _q2 = nq2 * inv;
                _q3 = nq3 * inv;
            }
        }

        private void GetRawEulerDeg(out double yawDeg, out double pitchDeg, out double rollDeg)
        {
            double sinr = 2.0 * (_q0 * _q1 + _q2 * _q3);
            double cosr = 1.0 - 2.0 * (_q1 * _q1 + _q2 * _q2);
            rollDeg = Math.Atan2(sinr, cosr) * RadToDeg;

            double sinp = 2.0 * (_q0 * _q2 - _q3 * _q1);
            if (sinp >= 1.0) pitchDeg = 90.0;
            else if (sinp <= -1.0) pitchDeg = -90.0;
            else pitchDeg = Math.Asin(sinp) * RadToDeg;

            yawDeg = ComputeYawRad(_q0, _q1, _q2, _q3) * RadToDeg;
        }

        private static double WrapPi(double angleRad)
        {
            while (angleRad > Math.PI) angleRad -= 2.0 * Math.PI;
            while (angleRad < -Math.PI) angleRad += 2.0 * Math.PI;
            return angleRad;
        }

        public QuaternionF GetOrientation(bool verticalMount)
        {
            double halfNegYaw = -0.5 * _yawOffsetRad;
            var yawCorr = new QuaternionF((float)Math.Cos(halfNegYaw), 0f, 0f, (float)Math.Sin(halfNegYaw));
            var raw = new QuaternionF((float)_q0, (float)_q1, (float)_q2, (float)_q3);
            QuaternionF q = QuaternionF.Normalize(QuaternionF.Multiply(yawCorr, raw));

            if (verticalMount)
            {
                // Rotate -90 deg around X so vertical chest/forearm mounting aligns forward cleanly
                const float invSqrt2 = 0.70710678f;
                var mount = new QuaternionF(invSqrt2, -invSqrt2, 0f, 0f);
                q = QuaternionF.Normalize(QuaternionF.Multiply(q, mount));
            }
            return q;
        }

        public void GetEulerDegrees(bool verticalMount, out double yawDeg, out double pitchDeg, out double rollDeg)
        {
            QuaternionF q = GetOrientation(verticalMount);

            // ZYX intrinsic Euler angles (Yaw around Z, Pitch around Y, Roll around X)
            double sinr = 2.0 * (q.W * q.X + q.Y * q.Z);
            double cosr = 1.0 - 2.0 * (q.X * q.X + q.Y * q.Y);
            rollDeg = Math.Atan2(sinr, cosr) * RadToDeg;

            double sinp = 2.0 * (q.W * q.Y - q.Z * q.X);
            if (sinp >= 1.0) pitchDeg = 90.0;
            else if (sinp <= -1.0) pitchDeg = -90.0;
            else pitchDeg = Math.Asin(sinp) * RadToDeg;

            double siny = 2.0 * (q.W * q.Z + q.X * q.Y);
            double cosy = 1.0 - 2.0 * (q.Y * q.Y + q.Z * q.Z);
            yawDeg = Math.Atan2(siny, cosy) * RadToDeg;
        }

        private void SetFromEulerRad(double yaw, double pitch, double roll)
        {
            double cy = Math.Cos(yaw * 0.5);
            double sy = Math.Sin(yaw * 0.5);
            double cp = Math.Cos(pitch * 0.5);
            double sp = Math.Sin(pitch * 0.5);
            double cr = Math.Cos(roll * 0.5);
            double sr = Math.Sin(roll * 0.5);

            _q0 = cr * cp * cy + sr * sp * sy;
            _q1 = sr * cp * cy - cr * sp * sy;
            _q2 = cr * sp * cy + sr * cp * sy;
            _q3 = cr * cp * sy - sr * sp * cy;
        }

        private static double ComputeYawRad(double w, double x, double y, double z)
        {
            return Math.Atan2(2.0 * (w * z + x * y), 1.0 - 2.0 * (y * y + z * z));
        }
    }
}
