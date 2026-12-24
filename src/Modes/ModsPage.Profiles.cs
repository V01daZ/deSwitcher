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
        private bool profilesOpen;
        private string profileId, profileNote;
        private RectTransform profileList;
        private float keptTop;

        private void ToggleProfiles()
        {
            profilesOpen = !profilesOpen;
            profileNote = null;
            PaintSelection();
            ShowDetail();
        }

        private List<ModCard> Switchable => cards.Where(c => c.Mod != null && !c.Held).ToList();

        private IEnumerable<ModRef> NowOn => cards.Where(c => c.On && c.Mod != null).Select(c => c.Ref);

        private bool IsNow(ModProfile profile, List<ModCard> mods)
        {
            var refs = mods.Select(c => c.Ref).ToList();
            var want = new HashSet<int>(ModPack.Compare(profile.Mods, refs).Where(l => !l.Missing && !mods[l.Index].Blocked).Select(l => l.Index));
            for (int i = 0; i < mods.Count; i++)
                if (mods[i].On != want.Contains(i))
                    return false;
            return true;
        }

        private void ShowProfiles()
        {
            var book = Profiles.Book;
            var mods = Switchable;
            float top = more != null ? 0f : keptTop;
            more = Kit.Box(detail, "more", Vector2.zero, Vector2.one, new Vector2(0f, 60f + Gap), Vector2.zero);
            Kit.Paint(more, Kit.Panel);
            Kit.Scroll(more, out var content, sensitivity);
            var column = content.gameObject.AddComponent<VerticalLayoutGroup>();
            column.padding = new RectOffset(20, 14, 18, 18);
            column.spacing = 14f;
            column.childControlWidth = column.childControlHeight = true;
            column.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            Head(content, Kit.T("Профили", "Profiles"));
            Kit.Text(Kit.Fill(content, "about"), Kit.T("Профиль помнит, какие моды включены. Сделайте один для войны, другой для стройки и меняйте их одной кнопкой.", "A profile remembers which mods are on. Make one for war, another for building, and switch with one button."), 24f, Kit.Dim);
            var line = ButtonLine(content);
            float x = Action(line, 0f, Kit.T("Сохранить включённые сейчас", "Save what is on now"), () =>
            {
                if (!StillLoading())
                    AskProfile(null, NowOn.ToList());
            });
            Action(line, x, Kit.T("Загрузить чужой", "Load a shared one"), ImportMenu);
            if (book.Before != null)
                Action(ButtonLine(content), 0f, Kit.T("Вернуть, как было до профиля", "Undo the last switch"), () => Apply(null, book.Before));
            if (profileNote != null)
                Kit.Text(Kit.Fill(content, "note"), profileNote, 24f, Color.white);

            foreach (var profile in book.Profiles)
            {
                bool now = IsNow(profile, mods), opened = profile.Id == profileId;
                var compared = ModPack.Compare(profile.Mods, mods.Select(c => c.Ref).ToList());
                int missing = compared.Count(l => l.Missing);
                var row = Kit.Fill(content, "profile");
                row.gameObject.AddComponent<LayoutElement>().minHeight = 70f;
                var label = Kit.Push(row, "", 26f, () =>
                {
                    profileId = opened ? null : profile.Id;
                    profileNote = null;
                    ShowDetail();
                });
                label.alignment = TextAlignmentOptions.Left;
                label.enableWordWrapping = false;
                label.overflowMode = TextOverflowModes.Ellipsis;
                label.rectTransform.offsetMin = new Vector2(20f, 0f);
                label.text = Kit.Safe(profile.Name) + Kit.DimTag + "   " + Kit.T("модов: ", "mods: ") + profile.Mods.Count
                    + (missing > 0 ? Kit.T(", нет у вас: ", ", you do not have: ") + missing : "") + (now ? Kit.FullTag + "<color=#5AFF23>   " + Kit.T("включён", "active") + "</color>" : "");
                if (opened)
                    ShowProfile(content, profile, compared, mods, now);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, Mathf.Clamp(top, 0f, Mathf.Max(0f, content.rect.height - more.rect.height)));
            profileList = content;
        }

        private static RectTransform ButtonLine(Transform content)
        {
            var line = Kit.Fill(content, "buttons");
            line.gameObject.AddComponent<LayoutElement>().minHeight = 50f;
            return line;
        }

        private void ShowProfile(RectTransform content, ModProfile profile, List<PackLine> compared, List<ModCard> mods, bool now)
        {
            var line = ButtonLine(content);
            float x = 0f;
            if (!now)
            {
                x = Action(line, x, Kit.T("Включить профиль", "Switch to this profile"), () => Apply(profile, profile.Mods));
                x = Action(line, x, Kit.T("Записать текущие моды", "Save current mods here"), () =>
                {
                    if (StillLoading())
                        return;
                    var missing = compared.Where(l => l.Missing || mods[l.Index].Blocked).Select(l => l.Wanted).ToList();
                    profile.Mods = ModPack.Tidy(NowOn.Concat(missing));
                    Profiles.Save();
                    ShowDetail();
                });
            }
            Action(line, x, Kit.T("Ещё...", "More..."), () => ProfileMenu(profile));
            const int most = 150;
            foreach (var item in compared.OrderBy(l => l.Missing ? 0 : l.OtherVersion ? 1 : 2).ThenBy(l => l.Wanted.Name, StringComparer.CurrentCultureIgnoreCase).Take(most))
            {
                var card = item.Missing ? null : mods[item.Index];
                string state = item.Missing ? "<color=#FF9423>" + Kit.T("не установлен", "not installed") + "</color>"
                    : card.Blocked ? "<color=#FF2323>" + Kit.T("не загружается", "does not load") + "</color>"
                    : (card.On ? Kit.T("включён", "on") : Kit.T("выключен", "off")) + (item.OtherVersion ? "<color=#FF9423>" + Kit.T(", у вас версия ", ", you have version ") + Kit.Safe(card.Ref.Version) + Kit.T(", в профиле ", ", the profile has ") + Kit.Safe(item.Wanted.Version) + "</color>" : "");
                string text = Kit.Safe(item.Wanted.Name) + (item.Wanted.Author == null ? "" : Kit.DimTag + "  " + Kit.Safe(item.Wanted.Author) + Kit.FullTag) + "  -  " + state;
                string page = item.Wanted.Page;
                if (!item.Missing || page == null)
                {
                    Kit.Text(Kit.Fill(content, "mod"), text, 22f, Color.white);
                    continue;
                }
                var row = Kit.Fill(content, "missing");
                row.gameObject.AddComponent<LayoutElement>().minHeight = 48f;
                var label = Kit.Push(row, text + Kit.DimTag + Kit.T("  открыть страницу", "  open the page"), 22f, () => Utils.OpenURL(page));
                label.alignment = TextAlignmentOptions.Left;
                label.fontStyle = FontStyles.Normal;
                label.enableWordWrapping = false;
                label.overflowMode = TextOverflowModes.Ellipsis;
                label.rectTransform.offsetMin = new Vector2(14f, 0f);
            }
            if (compared.Count > most)
                Kit.Text(Kit.Fill(content, "rest"), "+" + (compared.Count - most), 22f, Kit.Dim);
        }

        private void Apply(ModProfile profile, List<ModRef> want)
        {
            if (StillLoading())
                return;
            var mods = Switchable;
            var lines = ModPack.Compare(want, mods.Select(c => c.Ref).ToList());
            var on = new HashSet<ModCard>(lines.Where(l => !l.Missing).Select(l => mods[l.Index]));
            var off = mods.Where(c => c.On && !on.Contains(c) && c.Loaded?.Assembly != null).Select(c => c.Loaded).ToList();
            int blocked = on.Count(c => c.Blocked), missing = lines.Count(l => l.Missing);
            Care.Make(Backups.Profile);
            Profiles.Book.Before = profile == null ? null : NowOn.ToList();
            foreach (var card in mods)
                if (!card.Blocked || card.On)
                    Set(card, on.Contains(card));
            Profiles.Save();
            var patched = off.Count == 0 ? null : ModClashes.Patched();
            var stuck = off.Where(m => patched.Contains(m.Assembly)).Select(m => m.Info.Name).ToList();
            var notes = new List<string>();
            if (stuck.Count > 0)
                notes.Add(Kit.T("Эти моды выключатся полностью после перезапуска игры: ", "These mods turn off completely after the game restarts: ") + Kit.Safe(string.Join(", ", stuck.Take(6))) + (stuck.Count > 6 ? " +" + (stuck.Count - 6) : "") + ".");
            if (missing > 0)
                notes.Add(Kit.T("Нет у вас, поэтому не включены: ", "Not installed, so not turned on: ") + missing + ".");
            if (blocked > 0)
                notes.Add(Kit.T("Не загружаются из-за ошибки или защиты: ", "Do not load because of an error or protection: ") + blocked + ".");
            profileNote = notes.Count == 0 ? null : string.Join("\n", notes);
            Again();
        }

        private void ProfileMenu(ModProfile profile) => Open(Kit.Safe(profile.Name), new List<KeyValuePair<string, Action>>
        {
            Line(Kit.T("Скопировать код для друга", "Copy a code for a friend"), () =>
            {
                ModUpdates.LoadZlib();
                GUIUtility.systemCopyBuffer = ModPack.ToCode(profile);
                profileNote = Kit.T("Код скопирован. Друг вставит его через \"Загрузить чужой\". Самих модов в коде нет, только названия и ссылки.", "The code is copied. A friend pastes it with \"Load a shared one\". It holds no mods, only names and links.");
                ShowDetail();
            }),
            Line(Kit.T("Сохранить в файл", "Save to a file"), () =>
            {
                try
                {
                    FolderWindow.Open(Profiles.Export(profile));
                }
                catch (Exception e)
                {
                    Log.Warn("Profile not exported: " + e.Message);
                    DialogBoxManager.Notification(Kit.T("Файл не сохранён: ", "The file was not saved: ") + Kit.Safe(e.Message));
                }
            }),
            Line(Kit.T("Скопировать список модов", "Copy the mod list"), () =>
            {
                GUIUtility.systemCopyBuffer = ModListText.Build(profile.Mods, ListStyle.Links);
                ModReport.Say("список скопирован", "the list is copied");
            }),
            Line(Kit.T("Переименовать", "Rename"), () => AskProfile(profile, null)),
            Line(Kit.T("Сделать копию", "Duplicate"), () =>
            {
                profileId = Profiles.Book.Add(profile.Name, profile.Mods).Id;
                Profiles.Save();
                ShowDetail();
            }),
            Line(Kit.T("Удалить профиль", "Delete the profile"), () => DialogBoxManager.Dialog(Kit.T("Удалить профиль \"", "Delete the profile \"") + Kit.Safe(profile.Name) + Kit.T("\"? Сами моды останутся.", "\"? The mods stay."),
                new DialogButton(Kit.T("Удалить", "Delete"), true, () =>
                {
                    Care.Make(Backups.Delete);
                    Profiles.Book.Profiles.Remove(profile);
                    Profiles.Save();
                    ShowDetail();
                }),
                new DialogButton(Kit.T("Отмена", "Cancel"), true)))
        });

        private void ImportMenu()
        {
            var lines = new List<KeyValuePair<string, Action>>
            {
                Line(Kit.T("Вставить скопированный код", "Paste a copied code"), () => Import(GUIUtility.systemCopyBuffer))
            };
            foreach (string file in Profiles.Files().Take(30))
                lines.Add(Line(Kit.Safe(Path.GetFileNameWithoutExtension(file)), () =>
                {
                    string text = null;
                    try
                    {
                        if (new FileInfo(file).Length < 4 * 1024 * 1024)
                            text = File.ReadAllText(file);
                    }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                    {
                        Log.Warn("Profile file not read: " + e.Message);
                    }
                    Import(text);
                }));
            lines.Add(Line(Kit.T("Открыть папку с файлами", "Open the folder with files"), () =>
            {
                Directory.CreateDirectory(Profiles.Folder);
                OpenFolder(Profiles.Folder);
            }));
            Open(Kit.T("Чужой профиль", "Shared profile"), lines, 480f, Kit.T("Из кода или из файла", "From a code or a file"));
        }

        private void Import(string text)
        {
            ModUpdates.LoadZlib();
            var pack = ModPack.Read(text);
            if (pack == null)
            {
                Kit.Warn();
                DialogBoxManager.Notification(Kit.T("Здесь нет профиля. Скопируйте код целиком, он начинается с DSW1.", "There is no profile here. Copy the whole code, it starts with DSW1."));
                return;
            }
            profileId = Profiles.Book.Add(pack.Name, pack.Mods).Id;
            Profiles.Save();
            profileNote = Kit.T("Профиль добавлен. Ничего не включено и не скачано, пока вы сами не нажмёте.", "The profile is added. Nothing is turned on or downloaded until you press it.");
            ShowDetail();
        }

        private void AskProfile(ModProfile profile, List<ModRef> mods)
        {
            DialogBox dialog = null;
            dialog = DialogBoxManager.TextEntry(Kit.T("Название профиля", "Profile name"), profile?.Name ?? "",
                new DialogButton(Kit.T("Отмена", "Cancel"), true),
                new DialogButton(Kit.T("Готово", "Done"), true, () =>
                {
                    string name = (dialog.EnteredText ?? "").Replace("\u200B", "").Trim();
                    if (name == "" || Profiles.Book.NameTaken(name, profile))
                    {
                        Kit.Warn();
                        DialogBoxManager.Notification(name == "" ? Kit.T("Название пустое.", "The name is empty.") : Kit.T("Такой профиль уже есть.", "This profile already exists."));
                        return;
                    }
                    if (profile != null)
                        profile.Name = name.Length > 40 ? name.Substring(0, 40).Trim() : name;
                    else
                        profileId = Profiles.Book.Add(name, mods).Id;
                    Profiles.Save();
                    ShowDetail();
                }));
        }
    }
}
