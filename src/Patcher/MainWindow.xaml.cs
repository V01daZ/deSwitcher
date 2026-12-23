using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using DeSwitcher.Core;
using DeSwitcher.Patcher.Logic;
using DeSwitcher.Patcher.Views;

namespace DeSwitcher.Patcher
{
    public partial class MainWindow : Window
    {
        private readonly GameContext game;
        private readonly Queue<ModScan> pending = new Queue<ModScan>();
        private List<ModScan> scans = new List<ModScan>();
        private string page = "", checkedAt = "";
        private int progress = -1;
        private Task scanning = Task.CompletedTask;
        private DangerDialog asking;
        private string askingFor;

        public MainWindow()
        {
            InitializeComponent();
            VersionLabel.Text = App.VersionText.Replace("deSwitcher ", "");
            game = new GameContext(AppDomain.CurrentDomain.BaseDirectory);
            bool found = game.Locate();
            Follow();
            Loaded += async (s, e) => await Begin(found);
        }

        private void Follow()
        {
            Back.Follow(game.Game);
            Sounds.Follow(game.Game);
        }

        private async Task Begin(bool found)
        {
            try
            {
                if (found && game.Installed && game.PayloadOutdated())
                    await PutIn();
            }
            catch (Exception ex)
            {
                await Say(Trouble(ex));
            }
            if (found && game.Installed)
                await RunScan();
            else
                Show("home");
        }

        private async Task RunScan()
        {
            var before = scanning;
            var done = new TaskCompletionSource<bool>();
            scanning = done.Task;
            await before;
            try
            {
                await Scan();
            }
            finally
            {
                done.SetResult(true);
            }
        }

        private async Task Scan()
        {
            List<ModInfo> mods;
            string trouble = null;
            try
            {
                mods = await Task.Run(() => game.ListMods());
            }
            catch (Exception e)
            {
                mods = new List<ModInfo>();
                trouble = Trouble(e);
            }
            pending.Clear();
            scans = mods.ConvertAll(m => new ModScan { Info = m });
            checkedAt = "";
            progress = 0;
            Show("mods");
            IProgress<int> report = new Progress<int>(n =>
            {
                progress = n;
                if (page == "mods")
                    ModsHead();
            });
            var found = await Task.Run(() =>
            {
                try
                {
                    game.LoadGuard();
                    return game.ScanMods(mods, (n, all) => report.Report(n));
                }
                catch
                {
                    return new List<ModScan>();
                }
            });
            foreach (var scan in scans)
                scan.Verdict = found.FirstOrDefault(f => f.Info == scan.Info)?.Verdict;
            checkedAt = trouble != null || !game.CanCheck || found.Count < mods.Count ? "" : DateTime.Now.ToString("HH:mm");
            progress = -1;
            if (page == "mods")
            {
                ModsHead();
                (Root.Children[0] as ModsView)?.Refresh();
            }
            foreach (var s in scans.Where(s => s.Verdict != null && s.Verdict.NeedsDecision && s.Info.Folder != askingFor).ToList())
                pending.Enqueue(s);
            if (trouble == null && !game.CanCheck)
                trouble = Loc.T("check.missing");
            if (trouble != null)
                await Say(trouble);
            ShowNextDanger();
        }

        private void Show(string which)
        {
            page = which;
            BuildMenu();
            Head.Children.Clear();
            Brand.Visibility = which == "home" ? Visibility.Collapsed : Visibility.Visible;
            if (which == "home")
                Swap(new HomeView(game.Game == null ? null : game.Version));
            else if (which == "mods")
                ShowMods();
            else if (which == "quarantine")
                ShowQuarantine();
            else if (which == "settings")
                ShowSettings();
            else if (which == "info")
            {
                HeadLine(Loc.T("nav.info").ToLower());
                Swap(new InfoView(game.Game == null ? null : game.Version));
            }
        }

        private void BuildMenu()
        {
            Menu.Children.Clear();
            if (page == "home")
            {
                MenuItem(Loc.T("enable").ToLower(), async () => await Enable());
                MenuItem(Loc.T("pick.game").ToLower(), async () => await Pick());
                if (game.Leftover)
                    MenuItem(Loc.T("remove.patch").ToLower(), async () => await Remove());
                MenuItem(Loc.T("menu.lang"), () => SetLanguage(Loc.Current == Lang.Ru ? Lang.En : Lang.Ru));
            }
            else
            {
                int held = Held().Count;
                PageItem("mods", Loc.T("nav.mods").ToLower());
                PageItem("quarantine", Loc.T("nav.quarantine").ToLower() + (held > 0 ? " (" + held + ")" : ""));
                PageItem("settings", Loc.T("nav.settings").ToLower());
                PageItem("info", Loc.T("nav.info").ToLower());
            }
            MenuItem(Loc.T("menu.exit"), Close).Margin = new Thickness(0, 33, 0, 0);
        }

