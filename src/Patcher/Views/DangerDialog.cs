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
    public enum DangerChoice
    {
        Quarantine,
        Later,
        Trust
    }

    public sealed class DangerDialog : AskView
    {
        public new event Action<DangerChoice, List<ModScan>> Chosen;
        public readonly List<ModScan> Mods;

        private readonly HashSet<ModScan> marked = new HashSet<ModScan>();
        private readonly Button trust, quarantine;

        public DangerDialog(List<ModScan> mods) : base(null)
        {
            Mods = mods;
            Line(mods.Count == 1 ? Loc.T("danger.one") : Loc.T("danger.many") + mods.Count, 17, "Text", 2);
            Line(Loc.T(mods.Count == 1 ? "danger.body" : "danger.pick"), 14, "Dim", 4, 8);
            var list = new StackPanel();
            foreach (var mod in mods)
                list.Children.Add(Item(mod));
            Lines.Children.Add(new ScrollViewer { Content = list, MaxHeight = 300, Margin = new Thickness(0, 12, 0, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            if (mods.Any(m => m.Verdict.CanTrust))
                Line(Loc.T("danger.warn"), 13, "Dim", 6, 12);

            if (mods.Any(m => m.Verdict.CanTrust))
                trust = Button(Loc.T("danger.trust"), "Orange", () => Chosen?.Invoke(DangerChoice.Trust, marked.Where(m => m.Verdict.CanTrust).ToList()));
            quarantine = Button(Loc.T("danger.quarantine"), "Text", () => Chosen?.Invoke(DangerChoice.Quarantine, marked.ToList()));
            Button(Loc.T("danger.later"), "Text", () => Chosen?.Invoke(DangerChoice.Later, new List<ModScan>()));
            if (mods.Count == 1)
                marked.Add(mods[0]);
            Refresh();
            KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                    Chosen?.Invoke(DangerChoice.Later, new List<ModScan>());
            };
        }

        private static Brush Colour(string name) => (Brush)Application.Current.FindResource(name);

        private static Ink Text(string text, double size, string colour, int lines) =>
            new Ink { Text = text, Size = size, Lines = lines, Align = TextAlignment.Left, Fill = Colour(colour), Margin = new Thickness(0, 1, 0, 1) };

        private UIElement Item(ModScan mod)
        {
            var words = new StackPanel();
            words.Children.Add(Text(mod.Info.Name, 15, "Text", 1));
            if (!mod.Verdict.CanTrust)
                words.Children.Add(Text(Loc.T("danger.known"), 13, "Red", 2));
            var rules = mod.Verdict.Findings.Where(f => f.Severity == Severity.Dangerous).Select(f => f.RuleId).Distinct().ToList();
            if (rules.Count > 0)
                words.Children.Add(Text(string.Join(", ", rules.Select(r => Loc.T("finding." + r))), 13, "Orange", 3));
            if (Downloads.Expected(mod.Verdict.Findings))
                words.Children.Add(Text(Loc.T("danger.downloads"), 13, "Dim", 3));
            var row = new DockPanel { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 8, 10), LastChildFill = true };
            if (Mods.Count > 1)
            {
                var dot = new Border { Width = 9, Height = 9, Background = Brushes.White, Visibility = Visibility.Hidden };
                var box = new Border { Width = 17, Height = 17, BorderBrush = Colour("Dim"), BorderThickness = new Thickness(1.5), Margin = new Thickness(2, 3, 12, 0), VerticalAlignment = VerticalAlignment.Top, Child = dot };
                DockPanel.SetDock(box, Dock.Left);
                row.Children.Add(box);
                row.Cursor = Cursors.Hand;
                row.MouseLeftButtonDown += (s, e) =>
                {
                    if (!marked.Remove(mod))
                        marked.Add(mod);
                    dot.Visibility = marked.Contains(mod) ? Visibility.Visible : Visibility.Hidden;
                    Refresh();
                };
            }
            row.Children.Add(words);
            return row;
        }

        private void Refresh()
        {
            int good = marked.Count(m => m.Verdict.CanTrust);
            if (trust != null)
            {
                trust.IsEnabled = good > 0;
                trust.Content = Loc.T("danger.trust") + (Mods.Count > 1 && good > 0 ? " (" + good + ")" : "");
            }
            quarantine.IsEnabled = marked.Count > 0;
        }
    }
}
