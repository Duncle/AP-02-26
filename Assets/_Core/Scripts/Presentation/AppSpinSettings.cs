using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AnimeWheel.Domain;
using AnimeWheel.Infrastructure;
using UnityEngine;
using UnityEngine.UIElements;

namespace AnimeWheel.Presentation
{
    internal sealed partial class AnimeWheelUi
    {
        private SpinTimings spinTimings = new();
        private bool useExternalRandom = true;
        private bool randomBusy;
        private bool disposed;
        private CancellationTokenSource randomRequest;
        private readonly CancellationTokenSource lifetime = new();
        private readonly RandomOrgClient randomOrg = new();
        private string quotaStatus;

        private bool UseStages => sessionMode != NormalMode && !uniformDuration;

        private void BuildDuration(VisualElement rules)
        {
            rules.Add(Text("Длительность крутки", "card-title"));
            bool tournament = sessionMode == TournamentMode;
            if (sessionMode != NormalMode)
                rules.Add(Tabs(new[] { "Единая", tournament ? "По стадиям" : "По остатку" },
                    UseStages ? 1 : 0, index =>
                    {
                        uniformDuration = index == 0;
                        RenderPage();
                    }));

            bool thresholds = UseStages && !tournament;
            var header = Row("duration-row");
            header.Add(Text(thresholds ? "Осталось от" : UseStages ? "Стадия" : "Длительность", "muted", "grow", "small"));
            header.Add(Text("От, с", "duration-value", "small", "muted"));
            header.Add(Text("До, с", "duration-value", "small", "muted"));
            if (thresholds)
                header.Add(Element("threshold-action"));
            rules.Add(header);
            if (!UseStages)
            {
                var row = Row("duration-row");
                row.Add(Text("Все крутки", "grow"));
                row.Add(Seconds(minimumSeconds, "Минимум", value => minimumSeconds = value));
                row.Add(Seconds(maximumSeconds, "Максимум", value => maximumSeconds = value));
                rules.Add(row);
                return;
            }

            var stages = tournament ? spinTimings.Tournament : spinTimings.Elimination;
            foreach (TimingRule rule in stages)
            {
                var row = Row("duration-row");
                if (tournament)
                    row.Add(Text(RoundNames[rule.From], "grow"));
                else
                {
                    var from = Number(rule.From, "Минимум оставшихся", value => rule.From = value);
                    from.RemoveFromClassList("duration-value");
                    from.AddToClassList("grow");
                    from.SetEnabled(rule != stages[^1]);
                    row.Add(from);
                }
                row.Add(Number(rule.Min, "Минимум секунд", value => rule.Min = value));
                row.Add(Number(rule.Max, "Максимум секунд", value => rule.Max = value));
                if (!tournament)
                {
                    var remove = Button("", () => { stages.Remove(rule); RenderPage(); }, "flat", "trash", "Удалить порог");
                    remove.AddToClassList("threshold-action");
                    remove.SetEnabled(rule != stages[^1]);
                    row.Add(remove);
                }
                rules.Add(row);
            }
            var actions = Actions(Button("Сбросить", () =>
            {
                if (tournament)
                    spinTimings.Tournament = new SpinTimings().Tournament;
                else
                    spinTimings.Elimination = new SpinTimings().Elimination;
                RenderPage();
            }, "small"));
            if (!tournament)
            {
                var add = Button("Добавить порог", () =>
                {
                    int i = 0;
                    while (i < stages.Count && stages[i].From + 1 >= (i == 0 ? 1001 : stages[i - 1].From))
                        i++;
                    if (i == stages.Count)
                        return;
                    var basis = stages[i];
                    stages.Insert(i, new TimingRule(basis.From + 1, basis.Min, basis.Max));
                    RenderPage();
                }, "small", "add");
                add.SetEnabled(stages.Count < 999);
                actions.Add(add);
            }
            rules.Add(actions);

            static TextField Number(int value, string label, Action<int> set) =>
                Seconds(value.ToString(CultureInfo.InvariantCulture), label, raw => set(int.TryParse(raw, out int n) ? n : 0));

            static TextField Seconds(string value, string label, Action<string> set)
            {
                TextField field = Field(value);
                field.AddToClassList("duration-value");
                field.tooltip = label;
                field.RegisterValueChangedCallback(evt => set(evt.newValue));
                return field;
            }
        }