        private Button MenuItem(string text, Action act)
        {
            var item = new Button { Content = text, Style = (Style)FindResource("MenuItem") };
            item.Click += (s, e) => act();
            Menu.Children.Add(item);
            return item;
        }

        private void PageItem(string which, string text)
        {
            var item = MenuItem(text, () =>
            {
                if (page != which)
                    Show(which);
            });
            item.Tag = page == which ? "on" : "off";
        }

        private List<QuarantinedMod> Held() => game.Game == null ? new List<QuarantinedMod>() : Quarantine.List(game.Game);

        private void HeadLine(params string[] parts)
        {
            Head.Children.Clear();
            for (int i = 0; i < parts.Length; i++)
                Head.Children.Add(new Ink { Text = (i > 0 ? "  \u00b7  " : "") + parts[i], Size = 13.5, Opacity = i == 0 ? 1 : 0.42 });
        }

        private void ModsHead() => HeadLine(Loc.T("mods.on").ToLower(), string.Format(Loc.T("count"), scans.Count(s => s.Info.Active && !ModsView.Stopped(s)), scans.Count), Checked());

        private string Checked() => progress >= 0 ? string.Format(Loc.T("checking"), progress, scans.Count) : checkedAt == "" ? Loc.T("not.checked") : string.Format(Loc.T("checked"), checkedAt);

        private void ShowMods()
        {
            ModsHead();
            var view = new ModsView(scans);
            view.Turn += async (list, on) => await Turn(view, list, on);
            Swap(view);
        }

        private async Task Turn(ModsView view, List<ModScan> list, bool on)
        {
            if (GameContext.GameRunning())
            {
                await Say(Loc.T("close.game"));
                return;
            }
            string trouble = null;
            foreach (var s in list)
            {
                try
                {
                    ModMeta.SetActive(s.Info, on);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is Newtonsoft.Json.JsonException)
                {
                    trouble = s.Info.Name + ". " + (e is UnauthorizedAccessException ? Loc.T("no.access") : e.Message);
                }
            }
            view.Refresh();
            ModsHead();
            if (trouble != null)
                await Say(Loc.T("not.saved") + trouble);
        }

        private void ShowQuarantine()
        {
            HeadLine(Loc.T("nav.quarantine").ToLower());
            var held = Held();
            var view = new CardList(held.Count == 0 ? Loc.T("quarantine.empty") : null);
            foreach (var q in held)
                view.Add(Card.Held(q, async () => await Handle(q, false), async () => await Handle(q, true)));
            Swap(view);
        }

