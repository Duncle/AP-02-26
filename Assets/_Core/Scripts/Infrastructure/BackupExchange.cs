using System;
using System.Linq;
using AnimeWheel.Domain;
using UnityEngine;

namespace AnimeWheel.Infrastructure
{
    internal static class BackupExchange
    {
        private const string Kind = "anime-wheel-backup";

        [Serializable]
        private sealed class Backup
        {
            public string Kind;
            public int Format;
            public AnimeData Data;
        }

        public static string Write(AnimeData data) =>
            JsonUtility.ToJson(new Backup { Kind = Kind, Format = 1, Data = data }, true);

        public static AnimeData Read(string text)
        {
            Backup backup = JsonUtility.FromJson<Backup>(text.Trim().TrimStart('\ufeff'));
            if (backup == null || backup.Kind != Kind || backup.Format != 1 || backup.Data == null)
                throw new FormatException("Ожидается полная резервная копия The Колесо формата 1.");
            AnimeData data = backup.Data;
            if (data.Titles == null || data.Packs == null || data.Groups == null || data.Sessions == null)
                throw new FormatException("В копии отсутствует обязательный раздел.");
            data.Upgrade();
            ListExchange.ValidateCatalog(data);
            if (data.Sessions.Any(session => session == null || string.IsNullOrWhiteSpace(session.Id) ||
                    string.IsNullOrWhiteSpace(session.Pack) || !DateTime.TryParse(session.Created, out _) ||
                    !WheelAudit.Replays(session) || session.Interrupted && session.Pending != null ||
                    !string.IsNullOrEmpty(session.ManifestHash) && !WheelAudit.ManifestMatches(session)) ||
                data.Sessions.Select(session => session.Id).Distinct().Count() != data.Sessions.Count ||
                data.Sessions.Count(session => session.Active) > 1)
                throw new FormatException("В копии есть повреждённая или повторяющаяся сессия.");
            if (data.Presets.Any(preset => !ValidPreset(preset)) ||
                data.Presets.Select(preset => preset.Id).Distinct().Count() != data.Presets.Count)
                throw new FormatException("В копии есть повреждённый или повторяющийся пресет.");
            return data;
        }

        private static bool ValidPreset(SessionPreset preset) => preset != null &&
            !string.IsNullOrWhiteSpace(preset.Id) && !string.IsNullOrWhiteSpace(preset.Name) &&
            !string.IsNullOrWhiteSpace(preset.Pack) && Enum.IsDefined(typeof(WheelMode), preset.Mode) &&
            preset.GroupSize is >= 2 and <= 16 && (preset.MinimumSeconds == 0 && preset.MaximumSeconds == 0 ||
                preset.MinimumSeconds >= 1 && preset.MaximumSeconds >= preset.MinimumSeconds) &&
            (preset.SelectedIds == null || preset.SelectedIds.All(id => !string.IsNullOrWhiteSpace(id))) &&
            preset.Timings?.Valid() == true && preset.Entries != null && preset.Entries.All(entry =>
                entry != null && !string.IsNullOrWhiteSpace(entry.Id) && !string.IsNullOrWhiteSpace(entry.Name) &&
                WheelWeight.Valid(entry.Weight)) && preset.Weights != null && preset.Weights.All(entry =>
                entry != null && !string.IsNullOrWhiteSpace(entry.Id) && WheelWeight.Valid(entry.Value));

        public static bool SameSession(WheelSession left, WheelSession right)
        {
            if (JsonUtility.ToJson(left) == JsonUtility.ToJson(right))
                return true;
            if (left.Active || !right.Active)
                return false;
            var incoming = JsonUtility.FromJson<WheelSession>(JsonUtility.ToJson(right));
            Archive(incoming);
            return JsonUtility.ToJson(left) == JsonUtility.ToJson(incoming);
        }

        public static void Archive(WheelSession session)
        {
            if (session.Pending != null)
                session.Discard(session.Pending.Number);
            if (session.Active)
                session.Interrupted = true;
        }
    }
}
