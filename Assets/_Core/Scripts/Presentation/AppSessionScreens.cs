using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using AnimeWheel.Domain;
using AnimeWheel.Infrastructure;
using UnityEngine;
using UnityEngine.UIElements;

namespace AnimeWheel.Presentation
{
    internal sealed partial class AnimeWheelUi
    {
        private const string NormalMode = "Обычное";
        private const string EliminationMode = "На выбывание";
        private const string TournamentMode = "Батл рояль";
        private const string OwnPack = "Свой список";
        private static readonly string[] Modes = { NormalMode, EliminationMode, TournamentMode };

        private string draft;
        private string sessionPack = OwnPack;
        private string sessionMode = NormalMode;
        private int groupSize = 4;
        private string minimumSeconds = "8";
        private string maximumSeconds = "8";
        private bool uniformDuration;
        private int sessionTab;
        private bool includeWatched;
        private bool useWeights;
        private bool startAutomatic;
        private readonly Dictionary<string, double> weights = new();
        private string displayedSessionId;
        private int wheelTab;
        private bool wheelPanelOpen;
        private string wheelSearch = "";
        private float rotation;
        private WheelGraphic wheelGraphic;
        private int wheelZoom = 100;
        private IVisualElementScheduledItem spinning;
        private IVisualElementScheduledItem autoSpin;
        private WheelOption[] landedOptions;
        private double celebrationStart = -10;
        private bool automatic;
        private WheelStep review;
        private const string WheelStyleKey = "AnimeWheel.Space";
        private bool spaceStyle = PlayerPrefs.GetInt(WheelStyleKey, 0) != 0;
        private bool showEliminated;
#if !UNITY_EDITOR
        private bool? priorFullscreen;
#endif

        private string Draft
        {
            get => draft ?? (showSamples ? "Мисо\nСёю\nТонкоцу" : "");
            set
            {
                if (Draft != value)
                    importedDraft = null;
                draft = value;
            }
        }
        private WheelSession ActiveSession => sessions.Active;
        private WheelSession CurrentSession => database.Data.Sessions.Find(session => session.Id == displayedSessionId)
            ?? ActiveSession ?? database.Data.Sessions.LastOrDefault();

        private static string ModeName(WheelMode mode) => Modes[(int)mode];
        private static string DurationName((long min, long max) range) =>
            range.min == range.max ? $"{range.min} с" : $"{range.min}–{range.max} с";

        private void BuildHome(VisualElement content)
        {
            if (database.LoadError != null)
                content.Add(Text($"Ошибка чтения базы. {database.LoadError}", "notice", "error-text", "error-edge"));
            WheelSession activeSession = ActiveSession;
            if (activeSession != null)
            {
                var active = Card("home-active");
                var description = Element();
                description.Add(Text("Незавершённая сессия", "section-title"));
                description.Add(Text($"{activeSession.Pack} · {ModeName(activeSession.Mode)}"));
                description.Add(Text($"{activeSession.Remaining} участников"));
                active.Add(description);
                var resume = Button("Продолжить", () => ResumeWheel(activeSession), "primary");
                resume.AddToClassList("prominent");
                active.Add(resume);
                content.Add(active);
            }

            var cards = Element("home-actions");
            var session = Card("home-session-card");
            session.Add(Text("Новая сессия", "section-title"));
            session.Add(Text("Запустить турнир с выбором из пака", "muted", "only-desktop"));
            Button configure = Button("Настроить", () => Navigate(Screen.Session), compact ? "gold" : "primary");
            configure.AddToClassList("bottom");
            configure.AddToClassList("prominent");
            session.Add(configure);
            cards.Add(session);

            var quick = Card();
            quick.Add(Text("Быстрая крутка", "section-title"));
            quick.Add(Text("Выбрать вариант из своего списка", "muted", "only-desktop"));
            var list = Field(Draft, true);
            list.textEdition.placeholder = "Вариант с каждой строки";
            list.RegisterValueChangedCallback(evt => Draft = evt.newValue);
            quick.Add(list);
            var error = Text("Добавьте хотя бы один вариант.", "error-text", "small", "hidden");
            var spin = Button("Крутить", () =>
            {
                var entries = DraftCandidates();
                if (entries.Count is 0 or > 1000)
                {
                    error.text = "Введите от 1 до 1000 вариантов.";
                    error.RemoveFromClassList("hidden");
                    return;
                }
                BeginSession(entries, OwnPack, WheelMode.Ordinary, 4, 0, 0, false);
            }, "primary");
            spin.AddToClassList("prominent");
            quick.Add(spin);
            quick.Add(Actions(Button("Импортировать файл", () => OpenWheelTransfer(false), "flat", "upload"),
                Button("Сохранить пак", SaveDraftPack, "flat")));
            quick.Add(error);
            cards.Add(quick);
            content.Add(cards);

            var tail = Element("home-tail");
            var packs = Element("home-packs");
            packs.Add(Text("Мои паки", "section-title"));
            var packList = Element("pack-list", "wrap");
            foreach (string pack in PackNames().Where(name => name != OwnPack))
            {
                int count = database.Data.Packs.Find(item => LibraryKey(item.Name) == LibraryKey(pack))?.Entries.Count
                    ?? GroupMembers(pack).Count();
                packList.Add(PackCard(pack, count));
            }
            if (packList.childCount > 0)
                packs.Add(packList);
            else
                packs.Add(Text("Сохранённые паки появятся здесь.", "muted"));
            tail.Add(packs);
            WheelSession latest = database.Data.Sessions.LastOrDefault(item => item.Winner >= 0);
            if (latest != null)
            {
                var winner = Card("home-winner");
                winner.Add(Text("Последний победитель", "strong"));
                winner.Add(Text(latest.Candidates[latest.Winner].Name, "section-title"));
                winner.Add(Button("Открыть в истории", () => OpenSessionHistory(latest), "gold"));
                tail.Add(winner);
            }
            content.Add(tail);
        }

        private VisualElement PackCard(string pack, int count)
        {
            var card = Card("pack-card");
            var name = Text($"{pack} · {count} вариантов", "strong", "pack-title");
            name.enableRichText = false;
            name.tooltip = pack;
            card.Add(name);
            var actions = Row("pack-actions");
            card.Add(actions);
            var choose = Button("Выбрать", () =>
            {
                PrepareSession(pack, NormalMode);
                Navigate(Screen.Session);
            }, "gold");
            choose.SetEnabled(count > 0);
            actions.Add(choose);
            if (FindTextPack(pack) != null || database.Data.FindGroup(pack) != null)
                actions.Add(PackMenu(pack));
            return card;
        }

