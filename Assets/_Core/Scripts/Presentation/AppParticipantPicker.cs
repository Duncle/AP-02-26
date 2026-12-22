using System;
using System.Collections.Generic;
using System.Linq;
using AnimeWheel.Domain;
using AnimeWheel.Infrastructure;
using UnityEngine;
using UnityEngine.UIElements;

namespace AnimeWheel.Presentation
{
    internal sealed partial class AnimeWheelUi
    {
        private bool selective;
        private readonly HashSet<string> subset = new();

        private void ClearSubset()
        {
            selective = false;
            subset.Clear();
        }

        private List<WheelCandidate> PackEntries() => ReadPack(sessionPack);

        private List<WheelCandidate> ReadPack(string name)
        {
            var text = FindTextPack(name);
            if (text != null)
                return text.Entries.Select(CopyCandidate).ToList();

            var group = database.Data.FindGroup(name);
            return GroupMembers(name).Select(title =>
            {
                var item = Candidate(title);
                item.Weight = group?.WeightOf(title.Id) ?? title.Weight;
                return item;
            }).ToList();
        }

        private List<WheelCandidate> SelectedEntries() => EligibleEntries(out _, out _, out _);

        private void BuildSubsetControls(VisualElement setup)
        {
            setup.Add(Tabs(new[] { "Весь пак", "Выборочно" }, selective ? 1 : 0, index =>
            {
                selective = index == 1;
                RenderPage();
            }));
            if (!selective)
                return;
            int count = SelectedEntries().Count;
            setup.Add(Actions(Text($"Выбрано {count} из {PackEntries().Count}", "strong"),
                Button(count == 0 ? "Выбрать участников" : "Изменить состав", OpenParticipantPicker, "gold", "people")));
            setup.Add(Text("Исходный пак не изменится", "muted", "small"));
        }

        private void BuildSubsetPreview(VisualElement card)
        {
            var entries = SelectedEntries();
            card.Add(Text($"Предпросмотр · {entries.Count}", "section-title"));
            if (entries.Count == 0)
            {
                card.Add(Text("Выберите участников из пака.", "muted"));
                return;
            }
            var tags = Row("wrap", "subset-tags");
            foreach (WheelCandidate entry in entries.OrderByDescending(item => item.Weight))
            {
                var tag = Button(entry.Name, () =>
                {
                    subset.Remove(entry.Id);
                    RenderPage();
                }, "small");
                tag.AddToClassList("subset-tag");
                tag.tooltip = $"Убрать из выбора · {entry.Name}";
                tag.Add(new ThemeIcon(themes, "close"));
                tags.Add(tag);
            }
            card.Add(tags);
            card.Add(Actions(Button("Сохранить как новый пак", () =>
            {
                var selected = SelectedEntries();
                if (selected.Any(item => !WheelWeight.Valid(item.Weight)))
                    Notify("Проверьте веса", WheelWeight.Hint);
                else
                    SavePack(selected);
            }, "gold", "download")));
        }

