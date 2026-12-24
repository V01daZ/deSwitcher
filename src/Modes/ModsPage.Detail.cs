using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeSwitcher.Core;
using DeSwitcher.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeSwitcher.Modes
{
    internal sealed partial class ModsPage
    {
        private void ShowDetail()
        {
            keptTop = profilesOpen && profileList != null ? profileList.anchoredPosition.y : 0f;
            if (detailTop != null)
                Destroy(detailTop.gameObject);
            if (more != null)
                Destroy(more.gameObject);
            detailTop = more = null;
            Kit.SetText(profilesButton, profilesOpen ? Kit.T("Закрыть", "Close") : Kit.T("Профили", "Profiles"));
            var card = cards.FirstOrDefault(c => c.Key == selected);
            Kit.SetText(onlyButton, marked.Count > 1 ? Kit.T("Только ", "Only ") + marked.Count : Kit.T("Только выбранный", "Only selected"));
            Kit.Enable(onlyButton, marked.Count > 1 || card?.Mod != null && !card.Blocked);
            if (profilesOpen)
            {
                ShowProfiles();
                return;
            }
            if (card == null)
            {
                more = Kit.Box(detail, "more", Vector2.zero, Vector2.one, new Vector2(0f, 60f + Gap), Vector2.zero);
                Kit.Paint(more, Kit.Panel);
                Kit.Text(Kit.Fill(more, "text"), Kit.T("Модов пока нет", "No mods found"), 36f, Kit.Line, TextAlignmentOptions.Center);
                return;
            }

            const float top = 400f;
            detailTop = Kit.Box(detail, "top", new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -top), Vector2.zero);
            Kit.Paint(detailTop, Kit.Panel);
            var thumb = Kit.Box(detailTop, "thumbnail", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(15f, -385f), new Vector2(385f, -15f));
            var picture = Kit.Paint(thumb, Color.white, false);
            picture.sprite = Thumbnail(card);
            picture.preserveAspect = true;
            if (Status(card, true, out string status, out var color))
                Kit.Chip(detailTop, status, color, 46.8f, 28f, 161.9f);

            var info = Kit.Box(detailTop, "info", Vector2.zero, Vector2.one, new Vector2(410f, 80f), new Vector2(-15f, -56f));
            var stack = info.gameObject.AddComponent<VerticalLayoutGroup>();
            stack.childControlWidth = stack.childControlHeight = true;
            stack.childForceExpandHeight = false;
            stack.spacing = 6f;
            var title = Kit.Text(Kit.Fill(info, "title"), Kit.Safe(card.Name), 42f, Color.white, TextAlignmentOptions.TopLeft, true);
            title.maxVisibleLines = 2;
            string by = card.Author == "" ? "" : Kit.T("автор ", "by ") + "<b>" + Kit.Safe(card.Author) + "</b>";
            if (card.Info != null && card.Info.GameVersion != "")
                by += (by == "" ? "" : "  ") + Kit.T("для ", "for ") + Kit.Safe(card.Info.GameVersion);
            Kit.Text(Kit.Fill(info, "by"), by, 20f, Kit.Dim);
            var desc = Kit.Text(Kit.Fill(info, "desc"), Kit.Safe(Description(card)), 24f, Color.white);
            desc.overflowMode = TextOverflowModes.Ellipsis;
            var room = desc.gameObject.AddComponent<LayoutElement>();
            room.flexibleHeight = 1f;
            room.minHeight = 0f;

            var buttons = Kit.Box(detailTop, "buttons", Vector2.zero, new Vector2(1f, 0f), new Vector2(410f, 15f), new Vector2(-15f, 65f));
            float x = 0f;
            if (card.Mod != null && !(card.Blocked && !card.On))
                x = Action(buttons, x, card.On ? Kit.T("Выключить", "Disable") : Kit.T("Включить", "Enable"), () => Move(card, !card.On));
            var update = card.Folder == null || card.Held ? null : ModUpdates.For(card.Folder);
            if (card.Held)
                x = Action(buttons, x, Kit.T("Вернуть", "Put back"), () => Return(card));
            if (card.Waiting && card.Report.Verdict != null)
                x = Action(buttons, x, Kit.T("Решить...", "Decide..."), () => DangerQueue.Add(card.Folder, card.Name, card.Report.Verdict));
            if (update != null)
                x = Action(buttons, x, UpdateText(update), () =>
                {
                    if (update.State == UpdateState.Available || update.State == UpdateState.Failed)
                        ModUpdates.Start(update);
                });
            if (card.Folder != null)
                x = Action(buttons, x, Kit.T("Открыть папку", "Open folder"), () => OpenFolder(card.Folder));
            string page = card.Page;
            if (page != null)
                x = Action(buttons, x, Kit.T("Страница", "Page"), () => Utils.OpenURL(page));
            Action(buttons, x, Kit.T("Ещё...", "More..."), () => Menu(card));

            more = Kit.Box(detail, "more", Vector2.zero, Vector2.one, new Vector2(0f, 60f + Gap), new Vector2(0f, -top - Gap));
            Kit.Paint(more, Kit.Panel);
            Kit.Scroll(more, out var content, sensitivity);
            var column = content.gameObject.AddComponent<VerticalLayoutGroup>();
            column.padding = new RectOffset(20, 14, 18, 18);
            column.spacing = 24f;
            column.childControlWidth = column.childControlHeight = true;
            column.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            ShowTrouble(content, card);
            Head(content, Kit.T("Подробнее", "More detailed information"));
            Kit.Text(Kit.Fill(content, "text"), Kit.Safe(card.Broken && card.Mod != null ? About(card) : Description(card)), 24f, Color.white);
            Kit.Text(Kit.Fill(content, "facts"), Facts(card, update), 24f, Color.white).lineSpacing = 18f;
            ShowTwins(content, card);
            ShowAbilities(content, card);
            var clashes = ModClashes.Of(card, twins);
            if (clashes.Count > 0)
            {
                Head(content, Kit.T("Что мешает", "What gets in the way"));
                Kit.Text(Kit.Fill(content, "clashes"), string.Join("\n\n", clashes), 24f, Color.white);
            }
            if (card.Info != null && !card.Held && !card.Broken && !card.Waiting)
                ShowItems(content, card);
            Head(content, Kit.T("Без перезапуска игры", "No game restart"));
            Kit.Text(Kit.Fill(content, "live"), AutoRefresh.On
                ? Kit.T("Если мод обновится в папке или в Workshop, deSwitcher сам проверит новый код и подменит старый, пока открыто меню. Перезаходить в игру не нужно.", "If the mod is updated in its folder or in the Workshop, deSwitcher checks the new code and swaps it in while the menu is open. No need to restart the game.")
                : Kit.T("Сейчас выключено: новые и обновлённые моды появятся после перезапуска игры.", "This is off now: new and updated mods show up after a game restart."), 24f, Color.white);
        }

        private string technicalOf;

        private void ShowTrouble(RectTransform content, ModCard card)
        {
            var trouble = Troubles.Of(card);
            if (trouble == null)
                return;
            bool ru = Bootstrap.Ru, open = technicalOf == card.Key;
            Head(content, card.Broken ? Kit.T("Почему не загрузился", "Why it did not load") : Kit.T("Ошибка при запуске", "Error while starting"));
            Kit.Text(Kit.Fill(content, "trouble"), Kit.Safe(ModTroubles.Short(trouble.Kind, trouble.What, ru)) + "\n\n" + Kit.DimTag + Kit.T("Что сделать", "What to do") + Kit.FullTag + "\n" + ModTroubles.Advice(trouble.Kind, ru), 24f, Color.white);
            var line = ButtonLine(content);
            float x = Action(line, 0f, open ? Kit.T("Скрыть технические подробности", "Hide technical details") : Kit.T("Показать технические подробности", "Show technical details"), () =>
            {
                technicalOf = open ? null : card.Key;
                ShowDetail();
            });
            Action(line, x, Kit.T("Скопировать ошибку", "Copy error"), () =>
            {
                GUIUtility.systemCopyBuffer = Troubles.ForAuthor(card);
                ModReport.Say("ошибка скопирована", "the error is copied");
            });
            if (!open)
                return;
            string text = Troubles.Technical(card);
            Kit.Text(Kit.Fill(content, "technical"), Kit.Safe(text.Length > 4000 ? text.Substring(0, 4000) + "..." : text), 20f, Kit.Dim);
        }

        private static void ShowAbilities(RectTransform content, ModCard card)
        {
            var rules = Rules(card);
            if (rules.Count == 0)
                return;
            bool ru = Bootstrap.Ru;
            Head(content, Kit.T("Что нашлось в коде", "What was found in the code"));
            string text = "";
            var seen = Protection.Seen(card.Folder);
            if (seen?.Added != null && seen.Hash == card.Report.Verdict.Hash)
                text = "<color=#FF9423>" + Kit.T("Новое после обновления", "New after the update") + (string.IsNullOrEmpty(seen.From) ? "" : Kit.T(" с версии ", " from version ") + Kit.Safe(seen.From)) + ": " + Abilities.List(seen.Added, ru) + "</color>\n\n";
            text += string.Join("\n", rules.Select(r => "<b>" + Kit.Safe(Abilities.Name(r, ru)) + "</b>\n" + Kit.DimTag + Abilities.Why(r, ru) + Kit.FullTag));
            text += "\n\n" + Kit.DimTag + Kit.T("Это проверка кода до запуска. Возможности загруженного мода deSwitcher не ограничивает.", "This is a check of the code before it runs. deSwitcher does not limit what a loaded mod can do.") + Kit.FullTag;
            Kit.Text(Kit.Fill(content, "abilities"), text, 24f, Color.white);
        }

        private void ShowTwins(RectTransform content, ModCard card)
        {
            foreach (var twin in twins.Where(t => !t.SameId))
            {
                bool kept = string.Equals(twin.Kept.Folder, card.Folder, StringComparison.OrdinalIgnoreCase);
                if (!kept && !string.Equals(twin.Other.Folder, card.Folder, StringComparison.OrdinalIgnoreCase))
                    continue;
                var other = kept ? twin.Other : twin.Kept;
                var better = ModTwins.Better(twin);
                Head(content, Kit.T("Вторая копия", "Second copy"));
                string text = Kit.DimTag + Kit.T("Где лежит", "Where") + Kit.FullTag + "<indent=300>" + ItemSource.Place(other) + "</indent>\n"
                    + Kit.DimTag + Kit.T("Папка", "Folder") + Kit.FullTag + "<indent=300>" + Kit.Safe(Short(other.Folder)) + "</indent>\n"
                    + Kit.DimTag + Kit.T("Версия", "Version") + Kit.FullTag + "<indent=300>" + Kit.Safe(other.Version) + (twin.Identical ? Kit.T(", файлы те же самые", ", the files are the same") : "") + "</indent>\n\n"
                    + (twin.BothOn ? Kit.T("Включены обе копии, поэтому предметы могут двоиться. ", "Both copies are on, so items can appear twice. ") : Kit.T("Работает только одна копия, это не ошибка. ", "Only one copy runs, this is not an error. "))
                    + (better == null ? "" : Kit.T("Лучше оставить ту, что в ", "Better keep the one in ") + (better.WorkshopItem != null ? "Steam Workshop" : Kit.T("папке Mods", "the Mods folder"))
                        + (VersionText.Compare(twin.Kept.Version, twin.Other.Version) is int v && v != 0 ? Kit.T(": она новее.", ": it is newer.") : better.WorkshopItem != null ? Kit.T(": она обновляется сама.", ": it updates by itself.") : "."));
                Kit.Text(Kit.Fill(content, "twin"), text, 24f, Color.white).lineSpacing = 10f;
                var line = Kit.Fill(content, "twin buttons");
                line.gameObject.AddComponent<LayoutElement>().minHeight = 50f;
                float x = 0f;
                var second = cards.FirstOrDefault(c => string.Equals(c.Folder, other.Folder, StringComparison.OrdinalIgnoreCase));
                if (twin.BothOn && second != null)
                    x = Action(line, x, Kit.T("Выключить вторую копию", "Turn the second copy off"), () => Switch(new List<ModCard> { second }, c => false));
                Action(line, x, Kit.T("Открыть её папку", "Open its folder"), () => OpenFolder(other.Folder));
            }
        }

        private void Return(ModCard card)
        {
            try
            {
                Held.Back(card.Folder);
                show = Show.All;
                CheckNow();
            }
            catch (Exception e)
            {
                Log.Warn("Not returned from quarantine: " + e.Message);
                DialogBoxManager.Notification(Kit.T("Не получилось вернуть мод: ", "The mod was not put back: ") + Kit.Safe(e.Message));
            }
            Again();
        }
    }
}
