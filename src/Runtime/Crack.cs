using System;
using System.Collections.Generic;

namespace DeSwitcher.Seasonal
{
    internal enum CrackKind
    {
        Straight,
        Fork,
        Lightning,
        Star,
        Heart
    }

    internal struct CrackPoint
    {
        public int X, Y;
        public float At;
    }

    internal sealed class Crack
    {
        public const int W = 128, H = 180;
        public const int Kinds = 4;
        public const float Tail = 0.12f;
        private const float Never = 2f;

        public readonly CrackKind Kind;
        public readonly uint[] Px = new uint[W * H];
        public readonly float[] At = new float[W * H];
        public readonly List<CrackPoint> Points = new List<CrackPoint>();

        private readonly Random rnd;
        private readonly bool icy;
        private readonly float[] core = new float[W * H];

        private Crack(CrackKind kind, int seed, bool icy)
        {
            Kind = kind;
            this.icy = icy;
            rnd = new Random(seed);
            for (int i = 0; i < core.Length; i++)
                core[i] = At[i] = Never;
        }

        public static Crack Make(CrackKind kind, int seed, bool icy)
        {
            var c = new Crack(kind, seed, icy);
            switch (kind)
            {
                case CrackKind.Fork: c.Fork(); break;
                case CrackKind.Lightning: c.Lightning(); break;
                case CrackKind.Star: c.Star(); break;
                case CrackKind.Heart: c.Heart(); break;
                default: c.Straight(); break;
            }
            c.Points.Sort((a, b) => a.At.CompareTo(b.At));
            if (icy)
                c.Frost();
            c.Rings();
            return c;
        }

        public static float Progress(float t)
        {
            const int jolts = 5;
            t = Math.Max(0f, Math.Min(1f, t));
            float s = t * jolts;
            int step = Math.Min(jolts - 1, (int)s);
            float f = s - step;
            float jerk = (step + 1f - (1f - f) * (1f - f) * (1f - f)) / jolts;
            return (jerk * 0.7f + t * 0.3f) * (1f + Tail);
        }

        private void Straight() =>
            Line(Jag(Near(W / 2, 10), H - 1, Near(W / 2, 14), 0, 4, 3), 3, 0f, 0.8f);

        private void Fork()
        {
            int x = Near(W / 2, 8), y = Near(H * 6 / 10, 12);
            Line(Jag(Near(W / 2, 8), H - 1, x, y, 4, 3), 3, 0f, 0.36f);
            Line(Jag(x, y, W / 2 - rnd.Next(26, 46), 0, 4, 3), 3, 0.36f, 0.8f);
            Line(Jag(x, y, W / 2 + rnd.Next(26, 46), 0, 4, 3), 3, 0.36f, 0.8f);
            int side = rnd.Next(2) == 0 ? -1 : 1, sy = H - rnd.Next(24, 44);
            Line(Jag(W / 2, sy, W / 2 + side * rnd.Next(20, 34), sy - rnd.Next(14, 26), 4, 2), 1, 0.18f, 0.36f);
        }

        private void Lightning()
        {
            int side = rnd.Next(2) == 0 ? -1 : 1;
            int x = W / 2 + side * rnd.Next(4, 14), y = H - 1;
            while (y > 0)
            {
                int down = y < 42 ? 0 : y - rnd.Next(22, 34);
                side = -side;
                int nx = W / 2 + side * rnd.Next(10, 28);
                float from = Depth(y), to = Depth(down);
                Line(Jag(x, y, nx, down, 5, 1), 3, from, to);
                if (down > 12)
                    Line(Jag(nx, down, nx + side * rnd.Next(9, 20), down - rnd.Next(8, 17), 4, 1), 1, to, Math.Min(0.8f, to + 0.12f));
                x = nx;
                y = down;
            }
        }

