using System;
using System.Collections.Generic;
using System.Linq;
using DeSwitcher.Core;
using DeSwitcher.Runtime;
using UnityEngine;

namespace DeSwitcher.Modes
{
    internal enum Show
    {
        All,
        Errors,
        Waiting,
        Held,
        Updates,
        Twins,
        Clashes,
        Workshop,
        Local,
        Site,
        Switch
    }

    internal sealed partial class ModsPage
    {
        private RectTransform canvas, popup;
        private Show show;

        private static string Sort => Profiles.Book.Sort ?? "name";

        private void ClosePopup()
        {
            if (popup != null)
                Destroy(popup.gameObject);
            popup = null;
        }

        private void OnDestroy() => ClosePopup();

        private void Open(string title, List<KeyValuePair<string, Action>> lines, float width = 480f, string note = null)
        {
            ClosePopup();
            popup = Popup.Create(canvas, title, width, lines, note);
        }

        private KeyValuePair<string, Action> Line(string text, Action act) => new KeyValuePair<string, Action>(text, () =>
        {
            ClosePopup();
            act();
        });

        private static string SortName(string sort)
        {
            switch (sort)
            {
                case "author": return Kit.T("По автору", "By author");
                case "size": return Kit.T("По размеру", "By size");
                case "installed": return Kit.T("По установке", "By install date");
                case "updated": return Kit.T("По обновлению", "By update date");
                case "time": return Kit.T("По загрузке", "By load time");
                default: return Kit.T("По названию", "By name");
            }
        }

        private void SortMenu() => Open(Kit.T("Сортировка", "Sort"), new[] { "name", "author", "size", "installed", "updated", "time" }.Select(s =>
            Line((s == Sort ? "<b>" + SortName(s) + "</b>" + Kit.DimTag + Kit.T("  наоборот", "  reverse") : SortName(s)), () =>
            {
                var book = Profiles.Book;
                book.Reverse = s == Sort && !book.Reverse;
                book.Sort = s;
                Profiles.Save();
                Again();
                ToTop();
            })).ToList(), 380f);

        private void Order()
        {
            var byName = StringComparer.CurrentCultureIgnoreCase;
            string Name(ModCard c) => ModListText.Plain(c.Name);
            IOrderedEnumerable<ModCard> sorted;
            switch (Sort)
            {
                case "author": sorted = cards.OrderBy(c => c.Author == "").ThenBy(c => c.Author, byName).ThenBy(Name, byName); break;
                case "size": sorted = cards.OrderByDescending(c => ModFacts.Of(c.Folder)?.Size ?? 0).ThenBy(Name, byName); break;
                case "installed": sorted = cards.OrderByDescending(c => ModFacts.Of(c.Folder)?.Installed ?? DateTime.MinValue).ThenBy(Name, byName); break;
                case "updated": sorted = cards.OrderByDescending(c => ModFacts.Of(c.Folder)?.Updated ?? DateTime.MinValue).ThenBy(Name, byName); break;
                case "time": sorted = cards.OrderByDescending(c => c.LoadMs).ThenBy(Name, byName); break;
                default: sorted = cards.OrderBy(Name, byName); break;
            }
            cards = sorted.ToList();
            if (Profiles.Book.Reverse)
                cards.Reverse();
        }

        public string SortValue(ModCard card)
        {
            var fact = ModFacts.Of(card.Folder);
            switch (Sort)
            {
                case "size": return fact == null || fact.Size == 0 ? "" : ModFacts.SizeText(fact.Size);
                case "installed": return fact == null ? "" : ModFacts.DateText(fact.Installed);
                case "updated": return fact == null ? "" : ModFacts.DateText(fact.Updated);
                case "time": return card.LoadMs == 0 ? "" : ModFacts.TimeText(card.LoadMs);
                default: return "";
            }
        }

        private bool Fits(ModCard card, Show kind)
        {
            if (kind == Show.Held)
                return card.Held;
            if (card.Held)
                return false;
            switch (kind)
            {
                case Show.Errors: return card.Broken || card.Stumbled && card.On;
                case Show.Waiting: return card.Waiting;
                case Show.Updates: return card.Folder != null && ModUpdates.For(card.Folder) != null;
                case Show.Twins: return card.Twin;
                case Show.Clashes: return ModClashes.Of(card, twins).Count > 0;
                case Show.Workshop: return card.Workshop;
                case Show.Local: return !card.Workshop && card.Report?.Status != ModStatus.FromSite;
                case Show.Site: return card.Report?.Status == ModStatus.FromSite;
                case Show.Switch: return card.Author.IndexOf("Switch Studio", StringComparison.OrdinalIgnoreCase) >= 0;
                default: return true;
            }
        }

