using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DeSwitcher.Core;
using DeSwitcher.Patcher.Logic;

namespace DeSwitcher.Patcher.Views
{
    public enum DangerChoice
    {
        Quarantine,
        RemoveSelf,
        Trust
    }

    public sealed class DangerDialog : AskView
    {
        public new event Action<DangerChoice> Chosen;
        private const int LockSeconds = 5;

        private readonly ScaleTransform left = new ScaleTransform(0, 1);

        public DangerDialog(string modName, string folder, ModVerdict verdict) : base(null)
        {
            string title = Loc.T("danger.title");
            Line(char.ToUpper(title[0]) + title.Substring(1) + ": " + modName, 17, "Text", 2);
            Line("Mods/" + Path.GetFileName(folder), 13, "Dim", 1, 3);
            Line(Loc.T("danger.body"), 15, "Text", 6, 14);
            double above = 14;
            foreach (string rule in verdict.Findings.Where(f => f.Severity == Severity.Dangerous).Select(f => f.RuleId).Distinct().Take(4))
            {
                Line(Loc.T("finding." + rule), 15, "Red", 1, above);
                above = 2;
            }
            if (verdict.CanTrust && Downloads.Expected(verdict.Findings))
                Line(Loc.T("danger.downloads"), 15, "Orange", 4, 14);
            Lines.Children.Add(new Border { Height = 3, Background = Brushes.White, Margin = new Thickness(0, 16, 0, 0), RenderTransform = left });

            Choice("danger.quarantine", "Text", DangerChoice.Quarantine);
            Choice("danger.removeself", "Text", DangerChoice.RemoveSelf);
            if (verdict.CanTrust)
                Choice("danger.trust", "Orange", DangerChoice.Trust);
            Loaded += (s, e) => StartLock();
        }

        private void Choice(string key, string colour, DangerChoice choice) => Button(Loc.T(key), colour, () => Chosen?.Invoke(choice)).IsEnabled = false;

        private void StartLock()
        {
            left.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(LockSeconds)));
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(LockSeconds) };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                foreach (Button b in Row.Children)
                    b.IsEnabled = true;
            };
            timer.Start();
        }
    }
}
