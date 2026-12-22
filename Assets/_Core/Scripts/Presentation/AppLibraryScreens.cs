using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using AnimeWheel.Domain;
using AnimeWheel.Infrastructure;
using UnityEngine.UIElements;

namespace AnimeWheel.Presentation
{
    internal sealed partial class AnimeWheelUi
    {
        private static readonly string[] CatalogFilters = { "Все", "Выпадали", "Не выпадали", "Замороженные" };
        private static readonly string[] HistoryModes = { "Все режимы", "Обычное", "На выбывание", "Батл рояль" };
        private static readonly string[] HistoryTabs = { "Результаты", "Журнал", "Проверка" };
        private const string AllCatalogPacks = "Все паки";
        private const string NoCatalogPack = "Без пака";
        private const string SampleImport = "Ван-Пис # Никита\nАфросамурай # Свит\nКоносуба#Никита";

        private List<CatalogTitle> catalogTitles => database.Data.Titles;
        private readonly List<CatalogTitle> sampleTitles = new()
        {
            new("Шёпот сердца", "Никита"),
            new("Коносуба", "Свит", "Смотрю"),
            new("Афросамурай", "Свит") { Frozen = true },
            new("Адский рай", "Свит"),
            new("JoJo", "Влад", "Просмотрено")
        };
        private CatalogTitle catalogSelection;
        private bool catalogSelectionInitialized;
        private bool catalogDetailsVisible = true;
        private bool catalogByName;
        private bool catalogReverseName;
        private string catalogFilter = CatalogFilters[0];
        private string catalogPack = AllCatalogPacks;
        private string catalogQuery = string.Empty;
        private string historyQuery = string.Empty;
        private string historyMode = HistoryModes[0];
        private string historyTab = HistoryTabs[2];
        private bool historyCompactVerification;
        private bool historyDetailsVisible = true;
        private bool historyCompactSearch;
        private LibrarySession historySelection;

        private static readonly LibrarySession[] SampleHistory =
        {
            new("10 декабря", "21:15", "Аниме", "Батл рояль", 400, "Коносуба", "Свит", "RANDOM.ORG"),
            new("9 декабря", "19:40", "Рамены", "Обычное", 8, "Мисо", "", "Локальный источник"),
            new("8 декабря", "20:05", "Аниме", "На выбывание", 16, "", "", "Смешанный источник")
        };

        private sealed class LibrarySession
        {
            public LibrarySession(string date, string time, string pack, string mode, int count,
                string winner, string adviser, string source)
            {
                Date = date;
                Time = time;
                Pack = pack;
                Mode = mode;
                Count = count;
                Winner = winner;
                Adviser = adviser;
                Source = source;
            }

            public string Date { get; }
            public string Time { get; }
            public string Pack { get; }
            public string Mode { get; }
            public int Count { get; }
            public string Winner { get; }
            public string Adviser { get; }
            public string Source { get; }
            public bool Completed => Winner.Length > 0;
            public string Status => Completed ? "Завершена" : "Прервана";
            public bool HasBracket => Mode == HistoryModes[3];
            public bool ExternalSource => Source == "RANDOM.ORG";
            public WheelSession Wheel { get; set; }
        }

        private static LibrarySession HistoryItem(WheelSession session)
        {
            DateTime date = DateTime.Parse(session.Created, null, DateTimeStyles.RoundtripKind).ToLocalTime();
            WheelCandidate winner = session.Winner < 0 ? null : session.Candidates[session.Winner];
            return new LibrarySession(date.ToString("d MMMM", CultureInfo.GetCultureInfo("ru-RU")), date.ToString("HH:mm"),
                session.Pack, ModeName(session.Mode), session.Candidates.Count, winner?.Name ?? "",
                winner?.Adviser ?? "", RandomSourceLabel(session)) { Wheel = session };
        }

        private void OpenSessionHistory(WheelSession session)
        {
            historySelection = HistoryItem(session);
            historyMode = HistoryModes[0];
            historyQuery = "";
            historyDetailsVisible = true;
            historyCompactVerification = false;
            historyTab = HistoryTabs[0];
            Navigate(Screen.History);
        }

        private sealed class ImportRow
        {
            public int Number { get; set; }
            public string Name { get; set; }
            public string Adviser { get; set; }
            public string Error { get; set; }
            public CatalogTitle Existing { get; set; }
            public bool Duplicate { get; set; }
        }

        private IEnumerable<CatalogTitle> VisibleCatalog() => showSamples
            ? catalogTitles.Concat(sampleTitles).GroupBy(title => CardKey(title)).Select(group => group.First())
            : catalogTitles;

        private HashSet<string> CatalogWinnerIds()
        {
            var winners = new HashSet<string>(database.Data.Sessions
                .Where(session => session.Winner >= 0)
                .Select(session => session.Candidates[session.Winner].Id));
            if (showSamples)
                foreach (CatalogTitle sample in sampleTitles)
                    if (SampleHistory.Any(session => session.Winner == sample.Name))
                        winners.Add(sample.Id);
            winners.UnionWith(VisibleCatalog().Where(t => t.ManualWin).Select(t => t.Id));
            return winners;
        }

        // A reroll keeps its win date and appears in history filters, but remains eligible.
        private static bool ExcludedByWin(HashSet<string> winners, string id, SpecialSector special) =>
            special != SpecialSector.Reroll && winners.Contains(id);

