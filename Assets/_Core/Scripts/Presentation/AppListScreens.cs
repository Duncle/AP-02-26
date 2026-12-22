using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AnimeWheel.Application;
using AnimeWheel.Domain;
using AnimeWheel.Infrastructure;
using UnityEngine;
using UnityEngine.UIElements;

namespace AnimeWheel.Presentation
{
    internal sealed partial class AnimeWheelUi
    {
        private List<WheelCandidate> importedDraft;
        private string DefaultGroupName => database.Data.FindGroup(catalogPack)?.Name ?? "Мой список";

        private IEnumerable<string> TitleGroupNames(CatalogTitle title)
        {
            if (!catalogTitles.Contains(title) && sampleTitles.Contains(title))
                return new[] { "Аниме" };
            return database.Data.GroupsFor(title).Select(group => group.Name);
        }

        private bool TitleInGroup(CatalogTitle title, string name) =>
            name == NoCatalogPack ? !TitleGroupNames(title).Any()
                : TitleGroupNames(title).Any(group => LibraryKey(group) == LibraryKey(name));

        private static bool ReservedGroupName(string name) =>
            LibraryKey(name) == LibraryKey(OwnPack) || LibraryKey(name) == LibraryKey(AllCatalogPacks) ||
            LibraryKey(name) == LibraryKey(NoCatalogPack);

        private bool GroupNameAvailable(string name, CatalogGroup existing)
        {
            return !string.IsNullOrWhiteSpace(name) && !name.Contains(",") && !ReservedGroupName(name)
                && database.Data.Groups.All(group => group == existing || LibraryKey(group.Name) != LibraryKey(name))
                && database.Data.Packs.All(pack => LibraryKey(pack.Name) != LibraryKey(name));
        }

        private void SetTitleGroups(CatalogTitle title, IEnumerable<string> names)
        {
            var selected = names.Select(LibraryKey).ToHashSet();
            foreach (CatalogGroup group in database.Data.Groups)
            {
                if (!selected.Contains(LibraryKey(group.Name)))
                {
                    group.TitleIds.Remove(title.Id);
                    group.SetWeight(title.Id, 1);
                }
            }
            foreach (string name in names)
                database.Data.AddToGroup(title, name);
        }

        private void OpenGroups()
        {
            VisualElement dialog = Dialog("Группы тайтлов");
            dialog.Add(Actions(Button("Новая группа", () => OpenGroupEditor(null), "primary", "add")));
            if (database.Data.Groups.Count == 0)
                dialog.Add(Text("Создайте группу и выберите тайтлы из каталога.", "muted"));
            foreach (CatalogGroup group in database.Data.Groups)
            {
                var card = Card();
                int frozen = catalogTitles.Count(title => title.Frozen && group.TitleIds.Contains(title.Id));
                card.Add(Text(group.Name, "card-title"));
                card.Add(Text($"{group.TitleIds.Count} тайтлов · заморожено {frozen}", "muted", "small"));
                card.Add(Actions(Button("Показать", () =>
                {
                    catalogPack = group.Name;
                    catalogQuery = "";
                    catalogFilter = CatalogFilters[0];
                    CloseOverlay();
                    RenderPage();
                }, "gold"), Button("Изменить", () => OpenGroupEditor(group))));
                dialog.Add(card);
            }
            themes.Apply(dialog);
        }