        private void Star()
        {
            int cx = Near(W / 2, 6), cy = Near(H * 55 / 100, 10);
            Line(Jag(Near(W / 2, 10), H - 1, cx, cy, 4, 3), 3, 0f, 0.4f);
            const int rays = 8;
            var angles = new double[rays];
            var lengths = new int[rays];
            for (int i = 0; i < rays; i++)
            {
                angles[i] = Math.PI * 2 * i / rays - Math.PI / 2 + (i == 0 ? 0 : (rnd.NextDouble() - 0.5) * 0.4);
                lengths[i] = i == 0 ? cy : i == rays / 2 ? 0 : rnd.Next(28, 48);
                if (lengths[i] > 0)
                    Line(Jag(cx, cy, cx + (int)(Math.Cos(angles[i]) * lengths[i]), cy + (int)(Math.Sin(angles[i]) * lengths[i]), 4, i == 0 ? 3 : 2), i == 0 ? 3 : 2, 0.4f, i == 0 ? 0.8f : 0.6f);
            }
            for (int ring = 0; ring < 2; ring++)
                for (int i = 0; i < rays; i++)
                {
                    if (rnd.Next(5) == 0)
                        continue;
                    double a = angles[i], b = angles[(i + 1) % rays];
                    int r = ring == 0 ? 12 : 23, q = r + rnd.Next(-2, 3);
                    float at = ring == 0 ? 0.52f : 0.62f;
                    Line(new List<CrackPoint> { Spot(cx + Math.Cos(a) * r, cy + Math.Sin(a) * r), Spot(cx + Math.Cos(b) * q, cy + Math.Sin(b) * q) }, 1, at, at + 0.08f);
                }
        }

        private void Heart()
        {
            const double size = 2.3;
            foreach (int side in new[] { -1, 1 })
            {
                var way = new List<CrackPoint>();
                for (int i = 0; i <= 26; i++)
                {
                    double t = Math.PI * i / 26, shake = i == 0 || i == 26 ? 0 : (rnd.NextDouble() - 0.5) * 2.4;
                    way.Add(Spot(W / 2 + side * (HeartX(t) * size + shake), H / 2 + HeartY(t) * size + shake));
                }
                Line(way, 3, 0f, 0.62f);
            }
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    double fx = (x + 0.5 - W / 2) / size, fy = (y + 0.5 - H / 2) / size;
                    if (Math.Abs(fx) > 17 || Math.Abs(fy) > 17 || !InHeart(fx, fy))
                        continue;
                    if (!InHeart(fx / 0.8, (fy - 0.4) / 0.8))
                    {
                        Px[y * W + x] = icy ? 0xFF0A121Cu : 0xFF060606u;
                        At[y * W + x] = 0.63f;
                        continue;
                    }
                    uint color = InHeart((fx + 1.1) / 0.72, (fy - 1.6) / 0.72) ? 0xFFE2405Au : 0xFFB3243Fu;
                    if (fx > -9.5 && fx < -5.5 && fy > 4.5 && fy < 7.5 || fx > -10.5 && fx < -8.5 && fy > 2.5 && fy < 5.5)
                        color = 0xFFFF9AA8u;
                    Px[y * W + x] = color;
                    At[y * W + x] = 0.66f + 0.2f * (float)Math.Min(1, Math.Sqrt(fx * fx + fy * fy) / 16);
                }
        }

        private static double HeartX(double t) => 16 * Math.Pow(Math.Sin(t), 3);

        private static double HeartY(double t) => 13 * Math.Cos(t) - 5 * Math.Cos(2 * t) - 2 * Math.Cos(3 * t) - Math.Cos(4 * t) + 2.5;

        private static readonly double[,] outline = Outline();

        private static double[,] Outline()
        {
            var points = new double[49, 2];
            for (int i = 0; i <= 48; i++)
            {
                points[i, 0] = HeartX(Math.PI * 2 * i / 48);
                points[i, 1] = HeartY(Math.PI * 2 * i / 48);
            }
            return points;
        }

        private static bool InHeart(double x, double y)
        {
            bool inside = false;
            double px = outline[0, 0], py = outline[0, 1];
            for (int i = 1; i <= 48; i++)
            {
                double qx = outline[i, 0], qy = outline[i, 1];
                if (py > y != qy > y && x < (qx - px) * (y - py) / (qy - py) + px)
                    inside = !inside;
                px = qx;
                py = qy;
            }
            return inside;
        }

        private int Near(int value, int spread) => value + rnd.Next(-spread, spread + 1);

        private static float Depth(int y) => (H - 1 - y) / (float)(H - 1) * 0.8f;

        private static CrackPoint Spot(double x, double y) => new CrackPoint { X = (int)Math.Round(x), Y = (int)Math.Round(y) };

        private List<CrackPoint> Jag(int x0, int y0, int x1, int y1, int step, int amp)
        {
            var way = new List<CrackPoint> { Spot(x0, y0) };
            double dx = x1 - x0, dy = y1 - y0, length = Math.Sqrt(dx * dx + dy * dy);
            int count = Math.Max(1, (int)(length / step));
            for (int i = 1; i < count; i++)
            {
                double off = rnd.Next(-amp, amp + 1), k = i / (double)count;
                way.Add(Spot(x0 + dx * k - dy / length * off, y0 + dy * k + dx / length * off));
            }
            way.Add(Spot(x1, y1));
            return way;
        }

