using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Media;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace DeSwitcher.Patcher.Views
{
    public sealed class Ink : FrameworkElement
    {
        public Ink()
        {
            UseLayoutRounding = true;
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
        }

        private static readonly Typeface Normal = new Typeface(new FontFamily("Arial"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        private static readonly Typeface Leaning = new Typeface(new FontFamily("Arial"), FontStyles.Italic, FontWeights.Normal, FontStretches.Normal);
        private static readonly Typeface Heavy = new Typeface(new FontFamily("Arial"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

        private static DependencyProperty Make(string name, Type type, object value) => DependencyProperty.Register(name, type, typeof(Ink),
            new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty TextProperty = Make("Text", typeof(string), "");
        public static readonly DependencyProperty SizeProperty = Make("Size", typeof(double), 14.0);
        public static readonly DependencyProperty BoldProperty = Make("Bold", typeof(bool), false);
        public static readonly DependencyProperty ItalicProperty = Make("Italic", typeof(bool), false);
        public static readonly DependencyProperty LinesProperty = Make("Lines", typeof(int), 1);
        public static readonly DependencyProperty AlignProperty = Make("Align", typeof(TextAlignment), TextAlignment.Left);
        public static readonly DependencyProperty FillProperty = Make("Fill", typeof(Brush), Brushes.White);

        public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
        public double Size { get => (double)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
        public bool Bold { get => (bool)GetValue(BoldProperty); set => SetValue(BoldProperty, value); }
        public bool Italic { get => (bool)GetValue(ItalicProperty); set => SetValue(ItalicProperty, value); }
        public int Lines { get => (int)GetValue(LinesProperty); set => SetValue(LinesProperty, value); }
        public TextAlignment Align { get => (TextAlignment)GetValue(AlignProperty); set => SetValue(AlignProperty, value); }
        public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }

        private FormattedText Lay(double width, Brush brush)
        {
            var text = new FormattedText(Text ?? "", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Bold ? Heavy : Italic ? Leaning : Normal, Size, brush, null, TextFormattingMode.Display, VisualTreeHelper.GetDpi(this).PixelsPerDip)
            {
                TextAlignment = Align,
                Trimming = TextTrimming.CharacterEllipsis,
                MaxLineCount = Math.Max(1, Lines)
            };
            if (!double.IsInfinity(width) && width > 0)
                text.MaxTextWidth = width;
            return text;
        }

        protected override Size MeasureOverride(Size available)
        {
            var text = Lay(available.Width, Fill);
            double width = Math.Ceiling(text.WidthIncludingTrailingWhitespace + 3);
            return new Size(double.IsInfinity(available.Width) ? width : Math.Min(width, available.Width), Math.Ceiling(text.Height) + 1);
        }

        protected override Size ArrangeOverride(Size final) => final;

        protected override void OnRender(DrawingContext dc)
        {
            if (string.IsNullOrEmpty(Text) || ActualWidth <= 0)
                return;
            double pixel = 1 / VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var dark = Lay(ActualWidth, Brushes.Black);
            foreach (var at in Around)
                dc.DrawText(dark, new Point(at.X * pixel, at.Y * pixel));
            dc.DrawText(Lay(ActualWidth, !Bold && Fill is SolidColorBrush own && own.Color == Colors.White ? Soft : Fill), new Point(0, 0));
        }

        private static readonly Brush Soft = Shade(0xE2);

        private static Brush Shade(byte level)
        {
            var brush = new SolidColorBrush(Color.FromRgb(level, level, level));
            brush.Freeze();
            return brush;
        }

        private static readonly Point[] Around =
        {
            new Point(-1, 0), new Point(1, 0), new Point(0, -1), new Point(0, 1),
            new Point(-1, -1), new Point(1, -1), new Point(-1, 1), new Point(1, 1), new Point(1, 2)
        };
    }

    public sealed class Dots : FrameworkElement
    {
        private static readonly Dictionary<char, string[]> Shapes = new Dictionary<char, string[]>
        {
            ['0'] = Rows(".###.", "#...#", "#..##", "#.#.#", "##..#", "#...#", ".###."),
            ['1'] = Rows("..#..", ".##..", "..#..", "..#..", "..#..", "..#..", ".###."),
            ['2'] = Rows(".###.", "#...#", "....#", "..##.", ".#...", "#....", "#####"),
            ['3'] = Rows(".###.", "#...#", "....#", "..##.", "....#", "#...#", ".###."),
            ['4'] = Rows("...#.", "..##.", ".#.#.", "#..#.", "#####", "...#.", "...#."),
            ['5'] = Rows("#####", "#....", "####.", "....#", "....#", "#...#", ".###."),
            ['6'] = Rows("..##.", ".#...", "#....", "####.", "#...#", "#...#", ".###."),
            ['7'] = Rows("#####", "....#", "...#.", "..#..", ".#...", ".#...", ".#..."),
            ['8'] = Rows(".###.", "#...#", "#...#", ".###.", "#...#", "#...#", ".###."),
            ['9'] = Rows(".###.", "#...#", "#...#", ".####", "....#", "...#.", ".##.."),
            ['.'] = Rows(".....", ".....", ".....", ".....", ".....", ".##..", ".##.."),
            ['A'] = Rows(".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#"),
            ['C'] = Rows(".###.", "#...#", "#....", "#....", "#....", "#...#", ".###."),
            ['D'] = Rows("####.", "#...#", "#...#", "#...#", "#...#", "#...#", "####."),
            ['E'] = Rows("#####", "#....", "#....", "####.", "#....", "#....", "#####"),
            ['G'] = Rows(".###.", "#...#", "#....", "#.###", "#...#", "#...#", ".###."),
            ['I'] = Rows(".###.", "..#..", "..#..", "..#..", "..#..", "..#..", ".###."),
            ['F'] = Rows("#####", "#....", "#....", "####.", "#....", "#....", "#...."),
            ['J'] = Rows("..###", "...#.", "...#.", "...#.", "...#.", "#..#.", ".##.."),
            ['K'] = Rows("#...#", "#..#.", "#.#..", "##...", "#.#..", "#..#.", "#...#"),
            ['M'] = Rows("#...#", "##.##", "#.#.#", "#.#.#", "#...#", "#...#", "#...#"),
            ['Q'] = Rows(".###.", "#...#", "#...#", "#...#", "#.#.#", "#..#.", ".##.#"),
            ['X'] = Rows("#...#", "#...#", ".#.#.", "..#..", ".#.#.", "#...#", "#...#"),
            ['Y'] = Rows("#...#", "#...#", ".#.#.", "..#..", "..#..", "..#..", "..#.."),
            ['Z'] = Rows("#####", "....#", "...#.", "..#..", ".#...", "#....", "#####"),
            ['Б'] = Rows("#####", "#....", "#....", "####.", "#...#", "#...#", "####."),
            ['Г'] = Rows("#####", "#....", "#....", "#....", "#....", "#....", "#...."),
            ['Ж'] = Rows("#.#.#", "#.#.#", ".###.", "..#..", ".###.", "#.#.#", "#.#.#"),
            ['М'] = Rows("#...#", "##.##", "#.#.#", "#.#.#", "#...#", "#...#", "#...#"),
            ['У'] = Rows("#...#", "#...#", "#...#", ".####", "....#", "#...#", ".###."),
            ['Ф'] = Rows("..#..", ".###.", "#.#.#", "#.#.#", "#.#.#", ".###.", "..#.."),
            ['Х'] = Rows("#...#", "#...#", ".#.#.", "..#..", ".#.#.", "#...#", "#...#"),
            ['Ц'] = Rows("#..#.", "#..#.", "#..#.", "#..#.", "#..#.", "#####", "....#"),
            ['Щ'] = Rows("#.#.#", "#.#.#", "#.#.#", "#.#.#", "#.#.#", "#####", "....#"),
            ['Ъ'] = Rows("##...", ".#...", ".#...", ".###.", ".#..#", ".#..#", ".###."),
            ['Э'] = Rows(".###.", "#...#", "....#", "..###", "....#", "#...#", ".###."),
            ['Я'] = Rows(".####", "#...#", "#...#", ".####", "..#.#", ".#..#", "#...#"),
            ['L'] = Rows("#....", "#....", "#....", "#....", "#....", "#....", "#####"),
            ['N'] = Rows("#...#", "##..#", "##..#", "#.#.#", "#..##", "#..##", "#...#"),
            ['P'] = Rows("####.", "#...#", "#...#", "####.", "#....", "#....", "#...."),
            ['R'] = Rows("####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#"),
            ['S'] = Rows(".###.", "#...#", "#....", ".###.", "....#", "#...#", ".###."),
            ['T'] = Rows("#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.."),
            ['U'] = Rows("#...#", "#...#", "#...#", "#...#", "#...#", "#...#", ".###."),
            ['V'] = Rows("#...#", "#...#", "#...#", "#...#", "#...#", ".#.#.", "..#.."),
            ['W'] = Rows("#...#", "#...#", "#...#", "#.#.#", "#.#.#", "##.##", "#...#"),
            ['Д'] = Rows("..##.", ".#.#.", ".#.#.", ".#.#.", ".#.#.", "#####", "#...#"),
            ['З'] = Rows(".###.", "#...#", "....#", "..##.", "....#", "#...#", ".###."),
            ['И'] = Rows("#...#", "#..##", "#..##", "#.#.#", "##..#", "##..#", "#...#"),
            ['Й'] = Rows("#.#.#", "#...#", "#..##", "#.#.#", "##..#", "#...#", "#...#"),
            ['К'] = Rows("#...#", "#..#.", "#.#..", "##...", "#.#..", "#..#.", "#...#"),
            ['Л'] = Rows("..###", ".#..#", ".#..#", ".#..#", ".#..#", ".#..#", "#...#"),
            ['П'] = Rows("#####", "#...#", "#...#", "#...#", "#...#", "#...#", "#...#"),
            ['Ч'] = Rows("#...#", "#...#", "#...#", ".####", "....#", "....#", "....#"),
            ['Ш'] = Rows("#...#", "#...#", "#.#.#", "#.#.#", "#.#.#", "#.#.#", "#####"),
            ['Ё'] = Rows(".#.#.", ".....", "#####", "#....", "####.", "#....", "#####"),
            ['Ы'] = Rows("#...#", "#...#", "#...#", "##..#", "#.#.#", "#.#.#", "##..#"),
            ['Ь'] = Rows("#....", "#....", "#....", "####.", "#...#", "#...#", "####."),
            ['Ю'] = Rows("#..#.", "#.#.#", "#.#.#", "###.#", "#.#.#", "#.#.#", "#..#.")
        };

        private const string Twins = "АAВBЕEНHОOРPСCТT";

        private static string[] Rows(params string[] rows) => rows;

        static Dots()
        {
            Shapes['B'] = Rows("####.", "#...#", "#...#", "####.", "#...#", "#...#", "####.");
            Shapes['H'] = Rows("#...#", "#...#", "#...#", "#####", "#...#", "#...#", "#...#");
            Shapes['O'] = Rows(".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###.");
            for (int i = 0; i < Twins.Length; i += 2)
                Shapes[Twins[i]] = Shapes[Twins[i + 1]];
        }

        public static readonly DependencyProperty TextProperty = DependencyProperty.Register("Text", typeof(string), typeof(Dots),
            new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

        public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
        public double Cell { get; set; } = 2;
        public Brush Fill { get; set; } = Brushes.White;

        protected override Size MeasureOverride(Size available) => new Size(Math.Max(0, ((Text ?? "").Length * 6 - 1) * Cell), 7 * Cell);

        protected override void OnRender(DrawingContext dc)
        {
            var shape = new StreamGeometry { FillRule = FillRule.Nonzero };
            using (var draw = shape.Open())
                for (int i = 0; i < (Text ?? "").Length; i++)
                    if (Shapes.TryGetValue(Text[i], out var rows))
                        Letter(draw, rows, i * 6 * Cell);
            shape.Freeze();
            dc.DrawGeometry(Fill, null, shape);
        }

        private void Letter(StreamGeometryContext draw, string[] rows, double left)
        {
            bool On(int x, int y) => x >= 0 && x < 5 && y >= 0 && y < 7 && rows[y][x] == '#';
            for (int y = 0; y < 7; y++)
                for (int x = 0; x < 5; x++)
                {
                    if (!On(x, y))
                        continue;
                    Area(draw, left, x, y, x + 1, y, x + 1, y + 1, x, y + 1);
                    if (On(x + 1, y + 1) && !On(x + 1, y) && !On(x, y + 1))
                    {
                        Area(draw, left, x + 1, y + 0.5, x + 1.5, y + 1, x + 1, y + 1);
                        Area(draw, left, x + 0.5, y + 1, x + 1, y + 1, x + 1, y + 1.5);
                    }
                    if (On(x - 1, y + 1) && !On(x - 1, y) && !On(x, y + 1))
                    {
                        Area(draw, left, x, y + 0.5, x, y + 1, x - 0.5, y + 1);
                        Area(draw, left, x, y + 1, x + 0.5, y + 1, x, y + 1.5);
                    }
                }
        }

        private void Area(StreamGeometryContext draw, double left, params double[] at)
        {
            draw.BeginFigure(new Point(left + at[0] * Cell, at[1] * Cell), true, true);
            for (int i = 2; i < at.Length; i += 2)
                draw.LineTo(new Point(left + at[i] * Cell, at[i + 1] * Cell), false, false);
        }
    }

    public sealed class Mark : FrameworkElement
    {
        public static readonly DependencyProperty FillProperty = DependencyProperty.Register("Fill", typeof(Brush), typeof(Mark),
            new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

        public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }
        public bool Line { get; set; }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (Line)
            {
                dc.DrawRectangle(Brushes.Black, null, new Rect(0, h / 2 - 3, w, 6));
                dc.DrawRectangle(Fill, null, new Rect(1, h / 2 - 2, w - 2, 4));
                return;
            }
            foreach (var pen in new[] { new Pen(Brushes.Black, 5.2), new Pen(Fill, 3) })
            {
                double cut = pen.Thickness > 4 ? 1.4 : 2.2;
                dc.DrawLine(pen, new Point(cut, cut), new Point(w - cut, h - cut));
                dc.DrawLine(pen, new Point(w - cut, cut), new Point(cut, h - cut));
            }
        }
    }

    public sealed class Wall : FrameworkElement
    {
        private const double Tile = 1004;
        private static readonly Brush Plain = new SolidColorBrush(Color.FromRgb(0x23, 0x24, 0x28));

        private ImageBrush tiles;
        private Dust dust;

        public void Follow(string game)
        {
            tiles = null;
            if (game != null && !Simple(game))
                tiles = Load(Path.Combine(game, "deSwitcher", "Look", "panels.png"));
            InvalidateVisual();
            if (tiles == null || !SystemParameters.ClientAreaAnimation)
                return;
            var climb = new DoubleAnimation(0, -Tile, TimeSpan.FromSeconds(150)) { RepeatBehavior = RepeatBehavior.Forever };
            var move = new TranslateTransform();
            tiles.Transform = move;
            move.BeginAnimation(TranslateTransform.YProperty, climb);
        }

        private static bool Simple(string game)
        {
            try
            {
                string text = File.ReadAllText(Path.Combine(game, "config.json"));
                return System.Text.RegularExpressions.Regex.IsMatch(text, "\"SimplifiedBackground\"\\s*:\\s*true", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return true;
            }
        }

        private static ImageBrush Load(string file)
        {
            var image = Picture.Load(file, 0);
            return image == null ? null : new ImageBrush(image) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, Tile, Tile) };
        }

        protected override void OnRender(DrawingContext dc)
        {
            var area = new Rect(0, 0, ActualWidth, ActualHeight);
            dc.DrawRectangle(Plain, null, area);
            if (tiles != null)
                dc.DrawRectangle(tiles, null, area);
            if (dust == null && ActualWidth >= 1)
                dust = new Dust(this);
            if (dust != null)
                dc.DrawImage(dust.Image, new Rect(0, 0, dust.Image.PixelWidth, dust.Image.PixelHeight));
        }
    }

    public sealed class Dust
    {
        private const double Life = 4, Fade = 0.8, Glow = 62;
        private const int Waves = 5, Cell = 32, Parts = 16;

        private readonly Random random = new Random();
        private readonly int width, height;
        private readonly int[] pixels;
        private readonly double[] x, y, age;
        private readonly double[] waveX = new double[Waves], waveY = new double[Waves], shift = new double[Waves], pace = new double[Waves];
        private readonly FrameworkElement owner;
        private readonly int across, down;
        private readonly double[] flowX, flowY;
        private readonly double[] soft = new double[Parts * 4];
        private TimeSpan last;

        public WriteableBitmap Image { get; }

        public Dust(FrameworkElement owner)
        {
            this.owner = owner;
            width = (int)owner.ActualWidth;
            height = (int)owner.ActualHeight;
            pixels = new int[width * height];
            Image = new WriteableBitmap(width, height, 96, 96, PixelFormats.Pbgra32, null);
            int count = (int)(width * (double)height * 0.0026);
            x = new double[count];
            y = new double[count];
            age = new double[count];
            for (int i = 0; i < count; i++)
            {
                Place(i);
                age[i] = random.NextDouble() * Life;
            }
            for (int i = 0; i < Waves; i++)
            {
                double turn = random.NextDouble() * Math.PI * 2, size = Math.PI * 2 / (230 + random.NextDouble() * 260);
                waveX[i] = Math.Cos(turn) * size;
                waveY[i] = Math.Sin(turn) * size;
                shift[i] = random.NextDouble() * Math.PI * 2;
                pace[i] = 0.4 + random.NextDouble() * 0.7;
            }
            across = width / Cell + 2;
            down = height / Cell + 2;
            flowX = new double[across * down];
            flowY = new double[across * down];
            for (int part = 0; part < Parts; part++)
                for (int i = 0; i < 4; i++)
                {
                    double away = i - 0.5 - (part + 0.5) / Parts;
                    soft[part * 4 + i] = Math.Exp(-away * away * 1.3);
                }
            Draw();
            if (SystemParameters.ClientAreaAnimation)
                CompositionTarget.Rendering += Tick;
        }

        private void Place(int i)
        {
            x[i] = random.NextDouble() * width;
            y[i] = random.NextDouble() * height;
            age[i] = 0;
        }

        private void Tick(object sender, EventArgs e)
        {
            var now = ((RenderingEventArgs)e).RenderingTime;
            double passed = (now - last).TotalSeconds;
            if (passed <= 0)
                return;
            last = now;
            var window = Window.GetWindow(owner);
            if (window == null || window.WindowState == WindowState.Minimized)
                return;
            Flow(now.TotalSeconds);
            Move(Math.Min(passed, 0.1));
            Draw();
        }

        private void Flow(double now)
        {
            Array.Clear(flowX, 0, flowX.Length);
            Array.Clear(flowY, 0, flowY.Length);
            for (int w = 0; w < Waves; w++)
            {
                double size = Math.Sqrt(waveX[w] * waveX[w] + waveY[w] * waveY[w]), phase = shift[w] + now * pace[w];
                double right = 57 * waveY[w] / size, up = 57 * waveX[w] / size;
                for (int cy = 0; cy < down; cy++)
                    for (int cx = 0; cx < across; cx++)
                    {
                        double push = Math.Cos(cx * Cell * waveX[w] + cy * Cell * waveY[w] + phase);
                        flowX[cy * across + cx] += push * right;
                        flowY[cy * across + cx] -= push * up;
                    }
            }
        }

        private void Move(double passed)
        {
            for (int i = 0; i < x.Length; i++)
            {
                age[i] += passed;
                if (age[i] >= Life)
                    Place(i);
                double cx = Math.Max(0, Math.Min(across - 1.001, x[i] / Cell)), cy = Math.Max(0, Math.Min(down - 1.001, y[i] / Cell));
                int at = (int)cy * across + (int)cx;
                double fx = cx - (int)cx, fy = cy - (int)cy;
                double a = (1 - fx) * (1 - fy), b = fx * (1 - fy), c = (1 - fx) * fy, d = fx * fy;
                x[i] += (flowX[at] * a + flowX[at + 1] * b + flowX[at + across] * c + flowX[at + across + 1] * d) * passed;
                y[i] += (flowY[at] * a + flowY[at + 1] * b + flowY[at + across] * c + flowY[at + across + 1] * d) * passed;
            }
        }

        private void Draw()
        {
            Array.Clear(pixels, 0, pixels.Length);
            for (int i = 0; i < x.Length; i++)
            {
                double bright = Glow * Math.Min(1, Math.Min(age[i], Life - age[i]) / Fade);
                int left = (int)Math.Floor(x[i]), top = (int)Math.Floor(y[i]);
                int partX = (int)((x[i] - left) * Parts) * 4, partY = (int)((y[i] - top) * Parts) * 4;
                for (int py = 0; py < 4; py++)
                {
                    int row = top - 1 + py;
                    if (row < 0 || row >= height)
                        continue;
                    double line = bright * soft[partY + py];
                    for (int px = 0; px < 4; px++)
                    {
                        int column = left - 1 + px;
                        if (column < 0 || column >= width)
                            continue;
                        int light = Math.Min(255, (pixels[row * width + column] & 255) + (int)(line * soft[partX + px]));
                        pixels[row * width + column] = light << 24 | light << 16 | light << 8 | light;
                    }
                }
            }
            Image.WritePixels(new Int32Rect(0, 0, width, height), pixels, width * 4, 0);
        }
    }

    public static class Picture
    {
        private const long Largest = 20 * 1024 * 1024;

        public static BitmapSource Load(string file, int width)
        {
            try
            {
                var info = file == null ? null : new FileInfo(file);
                if (info == null || !info.Exists || info.Length > Largest)
                    return null;
                var image = new BitmapImage();
                using (var stream = new MemoryStream(File.ReadAllBytes(file)))
                {
                    image.BeginInit();
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                    if (width > 0)
                        image.DecodePixelWidth = width;
                    image.StreamSource = stream;
                    image.EndInit();
                }
                image.Freeze();
                return image;
            }
            catch (Exception e) when (!(e is OutOfMemoryException))
            {
                return null;
            }
        }
    }

    public static class Sounds
    {
        private static readonly Dictionary<string, SoundPlayer> players = new Dictionary<string, SoundPlayer>();
        private static readonly string OffFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "deSwitcher", "sounds-off.txt");
        private static bool hooked;

        public static bool On
        {
            get => !File.Exists(OffFile);
            set
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(OffFile));
                    if (value)
                        File.Delete(OffFile);
                    else
                        File.WriteAllText(OffFile, "");
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                }
            }
        }

        public static void Follow(string game)
        {
            if (!hooked)
                EventManager.RegisterClassHandler(typeof(ButtonBase), ButtonBase.ClickEvent, new RoutedEventHandler((s, e) => Play("click")), true);
            hooked = true;
            players.Clear();
            if (game == null)
                return;
            foreach (string name in new[] { "click", "up", "down", "warning" })
            {
                try
                {
                    string file = Path.Combine(game, "deSwitcher", "Look", name + ".wav");
                    if (!File.Exists(file))
                        continue;
                    var player = new SoundPlayer(new MemoryStream(File.ReadAllBytes(file)));
                    player.Load();
                    players[name] = player;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException)
                {
                }
            }
        }

        public static void Play(string name)
        {
            if (!On || !players.TryGetValue(name, out var player))
                return;
            try
            {
                player.Play();
            }
            catch (InvalidOperationException)
            {
            }
        }
    }
}