        private void OpenGroupEditor(CatalogGroup group)
        {
            VisualElement dialog = Dialog(group == null ? "Новая группа" : "Изменить группу");
            TextField name = Field(group?.Name ?? "");
            dialog.Add(FieldLine("Название", name));
            var selected = new List<string>(group?.TitleIds ?? Enumerable.Empty<string>());
            Label count = Text($"Выбрано тайтлов: {selected.Count}", "muted");
            Label error = Text("", "error-text");
            List<CatalogTitle> visible = catalogTitles.OrderByDescending(CatalogWeight).ToList();
            var list = new ListView
            {
                fixedItemHeight = 32,
                selectionType = SelectionType.None,
                itemsSource = visible,
                makeItem = () =>
                {
                    var toggle = new Toggle();
                    toggle.AddToClassList("group-choice");
                    toggle.RegisterValueChangedCallback(evt =>
                    {
                        if (!(toggle.userData is string id))
                            return;
                        if (evt.newValue)
                        {
                            if (!selected.Contains(id))
                                selected.Add(id);
                        }
                        else
                            selected.Remove(id);
                        count.text = $"Выбрано тайтлов: {selected.Count}";
                    });
                    themes.Apply(toggle);
                    return toggle;
                },
                bindItem = (row, index) =>
                {
                    var toggle = (Toggle)row;
                    CatalogTitle title = visible[index];
                    toggle.text = title.Frozen ? $"{title.Name} · Заморожен" : title.Name;
                    toggle.userData = title.Id;
                    toggle.SetValueWithoutNotify(selected.Contains(title.Id));
                }
            };
            list.style.height = Mathf.Clamp(visible.Count * 32, 32, 300);
            dialog.Add(Search("Поиск по тайтлам", "", query =>
            {
                visible = catalogTitles.Where(title => LibraryMatches(title.Name, query)).OrderByDescending(CatalogWeight).ToList();
                list.itemsSource = visible;
                list.Rebuild();
            }));
            dialog.Add(count);
            dialog.Add(list);
            dialog.Add(error);
            dialog.Add(Actions(Button("К группам", OpenGroups), Button("Сохранить группу", () =>
            {
                string value = name.value.Trim();
                if (!GroupNameAvailable(value, group))
                {
                    error.text = "Введите уникальное название группы без запятых.";
                    return;
                }
                string previous = group?.Name;
                if (!ChangeData(() =>
                {
                    CatalogGroup entry = group ?? database.Data.AddGroup(value);
                    entry.Name = value;
                    var additions = selected.Except(entry.TitleIds).ToHashSet();
                    entry.SetMembers(selected);
                    foreach (var title in catalogTitles.Where(t => additions.Contains(t.Id)))
                        entry.SetWeight(title.Id, title.Weight);
                        if (previous != null)
                            RenamePresetSource(previous, value);
                }))
                    return;
                if (previous != null && previous == sessionPack)
                    sessionPack = value;
                if (previous != null && previous == catalogPack)
                    catalogPack = value;
                RenderPage();
                OpenGroups();
            }, "primary")));
            if (group != null)
            {
                var members = catalogTitles.Where(title => group.TitleIds.Contains(title.Id)).ToList();
                var freeze = Button("Заморозить группу", () => ConfirmGroupFreeze(group, true));
                freeze.SetEnabled(members.Any(title => !title.Frozen));
                var thaw = Button("Разморозить группу", () => ConfirmGroupFreeze(group, false));
                thaw.SetEnabled(members.Any(title => title.Frozen));
                dialog.Add(Actions(freeze, thaw, Button("Удалить группу", () => DeleteGroup(group), "", "trash")));
            }
            themes.Apply(dialog);
        }

        private void ConfirmGroupFreeze(CatalogGroup group, bool freeze)
        {
            string action = freeze ? "Заморозить группу" : "Разморозить группу";
            VisualElement dialog = Dialog(action + "?");
            dialog.Add(Text($"{group.Name} · {group.TitleIds.Count} тайтлов", "strong"));
            dialog.Add(Text("Статус изменится у тайтлов во всех группах и будет учтён в новых сессиях.", "muted"));
            dialog.Add(Actions(Button("Отмена", () => OpenGroupEditor(group)), Button(action, () =>
            {
                if (!ChangeData(() =>
                {
                    var ids = group.TitleIds.ToHashSet();
                    foreach (CatalogTitle title in catalogTitles.Where(title => ids.Contains(title.Id)))
                        title.Frozen = freeze;
                }))
                    return;
                RenderPage();
                OpenGroupEditor(group);
            }, "primary")));
            themes.Apply(dialog);
        }

        private void DeleteGroup(CatalogGroup group)
        {
            VisualElement dialog = Dialog("Удалить группу?");
            dialog.Add(Text($"{group.Name} · тайтлы сохранятся в каталоге."));
            dialog.Add(Actions(Button("Отмена", () => OpenGroupEditor(group)), Button("Удалить группу", () =>
            {
                if (!ChangeData(() => database.Data.Groups.Remove(group)))
                    return;
                RenderPage();
                OpenGroups();
            }, "gold")));
            themes.Apply(dialog);
        }

        private void OpenCatalogTransfer()
        {
            VisualElement dialog = Dialog("Импорт и экспорт каталога");
            CatalogGroup group = database.Data.FindGroup(catalogPack);
            var snapshot = new AnimeData();
            if (group == null)
            {
                snapshot.AdviserNames = database.Data.AdviserNames;
                snapshot.Titles = catalogTitles;
                snapshot.Packs = database.Data.Packs;
                snapshot.Groups = database.Data.Groups;
            }
            else
            {
                var byId = catalogTitles.ToDictionary(title => title.Id);
                snapshot.Titles = group.TitleIds.Select(id => byId[id]).ToList();
                snapshot.Groups.Add(group);
            }
            dialog.Add(Text(group == null ? "Весь каталог" : $"Группа «{group.Name}»", "card-title"));
            dialog.Add(Actions(
                Button("Экспорт JSON", () => ExportList(ListExchange.WriteCatalog(snapshot, false), false), "gold", "download"),
                Button("Экспорт CSV", () => ExportList(ListExchange.WriteCatalog(snapshot, true), true), "gold", "download"),
                Button("Резервная копия", OpenBackup, "")));
            var destination = new List<string> { DefaultGroupName };
            Action refresh = null;
            dialog.Add(AssignmentPicker("Группа для списка", destination, () => refresh?.Invoke(), groups: true, single: true));
            AddListImport(dialog, (text, csv) => ListExchange.ReadCatalog(text, csv, destination[0]),
                SummarizeCatalog, incoming =>
            {
                if (!ChangeData(() => MergeCatalog(incoming)))
                    return;
                CloseOverlay();
                RenderPage();
            }, readText: text => ListExchange.CatalogFromTitles(ListExchange.ReadPlainTitles(text), destination[0]),
                onReady: callback => refresh = callback);
        }

