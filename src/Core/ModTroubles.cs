using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace DeSwitcher.Core
{
    public enum TroubleKind
    {
        Unknown,
        GameVersion,
        NoLibrary,
        NoType,
        Code,
        Files,
        GameApi,
        Clash,
        Start,
        NoScripts,
        NoEntry,
        NoDownload,
        BadLink,
        NoCompiler
    }

    public sealed class ModTrouble
    {
        public TroubleKind Kind;
        public string What;
    }

    public static class ModTroubles
    {
        public const string NoCompiler = "deSwitcher compiler is not available: ";

        private static readonly Regex Line = new Regex(@"(?:^|\s)(CS\d{4}): (.*)$", RegexOptions.CultureInvariant);
        private static readonly Regex Quoted = new Regex(@"'([^']+)'", RegexOptions.CultureInvariant);
        private static readonly Regex Library = new Regex(@"(?:assembly:? |Unable to load DLL )'?([^'\r\n]+?)'?(?:, Version|'|\.? The |$|\r|\n)", RegexOptions.CultureInvariant);
        private static readonly string[] Members = { "CS1061", "CS0117", "CS1501", "CS7036", "CS1503", "CS0122", "CS0619", "CS0272", "CS0200", "CS1739", "CS1729", "CS0029", "CS0266", "CS0191", "CS0426" };

        public static ModTrouble Compile(string text, string gameVersion, Func<string, bool> inGame)
        {
            var lines = Lines(text);
            if (lines.Any(l => l.StartsWith(CodeLink.NotDownloaded, StringComparison.Ordinal)))
                return Of(TroubleKind.NoDownload, null);
            if (lines.Any(l => l.StartsWith(CodeLink.Broken, StringComparison.Ordinal)))
                return Of(TroubleKind.BadLink, null);
            if (lines.Any(l => l.StartsWith(NoCompiler, StringComparison.Ordinal)))
                return Of(TroubleKind.NoCompiler, null);
            string missing = lines.FirstOrDefault(l => l.StartsWith("Missing script: ", StringComparison.Ordinal));
            if (missing != null)
                return Of(TroubleKind.Files, missing.Substring(16).Trim());
            if (lines.Any(l => l == "Scripts point outside the mod folder"))
                return Of(TroubleKind.Files, null);
            if (lines.Any(l => l == "mod.json has no Scripts"))
                return Of(TroubleKind.NoScripts, null);
            var errors = lines.Select(l => Line.Match(l)).Where(m => m.Success).Select(m => new { Code = m.Groups[1].Value, Names = Quoted.Matches(m.Groups[2].Value).Cast<Match>().Select(q => q.Groups[1].Value).ToArray() }).ToList();
            if (errors.Count == 0)
                return Of(TroubleKind.Unknown, null);
            bool old = Old(gameVersion);
            var library = errors.FirstOrDefault(e => e.Code == "CS0012" && e.Names.Length > 1);
            if (library != null)
                return Of(TroubleKind.NoLibrary, library.Names[1].Split(',')[0]);
            var type = errors.FirstOrDefault(e => e.Code == "CS0246" || e.Code == "CS0234");
            if (type != null)
            {
                string name = type.Names.Length > 1 && type.Code == "CS0234" ? type.Names[1] + "." + type.Names[0] : type.Names.FirstOrDefault();
                return Of(old ? TroubleKind.GameVersion : TroubleKind.NoType, name);
            }
            var member = errors.FirstOrDefault(e => Members.Contains(e.Code) && e.Names.Any(n => Known(n, inGame)));
            if (member != null)
                return Of(old ? TroubleKind.GameVersion : TroubleKind.GameApi, member.Code == "CS1061" || member.Code == "CS0117" ? string.Join(".", member.Names.Take(2)) : member.Names.First());
            return Of(TroubleKind.Code, null);
        }

        public static ModTrouble Start(Exception error, string gameVersion)
        {
            while (error is System.Reflection.TargetInvocationException || error is TypeInitializationException)
            {
                if (error.InnerException == null)
                    break;
                error = error.InnerException;
            }
            if (error is System.Reflection.ReflectionTypeLoadException load && load.LoaderExceptions != null && load.LoaderExceptions.Any(e => e != null))
                error = load.LoaderExceptions.First(e => e != null);
            string text = error?.Message ?? "";
            if (error is DllNotFoundException)
                return Of(TroubleKind.NoLibrary, Named(text) ?? Clean(text));
            if (error is BadImageFormatException)
                return Of(TroubleKind.Files, null);
            if (error is System.IO.FileNotFoundException || error is System.IO.FileLoadException || error is System.IO.DirectoryNotFoundException)
            {
                string name = Named(text);
                if (name != null && text.IndexOf("assembly", StringComparison.OrdinalIgnoreCase) >= 0)
                    return Of(TroubleKind.NoLibrary, name);
                string file = Quoted.Match(text) is Match m && m.Success ? m.Groups[1].Value : text.IndexOf('"') >= 0 ? text.Split('"')[1] : null;
                return Of(TroubleKind.Files, file == null ? null : file.Split('\\', '/').Last());
            }
            if (error is TypeLoadException || error is MissingMemberException || error is BadImageFormatException)
                return text.IndexOf("Harmony", StringComparison.Ordinal) >= 0
                    ? Of(TroubleKind.Clash, "Harmony")
                    : Of(Old(gameVersion) ? TroubleKind.GameVersion : TroubleKind.GameApi, null);
            return Of(error == null ? TroubleKind.Unknown : TroubleKind.Start, null);
        }

        public static string Short(TroubleKind kind, string what, bool ru)
        {
            string name = string.IsNullOrWhiteSpace(what) ? null : what.Length > 80 ? what.Substring(0, 80) + "..." : what;
            switch (kind)
            {
                case TroubleKind.GameVersion:
                    return ru ? "Мод сделан для другой версии игры, и в этой версии ему чего-то не хватает." : "The mod was made for another game version, and something it needs is gone in this one.";
                case TroubleKind.NoLibrary:
                    return (ru ? "Моду не хватает библиотеки" : "The mod needs a library that is missing") + (name == null ? "." : ": " + name + ".");
                case TroubleKind.NoType:
                    return (ru ? "Код мода обращается к тому, чего нет ни в моде, ни в игре" : "The code of the mod uses something that is neither in the mod nor in the game") + (name == null ? "." : ": " + name + ".");
                case TroubleKind.Code:
                    return ru ? "В коде мода есть ошибка, поэтому он не собирается." : "There is an error in the code of the mod, so it cannot be built.";
                case TroubleKind.Files:
                    return name == null ? (ru ? "Файлы мода повреждены или их не хватает." : "The files of the mod are damaged or incomplete.") : (ru ? "Не хватает файла мода: " : "A file of the mod is missing: ") + name + ".";
                case TroubleKind.GameApi:
                    return (ru ? "Мод обращается к части игры, которой в этой версии нет" : "The mod uses a part of the game that this version does not have") + (name == null ? "." : ": " + name + ".");
                case TroubleKind.Clash:
                    return (ru ? "Моду нужна другая версия библиотеки" : "The mod needs another version of a library") + (name == null ? "." : ": " + name + ".");
                case TroubleKind.Start:
                    return ru ? "Мод загрузился, но при запуске в его коде случилась ошибка. Часть его функций может не работать." : "The mod loaded, but its code failed while starting. Some of its features may not work.";
                case TroubleKind.NoScripts:
                    return ru ? "В mod.json не указано ни одного файла с кодом." : "mod.json does not list any code files.";
                case TroubleKind.NoEntry:
                    return (ru ? "Мод загрузился, но запускать нечего: в его коде нет класса, который указан в mod.json" : "The mod loaded, but there is nothing to start: its code has no class named in mod.json") + (name == null ? "." : ", " + name + ".");
                case TroubleKind.NoDownload:
                    return ru ? "Автор хранит код этого мода на GitHub, и скачать его не получилось." : "The author keeps the code of this mod on GitHub, and it could not be downloaded.";
                case TroubleKind.BadLink:
                    return ru ? "Автор хранит код этого мода на GitHub, но ссылка на него не работает." : "The author keeps the code of this mod on GitHub, but the link to it does not work.";
                case TroubleKind.NoCompiler:
                    return ru ? "deSwitcher не смог собрать мод на этом компьютере. Мод тут ни при чём." : "deSwitcher could not build the mod on this PC. The mod is not the cause.";
                default:
                    return ru ? "Мод не загрузился, точную причину определить не удалось." : "The mod did not load, and the exact reason is not clear.";
            }
        }

        public static string Advice(TroubleKind kind, bool ru)
        {
            switch (kind)
            {
                case TroubleKind.NoDownload:
                    return ru ? "Проверьте интернет и нажмите \"Обновить список\". Он нужен один раз, потом мод работает и без него." : "Check your internet connection and press \"Refresh list\". It is needed once, after that the mod works offline.";
                case TroubleKind.GameVersion:
                case TroubleKind.GameApi:
                case TroubleKind.BadLink:
                    return ru ? "Проверьте, нет ли у мода обновления. Если нет, исправить это может только автор." : "Check whether the mod has an update. If not, only the author can fix it.";
                case TroubleKind.NoLibrary:
                case TroubleKind.NoType:
                    return ru ? "Посмотрите на странице мода, не нужен ли ему другой мод. Если нет, поставьте мод заново." : "See on the page of the mod whether it needs another mod. If not, install the mod again.";
                case TroubleKind.Files:
                case TroubleKind.NoScripts:
                    return ru ? "Удалите папку мода и поставьте его заново. Для Workshop: отпишитесь и подпишитесь снова." : "Delete the folder of the mod and install it again. For the Workshop: unsubscribe and subscribe again.";
                case TroubleKind.Clash:
                    return ru ? "Попробуйте выключить другие моды, которые поставили вместе с этим, и поискать обновление." : "Try turning off other mods you installed with this one, and look for an update.";
                case TroubleKind.Code:
                case TroubleKind.Start:
                case TroubleKind.NoEntry:
                    return ru ? "Поищите обновление или отправьте текст ошибки автору мода." : "Look for an update or send the error text to the author of the mod.";
                case TroubleKind.NoCompiler:
                    return ru ? "Установите deSwitcher заново. Если не помогло, пришлите нам файл deSwitcher.log из папки deSwitcher." : "Install deSwitcher again. If that does not help, send us the file deSwitcher.log from the deSwitcher folder.";
                default:
                    return ru ? "Скопируйте ошибку и отправьте её автору мода." : "Copy the error and send it to the author of the mod.";
            }
        }

        private static string[] Lines(string text) => (text ?? "").Split('\n').Select(l => l.Trim()).Where(l => l != "").ToArray();

        private static bool Old(string version) => !string.IsNullOrWhiteSpace(version) && ModTargetVersion.UsesOldLayout(version);

        private static bool Known(string name, Func<string, bool> inGame)
        {
            if (inGame == null)
                return false;
            int open = name.IndexOf('(');
            string plain = open < 0 ? name : name.Substring(0, open);
            int dot = plain.LastIndexOf('.');
            return inGame(plain) || dot > 0 && inGame(plain.Substring(0, dot));
        }

        private static string Named(string text)
        {
            var match = Library.Match(text);
            return match.Success ? Clean(match.Groups[1].Value) : null;
        }

        private static string Clean(string text) => text.Split(',')[0].Split('\n')[0].Trim(' ', '\'', '"', '.', '\r');

        private static ModTrouble Of(TroubleKind kind, string what) => new ModTrouble { Kind = kind, What = string.IsNullOrWhiteSpace(what) ? null : what };
    }
}
