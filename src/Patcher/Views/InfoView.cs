using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using DeSwitcher.Patcher.Logic;

namespace DeSwitcher.Patcher.Views
{
    public sealed class InfoView : Grid
    {
        private readonly StackPanel lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 16, 0) };

        public InfoView(string gameVersion)
        {
            Line(0, new Ink { Text = "deswitcher", Size = 28 });
            Line(22, Word(Loc.T("info.creator") + " ", 19), Word("Santinnel", 19));
            Line(1, Word("Switch Studio", 19));
            Line(28, Word(Loc.T("info.version") + " ", 16), new Ink { Text = App.VersionText.Replace("deSwitcher ", ""), Size = 16, Bold = true });
            Line(2, Word(Loc.T("info.game") + " ", 16), new Ink { Text = "People Playground" + (gameVersion == null ? "" : " " + gameVersion), Size = 16, Bold = true });
            Line(28, new Ink { Text = Loc.T("info.team"), Size = 16, Bold = true });
            Person("info.helper", "mariittov");
            Person("info.concept", "quickness");

            var report = new Button { Content = Loc.T("info.report"), Style = (Style)Application.Current.FindResource("Box"), Width = 280, Height = 34, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 34, 0, 0) };
            report.Click += (s, e) =>
            {
                try
                {
                    Process.Start("https://deswitchstudio.com/report");
                }
                catch (System.ComponentModel.Win32Exception)
                {
                }
            };
            lines.Children.Add(report);
            Children.Add(lines);
        }

        private static Ink Word(string text, double size) => new Ink { Text = text, Size = size, Opacity = 0.86 };

        private void Person(string role, string name) =>
            Line(3, Word(Loc.T(role) + "   ", 16), new Ink { Text = name, Size = 16, Italic = true });

        private void Line(double above, params Ink[] words)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, above, 0, 0) };
            foreach (var word in words)
                row.Children.Add(word);
            lines.Children.Add(row);
        }
    }
}
