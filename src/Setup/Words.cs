using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace DeSwitcher.Setup
{
    internal static class Words
    {
        private static readonly string Saved = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "deSwitcher", "lang.txt");

        public static bool Russian = Read();

        public static string Code => Russian ? "ru" : "en";

        private static bool Read()
        {
            try
            {
                if (File.Exists(Saved))
                    return File.ReadAllText(Saved).Trim() == "ru";
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
            }
            return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru";
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Saved));
                File.WriteAllText(Saved, Code);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
            }
        }

        private static readonly Dictionary<string, (string Ru, string En)> Table = new Dictionary<string, (string, string)>
        {
            ["install"] = ("Установить", "Install"),
            ["update"] = ("Обновить", "Update"),
            ["repair"] = ("Переустановить", "Reinstall"),
            ["play"] = ("Играть", "Play"),
            ["retry"] = ("Попробовать снова", "Try again"),
            ["pick"] = ("Выбрать папку игры", "Choose the game folder"),
            ["other"] = ("Другая папка", "Another folder"),
            ["verify"] = ("Проверить файлы игры", "Verify game files"),
            ["ready"] = ("C# моды для People Playground", "C# mods for People Playground"),
            ["ready.update"] = ("Стоит версия {0}, можно обновить до {1}", "Version {0} is installed, {1} is ready"),
            ["ready.same"] = ("Версия {0} уже стоит. Если что-то сломалось, переустановите её", "Version {0} is already installed. Reinstall it if something broke"),
            ["ready.newer"] = ("Уже стоит версия новее: {0}", "A newer version is already installed: {0}"),
            ["notfound"] = ("Не нашли People Playground. Укажите файл People Playground.exe", "People Playground was not found. Show us People Playground.exe"),
            ["running"] = ("Закройте People Playground, чтобы продолжить", "Close People Playground to continue"),
            ["working"] = ("Устанавливаем...", "Installing..."),
            ["done"] = ("Готово, deSwitcher {0} стоит в игре", "Done, deSwitcher {0} is in the game"),
            ["done.hint"] = ("Значок deSwitcher появится в главном меню слева внизу. Этот файл больше не нужен.", "Look for the deSwitcher badge in the bottom left of the main menu. You can delete this file."),
            ["hint"] = ("Моды и настройки останутся на месте", "Your mods and settings stay where they are"),
            ["e.Failed"] = ("Не получилось. Закройте игру и deSwitcher и попробуйте снова", "That didn't work. Close the game and deSwitcher, then try again"),
            ["e.NotGame"] = ("Это не папка People Playground. Нужен файл People Playground.exe из папки игры", "This is not the People Playground folder. Pick People Playground.exe in the game folder"),
            ["e.BadPackage"] = ("Файл установщика повреждён. Скачайте его заново с deswitchstudio.com", "This installer is damaged. Download it again from deswitchstudio.com"),
            ["e.NeedsVerify"] = ("Файлы игры изменены другим патчем или повреждены. Проверьте их в Steam, потом запустите установщик ещё раз", "The game files are damaged or changed by another patch. Verify them in Steam, then run this again"),
            ["e.NoAccess"] = ("Windows не даёт записать файлы в папку игры", "Windows does not allow writing to the game folder"),
            ["e.GameRunning"] = ("Закройте People Playground, чтобы продолжить", "Close People Playground to continue"),
            ["e.FilesMissing"] = ("При установке пропал файл. Возможно, его убрал антивирус", "A file disappeared during the install. An antivirus may have removed it"),
            ["e.Antivirus"] = ("Установку остановил антивирус", "Your antivirus stopped the install"),
            ["e.Blocked"] = ("Windows не дала запустить deSwitcher", "Windows did not let deSwitcher start"),
            ["e.NoDotNet"] = ("В Windows повреждён .NET Framework 4.8. Установите его заново, перезагрузите компьютер и попробуйте снова", ".NET Framework 4.8 is damaged in your Windows. Install it again, restart your PC and try again"),
            ["dotnet"] = ("Скачать .NET", "Get .NET"),
            ["dotnet.zip"] = ("Или скачайте архив deSwitcher и распакуйте его в папку игры: моды будут работать и без .NET", "Or download the deSwitcher archive and unpack it into the game folder: mods work without .NET too"),
            ["help"] = ("Не получается? Пришлите нам скриншот этого окна", "Still stuck? Send us a screenshot of this window"),
            ["e.Cancelled"] = ("Без разрешения Windows записать файлы в эту папку нельзя", "Windows permission is needed to write to this folder")
        };

        public static string Get(string key, params object[] args) =>
            string.Format(Russian ? Table[key].Ru : Table[key].En, args);
    }
}