        private void PrepareSession(string pack, string mode)
        {
            ClearSubset();
            includeWatched = false;
            sessionPack = PackNames().FirstOrDefault(name => LibraryKey(name) == LibraryKey(pack)) ?? OwnPack;
            sessionMode = Modes.Contains(mode) ? mode : NormalMode;
            weights.Clear();
            useWeights = HasImportedWeights(sessionPack);
        }

        private void RepeatSession(WheelSession session)
        {
            CatalogGroup source = database.Data.Groups.Find(group => group.Id == session.SourceGroupId);
            PrepareSession(source?.Name ?? session.Pack, ModeName(session.Mode));
            groupSize = session.GroupSize;
            uniformDuration = session.MinimumSeconds > 0;
            minimumSeconds = uniformDuration ? session.MinimumSeconds.ToString() : "8";
            maximumSeconds = uniformDuration ? session.MaximumSeconds.ToString() : "8";
            includeWatched = session.IncludeWatched;
            if (sessionPack != OwnPack && session.Selective)
            {
                selective = true;
                subset.UnionWith(session.Candidates.Select(item => item.Id));
            }
            startAutomatic = session.Automatic;
            useExternalRandom = session.ExternalRequested;
            spinTimings = session.Timings?.Copy() ?? new SpinTimings();
            if (sessionPack == OwnPack)
                LoadDraft(session.Candidates);
            useWeights = session.Candidates.Any(item => item.Weight != 1);
            foreach (WheelCandidate candidate in session.Candidates)
                weights[candidate.Id] = candidate.Weight;
        }

        private string[] PackNames() => new[] { OwnPack }
            .Concat(database.Data.Groups.Select(group => group.Name))
            .Concat(showSamples ? new[] { "Аниме" } : Array.Empty<string>())
            .Concat(database.Data.Packs.Select(pack => pack.Name))
            .GroupBy(LibraryKey).Select(group => group.First()).ToArray();

        private IEnumerable<CatalogTitle> GroupMembers(string name)
        {
            CatalogGroup group = database.Data.FindGroup(name);
            if (group == null)
                return showSamples && name == "Аниме" ? VisibleCatalog().Where(title => TitleInGroup(title, name))
                    : Enumerable.Empty<CatalogTitle>();
            var titles = catalogTitles.ToDictionary(title => title.Id);
            return group.TitleIds.Where(titles.ContainsKey).Select(id => titles[id]);
        }

        private TextPack FindTextPack(string name) =>
            database.Data.Packs.Find(pack => LibraryKey(pack.Name) == LibraryKey(name));

        private bool HasImportedWeights(string name) =>
            name == OwnPack ? importedDraft?.Any(item => item.Weight != 1) == true
                : FindTextPack(name)?.Entries.Any(item => item.Weight != 1) == true ||
                  database.Data.FindGroup(name)?.Weights?.Count > 0;

