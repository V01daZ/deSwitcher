using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeSwitcher.Modes
{
    internal sealed class RowList
    {
        private const float Step = ModsPage.RowHeight + ModsPage.RowGap;

        private readonly ModsPage page;
        private readonly RectTransform content;
        private readonly ScrollRect scroll;
        private readonly Dictionary<int, ModRowView> live = new Dictionary<int, ModRowView>();
        private readonly Stack<ModRowView> spare = new Stack<ModRowView>();
        private readonly List<int> gone = new List<int>();

        public List<ModCard> Cards { get; private set; } = new List<ModCard>();

        public RowList(ModsPage page, ScrollRect scroll, RectTransform content)
        {
            this.page = page;
            this.scroll = scroll;
            this.content = content;
            scroll.onValueChanged.AddListener(_ => Refresh());
        }

        public void Set(List<ModCard> cards)
        {
            foreach (var row in live.Values)
                Free(row);
            live.Clear();
            Cards = cards;
            content.sizeDelta = new Vector2(content.sizeDelta.x, Mathf.Max(0f, cards.Count * Step - ModsPage.RowGap));
            float most = Mathf.Max(0f, content.sizeDelta.y - scroll.viewport.rect.height);
            if (content.anchoredPosition.y > most)
                content.anchoredPosition = new Vector2(content.anchoredPosition.x, most);
            Refresh();
        }

        private void Free(ModRowView row)
        {
            row.gameObject.SetActive(false);
            spare.Push(row);
        }

        public void Refresh()
        {
            float top = content.anchoredPosition.y, height = scroll.viewport.rect.height;
            int first = Mathf.Max(0, Mathf.FloorToInt(top / Step) - 1), last = Mathf.Min(Cards.Count - 1, Mathf.CeilToInt((top + height) / Step) + 1);
            gone.Clear();
            foreach (var row in live)
                if ((row.Key < first || row.Key > last) && !row.Value.Dragging)
                    gone.Add(row.Key);
            foreach (int i in gone)
            {
                Free(live[i]);
                live.Remove(i);
            }
            for (int i = first; i <= last; i++)
            {
                if (live.ContainsKey(i))
                    continue;
                var row = spare.Count > 0 ? spare.Pop() : ModRowView.Create(page, content, ModsPage.RowHeight);
                row.gameObject.SetActive(true);
                row.Show(Cards[i], i * Step);
                live[i] = row;
            }
        }

        public void Paint()
        {
            foreach (var row in live.Values)
                row.Paint();
        }

        public void ToTop()
        {
            scroll.verticalNormalizedPosition = 1f;
            Refresh();
        }
    }

    internal sealed class ModRowView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private ModsPage page;
        private ModCard card;
        private Image back, thumb;
        private TextMeshProUGUI title, by;
        private GameObject border;
        private RectTransform ghost, chip;
        private CanvasGroup group;
        private bool over;

        public bool Dragging => ghost != null;

        public static ModRowView Create(ModsPage page, RectTransform list, float height)
        {
            var rt = Kit.Box(list, "mod", new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -height), Vector2.zero);
            var row = rt.gameObject.AddComponent<ModRowView>();
            row.page = page;
            row.back = Kit.Paint(rt, Kit.Panel);
            row.group = rt.gameObject.AddComponent<CanvasGroup>();
            row.thumb = Kit.Paint(Kit.Box(rt, "thumbnail", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, -42f), new Vector2(92f, 42f)), Color.white, false);
            row.thumb.preserveAspect = true;
            row.title = Kit.OneLine(Kit.Box(rt, "name", Vector2.zero, Vector2.one, new Vector2(106f, 40f), new Vector2(-10f, -16f)), "", 28f, Color.white, true);
            row.by = Kit.OneLine(Kit.Box(rt, "by", Vector2.zero, Vector2.one, new Vector2(106f, 12f), new Vector2(-10f, -58f)), "", 19f, Kit.Dim);
            var frame = Kit.Fill(rt, "frame");
            Kit.Border(frame, 2f, Kit.Line);
            row.border = frame.gameObject;
            return row;
        }

        public void Show(ModCard now, float y)
        {
            card = now;
            over = false;
            var rt = (RectTransform)transform;
            float height = rt.sizeDelta.y;
            rt.offsetMin = new Vector2(0f, -y - height);
            rt.offsetMax = new Vector2(0f, -y);
            thumb.sprite = page.Thumbnail(card);
            title.text = Kit.Safe(card.Name);
            string extra = page.SortValue(card);
            by.text = (card.Author == "" ? "" : Kit.Safe(card.Author) + "  \u00b7  ") + ModsPage.Source(card) + (extra == "" ? "" : "  \u00b7  " + extra);
            if (chip != null)
                Destroy(chip.gameObject);
            chip = ModsPage.Status(card, false, out string status, out var color) ? Kit.Chip(rt, status, color, 30f, 20f, 60f) : null;
            Paint();
        }

        public void Paint()
        {
            bool main = page.IsMain(card), marked = page.IsMarked(card);
            back.color = main || marked ? new Color(0f, 0f, 0f, 0.69f) : over ? Kit.PanelHover : Kit.Panel;
            border.SetActive(main || marked);
        }

        public void OnPointerEnter(PointerEventData data)
        {
            over = true;
            Paint();
        }

        public void OnPointerExit(PointerEventData data)
        {
            over = false;
            Paint();
        }

        public void OnPointerClick(PointerEventData data)
        {
            if (data.dragging)
                return;
            if (data.button == PointerEventData.InputButton.Right)
            {
                page.Menu(card);
                return;
            }
            if (data.button != PointerEventData.InputButton.Left)
                return;
            bool add = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl), range = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (add || range)
                page.Mark(card, range);
            else if (data.clickCount % 2 == 0)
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
            var picture = Kit.Paint(Kit.Box(ghost, "thumbnail", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, -42f), new Vector2(92f, 42f)), Color.white, false);
            picture.sprite = page.Thumbnail(card);
            picture.preserveAspect = true;
            int count = page.With(card).Count;
            Kit.OneLine(Kit.Box(ghost, "name", Vector2.zero, Vector2.one, new Vector2(106f, 0f), new Vector2(-10f, 0f)), Kit.Safe(card.Name) + (count > 1 ? Kit.DimTag + "  +" + (count - 1) : ""), 28f, Color.white, true);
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
            if (!Drop())
                return;
            if (page.Over(!card.On, data))
                page.Move(card, !card.On);
        }

        private bool Drop()
        {
            if (ghost == null)
                return false;
            Destroy(ghost.gameObject);
            ghost = null;
            group.alpha = 1f;
            return true;
        }

        private void OnDisable() => Drop();
    }
}