        private void Line(List<CrackPoint> way, int size, float from, float to)
        {
            int total = 0, done = 0;
            for (int i = 1; i < way.Count; i++)
                total += Steps(way[i - 1], way[i]);
            for (int i = 1; i < way.Count; i++)
            {
                var a = way[i - 1];
                var b = way[i];
                int steps = Steps(a, b);
                int wide = size < 2 ? 1 : size - 1 + rnd.Next(0, 2);
                for (int s = 0; s <= steps; s++)
                {
                    float k = steps == 0 ? 0f : s / (float)steps;
                    int x = (int)Math.Round(a.X + (b.X - a.X) * k), y = (int)Math.Round(a.Y + (b.Y - a.Y) * k);
                    float at = from + (to - from) * (done + s) / Math.Max(1, total);
                    for (int i2 = 0; i2 < wide; i2++)
                        for (int j = 0; j < Math.Max(1, wide - 1); j++)
                            Mark(x + i2 - wide / 2, y + j, at);
                    if (x >= 0 && x < W && y >= 0 && y < H)
                        Points.Add(new CrackPoint { X = x, Y = y, At = at });
                }
                done += steps;
            }
        }

        private static int Steps(CrackPoint a, CrackPoint b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

        private void Mark(int x, int y, float at)
        {
            if (x >= 0 && x < W && y >= 0 && y < H)
                core[y * W + x] = Math.Min(core[y * W + x], at);
        }

        private void Frost()
        {
            for (int n = rnd.Next(3, 8); n < Points.Count; n += rnd.Next(6, 14))
            {
                var p = Points[n];
                int side = rnd.Next(2) == 0 ? -1 : 1, up = rnd.Next(2) == 0 ? -1 : 1, length = rnd.Next(6, 14);
                int x = p.X, y = p.Y;
                if (Kind == CrackKind.Heart)
                {
                    side = x < W / 2 ? -1 : 1;
                    up = y < H / 2 ? -1 : 1;
                }
                for (int i = 0; i < length; i++)
                {
                    float at = p.At + 0.05f + 0.012f * i;
                    Put(x, y, i < length * 2 / 3 ? 0xFFBFDDEFu : 0xC886B4D2u, at);
                    if (i > 3 && i < length - 2 && i % 3 == 2)
                    {
                        Put(x, y - up, 0xC886B4D2u, at + 0.012f);
                        Put(x, y - up * 2, 0x9086B4D2u, at + 0.024f);
                    }
                    x += side;
                    if (i % 2 == 1)
                        y += up;
                }
            }
        }

        private void Put(int x, int y, uint argb, float at)
        {
            if (x < 0 || x >= W || y < 0 || y >= H || Px[y * W + x] >> 24 == 255 && At[y * W + x] <= at)
                return;
            Px[y * W + x] = argb;
            At[y * W + x] = Math.Min(1f, at);
        }

        private void Rings()
        {
            var edge = Grow(core);
            if (icy)
                Lay(Grow(edge), 0xFF9CC4DEu, 0.03f);
            Lay(edge, icy ? 0xFFF2F5F8u : 0xFF464648u, 0.015f);
            Lay(core, icy ? 0xFF0A121Cu : 0xFF060606u, 0f);
        }

        private void Lay(float[] cells, uint argb, float wait)
        {
            for (int i = 0; i < cells.Length; i++)
                if (cells[i] < Never)
                {
                    Px[i] = argb;
                    At[i] = Math.Min(1f, cells[i] + wait);
                }
        }

        private static float[] Grow(float[] cells)
        {
            var grown = (float[])cells.Clone();
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float at = cells[y * W + x];
                    if (at >= Never)
                        continue;
                    if (x > 0) grown[y * W + x - 1] = Math.Min(grown[y * W + x - 1], at);
                    if (x < W - 1) grown[y * W + x + 1] = Math.Min(grown[y * W + x + 1], at);
                    if (y > 0) grown[(y - 1) * W + x] = Math.Min(grown[(y - 1) * W + x], at);
                    if (y < H - 1) grown[(y + 1) * W + x] = Math.Min(grown[(y + 1) * W + x], at);
                }
            return grown;
        }
    }
}