        private void BuildSession(VisualElement content)
        {
            Header(content, "Новая сессия", Button("Пресеты", OpenPresets, "gold", "settings"));
            content.AddToClassList("session-page");
            var layout = Element("session-columns");
            var primary = SessionColumn();
            var secondary = SessionColumn();
            if (compact)
            {
                content.Add(Tabs(new[] { "Участники", "Настройки" }, sessionTab, i =>
                {
                    sessionTab = i;
                    RenderPage();
                }));
                layout.Add(sessionTab == 0 ? primary : secondary);
            }
            else
            {
                layout.Add(primary);
                secondary.AddToClassList("session-right");
                layout.Add(secondary);
            }
            content.Add(layout);

            static ScrollView SessionColumn()
            {
                var column = new ScrollView { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
                column.AddToClassList("session-column");
                return column;
            }
            var setup = Card();
            string[] packs = PackNames();
            if (!packs.Contains(sessionPack))
                PrepareSession(OwnPack, sessionMode);
            setup.Add(Text("Источник участников", "section-title"));
            setup.Add(FieldLine("Пак", Dropdown(sessionPack, packs, value =>
            {
                PrepareSession(value, sessionMode);
                RenderPage();
            })));
            bool own = sessionPack == OwnPack;
            bool anime = !own && FindTextPack(sessionPack) == null;
            if (!own)
                BuildSubsetControls(setup);
            var import = Button("Импортировать файл", () => OpenWheelTransfer(true), "gold", "upload");
            if (own)
                setup.Add(Actions(import, Button("Сохранить пак", SaveDraftPack, "gold")));
            else if (!selective)
                setup.Add(Actions(import));
            TextField input = null;
            if (own)
            {
                input = Field(Draft, true);
                input.textEdition.placeholder = "Один вариант на строку";
                setup.Add(input);
                setup.Add(Text("После названия можно указать советчика через « # ».", "small", "muted"));
            }
            if (anime)
            {
                var watched = SettingSwitch("Включить уже выпадавшие", includeWatched);
                watched.RegisterValueChangedCallback(evt => { includeWatched = evt.newValue; RenderPage(); });
                setup.Add(watched);
            }
            primary.Add(setup);

            var rules = Card();
            rules.Add(Text("Режим крутки", "section-title"));
            rules.Add(Tabs(Modes, Array.IndexOf(Modes, sessionMode), index =>
            {
                sessionMode = Modes[index];
                RenderPage();
            }));
            if (sessionMode == TournamentMode)
                rules.Add(FieldLine("Размер группы", Dropdown(groupSize.ToString(),
                    Enumerable.Range(2, 15).Select(value => value.ToString()).ToArray(), value =>
                    {
                        groupSize = int.Parse(value);
                        RenderPage();
                    })));
            BuildDuration(rules);
            var auto = SettingSwitch("Автопрокрутка", startAutomatic);
            auto.RegisterValueChangedCallback(evt => startAutomatic = evt.newValue);
            rules.Add(auto);
            var weighted = SettingSwitch("Учитывать веса", useWeights);
            weighted.RegisterValueChangedCallback(evt => { useWeights = evt.newValue; RenderPage(); });
            rules.Add(weighted);
            secondary.Add(rules);

            var overview = Card();
            if (selective)
                BuildSubsetPreview(overview);
            else
                overview.Add(Text("Предпросмотр", "section-title"));
            var total = Text("", "strong");
            var previewNames = Text("", "muted");
            var estimate = Text("", "small", "muted");
            overview.Add(previewNames);
            var weightRows = Element();
            overview.Add(weightRows);
            primary.Add(overview);
            var random = Card();
            secondary.Add(random);
            var external = SettingSwitch("Использовать RANDOM.ORG", useExternalRandom);
            external.RegisterValueChangedCallback(evt => useExternalRandom = evt.newValue);
            random.Add(external);
            AddRandomStatus(random);
            var error = Text("", "error-text", "small", "hidden");
            Button start = Button("Запустить", () =>
            {
                var entries = EligibleEntries(out _, out _, out _);
                WheelMode mode = (WheelMode)Array.IndexOf(Modes, sessionMode);
                if (entries.Count < (mode == WheelMode.Ordinary ? 1 : 2) || entries.Count > 1000)
                    error.text = "Проверьте число допущенных участников. Максимум 1000.";
                else if (entries.All(item => item.Special == SpecialSector.Reroll))
                    error.text = "Добавьте хотя бы одного участника, который может победить без перезапуска.";
                else if (!ReadDuration(out int min, out int max))
                    error.text = DurationError(mode);
                else if (entries.Any(item => !WheelWeight.Valid(item.Weight)))
                    error.text = WheelWeight.Hint;
                else
                {
                    BeginSession(entries, sessionPack, mode, groupSize, min, max, startAutomatic);
                    return;
                }
                error.RemoveFromClassList("hidden");
            }, "primary", "play");
            start.AddToClassList("prominent");
            var summary = Row("session-summary");
            var info = Element("grow");
            info.Add(total);
            info.Add(estimate);
            summary.Add(info);
            summary.Add(start);
            content.Add(error);
            content.Add(summary);

            input?.RegisterValueChangedCallback(evt => { Draft = evt.newValue; RefreshPreview(); });
            foreach (TextField field in rules.Query<TextField>().ToList())
                field.RegisterValueChangedCallback(_ => RefreshPreview());
            RefreshPreview();

            void RefreshPreview()
            {
                var entries = EligibleEntries(out int all, out int frozen, out int watched);
                total.text = $"Допущено {entries.Count} из {all}";
                previewNames.text = anime
                    ? $"Заморожено: {frozen} · Уже выпадали: {watched}"
                    : string.Join(" · ", entries.Take(5).Select(ListExchange.TitleLine)) +
                        (entries.Count > 5 ? $" · ещё {entries.Count - 5}" : "");
                overview.EnableInClassList("hidden", all == 0 && !selective);
                bool valid = ReadDuration(out int min, out int max);
                error.EnableInClassList("hidden", valid);
                if (!valid)
                    error.text = DurationError((WheelMode)Array.IndexOf(Modes, sessionMode));
                if (entries.Count <= 1000 && valid)
                {
                    var projection = WheelSession.Estimate((WheelMode)Array.IndexOf(Modes, sessionMode), entries.Count,
                        groupSize, min, max, spinTimings);
                    estimate.text = $"Круток: {projection.steps} · В среднем {(projection.min + projection.max) / 2.0:0.#} с · {DurationName((projection.min, projection.max))}";
                }
                else
                    estimate.text = "";
                previewNames.EnableInClassList("hidden", selective || !anime && useWeights);
                if (useWeights)
                    BuildWeightRows(weightRows, entries);
            }
        }

        private void BuildWeightRows(VisualElement target, List<WheelCandidate> entries)
        {
            target.Clear();
            var ranked = entries.OrderByDescending(item => item.Weight).ToList();
            var list = new ListView { fixedItemHeight = 43, selectionType = SelectionType.None, itemsSource = ranked };
            list.makeItem = () =>
            {
                var field = Field();
                field.tooltip = WheelWeight.Hint;
                field.RegisterValueChangedCallback(evt =>
                {
                    if (field.userData is not WheelCandidate item) return;
                    bool valid = WheelWeight.TryParse(evt.newValue, out double value);
                    field.EnableInClassList("error-edge", !valid);
                    item.Weight = weights[item.Id] = valid ? value : 0;
                    if (valid) PersistWeight(item);
                });
                field.RegisterCallback<FocusOutEvent>(_ => list.schedule.Execute(() =>
                {
                    var next = entries.OrderByDescending(item => item.Weight).ToList();
                    if (ranked.SequenceEqual(next)) return;
                    ranked.Clear();
                    ranked.AddRange(next);
                    list.RefreshItems();
                }));
                var row = FieldLine("", field);
                themes.Apply(row);
                return row;
            };
            list.bindItem = (row, index) =>
            {
                WheelCandidate candidate = ranked[index];
                ((Label)row[0]).text = candidate.Name;
                var field = (TextField)row[1];
                field.userData = candidate;
                field.SetValueWithoutNotify(WheelWeight.Format(candidate.Weight));
                field.EnableInClassList("error-edge", !WheelWeight.Valid(candidate.Weight));
            };
            list.style.height = Mathf.Clamp(entries.Count * 43, 43, 280);
            target.Add(list);
            themes.Apply(target);
        }

        private void PersistWeight(WheelCandidate item)
        {
            if (sessionPack == OwnPack) return;
            var group = database.Data.FindGroup(sessionPack);
            var title = catalogTitles.Find(t => t.Id == item.Id);
            if (group != null && title != null && group.TitleIds.Contains(item.Id))
            {
                if (group.WeightOf(item.Id) != item.Weight &&
                    !ChangeData(() => database.Data.SetGroupWeight(group, title, item.Weight)))
                    weights.Remove(item.Id);
                return;
            }
            var entry = FindTextPack(sessionPack)?.Entries.Find(t => t.Id == item.Id);
            if (entry != null && entry.Weight != item.Weight && !ChangeData(() => entry.Weight = item.Weight))
                weights.Remove(item.Id);
        }

        private bool ReadDuration(out int min, out int max)
        {
            min = max = 0;
            if (UseStages)
                return EffectiveTimings().Valid();
            return (int.TryParse(minimumSeconds, out min) && int.TryParse(maximumSeconds, out max) &&
                min >= 1 && max >= min);
        }

        private string DurationError(WheelMode mode) => UseStages && mode == WheelMode.Elimination
            ? "Пороги задаются по убыванию от 1000 до 2. Время в целых секундах от 1, «До» не меньше «От»."
            : "Введите целые секунды от 1. Значение «До» должно быть не меньше «От».";

        // An unfinished edit on another tab must not invalidate the current draw.
        private SpinTimings EffectiveTimings()
        {
            var result = spinTimings.Copy();
            var defaults = new SpinTimings();
            if ((!UseStages || sessionMode != TournamentMode) &&
                !new SpinTimings { Tournament = result.Tournament }.Valid())
                result.Tournament = defaults.Tournament;
            if ((!UseStages || sessionMode != EliminationMode) &&
                !new SpinTimings { Elimination = result.Elimination }.Valid())
                result.Elimination = defaults.Elimination;
            return result;
        }

        private static WheelCandidate CopyCandidate(WheelCandidate item) =>
            new() { Id = item.Id, Name = item.Name, Adviser = item.Adviser, Reddit = item.Reddit, Special = item.Special, Weight = item.Weight };

        private List<WheelCandidate> DraftCandidates() =>
            (importedDraft ?? ReadDraftLines()).Select(CopyCandidate).ToList();

        private IEnumerable<WheelCandidate> ReadDraftLines()
        {
            int index = 0;
            foreach (string raw in Draft.TrimStart('\ufeff').Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0)
                    continue;
                int delimiter = line.IndexOf(" # ", StringComparison.Ordinal);
                string name = delimiter < 0 ? line : line[..delimiter].Trim();
                string adviser = delimiter < 0 ? "" : line[(delimiter + 3)..].Trim();
                if (name.Length > 0)
                    yield return new WheelCandidate { Id = $"draft:{index++}:{LibraryKey(name)}", Name = name, Adviser = adviser };
            }
        }