        private void OpenPresets()
        {
            VisualElement dialog = Dialog("Пресеты крутки");
            TextField name = Field();
            var message = Text("", "error-text");
            dialog.Add(FieldLine("Название", name));
            dialog.Add(message);
            dialog.Add(Button("Сохранить текущие настройки", () =>
            {
                string title = name.value.Trim();
                if (title.Length == 0 || selective && SelectedEntries().Count == 0 || !ReadDuration(out int min, out int max) ||
                    weights.Values.Any(weight => !WheelWeight.Valid(weight)))
                {
                    message.text = "Проверьте название, состав, длительность и веса.";
                    return;
                }
                var preset = new SessionPreset
                {
                    Name = title, Pack = sessionPack, GroupId = database.Data.FindGroup(sessionPack)?.Id,
                    Mode = (WheelMode)Array.IndexOf(Modes, sessionMode), GroupSize = groupSize,
                    MinimumSeconds = min, MaximumSeconds = max, IncludeWatched = includeWatched,
                    SelectedIds = selective ? SelectedEntries().Select(item => item.Id).ToList() : new List<string>(),
                    Automatic = startAutomatic, External = useExternalRandom,
                    UseWeights = useWeights, Timings = EffectiveTimings(),
                    Entries = sessionPack == OwnPack ? DraftCandidates() : new List<WheelCandidate>(),
                    Weights = weights.Select(pair => new CandidateWeight { Id = pair.Key, Value = pair.Value }).ToList()
                };
                int existing = database.Data.Presets.FindIndex(item => LibraryKey(item.Name) == LibraryKey(title));
                if (ChangeData(() =>
                {
                    if (existing < 0)
                        database.Data.Presets.Add(preset);
                    else
                    {
                        preset.Id = database.Data.Presets[existing].Id;
                        database.Data.Presets[existing] = preset;
                    }
                }))
                    OpenPresets();
            }, "primary"));

            foreach (SessionPreset preset in database.Data.Presets)
            {
                var card = Card();
                card.Add(Text(preset.Name, "card-title"));
                card.Add(Text($"{preset.Pack} · {ModeName(preset.Mode)}", "muted"));
                card.Add(Actions(Button("Загрузить", () => ApplyPreset(preset), "gold"), Button("Удалить", () =>
                {
                    var confirmation = Dialog("Удалить пресет?");
                    confirmation.Add(Text(preset.Name));
                    confirmation.Add(Actions(Button("Отмена", OpenPresets), Button("Удалить", () =>
                    {
                        if (ChangeData(() => database.Data.Presets.Remove(preset)))
                            OpenPresets();
                    }, "gold")));
                }, "", "trash")));
                dialog.Add(card);
            }
            themes.Apply(dialog);
        }

        private void ApplyPreset(SessionPreset preset)
        {
            CatalogGroup source = database.Data.Groups.Find(group => group.Id == preset.GroupId);
            PrepareSession(source?.Name ?? preset.Pack, ModeName(preset.Mode));
            groupSize = preset.GroupSize;
            uniformDuration = preset.MinimumSeconds > 0;
            minimumSeconds = uniformDuration ? preset.MinimumSeconds.ToString(CultureInfo.InvariantCulture) : "8";
            maximumSeconds = uniformDuration ? preset.MaximumSeconds.ToString(CultureInfo.InvariantCulture) : "8";
            if (sessionPack != OwnPack && preset.SelectedIds is { Count: > 0 })
            {
                selective = true;
                subset.UnionWith(preset.SelectedIds);
            }
            includeWatched = preset.IncludeWatched;
            startAutomatic = preset.Automatic;
            useExternalRandom = preset.External;
            spinTimings = preset.Timings?.Copy() ?? new SpinTimings();
            if (sessionPack == OwnPack)
                LoadDraft(preset.Entries);
            useWeights = preset.UseWeights;
            foreach (CandidateWeight item in preset.Weights)
                weights[item.Id] = item.Value;
            CloseOverlay();
            RenderPage();
        }

