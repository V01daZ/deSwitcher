using UnityEngine;
using UnityEngine.UI;

namespace DeSwitcher.Runtime
{
    internal static class Shield
    {
        private static GameObject cover;

        public static void Set(bool up)
        {
            if (cover == null)
            {
                if (!up)
                    return;
                cover = new GameObject("deSwitcherShield", typeof(RectTransform));
                Object.DontDestroyOnLoad(cover);
                var canvas = cover.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 32000;
                cover.AddComponent<GraphicRaycaster>();
                var area = new GameObject("Area", typeof(RectTransform));
                var rect = (RectTransform)area.transform;
                rect.SetParent(cover.transform, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                area.AddComponent<Image>().color = Color.clear;
            }
            if (cover.activeSelf != up)
                cover.SetActive(up);
        }
    }
}