        private static WheelCandidate Candidate(CatalogTitle title) =>
            new() { Id = title.Id, Name = title.Name, Adviser = title.Advisers, Weight = title.Weight, Reddit = title.Reddit, Special = title.Special };

        private List<WheelCandidate> EligibleEntries(out int all, out int frozen, out int watched)
        {
            var titles = VisibleCatalog().ToDictionary(title => title.Id);
            List<WheelCandidate> entries = sessionPack == OwnPack ? DraftCandidates() : PackEntries();
            if (selective)
                entries.RemoveAll(item => !subset.Contains(item.Id));
            all = entries.Count;
            bool anime = sessionPack != OwnPack && FindTextPack(sessionPack) == null;
            frozen = anime ? entries.RemoveAll(item => titles.TryGetValue(item.Id, out CatalogTitle title) && title.Frozen) : 0;
            watched = 0;
            if (anime && !includeWatched)
            {
                var winners = CatalogWinnerIds();
                watched = entries.RemoveAll(item => ExcludedByWin(winners, item.Id, item.Special));
            }
            foreach (WheelCandidate entry in entries)
            {
                if (!useWeights)
                    entry.Weight = 1;
                else if (weights.TryGetValue(entry.Id, out double weight))
                    entry.Weight = weight;
            }
            return entries;
        }

        private void SaveDraftPack()
        {
            var entries = DraftCandidates();
            if (sessionPack == OwnPack)
                foreach (var item in entries)
                    if (weights.TryGetValue(item.Id, out double value))
                        item.Weight = value;
            if (entries.Any(item => !WheelWeight.Valid(item.Weight)))
                Notify("Проверьте веса", WheelWeight.Hint);
            else
                SavePack(entries);
        }

        private void StorePack(string name, List<WheelCandidate> entries)
        {
            var group = database.Data.AddGroup(name);
            var titles = VisibleCatalog().GroupBy(item => CardKey(item)).ToDictionary(g => g.Key, g => g.First());
            foreach (var item in entries)
            {
                string key = CardKey(item);
                if (!titles.TryGetValue(key, out var title))
                {
                    title = new CatalogTitle(item.Name, "");
                    titles.Add(key, title);
                }
                title.Advisers = MergeLibraryAdvisers(title.Advisers, item.Adviser);
                title.Reddit |= item.Reddit;
                title.Special = item.Special;
                StoreTitle(title);
                group.TitleIds.Add(title.Id);
                database.Data.SetGroupWeight(group, title, item.Weight);
            }
        }

        private static bool RepeatedTitles(List<WheelCandidate> entries) =>
            entries.GroupBy(item => CardKey(item)).Any(group => group.Count() > 1);

        private void SavePack(List<WheelCandidate> entries)
        {
            var dialog = Dialog("Сохранить пак");
            dialog.Add(Text("Пак появится в каталоге. Совпадающие названия свяжутся с существующими карточками.", "muted"));
            var name = Field();
            dialog.Add(FieldLine("Название", name));
            var error = Text("", "error-text");
            dialog.Add(error);
            dialog.Add(Button("Сохранить", () =>
            {
                string title = name.value.Trim();
                if (title.Length == 0 || title.Contains(",") ||
                    PackNames().Any(item => LibraryKey(item) == LibraryKey(title)) || ReservedGroupName(title))
                {
                    error.text = "Введите свободное название без запятой.";
                    return;
                }
                if (entries.Count is 0 or > 1000)
                {
                    error.text = "В паке должно быть от 1 до 1000 вариантов.";
                    return;
                }
                if (RepeatedTitles(entries))
                {
                    error.text = "В каталоге названия должны быть уникальными. Уберите повторы или задайте вес.";
                    return;
                }
                if (!ChangeData(() => StorePack(title, entries)))
                    return;
                PrepareSession(title, sessionMode);
                CloseOverlay();
                RenderPage();
            }, "primary"));
            themes.Apply(dialog);
        }

        private void BeginSession(List<WheelCandidate> entries, string pack, WheelMode mode, int size, int min, int max, bool auto)
        {
            if (randomBusy)
                return;
            WheelSession next = WheelSession.Create(entries, pack, mode, size, min, max, currentScreen == Screen.Session ? EffectiveTimings() : new SpinTimings(), true);
            next.SourceGroupId = database.Data.FindGroup(pack)?.Id;
            next.Automatic = auto;
            if (currentScreen == Screen.Session)
            {
                next.AnimeSource = pack != OwnPack && FindTextPack(pack) == null;
                next.Selective = pack != OwnPack && selective;
                next.IncludeWatched = includeWatched;
                next.ExternalRequested = useExternalRandom;
            }
            try
            {
                next.ManifestHash = WheelAudit.ManifestHash(next);
            }
            catch (ArgumentException)
            {
                Notify("Ошибка запуска", "В названии участника есть недопустимый символ.");
                return;
            }

            if (ActiveSession == null)
                AskRandomSource(next);
            else
            {
                VisualElement dialog = Dialog("Завершить текущую сессию?");
                dialog.Add(Text("Сессия сохранится в истории."));
                dialog.Add(Actions(Button("Отмена", CloseOverlay), Button("Начать новую", () => AskRandomSource(next), "primary")));
            }
        }

        private void OpenWheel(WheelSession session)
        {
            spinning?.Pause();
            autoSpin?.Pause();
            spinning = autoSpin = null;
            review = null;
            displayedSessionId = session.Id;
            celebrationStart = -10;
            wheelZoom = 100;
            landedOptions = null;
            automatic = false;
            wheelSearch = "";
            wheelTab = 0;
            wheelPanelOpen = false;
            showEliminated = false;
            rotation = 0f;
            Navigate(Screen.Wheel);
        }

