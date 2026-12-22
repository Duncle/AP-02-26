using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AnimeWheel.Application;
using AnimeWheel.Domain;
using AnimeWheel.Infrastructure;
using UnityEngine;
using UnityEngine.UIElements;

namespace AnimeWheel.Presentation
{
    internal sealed partial class AnimeWheelUi
    {
        private Button PackMenu(string pack)
        {
            return ActionsMenu($"Действия с паком «{pack}»",
                FindTextPack(pack) == null
                    ? new[] { "Изменить состав", "Переименовать", "Удалить" }
                    : new[] { "Изменить состав", "В каталог", "Переименовать", "Удалить" }, action =>
                {
                    switch (action)
                    {
                        case "Изменить состав": EditPack(pack); break;
                        case "Переименовать": RenamePack(pack); break;
                        case "Удалить": DeletePack(pack); break;
                        case "В каталог": MoveToCatalog(FindTextPack(pack)); break;
                    }
                });
        }

        private void MoveToCatalog(TextPack pack)
        {
            if (RepeatedTitles(pack.Entries))
            {
                Notify("Повторяющиеся названия", "Сначала уберите повторы через «Изменить состав».");
                return;
            }
            var dialog = Dialog("Перенести пак в каталог?");
            dialog.Add(Text("Веса сохранятся. Пак станет группой каталога. К нему будут применяться фильтры заморозки и прошлых побед.", "muted"));
            dialog.Add(Actions(Button("Отмена", CloseOverlay), Button("Перенести", () =>
            {
                if (!ChangeData(() =>
                {
                    database.Data.Packs.Remove(pack);
                    StorePack(pack.Name, pack.Entries);
                })) return;
                if (sessionPack == pack.Name)
                    PrepareSession(sessionPack, sessionMode);
                CloseOverlay();
                RenderPage();
            }, "primary")));
        }

        private void RenamePresetSource(string previous, string current)
        {
            foreach (var preset in database.Data.Presets)
                if (LibraryKey(preset.Pack) == LibraryKey(previous))
                    preset.Pack = current;
        }

        private void RenamePack(string pack)
        {
            var dialog = Dialog("Переименовать пак");
            var name = Field(pack);
            dialog.Add(FieldLine("Название", name));
            var error = Text("", "error-text");
            dialog.Add(error);
            dialog.Add(Actions(Button("Отмена", CloseOverlay), Button("Сохранить", () =>
            {
                string value = name.value.Trim();
                if (value.Length == 0 || value.Contains(",") || ReservedGroupName(value) ||
                    PackNames().Any(p => p != pack && LibraryKey(p) == LibraryKey(value)))
                {
                    error.text = "Введите свободное название без запятой.";
                    return;
                }
                if (!ChangeData(() =>
                {
                    var text = FindTextPack(pack);
                    if (text != null)
                        text.Name = value;
                    else
                        database.Data.FindGroup(pack).Name = value;
                    RenamePresetSource(pack, value);
                }))
                    return;
                if (sessionPack == pack)
                    sessionPack = value;
                if (catalogPack == pack)
                    catalogPack = value;
                CloseOverlay();
                RenderPage();
            }, "primary")));
        }

        private void DeletePack(string pack)
        {
            CatalogGroup group = database.Data.FindGroup(pack);
            var text = FindTextPack(pack);
            var dialog = Dialog("Удалить пак?");
            var title = Text(pack, "card-title");
            title.enableRichText = false;
            dialog.Add(title);
            dialog.Add(Text(group == null
                ? "Список будет удалён. История и текущая сессия сохранятся."
                : "Тайтлы останутся в каталоге. История и текущая сессия сохранятся.", "muted"));
            dialog.Add(Actions(Button("Отмена", CloseOverlay), Button("Удалить пак", () =>
            {
                if (!ChangeData(() =>
                {
                    if (group != null)
                        database.Data.Groups.Remove(group);
                    else
                        database.Data.Packs.Remove(text);
                }))
                    return;
                if (sessionPack == pack)
                    PrepareSession(OwnPack, sessionMode);
                if (catalogPack == pack)
                    catalogPack = AllCatalogPacks;
                CloseOverlay();
                RenderPage();
            }, "gold", "trash")));
        }

