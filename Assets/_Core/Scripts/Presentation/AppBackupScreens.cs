using System;
using System.Linq;
using AnimeWheel.Domain;
using AnimeWheel.Infrastructure;
using UnityEngine.UIElements;

namespace AnimeWheel.Presentation
{
    internal sealed partial class AnimeWheelUi
    {
        private void OpenBackup()
        {
            VisualElement dialog = Dialog("Резервная копия");
            dialog.Add(Text("Каталог, группы, паки, пресеты, активная сессия и история.", "muted"));
            dialog.Add(Button("Экспорт полной копии", () => ExportList(BackupExchange.Write(database.Data), false),
                "gold", "download"));
            AddListImport<AnimeData>(dialog, (text, _) => BackupExchange.Read(text), incoming =>
            {
                if (incoming.Titles.Count + incoming.Groups.Count + incoming.Packs.Count > 0)
                    SummarizeCatalog(incoming);
                int conflicts = incoming.Sessions.Count(session =>
                {
                    WheelSession local = database.Data.Sessions.Find(item => item.Id == session.Id);
                    return local != null && !BackupExchange.SameSession(local, session);
                });
                return $"Тайтлов {incoming.Titles.Count} · групп {incoming.Groups.Count} · паков {incoming.Packs.Count}\n" +
                    $"Пресетов {incoming.Presets.Count} · сессий {incoming.Sessions.Count} · конфликтов {conflicts}";
            }, ConfirmBackup, true);
        }

        private void ConfirmBackup(AnimeData incoming)
        {
            VisualElement dialog = Dialog("Восстановить копию?");
            dialog.Add(Text("Записи каталога объединятся с устройством. Действующая заморозка сохранится.", "muted"));
            if (incoming.Sessions.Any(session => session.Active && ActiveSession != null && ActiveSession.Id != session.Id))
                dialog.Add(Text("Активная сессия из копии будет доступна в истории как прерванная.", "muted"));
            var conflicts = incoming.Sessions.Where(session =>
            {
                var existing = database.Data.Sessions.Find(item => item.Id == session.Id);
                return existing != null && !BackupExchange.SameSession(existing, session);
            }).ToArray();
            var replace = SettingSwitch("Заменить конфликтующие журналы");
            if (conflicts.Length > 0)
            {
                dialog.Add(Text("Сессии с разными журналами", "card-title"));
                foreach (WheelSession session in conflicts.Take(10))
                    dialog.Add(Text($"{session.Pack} · {session.Created} · {session.Id}", "small", "muted"));
                dialog.Add(replace);
            }
            dialog.Add(Actions(Button("Отмена", OpenBackup), Button("Восстановить", () =>
            {
                if (randomBusy || spinning != null)
                {
                    Notify("Восстановление копии", "Дождитесь окончания крутки.");
                    return;
                }
                if (!ChangeData(() => MergeBackup(incoming, replace.value)))
                    return;
                autoSpin?.Pause();
                automatic = false;
                historySelection = null;
                displayedSessionId = null;
                landedOptions = null;
                rotation = 0f;
                CloseOverlay();
                RenderPage();
            }, "primary")));
            themes.Apply(dialog);
        }

        private void MergeBackup(AnimeData incoming, bool replace)
        {
            var linkedTitles = incoming.Titles.ToDictionary(title => title.Id, title => FindCatalogMatch(title)?.Id ?? title.Id);
            MergeCatalog(incoming);
            foreach (SessionPreset preset in incoming.Presets)
            {
                if (database.Data.Presets.Any(item => item.Id == preset.Id))
                    continue;
                CatalogGroup group = incoming.Groups.Find(item => item.Id == preset.GroupId);
                if (group != null)
                {
                    var local = database.Data.Groups.Find(item => item.Id == group.Id) ?? database.Data.FindGroup(group.Name);
                    preset.GroupId = local?.Id;
                    preset.Pack = local?.Name ?? preset.Pack;
                }
                foreach (CandidateWeight item in preset.Weights)
                {
                    if (linkedTitles.TryGetValue(item.Id, out string local))
                        item.Id = local;
                }
                string name = preset.Name;
                for (int suffix = 2; database.Data.Presets.Any(item => LibraryKey(item.Name) == LibraryKey(preset.Name)); suffix++)
                    preset.Name = $"{name} ({suffix})";
                database.Data.Presets.Add(preset);
            }
            foreach (WheelSession session in incoming.Sessions)
            {
                int index = database.Data.Sessions.FindIndex(item => item.Id == session.Id);
                if (index >= 0 && (BackupExchange.SameSession(database.Data.Sessions[index], session) || !replace))
                    continue;
                if (session.Active && ActiveSession != null && ActiveSession.Id != session.Id)
                    BackupExchange.Archive(session);
                if (index < 0)
                    database.Data.Sessions.Add(session);
                else
                    database.Data.Sessions[index] = session;
            }
        }
    }
}
