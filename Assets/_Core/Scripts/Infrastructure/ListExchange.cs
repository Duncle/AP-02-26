using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using AnimeWheel.Domain;
using UnityEngine;

namespace AnimeWheel.Infrastructure
{
    internal static class ListExchange
    {
        private static readonly string[] CatalogColumns =
        {
            "kind", "id", "name", "amount", "advisers", "status", "started", "finished", "frozen", "groupId"
        };
        private static readonly string[] Statuses = { "Не начато", "Смотрю", "Просмотрено" };

        [Serializable]
        private sealed class ParticipantList
        {
            public Participant[] entries;
        }

        [Serializable]
        private sealed class Participant
        {
            public string name;
            public string adviser;
            public double amount = 1;
        }

        [Serializable]
        private sealed class PointaucList
        {
            public PointaucLot[] lots;
        }

        [Serializable]
        private sealed class PointaucLot
        {
            public string name;
            public double amount = 1;
            public PointaucContributor[] contributors;
            public string[] investors;
        }

        [Serializable]
        private sealed class PointaucContributor
        {
            public string name;
            public int amount;
        }

        [Serializable]
        private sealed class NameList
        {
            public string[] entries;
        }

        private sealed class CsvRow
        {
            public int Line;
            public List<string> Fields = new();
        }

        public static string ReadUtf8(string path)
        {
            var bytes = File.ReadAllBytes(path);
            int offset = bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf ? 3 : 0;
            return new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset);
        }

        public static string WriteParticipants(IReadOnlyList<WheelCandidate> entries, bool csv)
        {
            if (csv)
                return string.Join("\n", entries.Select(entry =>
                    TitleLine(entry) + "|" +
                    entry.Weight.ToString(CultureInfo.InvariantCulture)));

            return JsonUtility.ToJson(new PointaucList
            {
                lots = entries.Select(entry => new PointaucLot
                {
                    name = entry.Name,
                    amount = entry.Weight,
                    contributors = string.IsNullOrWhiteSpace(entry.Adviser)
                        ? Array.Empty<PointaucContributor>()
                        : new[] { new PointaucContributor { name = entry.Adviser, amount = 0 } }
                }).ToArray()
            }, true);
        }

        public static List<WheelCandidate> ReadParticipants(string text, bool csv)
        {
            text = text.TrimStart('\ufeff').Trim();
            var entries = csv ? ReadParticipantRows(text) : ReadParticipantJson(text);
            if (entries.Count is 0 or > 1000)
                throw new FormatException("Список должен содержать от 1 до 1000 участников.");
            return entries;
        }