        private static string ShowName(Show kind)
        {
            switch (kind)
            {
                case Show.Errors: return Kit.T("С ошибкой", "With errors");
                case Show.Waiting: return Kit.T("Ждут решения", "Need a decision");
                case Show.Held: return Kit.T("В карантине", "Quarantined");
                case Show.Updates: return Kit.T("Есть обновление", "With an update");
                case Show.Twins: return Kit.T("Есть копия", "With a copy");
                case Show.Clashes: return Kit.T("Мешают друг другу", "In conflict");
                case Show.Workshop: return "Steam Workshop";
                case Show.Local: return Kit.T("Из папки Mods", "From the Mods folder");
                case Show.Site: return Kit.T("С сайта", "From the site");
                case Show.Switch: return "Switch Studio";
                default: return Kit.T("Все моды", "All mods");
            }
        }

        private void ShowMenu()
        {
            var lines = new List<KeyValuePair<string, Action>>();
            foreach (Show kind in Enum.GetValues(typeof(Show)))
            {
                int count = cards.Count(c => Fits(c, kind));
                if (count == 0 && kind != Show.All)
                    continue;
                lines.Add(Line((kind == show ? "<b>" + ShowName(kind) + "</b>" : ShowName(kind)) + Kit.DimTag + "  " + count, () =>
                {
                    show = kind;
                    ShowRows();
                    ToTop();
                }));
            }
            Open(Kit.T("Какие моды показать", "Which mods to show"), lines, 420f);
        }

        private void MoreMenu()
        {
            var lines = new List<KeyValuePair<string, Action>>
            {
                Line(Kit.T("Скопировать список модов", "Copy the mod list"), () => CopyMenu(marked.Count > 1 ? cards.Where(IsMarked).ToList() : null)),
                Line(Kit.T("Выделить все показанные", "Select all shown"), () => MarkShown(false)),
                Line(Kit.T("Перевернуть выделение", "Invert the selection"), () => MarkShown(true)),
                Line(Kit.T("Реклама в модах: ", "Ads in mods: ") + (AdGuard.On ? Kit.T("скрывается", "hidden") : Kit.T("показывается", "shown")), AdMenu),
                Line(Bootstrap.Ru ? "Switch to English" : "Сменить на русский", Bootstrap.SwitchLanguage),
                Line(Kit.T("Журнал защиты", "Protection history"), Overlay.ShowHistory),
                Line(Kit.T("Резервные копии настроек", "Settings copies"), BackupMenu),
                Line(Kit.T("Скопировать отчёт для помощи", "Copy a report for support"), Diagnostics.Copy)
            };
            if (Bootstrap.Ru)
                lines.Insert(5, Line(GameText.Allowed ? "Перевод игры: включён" : "Перевод игры: выключен", () =>
                {
                    GameText.Allowed = !GameText.Allowed;
                    MoreMenu();
                }));
            if (!SafeMode.On)
                lines.Add(Line(SafeMode.Next ? Kit.T("Не запускать игру без модов", "Do not start without mods") : Kit.T("В следующий раз без модов", "Next start without mods"), () =>
                {
                    SafeMode.Next = !SafeMode.Next;
                    DialogBoxManager.Notification(SafeMode.Next
                        ? Kit.T("Следующий запуск игры будет без модов, один раз. Моды и настройки останутся на месте.", "The next start of the game will be without mods, once. Your mods and settings stay in place.")
                        : Kit.T("Игра запустится с модами как обычно.", "The game will start with mods as usual."));
                }));
            Open(Kit.T("Моды", "Mods"), lines);
        }

        private void BackupMenu()
        {
            var lines = new List<KeyValuePair<string, Action>>
            {
                Line(Kit.T("Сделать копию сейчас", "Make a copy now"), () =>
                {
                    if (!Care.Make(Backups.Hand))
                        ModReport.Say("последняя копия уже такая же", "the last copy is already the same");
                    BackupMenu();
                })
            };
            foreach (var backup in Backups.List(Bootstrap.HomeDir))
                lines.Add(Line(Care.Name(backup), () => DialogBoxManager.Dialog(Kit.T("Вернуть настройки из этой копии? То, что стоит сейчас, тоже сохранится в копиях.", "Put these settings back? What you have now is kept as a copy too."),
                    new DialogButton(Kit.T("Вернуть", "Put back"), true, () =>
                    {
                        try
                        {
                            Care.PutBack(backup);
                        }
                        catch (Exception e)
                        {
                            Log.Warn("Settings not put back: " + e);
                            DialogBoxManager.Notification(Kit.T("Не получилось: ", "That did not work: ") + Kit.Safe(e.Message));
                        }
                        Arrange();
                        Again();
                    }),
                    new DialogButton(Kit.T("Отмена", "Cancel"), true))));
            Open(Kit.T("Резервные копии", "Settings copies"), lines, 640f, Kit.T("Здесь настройки deSwitcher, профили, избранное, свои\nкатегории и список включённых модов. Самих модов нет.", "deSwitcher settings, profiles, favourites, your own\ncategories and which mods are on. Not the mods themselves."));
        }

