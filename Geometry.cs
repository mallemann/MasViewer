using System;

namespace MasViewer
{
    /// <summary>Einfacher 3D-Vektor (double).</summary>
    public struct Vec3
    {
        public double X, Y, Z;
        public Vec3(double x, double y, double z) { X = x; Y = y; Z = z; }

        public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vec3 operator *(Vec3 a, double s) => new Vec3(a.X * s, a.Y * s, a.Z * s);
        public static Vec3 operator *(double s, Vec3 a) => new Vec3(a.X * s, a.Y * s, a.Z * s);

        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

        public Vec3 Normalized()
        {
            double l = Length;
            return l > 1e-12 ? new Vec3(X / l, Y / l, Z / l) : new Vec3(0, 0, 0);
        }

        public static double Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        public static Vec3 Cross(Vec3 a, Vec3 b) => new Vec3(
            a.Y * b.Z - a.Z * b.Y,
            a.Z * b.X - a.X * b.Z,
            a.X * b.Y - a.Y * b.X);

        public static Vec3 Lerp(Vec3 a, Vec3 b, double t) => new Vec3(
            a.X + (b.X - a.X) * t,
            a.Y + (b.Y - a.Y) * t,
            a.Z + (b.Z - a.Z) * t);

        public static double Distance(Vec3 a, Vec3 b) => (a - b).Length;
    }

    /// <summary>
    /// 4x4-Matrix (row-major). Punkte werden als Spaltenvektoren transformiert: v' = M * v.
    /// Enthält Standard-LookAt / Perspective (rechtshändig, OpenGL-Stil).
    /// </summary>
    public sealed class Mat4
    {
        // m[row, col]
        public readonly double[,] M = new double[4, 4];

        public static Mat4 Identity()
        {
            var r = new Mat4();
            for (int i = 0; i < 4; i++) r.M[i, i] = 1.0;
            return r;
        }

        public static Mat4 Multiply(Mat4 a, Mat4 b)
        {
            var r = new Mat4();
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 4; j++)
                {
                    double s = 0;
                    for (int k = 0; k < 4; k++) s += a.M[i, k] * b.M[k, j];
                    r.M[i, j] = s;
                }
            return r;
        }

        /// <summary>Transformiert einen Punkt (w=1) und liefert (x,y,z,w).</summary>
        public void TransformPoint(Vec3 p, out double x, out double y, out double z, out double w)
        {
            x = M[0, 0] * p.X + M[0, 1] * p.Y + M[0, 2] * p.Z + M[0, 3];
            y = M[1, 0] * p.X + M[1, 1] * p.Y + M[1, 2] * p.Z + M[1, 3];
            z = M[2, 0] * p.X + M[2, 1] * p.Y + M[2, 2] * p.Z + M[2, 3];
            w = M[3, 0] * p.X + M[3, 1] * p.Y + M[3, 2] * p.Z + M[3, 3];
        }

        public static Mat4 LookAt(Vec3 eye, Vec3 center, Vec3 up)
        {
            Vec3 f = (center - eye).Normalized();
            Vec3 s = Vec3.Cross(f, up).Normalized();
            Vec3 u = Vec3.Cross(s, f);

            var r = Identity();
            r.M[0, 0] = s.X; r.M[0, 1] = s.Y; r.M[0, 2] = s.Z; r.M[0, 3] = -Vec3.Dot(s, eye);
            r.M[1, 0] = u.X; r.M[1, 1] = u.Y; r.M[1, 2] = u.Z; r.M[1, 3] = -Vec3.Dot(u, eye);
            r.M[2, 0] = -f.X; r.M[2, 1] = -f.Y; r.M[2, 2] = -f.Z; r.M[2, 3] = Vec3.Dot(f, eye);
            r.M[3, 0] = 0; r.M[3, 1] = 0; r.M[3, 2] = 0; r.M[3, 3] = 1;
            return r;
        }

        public static Mat4 Perspective(double fovYRad, double aspect, double near, double far)
        {
            double f = 1.0 / Math.Tan(fovYRad / 2.0);
            var r = new Mat4();
            r.M[0, 0] = f / aspect;
            r.M[1, 1] = f;
            r.M[2, 2] = (far + near) / (near - far);
            r.M[2, 3] = (2 * far * near) / (near - far);
            r.M[3, 2] = -1;
            return r;
        }
    }
}