        private void EditPack(string pack)
        {
            var textPack = FindTextPack(pack);
            var group = database.Data.FindGroup(pack);
            // Both types are edited on detached copies. A cancelled import cannot mutate the catalog.
            var entries = ReadPack(pack);
            var catalog = catalogTitles.GroupBy(item => CardKey(item)).ToDictionary(g => g.Key, g => g.First());
            var filtered = new List<WheelCandidate>();
            var available = new List<CatalogTitle>();
            string query = "", catalogQueryText = "";
            var dialog = Dialog("Изменить состав");
            var frame = dialog.parent;
            frame.AddToClassList("participant-dialog");
            var title = Text(pack, "strong", "gold-text");
            title.enableRichText = false;
            dialog.Add(title);
            var columns = Element("participant-columns");
            var members = Element("participant-source");
            var sources = Element("participant-selection");
            columns.Add(members);
            columns.Add(sources);
            dialog.Add(columns);

            var empty = Text("", "muted", "small");
            var none = Text("Нет доступных тайтлов.", "muted", "small");
            var total = Text("", "card-title");
            var error = Text("", "small", "error-text");
            var notice = Text("", "small", "muted");
            var input = Field("", true);
            input.AddToClassList("pack-input");
            input.textEdition.placeholder = "Название";
            var list = new ListView { fixedItemHeight = 52, selectionType = SelectionType.None, itemsSource = filtered };
            var additions = new ListView { fixedItemHeight = 42, selectionType = SelectionType.None, itemsSource = available };
            foreach (var view in new[] { list, additions })
            {
                view.AddToClassList("picker-list");
                view.AddToClassList("pack-items");
                view.style.height = Mathf.Clamp(app.layout.height - 390, 180, 364);
            }

            members.Add(total);
            members.Add(Search("Название или советчик", "", value => { query = value; Refresh(); }));
            var header = Row("pack-row");
            header.Add(Text("Участник", "grow", "small", "muted"));
            header.Add(Text("Вес", "pack-weight", "small", "muted"));
            header.Add(Element("pack-remove"));
            members.Add(header);
            members.Add(list);
            members.Add(empty);

            list.makeItem = () =>
            {
                var row = Row("pack-row", "edge");
                var names = Element("participant-identity");
                names.Add(Text("", "strong"));
                names.Add(Text("", "small", "muted"));
                row.Add(names);
                var weight = Field();
                weight.AddToClassList("pack-weight");
                weight.tooltip = WheelWeight.Hint;
                weight.RegisterValueChangedCallback(evt =>
                {
                    if (row.userData is not WheelCandidate entry)
                        return;
                    entry.Weight = WheelWeight.TryParse(evt.newValue, out double n) ? n : 0;
                    ValidateWeight(weight, entry);
                });
                weight.RegisterCallback<FocusOutEvent>(_ =>
                {
                    if (row.userData is WheelCandidate item && WheelWeight.Valid(item.Weight))
                        list.schedule.Execute(RankMembers);
                });
                row.Add(weight);
                var remove = Button("", () =>
                {
                    entries.Remove((WheelCandidate)row.userData);
                    Refresh();
                }, "flat", "close", "Убрать из пака");
                remove.AddToClassList("pack-remove");
                row.Add(remove);
                themes.Apply(row);
                return row;
            };
            list.bindItem = (row, index) =>
            {
                var entry = filtered[index];
                row.userData = entry;
                row.tooltip = ListExchange.TitleLine(entry);
                var name = (Label)row[0][0];
                var adviser = (Label)row[0][1];
                name.enableRichText = adviser.enableRichText = false;
                name.text = entry.Name;
                adviser.text = entry.Adviser ?? "";
                adviser.EnableInClassList("hidden", string.IsNullOrEmpty(entry.Adviser));
                var weight = (TextField)row[1];
                weight.SetValueWithoutNotify(WheelWeight.Format(entry.Weight));
                ValidateWeight(weight, entry);
            };

            var manual = Element();
            var library = Element("hidden");
            sources.Add(Text("Добавить", "card-title"));
            var sourceTabs = Element();
            sources.Add(sourceTabs);
            ShowSource(0);
            void ShowSource(int index)
            {
                sourceTabs.Clear();
                sourceTabs.Add(Tabs(new[] { "Список", "Каталог" }, index, ShowSource));
                manual.EnableInClassList("hidden", index != 0);
                library.EnableInClassList("hidden", index != 1);
                themes.Apply(sourceTabs);
            }
            sources.Add(manual);
            sources.Add(library);
            var advisers = new List<string>();
            var sector = SectorPicker();
            manual.Add(AssignmentPicker("Советчики", advisers, draft: entries));
            manual.Add(FieldLine("Сектор", sector));
            manual.Add(Text("По одному названию на строку. Советчики применятся ко всем добавленным позициям.", "muted", "small"));
            manual.Add(input);
            var add = Button("Добавить", () =>
            {
                try
                {
                    var additionsFromText = ListExchange.ReadPlainTitles(input.value);
                    foreach (var item in additionsFromText)
                    {
                        if (!string.IsNullOrWhiteSpace(item.Adviser))
                            throw new FormatException("Выберите советчика в списке над полем названий.");
                        item.Adviser = string.Join(", ", advisers);
                        item.Special = SelectedSector(sector);
                        item.Reddit = sector.value == SectorTypes[1];
                    }
                    Append(additionsFromText);
                    input.value = "";
                }
                catch (FormatException exception) { error.text = exception.Message; }
            }, "gold", "add");
            var actions = Actions(add);
            if (files.IsAvailable)
            {
                add.AddToClassList("space-after");
                actions.Add(Button("Импортировать файл", Import, "gold", "upload"));
            }
            manual.Add(actions);
            manual.Add(Text("TXT, CSV или JSON. Вес можно изменить в составе пака.", "muted", "small"));
            if (group != null)
                manual.Add(Text("Новые тайтлы попадут в каталог при сохранении. Для совпадений сохранится карточка из каталога.", "muted", "small"));
            library.Add(Search("Название или советчик", "", value => { catalogQueryText = value; Refresh(); }));
            library.Add(additions);
            library.Add(none);
            additions.makeItem = () =>
            {
                Button button = null;
                button = Button(" ", () =>
                {
                    var candidate = Candidate((CatalogTitle)button.userData);
                    if (textPack != null)
                        candidate.Id = Guid.NewGuid().ToString("N");
                    Append(new List<WheelCandidate> { candidate });
                }, "small", "add");
                button.AddToClassList("picker-item");
                button.Q<Label>().enableRichText = false;
                themes.Apply(button);
                return button;
            };
            additions.bindItem = (button, index) =>
            {
                var item = available[index];
                button.userData = item;
                button.Q<Label>().text = ListExchange.TitleLine(Candidate(item));
                button.tooltip = item.Name;
            };

            frame.Add(notice);
            frame.Add(error);
            var footer = Actions(Button("Отмена", CloseOverlay), Button("Сохранить изменения", Save, "primary"));
            footer.AddToClassList("picker-footer");
            frame.Add(footer);
            Refresh();

            void ValidateWeight(TextField field, WheelCandidate entry)
            {
                field.EnableInClassList("error-edge", !WheelWeight.Valid(entry.Weight));
                field.AddToClassList("edge");
                themes.Apply(field);
            }

            void RankMembers()
            {
                filtered.Clear();
                filtered.AddRange(entries.Where(item => LibraryMatches(item.Name, query) ||
                    LibraryMatches(item.Adviser, query)).OrderByDescending(item => item.Weight));
                list.RefreshItems();
            }

            void Refresh()
            {
                notice.text = error.text = "";
                total.text = $"Состав · {entries.Count}";
                RankMembers();
                var keys = entries.Select(item => CardKey(item)).ToHashSet();
                available.Clear();
                available.AddRange(catalogTitles.Where(item => !keys.Contains(CardKey(item)) &&
                    (LibraryMatches(item.Name, catalogQueryText) || LibraryMatches(item.Advisers, catalogQueryText))).OrderByDescending(CatalogWeight));
                empty.text = entries.Count == 0 ? "Добавьте участников." : "Ничего не найдено.";
                empty.EnableInClassList("hidden", filtered.Count > 0);
                none.EnableInClassList("hidden", available.Count > 0);
                list.EnableInClassList("hidden", filtered.Count == 0);
                additions.EnableInClassList("hidden", available.Count == 0);

                additions.RefreshItems();
            }

            async void Import()
            {
                try
                {
                    ImportedTextFile file = await files.Pick(jsonOnly: false);
                    if (file == null || dialog.panel == null)
                        return;
                    var items = Path.GetExtension(file.Name).ToLowerInvariant() switch
                    {
                        ".txt" => ListExchange.ReadPlainTitles(file.Text),
                        ".csv" => ListExchange.ReadParticipants(file.Text, true),
                        ".json" => ListExchange.ReadParticipants(file.Text, false),
                        _ => throw new FormatException("Выберите TXT, CSV или JSON.")
                    };
                    Append(items);
                }
                catch (Exception exception) when (exception is IOException or ArgumentException or FormatException)
                {
                    error.text = exception.Message;
                }
            }

            void Append(List<WheelCandidate> incoming)
            {
                int before = entries.Count;
                var keys = entries.Select(item => CardKey(item)).ToHashSet();
                foreach (var item in incoming)
                {
                    if (group != null)
                    {
                        string key = CardKey(item);
                        if (!keys.Add(key))
                            continue;
                        if (catalog.TryGetValue(key, out var existing))
                        {
                            item.Id = existing.Id;
                            item.Name = existing.Name;
                            item.Adviser = existing.Advisers;
                            item.Special = existing.Special;
                            item.Reddit = existing.Reddit;
                        }
                    }
                    entries.Add(item);
                }
                Refresh();
                int added = entries.Count - before;
                notice.text = $"Добавлено {added} из {incoming.Count}";
                if (added > 0 && filtered.Count > 0)
                    list.schedule.Execute(() => list.ScrollToItem(-1));
            }

            void Save()
            {
                if (!string.IsNullOrWhiteSpace(input.value))
                {
                    error.text = "Нажмите «Добавить» или очистите поле со списком.";
                    return;
                }
                if (textPack != null && entries.Count is 0 or > 1000)
                {
                    error.text = "В текстовом паке должно быть от 1 до 1000 участников.";
                    return;
                }
                var invalid = entries.Find(item => !WheelWeight.Valid(item.Weight));
                if (invalid != null)
                {
                    error.text = $"«{invalid.Name}». {WheelWeight.Hint}";
                    return;
                }
                if (!ChangeData(() =>
                {
                    if (textPack != null)
                        textPack.Entries = entries;
                    else
                    {
                        foreach (var item in entries)
                            if (!catalog.ContainsKey(CardKey(item)))
                                catalogTitles.Add(new CatalogTitle(item.Name, item.Adviser) { Id = item.Id, Weight = item.Weight, Reddit = item.Reddit, Special = item.Special });
                        group.TitleIds = entries.Select(item => item.Id).ToList();
                        group.Weights = new List<CandidateWeight>();
                        var byId = catalogTitles.ToDictionary(item => item.Id);
                        foreach (var item in entries)
                            database.Data.SetGroupWeight(group, byId[item.Id], item.Weight);
                    }
                }))
                    return;
                if (sessionPack == pack)
                    PrepareSession(pack, sessionMode);
                CloseOverlay();
                RenderPage();
            }
        }
    }
}