        private void ResumeWheel(WheelSession session)
        {
            if (displayedSessionId == session.Id && spinning != null)
            {
                Navigate(Screen.Wheel);
                return;
            }
            OpenWheel(session);
            if (session.Pending != null && spinning == null)
                FinishSpin();
        }

        private void BuildWheel(VisualElement content)
        {
            content.AddToClassList("wheel-page");
            WheelSession session = CurrentSession;
            if (session == null)
            {
                Header(content, "Колесо");
                content.Add(Button("Новая сессия", () => Navigate(Screen.Session), "primary"));
                return;
            }

            var source = Text(RandomSourceLabel(session), "chip", "gold-text", "gold-edge");
            string expandLabel = streamView ? "Выйти" : "Во весь экран";
            var expand = Button(compact ? "" : expandLabel, ToggleStream, "flat", "fullscreen", expandLabel);
            string header = $"{session.Pack} · {ModeName(session.Mode)}";
            var style = Button(compact ? "" : "Стиль колеса", null, "", "palette", "Стиль колеса");
            string[] styles = { "Классический", "Космос" };
            style.AddToClassList("wheel-style");
            if (!compact) style.Add(DropdownArrow(themes));
            style.clicked += () => OpenChoices(style, styles, styles[spaceStyle ? 1 : 0], selected =>
            {
                spaceStyle = selected == styles[1];
                PlayerPrefs.SetInt(WheelStyleKey, spaceStyle ? 1 : 0);
                PlayerPrefs.Save();
                RenderPage();
            }, true);
            Header(content, header, style, source, expand);
            if (!string.IsNullOrEmpty(session.RandomFailure))
                content.Add(Text(session.RandomFailure, "notice", "gold-text", "gold-edge"));

            bool elimination = session.Mode == WheelMode.Elimination;
            bool bracket = session.Mode == WheelMode.Tournament;
            var options = session.Options();
            bool deciding = review != null && session.Pending == review;
            WheelStep last = session.Journal.LastOrDefault(step => step.Seconds > 0 && !step.Discarded);
            if (!elimination && (!bracket || !session.Active) && landedOptions == null && session.Pending == null && last != null && !randomBusy)
            {
                landedOptions = WheelAudit.LastLandedOptions(session);
                if (landedOptions != null)
                    rotation = SectorAngle(landedOptions, session.Id, last);
            }
            var sectors = landedOptions ?? options;
            bool showingMatch = bracket && session.Active;
            var layout = Element("wheel-body");
            if (compact && wheelPanelOpen && !streamView)
            {
                content.Add(Button("К колесу", () =>
                {
                    wheelPanelOpen = false;
                    RenderPage();
                }, "gold", "arrow-left"));
                content.Add(BuildWheelSide(session, options, bracket, elimination));
                return;
            }
            var main = Element("wheel-main");
            if (streamView)
            {
                string round = bracket && session.NextMatch < session.Matches.Count
                    ? $" · {RoundTitle(session, session.Matches[session.NextMatch])}" : "";
                main.Add(Text(session.Active ? $"Осталось {session.Remaining} из {session.Candidates.Count}{round}"
                    : session.Interrupted ? "Сессия прервана" : "Сессия завершена", "gold-text", "strong"));
            }
            int winnerIndex = deciding ? session.PendingWinner() : session.Winner;
            bool victory = winnerIndex >= 0;
            string title = victory ? session.Candidates[winnerIndex].Name
                : showingMatch ? $"Матч {session.NextMatch + 1}"
                : last != null ? session.Candidates[last.Choice].Name
                : session.Active ? "" : "Сессия прервана";
            bool live = !deciding && session.Pending != null || (session.Active && !showingMatch && last == null);
            if (deciding && !victory) title = session.Candidates[review.Choice].Name;
            var heading = Text(title.Replace('\n', ' ').Replace('\r', ' '), "wheel-result");
            heading.enableRichText = false;
            heading.tooltip = title;
            var dot = Element("participant-dot");
            if (victory) main.Add(WheelDecorations.WinnerBanner(themes));
            if (live || deciding || victory)
            {
                if (victory)
                    SectorArt.SetBadge(dot, session.Candidates[winnerIndex], themes.ParticipantColor(session, winnerIndex));
                var line = Row("pointer-title");
                line.Add(dot);
                line.Add(heading);
                main.Add(line);
            }
            else main.Add(heading);
            string caption = victory ? "Победитель"
                : session.Interrupted ? "Сессия прервана"
                : randomBusy ? "Ожидаем случайные числа"
                : deciding ? elimination ? "Выбывает" : bracket && session.Remaining > options.Count ? "Проходит дальше" : "Побеждает"
                : session.Pending != null ? "Колесо вращается"
                : showingMatch ? RoundTitle(session, session.Matches[session.NextMatch])
                : last != null ? StepAction(session, last)
                : elimination ? "Выпавший тайтл выбывает"
                : bracket ? "Выпавший тайтл проходит дальше" : "Выпавший вариант побеждает";
            if (!victory) main.Add(Text(caption, "wheel-caption", "center-text"));
            if (deciding && victory && session.Candidates[winnerIndex].Special == SpecialSector.Reroll)
                main.Add(Text("«Далее» запустит всю сессию заново", "wheel-caption", "center-text", "gold-text"));
            if (deciding && victory && session.Candidates[winnerIndex].Special == SpecialSector.Joker &&
                !string.IsNullOrWhiteSpace(session.Candidates[winnerIndex].Adviser))
            {
                var owner = Text("Советчик · " + session.Candidates[winnerIndex].Adviser, "wheel-caption", "center-text", "gold-text", "sector-owner");
                owner.enableRichText = false;
                main.Add(owner);
            }
            int spotlight = victory ? winnerIndex : deciding ? review.Choice : -1;
            int highlight = spotlight < 0 ? -1 : sectors.ToList().FindIndex(item => item.Index == spotlight);
            var graphic = new WheelGraphic(themes, sectors.Select(item => session.Candidates[item.Index].Name).ToArray(),
                elimination, sectors.Select(item => item.Units).ToArray(),
                sectors.Select(item => themes.ParticipantColor(session, item.Index)).ToArray(),
                sectors.Select(item => session.Candidates[item.Index]).ToArray(), highlight, spaceStyle);
            if (!victory && (live || deciding))
            {
                graphic.PointerTitle = heading;
                graphic.PointerColor = dot;
            }
            wheelGraphic = graphic;
            graphic.SetAngle(rotation);
            if (deciding) graphic.PointAt(highlight);
            var slot = Element("wheel-slot");
            if (spaceStyle) slot.Add(WheelDecorations.Starfield(themes, graphic));
            slot.Add(graphic);
#if UNITY_WEBGL && !UNITY_EDITOR
            AttachWheelCenter(graphic, slot, sectors.Count);
#endif
            slot.RegisterCallback<GeometryChangedEvent>(_ => FitWheel());
            void FitWheel()
            {
                var bounds = slot.contentRect;
                float fit = Mathf.Min(bounds.width, bounds.height);
                float diameter = Mathf.Floor(fit * (bracket ? wheelZoom / 100f : 1f));
                graphic.style.width = diameter;
                graphic.style.height = diameter;
                // Keep the pointer visible when magnifying the top of the wheel.
                graphic.style.left = (bounds.width - diameter) / 2f;
                graphic.style.top = Mathf.Max(0, (bounds.height - diameter) / 2f);
            }
            main.Add(slot);
            if (victory && Time.unscaledTimeAsDouble - celebrationStart < 3.6)
                main.Add(WheelDecorations.Confetti(themes, celebrationStart));

            bool split = !streamView && !compact;
            var controls = split ? Element("wheel-controls") : main;
            var column = Element("wheel-column");
            if (split)
                column.Add(controls);
            Button spin = Button(deciding ? "Далее" : "Крутить", () =>
            {
                if (deciding) AcceptSpin();
                else StartSpin();
            }, "primary");
            spin.AddToClassList("spin");
            spin.AddToClassList("prominent");
            spin.SetEnabled(deciding || WheelCanSpin());
            Button reroll = Button("Реролл", Reroll, "", null, "Повторить крутку с тем же составом");
            reroll.SetEnabled(deciding);
            reroll.EnableInClassList("only-desktop", !deciding);
            Button pause = Button(automatic ? "Пауза" : "Авто", () =>
            {
                automatic = !automatic;
                autoSpin?.Pause();
                if (automatic && (session.Pending == null || deciding))
                    ScheduleNextSpin();
                RenderPage();
            });
            if (session.Active)
            {
                var actions = Actions(spin, reroll, pause);
                var duration = Text($"Длительность {DurationName(session.Duration())}", "muted", "small", "only-desktop");
                if (split)
                {
                    actions.AddToClassList("panel");
                    actions.AddToClassList("edge");
                    actions.AddToClassList("spin-bar");
                    duration.AddToClassList("duration");
                    duration.AddToClassList("edge");
                    actions.Add(duration);
                }
                controls.Add(actions);
                if (!split)
                    controls.Add(duration);
            }
            if (randomBusy && randomRequest != null)
                controls.Add(Button("Продолжить локально", randomRequest.Cancel, "gold"));
            if (split)
                column.Add(BuildWheelSide(session, options, bracket, elimination));
            var mobileActions = Actions(
                Button("Участники", () => SelectWheelTab(0, true), "", "people"),
                Button("Журнал", () => SelectWheelTab(2, true), "", "journal"));
            mobileActions.AddToClassList("wheel-quick-actions");
            if (!streamView)
                main.Add(mobileActions);
            if (!streamView || bracket)
            {
                var secondary = Actions();
                secondary.AddToClassList("wheel-secondary");
                if (bracket)
                {
                    secondary.Add(ZoomControls(slot, wheelZoom, 60, 200, (value, _) =>
                    {
                        wheelZoom = value;
                        FitWheel();
                    }));
                    if (compact && !streamView)
                        secondary.Add(Button("Сетка", () => OpenBracket(Screen.Wheel), "gold", "grid"));
                }
                if (!streamView && session.Active && !randomBusy)
                    secondary.Add(Button("Завершить сессию", () => InterruptSession(session), "flat"));
                if (secondary.childCount > 0)
                    (split ? column : main).Add(secondary);
            }
            if (session.Winner >= 0)
            {
                var result = Card("wheel-winner", "gold-edge");
                WheelCandidate winner = session.Candidates[session.Winner];
                result.Add(Text(winner.Name, "section-title"));
                if (!string.IsNullOrWhiteSpace(winner.Adviser))
                    result.Add(Text($"Советчик · {winner.Adviser}", "gold-text"));
                result.Add(Actions(Button("Открыть в истории", () => OpenSessionHistory(session), "gold"),
                    Button("Повторить настройки", () =>
                    {
                        RepeatSession(session);
                        Navigate(Screen.Session);
                    }, "primary")));
                CatalogTitle titleEntry = catalogTitles.Find(item => item.Id == winner.Id);
                if (titleEntry != null)
                    result.Add(Button("В каталог", () => OpenCatalogWinner(titleEntry), "", "catalog"));
                (split ? column : main).Add(result);
            }
            layout.Add(main);
            if (split)
                layout.Add(column);
            content.Add(layout);
        }