        private void AskRandomSource(WheelSession session)
        {
            if (randomBusy)
                return;
            if (!session.ExternalRequested)
            {
                _ = LaunchSession(session);
                return;
            }
            VisualElement dialog = Dialog("Проверяемая крутка");
            dialog.Add(Text("До старта передайте участникам хеш и попросите предложить код проверки. После крутки отправьте им журнал JSON из истории.", "muted"));
            dialog.Add(Text("Хеш параметров", "card-title"));
            TextField hash = Field(session.ManifestHash);
            hash.isReadOnly = true;
            hash.style.marginBottom = 12;
            dialog.Add(hash);
            TextField friend = Field();
            friend.maxLength = 128;
            dialog.Add(FieldLine("Код проверки (необязательно)", friend));
            var open = Button("Запустить", () =>
            {
                session.FriendCode = friend.value.Trim().Normalize(NormalizationForm.FormC);
                _ = LaunchSession(session);
            }, "primary");
            dialog.Add(Actions(Button("Отмена", CloseOverlay), open));
            themes.Apply(dialog);
        }

        private async Task LaunchSession(WheelSession session, bool restart = false)
        {
            if (randomBusy || disposed)
                return;
            bool continueAutomatically = restart ? automatic : session.Automatic;
            randomBusy = true;
            using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            randomRequest = request;
            try
            {
                if (session.ExternalRequested)
                {
                    VisualElement dialog = Dialog("Подключение к RANDOM.ORG");
                    dialog.Add(Text("Проверяем доступность источника.", "muted"));
                    dialog.Add(Button("Продолжить локально", request.Cancel, "gold"));
                }
                await sessions.Start(session, themes.SectorPalette(), request.Token, lifetime.Token);
                if (disposed)
                    return;
                OpenWheel(session);
                automatic = continueAutomatically;
            }
            catch (OperationCanceledException) when (disposed) { }
            catch (Exception exception) when (exception is ArgumentException or FormatException or InvalidOperationException or
                IOException or UnauthorizedAccessException)
            {
                if (!disposed)
                    Notify("Ошибка запуска", exception.Message);
            }
            finally
            {
                randomRequest = null;
                randomBusy = false;
                if (!disposed && currentScreen == Screen.Wheel)
                    RenderPage();
            }
            if (restart && !disposed && CurrentSession == session && currentScreen == Screen.Wheel)
                StartSpin();
        }

        private static string RandomSourceLabel(WheelSession session) =>
            session.ExternalCursor > 0
                ? (string.IsNullOrEmpty(session.RandomFailure) ? "RANDOM.ORG" : "Смешанный источник")
                : session.ExternalRequested && string.IsNullOrEmpty(session.RandomFailure)
                    ? "RANDOM.ORG · ожидание чисел" : "Локальный источник";

        private void AddRandomStatus(VisualElement content)
        {
            var status = Text(quotaStatus ?? "Доступность будет проверена перед запуском.", "small", "muted");
            var check = Button("Проверить RANDOM.ORG", null, "gold");
            check.clicked += async () =>
            {
                check.SetEnabled(false);
                status.text = "Проверяем RANDOM.ORG…";
                try
                {
                    await randomOrg.CheckQuota(lifetime.Token);
                    quotaStatus = "RANDOM.ORG доступен.";
                }
                catch (IOException)
                {
                    quotaStatus = "RANDOM.ORG недоступен. Будет использован локальный генератор.";
                }
                catch (OperationCanceledException) { }
                finally
                {
                    if (!disposed)
                    {
                        status.text = quotaStatus;
                        check.SetEnabled(true);
                    }
                }
            };
            content.Add(status);
            content.Add(check);
        }

        private void OpenAuditImport()
        {
            VisualElement dialog = Dialog("Проверить журнал JSON");
            AddListImport<WheelSession>(dialog, (text, csv) =>
            {
                if (csv)
                    throw new FormatException("Журнал крутки загружается из JSON.");
                var session = JsonUtility.FromJson<WheelSession>(text.Trim().TrimStart('\ufeff'));
                if (session == null || string.IsNullOrWhiteSpace(session.Id) ||
                    session.Candidates == null || session.Candidates.Count == 0)
                    throw new FormatException("В файле отсутствует журнал крутки.");
                return session;
            }, session => $"{session.Pack} · {session.Candidates.Count} участников",
                session =>
                {
                    VisualElement results = Dialog("Проверка крутки");
                    BuildAuditControls(results, session);
                    themes.Apply(results);
                }, true);
        }

