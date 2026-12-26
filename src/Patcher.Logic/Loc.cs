using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace DeSwitcher.Patcher.Logic
{
    public enum Lang
    {
        Ru,
        En
    }

    public static class Loc
    {
        private static readonly string Saved = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "deSwitcher", "lang.txt");

        public static Lang Current = Read(Saved);

        public static Lang Read(string file)
        {
            try
            {
                return Pick(File.Exists(file) ? File.ReadAllText(file) : null, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
            }
            catch
            {
                return Pick(null, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
            }
        }

        public static Lang Pick(string saved, string system)
        {
            string code = saved?.Trim();
            return (code == "ru" || code == "en" ? code : system) == "ru" ? Lang.Ru : Lang.En;
        }

        public static void Save(string gameHome)
        {
            Write(Saved);
            if (gameHome != null && Directory.Exists(gameHome))
                Write(Path.Combine(gameHome, "lang.txt"));
        }

        private static void Write(string file)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file, Current == Lang.Ru ? "ru" : "en");
            }
            catch
            {
            }
        }

        private static readonly Dictionary<string, (string Ru, string En)> Table = new Dictionary<string, (string, string)>
        {
            ["menu.exit"] = ("выйти", "quit"),
            ["menu.lang"] = ("english", "русский"),
            ["count"] = ("{0} из {1}", "{0} of {1}"),
            ["checking"] = ("проверяем {0} из {1}", "checking {0} of {1}"),
            ["not.checked"] = ("проверить не получилось", "could not check"),
            ["checked"] = ("проверено в {0}", "checked at {0}"),
            ["search"] = ("поиск", "search"),
            ["search.none"] = ("Ничего не найдено", "Nothing found"),
            ["on.all"] = ("Включить все", "Enable all"),
            ["off.all"] = ("Выключить все", "Disable all"),
            ["turn.on"] = ("Включить", "Enable"),
            ["turn.off"] = ("Выключить", "Disable"),
            ["by"] = ("автор", "by"),
            ["for"] = ("для", "for"),
            ["from.site"] = ("с нашего сайта", "from our site"),
            ["from.folder"] = ("папка Mods", "Mods folder"),
            ["state.on"] = ("АКТИВЕН", "ACTIVE"),
            ["state.off"] = ("ВЫКЛЮЧЕН", "INACTIVE"),
            ["state.suspicious"] = ("ПОДОЗРИТЕЛЬНЫЙ", "SUSPICIOUS"),
            ["state.error"] = ("ОШИБКА В КОДЕ", "CODE ERROR"),
            ["state.dangerous"] = ("ОПАСНЫЙ", "DANGEROUS"),
            ["state.checking"] = ("ПРОВЕРКА", "CHECKING"),
            ["state.held"] = ("НЕ РАЗРЕШЁН", "NOT ALLOWED"),
            ["held"] = ("Не разрешены: ", "Not allowed: "),
            ["decide"] = ("Решить...", "Decide..."),
            ["state.quarantine"] = ("В КАРАНТИНЕ", "IN QUARANTINE"),
            ["set.live"] = ("Моды без перезапуска игры", "Mods without restarting the game"),
            ["set.live.note"] = ("Подпишитесь на мод или положите его в папку Mods, потом выйдите в меню и обратно. Новое уже будет в игре", "Subscribe to a mod or drop it into the Mods folder, then go to the menu and back. It will already be in the game"),
            ["set.menu"] = ("Меню модов в игре", "Mods menu in the game"),
            ["set.menu.note"] = ("Страница модов от deSwitcher или обычная, как в самой игре. Меняется сразу", "The deSwitcher mods page or the standard one from the game. Changes at once"),
            ["set.menu.standard"] = ("обычное", "standard"),
            ["set.about"] = ("Описание предметов в каталоге", "Item descriptions in the catalog"),
            ["set.about.note"] = ("Панель с картинкой и описанием под предметами. Если выключить, подсказки снова будут появляться у курсора", "A panel with the picture and description below the items. When it is off, tips appear next to the cursor again"),
            ["set.links"] = ("Плитки Discord и сайта в каталоге", "Discord and Get mods tiles in the catalog"),
            ["set.links.note"] = ("Две плитки в начале первой категории: наш Discord и сайт с модами. Меняется сразу", "Two tiles at the start of the first category: our Discord and the mods website. Changes right away"),
            ["set.safe"] = ("Запуск без модов", "Start without mods"),
            ["set.safe.note"] = ("Один следующий запуск игры будет без модов. Сами моды и настройки останутся. То же самое, если держать Shift при запуске", "The next start of the game, once, is without mods. The mods and settings stay. Holding Shift while the game starts does the same"),
            ["set.sounds"] = ("Звуки", "Sounds"),
            ["set.sounds.note"] = ("Те же звуки кнопок, что в People Playground. Появятся после первого запуска игры", "The same button sounds as in People Playground. They appear after the game has started once"),
            ["set.lang"] = ("Язык", "Language"),
            ["set.lang.note"] = ("Язык лаунчера и окон в игре", "Language of the launcher and the in-game windows"),
            ["set.folder"] = ("Папка игры", "Game folder"),
            ["set.panels"] = ("Окна и панели", "Windows and panels"),
            ["set.panels.do"] = ("Вернуть всё на место", "Put everything back"),
            ["set.panels.note"] = ("Каталог и столбики модов встанут так, как были сразу после установки. Клавиши предметов останутся", "The catalog and mod columns go back to where they were after installing. Item keys stay"),
            ["set.panels.done"] = ("Готово, всё на своих местах", "Done, everything is back in place"),
            ["set.remove"] = ("Удаление", "Remove"),
            ["set.remove.note"] = ("C# моды перестанут загружаться. Сами моды останутся", "C# mods will stop loading. The mods themselves stay"),
            ["ask.remove"] = ("Удалить deSwitcher из игры? Сами моды останутся в папке", "Remove deSwitcher from the game? The mods stay in the folder"),
            ["ask.delete"] = ("Удалить мод {0} навсегда? Вернуть его не получится", "Delete the mod {0} forever? It cannot be brought back"),
            ["remove"] = ("Удалить", "Remove"),
            ["ok"] = ("Понятно", "OK"),
            ["on"] = ("Вкл", "On"),
            ["off"] = ("Выкл", "Off"),
            ["close.game"] = ("Закройте People Playground и попробуйте снова", "Close People Playground and try again"),
            ["game.verify"] = ("Файлы игры изменены другим патчем или повреждены. В Steam: правый клик по People Playground, Свойства, Установленные файлы, Проверить целостность. Потом запустите deSwitcher ещё раз", "The game files are damaged or changed by another patch. In Steam, right-click People Playground, Properties, Installed Files, Verify integrity. Then start deSwitcher again"),
            ["game.busy"] = ("Не получается прочитать файлы игры. Если Steam сейчас обновляет игру, дождитесь конца и попробуйте снова", "The game files cannot be read. If Steam is updating the game, wait for it to finish and try again"),
            ["file.gone"] = ("Файл version.dll пропал сразу после установки. Скорее всего, его убрал антивирус. Добавьте папку игры в исключения антивируса и нажмите включить ещё раз", "The file version.dll disappeared right after the install. An antivirus has most likely removed it. Add the game folder to its exceptions and press enable again"),
            ["not.started"] = ("В прошлый раз игра запустилась без deSwitcher. Чаще всего так делает антивирус: добавьте папку игры в его исключения и запустите игру снова", "Last time the game started without deSwitcher. An antivirus is the usual reason: add the game folder to its exceptions and start the game again"),
            ["no.access"] = ("Windows не даёт менять файлы в папке игры. Закройте deSwitcher и запустите его от имени администратора", "Windows does not allow changing files in the game folder. Close deSwitcher and run it as administrator"),
            ["no.permission"] = ("Без разрешения Windows изменить папку игры нельзя. Нажмите ещё раз и согласитесь", "The game folder cannot be changed without permission from Windows. Try again and allow it"),
            ["op.failed"] = ("Не получилось. Закройте игру, подождите минуту и попробуйте снова. Если не поможет, проверьте файлы игры в Steam", "That did not work. Close the game, wait a minute and try again. If it still fails, verify the game files in Steam"),
            ["check.missing"] = ("Не хватает файла deSwitcher.Compiler.exe, поэтому проверить моды нельзя. Скорее всего, его убрал антивирус. Установите deSwitcher заново", "The file deSwitcher.Compiler.exe is missing, so mods cannot be checked. An antivirus has most likely removed it. Install deSwitcher again"),
            ["wait"] = ("Подождите немного, заканчиваем проверку модов", "One moment, finishing the mod check"),
            ["crash"] = ("Что-то пошло не так, но deSwitcher продолжает работать. Если это повторится, пришлите нам скриншот", "Something went wrong, but deSwitcher keeps running. If it happens again, send us a screenshot"),
            ["not.saved"] = ("Не получилось сохранить: ", "Could not save: "),
            ["subtitle"] = ("Защита от Switch Studio", "Protection by Switch Studio"),
            ["banner"] = ("Безопасные моды скачивайте только с deswitchstudio.com - мы проверяем каждый вручную.", "Download safe mods only from deswitchstudio.com - we check every one by hand."),
            ["home.r1"] = ("Проверяем код каждого мода перед запуском игры", "We check every mod's code before the game starts"),
            ["home.r2"] = ("Опасный мод не загрузится без вашего решения", "A dangerous mod won't load without your say-so"),
            ["home.r3"] = ("Моды с нашего сайта проверены вручную", "Mods from our site are checked by hand"),
            ["mods.off"] = ("Моды выключены", "Mods are off"),
            ["mods.on"] = ("Моды включены", "Mods are on"),
            ["enable"] = ("Включить моды", "Enable mods"),
            ["pick.game"] = ("Папка игры…", "Game folder…"),
            ["guard.on"] = ("Защита активна", "Protection on"),
            ["nav.home"] = ("Главная", "Home"),
            ["nav.mods"] = ("Моды", "Mods"),
            ["nav.quarantine"] = ("Карантин", "Quarantine"),
            ["nav.settings"] = ("Настройки", "Settings"),
            ["nav.info"] = ("Инфо", "Info"),
            ["info.creator"] = ("создал в 2026 году", "created in 2026 by"),
            ["info.version"] = ("версия", "version"),
            ["info.game"] = ("для", "for"),
            ["info.team"] = ("Команда", "Contributors"),
            ["info.helper"] = ("помощник", "helper"),
            ["info.report"] = ("Сообщить о проблеме", "Report a problem"),
            ["tag.clean"] = ("чисто", "clean"),
            ["tag.trusted"] = ("доверенный", "trusted"),
            ["tag.suspicious"] = ("подозрительный", "suspicious"),
            ["tag.dangerous"] = ("опасный", "dangerous"),
            ["tag.blocked"] = ("в чёрном списке", "blacklisted"),
            ["payload.misplaced"] = ("Файлы deSwitcher лежат прямо в папке игры. Распакуйте архив целиком: рядом с People Playground.exe должна быть одна папка deSwitcher.", "The deSwitcher files are placed directly in the game folder. Extract the whole archive: next to People Playground.exe there should be one deSwitcher folder."),
            ["scan.none"] = ("Модов не найдено", "No mods found"),
            ["lastcheck"] = ("Последняя проверка", "Last check"),
            ["remove.patch"] = ("Удалить deSwitcher из игры", "Remove deSwitcher from the game"),
            ["open.folder"] = ("Открыть папку игры", "Open game folder"),
            ["quarantine.restore"] = ("Вернуть", "Restore"),
            ["quarantine.delete"] = ("Удалить навсегда", "Delete forever"),
            ["quarantine.steam"] = ("Отписаться в Steam", "Unsubscribe in Steam"),
            ["quarantine.empty"] = ("В карантине пусто", "Quarantine is empty"),
            ["danger.one"] = ("Мод ждёт вашего решения", "A mod needs your decision"),
            ["danger.many"] = ("Моды ждут вашего решения: ", "Mods need your decision: "),
            ["danger.body"] = ("deSwitcher пока не загрузил этот мод: в его коде есть то, что большинству модов не нужно. Это ещё не значит, что он вредный.", "deSwitcher did not load this mod yet: its code has something most mods do not need. This does not mean it is harmful."),
            ["danger.pick"] = ("deSwitcher пока не загрузил эти моды. Нажмите на те, которым доверяете.", "deSwitcher did not load these mods yet. Click the ones you trust."),
            ["danger.known"] = ("известная угроза, включить нельзя", "known threat, cannot be turned on"),
            ["danger.warn"] = ("Разрешённый мод получит доступ к тому же, что и вы: файлам, паролям, аккаунтам. Если он изменится, deSwitcher спросит снова.", "An allowed mod can reach everything you can: files, passwords, accounts. If it changes, deSwitcher asks again."),
            ["danger.later"] = ("Решить позже", "Decide later"),
            ["danger.trust"] = ("Доверяю", "Trust"),
            ["danger.downloads"] = ("Похоже, этот мод сам качает файлы из интернета. При первом запуске игра может зависнуть на несколько минут, не закрывайте её.", "This mod seems to download files from the internet by itself. On the first start the game may freeze for a few minutes, do not close it."),
            ["danger.quarantine"] = ("В карантин", "Quarantine"),
            ["cancel"] = ("Отмена", "Cancel"),
            ["finding.net"] = ("выход в интернет", "connects to the internet"),
            ["finding.process"] = ("запуск программ", "launches programs"),
            ["finding.fs-outside"] = ("доступ к файлам вне игры", "reads files outside the game"),
            ["finding.registry"] = ("доступ к реестру Windows", "touches the Windows registry"),
            ["finding.pinvoke"] = ("вызов системных библиотек", "calls system libraries"),
            ["finding.asm-load"] = ("загрузка другого кода", "loads other code"),
            ["finding.reflection-dangerous"] = ("скрытые вызовы", "hidden calls"),
            ["finding.env"] = ("чтение данных системы", "reads system data"),
            ["finding.serialization"] = ("опасная распаковка данных", "unsafe data unpacking"),
            ["finding.codegen"] = ("создание кода на лету", "generates code at runtime"),
            ["finding.obfuscation"] = ("запутанный код", "obfuscated code"),
            ["finding.unsafe"] = ("работа с памятью напрямую", "raw memory access"),
            ["finding.tamper"] = ("изменение кода игры или загрузчика", "changes the code of the game or the loader"),
            ["finding.fs-write"] = ("запись в файлы игры", "writes into game files"),
            ["finding.unreadable"] = ("повреждённый код", "corrupt code"),
        };

        public static string T(string key)
        {
            if (Table.TryGetValue(key, out var pair))
                return Current == Lang.Ru ? pair.Ru : pair.En;
            return key;
        }
    }
}