        private static string StepAction(WheelSession session, WheelStep step) => step.Discarded ? "Попытка отменена" : step.Seconds == 0
            ? "Автопроход" : session.Mode == WheelMode.Elimination ? "Выбывает"
            : session.Mode == WheelMode.Tournament && step.Choice != session.Winner ? "Проходит дальше" : "Побеждает";

        private static string StepDescription(WheelSession session, WheelStep step) =>
            $"{(step.Match >= 0 ? $"Матч {step.Match + 1} · " : "")}{StepAction(session, step)} · {ListExchange.TitleLine(session.Candidates[step.Choice])}" +
            (step.Words.Count == 0 ? "" : step.ExternalOffset >= 0 ? " · RANDOM.ORG" : " · Локальные числа");

        private VisualElement BuildWheelSide(WheelSession session, IReadOnlyList<WheelOption> options, bool bracket, bool elimination)
        {
            var side = Card("wheel-side");
            side.Add(Tabs(new[] { "Участники", bracket ? "Сетка" : "Прогресс", "Журнал" }, wheelTab,
                index => SelectWheelTab(index)));
            if (bracket && wheelTab == 1)
            {
                var embedded = Element("inline-bracket");
                side.Add(embedded);
                BuildStoredBracket(embedded, session, true);
                return side;
            }
            if (wheelTab != 0)
            {
                side.Add(Text(wheelTab == 1 ? $"{session.Remaining} из {session.Candidates.Count} осталось" : "Результаты круток", "section-title"));
                if (wheelTab == 1 && elimination)
                {
                    var toggle = SettingSwitch("Показать выбывших", showEliminated);
                    var progressRows = new ScrollView();
                    progressRows.AddToClassList("wheel-list");
                    side.Add(toggle);
                    side.Add(Search("Поиск по тайтлу", wheelSearch, query => { wheelSearch = query; RefreshProgress(); }));
                    side.Add(progressRows);
                    toggle.RegisterValueChangedCallback(evt => { showEliminated = evt.newValue; RefreshProgress(); });
                    RefreshProgress();
                    return side;

                    void RefreshProgress()
                    {
                        progressRows.Clear();
                        IEnumerable<int> indices = Enumerable.Range(0, session.Candidates.Count)
                            .Where(index => session.LiveWeights[index] > 0).OrderByDescending(index => session.LiveWeights[index]);
                        if (showEliminated)
                            indices = indices.Concat(session.Journal.Where(step => !step.Discarded).Select(step => step.Choice));
                        foreach (int index in indices)
                        {
                            WheelCandidate candidate = session.Candidates[index];
                            if (LibraryMatches(candidate.Name, wheelSearch))
                                progressRows.Add(TableRow(candidate.Name, session.LiveWeights[index] > 0 ? "Участвует" : "Выбыл · 0%"));
                        }
                        themes.Apply(progressRows);
                    }
                }
                var journal = new ScrollView();
                journal.AddToClassList("wheel-list");
                side.Add(journal);
                foreach (WheelStep step in session.Journal)
                    journal.Add(Text(StepDescription(session, step), "notice", "edge"));
                if (session.Pending != null && session.Pending == review)
                    journal.Add(Text($"Ожидает подтверждения · {session.Candidates[review.Choice].Name}", "gold-text"));
                else if (session.Journal.Count == 0)
                    side.Add(Text("Результаты появятся после первой крутки.", "muted"));
                return side;
            }

            bool twoChances = bracket || elimination;
            var results = Element("table", "edge", "wheel-list");
            var header = elimination ? TableRow("Тайтл", "Выбыть сейчас", "Победить")
                : bracket ? TableRow("Тайтл", "Победа в матче", "Победа в турнире") : TableRow("Тайтл", "Победить");
            header.Insert(0, Text("Цвет", "participant-color"));
            header.AddToClassList("table-head");
            header.AddToClassList("raised");
            List<WheelOption> visible = new();
            var list = new ListView
            {
                fixedItemHeight = 52,
                selectionType = SelectionType.None,
                makeItem = () =>
                {
                    VisualElement row = twoChances ? TableRow("", "", "") : TableRow("", "");
                    row.AddToClassList("participant-row");
                    var identity = Element("participant-identity");
                    identity.Add(row[0]);
                    identity.Add(Text("", "small", "gold-text"));
                    row.Insert(0, identity);
                    for (int i = 1; i < row.childCount; i++)
                        row[i].AddToClassList("probability");
                    var swatch = Element("participant-color");
                    swatch.Add(Element("participant-dot"));
                    row.Insert(0, swatch);
                    themes.Apply(row);
                    return row;
                },
                bindItem = (row, index) =>
                {
                    WheelOption option = visible[index];
                    WheelCandidate candidate = session.Candidates[option.Index];
                    Color color = themes.ParticipantColor(session, option.Index);
                    SectorArt.SetBadge(row[0][0], candidate, color);
                    row[0].tooltip = candidate.Special == SpecialSector.None ? "#" + ColorUtility.ToHtmlStringRGB(color)
                        : candidate.Special == SpecialSector.Joker ? "Джокер" : "Реролл";
                    ((Label)row[1][0]).text = candidate.Name;
                    ((Label)row[1][1]).text = candidate.Adviser ?? "";
                    row[1][1].EnableInClassList("hidden", string.IsNullOrWhiteSpace(candidate.Adviser));
                    row.tooltip = $"{ListExchange.TitleLine(candidate)} · Вес: {WheelWeight.Format((double)option.Weight / session.WeightScale)}";
                    ((Label)row[2]).text = Probability(twoChances ? option.SpinChance : option.WinChance);
                    if (twoChances)
                        ((Label)row[3]).text = Probability(option.WinChance);
                }
            };
            list.AddToClassList("wheel-row-scroll");
            side.Add(Search("Тайтл или советчик", wheelSearch, value =>
            {
                wheelSearch = value;
                UpdateParticipants();
            }));
            side.Add(Rule());
            results.Add(header);
            results.Add(list);
            side.Add(results);
            side.Add(Text($"{session.Remaining} из {session.Candidates.Count} осталось", "wheel-summary", "gold-text", "strong", "center-text"));
            UpdateParticipants();
            return side;

            void UpdateParticipants()
            {
                visible = options.Where(item =>
                    LibraryMatches(ListExchange.TitleLine(session.Candidates[item.Index]), wheelSearch)).OrderByDescending(item => item.Weight).ToList();
                list.itemsSource = visible;
                list.Rebuild();
            }
        }