        private void BuildCatalog(VisualElement content)
        {
            if (!catalogSelectionInitialized)
            {
                catalogSelection = showSamples ? sampleTitles[2] : null;
                catalogSelectionInitialized = true;
            }

            Button add = Button(compact ? string.Empty : "Добавить", OpenCatalogEditor, "primary", "add");
            add.tooltip = "Добавить тайтл";
            if (compact)
            {
                Button menu = Button(string.Empty, OpenCatalogMenu, "flat", "more");
                menu.tooltip = "Действия и фильтры базы";
                Header(content, catalogName, add, menu);
            }
            else
            {
                Header(content, catalogName, add,
                    Button("Группы", OpenGroups, "", "catalog"),
                    Button("Импорт TXT", () => OpenImport(), "gold", "upload"),
                    Button("JSON / CSV", OpenCatalogTransfer, "gold", "download"));
            }

            VisualElement layout = Element("split");
            VisualElement main = Element("split-main");
            VisualElement rows = Element();
            VisualElement detail = Element("split-side", "catalog-side");
            VisualElement toolbar = Row("toolbar", "catalog-toolbar");
            toolbar.Add(Search("Название или советчик", catalogQuery, value =>
            {
                catalogQuery = value;
                RefreshCatalogRows(rows, detail);
            }));
            if (!compact)
                toolbar.Add(CatalogPacks(value =>
                {
                    catalogPack = value;
                    RefreshCatalogRows(rows, detail);
                }));
            main.Add(toolbar);

            VisualElement filters = Row("wrap", "catalog-filters");
            foreach (string filter in CatalogFilters)
            {
                Button choice = Button(filter, () =>
                {
                    catalogFilter = filter;
                    RenderPage();
                }, filter == catalogFilter ? "primary" : "small");
                choice.AddToClassList("catalog-filter");
                filters.Add(choice);
            }
            main.Add(filters);
            if (compact)
            {
                main.Add(rows);
                layout.Add(main);
                layout.Add(detail);
            }
            else
            {
                content.AddToClassList("catalog-page");
                layout.AddToClassList("catalog-layout");
                var listScroll = new ScrollView { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
                listScroll.AddToClassList("scroll-page");
                listScroll.Add(rows);
                main.Add(listScroll);
                layout.Add(main);
                var editorScroll = new ScrollView { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
                editorScroll.AddToClassList("split-side");
                editorScroll.AddToClassList("catalog-side");
                detail.RemoveFromClassList("split-side");
                detail.RemoveFromClassList("catalog-side");
                editorScroll.Add(detail);
                layout.Add(editorScroll);
            }
            content.Add(layout);
            RefreshCatalogRows(rows, detail);
        }

        private ChoiceField CatalogPacks(Action<string> change)
        {
            if (catalogPack != AllCatalogPacks && catalogPack != NoCatalogPack &&
                database.Data.FindGroup(catalogPack) == null && !(showSamples && catalogPack == "Аниме"))
                catalogPack = AllCatalogPacks;
            var field = new ChoiceField(themes, catalogPack, change);
            field.clicked += () =>
            {
                string[] packs = new[] { AllCatalogPacks, NoCatalogPack }
                    .Concat(database.Data.Groups.Select(group => group.Name))
                    .Concat(showSamples ? new[] { "Аниме" } : Array.Empty<string>())
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                OpenChoices(field, packs);
            };
            field.RegisterCallback<DetachFromPanelEvent>(_ => { if (choiceAnchor == field) CloseChoices(); });
            return field;
        }

        private double CatalogWeight(CatalogTitle title)
        {
            var group = database.Data.FindGroup(catalogPack);
            return group?.WeightOf(title.Id) ?? database.Data.GroupsFor(title)
                .Select(g => g.WeightOf(title.Id)).DefaultIfEmpty(title.Weight).Max();
        }

        private void RefreshCatalogRows(VisualElement target, VisualElement details, CatalogTitle focus = null, bool keepEditor = false)
        {
            target.Clear();
            var winners = CatalogWinnerIds();
            var dates = new Dictionary<string, DateTime>();
            foreach (var session in database.Data.Sessions.Where(s => s.Winner >= 0))
            {
                if (!DateTime.TryParse(session.WonAt, out var date) && !DateTime.TryParse(session.Created, out date))
                    continue;
                string id = session.Candidates[session.Winner].Id;
                if (!dates.TryGetValue(id, out var old) || date.ToLocalTime().Date > old)
                    dates[id] = date.ToLocalTime().Date;
            }
            IEnumerable<CatalogTitle> titles = VisibleCatalog().Where(title =>
                (catalogPack == AllCatalogPacks || TitleInGroup(title, catalogPack)) &&
                (catalogFilter == CatalogFilters[0] ||
                    (catalogFilter == CatalogFilters[1] && winners.Contains(title.Id)) ||
                    (catalogFilter == CatalogFilters[2] && !winners.Contains(title.Id)) ||
                    (catalogFilter == CatalogFilters[3] && title.Frozen)) &&
                (LibraryMatches(title.Name, catalogQuery) || LibraryMatches(title.Advisers, catalogQuery)));
            if (catalogByName)
            {
                titles = catalogReverseName
                    ? titles.OrderByDescending(title => title.Name, StringComparer.CurrentCultureIgnoreCase)
                    : titles.OrderBy(title => title.Name, StringComparer.CurrentCultureIgnoreCase);
            }

            CatalogTitle[] matches = titles.OrderByDescending(CatalogWeight).ToArray();
            if (matches.Length == 0)
            {
                VisualElement empty = Card("library-empty");
                bool hasTitles = VisibleCatalog().Any();
                empty.Add(Text(hasTitles ? "Тайтлы не найдены" : "В каталоге пока пусто", "card-title"));
                empty.Add(Text(hasTitles
                    ? "Измените запрос или выберите другой фильтр."
                    : "Добавьте тайтл вручную или импортируйте список TXT.", "muted"));
                if (!hasTitles)
                    empty.Add(Actions(Button("Импорт TXT", () => OpenImport(), "gold", "upload")));
                target.Add(empty);
                if (!keepEditor) RefreshCatalogDetails(details, null, RenderPage);
                themes.Apply(target);
                return;
            }

            AddTable("Могут участвовать", matches.Where(t => !t.Frozen && !ExcludedByWin(winners, t.Id, t.Special)).ToArray());
            AddTable("Замороженные", matches.Where(t => t.Frozen).ToArray());
            AddTable("Уже выпадали", matches.Where(t => !t.Frozen && ExcludedByWin(winners, t.Id, t.Special)).ToArray());
            if (!keepEditor)
                RefreshCatalogDetails(details, matches.Contains(catalogSelection) ? catalogSelection : null,
                    () => RefreshCatalogRows(target, details), () => RefreshCatalogRows(target, details, keepEditor: true));
            themes.Apply(target);

            void AddTable(string label, CatalogTitle[] group)
            {
                if (group.Length == 0)
                    return;
                target.Add(Text($"{label} · {group.Length}", "card-title", "catalog-section"));
                VisualElement table = Element("table", "edge", "catalog-table");
                if (!compact)
                {
                    VisualElement head = Element("table-row", "table-head", "raised", "edge");
                    Button sort = Button(catalogByName && catalogReverseName ? "Название ↓" : "Название ↑", () =>
                    {
                        catalogReverseName = catalogByName && !catalogReverseName;
                        catalogByName = true;
                        RefreshCatalogRows(target, details);
                    }, "flat");
                    sort.AddToClassList("catalog-name-sort");
                    head.Add(sort);
                    var weightHeader = Text("Вес ↓", "catalog-weight");
                    weightHeader.tooltip = "В общем списке показан наибольший вес среди групп.";
                    head.Add(weightHeader);
                    foreach (string column in new[] { "Советчик", "Выпадал", "Допуск" })
                        head.Add(Text(column));
                    table.Add(head);
                }

                foreach (CatalogTitle title in group)
                {
                    var row = new Button(() =>
                    {
                        catalogSelection = title;
                        catalogDetailsVisible = true;
                        RefreshCatalogRows(target, details, title);
                        if (compact) pageScroll?.schedule.Execute(() => pageScroll?.ScrollTo(details));
                    });
                    row.AddToClassList("table-row");
                    row.AddToClassList("edge");
                    row.AddToClassList("select-row");
                    row.AddToClassList("library-select-button");
                    bool won = winners.Contains(title.Id);
                    dates.TryGetValue(title.Id, out DateTime latest);
                    if (title.ManualWin && DateTime.TryParseExact(title.ManualWinDate, "yyyy-MM-dd",
                            CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime manual) && manual > latest)
                        latest = manual;
                    string wonText = !won ? "Нет" : latest == default ? "Без даты" : latest.ToString("dd.MM.yyyy");
                    row.tooltip = title.Name;
                    if (title == catalogSelection && catalogDetailsVisible)
                    {
                        row.AddToClassList("selected-row");
                        row.AddToClassList("gold-edge");
                        row.AddToClassList("raised");
                    }

                    if (compact)
                    {
                        VisualElement labels = Element("catalog-cell-name");
                        labels.Add(Text(title.Name, "strong"));
                        string advisers = string.IsNullOrEmpty(title.Advisers) ? string.Empty : title.Advisers + " · ";
                        labels.Add(Text($"Вес {WheelWeight.Format(CatalogWeight(title))} · " + advisers + "Выпадал · " + wonText, "small", "muted"));
                        row.Add(labels);
                        if (title.Frozen)
                            row.Add(CatalogFrostIcon());
                        row.Add(Text("›", "catalog-chevron"));
                    }
                    else
                    {
                        row.Add(Text(title.Name, "strong", "catalog-cell-name"));
                        row.Add(Text(WheelWeight.Format(CatalogWeight(title)), "catalog-weight", "gold-text"));
                        row.Add(Text(string.IsNullOrEmpty(title.Advisers) ? "—" : title.Advisers));
                        VisualElement status = Element("catalog-table-cell");
                        status.Add(LibraryChip(wonText, won ? "gold-text" : null));
                        row.Add(status);
                        row.Add(Text(title.Frozen ? "Заморожен" : ExcludedByWin(winners, title.Id, title.Special) ? "По настройке" : "Участвует",
                            title.Frozen ? "gold-text" : "catalog-admission"));
                    }
                    table.Add(row);
                    if (title == focus)
                        row.schedule.Execute(row.Focus);
                }
                target.Add(table);
            }
        }

        private ThemeIcon CatalogFrostIcon()
        {
            var icon = new ThemeIcon(themes, "snowflake");
            icon.AddToClassList("catalog-frost");
            icon.AddToClassList("gold-text");
            return icon;
        }

        private void RefreshCatalogDetails(VisualElement target, CatalogTitle selection, Action refresh, Action updateRows = null)
        {
            target.Clear();
            target.EnableInClassList("hidden", compact && (selection == null || !catalogDetailsVisible));
            if (selection == null || !catalogDetailsVisible)
                return;

            VisualElement detail = Card("detail", "catalog-detail");
            if (compact)
            {
                Button close = Button(string.Empty, () =>
                {
                    catalogDetailsVisible = false;
                    RenderPage();
                }, "flat", "chevron-up");
                close.AddToClassList("catalog-detail-handle");
                close.tooltip = "Свернуть карточку";
                detail.Add(close);
            }
            BuildCatalogEditor(detail, selection, refresh, updateRows);
            target.Add(detail);
            themes.Apply(target);
        }

        private void OpenCatalogMenu()
        {
            VisualElement dialog = Dialog(catalogName);
            dialog.Add(FieldLine("Группа", CatalogPacks(value =>
            {
                catalogPack = value;
                CloseOverlay();
                RenderPage();
            })));
            dialog.Add(Button("Импорт TXT", () =>
            {
                CloseOverlay();
                OpenImport();
            }, "gold", "upload"));
            dialog.Add(Button("Группы", OpenGroups, "", "catalog"));
            dialog.Add(Button("JSON / CSV", () =>
            {
                CloseOverlay();
                OpenCatalogTransfer();
            }, "gold", "download"));
            themes.Apply(dialog);
        }

        private void OpenCatalogEditor()
        {
            VisualElement dialog = Dialog("Добавить тайтл");
            BuildCatalogEditor(dialog, null, () =>
            {
                CloseOverlay();
                RenderPage();
            });
            themes.Apply(dialog);
        }

        // Special cards may share a name when they belong to different advisers.
        private static string CardKey(string name, SpecialSector special, string advisers) =>
            special == SpecialSector.None ? LibraryKey(name)
                : $"{special}\u001f{LibraryKey(name)}\u001f{LibraryKey(advisers)}";

        private static string CardKey(CatalogTitle title) => CardKey(title.Name, title.Special, title.Advisers);
        private static string CardKey(WheelCandidate item) => CardKey(item.Name, item.Special, item.Adviser);

        private static readonly string[] SectorTypes = { "Обычный", "Совет с Reddit", "Джокер", "Реролл" };

        private ChoiceField SectorPicker(SpecialSector special = SpecialSector.None, bool reddit = false)
        {
            int index = special == SpecialSector.Joker ? 2 : special == SpecialSector.Reroll ? 3 : reddit ? 1 : 0;
            return Dropdown(SectorTypes[index], SectorTypes, null);
        }

        private static SpecialSector SelectedSector(ChoiceField picker) =>
            picker.value == SectorTypes[2] ? SpecialSector.Joker :
            picker.value == SectorTypes[3] ? SpecialSector.Reroll : SpecialSector.None;

        private static List<string> Names(string value) => (value ?? "").Split(',')
            .Select(s => s.Trim()).Where(s => s.Length > 0).ToList();

        private IEnumerable<string> AdviserOptions(IEnumerable<WheelCandidate> draft = null) =>
            database.Data.AdviserNames.Concat(VisibleCatalog().SelectMany(t => Names(t.Advisers)))
                .Concat(database.Data.Packs.SelectMany(pack => pack.Entries)
                    .Concat(draft ?? Enumerable.Empty<WheelCandidate>()).SelectMany(item => Names(item.Adviser)));

        private VisualElement AssignmentPicker(string label, List<string> selected, Action changed = null,
            bool groups = false, bool single = false, IEnumerable<WheelCandidate> draft = null)
        {
            var control = Element();
            var field = new ChoiceField(themes, "", null);
            field.RegisterCallback<DetachFromPanelEvent>(_ => { if (choiceAnchor == field) CloseChoices(); });
            control.Add(FieldLine(label, field));
            var create = Element("hidden");
            control.Add(create);
            var input = Field();
            input.textEdition.placeholder = groups ? "Название группы" : "Имя советчика";
            create.Add(input);
            var error = Text("", "small", "error-text");
            create.Add(error);
            string action = groups ? "+ Создать группу" : "+ Создать советчика";
            IEnumerable<string> Options() => (groups ? database.Data.Groups.Select(g => g.Name) : AdviserOptions(draft))
                .Concat(selected).GroupBy(LibraryKey).Select(g => g.First())
                .OrderBy(value => value, StringComparer.CurrentCultureIgnoreCase);
            bool Contains(string value) => selected.Any(s => LibraryKey(s) == LibraryKey(value));
            void Display()
            {
                field.SetValueWithoutNotify(selected.Count == 0 ? "Выбрать" : string.Join(", ", selected));
                field.tooltip = field.value;
                create.AddToClassList("hidden");
                error.text = input.value = "";
            }
            void Select(string value)
            {
                if (single) selected.Clear();
                if (Contains(value))
                    selected.RemoveAll(s => LibraryKey(s) == LibraryKey(value));
                else
                    selected.Add(value);
                Display();
                changed?.Invoke();
            }
            field.clicked += () => OpenChoices(field, Options().Prepend(action).ToArray(), null, option =>
            {
                if (option == action)
                {
                    create.RemoveFromClassList("hidden");
                    input.schedule.Execute(input.Focus);
                }
                else Select(option);
            }, selected: Contains);
            create.Add(Actions(Button("Создать", () =>
            {
                string value = input.value.Trim();
                if (value.Length == 0 || value.Contains(",") || LibraryKey(value) == LibraryKey(action) ||
                    Options().Any(s => LibraryKey(s) == LibraryKey(value)) || groups && !GroupNameAvailable(value, null))
                {
                    error.text = "Введите уникальное имя без запятой.";
                    return;
                }
                if (ChangeData(() =>
                {
                    if (groups) database.Data.AddGroup(value);
                    else database.Data.AdviserNames.Add(value);
                }))
                    Select(value);
            }, "primary"), Button("Отмена", Display, "flat")));
            Display();
            return control;
        }

        private void BuildCatalogEditor(VisualElement detail, CatalogTitle title, Action finish, Action updateRows = null)
        {
            TextField name = Field(title?.Name ?? string.Empty);
            var advisers = Names(title?.Advisers);
            var groups = title != null ? TitleGroupNames(title).ToList()
                : Names(database.Data.FindGroup(catalogPack)?.Name);
            var weightRows = Element();
            var fields = new Dictionary<string, TextField>();
            IVisualElementScheduledItem pending = null;
            var sector = SectorPicker(title?.Special ?? SpecialSector.None, title?.Reddit == true);
            var marked = SettingSwitch("Выпадал вне колеса", title?.ManualWin == true);
            string winDate = title?.ManualWinDate ?? "";
            Label error = Text(string.Empty, "notice", "error-text", "error-edge", "hidden");
            Action autoSave = title == null ? null : Save;

            if (title == null)
                detail.Add(FieldLine("Название", name));
            else
            {
                VisualElement top = Row("catalog-detail-title");
                name.AddToClassList("catalog-title-input");
                name.tooltip = "Название тайтла";
                top.Add(name);
                if (compact && title.Frozen)
                    top.Add(LibraryChip("Заморожен", "gold-text"));
                detail.Add(top);
            }

            detail.Add(AssignmentPicker("Советчики", advisers, () => autoSave?.Invoke()));
            detail.Add(AssignmentPicker("Группы", groups, () =>
            {
                BuildWeights();
                autoSave?.Invoke();
            }, groups: true));
            detail.Add(weightRows);
            BuildWeights();

            void BuildWeights()
            {
                var old = fields.ToDictionary(pair => pair.Key, pair => pair.Value.value);
                fields.Clear();
                weightRows.Clear();
                foreach (string group in groups.DefaultIfEmpty(""))
                {
                    double current = title != null && TitleInGroup(title, group)
                        ? database.Data.FindGroup(group)?.WeightOf(title.Id) ?? title.Weight : title?.Weight ?? 1;
                    string value = old.TryGetValue(group, out string prior) ? prior :
                        old.Count == 1 ? old.Values.First() : WheelWeight.Format(current);
                    var field = fields[group] = Field(value);
                    field.tooltip = WheelWeight.Hint;
                    weightRows.Add(FieldLine(groups.Count > 1 ? $"Вес · {group}" : "Вес", field));
                    Watch(field);
                }
                themes.Apply(weightRows);
            }
            var previousWin = title == null ? null : database.Data.Sessions.LastOrDefault(session =>
                session.Winner >= 0 && session.Candidates[session.Winner].Id == title.Id);
            if (previousWin != null)
            {
                bool exact = DateTime.TryParse(previousWin.WonAt, out DateTime when);
                if (!exact) DateTime.TryParse(previousWin.Created, out when);
                string label = exact ? "Победа" : "Победная сессия от";
                detail.Add(Text($"{label} {when.ToLocalTime():dd.MM.yyyy}", "gold-text"));
            }
            detail.Add(FieldLine("Сектор", sector));
            var hint = Text("", "small", "muted");
            detail.Add(hint);
            void DescribeSector(string value)
            {
                hint.text = value == SectorTypes[3] ? "Победа перезапускает всю сессию. Сектор остаётся в паке для следующих круток."
                    : value == SectorTypes[2] ? "При победе правила выбора задаёт советчик." : "";
                hint.EnableInClassList("hidden", hint.text.Length == 0);
            }
            sector.Changed += DescribeSector;
            DescribeSector(sector.value);
            var dateLine = FieldLine("Дата выпадения", DateButton(winDate, value => { winDate = value; autoSave?.Invoke(); }));
            dateLine.EnableInClassList("hidden", !marked.value);
            marked.RegisterValueChangedCallback(evt => dateLine.EnableInClassList("hidden", !evt.newValue));
            detail.Add(marked);
            detail.Add(dateLine);

            detail.Add(error);
            if (title != null)
            {
                if (title.Frozen && !compact)
                {
                    VisualElement notice = Row("raised", "catalog-freeze-notice");
                    notice.Add(CatalogFrostIcon());
                    VisualElement labels = Element();
                    labels.Add(Text("Заморожен", "strong"));
                    labels.Add(Text("Не участвует в сессиях выбора.", "small", "muted"));
                    notice.Add(labels);
                    detail.Add(notice);
                }
                detail.Add(Button(title.Frozen ? "Разморозить" : "Заморозить", () =>
                {
                    if (ChangeData(() =>
                    {
                        StoreTitle(title);
                        title.Frozen = !title.Frozen;
                    }))
                        finish();
                }, "primary"));
            }

            if (title == null)
                detail.Add(Button("Добавить", Save, "primary", "add"));
            else
            {
                Watch(name);
                sector.Changed += _ => Save();
                marked.RegisterValueChangedCallback(_ => Save());
            }

            // Debounce typing, but flush before focus moves to another card.
            void Watch(TextField field)
            {
                if (title == null) return;
                field.RegisterValueChangedCallback(_ =>
                {
                    pending?.Pause();
                    pending = detail.schedule.Execute(Save).StartingIn(300);
                });
                field.RegisterCallback<FocusOutEvent>(_ =>
                {
                    if (pending != null) Save();
                });
            }

            void Save()
            {
                pending?.Pause();
                pending = null;
                string titleName = name.value.Trim();
                string adviserNames = string.Join(", ", advisers);
                var values = new Dictionary<string, double>();
                foreach (var pair in fields)
                {
                    bool valid = WheelWeight.TryParse(pair.Value.value, out double weight);
                    pair.Value.EnableInClassList("error-edge", !valid);
                    if (valid) values[pair.Key] = weight;
                }
                string message = null;
                if (values.Count != fields.Count)
                    message = WheelWeight.Hint;
                else if (titleName.Length == 0)
                    message = "Введите название тайтла.";
                else if (VisibleCatalog().Any(other => other != title && CardKey(other) == CardKey(titleName, SelectedSector(sector), adviserNames)))
                    message = "Тайтл с таким названием уже в базе.";
                else if (groups.Any(group => !GroupNameAvailable(group, database.Data.FindGroup(group))))
                    message = "Название группы совпадает с паком или системным пунктом.";
                if (message != null)
                {
                    error.text = message;
                    error.RemoveFromClassList("hidden");
                    return;
                }

                CatalogTitle entry = title ?? new CatalogTitle(titleName, string.Empty);
                if (!ChangeData(() =>
                {
                    entry.Name = titleName;
                    entry.Reddit = sector.value == SectorTypes[1];
                entry.Special = SelectedSector(sector);
                    entry.ManualWin = marked.value;
                    entry.ManualWinDate = marked.value ? winDate : "";
                    entry.Advisers = adviserNames;
                    StoreTitle(entry);
                    SetTitleGroups(entry, groups);
                    if (groups.Count == 0) entry.Weight = values[""];
                    foreach (string group in groups)
                        database.Data.SetGroupWeight(database.Data.FindGroup(group), entry, values[group]);
                }))
                    return;
                error.AddToClassList("hidden");
                if (title != null)
                {
                    if (groups.Contains(sessionPack))
                    {
                        weights.Remove(entry.Id);
                        if (values[sessionPack] != 1) useWeights = true;
                    }
                    updateRows?.Invoke();
                    return;
                }
                catalogPack = AllCatalogPacks;
                catalogFilter = CatalogFilters[0];
                catalogQuery = string.Empty;
                catalogSelection = entry;
                catalogDetailsVisible = true;
                finish();
            }
        }

        private Button DateButton(string value, Action<string> change)
        {
            DateTime? selected = DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date) ? date : null;
            string Display() => selected?.ToString("dd.MM.yyyy") ?? "Необязательно";
            var field = Button(Display(), null, "", "calendar");
            field.AddToClassList("date-field");
            field.RegisterCallback<DetachFromPanelEvent>(_ => { if (choiceAnchor == field) CloseChoices(); });
            field.clicked += () => OpenCalendar(field, selected, day =>
            {
                selected = day;
                field.Q<Label>().text = Display();
                change(day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "");
            });
            return field;
        }

        private void OpenCalendar(Button field, DateTime? selected, Action<DateTime?> change)
        {
            CloseChoices();
            choiceAnchor = field;
            var shade = choicePopup = Element("choice-layer");
            app.Add(shade);
            shade.RegisterCallback<PointerDownEvent>(evt => { if (evt.target == shade) CloseChoices(); });
            var popup = new ScrollView { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            popup.AddToClassList("calendar-popup");
            popup.AddToClassList("edge");
            popup.AddToClassList("panel");
            shade.Add(popup);
            var rect = app.WorldToLocal(field.worldBound);
            float width = Math.Min(352, app.layout.width - 16);
            float height = Math.Min(354, app.layout.height - 16);
            popup.style.width = width;
            popup.style.height = height;
            popup.style.left = Math.Clamp(rect.xMax - width, 8, app.layout.width - width - 8);
            float top = rect.yMax + 6;
            if (top + height > app.layout.height - 8) top = rect.yMin - height - 6;
            popup.style.top = Math.Clamp(top, 8, app.layout.height - height - 8);
            DateTime today = DateTime.Today;
            DateTime month = selected ?? today;
            month = new DateTime(month.Year, month.Month, 1);
            var culture = CultureInfo.GetCultureInfo("ru-RU");
            void Pick(DateTime? day)
            {
                change(day);
                CloseChoices();
            }
            void Draw(bool months)
            {
                popup.contentContainer.Clear();
                var header = Row("between");
                int step = months ? 12 : 1;
                var prev = Button("‹", () => { month = month.AddMonths(-step); Draw(months); }, "flat");
                prev.SetEnabled(month.Year > 1 || (!months && month.Month > 1));
                header.Add(prev);
                string name = months ? month.Year.ToString() : culture.TextInfo.ToTitleCase(month.ToString("MMMM yyyy", culture));
                var toggle = Button(name, () => Draw(!months), "flat");
                header.Add(toggle);
                var next = Button("›", () => { month = month.AddMonths(step); Draw(months); }, "flat");
                next.SetEnabled(months ? month.Year < today.Year : month.AddMonths(1) <= today);
                header.Add(next);
                popup.Add(header);
                var grid = Row("wrap", "calendar-grid");
                popup.Add(grid);
                if (months)
                {
                    for (int i = 1; i <= 12; i++)
                    {
                        var first = new DateTime(month.Year, i, 1);
                        var cell = Button(first.ToString("MMM", culture), () => { month = first; Draw(false); },
                            first == month ? "primary" : "flat");
                        cell.SetEnabled(first <= today);
                        cell.AddToClassList("calendar-month");
                        grid.Add(cell);
                    }
                }
                else
                {
                    foreach (string day in new[] { "Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Вс" })
                        grid.Add(Text(day, "calendar-day", "muted", "small", "center-text"));
                    int offset = ((int)month.DayOfWeek + 6) % 7;
                    for (int i = 0; i < offset; i++) grid.Add(Element("calendar-day"));
                    for (int i = 0; i < DateTime.DaysInMonth(month.Year, month.Month); i++)
                    {
                        var day = month.AddDays(i);
                        var cell = Button(day.Day.ToString(), () => Pick(day), day == selected ? "primary" : "flat");
                        cell.AddToClassList("calendar-day");
                        if (day == today) cell.AddToClassList("gold-edge");
                        cell.SetEnabled(day <= today);
                        grid.Add(cell);
                    }
                }
                popup.Add(Rule());
                var footer = Row("between");
                footer.Add(Button("Очистить", () => Pick(null), "flat"));
                var now = Button("Сегодня", () => Pick(today), "flat");
                now.AddToClassList("gold-text");
                footer.Add(now);
                popup.Add(footer);
                themes.Apply(popup);
                toggle.schedule.Execute(toggle.Focus);
            }
            Draw(false);
        }

        private void StoreTitle(CatalogTitle title)
        {
            if (!catalogTitles.Contains(title))
            {
                catalogTitles.Add(title);
                if (sampleTitles.Contains(title) && GroupNameAvailable("Аниме", database.Data.FindGroup("Аниме")))
                    database.Data.AddToGroup(title, "Аниме");
            }
        }


        private void ShowDatabaseJson(string title, string value)
        {
            VisualElement dialog = Dialog(title);
            TextField json = Field(value, true);
            json.isReadOnly = true;
            dialog.Add(json);
            dialog.Add(Button("Копировать", () => UnityEngine.GUIUtility.systemCopyBuffer = value, "primary"));
            themes.Apply(dialog);
        }

        private static Label LibraryChip(string value, string role = null)
        {
            Label chip = Text(value, "chip", "raised");
            if (role != null)
                chip.AddToClassList(role);
            return chip;
        }

        private static string LibraryKey(string value) => AnimeData.NameKey(value);

        private static bool LibraryMatches(string value, string query) =>
            LibraryKey(value).Contains(LibraryKey(query));

        private static string MergeLibraryAdvisers(string existing, string newAdvisers) =>
            string.Join(", ", (existing + "," + newAdvisers).Split(',')
                .Select(adviser => adviser.Trim()).Where(adviser => adviser.Length > 0).GroupBy(LibraryKey)
                .Select(group => group.First()));

        private void OpenImport(Action<string> accept = null)
        {
            bool toCatalog = accept == null;
            VisualElement dialog = Dialog(toCatalog ? "Импорт в каталог" : "Импорт списка");
            var groupName = new List<string> { DefaultGroupName };
            if (toCatalog)
                dialog.Add(AssignmentPicker("Группа", groupName, groups: true, single: true));
            dialog.parent.AddToClassList("library-import-dialog");
            dialog.Add(Text("Источник списка", "card-title"));
            VisualElement sources = Row("table", "edge", "library-import-sources");
            VisualElement source = Element("library-import-source");
            TextField input = Field(showSamples ? SampleImport : string.Empty, true);
            input.tooltip = "Одна запись на строку. Формат «Название # Советчик».";
            input.textEdition.placeholder = "Название # Советчик";
            VisualElement preview = Element("import-preview");
            Label summary = Text(string.Empty, "notice", "raised", "strong");
            ImportRow[] rows = Array.Empty<ImportRow>();
            bool fileSource = false;
            bool portraitPreview = compact;
            Button apply = Button(toCatalog ? "Применить импорт" : "Использовать список", () =>
            {
                if (!toCatalog)
                {
                    string list = string.Join("\n", rows.Select(row =>
                        row.Adviser.Length == 0 ? row.Name : $"{row.Name} # {row.Adviser}"));
                    CloseOverlay();
                    accept(list);
                    return;
                }

                string group = groupName[0];
                if (!GroupNameAvailable(group, database.Data.FindGroup(group)))
                {
                    summary.text = "Введите свободное имя или имя существующей группы без запятых.";
                    return;
                }
                if (ChangeData(() => ApplyCatalogImport(rows, group)))
                {
                    CloseOverlay();
                    RenderPage();
                }
            }, "primary");

            void RefreshPreview()
            {
                rows = ParseLibraryImport(input.value, toCatalog);
                RenderImportRows(preview, rows, toCatalog);
                int errors = rows.Count(row => row.Error != null);
                int added = rows.Count(row => row.Error == null && !row.Duplicate && row.Existing == null);
                int matches = rows.Length - errors - added;
                summary.text = rows.Length == 0 ? "Введите или вставьте список."
                    : errors > 0 && compact ? $"Строк с ошибками {errors}"
                    : errors > 0 ? $"К добавлению {added}  ·  Совпадений {matches}  ·  Ошибок {errors}"
                    : $"К добавлению {added}  ·  Совпадений {matches}";
                summary.EnableInClassList("error-text", errors > 0);
                summary.EnableInClassList("error-edge", errors > 0);
                summary.EnableInClassList("gold-text", errors == 0);
                summary.EnableInClassList("edge", errors == 0);
                apply.SetEnabled(rows.Length > 0 && errors == 0);
                themes.Apply(preview);
                themes.Apply(summary);
            }

            void ShowSource(bool file)
            {
                fileSource = file;
                sources.Clear();
                sources.Add(Button("Файл TXT", () => ShowSource(true), file ? "primary" : "flat"));
                sources.Add(Button("Вставить текст", () => ShowSource(false), file ? "flat" : "primary"));
                source.Clear();
                if (file)
                {
                    if (files.IsAvailable)
                        source.Add(Button("Выбрать TXT", async () =>
                        {
                            try
                            {
                                var selected = await files.Pick(txtOnly: true);
                                if (selected == null || source.panel == null || !fileSource)
                                    return;
                                input.SetValueWithoutNotify(selected.Text);
                                ShowSource(false);
                                RefreshPreview();
                            }
                            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DecoderFallbackException)
                            {
                                if (source.panel == null || !fileSource)
                                    return;
                                source.Add(Text("Не удалось прочитать TXT в кодировке UTF-8.", "error-text"));
                                themes.Apply(source);
                            }
                        }, "gold", "upload"));
                    else
                        source.Add(Text("Вставьте список как текст.", "notice", "muted", "edge"));
                }
                else
                {
                    source.Add(input);
                }
                bool ready = !file && rows.Length > 0 && rows.All(row => row.Error == null);
                apply.SetEnabled(ready);
                preview.EnableInClassList("hidden", file);
                summary.EnableInClassList("hidden", file);
                themes.Apply(sources);
                themes.Apply(source);
            }

            dialog.Add(sources);
            dialog.Add(source);
            dialog.Add(preview);
            dialog.Add(summary);
            Button cancel = Button("Отмена", CloseOverlay);
            cancel.AddToClassList("only-desktop");
            VisualElement actions = Actions(cancel, apply);
            actions.AddToClassList("library-import-footer");
            dialog.Add(actions);
            input.RegisterValueChangedCallback(_ => RefreshPreview());
            dialog.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (portraitPreview == compact)
                    return;
                portraitPreview = compact;
                RefreshPreview();
                ShowSource(fileSource);
            });
            RefreshPreview();
            ShowSource(false);
            themes.Apply(dialog);
        }

