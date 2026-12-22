using System;

namespace DeSwitcher.Seasonal
{
    internal static class Winter
    {
        public const int Edge = 5;
        public const int CapRows = 9;

        public static bool IsNow => IsOn(DateTime.Now);

        public static bool IsOn(DateTime day) => day.Month == 12 || day.Month <= 2;

        public static byte[,] Cap(int cells, int seed)
        {
            cells = Math.Max(1, cells);
            var grid = new byte[cells, CapRows];
            var up = new int[cells];
            var down = new int[cells];
            for (int x = 0; x < cells; x++)
                up[x] = 2;
            var rnd = new Random(seed);
            for (int x = rnd.Next(0, 8); x < cells; x += rnd.Next(9, 26))
                Mound(up, x, rnd.Next(7, 17), rnd.Next(3, Edge + 1));
            for (int x = rnd.Next(4, 14); x < cells; x += rnd.Next(12, 30))
                Mound(down, x, rnd.Next(4, 9), rnd.Next(1, CapRows - Edge + 1));
            for (int x = 0; x < cells; x++)
            {
                int side = Math.Min(x, cells - 1 - x);
                int top = Edge - Math.Min(up[x], 1 + side), bottom = Edge + Math.Min(down[x], side / 2);
                for (int y = top; y < bottom; y++)
                    grid[x, y] = 1;
                grid[x, bottom - 1] = 2;
            }
            return grid;
        }

        private static void Mound(int[] line, int start, int length, int height)
        {
            for (int i = 0; i < length && start + i < line.Length; i++)
            {
                double p = (i + 0.5) / length * 2 - 1;
                line[start + i] = Math.Max(line[start + i], (int)Math.Round(height * Math.Sqrt(1 - p * p)));
            }
        }
    }

    internal struct Flake
    {
        public float X, Y, Size, Alpha;
        public float Speed, Sway, Phase;
    }

    internal sealed class Snow
    {
        private readonly Random rnd;
        private float width, height, time;

        public readonly Flake[] Flakes;

        public Snow(int count, int seed)
        {
            rnd = new Random(seed);
            Flakes = new Flake[count];
        }

        public void Step(float dt, float w, float h)
        {
            if (w <= 0f || h <= 0f)
                return;
            bool resized = Math.Abs(w - width) > 1f || Math.Abs(h - height) > 1f;
            width = w;
            height = h;
            dt = Math.Max(0f, Math.Min(dt, 0.1f));
            time += dt;
            for (int i = 0; i < Flakes.Length; i++)
            {
                if (resized)
                    Flakes[i] = New((float)rnd.NextDouble() * h);
                var f = Flakes[i];
                f.Y += f.Speed * dt;
                f.X += (float)Math.Sin(time * 0.8f + f.Phase) * f.Sway * dt;
                if (f.Y > h || f.X < -f.Size || f.X > w)
                    f = New(-f.Size);
                Flakes[i] = f;
            }
        }

        private Flake New(float y)
        {
            float depth = (float)rnd.NextDouble();
            return new Flake
            {
                X = (float)rnd.NextDouble() * width,
                Y = y,
                Size = depth > 0.85f ? 4f : depth > 0.5f ? 3f : 2f,
                Alpha = 0.16f + depth * 0.4f,
                Speed = 12f + depth * 24f,
                Sway = 4f + (float)rnd.NextDouble() * 8f,
                Phase = (float)rnd.NextDouble() * 6.28f
            };
        }
    }
}
