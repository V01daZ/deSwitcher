using System.IO;
using DeSwitcher.Runtime;
using UnityEngine;

namespace DeSwitcher.Modes
{
    internal sealed class PageChoice : MonoBehaviour
    {
        private ModListUiBehaviour list;
        private bool standard;
        private float next;

        private static bool Wanted => File.Exists(Path.Combine(Bootstrap.HomeDir, "menu-standard.txt"));

        public static bool Standard(ModListUiBehaviour list)
        {
            var choice = list.GetComponent<PageChoice>() ?? list.gameObject.AddComponent<PageChoice>();
            choice.list = list;
            return choice.standard = Wanted;
        }

        private void Update()
        {
            if (Time.unscaledTime < next)
                return;
            next = Time.unscaledTime + 1f;
            if (standard != Wanted)
                list.UpdateUi();
        }
    }
}
