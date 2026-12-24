using System;
using System.Collections.Generic;
using System.Linq;
using DeSwitcher.Core;

namespace DeSwitcher.Runtime
{
    public static class Abilities
    {
        public static string Name(string rule, bool ru)
        {
            switch (rule)
            {
                case "net": return ru ? "выход в интернет" : "internet access";
                case "download": return ru ? "скачивание файлов" : "file downloads";
                case "process": return ru ? "запуск программ" : "starting programs";
                case "fs-outside": return ru ? "файлы вне папки игры" : "files outside the game";
                case "fs-write": return ru ? "запись в файлы игры" : "writing game files";
                case "registry": return ru ? "реестр Windows" : "Windows registry";
                case "pinvoke": return ru ? "системные библиотеки" : "system libraries";
                case "asm-load": return ru ? "загрузка другого кода" : "loading other code";
                case "reflection-dangerous": return ru ? "скрытые вызовы" : "hidden calls";
                case "tamper": return ru ? "изменение кода игры или загрузчика" : "changing the code of the game or the loader";
                case "codegen": return ru ? "создание кода на ходу" : "creating code while running";
                case "serialization": return ru ? "небезопасная распаковка данных" : "unsafe data unpacking";
                case "env": return ru ? "сведения о системе" : "system details";
                case "obfuscation": return ru ? "запутанный код" : "obfuscated code";
                case "unsafe": return ru ? "прямая работа с памятью" : "raw memory access";
                case "unreadable": return ru ? "код не читается" : "unreadable code";
                default: return rule;
            }
        }

        public static string Why(string rule, bool ru)
        {
            switch (rule)
            {
                case "net": return ru ? "Нужен, чтобы проверять обновления или играть по сети. Через него же можно отправить ваши данные чужому человеку." : "Used to check for updates or play online. The same way your data can be sent to a stranger.";
                case "download": return ru ? "Мод может докачать картинки и звуки, которые не вошли в него. Но что именно придёт с сервера, заранее не проверить." : "A mod can fetch pictures and sounds that did not fit in it. What the server sends cannot be checked in advance.";
                case "process": return ru ? "Иногда так открывают папку или страницу. Но так же запускают и вредные программы." : "Sometimes used to open a folder or a page. Harmful programs are started the same way.";
                case "fs-outside": return ru ? "Мод может хранить там настройки. Но там же лежат ваши документы и файлы других программ." : "A mod can keep settings there. Your documents and files of other programs are there too.";
                case "fs-write": return ru ? "Нужна для сохранений и настроек мода. Ею можно и испортить файлы игры." : "Used for saves and settings of the mod. It can also damage game files.";
                case "registry": return ru ? "Обычным модам он почти не нужен. Через него программы прописывают себя в автозапуск." : "Mods almost never need it. Programs use it to start together with Windows.";
                case "pinvoke": return ru ? "Так большие моды обращаются к Windows напрямую. Это даёт моду почти те же права, что у обычной программы." : "Big mods use this to talk to Windows directly. It gives a mod nearly the same rights as a normal program.";
                case "asm-load": return ru ? "Большие моды держат свой код в отдельных dll. Проверить можно только то, что лежит в папке мода." : "Big mods keep their code in separate dll files. Only what lies in the mod folder can be checked.";
                case "reflection-dangerous": return ru ? "Мод вызывает функции по имени, и по коду не видно, какие именно." : "The mod calls functions by name, so the code does not show which ones.";
                case "tamper": return ru ? "Большие моды так меняют поведение игры. Этим же способом можно мешать защите." : "Big mods change the game this way. The same way can get in the way of protection.";
                case "codegen": return ru ? "Ускоряет сложные моды. Но код, который появляется на ходу, нельзя проверить заранее." : "Speeds up complex mods. Code that appears while running cannot be checked in advance.";
                case "serialization": return ru ? "Так читают сохранённые данные. Испорченный файл при этом может запустить чужой код." : "Used to read saved data. A crafted file can start foreign code this way.";
                case "env": return ru ? "Обычно так узнают путь к папке. Но видно и имя пользователя, и имя компьютера." : "Usually used to find a folder. It also shows the user name and the computer name.";
                case "obfuscation": return ru ? "Авторы прячут код, чтобы его не украли. Проверить такой код труднее." : "Authors hide code so nobody steals it. Such code is harder to check.";
                case "unsafe": return ru ? "Нужна для скорости. Ошибка в таком коде может закрыть игру." : "Used for speed. A mistake in such code can crash the game.";
                case "unreadable": return ru ? "Файл повреждён или защищён, поэтому проверить его не удалось." : "The file is damaged or protected, so it could not be checked.";
                default: return "";
            }
        }