        private void BuildAuditControls(VisualElement target, WheelSession session)
        {
            var results = Card("library-checks");
            bool manifest = WheelAudit.ManifestMatches(session);
            bool replay = WheelAudit.Replays(session);
            AddHistoryCheck(results, string.IsNullOrEmpty(session.ManifestHash) ? "Манифест отсутствует в старом журнале"
                : manifest ? "Хэш параметров совпадает" : "Хэш параметров изменился", manifest);
            AddHistoryCheck(results, replay ? "Исходы воспроизведены по журналу" : "Журнал и результат расходятся", replay);
            if (!string.IsNullOrEmpty(session.ManifestHash))
            {
                results.Add(Text("Хеш из журнала", "strong"));
                TextField savedHash = Field(session.ManifestHash);
                savedHash.isReadOnly = true;
                results.Add(savedHash);
                var expected = Field();
                expected.textEdition.placeholder = "Вставьте хеш, полученный до старта";
                results.Add(expected);
                var comparison = Text("", "small");
                results.Add(comparison);
                expected.RegisterValueChangedCallback(evt =>
                {
                    string value = evt.newValue.Trim();
                    bool matches = manifest && string.Equals(value, session.ManifestHash, StringComparison.OrdinalIgnoreCase);
                    comparison.text = value.Length == 0 ? "" : matches ? "Исходный хеш совпал" : "Исходный хеш не совпал";
                    comparison.style.color = themes[matches ? AppThemes.Role.Gold : AppThemes.Role.Error];
                });
                var code = Text("Код проверки · " + (string.IsNullOrEmpty(session.FriendCode) ? "не указан" : session.FriendCode));
                code.enableRichText = false;
                results.Add(code);
            }
            bool hasExternal = replay && WheelAudit.ExternalEvents(session).Any();
            bool local = session.Journal.Any(step => step.Seconds != 0 && step.ExternalOffset < 0) ||
                session.DrawWords is { Count: > 0 } && session.DrawExternalOffset < 0;
            if (local)
                results.Add(Text("Есть локальные числа. Независимо подтвердить их источник нельзя.", "gold-text"));
            Label status = Text(hasExternal ? "Внешние числа ожидают сверки" : "Внешних чисел для сверки нет", "notice", "edge");
            results.Add(status);
            var compare = Button("Сверить с RANDOM.ORG", null, "primary");
            if (hasExternal && manifest)
            {
                compare.clicked += async () =>
                {
                    compare.SetEnabled(false);
                    status.text = "Сверяем внешние числа…";
                    try
                    {
                        status.text = await randomOrg.Verify(session, lifetime.Token)
                            ? "Внешние числа совпадают" : "Внешние числа расходятся";
                    }
                    catch (IOException)
                    {
                        status.text = "Ожидает сверки. Повторите после восстановления связи.";
                    }
                    catch (OperationCanceledException) { }
                    finally
                    {
                        compare.SetEnabled(true);
                    }
                };
                target.Add(results);
                target.Add(compare);
                target.Add(Button("Показать ссылки на блоки", () =>
                {
                    var indices = new SortedSet<int>();
                    foreach (var item in WheelAudit.ExternalEvents(session))
                    {
                        int end = (item.offset + item.words.Count - 1) / RandomOrgClient.BlockSize;
                        for (int index = item.offset / RandomOrgClient.BlockSize; index <= end; index++)
                            indices.Add(index);
                    }
                    string links = string.Join("\n", indices.Select(index => RandomOrgClient.BlockUrl(WheelAudit.BatchId(session, index))));
                    ShowDatabaseJson("Блоки RANDOM.ORG", links);
                }, "", "journal"));
            }
            else
                target.Add(results);
            target.Add(Actions(Button("Экспорт проверки", () => ExportList(JsonUtility.ToJson(session, true), false), "gold", "download")));
        }
    }
}
