using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeSwitcher.Modes
{
    internal sealed class Details : MonoBehaviour
    {
        private const float Pad = 15f, Linger = 0.12f, Push = 46f, Row = 36f;

        private static Details instance;

        private CatalogBehaviour catalog;
        private CatalogToggleBehaviour toggle;
        private RectTransform frame, area, content, reset, button;
        private Image picture, source;
        private SpawnableAsset asset;
        private TextMeshProUGUI title, text, key, action;
        private ScrollRect scroll;
        private HasTooltipBehaviour over;
        private string item, shown;
        private float left;
        private bool dirty = true;

        public RectTransform Root { get; private set; }

        public static Details Create(RectTransform panel, CatalogBehaviour catalog, CatalogToggleBehaviour toggle)
        {
            var root = Kit.Box(panel, "deSwitcherDetails", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            var details = root.gameObject.AddComponent<Details>();
            details.Root = root;
            details.catalog = catalog;
            details.toggle = toggle;
            details.Build();
            instance = details;
            return details;
        }

        private void Build()
        {
            frame = Kit.Box(Root, "picture", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            Kit.Paint(frame, new Color(0f, 0f, 0f, 0.6f), false);
            picture = Kit.Paint(Kit.Box(frame, "image", Vector2.zero, Vector2.one, new Vector2(8f, 8f), new Vector2(-8f, -8f)), Color.white, false);
            picture.preserveAspect = true;
            title = Kit.OneLine(Kit.Box(Root, "title", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero), "", 31f, Color.white);
            area = Kit.Box(Root, "text", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            Kit.Paint(area, Color.clear);
            scroll = Kit.Scroll(area, out content, 40f);
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            var column = content.gameObject.AddComponent<VerticalLayoutGroup>();
            column.childControlWidth = column.childControlHeight = true;
            column.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            text = Kit.Text(Kit.Fill(content, "text"), "", 22f, new Color(1f, 1f, 1f, 0.8f));
            key = Kit.OneLine(Kit.Box(Root, "key", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero), "", 21f, Color.white);
            reset = Kit.Box(Root, "reset", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            Kit.Reset(reset, () => ItemKeys.Clear(item));
            button = Kit.Box(Root, "set", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            action = Kit.Push(button, "", 22f, () => ItemKeys.Ask(item));
            catalog.SelectionChanged += Changed;
        }

        private void Changed(object sender, EventArgs e) => dirty = true;

        public static void Refresh()
        {
            if (instance != null)
                instance.dirty = true;
        }

        public void Arrange(float width, float height)
        {
            bool tall = height > width;
            float side = tall ? Mathf.Min(width - Pad * 2f, height * 0.38f) : Mathf.Min(200f, height - Pad * 2f - Row, width * 0.36f);
            float x = tall ? Pad : side + Pad * 2f, y = tall ? side + Pad * 2f : Pad, room = width - x - Pad;
            Kit.TopLeft(frame, Pad, Pad, tall ? room : side, side);
            Kit.TopLeft(title.rectTransform, x, y, room, 38f);
            float low = height - Pad - Push, bottom = tall ? low - Row : low;
            Kit.TopLeft(area, x, y + 44f, room, Mathf.Max(20f, bottom - 10f - y - 44f));
            Kit.TopLeft(button, x, low, room, Push);
            float keyX = Pad, keyY = tall ? low - Row : low + (Push - Row) / 2f, keyWidth = tall ? room : side;
            Kit.TopLeft(key.rectTransform, keyX, keyY, keyWidth - 30f, Row);
            Kit.TopLeft(reset, keyX + keyWidth - 22f, keyY + (Row - 16f) / 2f, 16f, 16f);
        }

        private static bool Takes(HasTooltipBehaviour tip) =>
            instance != null && instance.toggle.ToggledOn && tip.transform.IsChildOf(instance.catalog.transform) && tip.GetComponentInParent<EnvironmentSettingsController>() == null;

        public static bool Enter(HasTooltipBehaviour tip)
        {
            if (!Takes(tip))
                return false;
            instance.over = tip;
            instance.left = 0f;
            instance.dirty = true;
            return true;
        }

        public static bool Exit(HasTooltipBehaviour tip)
        {
            if (!Takes(tip))
                return false;
            if (instance.over == tip)
                instance.left = Time.unscaledTime;
            return true;
        }

        private HasTooltipBehaviour Selected()
        {
            var buttons = catalog.SelectedItem != null
                ? catalog.Items.Where(b => b != null && b.Item == catalog.SelectedItem)
                : catalog.SelectedContraption != null ? catalog.Items.Concat(catalog.Contraptions).Where(b => b != null && b.Local != null && b.Local == catalog.SelectedContraptionMetaData) : null;
            return buttons?.FirstOrDefault()?.GetComponent<HasTooltipBehaviour>();
        }

        private void LateUpdate()
        {
            if (left > 0f && Time.unscaledTime - left > Linger || !ReferenceEquals(over, null) && (over == null || !over.isActiveAndEnabled))
            {
                left = 0f;
                over = null;
                dirty = true;
            }
            if (source != null && picture.sprite != Picture())
                picture.sprite = Picture();
            if (!dirty)
                return;
            dirty = false;
            Show(over != null ? over : Selected());
        }

        private Sprite Picture() => source == null ? null : asset != null && asset.ViewSprite != null ? asset.ViewSprite : source.sprite;

        private void Show(HasTooltipBehaviour tip)
        {
            asset = tip != null ? tip.GetComponent<ItemButtonBehaviour>()?.Item : null;
            string full = tip != null ? (tip.Text ?? "").Trim() : "";
            if (full == "" && asset != null)
                full = "<b>" + asset.name + "</b>\n" + asset.Description;
            int line = full.IndexOf('\n');
            string name = line < 0 ? full : full.Substring(0, line).Trim(), about = line < 0 ? "" : full.Substring(line + 1).Trim();
            if (line < 0 && !full.StartsWith("<b>"))
            {
                about = full;
                name = tip != null ? tip.GetComponentInChildren<TextMeshProUGUI>()?.text ?? "" : "";
            }
            if (name.StartsWith("<b>") && name.EndsWith("</b>"))
                name = name.Substring(3, name.Length - 7);
            if (about != "" && char.IsLetterOrDigit(about[about.Length - 1]))
                about += ".";
            title.text = name;
            text.text = tip != null ? about : Kit.DimTag + Kit.T("Наведите на предмет, и здесь будет его описание.", "Hover over an item to read about it here.");
            source = tip != null && (tip.GetComponent<ItemButtonBehaviour>() != null || tip.GetComponentInChildren<CategoryButtonBehaviour>() != null) ? tip.GetComponent<Image>() : null;
            picture.sprite = Picture();
            picture.enabled = picture.sprite != null;
            item = asset != null ? asset.name : null;
            string bound = item != null ? ItemKeys.KeyOf(item) : null;
            key.text = item == null ? "" : Kit.DimTag + (bound == null ? Kit.T("Клавиши нет", "No key") : Kit.T("Клавиша ", "Key ") + Kit.FullTag + bound);
            reset.gameObject.SetActive(bound != null);
            button.gameObject.SetActive(item != null);
            action.text = bound == null ? Kit.T("Назначить клавишу", "Set a key") : Kit.T("Сменить клавишу", "Change the key");
            if (shown == full)
                return;
            shown = full;
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            scroll.verticalNormalizedPosition = 1f;
        }

        private void OnDestroy()
        {
            if (catalog != null)
                catalog.SelectionChanged -= Changed;
            if (instance == this)
                instance = null;
        }
    }
}