        public static string List(IEnumerable<string> rules, bool ru) => string.Join(", ", (rules ?? new string[0]).Select(r => Name(r, ru)).Distinct());

        private static readonly string[] Telling = { "net", "process", "fs-outside", "registry", "asm-load", "pinvoke" };

        public static bool BringsCode(IEnumerable<Finding> findings)
        {
            var bad = findings.Where(f => f.Severity == Severity.Dangerous && f.Detail != null).ToList();
            return bad.Any(f => f.RuleId == "net") && bad.Any(f => f.RuleId == "asm-load" || f.RuleId == "fs-write" && f.Detail.IndexOf(".dll", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        public static string Hosts(IEnumerable<Finding> findings) =>
            string.Join(", ", findings.Where(f => f.RuleId == "host" && f.Detail != null).Select(f => f.Detail.Substring(f.Detail.LastIndexOf(": ", StringComparison.Ordinal) + 1).Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Take(6));

        public static string Absent(IEnumerable<Finding> findings, bool ru)
        {
            var rules = SecurityBook.RulesOf(findings);
            return rules.Contains("unreadable") ? "" : List(Telling.Where(r => !rules.Contains(r)), ru);
        }

        public static string Level(Risk risk, bool ru)
        {
            switch (risk)
            {
                case Risk.Attention: return ru ? "стоит обратить внимание" : "requires attention";
                case Risk.Elevated: return ru ? "повышенный риск" : "elevated risk";
                case Risk.Known: return ru ? "известная угроза" : "known threat";
                default: return "";
            }
        }

        public static string Event(SecurityNote note, bool ru)
        {
            string list = List((note.Detail ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries), ru);
            switch (note.Kind)
            {
                case SecurityBook.Held: return (ru ? "остановлен до вашего решения: " : "held until you decide: ") + list;
                case SecurityBook.Threat: return ru ? "известная угроза, не загружен" : "known threat, not loaded";
                case SecurityBook.Tampered: return ru ? "файлы платного мода изменены, не загружен" : "files of a paid mod were changed, not loaded";
                case SecurityBook.Off: return ru ? "вы оставили его выключенным" : "you kept it disabled";
                case SecurityBook.Once: return ru ? "вы разрешили его один раз" : "you allowed it once";
                case SecurityBook.Trust: return ru ? "вы доверились этой версии" : "you trusted this version";
                case SecurityBook.Untrust: return ru ? "вы отозвали доверие" : "you took the trust back";
                case SecurityBook.Quarantine: return ru ? "отправлен в карантин" : "moved to quarantine";
                case SecurityBook.Back: return ru ? "возвращён из карантина" : "put back from quarantine";
                case SecurityBook.Gained: return (ru ? "после обновления появилось: " : "new after an update: ") + list;
                case SecurityBook.LoaderFound: return ru ? "найден посторонний загрузчик" : "unknown code loader found";
                case SecurityBook.LoaderKept: return ru ? "вы оставили этот загрузчик" : "you kept this loader";
                case SecurityBook.LoaderRemoved: return ru ? "загрузчик убран" : "the loader was removed";
                case SecurityBook.RivalOff: return ru ? "вы выключили второй загрузчик" : "you turned the second loader off";
                default: return note.Kind;
            }
        }
    }
}