        private string SummarizeCatalog(AnimeData incoming)
        {
            if (incoming.Titles.Count + incoming.Groups.Count + incoming.Packs.Count == 0)
                throw new FormatException("Список пуст.");
            foreach (CatalogGroup group in incoming.Groups)
            {
                if (string.IsNullOrWhiteSpace(group.Name) || ReservedGroupName(group.Name) || group.Name.Contains(",") ||
                    database.Data.Packs.Any(pack => LibraryKey(pack.Name) == LibraryKey(group.Name)))
                    throw new FormatException($"Название «{group.Name}» уже занято или зарезервировано.");
            }
            foreach (TextPack pack in incoming.Packs)
            {
                if (ReservedGroupName(pack.Name) || database.Data.FindGroup(pack.Name) != null)
                    throw new FormatException($"Название «{pack.Name}» уже используется группой или зарезервировано.");
            }
            int matches = incoming.Titles.Count(title => FindCatalogMatch(title) != null);
            return $"Тайтлов {incoming.Titles.Count} · совпадений {matches} · групп {incoming.Groups.Count} · паков {incoming.Packs.Count}";
        }

        private CatalogTitle FindCatalogMatch(CatalogTitle title) =>
            catalogTitles.Find(item => item.Id == title.Id) ??
            catalogTitles.Find(item => CardKey(item) == CardKey(title));

        private void MergeCatalog(AnimeData incoming)
        {
            database.Data.RememberAdvisers(incoming.AdviserNames);
            var ids = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (CatalogTitle title in incoming.Titles)
            {
                CatalogTitle existing = FindCatalogMatch(title);
                if (existing == null)
                {
                    catalogTitles.Add(title);
                    ids.Add(title.Id, title.Id);
                }
                else
                {
                    existing.Frozen |= title.Frozen;
                    if (title.Special != SpecialSector.None) existing.Special = title.Special;
                    existing.Reddit = existing.Special == SpecialSector.None && (existing.Reddit || title.Reddit);
                    if (title.ManualWin)
                    {
                        existing.ManualWin = true;
                        if (string.IsNullOrEmpty(existing.ManualWinDate))
                            existing.ManualWinDate = title.ManualWinDate;
                    }
                    existing.Advisers = MergeLibraryAdvisers(existing.Advisers, title.Advisers);
                    ids.Add(title.Id, existing.Id);
                }
            }
            foreach (CatalogGroup source in incoming.Groups)
            {
                CatalogGroup target = database.Data.Groups.Find(group => group.Id == source.Id) ??
                    database.Data.FindGroup(source.Name);
                if (target == null)
                {
                    target = new CatalogGroup { Id = source.Id, Name = source.Name };
                    database.Data.Groups.Add(target);
                }
                var members = target.TitleIds.ToHashSet();
                foreach (string sourceId in source.TitleIds)
                {
                    string id = ids[sourceId];
                    if (members.Add(id))
                    {
                        target.TitleIds.Add(id);
                        target.SetWeight(id, source.WeightOf(sourceId));
                    }
                }
            }
            foreach (TextPack pack in incoming.Packs)
            {
                if (!database.Data.Packs.Any(item => LibraryKey(item.Name) == LibraryKey(pack.Name)))
                    database.Data.Packs.Add(pack);
            }
            catalogFilter = CatalogFilters[0];
            catalogPack = AllCatalogPacks;
            catalogQuery = "";
        }

        private void OpenWheelTransfer(bool session)
        {
            VisualElement dialog = Dialog("Импортировать файл");
            dialog.Add(Text("TXT, CSV или JSON", "muted"));
            AddListImport(dialog, ListExchange.ReadParticipants, incoming =>
                $"Участников {incoming.Count} · с изменённым весом: {incoming.Count(item => item.Weight != 1)}\n" +
                string.Join("\n", incoming.Take(5).Select(item => $"{ListExchange.TitleLine(item)} · {item.Weight}")), incoming =>
            {
                LoadDraft(incoming);
                if (session)
                {
                    sessionPack = OwnPack;
                    ClearSubset();
                }
                CloseOverlay();
                RenderPage();
            }, readText: ListExchange.ReadPlainTitles);
        }

