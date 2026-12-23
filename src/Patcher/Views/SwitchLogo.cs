using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DeSwitcher.Patcher.Views
{
    public sealed class SwitchLogo : FrameworkElement
    {
        private static readonly string[] Frame =
        {
            ".############.",
            "##..........##",
            "#............#",
            "#............#",
            "#............#",
            "#............#",
            "##..........##",
            ".############."
        };
        private static readonly string[] Knob = { ".#####", "######", "######", ".#####" };
        private static readonly Color Off = Colors.White, On = Color.FromRgb(241, 184, 75);

        public static readonly DependencyProperty PositionProperty = DependencyProperty.Register(
            "Position", typeof(double), typeof(SwitchLogo), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public double Position
        {
            get => (double)GetValue(PositionProperty);
            set => SetValue(PositionProperty, value);
        }

        private double cell;

        public double Cell
        {
            get => cell;
            set
            {
                cell = value;
                Width = 14 * value;
                Height = 8 * value;
            }
        }

        public SwitchLogo()
        {
            Cell = 9;
            SnapsToDevicePixels = true;
            RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
        }

        public void Turn(bool on)
        {
            var move = new DoubleAnimation(on ? 1 : 0, TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 160 : 0));
            BeginAnimation(PositionProperty, move);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double k = Position;
            var brush = new SolidColorBrush(Color.FromRgb(Mix(Off.R, On.R, k), Mix(Off.G, On.G, k), Mix(Off.B, On.B, k)));
            brush.Freeze();
            Paint(dc, brush, Frame, 0, 0, false);
            Paint(dc, brush, Knob, Math.Round((1 + 6 * k) * 4) / 4, 2, k < 0.5);
        }

        private static byte Mix(byte a, byte b, double k) => (byte)Math.Round(a + (b - a) * k);

        private void Paint(DrawingContext dc, Brush brush, string[] rows, double left, int top, bool mirrored)
        {
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < rows[y].Length; x++)
                    if (rows[y][mirrored ? rows[y].Length - 1 - x : x] == '#')
                        dc.DrawRectangle(brush, null, new Rect((left + x) * Cell, (top + y) * Cell, Cell, Cell));
        }
    }
}