        private void AdMenu()
        {
            var lines = new List<KeyValuePair<string, Action>>
            {
                Line(AdGuard.On ? Kit.T("Не скрывать рекламу", "Do not hide ads") : Kit.T("Скрывать навязчивую рекламу", "Block intrusive ads"), () =>
                {
                    AdGuard.Switch(!AdGuard.On);
                    AdMenu();
                })
            };
            foreach (var mod in AdGuard.On && Profiles.Book.AdsFrom != null ? Profiles.Book.AdsFrom : new List<ModRef>())
                lines.Add(Line(Kit.T("Убрать исключение: ", "Remove the exception: ") + Kit.Safe(mod.Name), () =>
                {
                    Profiles.Book.AdsFrom = Profiles.Book.AdsFrom.Where(m => m != mod).ToList();
                    Profiles.Save();
                    AdMenu();
                }));
            Open(Kit.T("Реклама в модах", "Ads in mods"), lines, 620f, Kit.T("Обычно выключено: моды показывают всё как задумал\nавтор. Если включить, окно, которое мод открыл сам\nи где есть только ссылки на Discord, Patreon и\nподобное, видно один раз, потом оно скрывается.\nГайды и видео не скрываются.", "Off by default: mods show everything as their authors\nmade it. When on, a window a mod opened by itself,\nwith nothing but links to Discord, Patreon and the\nlike, is shown once and hidden after that. Guides\nand videos are never hidden."));
        }

        private void MarkShown(bool invert)
        {
            var shown = offRows.Cards.Concat(onRows.Cards).ToList();
            var before = new HashSet<string>(marked.Count > 0 ? marked : new HashSet<string> { selected ?? "" }, StringComparer.OrdinalIgnoreCase);
            marked.Clear();
            foreach (var card in shown)
                if (!invert || !before.Contains(card.Key))
                    marked.Add(card.Key);
            if (marked.Count > 0 && !marked.Contains(selected ?? ""))
                selected = shown.First(IsMarked).Key;
            if (marked.Count < 2)
                marked.Clear();
            profilesOpen = false;
            PaintSelection();
            ShowDetail();
        }

        private void CopyMenu(List<ModCard> chosen, bool all = false)
        {
            var from = chosen ?? cards.Where(c => !c.Held && c.Mod != null && (all || c.On)).ToList();
            void Copy(ListStyle style)
            {
                GUIUtility.systemCopyBuffer = ModListText.Build(from.Select(c => c.Ref), style);
                ModReport.Say("список скопирован, модов: " + from.Count, "the list is copied, mods: " + from.Count);
            }
            var lines = new List<KeyValuePair<string, Action>>
            {
                Line(Kit.T("Название и автор", "Name and author"), () => Copy(ListStyle.Authors)),
                Line(Kit.T("Только названия", "Names only"), () => Copy(ListStyle.Names)),
                Line(Kit.T("С версиями", "With versions"), () => Copy(ListStyle.Versions)),
                Line(Kit.T("Со ссылками", "With links"), () => Copy(ListStyle.Links)),
                Line(Kit.T("Для описания на YouTube", "For a YouTube description"), () => Copy(ListStyle.Video))
            };
            if (chosen == null)
                lines.Add(Line(all ? Kit.T("Взять только включённые", "Take only enabled mods") : Kit.T("Взять все установленные", "Take all installed mods"), () => CopyMenu(null, !all)));
            Open(chosen != null ? Kit.T("Выбранные моды: ", "Selected mods: ") + from.Count : all ? Kit.T("Все моды: ", "All mods: ") + from.Count : Kit.T("Включённые моды: ", "Enabled mods: ") + from.Count, lines);
        }

