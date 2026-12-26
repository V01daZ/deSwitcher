using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeSwitcher.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeSwitcher.Modes
{
    internal sealed class CatalogDock : MonoBehaviour
    {
        private const float Strip = 66.4f, FilterRow = 59.9f, Cell = 152.9f, Bar = 14f, Side = 520f, About = 560f, Buttons = 152f, Wide = 1200f, Column = 460f, MinWidth = 483.6f, Step = 153.33f;
        private const float DragStart = 24f, EdgeZone = 70f, FilterWidth = 430f;
        private const int MostCategories = 34;

        private struct Shape
        {
            public Vector2 Min, Max, Pivot, Position, Size;
            public Vector3 Scale;

            public static Shape Of(RectTransform rt) => new Shape
            {
                Min = rt.anchorMin,
                Max = rt.anchorMax,
                Pivot = rt.pivot,
                Position = rt.anchoredPosition,
                Size = rt.sizeDelta,
                Scale = rt.localScale
            };

            public void Give(RectTransform rt)
            {
                rt.anchorMin = Min;
                rt.anchorMax = Max;
                rt.pivot = Pivot;
                rt.anchoredPosition = Position;
                rt.sizeDelta = Size;
                rt.localScale = Scale;
            }
        }

        private static CatalogDock instance;

        private CatalogBehaviour catalog;
        private CatalogToggleBehaviour toggle;
        private RectTransform canvas, panel, strip, container, filter, items, settings, environment, handle;
        private RectTransform statusBar, toolbar, notifications;
        private readonly Dictionary<RectTransform, Shape> home = new Dictionary<RectTransform, Shape>();
        private readonly List<KeyValuePair<Transform, Transform>> borrowed = new List<KeyValuePair<Transform, Transform>>();
        private readonly List<GameObject> hidden = new List<GameObject>();
        private RectTransform[] grips = new RectTransform[0];
        private RectTransform preview;
        private RectTransform menu;
        private float open = 1f;
        private bool applied;
        private int stripCount;
        private float pull;

        private static Layout Saved => Layout.Current;
        private static bool Flat => Saved.Catalog == Dock.Top || Saved.Catalog == Dock.Bottom;

        public static void Attach(CatalogBehaviour catalog)
        {
            var dock = catalog.gameObject.AddComponent<CatalogDock>();
            dock.catalog = catalog;
            if (!dock.Find())
            {
                Destroy(dock);
                Log.Warn("Catalog has an unknown shape, it stays where it is");
                return;
            }
            instance = dock;
            Kit.Learn(catalog.TooltipText, null);
            dock.strip.gameObject.AddComponent<StripDrag>().Dock = dock;
            dock.StartCoroutine(dock.Settle());
        }

        private System.Collections.IEnumerator Settle()
        {
            yield return null;
            yield return new WaitForEndOfFrame();
            foreach (var rt in new[] { panel, container, filter, items, settings, environment, handle, statusBar, toolbar, notifications })
                if (rt != null)
                    home[rt] = Shape.Of(rt);
            details = Details.Create(panel, catalog, toggle);
            details.transform.SetSiblingIndex(settings.GetSiblingIndex() + 1);
            about = !File.Exists(AboutFile);
            applied = true;
            Apply();
            if (Saved.HintShown)
                yield break;
            Saved.HintShown = true;
            Layout.Save();
            NotificationControllerBehaviour.Show(Kit.T("Каталог можно передвинуть: потяните за полоску категорий. Правый клик по предмету назначает ему клавишу", "The catalog can be moved: drag the category strip. Right-click an item to give it a key"));
        }

        private bool Find()
        {
            panel = catalog.transform as RectTransform;
            canvas = GetComponentInParent<Canvas>()?.rootCanvas.transform as RectTransform;
            toggle = canvas != null ? canvas.GetComponentInChildren<CatalogToggleBehaviour>(true) : null;
            strip = catalog.CategoryContainer as RectTransform;
            container = strip != null ? strip.parent as RectTransform : null;
            items = catalog.ItemPanel != null ? catalog.ItemPanel.transform as RectTransform : null;
            handle = catalog.ResizableUIElementHandle != null ? catalog.ResizableUIElementHandle.transform as RectTransform : null;
            filter = container != null ? container.GetComponentInChildren<TMP_InputField>(true)?.transform as RectTransform : null;
            while (filter != null && filter.parent != container)
                filter = filter.parent as RectTransform;
            settings = panel != null ? panel.Find("settings") as RectTransform : null;
            environment = panel != null ? panel.GetComponentInChildren<EnvironmentSettingsController>(true)?.transform as RectTransform : null;
            if (canvas != null)
            {
                statusBar = canvas.GetComponentInChildren<StatusController>(true)?.transform as RectTransform;
                toolbar = canvas.GetComponentInChildren<ToolWheelBehaviour>(true)?.transform as RectTransform;
                notifications = canvas.GetComponentInChildren<NotificationControllerBehaviour>(true)?.transform as RectTransform;
            }
            return toggle != null && toggle.ToToggle == panel && container != null && container.parent == panel && items != null && filter != null && settings != null && handle != null;
        }

        private static float LeftWidth => Mathf.Max(MinWidth, UserPreferenceManager.Current.ToyboxSizeOffset);

        public static bool Moved => instance != null && Saved.Catalog != Dock.Default;

        private Vector2 Screen => canvas.rect.size;

        private Details details;
        private Vector2 arranged;

        private bool about;

        private static string AboutFile => Path.Combine(Bootstrap.HomeDir, "about-off.txt");

        private void OnApplicationFocus(bool focused)
        {
            if (!focused || !applied)
                return;
            LinkTiles.Follow(catalog);
            if (about != File.Exists(AboutFile))
                return;
            about = !about;
            Apply();
        }

        private void ShowAbout(bool on)
        {
            try
            {
                if (on)
                    File.Delete(AboutFile);
                else
                    File.WriteAllText(AboutFile, "");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Log.Warn("Description setting not saved: " + e.Message);
            }
            about = on;
            Apply();
        }

        private Vector2 corner;

        public static Vector2 ItemsCorner(float itemY) => instance != null && instance.applied ? instance.corner : new Vector2(0f, itemY);

        private void Describe()
        {
            Place();
            corner = items.offsetMax;
            items.offsetMax -= new Vector2(0f, Shelves.Lowered);
        }

        private void Place()
        {
            var size = arranged = panel.rect.size;
            details.Root.gameObject.SetActive(about);
            if (Flat)
            {
                bool top = Saved.Catalog == Dock.Top;
                float high = top ? 0f : Bar, low = top ? Bar : 0f, height = size.y - Strip - Bar;
                bool stacked = height >= Buttons + 260f;
                float width = stacked ? Side : About, aside = stacked || !about ? Side : Side + About;
                if (stacked)
                    height -= Buttons;
                Kit.Place(items, Vector2.zero, Vector2.one, new Vector2(0f, low), new Vector2(-aside, -Strip - high));
                Kit.Place(settings, new Vector2(1f, 0f), stacked ? new Vector2(1f, 0f) : Vector2.one, new Vector2(-Side, low), stacked ? new Vector2(0f, low + Buttons) : new Vector2(0f, -Strip - high));
                Kit.TopLeft(details.Root, size.x - aside, Strip + high, width, height);
                details.Arrange(width, height, stacked ? 0f : 5f);
                return;
            }
            foreach (var rt in new[] { container, items, settings })
                home[rt].Give(rt);
            if (!about)
                return;
            if (size.x >= Wide)
            {
                foreach (var rt in new[] { container, items, settings })
                    rt.offsetMax -= new Vector2(Column, 0f);
                Kit.TopLeft(details.Root, size.x - Column, 0f, Column, size.y);
                details.Arrange(Column, size.y, 5f);
                return;
            }
            const float room = 230f;
            items.offsetMin += new Vector2(0f, room);
            float buttons = panel.rect.yMax - settings.localPosition.y - settings.rect.yMax;
            Kit.TopLeft(details.Root, 0f, buttons - room, size.x, room);
            details.Arrange(size.x, room, 0f);
        }

        private float FlatHeight(int rows) => Strip + rows * Cell + 25f + Bar;

        private int MaxRows => Mathf.Clamp(Mathf.FloorToInt((Screen.y * 0.7f - Strip - 25f - Bar) / Cell), 1, 6);

        public void Set(Dock dock)
        {
            Saved.Catalog = dock;
            Layout.Save();
            Apply();
            if (UISoundBehaviour.Main != null)
                UISoundBehaviour.Main.Up();
        }

        private void Restore()
        {
            foreach (var grip in grips)
                if (grip != null)
                    Destroy(grip.gameObject);
            grips = new RectTransform[0];
            foreach (var pair in borrowed)
                if (pair.Key != null && pair.Value != null)
                    pair.Key.SetParent(pair.Value, false);
            borrowed.Clear();
            foreach (var go in hidden)
                if (go != null)
                    go.SetActive(true);
            hidden.Clear();
            stripCount = strip.childCount;
            foreach (var pair in home)
            {
                if (pair.Key == null)
                    continue;
                if (pair.Key == panel)
                {
                    var keep = pair.Value;
                    keep.Size.x = LeftWidth;
                    keep.Scale = panel.localScale;
                    keep.Give(panel);
                }
                else
                    pair.Value.Give(pair.Key);
            }
            var free = filter.GetComponent<LayoutElement>();
            if (free != null)
                free.ignoreLayout = false;
            SetSpread(true);
        }

        public static void Around(Action rebuild)
        {
            if (instance == null || !instance.applied)
            {
                rebuild();
                return;
            }
            instance.CloseDropdowns();
            instance.Restore();
            rebuild();
            instance.Apply();
        }

        private void SetSpread(bool spread)
        {
            var line = strip.GetComponent<HorizontalLayoutGroup>();
            if (line == null)
                return;
            if (homeSpread == null)
                homeSpread = new Spread { Expand = line.childForceExpandWidth, Align = line.childAlignment, Space = line.spacing, Pad = line.padding };
            line.childForceExpandWidth = spread && homeSpread.Expand;
            line.childAlignment = spread ? homeSpread.Align : TextAnchor.MiddleLeft;
            line.spacing = spread ? homeSpread.Space : 18f;
            line.padding = spread ? homeSpread.Pad : new RectOffset(18, 0, 0, 0);
        }

        private sealed class Spread
        {
            public bool Expand;
            public TextAnchor Align;
            public float Space;
            public RectOffset Pad;
        }

        private Spread homeSpread;

        private void Apply()
        {
            if (!applied)
                return;
            CloseDropdowns();
            Restore();
            stripCount = strip.childCount;
            fitted = Screen;
            switch (Saved.Catalog)
            {
                case Dock.Top:
                case Dock.Bottom:
                    ApplyFlat(Saved.Catalog == Dock.Top);
                    break;
                case Dock.Right:
                    ApplyRight();
                    break;
                case Dock.Window:
                    ApplyWindow();
                    break;
            }
            Describe();
            Offsets();
            LayoutRebuilder.ForceRebuildLayoutImmediate(container);
            LayoutRebuilder.ForceRebuildLayoutImmediate(items);
        }

        private void CloseDropdowns()
        {
            foreach (var dropdown in strip.GetComponentsInChildren<CatalogDropdownBehaviour>(true))
                if (dropdown.CategoryContainers.Any(c => c != null && c.activeSelf))
                    dropdown.Drop();
        }

        private void HideHandle() => handle.localScale = Vector3.zero;

        private RectTransform AddGrip(string name, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax, Action<Vector2> moved)
        {
            var rt = Kit.Box(panel, name, min, max, offsetMin, offsetMax);
            Grip.Add(rt, moved, () =>
            {
                pull = 0f;
                Layout.Save();
            });
            return rt;
        }

        private void ApplyFlat(bool top)
        {
            HideHandle();
            int rows = Saved.Rows = Mathf.Clamp(Saved.Rows, 1, MaxRows);
            float y = top ? 1f : 0f;
            panel.pivot = new Vector2(0.5f, y);
            panel.anchorMin = new Vector2(0f, y);
            panel.anchorMax = new Vector2(1f, y);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = new Vector2(0f, FlatHeight(rows));
            float high = top ? 0f : Bar;

            Kit.Place(container, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -Strip - high), new Vector2(0f, -high));
            container.pivot = new Vector2(0.5f, 1f);
            container.anchoredPosition = new Vector2(0f, -high);
            var free = filter.GetComponent<LayoutElement>() ?? filter.gameObject.AddComponent<LayoutElement>();
            free.ignoreLayout = true;
            Kit.Place(filter, new Vector2(1f, 1f), Vector2.one, new Vector2(-FilterWidth, -Strip + 3f), new Vector2(0f, -3f));
            SetSpread(false);
            OpenCategories();

            float height = Mathf.Min(1100f, Screen.y - FlatHeight(rows) - 60f);
            Hang(environment, top, 760f, height);

            grips = new[]
            {
                AddGrip("rows", new Vector2(0f, 1f - y), new Vector2(1f, 1f - y), new Vector2(0f, top ? 0f : -Bar), new Vector2(0f, top ? Bar : 0f), d =>
                {
                    pull += top ? -d.y : d.y;
                    if (Mathf.Abs(pull) < Cell * 0.6f)
                        return;
                    int next = Mathf.Clamp(Saved.Rows + (pull > 0f ? 1 : -1), 1, MaxRows);
                    pull -= Mathf.Sign(pull) * Cell;
                    if (next == Saved.Rows)
                        return;
                    Saved.Rows = next;
                    Kit.Tick();
                    panel.sizeDelta = new Vector2(0f, FlatHeight(next));
                    Offsets();
                })
            };
        }

        private static void Hang(RectTransform rt, bool below, float width, float height)
        {
            if (rt == null)
                return;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, below ? 0f : 1f);
            rt.pivot = new Vector2(0f, below ? 1f : 0f);
            rt.anchoredPosition = new Vector2(15f, below ? -15f : 15f);
            rt.sizeDelta = new Vector2(width, height);
        }

        private void OpenCategories()
        {
            var dropdown = strip.GetComponentInChildren<CatalogDropdownBehaviour>(true);
            if (dropdown == null || !dropdown.gameObject.activeSelf)
                return;
            var extra = dropdown.CategoryContainers.Where(c => c != null).SelectMany(c => c.transform.Cast<Transform>()).ToList();
            if (strip.childCount - 1 + extra.Count > MostCategories)
                return;
            foreach (var child in extra)
            {
                borrowed.Add(new KeyValuePair<Transform, Transform>(child, child.parent));
                child.SetParent(strip, false);
            }
            dropdown.gameObject.SetActive(false);
            hidden.Add(dropdown.gameObject);
        }

        private void ApplyRight()
        {
            HideHandle();
            panel.anchorMin = new Vector2(1f, 0f);
            panel.anchorMax = Vector2.one;
            panel.pivot = new Vector2(1f, 0.5f);
            panel.anchoredPosition = Vector2.zero;
            Saved.RightWidth = Mathf.Clamp(Saved.RightWidth, MinWidth, Mathf.Min(1863.6f, Screen.x * 0.8f));
            panel.sizeDelta = new Vector2(Saved.RightWidth, 0f);
            grips = new[]
            {
                AddGrip("width", Vector2.zero, new Vector2(0f, 1f), new Vector2(-Bar, 0f), Vector2.zero, d =>
                {
                    if (!Snap(ref pull, -d.x, Saved.RightWidth, MinWidth, Mathf.Min(1863.6f, Screen.x * 0.8f), out float width))
                        return;
                    Saved.RightWidth = width;
                    panel.sizeDelta = new Vector2(width, 0f);
                    Offsets();
                })
            };
        }

        private static bool Snap(ref float pull, float delta, float now, float min, float max, out float next)
        {
            pull += delta;
            next = now;
            if (Mathf.Abs(pull) < Step * 0.5f)
                return false;
            next = Mathf.Clamp(now + Mathf.Sign(pull) * Step, min, max);
            pull -= Mathf.Sign(pull) * Step;
            if (Mathf.Approximately(next, now))
                return false;
            Kit.Tick();
            return true;
        }

        private void ApplyWindow()
        {
            HideHandle();
            var size = Screen;
            Saved.Width = Mathf.Clamp(Saved.Width, MinWidth, size.x);
            Saved.Height = Mathf.Clamp(Saved.Height, 560f, size.y);
            Saved.X = Mathf.Clamp(Saved.X, 0f, size.x - Saved.Width);
            Saved.Y = Mathf.Clamp(Saved.Y, 0f, size.y - Saved.Height);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0f, 1f);
            panel.anchoredPosition = new Vector2(Saved.X, -Saved.Y);
            panel.sizeDelta = new Vector2(Saved.Width, Saved.Height);
            Action<float, float> resize = (dx, dy) =>
            {
                Saved.Width = Mathf.Clamp(Saved.Width + dx, MinWidth, size.x - Saved.X);
                Saved.Height = Mathf.Clamp(Saved.Height + dy, 560f, size.y - Saved.Y);
                panel.sizeDelta = new Vector2(Saved.Width, Saved.Height);
            };
            grips = new[]
            {
                AddGrip("width", new Vector2(1f, 0f), Vector2.one, Vector2.zero, new Vector2(Bar, 0f), d => resize(d.x, 0f)),
                AddGrip("height", Vector2.zero, new Vector2(1f, 0f), new Vector2(0f, -Bar), Vector2.zero, d => resize(0f, -d.y)),
                AddGrip("corner", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(0f, -Bar), new Vector2(Bar, 0f), d => resize(d.x, -d.y))
            };
        }

        private void Offsets()
        {
            float shown = toggle.ToggledOn ? 1f : 0f;
            float top = Saved.Catalog == Dock.Top ? panel.sizeDelta.y * shown : 0f;
            float bottom = Saved.Catalog == Dock.Bottom ? panel.sizeDelta.y * shown : 0f;
            float right = Saved.Catalog == Dock.Right ? (panel.sizeDelta.x + Bar) * shown : 0f;
            Shift(statusBar, new Vector2(-right, -top));
            Shift(toolbar, new Vector2(-right, (bottom - top) / 2f));
            Shift(notifications, new Vector2(-right, bottom));
            if (toolbar == null || !home.TryGetValue(toolbar, out _))
                return;
            float status = statusBar != null ? statusBar.rect.height * statusBar.localScale.y : 0f, space = Screen.y - top - bottom, need = toolbar.sizeDelta.y * 1.2f + 130f;
            toolScale = Mathf.Clamp((space - status) / need, 0.5f, 1f);
            toolbar.anchoredPosition -= new Vector2(0f, Mathf.Max(0f, status - (space - need * toolScale) / 2f));
        }

        private float toolScale = 1f;
        private Vector2 fitted;

        private void Shift(RectTransform rt, Vector2 by)
        {
            if (rt != null && home.TryGetValue(rt, out var shape))
                rt.anchoredPosition = shape.Position + by;
        }

        public static void AfterToggle(CatalogToggleBehaviour source)
        {
            if (instance != null && instance.toggle == source)
                instance.Follow();
        }

        private void Follow()
        {
            if (!applied || Saved.Catalog == Dock.Default)
                return;
            float to = toggle.ToggledOn ? 1f : 0f;
            if (open != to)
            {
                open = to;
                Offsets();
            }
            panel.localScale = Flat ? new Vector3(1f, to, 1f) : new Vector3(to, 1f, 1f);
        }

        private void LateUpdate()
        {
            if (!applied)
                return;
            if (fitted != Screen && Saved.Catalog != Dock.Default)
                Apply();
            if (arranged != panel.rect.size)
                Describe();
            if (Saved.Catalog != Dock.Default && toolbar != null && toolbar.localScale.x > 0f)
                toolbar.localScale = Vector3.one * 1.2f * toolScale;
            if (Flat && borrowed.Count == 0 && strip.childCount != stripCount)
                Apply();
            stripCount = strip.childCount;
            if (Popup.Leaves(menu, canvas))
                CloseMenu();
            if (Input.GetMouseButtonDown(1) && toggle.ToggledOn && !DialogBox.IsAnyDialogboxOpen && !Global.ActiveUiBlock && !Global.main.GetPausedMenu() && (Popup.Over(strip, canvas) || Shelves.OverRows(canvas)))
                OpenMenu();
        }

        public static bool Owns()
        {
            var system = EventSystem.current;
            if (system == null)
                return false;
            if (Popup.Open)
                return true;
            if (instance != null && instance.toggle.ToggledOn && (Popup.Over(instance.strip, instance.canvas) || Shelves.OverRows(instance.canvas)))
                return true;
            hits.Clear();
            system.RaycastAll(new PointerEventData(system) { position = Input.mousePosition }, hits);
            return hits.Count > 0 && hits[0].gameObject.GetComponentInParent<KeyTile>() != null;
        }

        private static readonly List<RaycastResult> hits = new List<RaycastResult>();

        public void CloseMenu()
        {
            if (menu != null)
                Destroy(menu.gameObject);
            menu = null;
        }

        private void OpenMenu()
        {
            var category = Shelves.UnderMouse(canvas);
            var lines = Shelves.CategoryLines(category, CloseMenu, Show);
            if (category != null)
            {
                lines.Add(new KeyValuePair<string, Action>(Kit.T("Каталог...", "Catalog..."), () => Show(Kit.T("Каталог", "Catalog"), Common())));
                Show(Kit.Safe(Shelves.TitleOf(category)), lines);
            }
            else
                Show(Kit.T("Каталог", "Catalog"), Common());
        }

        private List<KeyValuePair<string, Action>> Common()
        {
            var lines = Shelves.CategoryLines(null, CloseMenu, Show);
            lines.Add(new KeyValuePair<string, Action>(Kit.T("Где держать каталог", "Where to keep the catalog"), OpenPlaces));
            lines.Add(new KeyValuePair<string, Action>(about ? Kit.T("Скрыть описание предметов", "Hide item descriptions") : Kit.T("Показать описание предметов", "Show item descriptions"), () =>
            {
                CloseMenu();
                ShowAbout(!about);
            }));
            lines.Add(new KeyValuePair<string, Action>(LinkTiles.On ? Kit.T("Скрыть плитки Discord и сайта", "Hide the Discord and Get mods tiles") : Kit.T("Показать плитки Discord и сайта", "Show the Discord and Get mods tiles"), () =>
            {
                CloseMenu();
                LinkTiles.Switch(catalog, !LinkTiles.On);
            }));
            return lines;
        }

        private void Show(string title, List<KeyValuePair<string, Action>> lines)
        {
            CloseMenu();
            menu = Popup.Create(canvas, title, 440f, lines);
        }

        private void OpenPlaces()
        {
            var lines = new List<KeyValuePair<string, Action>>();
            void Add(string text, Dock dock)
            {
                if (Saved.Catalog != dock)
                    lines.Add(new KeyValuePair<string, Action>(text, () =>
                    {
                        CloseMenu();
                        Set(dock);
                    }));
            }
            Add(Kit.T("Как обычно, слева", "Left, as usual"), Dock.Default);
            Add(Kit.T("Сверху на весь экран", "Top, full width"), Dock.Top);
            Add(Kit.T("Снизу на весь экран", "Bottom, full width"), Dock.Bottom);
            Add(Kit.T("Справа", "Right"), Dock.Right);
            Add(Kit.T("Отдельным окном", "Separate window"), Dock.Window);
            Show(Kit.T("Где держать каталог", "Where to keep the catalog"), lines);
        }

        private Dock Target(Vector2 point)
        {
            var size = Screen;
            float left = point.x, right = size.x - point.x, top = -point.y, bottom = size.y + point.y;
            float near = Mathf.Min(Mathf.Min(left, right), Mathf.Min(top, bottom));
            if (near > EdgeZone)
                return Dock.Window;
            return near == top ? Dock.Top : near == bottom ? Dock.Bottom : near == right ? Dock.Right : Dock.Default;
        }

        private bool Point(PointerEventData data, out Vector2 point)
        {
            bool ok = Grip.Local(canvas, data, out point);
            point -= new Vector2(canvas.rect.xMin, canvas.rect.yMax);
            return ok;
        }

        public void Drag(PointerEventData data)
        {
            if (!Point(data, out var point))
                return;
            if (preview == null)
            {
                preview = Kit.Box(canvas, "deSwitcherPreview", new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, Vector2.zero);
                Kit.Paint(preview, new Color(1f, 1f, 1f, 0.08f), false);
                Kit.Border(preview, 2f, Kit.Line);
                shownTarget = (Dock)(-1);
            }
            var target = Target(point);
            if (target != shownTarget)
            {
                if ((int)shownTarget >= 0)
                    Kit.Tick();
                shownTarget = target;
            }
            var size = Screen;
            float flat = FlatHeight(Mathf.Clamp(Saved.Rows, 1, MaxRows));
            float width = LeftWidth;
            switch (target)
            {
                case Dock.Top: Kit.TopLeft(preview, 0f, 0f, size.x, flat); break;
                case Dock.Bottom: Kit.TopLeft(preview, 0f, size.y - flat, size.x, flat); break;
                case Dock.Right: Kit.TopLeft(preview, size.x - Saved.RightWidth, 0f, Saved.RightWidth, size.y); break;
                case Dock.Default: Kit.TopLeft(preview, 0f, 0f, width, size.y); break;
                default:
                    var corner = Corner(point);
                    Kit.TopLeft(preview, corner.x, corner.y, Saved.Width, Saved.Height);
                    break;
            }
        }

        private Dock shownTarget;

        private Vector2 Corner(Vector2 point)
        {
            var size = Screen;
            Saved.Width = Mathf.Clamp(Saved.Width, MinWidth, size.x);
            Saved.Height = Mathf.Clamp(Saved.Height, 560f, size.y);
            return new Vector2(Mathf.Clamp(point.x - Saved.Width / 2f, 0f, size.x - Saved.Width), Mathf.Clamp(-point.y - Strip / 2f, 0f, size.y - Saved.Height));
        }

        public void Drop(PointerEventData data)
        {
            if (preview == null)
                return;
            Destroy(preview.gameObject);
            preview = null;
            if (!Point(data, out var point))
                return;
            var target = Target(point);
            if (target == Dock.Window)
            {
                var corner = Corner(point);
                Saved.X = corner.x;
                Saved.Y = corner.y;
            }
            Set(target);
        }

        private void OnDestroy()
        {
            if (preview != null)
                Destroy(preview.gameObject);
            if (instance == this)
                instance = null;
        }
    }

    internal sealed class StripDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public CatalogDock Dock;
        private bool moving;

        public void OnBeginDrag(PointerEventData data) => moving = false;

        public void OnDrag(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left)
                return;
            moving |= (data.position - data.pressPosition).magnitude > 40f * UnityEngine.Screen.height / 1080f;
            if (moving)
                Dock.Drag(data);
        }

        public void OnEndDrag(PointerEventData data)
        {
            if (moving)
                Dock.Drop(data);
            moving = false;
        }
    }

    internal sealed class Popup : MonoBehaviour
    {
        private static int count;
        private int born;

        public static bool Open => count > 0;

        private void Awake()
        {
            born = Time.frameCount;
            count++;
            if (Global.main != null)
                Global.main.AddUiBlocker();
        }

        private void OnDestroy()
        {
            count--;
            if (Global.main != null && Global.ActiveUiBlock)
                Global.main.RemoveUiBlocker();
        }

        public static bool Leaves(RectTransform rt, RectTransform canvas, bool menu = false)
        {
            if (rt == null || rt.GetComponent<Popup>().born == Time.frameCount)
                return false;
            return Input.GetKeyDown(KeyCode.Escape) || !menu && Global.main.GetPausedMenu() || ((Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1)) && !Over(rt, canvas));
        }

        public static bool Over(RectTransform rt, RectTransform canvas)
        {
            var camera = canvas.GetComponent<Canvas>();
            return RectTransformUtility.RectangleContainsScreenPoint(rt, Input.mousePosition, camera.renderMode == RenderMode.ScreenSpaceOverlay ? null : camera.worldCamera);
        }

        public static RectTransform Frame(RectTransform canvas, string title, float width, float height)
        {
            var camera = canvas.GetComponent<Canvas>();
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, Input.mousePosition, camera.renderMode == RenderMode.ScreenSpaceOverlay ? null : camera.worldCamera, out var point);
            point -= new Vector2(canvas.rect.xMin, canvas.rect.yMax);
            var size = canvas.rect.size;
            float x = Mathf.Clamp(point.x + 10f, 10f, size.x - width - 10f), y = Mathf.Clamp(-point.y + 10f, 10f, size.y - height - 10f);
            var rt = Kit.Box(canvas, "deSwitcherPopup", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            Kit.TopLeft(rt, x, y, width, height);
            Kit.Paint(rt, Color.black);
            Kit.Border(rt, 2f, Kit.Line);
            rt.gameObject.AddComponent<Popup>();
            var name = Kit.OneLine(Kit.Box(rt, "title", new Vector2(0f, 1f), Vector2.one, new Vector2(16f, -72f), new Vector2(-16f, -10f)), title, 24f, Color.white);
            name.alignment = TextAlignmentOptions.Center;
            name.richText = true;
            return rt;
        }

        public static RectTransform Create(RectTransform canvas, string title, float width, IList<KeyValuePair<string, Action>> lines, string note = null)
        {
            const float head = 62f, line = 58f, gap = 5f, pad = 10f;
            float noted = note == null ? 0f : note.Split('\n').Length * 27f + 14f, full = lines.Count * (line + gap), most = canvas.rect.height * 0.8f;
            float height = Mathf.Min(most, pad * 2f + head + noted + full);
            var rt = Frame(canvas, title, width, height);
            float start = pad + head + noted;
            if (note != null)
            {
                var about = Kit.Text(Kit.Box(rt, "note", new Vector2(0f, 1f), Vector2.one, new Vector2(pad + 6f, -start), new Vector2(-pad - 6f, -pad - head + 6f)), note, 21f, new Color(1f, 1f, 1f, 0.6f), TextAlignmentOptions.Top);
                about.enableWordWrapping = false;
                about.overflowMode = TextOverflowModes.Ellipsis;
            }
            Transform parent = rt;
            float side = pad;
            if (pad + start + full > height + 1f)
            {
                var area = Kit.Box(rt, "lines", Vector2.zero, Vector2.one, new Vector2(pad, pad), new Vector2(-pad, -start));
                Kit.Paint(area, Color.clear);
                Kit.Scroll(area, out var content, 60f);
                content.sizeDelta = new Vector2(content.sizeDelta.x, full - gap);
                parent = content;
                start = side = 0f;
            }
            for (int i = 0; i < lines.Count; i++)
            {
                var act = lines[i].Value;
                var row = Kit.Box(parent, lines[i].Key, new Vector2(0f, 1f), Vector2.one, Vector2.zero, Vector2.zero);
                float top = start + i * (line + gap);
                row.offsetMin = new Vector2(side, -top - line);
                row.offsetMax = new Vector2(-side, -top);
                Kit.Push(row, lines[i].Key, 23f, act);
            }
            return rt;
        }
    }
}