        private void LoadDraft(List<WheelCandidate> entries)
        {
            Draft = string.Join("\n", entries.Select(ListExchange.TitleLine));
            importedDraft = entries;
            useWeights = entries.Any(item => item.Weight != 1);
            weights.Clear();
        }

        private void AddListImport<T>(VisualElement dialog, Func<string, bool, T> read,
            Func<T, string> summarize, Action<T> apply, bool jsonOnly = false,
            Func<string, T> readText = null, Action<Action> onReady = null) where T : class
        {
            const string json = "JSON";
            const string csv = "CSV";
            const string txt = "TXT";
            string[] formats = jsonOnly ? new[] { json } : readText == null ? new[] { json, csv } : new[] { json, csv, txt };
            ChoiceField format = Dropdown(json, formats, _ => { });
            TextField input = Field("", true);
            input.textEdition.placeholder = "Вставьте содержимое файла";
            Label preview = Text("", "notice", "edge");
            T parsed = null;
            Button confirm = Button("Применить импорт", () =>
            {
                if (parsed != null)
                    apply(parsed);
            }, "primary");
            confirm.SetEnabled(false);
            dialog.Add(Rule());
            dialog.Add(FieldLine("Формат", format));
            if (files.IsAvailable)
                dialog.Add(Actions(Button("Открыть файл", async () =>
                {
                    try
                    {
                        ImportedTextFile file = await files.Pick(jsonOnly: jsonOnly);
                        if (file == null || dialog.panel == null)
                            return;
                        string extension = Path.GetExtension(file.Name);
                        format.SetValueWithoutNotify(jsonOnly || extension.Equals(".json", StringComparison.OrdinalIgnoreCase)
                            ? json : readText != null && extension.Equals(".txt", StringComparison.OrdinalIgnoreCase) ? txt : csv);
                        input.SetValueWithoutNotify(file.Text);
                        Refresh();
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DecoderFallbackException)
                    {
                        if (dialog.panel == null)
                            return;
                        parsed = null;
                        confirm.SetEnabled(false);
                        preview.text = "Не удалось прочитать файл UTF-8.";
                        preview.RemoveFromClassList("hidden");
                        preview.AddToClassList("error-text");
                        themes.Apply(preview);
                    }
                }, "gold", "upload")));
            dialog.Add(input);
            dialog.Add(preview);
            dialog.Add(Actions(Button("Отмена", CloseOverlay), confirm));
            input.RegisterValueChangedCallback(_ => Refresh());
            format.Changed += _ => Refresh();
            onReady?.Invoke(Refresh);
            themes.Apply(dialog);
            Refresh();

            void Refresh()
            {
                parsed = null;
                preview.RemoveFromClassList("error-text");
                preview.text = "";
                if (!string.IsNullOrWhiteSpace(input.value))
                {
                    try
                    {
                        T data = format.value == txt ? readText(input.value) : read(input.value, format.value == csv);
                        preview.text = summarize(data);
                        parsed = data;
                    }
                    catch (Exception exception) when (exception is FormatException or ArgumentException or IOException)
                    {
                        preview.text = exception is ArgumentException ? "Проверьте синтаксис JSON." : exception.Message;
                        preview.AddToClassList("error-text");
                    }
                }
                preview.EnableInClassList("hidden", preview.text.Length == 0);
                confirm.SetEnabled(parsed != null);
                themes.Apply(preview);
            }
        }

        private void ExportList(string content, bool csv)
        {
            string extension = csv ? "csv" : "json";
            VisualElement dialog = Dialog($"Экспорт {extension.ToUpperInvariant()}");
            TextField field = Field(content, true);
            field.isReadOnly = true;
            dialog.Add(field);
            Label status = Text("", "muted");
            var copy = Button("Копировать", () =>
            {
                GUIUtility.systemCopyBuffer = content;
                status.text = "Скопировано";
            }, "gold");
            var actions = files.IsAvailable
                ? Actions(copy, Button("Сохранить файл", () =>
                {
                    try
                    {
                        if (!files.Save($"anime-list.{extension}", content, csv))
                            return;
                        status.text = "Файл передан на сохранение.";
                        status.RemoveFromClassList("error-text");
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                        status.text = "Не удалось сохранить файл.";
                        status.AddToClassList("error-text");
                    }
                    themes.Apply(status);
                }, "primary", "download"))
                : Actions(copy);
            dialog.Add(actions);
            dialog.Add(status);
            themes.Apply(dialog);
        }
    }
}
