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
    internal sealed partial class ModsPage : MonoBehaviour
    {
        internal const float RowHeight = 100f, RowGap = 8f;
        private const float Gap = 15f, MinColumn = 430f, MinDetail = 700f;

        private static ModsPage instance;
        internal static string Wanted;
        internal static Dictionary<string, int> Categories = new Dictionary<string, int>();
        internal static Dictionary<string, List<KeyValuePair<string, Sprite>>> Items = new Dictionary<string, List<KeyValuePair<string, Sprite>>>();

        private GameObject buttonSource;
        private Sprite noThumbnail;
        private float sensitivity;
        private RectTransform root, tools, filterBox, offHead, onHead, offColumn, onColumn, split1, split2, tip, detail;
        private RectTransform detailTop, more;
        private TextMeshProUGUI offTitle, onTitle;
        private Button waitButton, checkButton, liveButton, onlyButton, sortButton, showButton, profilesButton;
        private TMP_InputField filter;
        private List<ModCard> cards = new List<ModCard>();
        private RowList offRows, onRows;
        private string selected;
        private bool dirty = true;
        private string stamp = "";
        private float nextLook, checkingUntil;

        private ModListUiBehaviour home;

        public static void Renew()
        {
            if (instance == null)
                return;
            var list = instance.home;
            Wanted = instance.selected;
            Destroy(instance.gameObject);
            instance = null;
            Take(list);
        }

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
            go.AddComponent<Untouched>();
            var page = go.AddComponent<ModsPage>();
            page.home = list;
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
            canvas = (RectTransform)GetComponentInParent<Canvas>().rootCanvas.transform;
            Tool(Kit.T("Выключить все", "Disable all"), () => SetAll(c => false));
            Tool(Kit.T("Включить все", "Enable all"), () => SetAll(c => true));
            onlyButton = Tool(Kit.T("Только выбранный", "Only selected"), () => SetAll(IsChosen));
            profilesButton = Tool(Kit.T("Профили", "Profiles"), ToggleProfiles);
            checkButton = Tool(Kit.T("Обновить список", "Refresh list"), CheckNow);
            Tool(Kit.T("Ещё...", "More..."), MoreMenu);

            BuildFilter(list);

            offHead = Part("off head");
            offTitle = Kit.OneLine(offHead, "", 32f, Color.white);
            waitButton = Kit.Button(offHead, buttonSource, "", 21.9f, () => cards.Where(Undecided).ToList().ForEach(c => DangerQueue.Add(c.Folder, c.Name, c.Report.Verdict)));
            var element = waitButton.GetComponent<LayoutElement>();
            if (element != null)
                element.ignoreLayout = true;
            Kit.Place((RectTransform)waitButton.transform, new Vector2(1f, 0f), Vector2.one, new Vector2(-250f, 2f), new Vector2(0f, -2f));
            onHead = Part("on head");
            onTitle = Kit.OneLine(onHead, "", 32f, Color.white);
            offColumn = Part("off");
            onColumn = Part("on");
            offRows = Column(offColumn);
            onRows = Column(onColumn);
            split1 = Part("split");
            split2 = Part("split");
            Grip.Add(split1, d => Resize(d.x, false), Layout.Save, true);
            Grip.Add(split2, d => Resize(d.x, true), Layout.Save, true);
            tip = Part("tip");
            var tipText = Kit.OneLine(tip, Kit.T("Двойной клик или перетаскивание переносит мод. Ctrl и Shift выделяют несколько, правая кнопка - меню", "Double-click or drag moves a mod. Ctrl and Shift select several, right-click opens a menu"), 22f, Kit.Dim);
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
            element.preferredWidth = button.GetComponentInChildren<TextMeshProUGUI>(true).GetPreferredValues().x + 30f;
            element.flexibleWidth = 1f;
            element.minHeight = element.preferredHeight = -1f;
            return button;
        }

        private void BuildFilter(ModListUiBehaviour list)
        {
            filterBox = Part("filter");
            sortButton = Side(-FilterSide + Gap, SortMenu);
            showButton = Side(-(FilterSide - Gap * 2f) / 2f, ShowMenu);
            var source = list.GetComponentsInChildren<TMP_InputField>(true).FirstOrDefault();
            if (source == null)
                return;
            var box = Instantiate(source.gameObject, filterBox);
            box.SetActive(true);
            Kit.Place((RectTransform)box.transform, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-FilterSide - 60f, 0f));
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
            var side = Kit.Box(filterBox, "side", new Vector2(1f, 0f), Vector2.one, new Vector2(-FilterSide - 60f, 0f), new Vector2(-FilterSide, 0f));
            Kit.Paint(side, Kit.Panel);
            var x = Kit.Box(side, "reset", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-13.5f, -13.5f), new Vector2(13.5f, 13.5f));
            Kit.Reset(x, () => filter.text = "");
        }

        private const float FilterSide = 430f;

        private Button Side(float x, Action click)
        {
            var button = Kit.Button(filterBox, buttonSource, "", 21.9f, click);
            var element = button.GetComponent<LayoutElement>();
            if (element != null)
                element.ignoreLayout = true;
            Kit.Place((RectTransform)button.transform, new Vector2(1f, 0f), Vector2.one, new Vector2(x, 0f), new Vector2(x + (FilterSide - Gap * 2f) / 2f, 0f));
            return button;
        }

        private RowList Column(RectTransform area)
        {
            Kit.Paint(area, Kit.Faint);
            var scroll = Kit.Scroll(area, out var content, sensitivity, RowGap);
            return new RowList(this, scroll, content);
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
            Canvas.ForceUpdateCanvases();
            offRows.Refresh();
            onRows.Refresh();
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
            {
                ClosePopup();
                return;
            }
            if (popup != null && Popup.Leaves(popup, canvas, true))
                ClosePopup();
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
                Kit.SetText(checkButton, busy ? Kit.T("Обновляю...", "Refreshing...") : Kit.T("Обновить список", "Refresh list"));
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
            Canvas.ForceUpdateCanvases();
            offRows.ToTop();
            onRows.ToTop();
        }

        private float nextBusy;
        private readonly HashSet<string> marked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private List<ModTwin> twins = new List<ModTwin>();

        private static string Stamp()
        {
            var report = ModReport.Snapshot();
            return report.Count + " " + Protection.Choices + " " + report.Count(r => r.Status == ModStatus.Blocked) + " " + SafeMode.On + " " + RegistryMode.LoadedCount + " " + report.Count(r => r.Loaded) + " " + ModFacts.Version + " " + ModUpdates.Count + " " + AutoRefresh.On + " " + string.Concat(report.Select(r => ModUpdates.For(r.Folder)).Where(u => u != null).Select(u => (int)u.State));
        }

        private void Collect()
        {
            twins = ModTwins.All();
            var doubled = new HashSet<string>(twins.Where(t => !t.SameId).SelectMany(t => new[] { t.Kept.Folder, t.Other.Folder }), StringComparer.OrdinalIgnoreCase);
            cards = Troubles.Cards();
            foreach (var card in cards)
            {
                var info = card.Info;
                card.Key = card.Folder ?? card.Mod?.Info.Identifier ?? card.Name;
                card.Twin = card.Mod != null && card.Folder != null && doubled.Contains(card.Folder);
                card.BothOn = card.Twin && info != null && twins.Any(t => t.BothOn && !t.SameId && (t.Kept == info || t.Other == info));
                card.Ref = info != null ? ItemSource.Ref(info) : new ModRef { Name = card.Name, Author = card.Author, Version = card.Mod?.Info.Version, Workshop = card.Mod?.GetWorkshopId() };
            }
            foreach (var info in Held.List())
                cards.Add(new ModCard { Held = true, Info = info, Name = info.Name, Author = string.Join(", ", info.Authors), Folder = info.Folder, Key = info.Folder, Ref = ItemSource.Ref(info) });
            if (show != Show.All && !cards.Any(c => Fits(c, show)))
                show = Show.All;
            if (Sort == "size" || Sort == "installed" || Sort == "updated")
                ModFacts.Learn(cards);
            Order();
            marked.RemoveWhere(k => cards.All(c => c.Key != k));
            if (Wanted != null && cards.Any(c => c.Key == Wanted))
            {
                selected = Wanted;
                marked.Clear();
            }
            Wanted = null;
            if (selected == null || cards.All(c => c.Key != selected))
                selected = cards.FirstOrDefault(c => c.On)?.Key ?? cards.FirstOrDefault(c => !c.Held)?.Key;
        }

        private bool Hit(ModCard card)
        {
            if (!Fits(card, show))
                return false;
            string text = filter != null ? filter.text.Replace("\u200B", "").Trim() : "";
            return text == "" || (card.Name + " " + card.Author).IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        private static bool Undecided(ModCard card) => card.Waiting && card.Folder != null && card.Report.Verdict != null;

        private void ShowRows()
        {
            int undecided = cards.Count(Undecided);
            waitButton.gameObject.SetActive(undecided > 0);
            Kit.SetText(waitButton, Kit.T("Не разрешены: ", "Not allowed: ") + undecided);
            var hit = cards.Where(Hit).ToList();
            offRows.Set(hit.Where(c => !c.On).ToList());
            onRows.Set(hit.Where(c => c.On).ToList());
            int count = cards.Count(c => c.On);
            offTitle.text = Kit.T("Выключены ", "Disabled ") + Kit.DimTag + (cards.Count(c => !c.Held) - count);
            onTitle.text = Kit.T("Включены ", "Enabled ") + Kit.DimTag + count;
            Kit.SetText(sortButton, SortName(Sort));
            Kit.SetText(showButton, ShowName(show));
        }

        private void PaintSelection()
        {
            offRows.Paint();
            onRows.Paint();
        }

        public bool IsMain(ModCard card) => card.Key == selected && !profilesOpen;

        public bool IsMarked(ModCard card) => marked.Contains(card.Key);

        private bool IsChosen(ModCard card) => marked.Count > 1 ? marked.Contains(card.Key) : card.Key == selected;

        public List<ModCard> With(ModCard card) => marked.Count > 1 && marked.Contains(card.Key) ? cards.Where(IsMarked).ToList() : new List<ModCard> { card };

        public void Mark(ModCard card, bool range)
        {
            if (marked.Count == 0 && selected != null)
                marked.Add(selected);
            var list = card.On ? onRows.Cards : offRows.Cards;
            int from = range ? list.FindIndex(c => c.Key == selected) : -1, to = list.FindIndex(c => c.Key == card.Key);
            if (from >= 0 && to >= 0)
                for (int i = Math.Min(from, to); i <= Math.Max(from, to); i++)
                    marked.Add(list[i].Key);
            else if (!marked.Remove(card.Key))
                marked.Add(card.Key);
            if (!range)
                selected = marked.Contains(card.Key) || marked.Count == 0 ? card.Key : cards.First(IsMarked).Key;
            if (marked.Count < 2)
                marked.Clear();
            profilesOpen = false;
            PaintSelection();
            ShowDetail();
            Kit.Blip();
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
            if (card.Info != null)
                return ItemSource.Place(card.Info);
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
            else if (card.Held)
                (text, color) = (Kit.T("В КАРАНТИНЕ", "QUARANTINED"), Kit.Orange);
            else if (report?.Problem == "Archive")
                (text, color) = (Kit.T("НЕ РАСПАКОВАН", "NOT UNPACKED"), Kit.Orange);
            else if (report?.Problem != null)
                (text, color) = ("MOD.JSON", Kit.Orange);
            else if (report != null && report.Status == ModStatus.Tampered)
                (text, color) = (Kit.T("ИЗМЕНЁН", "MODIFIED"), Kit.Red);
            else if (card.Waiting && report.Status == ModStatus.Blocked)
                (text, color) = (Kit.T("УГРОЗА", "THREAT"), Kit.Red);
            else if (card.Waiting)
                (text, color) = Protection.KeptOff(report.Verdict?.Hash) ? (Kit.T("НЕ РАЗРЕШЁН", "NOT ALLOWED"), Kit.Orange) : (Kit.T("РЕШИТЕ", "DECIDE"), Kit.Orange);
            else if (card.Blocked)
                (text, color) = (Kit.T("ОШИБКА", "ERROR"), Kit.Red);
            else if (card.Stumbled && card.On)
                (text, color) = (Kit.T("ОШИБКА ЗАПУСКА", "START ERROR"), Kit.Orange);
            else if (SafeMode.On && card.On && full)
                (text, color) = (Kit.T("НЕ ЗАГРУЖЕН", "NOT LOADED"), Color.white);
            else if (card.Folder != null && ModUpdates.For(card.Folder) != null && !full)
                (text, color) = (Kit.T("ОБНОВЛЕНИЕ", "UPDATE"), Kit.Violet);
            else if (report != null && report.Status == ModStatus.Dangerous)
                (text, color) = (Kit.T("РИСК", "RISK"), Kit.Orange);
            else if (report != null && report.Status == ModStatus.Suspicious)
                (text, color) = (Kit.T("ВНИМАНИЕ", "ATTENTION"), Kit.Yellow);
            else if (card.BothOn && !full)
                (text, color) = (Kit.T("КОПИЯ", "COPY"), Kit.Orange);
            else if (full)
                (text, color) = card.On ? (Kit.T("АКТИВЕН", "ACTIVE"), Kit.Green) : (Kit.T("ВЫКЛЮЧЕН", "INACTIVE"), Color.white);
            return text != "";
        }

        public void Choose(ModCard card)
        {
            if (selected != card.Key || marked.Count > 0 || profilesOpen)
            {
                selected = card.Key;
                marked.Clear();
                profilesOpen = false;
                PaintSelection();
                ShowDetail();
            }
            Kit.Blip();
        }

        public void Move(ModCard card, bool on)
        {
            var targets = With(card);
            selected = card.Key;
            if (targets.Any(c => c.On != on))
                Kit.Blip();
            Switch(targets, c => on);
        }

        private void Switch(IEnumerable<ModCard> targets, Func<ModCard, bool> want)
        {
            foreach (var card in targets)
                if (card.Mod != null && (targets is List<ModCard> single && single.Count == 1 || !(card.Blocked && !card.On)))
                    Set(card, want(card));
            Again();
        }

        private void Again()
        {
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

        private static bool StillLoading()
        {
            if (!ModReport.Busy)
                return false;
            Kit.Warn();
            DialogBoxManager.Notification(Kit.T("Моды ещё загружаются. Подождите немного и попробуйте снова.", "Mods are still loading. Wait a moment and try again."));
            return true;
        }

        private void SetAll(Func<ModCard, bool> want)
        {
            if (StillLoading())
                return;
            Care.Make(Backups.Many);
            Switch(cards.ToArray(), want);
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
            if (card.Held)
                return Kit.T("Мод лежит в карантине и не загружается. Если вернуть его, deSwitcher проверит его ещё раз.", "This mod is in quarantine and does not load. If you put it back, deSwitcher checks it again.");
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
                    : card.Report.Status == ModStatus.Blocked
                        ? Kit.T("Этот мод есть в списке подтверждённых угроз, поэтому он не загружен.", "This mod is on the list of confirmed threats, so it is not loaded.")
                        : Kit.T("В коде этого мода есть то, что большинству модов не нужно. Он не загружен, пока вы не решите.", "The code of this mod has something most mods do not need. It is not loaded until you decide.");
            if (card.Broken && Troubles.Of(card) is ModTrouble trouble)
                return ModTroubles.Short(trouble.Kind, trouble.What, Bootstrap.Ru);
            return About(card);
        }

        private static string About(ModCard card)
        {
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
                case ModStatus.Trusted: return untrusted.Contains(card.Report.Verdict?.Hash ?? "-") ? Kit.T("доверие отозвано, спросим при следующем запуске", "trust taken back, we ask at the next start") : Guard.OnlyOnce(card.Report.Verdict?.Hash) ? Kit.T("разрешён до выхода из игры", "allowed until you quit the game") : Kit.T("вы доверяете этой версии", "you trust this version");
                case ModStatus.Suspicious: return "<color=#FFD93B>" + Kit.T("код необычный, стоит обратить внимание", "unusual code, requires attention") + "</color>";
                case ModStatus.Dangerous: return "<color=#FF9423>" + Kit.T("повышенный риск", "elevated risk") + "</color>";
                case ModStatus.Clean: return Kit.T("ничего опасного не найдено", "nothing dangerous found");
                case ModStatus.Tampered: return "<color=#FF2323>" + Kit.T("файлы изменены", "the files were changed") + "</color>";
                default: return "<color=#FF2323>" + Kit.T("известная угроза", "known threat") + "</color>";
            }
        }

        private static List<string> Rules(ModCard card) => SecurityBook.RulesOf(card.Report?.Verdict?.Findings);

        private static string Facts(ModCard card, ModUpdate update)
        {
            var lines = new List<string>();
            void Add(string name, string value)
            {
                if (!string.IsNullOrEmpty(value))
                    lines.Add(Kit.DimTag + name + Kit.FullTag + "<indent=300>" + value + "</indent>");
            }
            Add(Kit.T("Проверка кода", "Code check"), Verdict(card));
            var rules = Rules(card);
            if (rules.Count > 0)
                Add(Kit.T("Что умеет", "Can do"), Abilities.List(rules, Bootstrap.Ru));
            Add(Kit.T("Версия мода", "Mod version"), Kit.Safe(card.Info?.Version));
            Add(Kit.T("Версия игры", "Game version"), Kit.Safe(card.Info?.GameVersion));
            Add(Kit.T("Откуда", "Source"), card.Held ? Kit.T("карантин", "quarantine") : Source(card));
            if (!card.Held && card.Page == null)
                Add(Kit.T("Страница", "Page"), Kit.T("в самом моде не указана", "not given in the mod itself"));
            Add(Kit.T("Папка", "Folder"), Kit.Safe(Short(card.Folder)));
            ModFacts.Learn(new[] { card });
            var fact = ModFacts.Of(card.Folder);
            if (fact != null && fact.Size > 0)
                Add(Kit.T("Размер", "Size"), ModFacts.SizeText(fact.Size));
            if (fact != null)
            {
                Add(Kit.T("Установлен", "Installed"), ModFacts.DateText(fact.Installed));
                Add(Kit.T("Обновлён", "Updated"), ModFacts.DateText(fact.Updated));
            }
            if (card.Info != null && Categories.TryGetValue(card.Info.Folder, out int own) && own > 0)
                Add(Kit.T("Свои категории", "Own categories"), own.ToString());
            if (card.Loaded != null && card.Loaded.Maps > 0)
                Add(Kit.T("Карты", "Maps"), card.Loaded.Maps.ToString());
            if (card.Mod?.Info.Dependencies != null && card.Mod.Info.Dependencies.Length > 0)
                Add(Kit.T("Нужны моды", "Needs mods"), Kit.Safe(string.Join(", ", card.Mod.Info.Dependencies)));
            if (card.Loaded != null && card.LoadMs > 0)
                Add(Kit.T("Время загрузки", "Load time"), ModFacts.TimeText(card.LoadMs) + (card.Loaded.CompileMs > 0 ? Kit.T(", из них сборка ", ", compiling ") + ModFacts.TimeText(card.Loaded.CompileMs) : ""));
            if (!card.On && card.Loaded?.Assembly != null && ModClashes.Patched().Contains(card.Loaded.Assembly))
                Add(Kit.T("Выключен", "Turned off"), Kit.T("часть мода работает до перезапуска игры", "a part of the mod keeps running until the game restarts"));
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

        private static void ShowItems(RectTransform content, ModCard card)
        {
            var items = ModItems.Of(card.Info.Folder);
            Head(content, Kit.T("Предметы ", "Items ") + Kit.DimTag + (items.Count > 0 ? items.Count.ToString() : ""));
            if (items.Count == 0)
            {
                Kit.Text(Kit.Fill(content, "no items"), ModItems.Seen(card.Info.Folder)
                    ? Kit.T("Своих предметов в каталоге у мода нет.", "This mod adds no items to the catalog.")
                    : Kit.T("Появятся здесь, когда вы первый раз откроете карту с этим модом. Потом список останется, даже если мод выключить.", "They show up here after you open a map with this mod for the first time. The list then stays even if you turn the mod off."), 24f, Kit.Dim);
                return;
            }
            var grid = Kit.Fill(content, "items").gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(147.9f, 147.9f);
            grid.spacing = new Vector2(5f, 5f);
            foreach (var item in items)
            {
                var tile = Kit.Fill(grid.transform, item.Key);
                if (item.Value == null)
                {
                    Kit.Paint(tile, Kit.Faint, false);
                    Kit.Text(Kit.Box(tile, "name", Vector2.zero, Vector2.one, new Vector2(8f, 8f), new Vector2(-8f, -8f)), Kit.Safe(item.Key), 20f, Color.white, TextAlignmentOptions.Center).overflowMode = TextOverflowModes.Ellipsis;
                    continue;
                }
                var image = Kit.Paint(tile, Color.white, false);
                image.sprite = item.Value;
                image.preserveAspect = true;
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
                FolderWindow.Open(folder);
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
            Categories = spawnables.Where(p => p.Key != null && p.Value is CSharpModInfo && p.Key.Category != null && !Shelves.IsVanillaCategory(p.Key.Category))
                .GroupBy(p => ((CSharpModInfo)p.Value).Folder).ToDictionary(g => g.Key, g => g.Select(p => p.Key.Category).Distinct().Count());
            Items = spawnables.Where(p => p.Key != null && p.Value is CSharpModInfo && p.Key.VisibleInCatalog)
                .GroupBy(p => ((CSharpModInfo)p.Value).Folder)
                .ToDictionary(g => g.Key, g => g.OrderBy(p => p.Key.name).Select(p => new KeyValuePair<string, Sprite>(p.Key.name, p.Key.ViewSprite)).ToList());
        }
    }
}