        private void OpenParticipantPicker()
        {
            var entries = PackEntries();
            var frozen = VisibleCatalog().Where(t => t.Frozen).Select(t => t.Id).ToHashSet();
            var winners = CatalogWinnerIds();
            bool catalog = FindTextPack(sessionPack) == null;
            bool Frozen(WheelCandidate item) => catalog && frozen.Contains(item.Id);
            bool Won(WheelCandidate item) => catalog && winners.Contains(item.Id);
            bool Allowed(WheelCandidate item) => !Frozen(item) && (includeWatched || !catalog || !ExcludedByWin(winners, item.Id, item.Special));
            var selected = entries.Where(item => Allowed(item) && subset.Contains(item.Id))
                .Select(item => item.Id).ToHashSet();

            var dialog = Dialog("Выбор участников");
            var frame = dialog.parent;
            frame.AddToClassList("participant-dialog");
            dialog.Add(Text($"{sessionPack} · {entries.Count}", "muted"));
            var columns = Element("participant-columns");
            var left = Element("participant-source");
            var right = Element("participant-selection");
            columns.Add(left);
            columns.Add(right);
            dialog.Add(columns);
            var found = Text("", "card-title");
            var picked = Text("", "card-title", "grow");
            var note = Text("", "small", "error-text");
            var confirm = Button("Применить", () =>
            {
                subset.Clear();
                subset.UnionWith(selected);
                CloseOverlay();
                RenderPage();
            }, "primary");
            var confirmText = confirm.Q<Label>();
            var visible = new List<WheelCandidate>();
            var chosen = new List<WheelCandidate>();
            string query = "", adviser = "", status = "";
            ListView availableList = null, selectionList = null;
            availableList = MakeList(visible, false);
            selectionList = MakeList(chosen, true);

            left.Add(found);
            left.Add(Search("Название или советчик", "", value => { query = value; Filter(); }));
            string[] Advisers(WheelCandidate item) => (item.Adviser ?? "").Split(',')
                .Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();
            const string anyone = "Все советчики";
            var names = entries.SelectMany(Advisers).Distinct().OrderBy(s => s).Prepend(anyone).ToArray();
            var filters = Row("picker-filters");
            filters.Add(Dropdown(anyone, names, name => { adviser = name == anyone ? "" : name; Filter(); }));
            string[] statuses = catalog
                ? new[] { "Все статусы", "Доступные", "Замороженные", "Уже выпадали", "Выбранные" }
                : new[] { "Все статусы", "Выбранные" };
            filters.Add(Dropdown(statuses[0], statuses, value => { status = value; Filter(); }));
            left.Add(filters);
            left.Add(availableList);
            left.Add(Actions(Button("Выбрать все найденные", () =>
            {
                selected.UnionWith(visible.Where(Allowed).Select(item => item.Id));
                Refresh();
            }, "small"), Button("Инвертировать", () =>
            {
                selected.SymmetricExceptWith(visible.Where(Allowed).Select(item => item.Id).ToArray());
                Refresh();
            }, "small")));
            var amount = Field("1");
            amount.AddToClassList("picker-amount");
            amount.tooltip = "Сколько выбрать из найденных";
            left.Add(Actions(amount, Button("Выбрать случайно", () =>
            {
                var pool = visible.Where(Allowed).ToList();
                if (!int.TryParse(amount.value, out int n) || n < 1 || n > pool.Count)
                {
                    note.text = pool.Count == 0 ? "Нет доступных участников." : $"Введите число от 1 до {pool.Count}.";
                    return;
                }
                selected.ExceptWith(pool.Select(item => item.Id));
                for (int i = 0; i < n; i++)
                {
                    int j = UnityEngine.Random.Range(i, pool.Count);
                    (pool[i], pool[j]) = (pool[j], pool[i]);
                    selected.Add(pool[i].Id);
                }
                Refresh();
            }, "small")));
            left.Add(note);

            right.Add(Actions(picked, Button("Очистить", () => { selected.Clear(); Refresh(); }, "flat")));
            right.Add(selectionList);
            var footer = Actions(Button("Отмена", CloseOverlay), confirm);
            footer.AddToClassList("picker-footer");
            frame.Add(footer);
            Filter();

            void Toggle(string id)
            {
                if (!selected.Remove(id))
                    selected.Add(id);
                Refresh();
            }

            ListView MakeList(List<WheelCandidate> items, bool remove)
            {
                var list = new ListView
                {
                    itemsSource = items,
                    selectionType = SelectionType.None,
                    fixedItemHeight = 42,
                    makeItem = () =>
                    {
                        var button = new Button();
                        button.AddToClassList("button");
                        button.AddToClassList("picker-item");
                        button.AddToClassList("edge");
                        button.clicked += () => Toggle((string)button.userData);
                        var box = Element("picker-check", "edge");
                        box.Add(new ThemeIcon(themes, "check", true));
                        button.Add(box);
                        var name = Text("", "strong", "grow");
                        name.enableRichText = false;
                        button.Add(name);
                        var info = Text("", "muted", "small");
                        info.enableRichText = false;
                        button.Add(info);
                        var close = new ThemeIcon(themes, "close");
                        close.EnableInClassList("hidden", !remove);
                        button.Add(close);
                        return button;
                    },
                    bindItem = (button, index) =>
                    {
                        var entry = items[index];
                        bool active = selected.Contains(entry.Id);
                        button.userData = entry.Id;
                        button.SetEnabled(remove || Allowed(entry));
                        button.tooltip = entry.Name;
                        var box = button[0];
                        box.EnableInClassList("hidden", remove);
                        box.EnableInClassList("check-fill", active);
                        box.EnableInClassList("panel", !active);
                        box[0].EnableInClassList("hidden", !active);
                        ((Label)button[1]).text = entry.Name;
                        ((Label)button[2]).text = remove ? "" : Frozen(entry) ? "Заморожен" :
                            Won(entry) && entry.Special != SpecialSector.Reroll ? "Уже выпадал" : entry.Adviser ?? "";
                        themes.Apply(button);
                    }
                };
                list.AddToClassList("picker-list");
                list.style.height = Mathf.Clamp(app.layout.height - 487, 168, 420);
                return list;
            }

            void Filter()
            {
                visible.Clear();
                visible.AddRange(entries.Where(item =>
                    (LibraryMatches(item.Name, query) || LibraryMatches(item.Adviser ?? "", query)) &&
                    (adviser.Length == 0 || Advisers(item).Contains(adviser)) &&
                    (status switch
                    {
                        "Доступные" => Allowed(item),
                        "Замороженные" => Frozen(item),
                        "Уже выпадали" => Won(item),
                        "Выбранные" => selected.Contains(item.Id),
                        _ => true
                    })).OrderByDescending(item => item.Weight));
                if (visible.Count > 0 && availableList.panel != null)
                    availableList.schedule.Execute(() => availableList.ScrollToItem(0));
                Refresh(false);
            }

            void Refresh(bool refilter = true)
            {
                if (refilter && status == "Выбранные")
                {
                    Filter();
                    return;
                }
                note.text = "";
                chosen.Clear();
                chosen.AddRange(entries.Where(item => selected.Contains(item.Id)).OrderByDescending(item => item.Weight));
                found.text = $"Участники ({visible.Count})";
                picked.text = $"Выбрано {chosen.Count}";
                confirmText.text = $"Применить · {chosen.Count}";
                confirm.SetEnabled(chosen.Count > 0 && chosen.Count <= 1000);
                availableList.RefreshItems();
                selectionList.RefreshItems();
                themes.Apply(frame);
            }
        }
    }
}