        private static string Probability(double chance) => chance > 0 && chance < 0.0001 ? "< 0,01 %"
            : $"{(chance * 100).ToString("0.00", CultureInfo.GetCultureInfo("ru-RU"))} %";

        private void SelectWheelTab(int index, bool mobileAction = false)
        {
            if (index == 1 && CurrentSession?.Mode == WheelMode.Tournament)
                SelectCurrentMatch(CurrentSession);
            wheelPanelOpen = compact && (mobileAction || wheelPanelOpen);
            wheelTab = index;
            RenderPage();
        }

        private void ToggleStream()
        {
            SetStream(!streamView);
            Render();
        }

        private void SetStream(bool enabled)
        {
            streamView = enabled;
#if !UNITY_EDITOR
            if (enabled && !compact)
            {
                priorFullscreen = UnityEngine.Screen.fullScreen;
                UnityEngine.Screen.fullScreen = true;
            }
            else if (!enabled && priorFullscreen.HasValue)
            {
                UnityEngine.Screen.fullScreen = priorFullscreen.Value;
                priorFullscreen = null;
            }
#endif
        }

        private bool WheelCanSpin() => !randomBusy && CurrentSession is { Active: true, Pending: null } current &&
            (current.Mode != WheelMode.Elimination || landedOptions == null);

        private async void StartSpin()
        {
            WheelSession session = CurrentSession;
            if (!WheelCanSpin())
                return;
            autoSpin?.Pause();

            randomBusy = true;
            WheelStep step;
            using (var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token))
            {
                randomRequest = request;
                try
                {
                    RenderPage();
                    step = await sessions.Prepare(session.Id, request.Token, lifetime.Token);
                    if (disposed || step == null || !ReferenceEquals(session, CurrentSession))
                        return;
                }
                catch (OperationCanceledException) when (disposed)
                {
                    return;
                }
                catch (Exception exception) when (exception is FormatException or InvalidOperationException or
                    IOException or UnauthorizedAccessException)
                {
                    if (!disposed)
                        Notify("Ошибка крутки", exception.Message);
                    return;
                }
                finally
                {
                    randomRequest = null;
                    randomBusy = false;
                    if (!disposed)
                        RenderPage();
                }
            }