        private static List<WheelCandidate> ReadParticipantRows(string text)
        {
            var entries = new List<WheelCandidate>();
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            bool pointauc = lines.Any(line =>
            {
                int separator = line.LastIndexOf('|');
                if (separator < 0)
                    return false;
                string remainder = line.Substring(separator + 1);
                return remainder.IndexOfAny(new[] { ',', ';', '"' }) < 0;
            });
            if (pointauc)
            {
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0)
                        continue;
                    int separator = line.LastIndexOf('|');
                    string name = separator < 0 ? line : line.Substring(0, separator).Trim();
                    string amount = separator < 0 ? "" : line.Substring(separator + 1).Trim();
                    entries.Add(ReadTitle(name, i + 1, ParticipantWeight(amount, i + 1)));
                }
                return entries;
            }

            var rows = ReadCsv(text);
            // A comma in an unweighted title is not evidence of a weight column.
            if (rows.Count > 0 && !IsParticipantHeader(rows[0]) && Separator(text) == ',' &&
                !rows.Any(row => row.Fields.Count == 2 &&
                    decimal.TryParse(row.Fields[1], NumberStyles.Float, CultureInfo.InvariantCulture, out _)))
            {
                foreach (CsvRow row in rows)
                    entries.Add(ReadTitle(string.Join(",", row.Fields), row.Line));
                return entries;
            }
            for (int i = 0; i < rows.Count; i++)
            {
                CsvRow row = rows[i];
                if (i == 0 && IsParticipantHeader(row))
                    continue;
                if (row.Fields.Count > 2)
                    throw CsvError(row, "ожидаются название и необязательный вес.");
                string amount = row.Fields.Count == 2 ? row.Fields[1].Trim() : "";
                entries.Add(ReadTitle(row.Fields[0], row.Line, ParticipantWeight(amount, row.Line)));
            }
            return entries;
        }

        public static string TitleLine(WheelCandidate entry)
        {
            string line = string.IsNullOrWhiteSpace(entry.Adviser) ? entry.Name : $"{entry.Name} # {entry.Adviser}";
            return line.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
        }

        private static WheelCandidate ReadTitle(string line, int number, double weight = 1)
        {
            int delimiter = line.IndexOf(" # ", StringComparison.Ordinal);
            string name = delimiter < 0 ? line : line[..delimiter];
            string adviser = delimiter < 0 ? "" : line[(delimiter + 3)..].Trim();
            return CreateParticipant(name, adviser, weight, $"Строка {number}");
        }

        public static List<WheelCandidate> ReadPlainTitles(string text)
        {
            var entries = text.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')
                .Select((line, index) => (line, index))
                .Where(row => !string.IsNullOrWhiteSpace(row.line))
                .Select(row => ReadTitle(row.line.Trim(), row.index + 1)).ToList();
            if (entries.Count is 0 or > 1000)
                throw new FormatException("Список должен содержать от 1 до 1000 участников.");
            return entries;
        }

        private static double ParticipantWeight(string amount, int line)
        {
            if (amount.Length == 0)
                return 1;
            if (!WheelWeight.TryParse(amount, out double weight))
                throw new FormatException($"Строка {line}: {WheelWeight.Hint}");
            return weight;
        }

        private static List<WheelCandidate> ReadParticipantJson(string text)
        {
            if (text.StartsWith("[", StringComparison.Ordinal))
            {
                if (text.Substring(1).TrimStart().StartsWith("\"", StringComparison.Ordinal))
                {
                    var names = JsonUtility.FromJson<NameList>("{\"entries\":" + text + "}");
                    return names.entries.Select((name, index) =>
                        CreateParticipant(name, "", 1, $"Участник {index + 1}")).ToList();
                }
                text = "{\"lots\":" + text + "}";
            }

            var entries = new List<WheelCandidate>();
            var archive = JsonUtility.FromJson<PointaucList>(text);
            if (archive?.lots != null)
            {
                for (int i = 0; i < archive.lots.Length; i++)
                {
                    PointaucLot lot = archive.lots[i];
                    if (lot == null)
                        throw new FormatException($"Участник {i + 1} не заполнен.");
                    var advisers = lot.contributors?.Select(item => item?.name) ?? lot.investors ?? Array.Empty<string>();
                    string adviser = string.Join(", ", advisers.Where(name => !string.IsNullOrWhiteSpace(name)));
                    entries.Add(CreateParticipant(lot.name, adviser, lot.amount, $"Участник {i + 1}"));
                }
                return entries;
            }

            var legacy = JsonUtility.FromJson<ParticipantList>(text);
            if (legacy?.entries == null)
                throw new FormatException("В JSON ожидается список lots из Pointauc или список entries из The Колесо.");
            for (int i = 0; i < legacy.entries.Length; i++)
            {
                Participant item = legacy.entries[i];
                if (item == null)
                    throw new FormatException($"Участник {i + 1} не заполнен.");
                entries.Add(CreateParticipant(item.name, item.adviser, item.amount, $"Участник {i + 1}"));
            }
            return entries;
        }

        public static string WriteCatalog(AnimeData data, bool csv)
        {
            if (!csv)
                return JsonUtility.ToJson(data, true);

            var output = new StringBuilder();
            WriteRow(output, CatalogColumns.Concat(new[] { "manualWin", "manualWinDate", "reddit", "special" }).ToArray());
            foreach (CatalogTitle title in data.Titles)
                WriteRow(output, "title", title.Id, title.Name, WheelWeight.Format(title.Weight), title.Advisers, title.Status,
                    title.Started, title.Finished, title.Frozen ? "true" : "false", "",
                    title.ManualWin ? "true" : "false", title.ManualWinDate ?? "", title.Reddit ? "true" : "false", title.Special.ToString());
            foreach (CatalogGroup group in data.Groups)
            {
                WriteRow(output, "group", group.Id, group.Name, "", "", "", "", "", "", "", "", "", "", "");
                foreach (string id in group.TitleIds)
                    WriteRow(output, "member", id, "", group.WeightOf(id).ToString(CultureInfo.InvariantCulture),
                        "", "", "", "", "", group.Id, "", "", "", "");
            }
            for (int i = 0; i < data.Packs.Count; i++)
            {
                TextPack pack = data.Packs[i];
                string id = (i + 1).ToString(CultureInfo.InvariantCulture);
                WriteRow(output, "pack", id, pack.Name, "", "", "", "", "", "", "", "", "", "", "");
                foreach (WheelCandidate entry in pack.Entries)
                    WriteRow(output, "entry", entry.Id, entry.Name, entry.Weight.ToString(CultureInfo.InvariantCulture),
                        entry.Adviser, "", "", "", "", id, "", "", entry.Reddit ? "true" : "false", entry.Special.ToString());
            }
            return output.ToString();
        }

        public static AnimeData CatalogFromTitles(IEnumerable<WheelCandidate> entries, string group)
        {
            var catalog = new AnimeData();
            foreach (WheelCandidate entry in entries)
            {
                var title = new CatalogTitle(entry.Name, entry.Adviser) { Special = entry.Special, Reddit = entry.Reddit };
                catalog.Titles.Add(title);
                catalog.AddToGroup(title, group.Trim());
                catalog.SetGroupWeight(catalog.FindGroup(group), title, entry.Weight);
            }
            return catalog;
        }

        public static AnimeData ReadCatalog(string text, bool csv, string defaultGroup = "Мой список")
        {
            if (!csv)
            {
                var data = JsonUtility.FromJson<AnimeData>(text.Trim().TrimStart('\ufeff'));
                if (data?.Titles == null || data.Packs == null)
                    throw new FormatException("Ожидается JSON копии каталога.");
                data.Upgrade();
                ValidateCatalog(data);
                return data;
            }

            var rows = ReadCsv(text);
            var catalog = new AnimeData();
            var extendedColumns = CatalogColumns.Concat(new[] { "manualWin", "manualWinDate" });
            bool specialColumn = rows.Count > 0 && rows[0].Fields.SequenceEqual(
                extendedColumns.Append("reddit").Append("special"), StringComparer.OrdinalIgnoreCase);
            bool redditColumn = specialColumn || rows.Count > 0 && rows[0].Fields.SequenceEqual(
                extendedColumns.Append("reddit"), StringComparer.OrdinalIgnoreCase);
            bool extended = redditColumn || rows.Count > 0 && rows[0].Fields.SequenceEqual(
                extendedColumns, StringComparer.OrdinalIgnoreCase);
            if (!extended && (rows.Count == 0 || !rows[0].Fields.SequenceEqual(CatalogColumns, StringComparer.OrdinalIgnoreCase)))
                return CatalogFromTitles(ReadParticipants(text, true), defaultGroup);

            var groups = new Dictionary<string, CatalogGroup>(StringComparer.Ordinal);
            var packs = new Dictionary<string, TextPack>(StringComparer.Ordinal);
            foreach (CsvRow row in rows.Skip(1))
            {
                if (row.Fields.Count != rows[0].Fields.Count)
                    throw CsvError(row, $"ожидается {rows[0].Fields.Count} полей.");
                var values = row.Fields;
                string id = values[1];
                SpecialSector special = SpecialSector.None;
                if (specialColumn && values[0] is "title" or "entry" &&
                    (!Enum.TryParse(values[13], true, out special) || !Enum.IsDefined(typeof(SpecialSector), special)))
                    throw CsvError(row, "неизвестный тип сектора.");
                switch (values[0])
                {
                    case "title":
                        if (!bool.TryParse(values[8], out bool frozen))
                            throw CsvError(row, "поле frozen должно быть true или false.");
                        bool reddit = false;
                        if (redditColumn && !bool.TryParse(values[12], out reddit))
                            throw CsvError(row, "поле reddit должно быть true или false.");
                        bool marked = false;
                        if (extended && !bool.TryParse(values[10], out marked))
                            throw CsvError(row, "поле manualWin должно быть true или false.");
                        catalog.Titles.Add(new CatalogTitle(values[2], values[4], values[5])
                        {
                            Id = id, Weight = ParticipantWeight(values[3], row.Line), Started = values[6], Finished = values[7], Frozen = frozen,
                            Special = special, Reddit = reddit, ManualWin = marked, ManualWinDate = marked ? values[11] : ""
                        });
                        break;
                    case "group":
                        var group = new CatalogGroup { Id = id, Name = values[2] };
                        if (!groups.TryAdd(id, group))
                            throw CsvError(row, "идентификатор группы повторяется.");
                        catalog.Groups.Add(group);
                        break;
                    case "member":
                        if (!groups.TryGetValue(values[9], out CatalogGroup owner))
                            throw CsvError(row, "группа участника отсутствует.");
                        owner.TitleIds.Add(id);
                        if (!string.IsNullOrEmpty(values[3]))
                            owner.SetWeight(id, ParticipantWeight(values[3], row.Line));
                        break;
                    case "pack":
                        var pack = new TextPack { Name = values[2] };
                        if (!packs.TryAdd(id, pack))
                            throw CsvError(row, "идентификатор пака повторяется.");
                        catalog.Packs.Add(pack);
                        break;
                    case "entry":
                        if (!packs.TryGetValue(values[9], out TextPack target) ||
                            !WheelWeight.TryParse(values[3], out double weight))
                            throw CsvError(row, "проверьте пак и вес с точностью до сотых.");
                        var entry = CreateParticipant(values[2], values[4], weight, $"Строка {row.Line}");
                        entry.Id = id;
                        entry.Special = special;
                        if (specialColumn && !bool.TryParse(values[12], out entry.Reddit))
                            throw CsvError(row, "поле reddit должно быть true или false.");
                        target.Entries.Add(entry);
                        break;
                    default:
                        throw CsvError(row, "неизвестный тип записи.");
                }
            }
            ValidateCatalog(catalog);
            return catalog;
        }

        private static bool IsParticipantHeader(CsvRow row) => row.Fields.Count == 2 &&
            row.Fields[0].Trim().Equals("name", StringComparison.OrdinalIgnoreCase) &&
            row.Fields[1].Trim().Equals("amount", StringComparison.OrdinalIgnoreCase);

        private static WheelCandidate CreateParticipant(string name, string adviser, double weight, string position)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new FormatException($"{position}: введите название.");
            if (!WheelWeight.Valid(weight))
                throw new FormatException($"{position}: {WheelWeight.Hint}");
            return new WheelCandidate { Id = Guid.NewGuid().ToString("N"), Name = name.Trim(), Weight = weight, Adviser = adviser ?? "" };
        }

        internal static void ValidateCatalog(AnimeData data)
        {
            var ids = new HashSet<string>();
            foreach (CatalogTitle title in data.Titles)
            {
                if (title == null || string.IsNullOrWhiteSpace(title.Id) || !ids.Add(title.Id) ||
                    string.IsNullOrWhiteSpace(title.Name) || !WheelWeight.Valid(title.Weight) || title.Advisers == null || !Statuses.Contains(title.Status) ||
                    !Enum.IsDefined(typeof(SpecialSector), title.Special) ||
                    !ValidDate(title.ManualWinDate ?? "", out _) ||
                    !ValidDate(title.Started, out DateTime start) || !ValidDate(title.Finished, out DateTime end) ||
                    title.Started.Length > 0 && title.Finished.Length > 0 && end < start)
                    throw new FormatException("В копии каталога есть тайтл с некорректными полями или повторяющимся ID.");
            }
            var names = new HashSet<string>();
            ids = data.Titles.Select(title => title.Id).ToHashSet();
            var groupIds = new HashSet<string>();
            foreach (CatalogGroup group in data.Groups)
            {
                if (group == null || string.IsNullOrWhiteSpace(group.Name) || string.IsNullOrWhiteSpace(group.Id) ||
                    !groupIds.Add(group.Id) || !names.Add(AnimeData.NameKey(group.Name)) || group.TitleIds == null ||
                    group.TitleIds.Any(id => !ids.Contains(id)) || group.TitleIds.Distinct().Count() != group.TitleIds.Count ||
                    group.Weights != null && (group.Weights.Any(w => w == null || !group.TitleIds.Contains(w.Id) ||
                        !WheelWeight.Valid(w.Value)) || group.Weights.Select(w => w.Id).Distinct().Count() != group.Weights.Count))
                    throw new FormatException("В копии каталога есть некорректная группа или ссылка на тайтл.");
            }
            foreach (TextPack pack in data.Packs)
            {
                if (pack == null || string.IsNullOrWhiteSpace(pack.Name) || !names.Add(AnimeData.NameKey(pack.Name)) ||
                    pack.Entries == null || pack.Entries.Count is 0 or > 1000 || pack.Entries.Any(entry => entry == null ||
                        !Enum.IsDefined(typeof(SpecialSector), entry.Special) ||
                    string.IsNullOrWhiteSpace(entry.Id) || string.IsNullOrWhiteSpace(entry.Name) || !WheelWeight.Valid(entry.Weight)) ||
                    pack.Entries.Select(entry => entry.Id).Distinct().Count() != pack.Entries.Count)
                    throw new FormatException("В копии каталога есть некорректный пак.");
            }
        }

        private static bool ValidDate(string text, out DateTime date)
        {
            date = default;
            return text != null && (text.Length == 0 || DateTime.TryParseExact(text, "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out date));
        }

        private static List<CsvRow> ReadCsv(string text)
        {
            text = text.TrimStart('\ufeff');
            char separator = Separator(text);
            var rows = new List<CsvRow>();
            var row = new CsvRow { Line = 1 };
            var field = new StringBuilder();
            int line = 1;
            bool quoted = false;
            bool quoteClosed = false;
            for (int i = 0; i < text.Length; i++)
            {
                char character = text[i];
                if (quoted)
                {
                    if (character == '"' && i + 1 < text.Length && text[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else if (character == '"')
                    {
                        quoted = false;
                        quoteClosed = true;
                    }
                    else
                    {
                        field.Append(character);
                        if (character == '\n' || character == '\r' && (i + 1 == text.Length || text[i + 1] != '\n'))
                            line++;
                    }
                }
                else if (character == separator || character == '\r' || character == '\n')
                {
                    row.Fields.Add(field.ToString());
                    field.Clear();
                    quoteClosed = false;
                    if (character != separator)
                    {
                        if (character == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                            i++;
                        AddRow();
                        row = new CsvRow { Line = ++line };
                    }
                }
                else if (character == '"' && field.Length == 0 && !quoteClosed)
                    quoted = true;
                else if (quoteClosed && (character == ' ' || character == '\t'))
                    continue;
                else if (character == '"' || quoteClosed)
                    throw CsvError(row, "проверьте кавычки.");
                else
                    field.Append(character);
            }
            if (quoted)
                throw CsvError(row, "пропущена закрывающая кавычка.");
            row.Fields.Add(field.ToString());
            AddRow();
            return rows;

            void AddRow()
            {
                if (row.Fields.Count > 1 || !string.IsNullOrWhiteSpace(row.Fields[0]))
                    rows.Add(row);
            }
        }

        private static char Separator(string text)
        {
            int commas = 0, semicolons = 0;
            bool quoted = false;
            foreach (char character in text.TrimStart())
            {
                if (character == '"')
                    quoted = !quoted;
                else if (!quoted)
                {
                    if (character == ',')
                        commas++;
                    else if (character == ';')
                        semicolons++;
                    else if ((character == '\n' || character == '\r') && (commas > 0 || semicolons > 0))
                        break;
                }
            }
            return semicolons > commas ? ';' : ',';
        }

        private static FormatException CsvError(CsvRow row, string message) => new($"Строка {row.Line}: {message}");

        private static void WriteRow(StringBuilder output, params string[] fields)
        {
            for (int i = 0; i < fields.Length; i++)
            {
                if (i > 0)
                    output.Append(',');
                string value = fields[i] ?? "";
                if (value.IndexOfAny(new[] { ',', ';', '"', '\r', '\n' }) >= 0)
                    output.Append('"').Append(value.Replace("\"", "\"\"")).Append('"');
                else
                    output.Append(value);
            }
            output.Append("\r\n");
        }
    }
}
