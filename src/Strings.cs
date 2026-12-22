using System.Collections.Generic;
using System.Globalization;
using System.Windows;

namespace SnapSink
{
    /// <summary>All interface text. XAML uses {DynamicResource S.key}, so the language switches live.</summary>
    public static class L
    {
        static readonly Dictionary<string, string[]> Table = new Dictionary<string, string[]>
        {
            ["All"] = new[] { "Все", "All" },
            ["Type.receipt"] = new[] { "Чек", "Receipt" },
            ["Type.bug"] = new[] { "Баг", "Bug" },
            ["Type.task"] = new[] { "Задача", "Task" },
            ["Type.chat"] = new[] { "Переписка", "Chat" },
            ["Type.junk"] = new[] { "Мусор", "Junk" },
            ["Type.new"] = new[] { "Новый тип", "New type" },

            ["Empty.Title"] = new[] { "Всё разобрано", "All sorted" },
            ["Empty.Hint"] = new[] { "Нажми Win + Shift + S, и снимок появится здесь.", "Press Win + Shift + S and the shot will show up here." },
            ["Text"] = new[] { "Текст", "Text" },
            ["NoText"] = new[] { "Текст не найден", "No text found" },
            ["Copy"] = new[] { "Скопировать текст", "Copy text" },
            ["Copied"] = new[] { "Текст скопирован", "Text copied" },
            ["Remind"] = new[] { "Напомнить", "Remind me" },
            ["InHour"] = new[] { "Через час", "In an hour" },
            ["Evening"] = new[] { "Вечером", "This evening" },
            ["Tomorrow"] = new[] { "Завтра", "Tomorrow" },
            ["Custom"] = new[] { "Своя дата", "Pick a date" },
            ["Never"] = new[] { "Не надо", "Never" },
            ["Set"] = new[] { "Поставить", "Set" },
            ["Date"] = new[] { "Дата", "Date" },
            ["Time"] = new[] { "Время", "Time" },
            ["BadDate"] = new[] { "Нужна дата в будущем, например {0}", "Enter a future date, for example {0}" },
            ["File"] = new[] { "Переложить", "Move to folder" },
            ["Discard"] = new[] { "Выкинуть", "Discard" },
            ["Open"] = new[] { "Открыть снимок", "Open shot" },
            ["Filed"] = new[] { "Переложено в {0}", "Moved to {0}" },
            ["Discarded"] = new[] { "Снимок в Корзине", "Shot moved to the Recycle Bin" },
            ["Failed"] = new[] { "Не получилось: {0}", "That didn't work: {0}" },

            ["DueNow"] = new[] { "Пора разобрать", "Time to sort" },
            ["DueNone"] = new[] { "Без напоминания", "No reminder" },
            ["Today"] = new[] { "Сегодня", "Today" },

            ["Rem.Title"] = new[] { "Ждут разбора: {0}", "Waiting to be sorted: {0}" },
            ["Rem.Sort"] = new[] { "Разобрать", "Sort now" },

            ["Settings"] = new[] { "Настройки", "Settings" },
            ["Back"] = new[] { "Назад", "Back" },
            ["Minimize"] = new[] { "Свернуть", "Minimize" },
            ["Maximize"] = new[] { "Развернуть", "Maximize" },
            ["Close"] = new[] { "Закрыть", "Close" },
            ["Show"] = new[] { "Открыть", "Open" },
            ["Quit"] = new[] { "Выйти", "Quit" },
            ["General"] = new[] { "Общие", "General" },
            ["Language"] = new[] { "Язык", "Language" },
            ["Autostart"] = new[] { "Запускать вместе с Windows", "Start with Windows" },
            ["AnyImage"] = new[] { "Ловить любые картинки из буфера, а не только скриншоты", "Catch any copied image, not only screenshots" },
            ["Sources"] = new[] { "Откуда ловить", "Where to catch from" },
            ["AddFolder"] = new[] { "Добавить папку", "Add folder" },
            ["Remove"] = new[] { "Убрать", "Remove" },
            ["Base"] = new[] { "Главная папка", "Main folder" },
            ["Base.Hint"] = new[] { "Сюда попадают снимки из буфера. Здесь же создаются папки типов, если не выбрать другие.", "Shots from the clipboard land here. Type folders are created here too, unless you pick others." },
            ["Choose"] = new[] { "Выбрать", "Choose" },
            ["Types"] = new[] { "Типы и папки", "Types and folders" },
            ["AddType"] = new[] { "Добавить тип", "Add type" },
            ["Name"] = new[] { "Название", "Name" },
            ["Folder"] = new[] { "Папка", "Folder" },
            ["Words"] = new[] { "Свои слова через запятую", "Your keywords, comma separated" },
            ["Hours"] = new[] { "Напомнить через, часов (0: не напоминать)", "Remind after, hours (0: never)" },
            ["Ocr"] = new[] { "Распознавание текста", "Text recognition" },
            ["Ocr.Has"] = new[] { "Windows умеет читать: {0}", "Windows can read: {0}" },
            ["Ocr.None"] = new[] { "В Windows нет ни одного языка распознавания", "Windows has no recognition languages installed" },
            ["Ocr.Hint"] = new[] { "Чтобы добавить русский или английский, установи этот язык в параметрах Windows и перезапусти SnapSink.", "To add Russian or English, install that language in Windows settings and restart SnapSink." },
            ["Ocr.Open"] = new[] { "Открыть параметры языка", "Open language settings" },
            ["TrayHint"] = new[] { "SnapSink работает в трее и продолжает ловить снимки.", "SnapSink keeps catching shots from the tray." },
            ["BadData"] = new[] { "Файл данных был повреждён. Начинаем заново, старый файл сохранён рядом: {0}", "The data file was damaged. Starting fresh; the old file is kept at {0}" },
        };

        public static string Lang { get; private set; } = "en";
        public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("en-US");
        public static IEnumerable<string[]> All => Table.Values;

        public static string SystemLang() =>
            CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru" ? "ru" : "en";

        public static void Use(string lang)
        {
            Lang = lang == "ru" ? "ru" : "en";
            Culture = CultureInfo.GetCultureInfo(Lang == "ru" ? "ru-RU" : "en-US");
            if (Application.Current == null) return;
            foreach (var key in Table.Keys) Application.Current.Resources["S." + key] = T(key);
        }

        public static string T(string key, params object[] args)
        {
            var text = Table[key][Lang == "ru" ? 0 : 1];
            return args.Length == 0 ? text : string.Format(Culture, text, args);
        }
    }
}
