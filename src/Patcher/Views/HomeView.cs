using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DeSwitcher.Patcher.Logic;

namespace DeSwitcher.Patcher.Views
{
    public sealed class HomeView : Grid
    {
        public HomeView(string gameVersion)
        {
            var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 40, 0) };
            stack.Children.Add(new SwitchLogo { Cell = 13, HorizontalAlignment = HorizontalAlignment.Right });
            stack.Children.Add(new TextBlock
            {
                Text = "deswitcher",
                Style = (Style)Application.Current.FindResource("Wordmark"),
                FontFamily = (FontFamily)Application.Current.FindResource("PixelTitle"),
                FontSize = 96,
                HorizontalAlignment = HorizontalAlignment.Right
            });
            stack.Children.Add(Line(Loc.T("mods.off").ToLower() + (gameVersion == null ? "" : "  \u00b7  People Playground " + gameVersion), 16, 1, 4));
            stack.Children.Add(Line(Loc.T("home.r1"), 13.5, 0.42, 26));
            stack.Children.Add(Line(Loc.T("home.r2"), 13.5, 0.42, 6));
            stack.Children.Add(Line(Loc.T("home.r3"), 13.5, 0.42, 6));
            Children.Add(stack);
        }

        private static Ink Line(string text, double size, double opacity, double above) =>
            new Ink { Text = text, Size = size, Opacity = opacity, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, above, 0, 0) };
    }
}