        public void Menu(ModCard card)
        {
            var targets = With(card);
            if (targets.Count == 1 && (selected != card.Key || marked.Count > 0))
            {
                selected = card.Key;
                marked.Clear();
                profilesOpen = false;
                PaintSelection();
                ShowDetail();
            }
            var lines = new List<KeyValuePair<string, Action>>();
            if (targets.Any(c => c.Mod != null && !c.On && !c.Blocked))
                lines.Add(Line(Kit.T("Включить", "Enable"), () => Switch(targets.ToArray(), c => true)));
            if (targets.Any(c => c.Mod != null && c.On))
                lines.Add(Line(Kit.T("Выключить", "Disable"), () => Switch(targets.ToArray(), c => false)));
            if (targets.Count > 1)
            {
                lines.Add(Line(Kit.T("Скопировать список", "Copy the list"), () => CopyMenu(targets)));
                lines.Add(Line(Kit.T("Снять выделение", "Clear the selection"), () =>
                {
                    marked.Clear();
                    PaintSelection();
                    ShowDetail();
                }));
                Open(Kit.T("Выбрано модов: ", "Selected mods: ") + targets.Count, lines);
                return;
            }
            if (card.Held)
                lines.Add(Line(Kit.T("Вернуть из карантина", "Put back from quarantine"), () => Return(card)));
            if (card.Info != null && card.On && ModItems.Count(card.Info.Folder) > 0)
                lines.Add(Line(Kit.T("Предметы мода в каталоге", "Items of the mod in the catalog"), () =>
                {
                    Shelves.WantedMod = card.Name;
                    DialogBoxManager.Notification(Kit.T("Откройте карту: в каталоге сразу будут предметы этого мода.", "Open a map: the catalog will show the items of this mod right away."));
                }));
            if (card.Waiting && card.Report.Verdict != null)
                lines.Add(Line(Kit.T("Решить, загружать ли мод", "Decide whether to load the mod"), () => DangerQueue.Add(card.Folder, card.Name, card.Report.Verdict)));
            if (card.Report?.Status == ModStatus.Trusted && card.Report.Verdict != null && !untrusted.Contains(card.Report.Verdict.Hash ?? ""))
                lines.Add(Line(Kit.T("Отозвать доверие", "Take the trust back"), () => Untrust(card)));
            int ads = AdGuard.HiddenOf(card.Folder);
            if (ads > 0)
                lines.Add(Line(Kit.T("Посмотреть скрытую рекламу", "See the hidden ads") + Kit.DimTag + "  " + ads, () => AdGuard.Show(card.Folder)));
            if (AdGuard.On && card.Info != null && (ads > 0 || AdGuard.Allowed(card.Info)))
                lines.Add(Line(AdGuard.Allowed(card.Info) ? Kit.T("Снова скрывать рекламу мода", "Hide the ads of this mod again") : Kit.T("Не скрывать рекламу этого мода", "Do not hide the ads of this mod"), () =>
                {
                    AdGuard.Allow(card.Info, !AdGuard.Allowed(card.Info));
                    ShowDetail();
                }));
            lines.Add(Line(Kit.T("Скопировать название", "Copy the name"), () => GUIUtility.systemCopyBuffer = ModListText.Plain(card.Name)));
            lines.Add(Line(Kit.T("Скопировать сведения", "Copy the details"), () => GUIUtility.systemCopyBuffer = ModListText.Plain(card.Name) + "\r\n" + CardText(card)));
            if (card.Folder != null)
                lines.Add(Line(Kit.T("Открыть папку", "Open folder"), () => OpenFolder(card.Folder)));
            string page = card.Page;
            if (page != null)
                lines.Add(Line(Kit.T("Страница мода", "Mod page"), () => Utils.OpenURL(page)));
            Open(Kit.Safe(card.Name), lines);
        }

        private static readonly HashSet<string> untrusted = new HashSet<string>();

        private void Untrust(ModCard card)
        {
            untrusted.Add(card.Report.Verdict.Hash ?? "");
            Protection.Revoke(card.Folder);
            Guard.Distrust(card.Report.Verdict.Hash, card.Report.Verdict.Code);
            Protection.Note(SecurityBook.Untrust, card.Name, null, card.Report.Verdict.Hash);
            DialogBoxManager.Notification(Kit.T("Доверие отозвано. При следующем запуске игры deSwitcher снова спросит про этот мод.", "The trust is taken back. deSwitcher will ask about this mod again at the next start of the game."));
            ShowDetail();
        }

        private static string CardText(ModCard card)
        {
            string facts = System.Text.RegularExpressions.Regex.Replace(Facts(card, null), "<indent=300>", ": ");
            return System.Text.RegularExpressions.Regex.Replace((card.Author == "" ? "" : Kit.T("Автор: ", "Author: ") + card.Author + "\n") + facts, "</?(indent|alpha|color|noparse|b)[^>]*>", "").Replace("\n", "\r\n");
        }
    }
}
