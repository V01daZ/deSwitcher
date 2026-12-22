using System.Collections.Generic;

namespace DeSwitcher.Runtime
{
    public enum Trouble
    {
        None,
        Features,
        Files,
        Loader,
        Game,
        Protection
    }

    internal static class TroubleText
    {
        public static string Badge(Trouble trouble, bool ru)
        {
            switch (trouble)
            {
                case Trouble.Features: return ru ? "часть функций выключена" : "some features are off";
                case Trouble.Files: return ru ? "не хватает файла, установите deSwitcher заново" : "a file is missing, install deSwitcher again";
                case Trouble.Loader: return ru ? "загрузка модов не запустилась" : "mod loading did not start";
                case Trouble.Game: return ru ? "эта версия игры пока не поддерживается" : "this game version is not supported yet";
                case Trouble.Protection: return ru ? "защита не запустилась, моды выключены" : "protection did not start, mods are off";
                default: return "";
            }
        }

        public static string Help(Trouble trouble, bool ru)
        {
            switch (trouble)
            {
                case Trouble.Features:
                    return ru
                        ? "Часть функций deSwitcher не запустилась. Так бывает после обновления игры. Моды, защита и сама игра работают."
                        : "Some deSwitcher features did not start. This can happen after a game update. Mods, protection and the game itself still work.";
                case Trouble.Game:
                    return ru
                        ? "deSwitcher пока не знает эту версию игры. Моды выключены, сама игра работает. Проверьте, не вышла ли новая версия на deswitchstudio.com."
                        : "deSwitcher does not know this game version yet. Mods are off, the game itself works. Check deswitchstudio.com for a new version.";
                case Trouble.Files:
                    return ru
                        ? "Обновлять ничего не нужно, но пропал файл deSwitcher. Часто его удаляет антивирус. Установите deSwitcher заново и добавьте его папку в исключения антивируса."
                        : "You do not need an update, but a deSwitcher file is gone. An antivirus often removes it. Install deSwitcher again and add its folder to the antivirus exclusions.";
                default:
                    return ru
                        ? "Обновлять ничего не нужно, но deSwitcher не смог запуститься. Установите его заново. Если не поможет, пришлите нам файл deSwitcher.log из папки deSwitcher."
                        : "You do not need an update, but deSwitcher could not start. Install it again. If that does not help, send us deSwitcher.log from the deSwitcher folder.";
            }
        }

        public static string Details(string reason, IEnumerable<string> broken) => reason ?? string.Join(", ", broken);
    }
}
