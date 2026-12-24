using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DeSwitcher.Core;
using DeSwitcher.Patcher.Logic;

namespace DeSwitcher.Patcher.Views
{
    public class CardList : Grid
    {
        protected readonly StackPanel Cards = new StackPanel { Margin = new Thickness(0, 0, 3, 0) };
        protected readonly ScrollViewer Scroll;
        private readonly Ink empty;

        public CardList(string nothing)
        {
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition());
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(47) });
            Scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Visible, Content = Cards, Focusable = false };
            SetRow(Scroll, 1);
            Children.Add(Scroll);
            empty = new Ink { Size = 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.6 };
            SetRow(empty, 1);
            Children.Add(empty);
            Nothing(nothing);
            var foot = Banner();
            SetRow(foot, 2);
            Children.Add(foot);
        }

        protected void Nothing(string text)
        {
            empty.Text = text ?? "";
        }

        public void Add(FrameworkElement card)
        {
            card.Margin = new Thickness(0, Cards.Children.Count == 0 ? 0 : 9, 0, 0);
            Cards.Children.Add(card);
        }

        private static Border Banner()
        {
            var text = new Ink { Text = Loc.T("banner"), Size = 13, VerticalAlignment = VerticalAlignment.Center };
            var box = new Border { Background = (Brush)Application.Current.FindResource("Panel"), Padding = new Thickness(13, 0, 13, 0), Margin = new Thickness(0, 9, 0, 0), Cursor = Cursors.Hand, Child = text };
            Card.Glow(box);
            box.MouseLeftButtonUp += (s, e) =>
            {
                try
                {
                    System.Diagnostics.Process.Start("https://deswitchstudio.com");
                }
                catch (System.ComponentModel.Win32Exception)
                {
                }
            };
            return box;
        }
    }

    public sealed class ModsView : CardList
    {
        public event Action<List<ModScan>, bool> Turn;
        public event Action<List<ModScan>> Decide;
        public static bool Checking;

        private readonly List<ModScan> scans;
        private readonly Dictionary<ModScan, Card> cards = new Dictionary<ModScan, Card>();
        private readonly TextBox filter;
        private readonly Button held;

        public ModsView(List<ModScan> scans) : base(scans.Count == 0 ? Loc.T("scan.none") : null)
        {
            this.scans = scans;
            var row = new Grid { Height = 36, Margin = new Thickness(0, 0, 0, 9) };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < 3; i++)
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var box = new Grid { Background = (Brush)Application.Current.FindResource("Panel") };
            var hint = new TextBlock { Text = Loc.T("search"), FontSize = 17, FontWeight = FontWeights.Bold, Opacity = 0.16, Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            filter = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = Brushes.White,
                CaretBrush = Brushes.White,
                FontFamily = new FontFamily("Arial"),
                FontSize = 17,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(9, 0, 40, 0),
                VerticalContentAlignment = VerticalAlignment.Center,
                FocusVisualStyle = null
            };
            var clear = new Button { Style = (Style)Application.Current.FindResource("Chrome"), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 4, 0) };
            clear.Click += (s, e) => filter.Text = "";
            filter.TextChanged += (s, e) =>
            {
                hint.Visibility = filter.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
                Filter();
                Scroll.ScrollToTop();
            };
            box.Children.Add(hint);
            box.Children.Add(filter);
            box.Children.Add(clear);
            row.Children.Add(box);
            held = Tool("", 1, () => Decide?.Invoke(scans.Where(Stopped).ToList()));
            row.Children.Add(held);
            row.Children.Add(All(Loc.T("on.all"), 2, true));
            row.Children.Add(All(Loc.T("off.all"), 3, false));
            Children.Add(row);

            foreach (var scan in scans.OrderBy(s => s.Info.Name ?? "", StringComparer.CurrentCultureIgnoreCase))
            {
                var card = Card.Of(scan, () => Turn?.Invoke(new List<ModScan> { scan }, !scan.Info.Active), () => Decide?.Invoke(new List<ModScan> { scan }));
                cards[scan] = card;
                Add(card);
            }
            Count();
        }

        private void Count()
        {
            int stopped = scans.Count(Stopped);
            held.Content = Loc.T("held") + stopped;
            held.Visibility = stopped > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        public static bool Stopped(ModScan scan) =>
            scan.Verdict != null && (scan.Verdict.Status == ModStatus.Dangerous || scan.Verdict.Status == ModStatus.Blocked || scan.Verdict.Status == ModStatus.Tampered);

        private Button All(string text, int column, bool on) =>
            Tool(text, column, () => Turn?.Invoke(scans.Where(x => !Stopped(x) && x.Info.Active != on).ToList(), on));

        private static Button Tool(string text, int column, Action act)
        {
            var b = new Button { Content = text, Style = (Style)Application.Current.FindResource("Box"), FontSize = 13, Margin = new Thickness(9, 0, 0, 0) };
            b.Click += (s, e) => act();
            SetColumn(b, column);
            return b;
        }

        public void Refresh()
        {
            foreach (var card in cards.Values)
                card.Show();
            Count();
        }

        private void Filter()
        {
            string want = filter.Text.Trim();
            bool first = true;
            foreach (var pair in cards)
            {
                var info = pair.Key.Info;
                bool fits = want.Length == 0 || Has(info.Name, want) || Has(info.Author, want) || Has(info.Description, want);
                pair.Value.Visibility = fits ? Visibility.Visible : Visibility.Collapsed;
                if (!fits)
                    continue;
                pair.Value.Margin = new Thickness(0, first ? 0 : 9, 0, 0);
                first = false;
            }
            Nothing(scans.Count == 0 ? Loc.T("scan.none") : first ? Loc.T("search.none") : null);
        }

        private static bool Has(string text, string want) => text != null && text.IndexOf(want, StringComparison.CurrentCultureIgnoreCase) >= 0;
    }

    public sealed class Card : Border
    {
        private ModScan scan;
        private readonly Grid body = new Grid { Height = 122 };
        private readonly StackPanel words = new StackPanel { Margin = new Thickness(126, 9, 124, 0) };
        private readonly Image picture = new Image { Width = 104, Height = 104, Margin = new Thickness(9), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Stretch = Stretch.Uniform };
        private readonly StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 6, 6) };
        private readonly Dots state = new Dots { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        private readonly Border label;
        private Button toggle, decide;
        private Ink source;

        private Card()
        {
            Background = Look("Panel");
            Glow(this);
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            label = new Border { Background = Brushes.Black, Height = 30, MinWidth = 104, Padding = new Thickness(11, 0, 11, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = state };
            body.Children.Add(picture);
            body.Children.Add(words);
            body.Children.Add(label);
            body.Children.Add(buttons);
            Child = body;
        }

        private static Brush Look(string key) => (Brush)Application.Current.FindResource(key);

        public static void Glow(Border box)
        {
            box.MouseEnter += (s, e) => box.Background = Look("PanelOver");
            box.MouseLeave += (s, e) => box.Background = Look("Panel");
        }

        public static Card Of(ModScan scan, Action turn, Action choose)
        {
            var card = new Card { scan = scan };
            card.Fill(scan.Info, card.From());
            card.toggle = card.Button("", turn);
            card.decide = card.Button(Loc.T("decide"), choose);
            card.Show();
            return card;
        }

        private string From() => scan.Info.WorkshopItem != null ? "Steam Workshop"
            : scan.Verdict != null && scan.Verdict.Status == ModStatus.FromSite ? Loc.T("from.site") : Loc.T("from.folder");

        public static Card Held(QuarantinedMod mod, Action restore, Action delete)
        {
            var card = new Card();
            card.Fill(ModMeta.Read(mod.Path) ?? new ModInfo { Name = mod.Name, Author = "", Description = "", GameVersion = "" }, null);
            card.State(Loc.T("state.quarantine"), "Orange");
            card.Button(Loc.T("quarantine.restore"), restore);
            card.Button(Loc.T(mod.WorkshopId != null ? "quarantine.steam" : "quarantine.delete"), delete);
            return card;
        }

        private void Fill(ModInfo info, string from)
        {
            picture.Source = Picture.Load(info.Thumbnail, 208);
            words.Children.Add(new Ink { Text = string.IsNullOrWhiteSpace(info.Name) ? Path.GetFileName(info.Folder ?? "") : Flat(info.Name), Size = 20, Bold = true, Margin = new Thickness(0, 0, 70, 0) });
            var line = new StackPanel { Orientation = Orientation.Horizontal, Opacity = 0.42, Margin = new Thickness(0, 2, 0, 0) };
            if (!string.IsNullOrWhiteSpace(info.Author))
            {
                line.Children.Add(Small(Loc.T("by") + " ", false));
                line.Children.Add(Small(Cut(Flat(info.Author), 40) + " ", true));
            }
            if (!string.IsNullOrWhiteSpace(info.GameVersion))
                line.Children.Add(Small(Loc.T("for") + " " + Cut(Flat(info.GameVersion), 16), false));
            if (from != null)
            {
                if (line.Children.Count > 0)
                    line.Children.Add(Small("  \u00b7  ", false));
                line.Children.Add(source = Small(from, false));
            }
            words.Children.Add(line);
            words.Children.Add(new Ink { Text = Flat(info.Description ?? ""), Size = 13, Lines = 3, Margin = new Thickness(0, 7, 0, 0) });
        }

        private static string Flat(string text)
        {
            text = System.Text.RegularExpressions.Regex.Replace(text, "<[^<>]{1,40}>", "");
            return System.Text.RegularExpressions.Regex.Replace(Cut(text, 400), "\\s+", " ").Trim();
        }

        private static string Cut(string text, int most) => text.Length <= most ? text : text.Substring(0, most) + "...";

        private static Ink Small(string text, bool bold) => new Ink { Text = text, Size = 12.5, Bold = bold };

        private Button Button(string text, Action act)
        {
            var b = new Button { Content = text, Style = (Style)Application.Current.FindResource("Box"), Height = 30, MinWidth = 104, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(6, 0, 0, 0) };
            b.Click += (s, e) => act();
            buttons.Children.Add(b);
            return b;
        }

        private void State(string text, string colour)
        {
            state.Fill = Look(colour);
            state.Text = text;
            state.InvalidateVisual();
        }

        public void Show()
        {
            bool on = scan.Info.Active, stopped = ModsView.Stopped(scan);
            if (stopped)
                State(Loc.T(scan.Verdict.CanTrust ? "state.held" : "state.dangerous"), scan.Verdict.CanTrust ? "Orange" : "Red");
            else if (scan.Verdict == null && ModsView.Checking && on)
                State(Loc.T("state.checking"), "Text");
            else if (scan.Verdict != null && scan.Verdict.Status == ModStatus.Suspicious && scan.Verdict.Findings.Count > 0 && scan.Verdict.Findings.All(f => f.RuleId == "compile-failed"))
                State(Loc.T("state.error"), "Orange");
            else if (scan.Verdict != null && scan.Verdict.Status == ModStatus.Suspicious)
                State(Loc.T("state.suspicious"), "Orange");
            else
                State(Loc.T(on ? "state.on" : "state.off"), on ? "Green" : "Text");
            picture.Opacity = words.Opacity = on || stopped ? 1 : 0.42;
            source.Text = From();
            toggle.Content = Loc.T(on ? "turn.off" : "turn.on");
            toggle.Visibility = stopped ? Visibility.Collapsed : Visibility.Visible;
            decide.Visibility = stopped ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    public static class Setting
    {
        private static FrameworkElement Make(string title, string note, FrameworkElement control)
        {
            var left = new StackPanel { Width = 320, HorizontalAlignment = HorizontalAlignment.Left };
            left.Children.Add(new Ink { Text = title, Size = 17, Bold = true, Margin = new Thickness(0, 0, 0, 8) });
            left.Children.Add(control);
            var right = new Ink { Text = note, Size = 13.5, Lines = 3, Opacity = 0.6, Margin = new Thickness(338, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var grid = new Grid();
            grid.Children.Add(left);
            grid.Children.Add(right);
            return new Border { Background = (Brush)Application.Current.FindResource("Panel"), Padding = new Thickness(14, 13, 14, 13), Child = grid };
        }

        private static Button Big(string text) => new Button { Content = text, Style = (Style)Application.Current.FindResource("Box") };

        public static FrameworkElement Do(string title, string note, string text, Action act)
        {
            var b = Big(text);
            b.Click += (s, e) => act();
            return Make(title, note, b);
        }

        public static FrameworkElement Switch(string title, string note, string first, string second, bool value, Action<bool> set)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            Button a = Big(first), b = Big(second);
            Grid.SetColumn(b, 2);
            row.Children.Add(a);
            row.Children.Add(b);
            void Mark(bool on)
            {
                a.Tag = on ? "on" : "off";
                b.Tag = on ? "off" : "on";
            }
            void Pick(bool on)
            {
                if ((string)a.Tag == (on ? "on" : "off"))
                    return;
                Mark(on);
                set(on);
            }
            a.Click += (s, e) => Pick(true);
            b.Click += (s, e) => Pick(false);
            Mark(value);
            return Make(title, note, row);
        }
    }

    public class AskView : Grid
    {
        public event Action<int> Chosen;

        protected readonly StackPanel Lines = new StackPanel { Margin = new Thickness(18, 18, 18, 16) };
        protected readonly System.Windows.Controls.Primitives.UniformGrid Row = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(5) };

        public AskView(string text, params string[] buttons)
        {
            Background = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0));
            var stack = new StackPanel();
            stack.Children.Add(Lines);
            stack.Children.Add(Row);
            Children.Add(new Border { Width = 560, VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Black, BorderBrush = (Brush)Application.Current.FindResource("Edge"), BorderThickness = new Thickness(1.5), Child = stack });
            if (text != null)
                Line(text, 16, "Text", 8);
            for (int i = 0; i < buttons.Length; i++)
            {
                int index = i;
                Button(buttons[i], "Text", () => Chosen?.Invoke(index));
            }
            Focusable = true;
            FocusVisualStyle = null;
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
            Loaded += (s, e) => Focus();
            KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape && buttons.Length > 0)
                    Chosen?.Invoke(buttons.Length - 1);
            };
        }

        protected void Line(string text, double size, string colour, int lines, double above = 0) =>
            Lines.Children.Add(new Ink { Text = text, Size = size, Lines = lines, Align = TextAlignment.Center, Fill = (Brush)Application.Current.FindResource(colour), Margin = new Thickness(0, above, 0, 0) });

        protected Button Button(string text, string colour, Action act)
        {
            var b = new Button { Content = text, Style = (Style)Application.Current.FindResource("DialogButton"), Foreground = (Brush)Application.Current.FindResource(colour), Margin = new Thickness(1.5, 0, 1.5, 0) };
            b.Click += (s, e) => act();
            Row.Children.Add(b);
            return b;
        }
    }
}
