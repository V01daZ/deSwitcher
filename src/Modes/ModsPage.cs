using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeSwitcher.Core;
using DeSwitcher.Runtime;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeSwitcher.Modes
{
    internal sealed class ModCard
    {
        public Mod Mod;
        public CSharpModInfo Info;
        public ModReportEntry Report;
        public string Key;
        public string Name;
        public string Author = "";
        public string Folder;
        public bool On;

        public bool Blocked => Mod == null || Mod.HasErrors;
        public bool Workshop => Info != null ? Info.WorkshopItem != null : Mod != null && Mod.IsFromWorkshop();
        public string WorkshopId => Info != null ? Info.WorkshopItem : Mod?.GetWorkshopId();
    }

    internal sealed class ModsPage : MonoBehaviour
    {
        private const float Gap = 15f, RowHeight = 100f, RowGap = 8f, MinColumn = 430f, MinDetail = 700f;

        private static ModsPage instance;
        internal static Dictionary<string, List<KeyValuePair<string, Sprite>>> Items = new Dictionary<string, List<KeyValuePair<string, Sprite>>>();

        private GameObject buttonSource;
        private Sprite noThumbnail;
        private float sensitivity;
        private RectTransform root, tools, filterBox, offHead, onHead, offColumn, onColumn, split1, split2, tip, detail;
        private RectTransform offList, onList, detailTop, more;
        private TextMeshProUGUI offTitle, onTitle;
        private Button checkButton, liveButton, onlyButton;
        private TMP_InputField filter;
        private List<ModCard> cards = new List<ModCard>();
        private readonly Dictionary<string, ModRowView> rows = new Dictionary<string, ModRowView>();
        private string selected;
        private bool dirty = true;
        private string stamp = "";
        private float nextLook, checkingUntil;

        public static bool Give(ModListUiBehaviour list)
        {
            if (instance == null)
                return false;
            Destroy(instance.gameObject);
            instance = null;
            foreach (Transform child in list.transform)
                if (list.Container.IsChildOf(child))
                    child.gameObject.SetActive(true);
            return true;
        }

        public static bool Take(ModListUiBehaviour list)
        {
            if (instance != null)
            {
                instance.dirty = true;
                return true;
            }
            var entry = list.ModEntryPrefab.GetComponent<ModEntryUiBehaviour>();
            Kit.Learn(list.NoModsFoundText != null ? list.NoModsFoundText : entry.TitleText, entry.StatusText);
            var go = new GameObject("deSwitcherMods", typeof(RectTransform));
            go.layer = list.gameObject.layer;
            go.transform.SetParent(list.transform, false);
            var page = go.AddComponent<ModsPage>();
            try
            {
                page.Build(list, entry);
            }
            catch
            {
                Destroy(go);
                throw;
            }
            foreach (Transform child in list.transform)
                if (child != go.transform && list.Container.IsChildOf(child))
                    child.gameObject.SetActive(false);
            instance = page;
            return true;
        }

        private void Build(ModListUiBehaviour list, ModEntryUiBehaviour entry)
        {
            buttonSource = entry.ButtonPrefab;
            noThumbnail = entry.Thumbnail != null ? entry.Thumbnail.sprite : null;
            sensitivity = list.ScrollRect != null ? Mathf.Max(30f, list.ScrollRect.scrollSensitivity) : 60f;
            root = (RectTransform)transform;
            Kit.Place(root, Vector2.zero, Vector2.one, new Vector2(265f, 30f), new Vector2(-30f, -30f));

            tools = Part("tools");
            var line = tools.gameObject.AddComponent<HorizontalLayoutGroup>();
            line.spacing = Gap;
            line.childControlWidth = line.childControlHeight = true;
            line.childForceExpandWidth = line.childForceExpandHeight = true;
            Tool(Kit.T("Выключить все", "Disable all"), () => SetAll(c => false));
            Tool(Kit.T("Включить все", "Enable all"), () => SetAll(c => true));
            onlyButton = Tool(Kit.T("Только выбранный", "Only selected"), () => SetAll(c => c.Key == selected));
            checkButton = Tool(Kit.T("Проверить", "Check"), CheckNow);

            BuildFilter(list);

            offHead = Part("off head");
            offTitle = Kit.OneLine(offHead, "", 32f, Color.white);
            onHead = Part("on head");
            onTitle = Kit.OneLine(onHead, "", 32f, Color.white);
            offColumn = Part("off");
            onColumn = Part("on");
            offList = Column(offColumn);
            onList = Column(onColumn);
            split1 = Part("split");
            split2 = Part("split");
            Grip.Add(split1, d => Resize(d.x, false), Layout.Save, true);
            Grip.Add(split2, d => Resize(d.x, true), Layout.Save, true);
            tip = Part("tip");
            var tipText = Kit.OneLine(tip, Kit.T("Двойной клик или перетаскивание переносит мод в другой столбик", "Double-click a mod or drag it to the other column"), 22f, Kit.Dim);
            tipText.alignment = TextAlignmentOptions.MidlineRight;

            detail = Part("detail");
            var foot = Kit.Box(detail, "foot", Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 60f));
            var footLine = foot.gameObject.AddComponent<HorizontalLayoutGroup>();
            footLine.spacing = Gap;
            footLine.childControlWidth = footLine.childControlHeight = true;
            footLine.childForceExpandWidth = footLine.childForceExpandHeight = true;
            liveButton = Even(Kit.Button(foot, buttonSource, "", 21.9f, () => AutoRefresh.On = !AutoRefresh.On));
            Even(Kit.Button(foot, buttonSource, Kit.T("Документация", "Documentation"), 21.9f, () => Utils.OpenURL("https://wiki.studiominus.nl")));
            Even(Kit.Button(foot, buttonSource, Kit.T("Папка Mods", "Mods folder"), 21.9f, () => OpenFolder(Path.GetFullPath("Mods"))));
            Arrange();
        }

        private RectTransform Part(string name) => Kit.Fill(root, name);

        private Button Tool(string text, Action click) => Even(Kit.Button(tools, buttonSource, text, 21.9f, click));

        private static Button Even(Button button)
        {
            var element = button.GetComponent<LayoutElement>() ?? button.gameObject.AddComponent<LayoutElement>();
            element.ignoreLayout = false;
            element.minWidth = 0f;
            element.preferredWidth = 100f;
            element.flexibleWidth = 1f;
            element.minHeight = element.preferredHeight = -1f;
            return button;
        }

        private void BuildFilter(ModListUiBehaviour list)
        {
            filterBox = Part("filter");
            var source = list.GetComponentsInChildren<TMP_InputField>(true).FirstOrDefault();
            if (source == null)
                return;
            var box = Instantiate(source.gameObject, filterBox);
            box.SetActive(true);
            Kit.Place((RectTransform)box.transform, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-60f, 0f));
            filter = box.GetComponent<TMP_InputField>();
            filter.onValueChanged = new TMP_InputField.OnChangeEvent();
            filter.onEndEdit = new TMP_InputField.SubmitEvent();
            filter.onSubmit = new TMP_InputField.SubmitEvent();
            filter.text = "";
            if (filter.placeholder is TMP_Text hint)
                hint.text = Kit.T("поиск", "filter");
            filter.onValueChanged.AddListener(text =>
            {
                ShowRows();
                ToTop();
            });
            var side = Kit.Box(filterBox, "side", new Vector2(1f, 0f), Vector2.one, new Vector2(-60f, 0f), Vector2.zero);
            Kit.Paint(side, Kit.Panel);
            var x = Kit.Box(side, "reset", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-13.5f, -13.5f), new Vector2(13.5f, 13.5f));
            Kit.Reset(x, () => filter.text = "");
        }

        private RectTransform Column(RectTransform area)
        {
            Kit.Paint(area, Kit.Faint);
            Kit.Scroll(area, out var content, sensitivity, RowGap);
            return content;
        }

        private void Arrange()
        {
            var saved = Layout.Current;
            float width = Mathf.Max(root.rect.width, 1600f), height = root.rect.height;
            float most = Mathf.Max(MinColumn * 2f, width - MinDetail - Gap * 2f);
            float a = Mathf.Max(MinColumn, saved.Off), b = Mathf.Max(MinColumn, saved.On);
            if (a + b > most)
            {
                float k = (most - MinColumn * 2f) / Mathf.Max(1f, a + b - MinColumn * 2f);
                a = MinColumn + (a - MinColumn) * k;
                b = MinColumn + (b - MinColumn) * k;
            }
            float x2 = a + Gap, left = x2 + b, x3 = left + Gap;
            float list = 60f + Gap + 60f + Gap + 44f + Gap, tipTop = height - 34f;
            Kit.TopLeft(tools, 0f, 0f, left, 60f);
            Kit.TopLeft(filterBox, 0f, 75f, left, 60f);
            Kit.TopLeft(offHead, 0f, 150f, a, 44f);
            Kit.TopLeft(onHead, x2, 150f, b, 44f);
            Kit.TopLeft(offColumn, 0f, list, a, tipTop - Gap - list);
            Kit.TopLeft(onColumn, x2, list, b, tipTop - Gap - list);
            Kit.TopLeft(split1, a, list, Gap, tipTop - Gap - list);
            Kit.TopLeft(split2, left, 0f, Gap, height);
            Kit.TopLeft(tip, 0f, tipTop, left, 34f);
            Kit.TopLeft(detail, x3, 0f, width - x3, height);
            arranged = new Vector2(root.rect.width, height);
        }

        private Vector2 arranged;

        private void Resize(float delta, bool both)
        {
            var saved = Layout.Current;
            if (both)
            {
                float total = Mathf.Clamp(saved.Off + saved.On + delta, MinColumn * 2f, root.rect.width - MinDetail - Gap * 2f);
                float share = saved.Off / (saved.Off + saved.On);
                saved.Off = Mathf.Clamp(total * share, MinColumn, total - MinColumn);
                saved.On = total - saved.Off;
            }
            else
            {
                float total = saved.Off + saved.On;
                saved.Off = Mathf.Clamp(saved.Off + delta, MinColumn, total - MinColumn);
                saved.On = total - saved.Off;
            }
            Arrange();
        }

        private void OnPageSelected()
        {
            dirty = true;
            nextLook = 0f;
        }

        private void Update()
        {
            LauncherLook.Save();
            if (transform.lossyScale.x <= 0f)
                return;
            if (arranged != new Vector2(root.rect.width, root.rect.height))
                Arrange();
            if (Time.unscaledTime >= nextLook)
            {
                nextLook = Time.unscaledTime + 0.4f;
                string now = Stamp();
                dirty |= now != stamp;
                stamp = now;
                bool busy = ModReport.Busy || Time.unscaledTime < checkingUntil;
                Kit.Enable(checkButton, !busy);
                Kit.SetText(checkButton, busy ? Kit.T("Проверяю...", "Checking...") : Kit.T("Проверить", "Check"));
                string live = AutoRefresh.On ? Kit.T("Без перезапуска: вкл", "No restart: on") : Kit.T("Без перезапуска: выкл", "No restart: off");
                Kit.SetText(liveButton, live);
            }
            if (!dirty || (ModReport.Busy && cards.Count > 0 && Time.unscaledTime < nextBusy))
                return;
            nextBusy = Time.unscaledTime + 1f;
            dirty = false;
            Collect();
            ShowRows();
            ShowDetail();
            if (settled)
                return;
            settled = true;
            ToTop();
        }

        private bool settled;

        private void ToTop()
        {
            foreach (var column in new[] { offColumn, onColumn })
            {
                Canvas.ForceUpdateCanvases();
                column.GetComponent<ScrollRect>().verticalNormalizedPosition = 1f;
            }
        }

        private float nextBusy;

        private static string Stamp()
        {
            var report = ModReport.Snapshot();
            return report.Count + " " + ModUpdates.Count + " " + AutoRefresh.On + " " + string.Concat(report.Select(r => ModUpdates.For(r.Folder)).Where(u => u != null).Select(u => (int)u.State));
        }

        private void Collect()
        {
            var report = ModReport.Snapshot().ToDictionary(r => r.Folder, StringComparer.OrdinalIgnoreCase);
            cards = new List<ModCard>();
            foreach (var mod in ModLoaderRegistry.Mods.ToArray())
            {
                var info = mod.Info as CSharpModInfo;
                var card = new ModCard
                {
                    Mod = mod,
                    Info = info,
                    Name = mod.Info.Name ?? "",
                    Author = string.Join(", ", mod.Info.Authors ?? new string[0]),
                    Folder = info?.Folder ?? mod.File?.DirectoryName,
                    On = mod.IsEnabled
                };
                card.Key = card.Folder ?? mod.Info.Identifier ?? card.Name;
                if (card.Folder != null && report.TryGetValue(card.Folder, out card.Report))
                    report.Remove(card.Folder);
                cards.Add(card);
            }
            foreach (var entry in report.Values)
                cards.Add(new ModCard { Report = entry, Name = entry.Name ?? "", Folder = entry.Folder, Key = entry.Folder });
            cards = cards.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (selected == null || cards.All(c => c.Key != selected))
                selected = cards.FirstOrDefault(c => c.On)?.Key ?? cards.FirstOrDefault()?.Key;
        }

        private bool Hit(ModCard card)
        {
            string text = filter != null ? filter.text.Replace("\u200B", "").Trim() : "";
            return text == "" || (card.Name + " " + card.Author).IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        private void ShowRows()
        {
            foreach (var row in rows.Values)
                if (row != null)
                    Destroy(row.gameObject);
            rows.Clear();
            float off = 0f, on = 0f;
            foreach (var card in cards.Where(Hit))
            {
                rows[card.Key] = ModRowView.Create(this, card.On ? onList : offList, card, card.On ? on : off, RowHeight);
                if (card.On)
                    on += RowHeight + RowGap;
                else
                    off += RowHeight + RowGap;
            }
            offList.sizeDelta = new Vector2(offList.sizeDelta.x, Mathf.Max(0f, off - RowGap));
            onList.sizeDelta = new Vector2(onList.sizeDelta.x, Mathf.Max(0f, on - RowGap));
            int count = cards.Count(c => c.On);
            offTitle.text = Kit.T("Выключены ", "Disabled ") + Kit.DimTag + (cards.Count - count);
            onTitle.text = Kit.T("Включены ", "Enabled ") + Kit.DimTag + count;
            PaintSelection();
        }

        private void PaintSelection()
        {
            foreach (var row in rows)
                row.Value.Select(row.Key == selected);
        }

        public Sprite Thumbnail(ModCard card)
        {
            Sprite sprite = null;
            try
            {
                sprite = card.Mod?.Loader?.GetThumbnail(card.Mod);
            }
            catch (Exception e)
            {
                Log.Warn("Thumbnail of " + card.Name + " not read: " + e.Message);
            }
            return sprite != null ? sprite : noThumbnail;
        }

        public static string Source(ModCard card)
        {
            if (card.Workshop)
                return "Steam Workshop";
            if (card.Report != null && card.Report.Status == ModStatus.FromSite)
                return Kit.T("с сайта deswitchstudio.com", "from deswitchstudio.com");
            return Kit.T("папка Mods", "Mods folder");
        }

        public static bool Status(ModCard card, bool full, out string text, out Color color)
        {
            text = "";
            color = Color.white;
            var report = card.Report;
            if (report != null && report.Crashed)
                (text, color) = (Kit.T("ОТКЛЮЧЁН", "TURNED OFF"), Kit.Red);
            else if (report?.Problem == "Archive")
                (text, color) = (Kit.T("НЕ РАСПАКОВАН", "NOT UNPACKED"), Kit.Orange);
            else if (report?.Problem != null)
                (text, color) = ("MOD.JSON", Kit.Orange);
            else if (report != null && report.Status == ModStatus.Tampered)
                (text, color) = (Kit.T("ИЗМЕНЁН", "MODIFIED"), Kit.Red);
            else if (report != null && !report.Loaded && !report.Failed)
                (text, color) = (Kit.T("ОПАСНЫЙ", "DANGEROUS"), Kit.Red);
            else if (card.Blocked)
                (text, color) = (Kit.T("ОШИБКА", "ERROR"), Kit.Red);
            else if (card.Folder != null && ModUpdates.For(card.Folder) != null && !full)
                (text, color) = (Kit.T("ОБНОВЛЕНИЕ", "UPDATE"), Kit.Violet);
            else if (report != null && report.Status == ModStatus.Dangerous)
                (text, color) = (Kit.T("ОПАСНЫЙ", "DANGEROUS"), Kit.Red);
            else if (report != null && report.Status == ModStatus.Suspicious)
                (text, color) = (Kit.T("ПОДОЗРИТЕЛЬНЫЙ", "SUSPICIOUS"), Kit.Orange);
            else if (full)
                (text, color) = card.On ? (Kit.T("АКТИВЕН", "ACTIVE"), Kit.Green) : (Kit.T("ВЫКЛЮЧЕН", "INACTIVE"), Color.white);
            return text != "";
        }

        public void Choose(ModCard card)
        {
            if (selected != card.Key)
            {
                selected = card.Key;
                PaintSelection();
                ShowDetail();
            }
            Kit.Blip();
        }

        public void Move(ModCard card, bool on)
        {
            selected = card.Key;
            if (card.On != on)
                Kit.Blip();
            Set(card, on);
            Collect();
            ShowRows();
            ShowDetail();
        }

        private static void Set(ModCard card, bool on)
        {
            if (card.Mod == null || card.On == on)
                return;
            if (on && card.Blocked)
            {
                Kit.Warn();
                return;
            }
            try
            {
                if (on)
                    card.Mod.Loader.Enable(card.Mod);
                else
                    card.Mod.Loader.Disable(card.Mod);
            }
            catch (Exception e)
            {
                Log.Error("Could not switch " + card.Name + ": " + e);
            }
        }

        private void SetAll(Func<ModCard, bool> want)
        {
            foreach (var card in cards)
                if (card.Mod != null && !(card.Blocked && !card.On))
                    Set(card, want(card));
            Collect();
            ShowRows();
            ShowDetail();
        }

        private void CheckNow()
        {
            checkingUntil = Time.unscaledTime + 1.5f;
            nextLook = 0f;
            Refresher.CheckNow();
        }

        public bool Over(bool on, PointerEventData data) =>
            RectTransformUtility.RectangleContainsScreenPoint(on ? onColumn : offColumn, data.position, data.pressEventCamera);

        public RectTransform Root => root;

        private void ShowDetail()
        {
            if (detailTop != null)
                Destroy(detailTop.gameObject);
            if (more != null)
                Destroy(more.gameObject);
            detailTop = more = null;
            var card = cards.FirstOrDefault(c => c.Key == selected);
            Kit.Enable(onlyButton, card?.Mod != null && !card.Blocked);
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
            var update = card.Folder == null ? null : ModUpdates.For(card.Folder);
            if (update != null)
                x = Action(buttons, x, UpdateText(update), () =>
                {
                    if (update.State == UpdateState.Available || update.State == UpdateState.Failed)
                        ModUpdates.Start(update);
                });
            if (card.WorkshopId != null)
                x = Action(buttons, x, "Workshop", () => Utils.OpenURL("https://steamcommunity.com/sharedfiles/filedetails/?id=" + card.WorkshopId));
            if (card.Folder != null)
                Action(buttons, x, Kit.T("Открыть папку", "Open folder"), () => OpenFolder(card.Folder));

            more = Kit.Box(detail, "more", Vector2.zero, Vector2.one, new Vector2(0f, 60f + Gap), new Vector2(0f, -top - Gap));
            Kit.Paint(more, Kit.Panel);
            Kit.Scroll(more, out var content, sensitivity);
            var column = content.gameObject.AddComponent<VerticalLayoutGroup>();
            column.padding = new RectOffset(20, 14, 18, 18);
            column.spacing = 24f;
            column.childControlWidth = column.childControlHeight = true;
            column.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            Head(content, Kit.T("Подробнее", "More detailed information"));
            Kit.Text(Kit.Fill(content, "text"), Kit.Safe(Description(card)), 24f, Color.white);
            Kit.Text(Kit.Fill(content, "facts"), Facts(card, update), 24f, Color.white).lineSpacing = 18f;
            if (card.Info != null && Items.TryGetValue(card.Info.Folder, out var items) && items.Count > 0)
                ShowItems(content, items);
            Head(content, Kit.T("Без перезапуска игры", "No game restart"));
            Kit.Text(Kit.Fill(content, "live"), AutoRefresh.On
                ? Kit.T("Если мод обновится в папке или в Workshop, deSwitcher сам проверит новый код и подменит старый, пока открыто меню. Перезаходить в игру не нужно.", "If the mod is updated in its folder or in the Workshop, deSwitcher checks the new code and swaps it in while the menu is open. No need to restart the game.")
                : Kit.T("Сейчас выключено: новые и обновлённые моды появятся после перезапуска игры.", "This is off now: new and updated mods show up after a game restart."), 24f, Color.white);
        }

        private static void Head(Transform parent, string text) => Kit.Text(Kit.Fill(parent, "head"), text, 34f, Color.white);

        private static string UpdateText(ModUpdate update)
        {
            switch (update.State)
            {
                case UpdateState.Downloading: return Kit.T("Качается...", "Loading...");
                case UpdateState.Ready: return Kit.T("После перезапуска", "After restart");
                case UpdateState.Failed: return Kit.T("Ещё раз", "Try again");
                default: return Kit.T("Обновить до ", "Update to ") + update.Version;
            }
        }

        private static string Description(ModCard card)
        {
            if (card.Mod != null && card.Mod.HasErrors)
                return string.Join("\n", card.Mod.Errors);
            if (card.Report?.Crashed == true)
                return Kit.T("Этот мод дважды подряд закрыл игру, поэтому сейчас он не загружен.", "This mod closed the game twice in a row, so it is not loaded now.");
            switch (card.Report?.Problem)
            {
                case "Archive": return Kit.T("В папке Mods лежит архив. Распакуйте его, чтобы внутри папки мода был mod.json.", "There is an archive in the Mods folder. Unpack it so that the mod folder contains mod.json.");
                case "BrokenJson": return Kit.T("Файл mod.json в папке мода сломан, поэтому мод не загружен.", "The mod.json file is broken, so the mod is not loaded.");
                case "NoJson": return Kit.T("В папке нет файла mod.json. Возможно, мод распакован не до конца или лежит на папку глубже.", "There is no mod.json in the folder. The mod may be unpacked incorrectly or sit one folder deeper.");
            }
            if (card.Report != null && !card.Report.Loaded && !card.Report.Failed)
                return card.Report.Status == ModStatus.Tampered
                    ? Kit.T("Файлы этого платного мода изменены, поэтому он не загружен. Скачайте его заново под своим аккаунтом.", "The files of this paid mod were changed, so it is not loaded. Download it again under your account.")
                    : Kit.T("Проверка нашла в этом моде опасный код, поэтому он не загружен.", "The check found dangerous code in this mod, so it is not loaded.");
            string text = (card.Mod?.Info.Summary ?? "").Trim();
            return text != "" ? text : Kit.T("Автор не добавил описание.", "The author did not add a description.");
        }

        private static string Verdict(ModCard card)
        {
            if (card.Report == null)
                return Kit.T("не проверялся", "not checked");
            if (card.Report.Failed)
                return Kit.T("мод не загрузился", "the mod did not load");
            switch (card.Report.Status)
            {
                case ModStatus.FromSite: return Kit.T("проверен вручную", "checked by hand");
                case ModStatus.Trusted: return Kit.T("вы доверяете этому моду", "you trust this mod");
                case ModStatus.Suspicious: return "<color=#FF9423>" + Kit.T("код необычный, но опасного не найдено", "unusual code, nothing dangerous found") + "</color>";
                case ModStatus.Dangerous: return "<color=#FF2323>" + Kit.T("найден опасный код", "dangerous code found") + "</color>";
                case ModStatus.Clean: return Kit.T("ничего опасного не найдено", "nothing dangerous found");
                default: return "<color=#FF2323>" + Kit.T("заблокирован", "blocked") + "</color>";
            }
        }

        private static string Facts(ModCard card, ModUpdate update)
        {
            var lines = new List<string>();
            void Add(string name, string value)
            {
                if (!string.IsNullOrEmpty(value))
                    lines.Add(Kit.DimTag + name + Kit.FullTag + "<indent=300>" + value + "</indent>");
            }
            Add(Kit.T("Проверка кода", "Code check"), Verdict(card));
            Add(Kit.T("Версия мода", "Mod version"), Kit.Safe(card.Info?.Version));
            Add(Kit.T("Версия игры", "Game version"), Kit.Safe(card.Info?.GameVersion));
            Add(Kit.T("Откуда", "Source"), Source(card));
            Add(Kit.T("Папка", "Folder"), Kit.Safe(Short(card.Folder)));
            if (update != null)
                Add(Kit.T("Обновление", "Update"), Kit.T("вышла версия ", "version ") + Kit.Safe(update.Version) + Kit.T("", " is out"));
            return string.Join("\n", lines);
        }

        private static string Short(string folder)
        {
            if (folder == null)
                return null;
            string game = Path.GetFullPath(".").TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            if (folder.StartsWith(game, StringComparison.OrdinalIgnoreCase))
                return folder.Substring(game.Length);
            int at = folder.Replace('/', '\\').IndexOf("\\workshop\\", StringComparison.OrdinalIgnoreCase);
            return at >= 0 ? folder.Substring(at + 1) : folder;
        }

        private static void ShowItems(RectTransform content, List<KeyValuePair<string, Sprite>> items)
        {
            Head(content, Kit.T("Предметы ", "Items ") + Kit.DimTag + items.Count);
            var grid = Kit.Fill(content, "items").gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(147.9f, 147.9f);
            grid.spacing = new Vector2(5f, 5f);
            foreach (var item in items)
            {
                if (item.Value == null)
                    continue;
                var image = Kit.Paint(Kit.Fill(grid.transform, item.Key), Color.white, false);
                image.sprite = item.Value;
            }
        }

        private float Action(RectTransform line, float x, string text, Action click)
        {
            var button = Kit.Button(line, buttonSource, text, 21.9f, click);
            float width = Mathf.Max(157f, button.GetComponentInChildren<TextMeshProUGUI>(true).GetPreferredValues(text).x + 40f);
            Kit.TopLeft((RectTransform)button.transform, x, 0f, width, 50f);
            return x + width + 10f;
        }

        private static void OpenFolder(string folder)
        {
            try
            {
                if (Directory.Exists(folder))
                    System.Diagnostics.Process.Start("explorer.exe", "\"" + folder + "\"");
                else if (File.Exists(folder))
                    System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + folder + "\"");
            }
            catch (Exception e)
            {
                Log.Warn("Folder not opened: " + e.Message);
            }
        }

        public static void Remember(CatalogBehaviour catalog)
        {
            var spawnables = Traverse.Create(catalog).Field("spawnableByMod").GetValue() as Dictionary<SpawnableAsset, IModInfo>;
            if (spawnables == null)
                return;
            Items = spawnables.Where(p => p.Key != null && p.Value is CSharpModInfo && p.Key.VisibleInCatalog)
                .GroupBy(p => ((CSharpModInfo)p.Value).Folder)
                .ToDictionary(g => g.Key, g => g.OrderBy(p => p.Key.name).Select(p => new KeyValuePair<string, Sprite>(p.Key.name, p.Key.ViewSprite)).ToList());
        }
    }

    internal sealed class ModRowView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private ModsPage page;
        private ModCard card;
        private Image back;
        private GameObject border;
        private RectTransform ghost;
        private CanvasGroup group;
        private bool over, selected;

        public static ModRowView Create(ModsPage page, RectTransform list, ModCard card, float y, float height)
        {
            var rt = Kit.Box(list, card.Name, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -y - height), new Vector2(0f, -y));
            var row = rt.gameObject.AddComponent<ModRowView>();
            row.page = page;
            row.card = card;
            row.back = Kit.Paint(rt, Kit.Panel);
            row.group = rt.gameObject.AddComponent<CanvasGroup>();
            var thumb = Kit.Paint(Kit.Box(rt, "thumbnail", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, -42f), new Vector2(92f, 42f)), Color.white, false);
            thumb.sprite = page.Thumbnail(card);
            thumb.preserveAspect = true;
            Kit.OneLine(Kit.Box(rt, "name", Vector2.zero, Vector2.one, new Vector2(106f, 40f), new Vector2(-10f, -16f)), Kit.Safe(card.Name), 28f, Color.white, true);
            Kit.OneLine(Kit.Box(rt, "by", Vector2.zero, Vector2.one, new Vector2(106f, 12f), new Vector2(-10f, -58f)), (card.Author == "" ? "" : Kit.Safe(card.Author) + "  ·  ") + ModsPage.Source(card), 19f, Kit.Dim);
            if (ModsPage.Status(card, false, out string status, out var color))
                Kit.Chip(rt, status, color, 30f, 20f, 60f);
            var frame = Kit.Fill(rt, "frame");
            Kit.Border(frame, 2f, Kit.Line);
            row.border = frame.gameObject;
            row.Repaint();
            return row;
        }

        private void Repaint()
        {
            back.color = selected ? new Color(0f, 0f, 0f, 0.69f) : over ? Kit.PanelHover : Kit.Panel;
            border.SetActive(selected);
        }

        public void Select(bool on)
        {
            selected = on;
            Repaint();
        }

        public void OnPointerEnter(PointerEventData data)
        {
            over = true;
            Repaint();
        }

        public void OnPointerExit(PointerEventData data)
        {
            over = false;
            Repaint();
        }

        public void OnPointerClick(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left || data.dragging)
                return;
            if (data.clickCount % 2 == 0)
                page.Move(card, !card.On);
            else
                page.Choose(card);
        }

        public void OnBeginDrag(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left || card.Mod == null)
                return;
            var size = ((RectTransform)transform).rect.size;
            ghost = Kit.Box(page.Root, "ghost", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), -size / 2f, size / 2f);
            Kit.Paint(ghost, new Color(0f, 0f, 0f, 0.85f), false);
            var thumb = Kit.Paint(Kit.Box(ghost, "thumbnail", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, -42f), new Vector2(92f, 42f)), Color.white, false);
            thumb.sprite = page.Thumbnail(card);
            thumb.preserveAspect = true;
            Kit.OneLine(Kit.Box(ghost, "name", Vector2.zero, Vector2.one, new Vector2(106f, 0f), new Vector2(-10f, 0f)), Kit.Safe(card.Name), 28f, Color.white, true);
            Kit.Border(ghost, 2f, Kit.Line);
            group.alpha = 0.3f;
            OnDrag(data);
        }

        public void OnDrag(PointerEventData data)
        {
            if (ghost != null && Grip.Local(page.Root, data, out var point))
                ghost.localPosition = point;
        }

        public void OnEndDrag(PointerEventData data)
        {
            if (ghost == null)
                return;
            Destroy(ghost.gameObject);
            ghost = null;
            group.alpha = 1f;
            if (page.Over(!card.On, data))
                page.Move(card, !card.On);
        }

        private void OnDestroy()
        {
            if (ghost != null)
                Destroy(ghost.gameObject);
        }
    }
}
