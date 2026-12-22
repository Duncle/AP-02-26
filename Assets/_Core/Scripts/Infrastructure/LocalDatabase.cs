using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AnimeWheel.Application;
using AnimeWheel.Domain;
using UnityEngine;

namespace AnimeWheel.Infrastructure
{
    [Serializable]
    internal sealed class CatalogTitle
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Name;
        public string Advisers;
        public double Weight = 1;
        public string Status;
        public bool Reddit;
        public SpecialSector Special;
        public bool ManualWin;
        public string ManualWinDate = "";
        public string Started = "";
        public string Finished = "";
        public string Pack;
        public bool Frozen;

        public CatalogTitle(string name, string advisers, string status = "Не начато")
        {
            Name = name;
            Advisers = advisers;
            Status = status;
        }

    }

    [Serializable]
    internal sealed class CatalogGroup
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Name;
        public List<string> TitleIds = new();
        public List<CandidateWeight> Weights = new();

        public double WeightOf(string id) => Weights?.Find(item => item.Id == id)?.Value ?? 1;

        public void SetWeight(string id, double value)
        {
            Weights ??= new List<CandidateWeight>();
            Weights.RemoveAll(item => item.Id == id);
            if (value != 1)
                Weights.Add(new CandidateWeight { Id = id, Value = value });
        }

        public void SetMembers(List<string> ids)
        {
            TitleIds = ids;
            Weights?.RemoveAll(item => !ids.Contains(item.Id));
        }
    }

    [Serializable]
    internal sealed class TextPack
    {
        public string Name;
        public List<WheelCandidate> Entries = new();
    }

    [Serializable]
    internal sealed class AnimeData
    {
        public const int CurrentVersion = 2;
        public int Version = CurrentVersion;
        public List<CatalogTitle> Titles = new();
        public List<TextPack> Packs = new();
        public List<WheelSession> Sessions = new();
        public List<CatalogGroup> Groups = new();
        public List<string> AdviserNames = new();
        public List<SessionPreset> Presets = new();

        public CatalogGroup FindGroup(string name) => Groups.Find(group =>
            NameKey(group.Name) == NameKey(name));

        public IEnumerable<CatalogGroup> GroupsFor(CatalogTitle title) =>
            Groups.Where(group => group.TitleIds.Contains(title.Id));

        public CatalogGroup AddGroup(string name)
        {
            var group = new CatalogGroup { Name = name.Trim() };
            Groups.Add(group);
            return group;
        }

        public void AddToGroup(CatalogTitle title, string name)
        {
            CatalogGroup group = FindGroup(name) ?? AddGroup(name);
            if (group.TitleIds.Contains(title.Id))
                return;
            group.TitleIds.Add(title.Id);
            group.SetWeight(title.Id, title.Weight);
        }

        // A shared card can have different weights in different packs.
        public void SetGroupWeight(CatalogGroup group, CatalogTitle title, double value)
        {
            group.SetWeight(title.Id, value);
            if (!Groups.Any(other => other != group && other.TitleIds.Contains(title.Id)))
                title.Weight = value;
        }

        public void RememberAdvisers(IEnumerable<string> names)
        {
            var known = AdviserNames.Select(NameKey).ToHashSet();
            foreach (var name in names.SelectMany(s => (s ?? "").Split(',')).Select(s => s.Trim()))
                if (name.Length > 0 && known.Add(NameKey(name)))
                    AdviserNames.Add(name);
        }

        public static string NameKey(string value) => string.Join(" ",
            (value ?? "").Normalize().Split((char[])null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

        public void Upgrade()
        {
            Presets ??= new List<SessionPreset>();
            AdviserNames ??= new List<string>();
            RememberAdvisers(Titles.Select(t => t?.Advisers));
            // Older Unity JSON can deserialize an absent numeric field as zero.
            foreach (var title in Titles)
                if (title != null && title.Weight == 0)
                    title.Weight = 1;
            if (Version == CurrentVersion && Groups != null)
                return;
            if (Version != 1)
                throw new InvalidDataException("Неизвестный формат базы The Колесо.");
            Groups = new List<CatalogGroup>();
            foreach (CatalogTitle title in Titles)
            {
                foreach (string name in (title.Pack ?? "").Split(',').Select(item => item.Trim()))
                {
                    if (name.Length > 0 && NameKey(name) != NameKey("Без пака"))
                        AddToGroup(title, name);
                }
                title.Pack = "";
            }
            Version = CurrentVersion;
        }
    }

    internal sealed class LocalDatabase : IWheelSessionStore
    {
        private readonly string path;
        private string saved;
        private string diskSnapshot;

        public AnimeData Data { get; private set; } = new();
        public string LoadError { get; }
        public List<WheelSession> Sessions => Data.Sessions;

        public LocalDatabase(string directory)
        {
            path = Path.Combine(directory, "anime-wheel.json");
            try
            {
                if (File.Exists(path))
                {
                    diskSnapshot = File.ReadAllText(path);
                    Data = ReadData(diskSnapshot);
                    saved = diskSnapshot;
                }
                saved ??= JsonUtility.ToJson(Data);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
            {
                LoadError = exception.Message;
                Data = new AnimeData();
            }
        }

        public void Save()
        {
            if (LoadError != null)
                throw new IOException(LoadError);

            Data.RememberAdvisers(Data.Titles.Select(t => t.Advisers));
            string json = JsonUtility.ToJson(Data);
            string temporary = path + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using var writeLock = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                string existing = File.Exists(path) ? File.ReadAllText(path) : null;
                if (existing != diskSnapshot)
                {
                    if (existing == null)
                        saved = JsonUtility.ToJson(new AnimeData());
                    else
                    {
                        ReadData(existing);
                        saved = existing;
                    }
                    diskSnapshot = existing;
                    throw new IOException("База изменилась в другом экземпляре приложения. Повторите действие.");
                }
                File.WriteAllText(temporary, json);
                if (existing != null)
                    File.Replace(temporary, path, null);
                else
                    File.Move(temporary, path);
                saved = diskSnapshot = json;
            }
            catch
            {
                Data = ReadData(saved);
                throw;
            }
        }

        private static AnimeData ReadData(string json)
        {
            AnimeData data = JsonUtility.FromJson<AnimeData>(json);
            if (data == null || data.Titles == null || data.Packs == null || data.Sessions == null)
                throw new InvalidDataException("Неизвестный формат базы The Колесо.");
            data.Upgrade();
            return data;
        }
    }
}
