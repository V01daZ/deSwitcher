using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DeSwitcher.Setup
{
    public partial class MainWindow : Window
    {
        private readonly Package package = Package.Open();
        private readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        private string game = Installer.FindGame();
        private Outcome? result;
        private string detail = "";
        private bool working, running;
        private Action action;

        public MainWindow()
        {
            InitializeComponent();
            if (package != null)
                VersionLabel.Text = "deSwitcher " + package.Version;
            running = Installer.GameRunning();
            watch.Tick += (s, e) =>
            {
                bool now = Installer.GameRunning();
                if (now == running)
                    return;
                running = now;
                if (result == Outcome.GameRunning)
                    result = null;
                Render();
            };
            watch.Start();
            Render();
        }

        private void Render()
        {
            var amber = (Brush)FindResource("Amber");
            var dim = (Brush)FindResource("Dim");
            LangText.Inlines.Clear();
            LangText.Inlines.Add(new Run("EN") { Foreground = Words.Russian ? dim : amber });
            LangText.Inlines.Add(new Run(" | ") { Foreground = dim });
            LangText.Inlines.Add(new Run("RU") { Foreground = Words.Russian ? amber : dim });

            var installed = game == null ? null : Installer.Installed(game);
            Logo.Turn(!working && installed != null && (result == null || result == Outcome.Done));
            CloseButton.IsEnabled = LangButton.IsEnabled = !working;
            Place.Text = game ?? "";
            Place.ToolTip = game;
            Other.Text = Words.Get("other");
            Other.Visibility = game != null && !working && result != Outcome.Done && package != null ? Visibility.Visible : Visibility.Hidden;

            if (working)
                Show("working", "install", null);
            else if (package == null)
                Fail(Outcome.BadPackage, "retry", null);
            else if (result == Outcome.Done)
            {
                Show("done", "play", Play, package.Version);
                Hint.Text = Words.Get("done.hint");
            }
            else if (result == Outcome.NeedsVerify)
                Fail(Outcome.NeedsVerify, "verify", Verify);
            else if (result == Outcome.NotGame)
                Fail(Outcome.NotGame, "pick", Pick);
            else if (game == null)
                Show("notfound", "pick", Pick);
            else if (running)
                Show("running", "install", null);
            else if (result != null)
                Fail(result.Value, "retry", Install);
            else if (installed == null)
                Show("ready", "install", Install);
            else if (installed > package.Version)
                Show("ready.newer", "play", Play, installed);
            else if (installed == package.Version)
                Show("ready.same", "repair", Install, installed);
            else
                Show("ready.update", "update", Install, installed, package.Version);
        }

        private void Show(string status, string button, Action click, params object[] args)
        {
            Status.Text = Words.Get(status, args);
            Status.Foreground = (Brush)FindResource("Text");
            MainText.Text = Words.Get(button);
            MainButton.IsEnabled = click != null;
            Hint.Text = game == null ? "" : Words.Get("hint");
            action = click;
        }

        private void Fail(Outcome outcome, string button, Action click)
        {
            Show("e." + outcome, button, click);
            Status.Foreground = (Brush)FindResource("Amber");
            Hint.Text = detail == "" ? "" : Words.Get("help") + "\n" + detail;
        }

        private async void Install()
        {
            working = true;
            result = null;
            detail = "";
            Render();
            Words.Save();
            string target = game, lang = Words.Code;
            Report report = await Task.Run(() =>
            {
                try
                {
                    return Installer.CanWrite(target) ? Installer.Install(target, package) : Installer.Elevated(target, lang);
                }
                catch (Exception e)
                {
                    return new Report(Outcome.Failed, e.HResult & 0xFFFF);
                }
            });
            result = report.Outcome;
            detail = report.Detail(package);
            working = false;
            running = Installer.GameRunning();
            Render();
        }

        private void Play()
        {
            if (Open("steam://rungameid/1118200"))
                Close();
        }

        private void Verify()
        {
            Open("steam://validate/1118200");
            result = null;
            Render();
        }

        private static bool Open(string link)
        {
            try
            {
                using (Process.Start(new ProcessStartInfo(link) { UseShellExecute = true }))
                    return true;
            }
            catch (Win32Exception)
            {
                return false;
            }
        }

        private void Pick()
        {
            var dialog = new OpenFileDialog
            {
                Title = "People Playground.exe",
                Filter = "People Playground|People Playground.exe",
                CheckFileExists = true,
                InitialDirectory = game ?? ""
            };
            if (dialog.ShowDialog(this) != true)
                return;
            string dir = Path.GetDirectoryName(dialog.FileName);
            if (Installer.IsGame(dir))
            {
                game = dir;
                result = null;
            }
            else
            {
                result = Outcome.NotGame;
                detail = "";
            }
            Render();
        }

        private void OnMain(object sender, RoutedEventArgs e) => action?.Invoke();

        private void OnPick(object sender, MouseButtonEventArgs e) => Pick();

        private void OnLang(object sender, RoutedEventArgs e)
        {
            Words.Russian = !Words.Russian;
            Words.Save();
            Render();
        }

        private void OnDrag(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }

        private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        private void OnClose(object sender, RoutedEventArgs e) => Close();

        protected override void OnClosing(CancelEventArgs e)
        {
            e.Cancel = working;
            base.OnClosing(e);
        }
    }
}
