using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SnapSink
{
    /// <summary>Scores text against patterns per type. The best score wins; nothing convincing means junk.</summary>
    public static class Classifier
    {
        const int Threshold = 2, UserWordScore = 4, MaxHits = 3;

        // (weight, pattern). Each pattern counts up to MaxHits times.
        static readonly Dictionary<string, (int w, Regex r)[]> Rules = new Dictionary<string, (int, Regex)[]>
        {
            ["receipt"] = new[]
            {
                R(3, @"\b(итого|к оплате|кассовый|фискальн\w*|subtotal|amount due|total due|grand total|receipt)\b"),
                R(2, @"\b(чек|квитанция|инн|ндс|безналичн\w*|наличными|сдача|invoice|vat|total|оплачено|paid)\b"),
                R(1, @"\d[.,]\d{2}\s?(₽|руб|р\.|\$|€|£|usd|eur|rub)|[\$€£]\s?\d"),
            },
            ["bug"] = new[]
            {
                R(3, @"\b(\w*exception|stack ?trace|traceback|segmentation fault|segfault|panic|unhandled|fatal)\b"),
                R(3, @"^\s*at [\w.<>`]+\(|\bline \d+\b.*\bin\b|\b0x[0-9a-f]{8}\b"),
                R(2, @"\b(error|errno|failed|crash(ed)?|ошибк\w+|сбой|не удалось|undefined|null ?reference|not found|bug)\b"),
                R(1, @"\b(status|http|код|code)\D{0,3}[45]\d\d\b"),
            },
            ["task"] = new[]
            {
                R(3, @"\b(to-?do|дедлайн|deadline|assignee|исполнитель|backlog|бэклог|in progress|story points|due date)\b"),
                R(2, @"\b(задач\w+|task|срок|приоритет|priority|сделать|доделать|нужно|need to|в работе|чек-?лист|checklist)\b"),
                R(2, @"(?-i:\b[A-Z]{2,8}-\d{1,6}\b)|^\s*(\[[ xх]?\]|☐|☑)"),
            },
            ["chat"] = new[]
            {
                R(3, @"был[аи]?(\(а\))? в сети|\b(печатает|is typing|last seen|в сети|online|напишите сообщение|type a message|write a message)\b"),
                R(1, @"\b([01]?\d|2[0-3]):[0-5]\d\b"),
                R(1, @"\b(привет|спасибо|ок|ага|hello|hey|hi|thanks|lol|вчера|yesterday|сообщени\w+|message|ответить|reply)\b"),
            },
        };

        static (int, Regex) R(int weight, string pattern) =>
            (weight, new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant));

        public static string Classify(string text, IEnumerable<Category> categories)
        {
            if (string.IsNullOrWhiteSpace(text)) return Category.Junk;
            text = text.Replace('ё', 'е').Replace('Ё', 'Е');
            var best = categories.Select(c => (c.Id, score: Score(text, c))).OrderByDescending(x => x.score).First();
            return best.score >= Threshold ? best.Id : Category.Junk;
        }

        static int Score(string text, Category c)
        {
            var score = Rules.TryGetValue(c.Id, out var rules)
                ? rules.Sum(x => x.w * x.r.Matches(text).Cast<Match>().Take(MaxHits).Count()) : 0;
            var words = c.Keywords.Replace('ё', 'е').Replace('Ё', 'Е').Split(',').Select(w => w.Trim()).Where(w => w != "");
            return score + UserWordScore * words.Count(w =>
                Regex.IsMatch(text, @"(?<!\w)" + Regex.Escape(w) + @"(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
        }
    }
}
