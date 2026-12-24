using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DeSwitcher.Core;
using DeSwitcher.Runtime;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeSwitcher.Modes
{
    internal static class Shelves
    {
        private const int PerRow = 11;
        private const string FavoritesId = "*favorites", RecentId = "*recent", OwnId = "*own:";

        private static readonly MethodInfo choose = AccessTools.PropertySetter(typeof(CatalogBehaviour), "SelectedCategory");
        private static readonly MethodInfo addRow = AccessTools.Method(typeof(CatalogBehaviour), "CreateCategoryContainer");
        private static readonly FieldInfo modOfItem = AccessTools.Field(typeof(SpawnableAsset), "RelevantModMetadata");

        private static readonly MethodInfo placeTips = AccessTools.Method(typeof(CatalogBehaviour), "EnsureTooltipPosition");

        private static CatalogBook book;
        private static bool changed;
        private static CatalogBehaviour catalog;
        private static HashSet<SpawnableAsset> vanilla = new HashSet<SpawnableAsset>();
        private static HashSet<Category> vanillaCategories = new HashSet<Category>();
        private static Category favorites, recent, shown;
        private static readonly Dictionary<string, Category> own = new Dictionary<string, Category>();
        private static readonly List<GameObject> added = new List<GameObject>();
        private static List<CategoryButtonBehaviour> extras = new List<CategoryButtonBehaviour>();
        private static CatalogDropdownBehaviour dropdown;
        private static readonly List<ItemButtonBehaviour> moved = new List<ItemButtonBehaviour>();
        private static ItemSearch search;
        private static List<ItemButtonBehaviour> searched;
        private static string pending;
        private static int first;
        private static bool filtered, explained;
        private static string lastText;

        private static string FileName => Path.Combine(Bootstrap.HomeDir, "catalog.json");

        public static CatalogBook Book
        {
            get
            {
                if (book != null)
                    return book;
                book = Store.Read<CatalogBook>(FileName, out string problem).Clean();
                if (problem != null)
                    Log.Warn("Catalog choices not read: " + problem);
                return book;
            }
        }

        public static void Forget()
        {
            book = null;
            changed = false;
        }

        public static void Save()
        {
            changed = false;
            try
            {
                Store.Write(FileName, Book);
            }
            catch (Exception e)
            {
                Log.Warn("Catalog choices not saved: " + e.Message);
            }
        }

        public static void Learn(CatalogBehaviour now)
        {
            catalog = now;
            vanilla = new HashSet<SpawnableAsset>(now.Catalog.Items.Where(i => i != null));
            vanillaCategories = new HashSet<Category>(vanilla.Where(i => i.VisibleInCatalog && i.Category != null).Select(i => i.Category)) { now.LocalCategory };
            search = null;
            shown = null;
            moved.Clear();
            pending = Book.Category;
        }

        public static IModInfo ModOf(SpawnableAsset asset) => asset == null ? null : modOfItem?.GetValue(asset) as IModInfo;

        public static bool IsVanilla(SpawnableAsset asset) => asset != null && vanilla.Contains(asset);

        public static bool IsVanillaCategory(Category category) => vanillaCategories.Contains(category);

        private static Category Make(string name, Sprite icon)
        {
            var category = ScriptableObject.CreateInstance<Category>();
            category.hideFlags = HideFlags.HideAndDontSave;
            category.name = name;
            category.Icon = icon;
            return category;
        }

        private static Category Favorites => favorites != null ? favorites : favorites = Make("deSwitcher favorites", Glyphs.Star);
        private static Category Recent => recent != null ? recent : recent = Make("deSwitcher recent", Glyphs.Clock);

        private static Category OwnShelf(OwnCategory shelf)
        {
            if (!own.TryGetValue(shelf.Id, out var category) || category == null)
                own[shelf.Id] = category = Make("deSwitcher " + shelf.Id, null);
            category.Icon = IconOf(shelf);
            return category;
        }

        private const string PictureOf = "item:";

        private static Sprite IconOf(OwnCategory shelf)
        {
            if (shelf.Icon == null || !shelf.Icon.StartsWith(PictureOf, StringComparison.Ordinal))
                return Glyphs.Icon(shelf.Icon);
            var asset = catalog.GetSpawnable(shelf.Icon.Substring(PictureOf.Length));
            return asset != null && asset.ViewSprite != null ? asset.ViewSprite : Glyphs.Icon(null);
        }

        private static void AskIcon(OwnCategory shelf)
        {
            var items = shelf.Items.Select(n => catalog.GetSpawnable(n)).Where(a => a != null && a.ViewSprite != null).Take(12).ToList();
            var names = Glyphs.Names.Concat(items.Select(a => PictureOf + a.name)).ToList();
            ItemKeys.Pick(Kit.T("Иконка: ", "Icon: ") + Kit.Safe(shelf.Name), Glyphs.Names.Select(Glyphs.Icon).ToList(), items.Select(a => a.ViewSprite).ToList(),
                Mathf.Max(0, names.IndexOf(shelf.Icon)), at =>
                {
                    shelf.Icon = names[at];
                    Refresh();
                });
        }

        private static OwnCategory OwnOf(Category category) => category == null ? null : Book.Own.FirstOrDefault(o => own.TryGetValue(o.Id, out var c) && c == category);

        private static bool Mine(Category category) => category != null && (category == favorites || category == recent || OwnOf(category) != null);

        private static List<string> ListOf(Category category) =>
            category == null ? null : category == favorites ? Book.Favorites : category == recent ? Book.Recent : OwnOf(category)?.Items;

        private static string IdOf(Category category)
        {
            if (category == null)
                return null;
            var shelf = OwnOf(category);
            return category == favorites ? FavoritesId : category == recent ? RecentId : shelf != null ? OwnId + shelf.Id : category.name;
        }

        public static string TitleOf(Category category)
        {
            if (category == null)
                return Kit.T("Каталог", "Catalog");
            return category == favorites ? Kit.T("Избранное", "Favorites") : category == recent ? Kit.T("Недавние", "Recently used") : OwnOf(category)?.Name ?? category.name;
        }

        public static void Buttons(CatalogBehaviour now)
        {
            foreach (var old in added)
                if (old != null)
                {
                    old.SetActive(false);
                    old.transform.SetParent(null, false);
                    UnityEngine.Object.Destroy(old);
                }
            added.Clear();
            var strip = now.CategoryContainer;
            dropdown = strip.GetComponentsInChildren<CatalogDropdownBehaviour>(true).LastOrDefault(d => d.gameObject != null);
            var order = new Dictionary<Category, int>();
            foreach (var category in now.Catalog.Categories.Concat(now.ModdedCatalog))
                if (category != null && !order.ContainsKey(category))
                    order.Add(category, order.Count);
            extras = dropdown == null ? new List<CategoryButtonBehaviour>() : dropdown.CategoryContainers.Where(c => c != null)
                .SelectMany(c => c.GetComponentsInChildren<CategoryButtonBehaviour>(true)).Where(b => b.Category != null)
                .OrderBy(b => order.TryGetValue(b.Category, out int at) ? at : int.MaxValue).ToList();

            if (Book.Favorites.Count > 0)
                Button(now, strip, Favorites, Kit.T("Предметы, которые вы отметили. Порядок меняется перетаскиванием.", "Items you marked. Drag them to change the order."));
            if (Book.ShowRecent)
                Button(now, strip, Recent, Kit.T("Последние 20 предметов, которые вы ставили на карту.", "The last 20 items you placed on a map."));
            if (dropdown != null)
                dropdown.transform.SetAsLastSibling();
            if (Book.Own.Count > 0 && dropdown == null && now.CustomDropDownPrefab != null)
            {
                var drop = UnityEngine.Object.Instantiate(now.CustomDropDownPrefab, strip);
                added.Add(drop);
                dropdown = drop.GetComponent<CatalogDropdownBehaviour>();
            }
            var mine = new List<CategoryButtonBehaviour>();
            if (dropdown != null)
                foreach (var shelf in Book.Own)
                    mine.Add(Button(now, Row(now, 0).transform, OwnShelf(shelf), Kit.T("Своя категория.", "Your own category.")));
            Tidy(now, mine);
            UISoundBehaviour.Refresh();
        }

        private static GameObject Row(CatalogBehaviour now, int index)
        {
            dropdown.CategoryContainers.RemoveAll(c => c == null);
            while (dropdown.CategoryContainers.Count <= index)
                addRow.Invoke(now, new object[] { dropdown });
            return dropdown.CategoryContainers[index];
        }

        private static CategoryButtonBehaviour Button(CatalogBehaviour now, Transform parent, Category category, string about)
        {
            var go = UnityEngine.Object.Instantiate(now.CategoryButtonPrefab, parent);
            added.Add(go);
            go.SetActive(true);
            var image = go.GetComponent<Image>();
            image.sprite = category.Icon;
            image.preserveAspect = true;
            var tip = go.AddComponent<HasTooltipBehaviour>();
            tip.Text = "<b>" + Kit.Safe(TitleOf(category)) + "</b>" + Environment.NewLine + about;
            var button = go.GetComponentInChildren<CategoryButtonBehaviour>();
            button.CatalogBehaviour = now;
            button.Category = category;
            return button;
        }

        private static bool Wanted(Category category) =>
            Mine(category) || !Book.Hidden.Contains(category.name) && (!Book.VanillaOnly || vanillaCategories.Contains(category));

        private static void Tidy(CatalogBehaviour now, List<CategoryButtonBehaviour> mine)
        {
            foreach (var button in now.CategoryContainer.GetComponentsInChildren<CategoryButtonBehaviour>(true))
                if (button.Category != null && !extras.Contains(button))
                    button.gameObject.SetActive(Wanted(button.Category));
            if (dropdown == null)
                return;
            bool plain = Book.Own.Count == 0 && Book.Hidden.Count == 0 && !Book.VanillaOnly;
            if (plain && !repacked)
                return;
            repacked = !plain;
            var visible = mine.Concat(extras.Where(b => b != null && Wanted(b.Category))).ToList();
            int row = 0;
            for (int i = 0; i < visible.Count; i++)
            {
                row = i / PerRow;
                visible[i].transform.SetParent(Row(now, row).transform, false);
                visible[i].transform.SetAsLastSibling();
                visible[i].gameObject.SetActive(true);
            }
            foreach (var button in extras)
                if (button != null && !Wanted(button.Category))
                {
                    button.gameObject.SetActive(false);
                    button.transform.SetAsLastSibling();
                }
            dropdown.gameObject.SetActive(visible.Count > 0);
        }

        private static bool repacked;

        public static bool Drop(CatalogDropdownBehaviour source, ref bool clicked, float itemY, float moveAmount)
        {
            if (source != dropdown || catalog == null)
                return true;
            clicked = !clicked;
            int rows = 0;
            foreach (var row in source.CategoryContainers)
            {
                if (row == null)
                    continue;
                bool full = row.GetComponentsInChildren<CategoryButtonBehaviour>(true).Any(b => b.Category != null && b.gameObject.activeSelf);
                rows += full ? 1 : 0;
                row.SetActive(clicked && full);
            }
            Lowered = clicked ? moveAmount * rows : 0f;
            catalog.ItemPanel.GetComponent<RectTransform>().offsetMax = CatalogDock.ItemsCorner(itemY) - new Vector2(0f, Lowered);
            return false;
        }

        public static float Lowered { get; private set; }

        public static void Renew()
        {
            search = null;
            if (catalog == null)
                return;
            LinkTiles.Create(catalog);
            Rebuild();
            Explain(catalog.CategoryContainer.parent.GetComponentInChildren<TMP_InputField>(true));
        }

        private static void Explain(TMP_InputField input)
        {
            if (input == null)
                return;
            var tip = input.GetComponent<HasTooltipBehaviour>();
            if (tip == null)
                tip = input.gameObject.AddComponent<HasTooltipBehaviour>();
            else if (!explained)
                return;
            explained = true;
            tip.Text = "<b>" + Kit.T("Поиск", "Search") + "</b>" + Environment.NewLine + Kit.T("Ищет по названию и категории. @мод или @автор покажет только его предметы, @vanilla - предметы самой игры, @favorites - избранное. Можно дописать слово: @vanilla sword", "Looks through names and categories. @mod or @author shows only their items, @vanilla shows items of the game itself, @favorites shows your favorites. You can add a word: @vanilla sword");
        }

        private static void Rebuild()
        {
            if (catalog == null)
                return;
            CatalogDock.Around(() => Buttons(catalog));
        }

        public static bool Select(CatalogBehaviour now, Category category)
        {
            if (!Mine(category))
                return false;
            choose.Invoke(now, new object[] { category });
            now.StartCoroutine(Settle(now, 0));
            return true;
        }

        private static ScrollRect scroll;
        private static bool settling;

        private static IEnumerator Settle(CatalogBehaviour now, int index)
        {
            settling = true;
            var view = now.ItemContainer.GetComponentInParent<ScrollRect>();
            view.verticalNormalizedPosition = 1f;
            for (int i = 0; i < (index > 0 ? 4 : 2); i++)
                yield return new WaitForEndOfFrame();
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)view.transform);
            view.verticalNormalizedPosition = 1f;
            if (index > 0 && Grid(out int columns, out float step))
            {
                var content = view.content;
                float most = Mathf.Max(0f, content.rect.height - view.viewport.rect.height);
                content.anchoredPosition = new Vector2(content.anchoredPosition.x, Mathf.Min(most, index / columns * step));
            }
            settling = false;
            HideStrangers();
            placeTips?.Invoke(now, null);
        }

        private static bool Grid(out int columns, out float step)
        {
            columns = 1;
            step = 1f;
            var grid = catalog.ItemContainer.GetComponent<GridLayoutGroup>();
            if (grid == null)
                return false;
            float room = ((RectTransform)catalog.ItemContainer).rect.width - grid.padding.horizontal + grid.spacing.x;
            columns = Mathf.Max(1, Mathf.FloorToInt((room + 0.001f) / (grid.cellSize.x + grid.spacing.x)));
            step = grid.cellSize.y + grid.spacing.y;
            return step > 0f;
        }

        private static void Scrolled(Vector2 _)
        {
            if (settling || filtered || scroll == null || catalog == null || !Grid(out int columns, out float step))
                return;
            first = Mathf.Max(0, Mathf.RoundToInt(scroll.content.anchoredPosition.y / step)) * columns;
        }

        public static void Shown(CatalogBehaviour now)
        {
            if (now != catalog)
                return;
            filtered = false;
            Unorder();
            foreach (var tile in strangers)
                if (tile != null)
                    tile.SetActive(true);
            strangers.Clear();
            HideStrangers();
            var category = now.SelectedCategory;
            if (category != shown)
            {
                if (shown != null && category != null)
                    pending = null;
                shown = category;
                first = 0;
            }
            var list = ListOf(category);
            if (list == null)
            {
                if (Book.VanillaOnly)
                    foreach (var tile in now.Items)
                        if (tile != null && tile.Item != null && tile.gameObject.activeSelf && !vanilla.Contains(tile.Item))
                            tile.gameObject.SetActive(false);
                return;
            }
            var place = new Dictionary<SpawnableAsset, int>();
            foreach (string name in list)
            {
                var asset = now.GetSpawnable(name);
                if (asset != null && !place.ContainsKey(asset) && (!Book.VanillaOnly || vanilla.Contains(asset)))
                    place.Add(asset, place.Count);
            }
            if (place.Count == 0)
                return;
            bool sortable = category != recent;
            foreach (var tile in now.Items)
            {
                if (tile == null || tile.Item == null || !place.ContainsKey(tile.Item))
                    continue;
                tile.gameObject.SetActive(true);
                moved.Add(tile);
                var drag = tile.GetComponent<ShelfTile>() ?? tile.gameObject.AddComponent<ShelfTile>();
                drag.enabled = sortable;
            }
            foreach (var tile in moved.OrderByDescending(t => place[t.Item]).ToList())
                tile.transform.SetAsFirstSibling();
        }

        private static readonly List<GameObject> strangers = new List<GameObject>();

        private static void HideStrangers()
        {
            if (catalog == null || !Book.VanillaOnly && !Mine(catalog.SelectedCategory))
                return;
            var known = new HashSet<Transform>(catalog.Items.Where(t => t != null).Select(t => Under(t.transform)));
            foreach (Transform tile in catalog.ItemContainer)
                if (tile.gameObject.activeSelf && !known.Contains(tile) && tile.GetComponentInChildren<LinkTile>(true) == null)
                {
                    tile.gameObject.SetActive(false);
                    strangers.Add(tile.gameObject);
                }
        }

        private static Transform Under(Transform tile)
        {
            while (tile.parent != null && tile.parent != catalog.ItemContainer)
                tile = tile.parent;
            return tile;
        }

        private static void Unorder()
        {
            if (moved.Count == 0)
                return;
            var away = new HashSet<ItemButtonBehaviour>(moved.Where(t => t != null));
            moved.Clear();
            if (away.Count == 0)
                return;
            foreach (var tile in away)
            {
                tile.transform.SetAsLastSibling();
                var drag = tile.GetComponent<ShelfTile>();
                if (drag != null)
                    drag.enabled = false;
            }
            Transform before = null;
            foreach (var tile in catalog.Items)
            {
                if (tile == null)
                    continue;
                if (away.Contains(tile))
                    tile.transform.SetSiblingIndex(before != null ? before.GetSiblingIndex() + 1 : LinkTiles.Count);
                before = tile.transform;
            }
        }

        public static bool Dragged(ItemButtonBehaviour tile, PointerEventData data)
        {
            var list = ListOf(shown);
            if (list == null || filtered)
                return false;
            foreach (var other in moved)
            {
                if (other == null || other == tile || !RectTransformUtility.RectangleContainsScreenPoint((RectTransform)other.transform, data.position, data.pressEventCamera))
                    continue;
                string from = Find(list, tile.Item), to = Find(list, other.Item);
                if (from == null || to == null || !CatalogBook.MoveTo(list, from, to))
                    return false;
                changed = true;
                tile.transform.SetSiblingIndex(other.transform.GetSiblingIndex());
                Kit.Tick();
                return true;
            }
            return false;
        }

        private static string Find(List<string> list, SpawnableAsset asset) =>
            list.Contains(asset.name) ? asset.name : list.FirstOrDefault(n => catalog.GetSpawnable(n) == asset);

        public static void SaveIfChanged()
        {
            if (changed)
                Save();
        }

        public static void NewTiles() => search = null;

        public static bool Filter(CatalogBehaviour now, string text)
        {
            if (now != catalog)
                return false;
            Unorder();
            filtered = true;
            lastText = text;
            if (search == null)
            {
                searched = now.Items.Where(t => t != null && t.Item != null && t.Item.VisibleInCatalog).ToList();
                search = new ItemSearch(searched.Select(t => Entry(t.Item)).ToList());
            }
            var favored = new HashSet<string>(Book.Favorites);
            var found = search.Find(text ?? "", i => searched[i] != null && favored.Contains(searched[i].Item.name));
            for (int i = 0; i < found.Length; i++)
            {
                var tile = searched[i];
                if (tile == null)
                    continue;
                bool on = found[i] && (!Book.VanillaOnly || vanilla.Contains(tile.Item));
                if (tile.gameObject.activeSelf != on)
                    tile.gameObject.SetActive(on);
            }
            string plain = (text ?? "").ToLowerInvariant();
            foreach (var tile in now.Contraptions)
                if (tile != null && tile.Local != null)
                    tile.gameObject.SetActive((tile.Local.DisplayName ?? "").ToLowerInvariant().Contains(plain));
            placeTips?.Invoke(now, null);
            return true;
        }

        private static SearchEntry Entry(SpawnableAsset asset)
        {
            var mod = ModOf(asset);
            return new SearchEntry
            {
                Name = asset.name + "\n" + GameText.Translate(asset.name),
                Category = asset.Category != null ? asset.Category.name + "\n" + GameText.Translate(asset.Category.name) : "",
                Vanilla = vanilla.Contains(asset),
                Mod = mod?.Name,
                Author = mod?.Authors == null ? null : string.Join(", ", mod.Authors),
                Tags = mod?.Tags
            };
        }

        public static void Spawned(SpawnableAsset asset)
        {
            if (asset == null || Book.Recent.Count > 0 && Book.Recent[0] == asset.name)
                return;
            Book.Used(asset.name);
            changed = true;
        }

        public static void Opened(CatalogBehaviour now)
        {
            if (now != catalog)
                return;
            now.gameObject.AddComponent<ShelfKeeper>();
            scroll = now.ItemContainer.GetComponentInParent<ScrollRect>();
            if (scroll != null)
                scroll.onValueChanged.AddListener(Scrolled);
            Restore();
            var input = now.CategoryContainer.parent.GetComponentInChildren<TMP_InputField>(true);
            explained = false;
            Explain(input);
            if (WantedMod != null && input != null)
                input.text = ItemSearch.Quote(WantedMod);
            WantedMod = null;
        }

        public static void Restore()
        {
            if (catalog == null || !HasButtons())
                return;
            if (pending == null)
            {
                LeaveHidden();
                return;
            }
            var category = ById(pending);
            if (category == null || !Wanted(category))
            {
                LeaveHidden();
                return;
            }
            string id = pending;
            pending = null;
            if (category == catalog.SelectedCategory && Book.Top == 0)
                return;
            choose.Invoke(catalog, new object[] { category });
            if (id == Book.Category && WantedMod == null)
            {
                first = Book.Top;
                catalog.StartCoroutine(Settle(catalog, Book.Top));
            }
        }

        private static bool HasButtons() => catalog.CategoryContainer != null && catalog.Items.Any();

        private static Category ById(string id)
        {
            if (id == FavoritesId)
                return Book.Favorites.Count > 0 ? Favorites : null;
            if (id == RecentId)
                return Book.ShowRecent ? Recent : null;
            if (id.StartsWith(OwnId, StringComparison.Ordinal))
            {
                var shelf = Book.Own.FirstOrDefault(o => OwnId + o.Id == id);
                return shelf != null ? OwnShelf(shelf) : null;
            }
            return catalog.Catalog.Categories.Concat(catalog.ModdedCatalog).FirstOrDefault(c => c != null && c.name == id);
        }

        private static void LeaveHidden()
        {
            var now = catalog.SelectedCategory;
            bool gone = now != null && (now == favorites && Book.Favorites.Count == 0 || now == recent && !Book.ShowRecent || own.ContainsValue(now) && OwnOf(now) == null);
            if (now != null && !gone && Wanted(now))
                return;
            var next = catalog.Catalog.Categories.Concat(catalog.ModdedCatalog).FirstOrDefault(c => c != null && c.Icon != null && Wanted(c));
            if (next != null)
                catalog.SetCategory(next);
        }

        public static void Closed(CatalogBehaviour now)
        {
            if (!ReferenceEquals(now, catalog))
                return;
            string id = pending ?? IdOf(shown);
            if (id != null && (id != Book.Category || pending == null && first != Book.Top))
            {
                Book.Category = id;
                Book.Top = pending == null ? first : Book.Top;
                changed = true;
            }
            SaveIfChanged();
            catalog = null;
            shown = null;
            search = null;
            searched = null;
            scroll = null;
            dropdown = null;
            settling = filtered = repacked = false;
            Lowered = 0f;
            moved.Clear();
            added.Clear();
            extras.Clear();
            vanilla.Clear();
        }

        private static void Refresh()
        {
            Save();
            if (catalog == null)
                return;
            Rebuild();
            LeaveHidden();
            if (filtered)
                Filter(catalog, lastText);
            else
                Again();
        }

        private static void Again()
        {
            if (catalog.SelectedCategory != null)
                choose.Invoke(catalog, new object[] { catalog.SelectedCategory });
        }

        public static bool IsFavorite(string item) => Book.Favorites.Contains(item);

        public static void ToggleFavorite(string item)
        {
            bool had = Book.Favorites.Count > 0;
            CatalogBook.Toggle(Book.Favorites, item);
            AfterList(favorites, had != Book.Favorites.Count > 0);
            ItemKeys.Repaint();
        }

        private static void AfterList(Category category, bool strip)
        {
            Save();
            if (strip)
            {
                Rebuild();
                LeaveHidden();
            }
            if (shown == category && category != null && !filtered)
                Again();
        }

        private static KeyValuePair<string, Action> Line(string text, Action act) => new KeyValuePair<string, Action>(text, act);

        public static List<KeyValuePair<string, Action>> ItemLines(string item)
        {
            var lines = new List<KeyValuePair<string, Action>>
            {
                Line(IsFavorite(item) ? Kit.T("Убрать из избранного", "Remove from favorites") : Kit.T("В избранное", "Add to favorites"), () =>
                {
                    ItemKeys.Close();
                    ToggleFavorite(item);
                })
            };
            var here = OwnOf(shown);
            if (here != null && here.Items.Contains(item))
                lines.Add(Line(Kit.T("Убрать из этой категории", "Remove from this category"), () =>
                {
                    ItemKeys.Close();
                    here.Items.Remove(item);
                    AfterList(shown, false);
                }));
            lines.Add(Line(Kit.T("Положить в свою категорию", "Put in your own category"), () => AskShelf(item)));
            return lines;
        }

        private static void AskShelf(string item)
        {
            if (Book.Own.Count == 0)
            {
                ItemKeys.Close();
                AskName(null, item);
                return;
            }
            var lines = Book.Own.Select(shelf => Line((shelf.Items.Contains(item) ? "- " : "+ ") + Kit.Safe(shelf.Name), () =>
            {
                ItemKeys.Close();
                CatalogBook.Toggle(shelf.Items, item);
                AfterList(OwnShelf(shelf), false);
            })).ToList();
            lines.Add(Line(Kit.T("Новая категория", "New category"), () =>
            {
                ItemKeys.Close();
                AskName(null, item);
            }));
            ItemKeys.Show(Kit.Safe(item), 460f, lines);
        }

        public static void AskName(OwnCategory shelf, string item)
        {
            DialogBox dialog = null;
            dialog = DialogBoxManager.TextEntry(shelf == null ? Kit.T("Название категории", "Category name") : Kit.T("Новое название", "New name"), shelf?.Name ?? "",
                new DialogButton(Kit.T("Отмена", "Cancel"), true),
                new DialogButton(Kit.T("Готово", "Done"), true, () =>
                {
                    string name = (dialog.EnteredText ?? "").Replace("\u200B", "").Trim();
                    if (name.Length > 40)
                        name = name.Substring(0, 40).Trim();
                    if (name == "" || Book.NameTaken(name, shelf))
                    {
                        Kit.Warn();
                        DialogBoxManager.Notification(name == "" ? Kit.T("Название пустое.", "The name is empty.") : Kit.T("Такая категория уже есть.", "This category already exists."));
                        return;
                    }
                    if (shelf != null)
                    {
                        shelf.Name = name;
                        Refresh();
                        return;
                    }
                    var made = Book.Add(name);
                    if (item != null)
                        made.Items.Add(item);
                    Refresh();
                    AskIcon(made);
                }));
        }

        private static void Remove(OwnCategory shelf) =>
            DialogBoxManager.Dialog(Kit.T("Удалить категорию \"", "Delete the category \"") + Kit.Safe(shelf.Name) + Kit.T("\"? Предметы останутся в игре.", "\"? The items stay in the game."),
                new DialogButton(Kit.T("Удалить", "Delete"), true, () =>
                {
                    Care.Make(Backups.Delete);
                    Book.Own.Remove(shelf);
                    Refresh();
                }),
                new DialogButton(Kit.T("Отмена", "Cancel"), true));

        public static Category UnderMouse(RectTransform canvas)
        {
            if (catalog == null)
                return null;
            return catalog.CategoryContainer.parent.GetComponentsInChildren<CategoryButtonBehaviour>()
                .FirstOrDefault(b => b.Category != null && Popup.Over((RectTransform)b.transform, canvas))?.Category;
        }

        public static bool OverRows(RectTransform canvas)
        {
            if (dropdown == null)
                return false;
            foreach (var row in dropdown.CategoryContainers)
                if (row != null && row.activeInHierarchy && Popup.Over((RectTransform)row.transform, canvas))
                    return true;
            return false;
        }

        private static int Missing(List<string> list) => list.Count(n => catalog.GetSpawnable(n) == null);

        public static List<KeyValuePair<string, Action>> CategoryLines(Category category, Action close, Action<string, List<KeyValuePair<string, Action>>> next)
        {
            var lines = new List<KeyValuePair<string, Action>>();
            void Add(string text, Action act) => lines.Add(Line(text, () =>
            {
                close();
                act();
            }));
            var shelf = OwnOf(category);
            var list = ListOf(category);
            if (shelf != null)
            {
                Add(Kit.T("Переименовать", "Rename"), () => AskName(shelf, null));
                Add(Kit.T("Сменить иконку", "Change the icon"), () => AskIcon(shelf));
                if (Book.Own.IndexOf(shelf) > 0)
                    Add(Kit.T("Сдвинуть влево", "Move left"), () => Shift(shelf, -1));
                if (Book.Own.IndexOf(shelf) < Book.Own.Count - 1)
                    Add(Kit.T("Сдвинуть вправо", "Move right"), () => Shift(shelf, 1));
                Add(Kit.T("Удалить категорию", "Delete the category"), () => Remove(shelf));
            }
            else if (category != null && category == recent)
            {
                Add(Kit.T("Очистить недавние", "Clear recently used"), () =>
                {
                    Book.Recent.Clear();
                    AfterList(recent, false);
                });
                Add(Kit.T("Скрыть недавние", "Hide recently used"), () =>
                {
                    Book.ShowRecent = false;
                    Refresh();
                });
            }
            else if (category != null && !Mine(category))
                Add(Kit.T("Скрыть категорию", "Hide this category"), () => Hide(category));
            if (list != null && category != recent && Missing(list) > 0)
                Add(Kit.T("Убрать недоступные: ", "Remove unavailable: ") + Missing(list), () => AskMissing(category, list));
            if (category != null)
                return lines;
            Add(Book.VanillaOnly ? Kit.T("Показать предметы модов", "Show items of mods") : Kit.T("Только ванильные предметы", "Vanilla items only"), () =>
            {
                Book.VanillaOnly = !Book.VanillaOnly;
                Refresh();
            });
            if (!Book.ShowRecent)
                Add(Kit.T("Показывать недавние", "Show recently used"), () =>
                {
                    Book.ShowRecent = true;
                    Refresh();
                });
            Add(Kit.T("Новая категория", "New category"), () => AskName(null, null));
            if (Book.Hidden.Count > 0)
                lines.Add(Line(Kit.T("Скрытые категории: ", "Hidden categories: ") + Book.Hidden.Count, () => next(Kit.T("Вернуть категорию", "Bring back a category"), HiddenLines(close))));
            return lines;
        }

        private static List<KeyValuePair<string, Action>> HiddenLines(Action close)
        {
            var lines = new List<KeyValuePair<string, Action>>
            {
                Line(Kit.T("Вернуть все", "Bring back all"), () =>
                {
                    close();
                    Book.Hidden.Clear();
                    Refresh();
                })
            };
            lines.AddRange(Book.Hidden.Select(name => Line(Kit.Safe(name), () =>
            {
                close();
                Book.Hidden.Remove(name);
                Refresh();
            })));
            return lines;
        }

        private static void AskMissing(Category category, List<string> list) =>
            DialogBoxManager.Dialog(Kit.T("Убрать из списка предметы, которых сейчас нет в игре? Если их мод просто выключен, они вернутся сами, когда вы его включите.", "Remove the items that are not in the game now? If their mod is only turned off, they come back by themselves when you turn it on."),
                new DialogButton(Kit.T("Убрать", "Remove"), true, () =>
                {
                    list.RemoveAll(n => catalog.GetSpawnable(n) == null);
                    AfterList(category, category == favorites && list.Count == 0);
                }),
                new DialogButton(Kit.T("Отмена", "Cancel"), true));

        private static void Shift(OwnCategory shelf, int by)
        {
            if (Book.Shift(shelf, by))
                Refresh();
        }

        private static void Hide(Category category)
        {
            var left = catalog.Catalog.Categories.Concat(catalog.ModdedCatalog).Count(c => c != null && c != category && c.Icon != null && Wanted(c));
            if (left == 0)
            {
                Kit.Warn();
                return;
            }
            Book.Hidden.Add(category.name);
            Refresh();
        }

        public static string WantedMod;

        public static void ShowModItems(string mod)
        {
            var input = catalog != null ? catalog.CategoryContainer.parent.GetComponentInChildren<TMP_InputField>(true) : null;
            if (input != null)
                input.text = ItemSearch.Quote(mod);
        }
    }

    internal sealed class ShelfKeeper : MonoBehaviour
    {
        private CatalogBehaviour catalog;

        private void Awake() => catalog = GetComponent<CatalogBehaviour>();

        private void OnDestroy() => Shelves.Closed(catalog);
    }

    internal sealed class ShelfTile : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private Image image;

        public void OnBeginDrag(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left)
                return;
            image = GetComponent<Image>();
            Fade(0.45f);
        }

        public void OnDrag(PointerEventData data)
        {
            if (image != null)
                Shelves.Dragged(GetComponent<ItemButtonBehaviour>(), data);
        }

        public void OnEndDrag(PointerEventData data) => Finish();

        private void OnDisable() => Finish();

        private void Finish()
        {
            if (image == null)
                return;
            Fade(1f);
            image = null;
            Shelves.SaveIfChanged();
        }

        private void Fade(float alpha)
        {
            var color = image.color;
            color.a = alpha;
            image.color = color;
        }
    }
}