        private ImportRow[] ParseLibraryImport(string input, bool toCatalog)
        {
            var seen = new HashSet<string>();
            Dictionary<string, CatalogTitle> titles = toCatalog
                ? VisibleCatalog().GroupBy(title => CardKey(title)).ToDictionary(g => g.Key, g => g.First())
                : new Dictionary<string, CatalogTitle>();
            var rows = new List<ImportRow>();
            string[] lines = input.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string text = lines[i].Trim();
                if (text.Length == 0)
                    continue;

                int hash = text.IndexOf('#');
                string name = hash < 0 ? text : text.Substring(0, hash).Trim();
                string adviser = hash < 0 ? string.Empty : text.Substring(hash + 1).Trim();
                bool valid = hash < 0 || (name.Length > 0 && adviser.Length > 0 &&
                    text[hash - 1] == ' ' && text[hash + 1] == ' ' && !adviser.Contains("#"));
                string key = LibraryKey(name);
                titles.TryGetValue(key, out CatalogTitle existing);
                rows.Add(new ImportRow
                {
                    Number = i + 1,
                    Name = name,
                    Adviser = adviser,
                    Error = valid ? null : "Проверьте разделитель « # »",
                    Existing = existing,
                    Duplicate = valid && !seen.Add(key)
                });
            }
            return rows.ToArray();
        }

        private void RenderImportRows(VisualElement preview, ImportRow[] rows, bool toCatalog)
        {
            preview.Clear();
            preview.Add(Text(compact ? "Предпросмотр" : "Предпросмотр и проверка", "card-title", "import-preview-heading"));
            if (rows.Length == 0)
                return;
            VisualElement table = Element("table", "edge", "library-import-table");
            if (!compact)
            {
                VisualElement head = Element("table-row", "table-head", "raised", "edge", "import-preview-line");
                head.Add(Text("Название", "strong"));
                head.Add(Text("Советчик"));
                head.Add(Text("Действие", "import-preview-action"));
                table.Add(head);
            }
            foreach (ImportRow row in rows)
            {
                VisualElement entry = Element("edge", "import-preview-entry");
                if (row.Error != null)
                {
                    entry.AddToClassList("error-edge");
                    entry.AddToClassList("import-preview-error");
                }
                VisualElement line = Element("table-row", "import-preview-line");
                VisualElement action = Element("import-preview-action");
                bool changesCatalog = toCatalog && !row.Duplicate && (row.Existing == null || AddsLibraryAdviser(row));
                Label disposition = LibraryChip(ImportDisposition(row, toCatalog), changesCatalog ? "gold-text" : null);
                if (changesCatalog)
                {
                    disposition.RemoveFromClassList("raised");
                    disposition.AddToClassList("gold-edge");
                }
                action.Add(disposition);
                string name = row.Name.Length > 0 ? row.Name : "—";
                string adviser = row.Adviser.Length > 0 ? row.Adviser : "—";
                if (compact)
                {
                    VisualElement labels = Element("grow");
                    labels.Add(Text(name, "strong"));
                    labels.Add(Text(adviser, "small", "muted"));
                    line.Add(labels);
                }
                else
                {
                    line.Add(Text(name, "strong"));
                    line.Add(Text(adviser));
                }
                line.Add(action);
                entry.Add(line);
                if (row.Error != null)
                    entry.Add(Text($"Строка {row.Number}. {row.Error}", "small", "error-text", "import-preview-message"));
                table.Add(entry);
            }
            if (rows.Length > 6)
            {
                var scroll = new ScrollView { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
                scroll.AddToClassList("library-import-scroll");
                scroll.Add(table);
                preview.Add(scroll);
            }
            else
                preview.Add(table);
        }

        private static string ImportDisposition(ImportRow row, bool toCatalog)
        {
            if (row.Duplicate)
                return "Повтор в списке";
            if (!toCatalog)
                return "В список";
            if (row.Existing == null)
                return "Добавить";
            if (AddsLibraryAdviser(row))
                return "Добавить советчика";
            return row.Existing.Frozen ? "Уже в базе · заморожен" : "Уже в базе";
        }

        private static bool AddsLibraryAdviser(ImportRow row) =>
            row.Existing != null && MergeLibraryAdvisers(row.Existing.Advisers, row.Adviser) != row.Existing.Advisers;

        private void ApplyCatalogImport(IEnumerable<ImportRow> rows, string group)
        {
            var byName = VisibleCatalog().GroupBy(title => CardKey(title)).ToDictionary(g => g.Key, g => g.First());
            foreach (ImportRow row in rows)
            {
                string key = LibraryKey(row.Name);
                if (byName.TryGetValue(key, out CatalogTitle existing))
                {
                    existing.Advisers = MergeLibraryAdvisers(existing.Advisers, row.Adviser);
                    StoreTitle(existing);
                }
                else
                {
                    var added = new CatalogTitle(row.Name, MergeLibraryAdvisers(string.Empty, row.Adviser));
                    StoreTitle(added);
                    byName.Add(key, added);
                }
                database.Data.AddToGroup(byName[key], group);
            }
            catalogQuery = string.Empty;
            catalogFilter = CatalogFilters[0];
            catalogPack = AllCatalogPacks;
        }

        private void BuildHistory(VisualElement content)
        {
            if (compact)
            {
                Button searchButton = Button(string.Empty, () =>
                {
                    historyCompactSearch = !historyCompactSearch;
                    RenderPage();
                }, "flat", "search");
                searchButton.tooltip = "Поиск и фильтр истории";
                Header(content, "История круток", searchButton, Button("", OpenAuditImport, "flat", "upload", "Проверить журнал JSON"));
            }
            else
                Header(content, "История круток", Button("Проверить журнал JSON", OpenAuditImport, "gold", "upload"));

            VisualElement sessions = Element("history-list");
            VisualElement detail = Element("history-detail", "library-history-detail");
            if (!compact || historyCompactSearch)
            {
                VisualElement toolbar = Row("toolbar", "library-history-toolbar");
                toolbar.Add(Search("Поиск по сессиям (тайтл, режим, советчик)", historyQuery, value =>
                {
                    historyQuery = value;
                    RefreshHistory(sessions, detail);
                }));
                toolbar.Add(Dropdown(historyMode, HistoryModes, value =>
                {
                    historyMode = value;
                    RefreshHistory(sessions, detail);
                }));
                content.Add(toolbar);
                if (!compact)
                    content.Add(Rule());
            }
            VisualElement layout = Element("split");
            layout.Add(sessions);
            layout.Add(detail);
            content.Add(layout);
            RefreshHistory(sessions, detail);
        }

        private void RefreshHistory(VisualElement list, VisualElement detail, bool focusSelection = false)
        {
            list.Clear();
            detail.Clear();
            LibrarySession[] entries = database.Data.Sessions.Where(session => !session.Active)
                .Reverse().Select(HistoryItem).Concat(showSamples ? SampleHistory : Array.Empty<LibrarySession>()).ToArray();
            LibrarySession[] matches = entries.Where(session =>
                (historyMode == HistoryModes[0] || session.Mode == historyMode) &&
                LibraryMatches($"{session.Winner} {session.Adviser} {session.Mode} {session.Pack}", historyQuery))
                .ToArray();
            if (matches.Length == 0)
            {
                VisualElement empty = Card("library-empty");
                empty.Add(Text(entries.Length > 0 ? "Сессии не найдены" : "История пока пуста", "card-title"));
                empty.Add(Text(entries.Length > 0 ? "Измените запрос или выберите другой режим."
                    : "Завершённые и прерванные крутки появятся здесь.", "muted"));
                list.Add(empty);
                detail.AddToClassList("hidden");
                themes.Apply(list);
                return;
            }

            historySelection = matches.FirstOrDefault(session => session == historySelection ||
                session.Wheel != null && session.Wheel.Id == historySelection?.Wheel?.Id) ?? matches[0];
            foreach (LibrarySession session in matches)
            {
                var button = new Button(() =>
                {
                    historySelection = session;
                    historyDetailsVisible = true;
                    historyCompactVerification = false;
                    RefreshHistory(list, detail, true);
                });
                button.AddToClassList("library-history-card");
                button.AddToClassList("library-select-button");
                button.AddToClassList("session-card");
                button.AddToClassList("card");
                button.AddToClassList("edge");
                button.AddToClassList("panel");
                if (session == historySelection && historyDetailsVisible)
                {
                    button.AddToClassList("raised");
                    button.AddToClassList("gold-edge");
                }
                var heading = Text($"{session.Date} · {session.Pack}", "card-title");
                heading.enableRichText = false;
                button.Add(heading);
                var mode = Row("between", "wrap", "library-history-mode");
                mode.Add(Text(session.Mode, "muted"));
                mode.Add(LibraryChip(session.Status));
                button.Add(mode);
                VisualElement result = Row("wrap", "library-history-result");
                if (!compact)
                    result.Add(Text("Победитель:", "library-history-winner-label"));
                result.Add(Text(session.Completed ? session.Winner : "—", "strong", "gold-text"));
                if (!session.Completed)
                    result.Add(LibraryChip(session.Source, "gold-text"));
                button.Add(result);
                var row = Element("library-history-row");
                row.Add(button);
                if (session.Wheel != null)
                {
                    var menu = ActionsMenu("Действия с круткой", new[] { "Удалить из истории" },
                        _ => DeleteHistoryEntry(session, () => RefreshHistory(list, detail)));
                    menu.AddToClassList("library-history-menu");
                    row.Add(menu);
                }
                list.Add(row);
                if (focusSelection && session == historySelection)
                    button.schedule.Execute(button.Focus);
            }

            detail.EnableInClassList("hidden", !historyDetailsVisible);
            if (historyDetailsVisible)
                BuildHistoryDetail(detail, historySelection, () => RefreshHistory(list, detail));
            themes.Apply(list);
            themes.Apply(detail);
        }

        private void DeleteHistoryEntry(LibrarySession entry, Action refresh)
        {
            var dialog = Dialog("Удалить крутку из истории?");
            var title = Text($"{entry.Date}, {entry.Time} · {entry.Pack}", "card-title");
            title.enableRichText = false;
            dialog.Add(title);
            var result = Text(entry.Completed ? $"{entry.Mode} · Победитель: {entry.Winner}"
                : $"{entry.Mode} · Сессия прервана");
            result.enableRichText = false;
            dialog.Add(result);
            dialog.Add(Text("Запись и журнал крутки будут удалены без возможности отмены.", "muted"));
            if (entry.Completed)
            {
                string winnerId = entry.Wheel.Candidates[entry.Wheel.Winner].Id;
                if (catalogTitles.Any(title => title.Id == winnerId && !title.ManualWin) &&
                    !database.Data.Sessions.Any(other => other.Id != entry.Wheel.Id && other.Winner >= 0 &&
                        other.Candidates[other.Winner].Id == winnerId))
                    dialog.Add(Text("Это единственная победа тайтла. В каталоге исчезнет отметка «Выпадал».", "gold-text"));
            }
            dialog.Add(Actions(Button("Отмена", CloseOverlay), Button("Удалить крутку", () =>
            {
                var session = database.Data.Sessions.Find(item => item.Id == entry.Wheel.Id && !item.Active);
                if (session != null && !ChangeData(() => database.Data.Sessions.Remove(session)))
                    return;
                if (historySelection?.Wheel?.Id == entry.Wheel.Id)
                {
                    historySelection = null;
                    historyCompactVerification = false;
                    historyTab = HistoryTabs[0];
                    historyDetailsVisible = !compact;
                }
                CloseOverlay();
                refresh();
            }, "gold", "trash")));
        }

        private void BuildHistoryDetail(VisualElement target, LibrarySession session, Action refresh)
        {
            VisualElement detail = Element("library-history-detail-body", "edge");
            target.Add(detail);
            if (compact)
            {
                Button back = Button("Назад к списку", () =>
                {
                    historyDetailsVisible = false;
                    refresh();
                }, "flat", "arrow-left");
                back.AddToClassList("library-history-back");
                detail.Add(back);
            }
            VisualElement heading = Row("between");
            heading.Add(Text(session.Completed ? session.Winner : "Сессия прервана", "heading", "grow"));
            heading.Add(LibraryChip(session.Status));
            detail.Add(heading);

            VisualElement metadata = Row("between", "library-history-meta");
            VisualElement facts = Element("grow");
            if (session.Adviser.Length > 0)
            {
                VisualElement adviser = Row();
                adviser.Add(Text("Советчик: ", "library-history-winner-label"));
                adviser.Add(Text(session.Adviser, "strong", "gold-text"));
                facts.Add(adviser);
            }
            facts.Add(Text($"{session.Count} участников · {session.Mode}"));
            metadata.Add(facts);
            metadata.Add(Text($"{session.Date}, {session.Time}", "muted"));
            detail.Add(metadata);

            VisualElement actions = Actions();
            actions.AddToClassList("library-history-actions");
            if (session.HasBracket)
                actions.Add(Button("Открыть сетку", () => OpenBracket(Screen.History), "primary", "grid"));
            if (compact)
                actions.Add(Button("Проверить результат", () =>
                {
                    historyCompactVerification = !historyCompactVerification;
                    refresh();
                }, "gold", "check"));
            else
            {
                actions.Add(Button("Повторить настройки", () =>
                {
                    if (session.Wheel != null)
                        RepeatSession(session.Wheel);
                    else
                        PrepareSession(session.Pack, session.Mode);
                    Navigate(Screen.Session);
                }, string.Empty, "settings"));
                CatalogTitle winner = session.Wheel?.Winner >= 0
                    ? catalogTitles.Find(title => title.Id == session.Wheel.Candidates[session.Wheel.Winner].Id)
                    : session.Wheel == null ? VisibleCatalog().FirstOrDefault(title => LibraryKey(title.Name) == LibraryKey(session.Winner))
                    : null;
                if (winner != null)
                    actions.Add(Button("В каталог", () => OpenCatalogWinner(winner), string.Empty, "catalog"));
            }
            detail.Add(actions);
            if (compact)
            {
                if (historyCompactVerification)
                    BuildHistoryVerification(detail, session);
                else
                    BuildHistorySource(detail, session);
                return;
            }

            detail.Add(Tabs(HistoryTabs, Array.IndexOf(HistoryTabs, historyTab), index =>
            {
                historyTab = HistoryTabs[index];
                refresh();
            }));
            if (historyTab == HistoryTabs[2])
            {
                BuildHistoryVerification(detail, session);
                return;
            }
            if (historyTab == HistoryTabs[1])
            {
                VisualElement journal = Card();
                journal.Add(Text("Журнал", "card-title"));
                if (session.Wheel != null)
                {
                    foreach (WheelStep step in session.Wheel.Journal)
                        journal.Add(Text(StepDescription(session.Wheel, step), "notice", "edge"));
                }
                else
                {
                    journal.Add(Text($"{session.Time}  ·  Сессия начата"));
                    journal.Add(Text(session.Completed ? $"Результат  ·  {session.Winner}" : "Сессия прервана"));
                }
                detail.Add(journal);
                return;
            }
            BuildHistorySource(detail, session);
        }

        private void OpenCatalogWinner(CatalogTitle winner)
        {
            catalogSelection = winner;
            catalogSelectionInitialized = true;
            catalogDetailsVisible = true;
            catalogQuery = string.Empty;
            catalogPack = AllCatalogPacks;
            catalogFilter = CatalogFilters[0];
            Navigate(Screen.Catalog);
        }

        private void BuildHistorySource(VisualElement detail, LibrarySession session)
        {
            VisualElement sources = Element("library-history-source");
            sources.Add(Text("Источник"));
            VisualElement options = Row("wrap");
            options.Add(LibraryChip(session.Source, "gold-text"));
            if (session.HasBracket)
                options.Add(Button("Сетка сессии", () => OpenBracket(Screen.History), "small"));
            sources.Add(options);
            detail.Add(sources);
        }

        private void BuildHistoryVerification(VisualElement detail, LibrarySession session)
        {
            if (session.Wheel != null)
            {
                BuildAuditControls(detail, session.Wheel);
                return;
            }
            VisualElement checks = Card("library-checks");
            bool complete = session.Completed;
            AddHistoryCheck(checks, "Параметры совпадают", true);
            AddHistoryCheck(checks, session.ExternalSource ? "Числа RANDOM.ORG совпадают" : session.Source,
                session.ExternalSource);
            AddHistoryCheck(checks, complete ? "Результат воспроизведён" : "Сессия прервана до результата", complete);
            detail.Add(checks);
            Label status = Text("Демонстрационные данные проверки", "small", "muted", "library-check-status");
            detail.Add(status);
            detail.Add(Actions(
                Button("Проверить снова", () => status.text = "Пример проверки обновлён", "primary"),
                Button("Экспорт проверки", () => OpenVerificationPreview(session), string.Empty, "download")));
        }

        private void AddHistoryCheck(VisualElement group, string label, bool success)
        {
            VisualElement row = Row("check-row", "edge");
            if (success)
            {
                var check = new ThemeIcon(themes, "check", true);
                check.AddToClassList("check-fill");
                row.Add(check);
            }
            else
                row.Add(Text("—", "strong", "center-text", "library-check-pending"));
            row.Add(Text(label, "strong", "grow"));
            group.Add(row);
        }

        private void OpenVerificationPreview(LibrarySession session)
        {
            VisualElement dialog = Dialog("Пример экспорта проверки");
            TextField json = Field(
                "{\n" +
                "  \"preview\": true,\n" +
                $"  \"source\": \"{session.Source}\",\n" +
                $"  \"winner\": \"{session.Winner}\"\n" +
                "}", true);
            json.isReadOnly = true;
            dialog.Add(json);
            Button copy = null;
            copy = Button("Копировать JSON", () =>
            {
                UnityEngine.GUIUtility.systemCopyBuffer = json.value;
                copy.Q<Label>().text = "Скопировано";
                copy.SetEnabled(false);
            }, "primary");
            dialog.Add(Actions(copy));
            themes.Apply(dialog);
        }
    }
}