        private async Task Handle(QuarantinedMod mod, bool delete)
        {
            if (delete && await Ask(string.Format(Loc.T("ask.delete"), mod.Name), Loc.T("quarantine.delete"), Loc.T("cancel")) != 0)
                return;
            try
            {
                if (delete)
                    Quarantine.Delete(mod.Path);
                else
                    Quarantine.Restore(game.Game, mod.Path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                if (Directory.Exists(mod.Path))
                    await Say(e is UnauthorizedAccessException ? Loc.T("no.access") : e.Message);
            }
            Show("quarantine");
            if (!delete)
                await RunScan();
        }

        private void ShowSettings()
        {
            HeadLine(Loc.T("nav.settings").ToLower());
            string home = Paths.Home(game.Game), off = Path.Combine(home, "refresh-off.txt"), layout = Path.Combine(home, "layout.json"), standard = Path.Combine(home, "menu-standard.txt");
            var view = new CardList(null);
            view.Add(Setting.Switch(Loc.T("set.live"), Loc.T("set.live.note"), Loc.T("on"), Loc.T("off"), !File.Exists(off), async on => await Mark(off, !on)));
            view.Add(Setting.Switch(Loc.T("set.menu"), Loc.T("set.menu.note"), "deSwitcher", Loc.T("set.menu.standard"), !File.Exists(standard), async on => await Mark(standard, !on)));
            view.Add(Setting.Switch(Loc.T("set.sounds"), Loc.T("set.sounds.note"), Loc.T("on"), Loc.T("off"), Sounds.On, on =>
            {
                Sounds.On = on;
                Sounds.Play("click");
            }));
            view.Add(Setting.Switch(Loc.T("set.lang"), Loc.T("set.lang.note"), "English", "\u0420\u0443\u0441\u0441\u043a\u0438\u0439", Loc.Current == Lang.En, on => SetLanguage(on ? Lang.En : Lang.Ru)));
            view.Add(Setting.Do(Loc.T("set.folder"), game.Game, Loc.T("open.folder"), () => OpenFolder(game.Game)));
            view.Add(Setting.Do(Loc.T("set.panels"), Loc.T("set.panels.note"), Loc.T("set.panels.do"), async () =>
            {
                if (GameContext.GameRunning())
                {
                    await Say(Loc.T("close.game"));
                    return;
                }
                if (await Try(() => PanelLayout.Reset(layout)))
                    await Say(Loc.T("set.panels.done"));
            }));
            view.Add(Setting.Do(Loc.T("set.remove"), Loc.T("set.remove.note"), Loc.T("remove.patch"), async () => await Remove()));
            Swap(view);
        }

        private Task<bool> Mark(string file, bool there) => Try(() =>
        {
            if (there)
                File.WriteAllText(file, "");
            else
                File.Delete(file);
        });

        private async Task<bool> Try(Action act)
        {
            string trouble;
            try
            {
                act();
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                trouble = e is UnauthorizedAccessException ? Loc.T("no.access") : Loc.T("not.saved") + e.Message;
            }
            await Say(trouble);
            return false;
        }

        private void SetLanguage(Lang lang)
        {
            if (Loc.Current == lang)
                return;
            Loc.Current = lang;
            Loc.Save(game.Game == null ? null : Paths.Home(game.Game));
            Show(page);
        }

        private Task<int> Ask(string text, params string[] buttons)
        {
            var answer = new TaskCompletionSource<int>();
            var ask = new AskView(text, buttons);
            ask.Chosen += i =>
            {
                Front.Children.Remove(ask);
                answer.TrySetResult(i);
            };
            Front.Children.Add(ask);
            return answer.Task;
        }

        private Task Say(string text)
        {
            Sounds.Play("warning");
            return Ask(text, Loc.T("ok"));
        }

        private async Task Enable()
        {
            if (game.Game == null && !game.Locate())
            {
                await Pick();
                return;
            }
            try
            {
                if (!game.Installed && !await PutIn())
                    return;
            }
            catch (Exception e)
            {
                await Say(Trouble(e));
                return;
            }
            Follow();
            await RunScan();
        }

        private async Task<bool> PutIn()
        {
            var others = game.DetectForeign();
            if (others.Any(o => o.Files.Length > 0))
            {
                if (!await AskCleanForeign(others) || !await DoPatchOp("--clean"))
                    return false;
                others = game.DetectForeign();
            }
            if (others.Count > 0)
            {
                await Say(Loc.T("game.verify"));
                return false;
            }
            return await DoPatchOp("--install");
        }

        private static string Trouble(Exception e)
        {
            if (e is GameFilesException)
                return e.Message;
            if (e is UnauthorizedAccessException)
                return Loc.T("no.access");
            return e is BadImageFormatException || e is FileNotFoundException || e is DirectoryNotFoundException ? Loc.T("game.busy") : e.Message;
        }

        private async Task<bool> AskCleanForeign(List<ForeignPatch> others)
        {
            string names = string.Join(", ", others.ConvertAll(f => f.Id));
            string ru = "Найдены файлы другого патча модов (" + names + "). Их нужно убрать, чтобы deSwitcher встал без конфликта. Файлы самой игры не трогаются";
            string en = "Files from another mod patch were found (" + names + "). They must be removed so deSwitcher can install cleanly. Your game's own files are not touched";
            return await Ask(Loc.Current == Lang.Ru ? ru : en, Loc.T("remove"), Loc.T("cancel")) == 0;
        }

        private async Task<bool> DoPatchOp(string op)
        {
            if (GameContext.GameRunning())
            {
                await Say(Loc.T("close.game"));
                return false;
            }
            string trouble;
            try
            {
                if (GameContext.CanWrite(GameLocator.ManagedDir(game.Game)))
                {
                    if (op == "--install")
                        game.Install();
                    else if (op == "--clean")
                        game.CleanForeign();
                    else
                        game.Remove();
                }
                else
                {
                    string failed = Elevate(op);
                    game.RefreshInstalled();
                    if (failed != null)
                    {
                        await Say(failed);
                        return false;
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                trouble = Trouble(ex);
            }
            await Say(trouble);
            return false;
        }

        private string Elevate(string op)
        {
            var psi = new System.Diagnostics.ProcessStartInfo(System.Reflection.Assembly.GetEntryAssembly().Location)
            {
                UseShellExecute = true,
                Verb = "runas",
                Arguments = op + " \"" + game.Game + "\""
            };
            try
            {
                var p = System.Diagnostics.Process.Start(psi);
                p.WaitForExit();
                return p.ExitCode == 0 ? null : Loc.T(p.ExitCode == GameFilesException.ExitCode ? "game.verify" : "op.failed");
            }
            catch (System.ComponentModel.Win32Exception e)
            {
                return Loc.T(e.NativeErrorCode == 1223 ? "no.permission" : "op.failed");
            }
        }

        private async Task Pick()
        {
            var dialog = new OpenFileDialog
            {
                Title = "People Playground.exe",
                Filter = "People Playground|People Playground.exe|exe|*.exe",
                CheckFileExists = true
            };
            if (dialog.ShowDialog(this) != true)
                return;
            if (game.Locate(Path.GetDirectoryName(dialog.FileName)))
            {
                Follow();
                if (game.Installed)
                    await Begin(true);
                else
                    Show("home");
                return;
            }
            await Say(Loc.Current == Lang.Ru
                ? "Это не папка People Playground. Выберите файл People Playground.exe из папки игры. Найти её можно в Steam: правый клик по игре, Управление, Просмотреть локальные файлы"
                : "This is not the People Playground folder. Pick People Playground.exe in the game folder. To find it in Steam, right-click the game, Manage, Browse local files");
        }

        private void ShowNextDanger()
        {
            if (pending.Count == 0 || asking != null)
                return;
            var s = pending.Dequeue();
            var dialog = asking = new DangerDialog(s.Info.Name, s.Info.Folder, s.Verdict);
            askingFor = s.Info.Folder;
            dialog.Chosen += async choice =>
            {
                Front.Children.Remove(dialog);
                asking = null;
                askingFor = null;
                await Try(() => Act(choice, s));
                if (pending.Count == 0)
                    Show(page);
                ShowNextDanger();
            };
            Front.Children.Add(dialog);
            Sounds.Play("warning");
        }

        private void Act(DangerChoice choice, ModScan s)
        {
            if (choice == DangerChoice.Quarantine)
            {
                Quarantine.Move(game.Game, s.Info.Folder);
                scans.RemoveAll(o => o.Info.Folder == s.Info.Folder);
            }
            else if (choice == DangerChoice.Trust)
            {
                game.State.TrustedHashes.Add(s.Verdict.Hash);
                if (s.Verdict.Code != null)
                    game.State.TrustedHashes.Add(s.Verdict.Code);
                game.SaveState();
                foreach (var same in scans.Where(o => o.Info.Folder == s.Info.Folder && o.Verdict != null && o.Verdict.Hash == s.Verdict.Hash))
                    same.Verdict.Status = ModStatus.Trusted;
            }
        }

        private async Task Remove()
        {
            if (await Ask(Loc.T("ask.remove"), Loc.T("remove"), Loc.T("cancel")) != 0)
                return;
            if (!scanning.IsCompleted)
            {
                var wait = new AskView(Loc.T("wait"));
                Front.Children.Add(wait);
                game.StopScan(true);
                await scanning;
                game.StopScan(false);
                Front.Children.Remove(wait);
            }
            pending.Clear();
            if (asking != null)
                Front.Children.Remove(asking);
            asking = null;
            askingFor = null;
            bool fromGame = game.RunsFromGame, done = await DoPatchOp("--remove");
            if (!done && (game.Installed || game.Leftover))
                return;
            if (fromGame)
            {
                Application.Current.Shutdown();
                return;
            }
            scans = new List<ModScan>();
            Follow();
            Show("home");
        }

        private static void OpenFolder(string game)
        {
            if (game != null && Directory.Exists(game))
                System.Diagnostics.Process.Start("explorer.exe", "\"" + game + "\"");
        }

        private void Swap(UIElement view)
        {
            Root.Children.Clear();
            Root.Children.Add(view);
        }

        private void OnDrag(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }

        private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        private void OnClose(object sender, RoutedEventArgs e) => Close();
    }
}
