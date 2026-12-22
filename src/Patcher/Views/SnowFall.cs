using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using DeSwitcher.Seasonal;

namespace DeSwitcher.Patcher.Views
{
    public sealed class SnowFall : FrameworkElement
    {
        private readonly Snow snow = new Snow(60, 3);
        private readonly Brush[] brushes = new Brush[6];
        private readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        private readonly Stopwatch watch = new Stopwatch();

        public SnowFall()
        {
            IsHitTestVisible = false;
            ClipToBounds = true;
            for (int i = 0; i < brushes.Length; i++)
            {
                brushes[i] = new SolidColorBrush(Color.FromArgb((byte)(40 + i * 21), 242, 245, 248));
                brushes[i].Freeze();
            }
            if (!Winter.IsNow)
            {
                Visibility = Visibility.Collapsed;
                return;
            }
            timer.Tick += (s, e) => Advance();
            Loaded += (s, e) =>
            {
                watch.Restart();
                if (SystemParameters.ClientAreaAnimation)
                    timer.Start();
                Advance();
            };
            Unloaded += (s, e) => timer.Stop();
        }

        private void Advance()
        {
            var window = Window.GetWindow(this);
            if (window != null && window.WindowState == WindowState.Minimized)
            {
                watch.Restart();
                return;
            }
            snow.Step((float)watch.Elapsed.TotalSeconds, (float)ActualWidth, (float)ActualHeight);
            watch.Restart();
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            foreach (var f in snow.Flakes)
                if (f.Size > 0f)
                    dc.DrawRectangle(brushes[Math.Min(brushes.Length - 1, (int)((f.Alpha - 0.16f) / 0.4f * brushes.Length))], null, new Rect(f.X, f.Y, f.Size, f.Size));
        }
    }

    public sealed class SnowCap : FrameworkElement
    {
        private const double Cell = 2;
        private static readonly Brush Snow = Solid(242, 245, 248), Shade = Solid(195, 207, 220);

        public int Seed { get; set; } = 5;

        public SnowCap()
        {
            IsHitTestVisible = false;
            SnapsToDevicePixels = true;
            Height = Winter.CapRows * Cell;
            VerticalAlignment = VerticalAlignment.Top;
            RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
            if (!Winter.IsNow)
                Visibility = Visibility.Collapsed;
        }

        private static Brush Solid(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        protected override void OnRender(DrawingContext dc)
        {
            int cells = (int)(ActualWidth / Cell);
            if (cells < 4)
                return;
            var grid = Winter.Cap(cells, Seed);
            for (int y = 0; y < Winter.CapRows; y++)
                for (int x = 0; x < cells;)
                {
                    byte kind = grid[x, y];
                    int start = x;
                    while (x < cells && grid[x, y] == kind)
                        x++;
                    if (kind != 0)
                        dc.DrawRectangle(kind == 1 ? Snow : Shade, null, new Rect(start * Cell, y * Cell, (x - start) * Cell, Cell));
                }
        }
    }
}