            AnimateSpin(session, step);
        }

        private void AnimateSpin(WheelSession session, WheelStep step)
        {
            landedOptions = null;
            float initial = Mathf.Repeat(rotation, 360f);
            float target = SectorAngle(session.Options(), session.Id, step);
            var motion = new SpinMotion(step.Seconds, new System.Random(Guid.NewGuid().GetHashCode()));
            double travel = motion.Turns * 360.0 + Mathf.Repeat(target - initial, 360f);
            double started = Time.unscaledTimeAsDouble;
            RenderPage();
            spinning = app.schedule.Execute(() =>
            {
                double progress = Math.Min(1, (Time.unscaledTimeAsDouble - started) / step.Seconds);
                rotation = (float)((initial + travel * motion.Distance(progress)) % 360);
                if (currentScreen == Screen.Wheel)
                    wheelGraphic?.SetAngle(rotation);
                if (progress >= 1f)
                    FinishSpin();
            }).Every(16);
        }

        private static float SectorAngle(IReadOnlyList<WheelOption> options, string sessionId, WheelStep step)
        {
            // Derive the same visual offset on skip, resume and repaint without consuming draw words.
            int seed = 17;
            foreach (char c in sessionId) seed = unchecked(seed * 31 + c);
            double fraction = 0.045 + 0.91 * new System.Random(unchecked(seed + step.Number)).NextDouble();
            long offset = 0;
            long total = options.Sum(item => (long)item.Units);
            foreach (WheelOption option in options)
            {
                if (option.Index == step.Choice)
                    return Mathf.Repeat((float)(-(offset + option.Units * fraction) * 360 / total), 360f);
                offset += option.Units;
            }
            return 0f;
        }

        private void FinishSpin()
        {
            WheelSession session = CurrentSession;
            WheelStep step = session?.Pending;
            if (step == null)
                return;
            spinning?.Pause();
            spinning = null;
            review = step;
            if (session.PendingWinner() >= 0) celebrationStart = Time.unscaledTimeAsDouble;
            rotation = SectorAngle(session.Options(), session.Id, step);
            if (currentScreen == Screen.Wheel) RenderPage();
            ScheduleNextSpin();
        }

        private void Reroll()
        {
            var session = CurrentSession;
            if (review == null || session?.Pending != review || randomBusy) return;
            autoSpin?.Pause();
            try
            {
                if (!sessions.Discard(session.Id, review.Number)) return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                RenderPage();
                Notify("Ошибка записи базы", exception.Message);
                return;
            }
            review = null;
            StartSpin();
        }

        private void AcceptSpin()
        {
            WheelSession session = CurrentSession;
            WheelStep step = review;
            if (step == null || session?.Pending != step || randomBusy) return;
            autoSpin?.Pause();
            var sectors = session.Options().ToArray();
            try
            {
                if (!sessions.Complete(session.Id, step.Number))
                    return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                RenderPage();
                Notify("Ошибка записи базы", exception.Message);
                return;
            }
            review = null;
            if (session.WonByReroll)
            {
                _ = LaunchSession(session.Restart(), restart: true);
                return;
            }
            landedOptions = sectors;
            rotation = SectorAngle(sectors, session.Id, step);
            if (session.Mode == WheelMode.Elimination)
            {
                if (currentScreen == Screen.Wheel)
                {
                    RenderPage();
                    AnimateExit(session, sectors, step.Choice);
                    return;
                }
                landedOptions = null;
            }
            else if (session.Active)
            {
                landedOptions = null;
                rotation = 0f;
                wheelSearch = "";
                if (wheelTab == 1) SelectCurrentMatch(session);
            }

            if (currentScreen == Screen.Wheel || currentScreen == Screen.Bracket && bracketOrigin == Screen.Wheel)
                RenderPage();
            ScheduleNextSpin();
        }

        private void AnimateExit(WheelSession session, WheelOption[] before, int choice)
        {
            int removed = Array.FindIndex(before, item => item.Index == choice);
            int[] after = session.Options().Select(item => item.Units).ToArray();
            double start = Time.unscaledTimeAsDouble;
            IVisualElementScheduledItem exit = null;
            exit = app.schedule.Execute(() =>
            {
                if (landedOptions != before || CurrentSession != session)
                {
                    exit.Pause();
                    return;
                }
                float t = (float)(Time.unscaledTimeAsDouble - start - .32) / .56f;
                if (t < 1f)
                {
                    if (t > 0 && currentScreen == Screen.Wheel && wheelGraphic?.panel != null)
                        wheelGraphic.Collapse(removed, after, Mathf.SmoothStep(0, 1, t));
                    return;
                }
                exit.Pause();
                landedOptions = null;

                if (currentScreen == Screen.Wheel) RenderPage();
                ScheduleNextSpin();
            }).Every(16);
        }

        private void ScheduleNextSpin()
        {
            autoSpin?.Pause();
            if (!automatic || CurrentSession == null || (!WheelCanSpin() && review == null))
                return;
            var expected = CurrentSession;
            var decision = review;
            autoSpin = app.schedule.Execute(() =>
            {
                if (!automatic || CurrentSession != expected || review != decision ||
                    currentScreen != Screen.Wheel && !(currentScreen == Screen.Bracket && bracketOrigin == Screen.Wheel))
                    return;
                if (decision != null) AcceptSpin();
                else StartSpin();
            }).StartingIn(decision != null ? 1800 : expected.Mode == WheelMode.Tournament ? 1500 : 600);
        }

        private void InterruptSession(WheelSession session)
        {
            VisualElement dialog = Dialog("Завершить сессию?");
            dialog.Add(Text("Сессия сохранится в истории."));
            dialog.Add(Actions(Button("Отмена", CloseOverlay), Button("Завершить", () =>
            {
                try
                {
                    if (CurrentSession != session || !sessions.Interrupt(session.Id))
                        return;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    RenderPage();
                    Notify("Ошибка записи базы", exception.Message);
                    return;
                }
                automatic = false;
                spinning?.Pause();
                autoSpin?.Pause();
                spinning = autoSpin = null;
                OpenSessionHistory(session);
            }, "primary")));
        }
    }
}
