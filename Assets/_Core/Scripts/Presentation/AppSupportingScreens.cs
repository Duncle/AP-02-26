using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using AnimeWheel.Infrastructure;
using AnimeWheel.Domain;
using UnityEngine;
using UnityEngine.UIElements;

namespace AnimeWheel.Presentation
{
    internal sealed partial class AnimeWheelUi
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        private WebMusicLibrary music;
#else
        private MusicLibrary music;
#endif
        private IVisualElementScheduledItem musicTick;
        private IVisualElementScheduledItem saveMusicSettings;
        private Slider seekControl;
        private Label musicPosition;
        private bool musicLoading;
        private bool reorderMusic;
        private bool draggingMusic;
#if !UNITY_WEBGL || UNITY_EDITOR
        private bool musicImporting;
#endif
        private string musicMessage;
        private double trackStarted;

        private readonly struct Match
        {
            public readonly int Id;
            public readonly int Round;
            public readonly float Top;
            public readonly string Status;
            public readonly string[] Entries;

            public Match(int id, int round, float top, string status, string[] entries)
            {
                Id = id;
                Round = round;
                Top = top;
                Status = status;
                Entries = entries;
            }
        }
        private static readonly string[] RoundNames = { "Квалификация", "Четвертьфинал", "Полуфинал", "Финал" };
        private static readonly Match[] Matches =
        {
            new(17, 0, 62, "Завершён", new[] { "Атака титанов", "Бездомный бог", "Дороро", "Вайолет Эвергарден" }),
            new(18, 0, 231, "Текущий", new[] { "Коносуба", "Реинкарнация безработного", "Магическая битва", "Человек-бензопила" }),
            new(19, 0, 400, "Не начался", new[] { "Токийский гуль", "Психопаспорт", "Паразит", "Эльфийская песнь" }),
            new(25, 1, 142, "Не начался", new[] { "Вайолет Эвергарден", "Победитель матча 18" }),
            new(26, 1, 365, "Не начался", new[] { "Победитель матча 19", "Стальной алхимик" }),
            new(29, 2, 256, "Не начался", new[] { "Победитель матча 25", "Победитель матча 26" }),
            new(30, 3, 300, "Не начался", new[] { "Победитель матча 29", "Победитель матча 28" })
        };
        private int roundIndex;
        private int selectedMatch = 18;
        private float bracketZoom = 1f;
        private string bracketSearch = "";
        private string bracketSessionId;

        private void BuildPlayer()
        {
            bool hidden = compact && (currentScreen is Screen.Session or Screen.Catalog or Screen.History or Screen.Bracket or Screen.Appearance);
            player.EnableInClassList("hidden", hidden);
            player.Clear();
            if (hidden)
                return;

            var title = Row("player-track");
            title.Add(new ThemeIcon(themes, "music"));
            string name = music.Current?.Title ?? "Плейлист пуст";
            Button open = Button("", () => Navigate(Screen.Music), "flat", description: "Открыть музыку");
            open.RemoveFromClassList("icon-only");
            open.AddToClassList("player-track-button");
            open.Add(Text(name, "player-track-name", "strong"));
            title.Add(open);
            player.Add(title);
            player.Add(PlayerControls());
            player.Add(VolumeControl());
        }

        private bool HasTrack => music.Current != null;

        private VisualElement PlayerControls()
        {
            var controls = Row("player-controls");
            Button previous = Button("", () => ChangeTrack(-1), "flat", "previous", "Предыдущий трек");
            Button toggle = Button("", TogglePlayback, "primary", music.Playing ? "pause" : "play",
                music.Playing ? "Пауза" : "Воспроизвести");
            toggle.AddToClassList("player-toggle");
            Button next = Button("", () => ChangeTrack(1), "flat", "next", "Следующий трек");
            previous.SetEnabled(HasTrack);
            toggle.SetEnabled(HasTrack && !musicLoading);
            next.SetEnabled(HasTrack);
            controls.Add(previous);
            controls.Add(toggle);
            controls.Add(next);
            var shuffle = Button("", () =>
            {
                music.ToggleShuffle();
                RenderPage();
            }, music.Shuffle ? "primary" : "flat", "shuffle",
                music.Shuffle ? "Выключить случайный порядок" : "Перемешать треки");
            shuffle.SetEnabled(music.Tracks.Count > 1 || music.Shuffle);
            controls.Add(shuffle);
            return controls;
        }

        private VisualElement VolumeControl()
        {
            var control = Row("player-volume");
            control.Add(new ThemeIcon(themes, "volume"));
            var slider = new Slider(0, 100) { value = volume, tooltip = "Громкость" };
            slider.AddToClassList("slider");
            control.Add(slider);
            Label label = Text($"{volume:0}%", "volume-label");
            control.Add(label);
            slider.RegisterValueChangedCallback(evt =>
            {
                volume = evt.newValue;
                music.SetVolume(volume);
                SaveMusicSettings();
                label.text = $"{volume:0}%";
            });
            return control;
        }

        private void InitializeMusic()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            music = new WebMusicLibrary();
#else
            music = new MusicLibrary();
#endif
            volume = music.Volume;
            musicTick = app.schedule.Execute(UpdatePlayback).Every(200);
        }

        private void ReleaseMusic()
        {
            musicTick?.Pause();
            saveMusicSettings?.Pause();
            music?.Dispose();
        }

        private void SaveMusicSettings()
        {
            saveMusicSettings?.Pause();
            saveMusicSettings = app.schedule.Execute(music.Save).StartingIn(250);
        }

        private void UpdatePlayback()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (!draggingMusic && music.Refresh())
            {
                volume = music.Volume;
                if (currentScreen == Screen.Music)
                    RenderPage();
                else
                {
                    BuildPlayer();
                    themes.Apply(player);
                }
            }
#endif
            if (music.Current == null || musicLoading)
                return;
#if !UNITY_WEBGL || UNITY_EDITOR
            if (music.ContinueAfterEnd && !music.Playing && Time.realtimeSinceStartupAsDouble - trackStarted > 0.3)
            {
                if (music.Tracks.Count > 1)
                    ChangeTrack(1);
                else
                {
                    music.Pause();
                    music.Seek(0);
                    music.Save();
                    RenderPage();
                }
            }

#endif
            if (currentScreen == Screen.Music && seekControl != null && musicPosition != null)
            {
                seekControl.SetValueWithoutNotify(music.Position);
                musicPosition.text = $"{Clock((int)music.Position)} / {Clock((int)music.Current.Duration)}";
            }
        }

        private void TogglePlayback()
        {
            if (!HasTrack || musicLoading)
                return;
            if (music.Playing)
            {
                music.Pause();
                RenderPage();
            }
            else
                _ = PlayTrack(music.Current, false);
        }

        private void ChangeTrack(int offset)
        {
            if (!HasTrack || musicLoading)
                return;
#if UNITY_WEBGL && !UNITY_EDITOR
            music.Command(offset < 0 ? "previous" : "next");
#else
            _ = PlayTrack(music.Adjacent(offset), true);
#endif
        }

        private async Task PlayTrack(MusicTrack track, bool fromBeginning)
        {
            if (musicLoading || disposed)
                return;
            musicLoading = true;
            musicMessage = null;
            try
            {
                trackStarted = Time.realtimeSinceStartupAsDouble;
                await music.Play(track, fromBeginning, lifetime.Token);
                trackStarted = Time.realtimeSinceStartupAsDouble;
            }
            catch (Exception exception) when (exception is IOException or ArgumentException or UnauthorizedAccessException)
            {
                musicMessage = $"{track.Title} · {exception.Message}";
            }
            catch (OperationCanceledException) { }
            finally
            {
                musicLoading = false;
#if !UNITY_WEBGL || UNITY_EDITOR
                if (!disposed) RenderPage();
#endif
            }
        }

        private void OpenMusicImport()
        {
            VisualElement dialog = Dialog("Добавить треки");
#if UNITY_WEBGL && !UNITY_EDITOR
            dialog.Add(Text("Выберите один или несколько файлов MP3, WAV или OGG. Доступные форматы зависят от браузера.", "muted"));
            dialog.Add(Text("Музыка хранится в этом браузере. Очистка данных сайта удалит треки. Сохраните ZIP для переноса или восстановления.", "notice", "edge"));
            void Pick(string action)
            {
                CloseOverlay();
                music.Command(action);
            }
            var pickFiles = Button("Выбрать файлы", () => Pick("files"), "primary", "upload");
            dialog.Add(music.Folders
                ? Actions(pickFiles, Button("Выбрать папку", () => Pick("folder"), "gold", "catalog"))
                : Actions(pickFiles));
            dialog.Add(Button("Добавить треки из ZIP", () => Pick("archive"), "", "upload"));
            themes.Apply(dialog);
#else
            TextField paths = Field("", true);
            paths.textEdition.placeholder = "Путь к файлу на каждой строке";
            dialog.Add(paths);
            Label status = Text("", "notice", "edge", "hidden");
            dialog.Add(status);
#if UNITY_EDITOR
            dialog.Add(Actions(Button("Выбрать файл", () =>
            {
                string path = UnityEditor.EditorUtility.OpenFilePanelWithFilters("Выбрать аудиофайл", "",
                    new[] { "Аудио", "mp3,wav,ogg" });
                if (!string.IsNullOrEmpty(path))
                    paths.value = string.IsNullOrEmpty(paths.value) ? path : paths.value.TrimEnd() + "\n" + path;
            }, "gold", "upload"), Button("Выбрать папку", () =>
            {
                string path = UnityEditor.EditorUtility.OpenFolderPanel("Папка с аудио", "", "");
                if (string.IsNullOrEmpty(path))
                    return;
                try
                {
                    string[] formats = { ".mp3", ".wav", ".ogg" };
                    paths.value = string.Join("\n", Directory.EnumerateFiles(path).Where(file =>
                        formats.Contains(Path.GetExtension(file).ToLowerInvariant())).OrderBy(file => file));
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    status.text = exception.Message;
                    status.RemoveFromClassList("hidden");
                }
            }, "", "catalog")));
#endif
            dialog.Add(Button("Добавить в плейлист", () =>
            {
                string[] files = paths.value.Split('\n').Select(path => path.Trim().Trim('"'))
                    .Where(path => path.Length > 0).Distinct().ToArray();
                _ = ImportMusic(files, status);
            }, "primary"));
            themes.Apply(dialog);
#endif
        }

#if !UNITY_WEBGL || UNITY_EDITOR
        private async Task ImportMusic(string[] files, Label status)
        {
            if (musicImporting || disposed)
                return;
            var cancellation = lifetime.Token;
            status.RemoveFromClassList("hidden");
            if (files.Length == 0)
            {
                status.text = "Выберите аудиофайлы.";
                return;
            }
            musicImporting = true;
            int added = 0;
            var failures = new List<string>();
            try
            {
                status.text = "Добавляем треки…";
                foreach (string file in files)
                {
                    try
                    {
                        await music.Import(file, cancellation);
                        added++;
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
                    {
                        failures.Add($"{Path.GetFileName(file)} · {exception.Message}");
                    }
                }
                status.text = $"Добавлено {added} из {files.Length}" + (failures.Count == 0 ? "" : "\n" + string.Join("\n", failures));
                musicMessage = failures.Count == 0 ? null : status.text;
                if (!disposed)
                    RenderPage();
            }
            catch (OperationCanceledException) { }
            finally
            {
                musicImporting = false;
            }
        }

#endif
        private void BuildMusic(VisualElement content)
        {
            if (compact && (ActiveSession != null || displayedSessionId != null))
                content.Add(Button("Вернуться к колесу", () =>
                {
                    if (ActiveSession != null && displayedSessionId != ActiveSession.Id) ResumeWheel(ActiveSession);
                    else Navigate(Screen.Wheel);
                }, "gold", "arrow-left"));
            Button add = Button("Добавить треки", OpenMusicImport, "primary", "add");
            add.AddToClassList("prominent");
            Header(content, "Моя музыка", add).AddToClassList("only-desktop");
            var layout = Element("split");
            seekControl = null;
            musicPosition = null;
            var list = Card("music-list");
#if UNITY_WEBGL && !UNITY_EDITOR
            add.SetEnabled(!music.Busy);
            if (compact)
                list.Add(Button("Добавить треки", OpenMusicImport, "primary", "add"));
            var export = Button("Скачать ZIP", () => music.Command("export"), "gold", "download");
            export.SetEnabled(!music.Busy && HasTrack);
            list.Add(Actions(Text($"Треков {music.Tracks.Count} · {music.Megabytes:0.##} МБ", "grow", "muted"), export));
            if (!string.IsNullOrEmpty(music.Message))
            {
                var message = Text(music.Message, "notice", "edge");
                message.enableRichText = false;
                list.Add(message);
            }
#endif
            var reorder = SettingSwitch("Изменить порядок треков", reorderMusic);
            reorder.AddToClassList("music-order");
            reorder.RegisterValueChangedCallback(evt =>
            {
                reorderMusic = evt.newValue;
                RenderPage();
            });
            list.Add(reorder);
            var rows = new List<VisualElement>();
            VisualElement header = Element("table-row", "edge");
            header.Add(Text("Трек"));
            header.Add(Text("Время", "music-length"));
            header.Add(Element("music-action-space"));
            header.AddToClassList("table-head");
            header.AddToClassList("raised");
            list.Add(header);
            foreach (MusicTrack track in music.Tracks)
            {
                bool current = music.Current == track;
                Button trackButton = Button(track.Title, () => _ = PlayTrack(track, true), "flat", current ? "music" : "play");
                trackButton.AddToClassList("grow");
                trackButton.AddToClassList("music-track-button");
                if (current)
                    trackButton.AddToClassList("gold-text");
                var trackRow = Row("table-row", "edge", "music-track");
                if (current)
                    trackRow.AddToClassList("raised");
                rows.Add(trackRow);
                if (reorderMusic)
                    AddTrackHandle(trackRow, track, rows);
                trackRow.Add(trackButton);
                trackRow.Add(Text(Clock((int)track.Duration), "music-length"));
                trackRow.Add(Button("", () =>
                {
                    try
                    {
#if UNITY_WEBGL && !UNITY_EDITOR
                        music.Remove(track);
#else
                        bool playing = current && music.Playing;
                        music.Remove(track);
                        if (playing && HasTrack)
                            _ = PlayTrack(music.Current, true);
                        else
                            RenderPage();
#endif
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                        Notify("Ошибка удаления", exception.Message);
                    }
                }, "flat", "trash", "Удалить трек"));
                list.Add(trackRow);
                if (!current || reorderMusic)
                    continue;

                musicPosition = Text($"{Clock((int)music.Position)} / {Clock((int)track.Duration)}", "center-text");
                var timeline = Row("music-timeline");
                timeline.Add(musicPosition);
                seekControl = new Slider(0, Mathf.Max(0.01f, track.Duration)) { value = music.Position, tooltip = "Позиция трека" };
                seekControl.AddToClassList("slider");
                seekControl.RegisterValueChangedCallback(evt =>
                {
                    music.Seek(evt.newValue);
                    SaveMusicSettings();
                    musicPosition.text = $"{Clock((int)music.Position)} / {Clock((int)track.Duration)}";
                });
                timeline.Add(seekControl);
                list.Add(timeline);
            }
            if (!HasTrack)
                list.Add(Text("Плейлист пуст.", "notice", "muted"));
            if (musicMessage != null)
                list.Add(Text(musicMessage, "notice", "error-text"));

            layout.Add(list);
            content.Add(layout);
#if !UNITY_WEBGL || UNITY_EDITOR
            Button addCompact = Button("Добавить треки", OpenMusicImport, "primary", "add");
            addCompact.AddToClassList("only-mobile");
            content.Add(Actions(addCompact));
#endif
        }

        private void AddTrackHandle(VisualElement row, MusicTrack track, List<VisualElement> rows)
        {
            var handle = Element("music-handle");
            handle.tooltip = "Перетащите трек";
            handle.Add(new ThemeIcon(themes, "menu"));
            row.Add(handle);
            int pointer = -1, destination = -1;
            float y = 0;
            var scroll = pageScroll;
            IVisualElementScheduledItem timer = null;

            void RestoreHighlight()
            {
                if (destination < 0) return;
                var target = rows[destination];
                target.style.backgroundColor = target.ClassListContains("raised")
                    ? new StyleColor(themes[AppThemes.Role.Raised]) : StyleKeyword.Null;
            }

            void UpdateTarget()
            {
                var bounds = scroll.contentViewport.worldBound;
                float delta = y < bounds.yMin + 30 ? -12 : y > bounds.yMax - 30 ? 12 : 0;
                if (delta != 0) scroll.scrollOffset += new Vector2(0, delta);
                int index = rows.FindIndex(item => item.worldBound.yMax > y);
                if (index < 0) index = rows.Count - 1;
                if (index == destination) return;
                RestoreHighlight();
                destination = index;
                Color highlight = themes[AppThemes.Role.Gold];
                highlight.a = 0.25f;
                rows[index].style.backgroundColor = highlight;
            }

            void Release()
            {
                timer?.Pause();
                RestoreHighlight();
                row.style.opacity = StyleKeyword.Null;
                draggingMusic = false;
                pointer = destination = -1;
            }

            handle.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0 || draggingMusic) return;
                draggingMusic = true;
                pointer = evt.pointerId;
                y = evt.position.y;
                row.style.opacity = 0.55f;
                handle.CapturePointer(pointer);
                timer = handle.schedule.Execute(UpdateTarget).Every(25);
                evt.StopPropagation();
            });
            handle.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (pointer != evt.pointerId) return;
                y = evt.position.y;
                evt.StopPropagation();
            });
            handle.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (pointer != evt.pointerId) return;
                y = evt.position.y;
                UpdateTarget();
                int index = destination;
                handle.ReleasePointer(pointer);
                Release();
                evt.StopPropagation();
                if (index == rows.IndexOf(row)) return;
                music.Move(track, index);
#if !UNITY_WEBGL || UNITY_EDITOR
                RenderPage();
#endif
            });
            handle.RegisterCallback<PointerCaptureOutEvent>(evt => { if (pointer == evt.pointerId) Release(); });
            handle.RegisterCallback<DetachFromPanelEvent>(_ => { if (pointer >= 0) Release(); });
        }

        private static string Clock(int seconds) => $"{seconds / 60}:{seconds % 60:00}";

        private VisualElement ZoomControls(VisualElement viewport, int percent, int minimum, int maximum,
            Action<int, Vector2> apply, Action<Action<int>> bindZoom = null)
        {
            var row = Row("zoom-controls");
            var minus = Button("−", null, description: "Отдалить");
            var reset = Button($"{percent}%", null, description: "Вернуть 100%");
            var plus = Button("+", null, description: "Приблизить");
            minus.clicked += () => Change(percent - 10, viewport.contentRect.center);
            reset.clicked += () => Change(100, viewport.contentRect.center);
            plus.clicked += () => Change(percent + 10, viewport.contentRect.center);
            reset.AddToClassList("zoom-reset");
            row.Add(minus);
            row.Add(reset);
            row.Add(plus);
            UpdateLimits();
            bindZoom?.Invoke(value => Change(value, viewport.contentRect.center));
            viewport.RegisterCallback<WheelEvent>(evt =>
            {
                if (evt.delta.y == 0)
                    return;
                Change(percent + (evt.delta.y < 0 ? 10 : -10), evt.localMousePosition);
                evt.StopPropagation();
            }, TrickleDown.TrickleDown);
            return row;

            void Change(int value, Vector2 anchor)
            {
                value = Mathf.Clamp(value, minimum, maximum);
                if (value == percent)
                    return;
                percent = value;
                reset.Q<Label>().text = $"{percent}%";
                UpdateLimits();
                apply(percent, anchor);
            }

            void UpdateLimits()
            {
                minus.SetEnabled(percent > minimum);
                plus.SetEnabled(percent < maximum);
            }
        }

        private static ScrollView BracketCanvas()
        {
            var scroll = new ScrollView(ScrollViewMode.VerticalAndHorizontal);
            EnablePan(scroll.contentViewport, delta => scroll.scrollOffset -= delta);
            return scroll;
        }

        private static void EnablePan(VisualElement viewport, Action<Vector2> pan)
        {
            int pointer = -1;
            Vector2 origin = default;
            bool dragging = false;

            viewport.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button is not (0 or 2))
                    return;
                pointer = evt.pointerId;
                origin = evt.position;
                dragging = false;
            }, TrickleDown.TrickleDown);
            viewport.RegisterCallback<PointerLeaveEvent>(evt =>
            {
                if (evt.target == viewport && !dragging)
                    pointer = -1;
            });
            viewport.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (evt.pointerId != pointer || (evt.pressedButtons & 5) == 0)
                    return;
                Vector2 delta = (Vector2)evt.position - origin;
                if (!dragging)
                {
                    // Let the match button handle clicks until the pointer clearly moves.
                    if (delta.sqrMagnitude < 25f)
                        return;
                    dragging = true;
                    viewport.CapturePointer(pointer);
                }
                pan(delta);
                origin = evt.position;
                evt.StopPropagation();
            }, TrickleDown.TrickleDown);
            viewport.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (evt.pointerId != pointer)
                    return;
                pointer = -1;
                if (dragging)
                {
                    dragging = false;
                    viewport.ReleasePointer(evt.pointerId);
                    evt.StopPropagation();
                }
            }, TrickleDown.TrickleDown);
            viewport.RegisterCallback<PointerCaptureOutEvent>(evt =>
            {
                if (evt.target == viewport && evt.pointerId == pointer)
                    pointer = -1;
            });
        }

        private void BuildBracket(VisualElement content)
        {
            WheelSession session = database.Data.Sessions.Find(item => item.Id == bracketSessionId);
            if (session != null)
            {
                BuildStoredBracket(content, session);
                return;
            }
            content.AddToClassList("bracket-page");
            Header(content, compact ? "Сетка" : "Турнирная сетка", Button(
                bracketOrigin == Screen.History ? "К истории" : "К колесу",
                () => Navigate(bracketOrigin), "primary", "arrow-left"));

            var layout = Element("bracket-layout");
            VisualElement canvas = compact
                ? Element("bracket-compact")
                : BracketCanvas();
            if (!compact)
            {
                canvas.AddToClassList("bracket-scroll");
                canvas.AddToClassList("edge");
            }
            layout.Add(canvas);
            var detail = Card("bracket-detail");
            layout.Add(detail);

            var toolbar = Element("toolbar");
            toolbar.Add(Search("Найти тайтл", bracketSearch, value =>
            {
                bracketSearch = value;
                UpdateMatches();
            }));
            var current = Button("К текущему матчу", () =>
            {
                selectedMatch = 18;
                roundIndex = 0;
                bracketSearch = "";
                RenderPage();
                ScrollToMatch();
            }, "primary");
            if (!compact)
                toolbar.Add(current);
            foreach (float change in new[] { -0.15f, 0.15f })
            {
                if (!compact)
                    toolbar.Add(Button(change < 0 ? "−" : "+", () =>
                    {
                        bracketZoom = Mathf.Clamp(bracketZoom + change, 0.7f, 1.6f);
                        UpdateMatches();
                    }));
            }
            content.Add(toolbar);
            var rounds = new ScrollView(ScrollViewMode.Horizontal)
            {
                horizontalScrollerVisibility = ScrollerVisibility.Auto,
                verticalScrollerVisibility = ScrollerVisibility.Hidden
            };
            rounds.AddToClassList("bracket-name-scroll");
            if (compact)
            {
                var buttons = Row("bracket-tabs");
                for (int i = 0; i < RoundNames.Length; i++)
                {
                    int index = i;
                    buttons.Add(Button(RoundNames[i], () =>
                    {
                        roundIndex = index;
                        RenderPage();
                    }, roundIndex == index ? "gold" : "small"));
                }
                rounds.Add(buttons);
                content.Add(rounds);
                content.Add(current);
            }

            content.Add(layout);
            UpdateMatches();

            void UpdateMatches()
            {
                canvas.Clear();
                Match match = Array.Find(Matches, item => item.Id == selectedMatch);
                RenderMatchDetail(detail, match);
                if (compact)
                {
                    foreach (Match candidate in Matches)
                    {
                        if ((bracketSearch.Length != 0 || candidate.Round == roundIndex) && MatchPasses(candidate))
                            canvas.Add(CreateMatchCard(candidate));
                    }
                    if (canvas.childCount == 0)
                        canvas.Add(Text("Матчи не найдены.", "notice", "muted"));
                }
                else
                {
                    canvas.Add(CreateBracketGraphic());
                }
                themes.Apply(layout);
            }
        }

        private bool MatchPasses(Match match)
        {
            if (bracketSearch.Length == 0)
                return true;
            return Array.Exists(match.Entries, entry => entry.Contains(bracketSearch, StringComparison.OrdinalIgnoreCase));
        }

        private BracketGraphic CreateBracketGraphic()
        {
            const float stride = 181;
            const float matchWidth = 164;
            var graph = new BracketGraphic(themes);
            graph.style.width = 744 * bracketZoom;
            graph.style.height = 577 * bracketZoom;
            var centers = new Dictionary<int, Vector2>();
            for (int i = 0; i < RoundNames.Length; i++)
            {
                Label title = Text(RoundNames[i], "match-round", "raised");
                Position(title, 8 + i * stride, 12, matchWidth);
                graph.Add(title);
            }
            foreach (Match match in Matches)
            {
                if (!MatchPasses(match))
                    continue;
                VisualElement card = CreateMatchCard(match);
                float x = 8 + match.Round * stride;
                Position(card, x, match.Top, matchWidth);
                centers.Add(match.Id, new Vector2(x, match.Top + (match.Round == 0 ? 68 : 40)));
                graph.Add(card);
            }
            Connect(17, 25);
            Connect(18, 25);
            Connect(19, 26);
            Connect(25, 29);
            Connect(26, 29);
            Connect(29, 30);
            return graph;

            void Connect(int from, int to)
            {
                if (centers.TryGetValue(from, out Vector2 start) && centers.TryGetValue(to, out Vector2 end))
                    graph.Connect((start + new Vector2(matchWidth, 0)) * bracketZoom, end * bracketZoom);
            }

            void Position(VisualElement element, float x, float y, float width)
            {
                element.style.position = UnityEngine.UIElements.Position.Absolute;
                element.style.left = x * bracketZoom;
                element.style.top = y * bracketZoom;
                element.style.width = width * bracketZoom;
            }
        }

        private VisualElement CreateMatchCard(Match match)
        {
            Button card = Button("", () =>
            {
                selectedMatch = match.Id;
                RenderPage();
                if (!compact)
                    ScrollToMatch();
            });
            card.name = $"match-{match.Id}";
            card.AddToClassList("match");
            card.AddToClassList("panel");
            if (match.Id == 18)
                card.AddToClassList("gold-edge");
            if (match.Id != 18 && match.Id == selectedMatch)
                card.AddToClassList("selected-match");
            var title = Row("between");
            title.Add(Text($"Матч {match.Id}", "card-title"));
            title.Add(Text(match.Status, "chip", match.Id == 18 ? "accent-fill" : "raised",
                match.Id == 17 ? "gold-text" : "plain"));
            card.Add(title);
            for (int i = 0; i < match.Entries.Length; i++)
            {
                bool winner = match.Id == 17 && i == match.Entries.Length - 1;
                card.Add(Text(match.Entries[i], "match-name",
                    winner || (match.Id == 18 && i == 0) ? "raised" : "plain",
                    winner ? "gold-text" : "plain"));
            }
            return card;
        }

        private void RenderMatchDetail(VisualElement detail, Match match)
        {
            detail.Clear();
            detail.Add(Text($"Матч {match.Id}", "section-title"));
            detail.Add(Text($"Раунд · {RoundNames[match.Round]}", "muted"));
            detail.Add(Text(match.Status, "chip", "raised", match.Id == 18 ? "gold-text" : "plain"));
            detail.Add(Rule());
            detail.Add(Text("Участники", "card-title"));
            foreach (string entry in match.Entries)
                detail.Add(match.Id == 18 ? TableRow(entry, "25 %") : TableRow(entry));
            detail.Add(Rule());
            detail.Add(Text("Победитель пройдёт в следующий раунд.", "muted"));
            detail.Add(Actions(Button("Показать на колесе", () =>
            {
                if (match.Id == 18 && bracketOrigin == Screen.Wheel && CurrentSession != null)
                    Navigate(Screen.Wheel);
                else
                    Notify("Просмотр матча", "Матч из демонстрационной сетки. Можно вернуться к текущей крутке через шапку.");
            }, "primary")));
        }

        // Walk from the final through the actual feeder slots, including byes.
        // Each semifinal owns one side and its two feeders own the upper/lower quarters.
        private static int[] BracketQuarters(WheelSession session)
        {
            var quarters = new int[session.Matches.Count];
            for (int i = quarters.Length - 1; i >= 0; i--)
            {
                var match = session.Matches[i];
                for (int slot = 0; slot < match.Slots.Count; slot++)
                {
                    int feeder = match.Slots[slot].Match;
                    if (feeder < 0)
                        continue;
                    quarters[feeder] = match.Stage switch
                    {
                        MatchStage.Final => slot * 2,
                        MatchStage.Semifinal => quarters[i] + slot,
                        _ => quarters[i]
                    };
                }
            }
            return quarters;
        }

        private void BuildStoredBracket(VisualElement content, WheelSession session, bool embedded = false)
        {
            bool compact = this.compact && !embedded;
            content.AddToClassList("bracket-page");
            if (!embedded)
                Header(content, compact ? "Сетка" : $"Сетка · {session.Pack}", Button(
                    bracketOrigin == Screen.History ? "К истории" : "К колесу",
                    () => Navigate(bracketOrigin), "primary", "arrow-left"));

            var layout = Element("bracket-layout");
            var canvas = compact ? Element("bracket-compact") : Element("bracket-scroll", "edge");
            layout.Add(canvas);
            var detail = Card("battle-detail");
            detail.style.display = DisplayStyle.None;
            if (!compact)
                layout.Add(detail);

            var rounds = session.Matches.GroupBy(match => match.Round).ToArray();
            int[] quarters = BracketQuarters(session);
            int current = session.Active ? session.NextMatch : -1;
            BracketGraphic diagram = null;
            Vector2 translation = default;
            var positions = new Dictionary<int, Vector2>();
            const float width = 226;
            bool showing = false;
            Action<int> setZoom = null;
            int? savedZoom = null;
            canvas.RegisterCallback<GeometryChangedEvent>(_ => CenterSelection());
            detail.RegisterCallback<GeometryChangedEvent>(_ => CenterSelection());
            var toolbar = Element("toolbar");
            if (embedded)
                toolbar.Add(Button("", () => OpenBracket(Screen.Wheel), "gold", "fullscreen", "Развернуть сетку"));
            toolbar.Add(Search("", bracketSearch, value =>
            {
                bracketSearch = value;
                showing = false;
                Refresh();
            }));
            if (current >= 0)
                toolbar.Add(Button("К текущему матчу", () =>
                {
                    selectedMatch = current + 1;
                    roundIndex = session.Matches[current].Round;
                    bracketSearch = "";
                    RenderPage();
                    if (compact)
                        ScrollToMatch();
                }, "primary"));
            if (!compact)
            {
                EnablePan(canvas, delta =>
                {
                    translation += delta;
                    TransformDiagram();
                });
                toolbar.Add(ZoomControls(canvas, Mathf.RoundToInt(bracketZoom * 100), 30, 200,
                    (percent, anchor) =>
                    {
                        float scale = percent / 100f;
                        // Keep the same diagram point under the pointer, without scroll clamping.
                        translation = anchor - (anchor - translation) * (scale / bracketZoom);
                        bracketZoom = scale;
                        TransformDiagram();
                    }, change => setZoom = change));
            }
            content.Add(toolbar);
            if (compact)
            {
                var roundsScroll = new ScrollView(ScrollViewMode.Horizontal);
                roundsScroll.AddToClassList("bracket-name-scroll");
                var buttons = Row("bracket-tabs");
                foreach (var group in rounds)
                {
                    int round = group.Key;
                    buttons.Add(Button(RoundTitle(session, group.First()), () =>
                    {
                        roundIndex = round;
                        RenderPage();
                    }, round == roundIndex ? "gold" : "small"));
                }
                roundsScroll.Add(buttons);
                content.Add(roundsScroll);
            }
            content.Add(layout);
            Refresh();

            void TransformDiagram()
            {
                if (diagram == null)
                    return;
                diagram.style.translate = new Translate(translation.x, translation.y);
                diagram.style.scale = new Scale(new Vector3(bracketZoom, bracketZoom, 1));
            }

            void CenterSelection()
            {
                if (compact || positions.Count == 0 || !(canvas.contentRect.width > 0))
                    return;
                if (!positions.TryGetValue(selectedMatch - 1, out var point))
                    point = positions[positions.Keys.Min()];
                float available = canvas.contentRect.width;
                if (showing && detail.layout.width > 0)
                {
                    available = Mathf.Max(0, available - detail.layout.width - 6);
                    int fit = Mathf.FloorToInt(10 * available / (width + 34)) * 10;
                    if (fit >= 30 && fit < Mathf.RoundToInt(bracketZoom * 100))
                    {
                        savedZoom ??= Mathf.RoundToInt(bracketZoom * 100);
                        setZoom(fit);
                    }
                }
                translation = new Vector2(available / 2, canvas.contentRect.height / 2)
                    - (point + Vector2.right * (width / 2)) * bracketZoom;
                TransformDiagram();
            }

            void Inspect(int index)
            {
                selectedMatch = index + 1;
                roundIndex = session.Matches[index].Round;
                showing = true;
                if (bracketSearch.Length != 0 && !session.Matches[index].Slots.Any(MatchesSearch))
                {
                    bracketSearch = "";
                    toolbar.Q<TextField>().SetValueWithoutNotify("");
                }
                Refresh();
            }

            void Refresh()
            {
                if (!showing && savedZoom.HasValue)
                {
                    setZoom(savedZoom.Value);
                    savedZoom = null;
                }
                canvas.Clear();
                positions.Clear();
                detail.Clear();
                detail.style.display = showing ? DisplayStyle.Flex : DisplayStyle.None;
                if (showing)
                {
                    int index = selectedMatch - 1;
                    VisualElement host = compact ? Dialog($"Матч {selectedMatch}") : detail;
                    BuildBattleCard(host, session, index, current, Inspect, () =>
                    {
                        showing = false;
                        Refresh();
                    }, embedded, compact);
                    themes.Apply(host);
                }

                var graph = new BracketGraphic(themes);
                const float stride = 258;
                int finalRound = rounds.Length - 1;
                float diagramWidth = 2 * finalRound * stride + width + 24;
                graph.style.width = diagramWidth;
                var heights = new float[4];
                var centers = new float[quarters.Length];
                float CardHeight(WheelMatch match) => 64 + 26 * match.Slots.Count;
                for (int i = 0; i < quarters.Length; i++)
                {
                    var match = session.Matches[i];
                    if (match.Round != 0)
                        break;
                    int quarter = quarters[i];
                    centers[i] = heights[quarter] + CardHeight(match) / 2;
                    heights[quarter] += CardHeight(match) + 18;
                }
                float half = Mathf.Max(208, heights.Max() + 22);
                for (int i = 0; i < quarters.Length; i++)
                {
                    var match = session.Matches[i];
                    int quarter = quarters[i];
                    if (match.Stage is MatchStage.Final or MatchStage.Semifinal)
                        centers[i] = half;
                    else if (match.Round == 0)
                        centers[i] += (quarter % 2) * half + (half - heights[quarter]) / 2;
                    else
                        centers[i] = match.Slots.Average(slot => centers[slot.Match]);
                }
                for (int i = 0; i < session.Matches.Count; i++)
                {
                    WheelMatch match = session.Matches[i];
                    if (compact && bracketSearch.Length == 0 && match.Round != roundIndex)
                        continue;
                    if (bracketSearch.Length != 0 && !match.Slots.Any(MatchesSearch))
                        continue;

                    int index = i;
                    var card = Button("", () => Inspect(index));
                    card.name = $"match-{i + 1}";
                    card.AddToClassList("match");
                    card.AddToClassList("panel");
                    bool selected = showing && i != current && i + 1 == selectedMatch;
                    card.EnableInClassList("gold-edge", i == current);
                    card.EnableInClassList("selected-match", selected);
                    card.Add(Text(RoundTitle(session, match), "small", "gold-text"));
                    var heading = Row("between");
                    heading.Add(Text($"Матч {i + 1}", "card-title"));
                    heading.Add(Text(MatchStatus(match, i), "chip", i == current ? "accent-fill" : "raised"));
                    card.Add(heading);
                    foreach (MatchSlot slot in match.Slots)
                        card.Add(Text(SlotName(slot), "match-name",
                            session.Resolve(slot) == match.Winner && match.Winner >= 0 ? "gold-text" : "plain"));
                    if (compact)
                        canvas.Add(card);
                    else
                    {
                        int column = quarters[i] < 2 ? match.Round : 2 * finalRound - match.Round;
                        float y = centers[i] - CardHeight(match) / 2;
                        float x = 12 + column * stride;
                        Place(card, x, y);
                        positions.Add(i, new Vector2(x, centers[i]));
                        card.style.height = CardHeight(match);
                        card.style.paddingTop = 5;
                        card.style.paddingBottom = 5;
                        foreach (Label label in card.Query<Label>().ToList())
                            label.style.fontSize = label.ClassListContains("chip") ? 10 : 13;
                        graph.Add(card);
                        if (selected || i == current)
                        {
                            var highlight = new MatchHighlight(themes, selected, i == current);
                            Place(highlight, x, y);
                            highlight.style.height = CardHeight(match);
                            graph.Add(highlight);
                        }
                    }
                }
                if (!compact)
                {
                    foreach (var position in positions)
                    {
                        foreach (MatchSlot slot in session.Matches[position.Key].Slots)
                        {
                            if (!positions.TryGetValue(slot.Match, out Vector2 start))
                                continue;
                            Vector2 end = position.Value;
                            if (start.x < end.x)
                                start.x += width;
                            else
                                end.x += width;
                            graph.Connect(start, end);
                        }
                    }
                    graph.style.height = 2 * half;
                    diagram = graph;
                    if (positions.Count > 0)
                    {
                        canvas.Add(graph);
                        CenterSelection();
                    }
                }
                if (positions.Count == 0 && !compact && bracketSearch.Length != 0 || compact && canvas.childCount == 0)
                    canvas.Add(Text("Матчи не найдены.", "muted"));
                themes.Apply(layout);

                void Place(VisualElement element, float x, float y)
                {
                    element.style.position = Position.Absolute;
                    element.style.left = x;
                    element.style.top = y;
                    element.style.width = width;
                }
            }

            bool MatchesSearch(MatchSlot slot)
            {
                int candidate = session.Resolve(slot);
                return LibraryMatches(SlotName(slot), bracketSearch) || candidate >= 0 &&
                    LibraryMatches(session.Candidates[candidate].Adviser ?? "", bracketSearch);
            }

            string SlotName(MatchSlot slot)
            {
                int candidate = session.Resolve(slot);
                return candidate >= 0 ? session.Candidates[candidate].Name : $"Победитель матча {slot.Match + 1}";
            }

            string MatchStatus(WheelMatch match, int index) => match.Winner >= 0
                ? (match.Slots.Count == 1 ? "Автопроход" : "Завершён")
                : index == current ? "Текущий" : "Не начался";
        }

        private void BuildBattleCard(VisualElement host, WheelSession session, int index, int current,
            Action<int> inspect, Action close, bool embedded, bool mobile)
        {
            var match = session.Matches[index];
            var options = session.MatchOptions(index);
            bool played = match.Winner >= 0;
            bool waiting = options.Any(item => item.Index < 0);
            bool bye = options.Length == 1;
            string status = played ? bye ? "Автопроход" : "Завершён"
                : index == current ? "Текущий" : !waiting ? "Готов к матчу"
                : options.All(item => item.Index < 0) ? "Ожидает участников" : "Группа собирается";
            if (!mobile)
            {
                var heading = Row("between");
                heading.Add(Text($"Матч {index + 1}", "section-title"));
                heading.Add(Button("", close, "flat", "close", "Закрыть карточку"));
                host.Add(heading);
            }
            var meta = Row("between", "wrap", "battle-meta");
            meta.Add(Text(RoundTitle(session, match), "gold-text", "strong"));
            meta.Add(Text(status, "chip", played ? "raised" : "battle-status"));
            host.Add(meta);
            VisualElement body = host;
            if (!mobile)
            {
                body = new ScrollView
                {
                    horizontalScrollerVisibility = ScrollerVisibility.Hidden,
                    verticalScrollerVisibility = ScrollerVisibility.Hidden
                };
                body.AddToClassList("wheel-list");
                host.Add(body);
            }

            var table = Element("battle-table", "edge");
            body.Add(table);
            var head = Row("battle-row", "raised");
            head.Add(Text("Участник", "grow", "small"));
            if (!waiting)
                head.Add(Text(played ? "До крутки" : "В матче", "battle-value", "small"));
            if (!played && options.Any(item => item.Index >= 0))
                head.Add(Text("В турнире", "battle-value", "small"));
            table.Add(head);
            for (int i = 0; i < options.Length; i++)
            {
                WheelOption option = options[i];
                int source = match.Slots[i].Match;
                bool won = played && option.Index == match.Winner;
                var row = Row("battle-row", "edge", won ? "gold-edge" : "plain");
                table.Add(row);
                var dot = Element("battle-dot");
                dot.style.backgroundColor = option.Index < 0 ? themes[AppThemes.Role.Muted]
                    : themes.ParticipantColor(session, option.Index);
                row.Add(dot);
                if (option.Index < 0)
                {
                    row.Add(Text($"Победитель матча {source + 1}", "battle-identity"));
                    row.Add(Button($"Матч {source + 1} →", () => inspect(source), "small"));
                    continue;
                }
                var candidate = session.Candidates[option.Index];
                var identity = Element("battle-identity");
                row.Add(identity);
                identity.Add(Text(candidate.Name, "strong", won ? "gold-text" : "plain"));
                if (!string.IsNullOrWhiteSpace(candidate.Adviser))
                    identity.Add(Text($"Советчик · {candidate.Adviser}", "small", "muted"));
                if (source >= 0)
                    identity.Add(Button($"Из матча {source + 1}", () => inspect(source), "small"));
                if (played)
                    identity.Add(Text(won ? "Победитель" : "Выбыл", "small", won ? "gold-text" : "muted"));
                if (!waiting)
                    row.Add(Text(Probability(option.SpinChance), "battle-value"));
                if (!played)
                    row.Add(Text(Probability(option.WinChance), "battle-value"));
            }
            if (waiting)
                body.Add(Text("Шансы в матче появятся, когда определятся все участники.", "small", "muted", "notice", "edge"));
            if (played && !bye)
            {
                var step = session.Journal.FirstOrDefault(item => !item.Discarded && item.Match == index);
                string source = step == null ? "Нет данных" : step.ExternalOffset >= 0 ? "RANDOM.ORG" : "Локальный";
                var audit = Row("between", "wrap", "battle-link");
                audit.Add(Text($"Источник · {source}", "small"));
                audit.Add(Button("Проверить результат", () =>
                {
                    var dialog = Dialog($"Проверка · Матч {index + 1}");
                    BuildAuditControls(dialog, session);
                    themes.Apply(dialog);
                }, "small"));
                body.Add(audit);
            }
            int next = session.Matches.FindIndex(item => item.Slots.Any(slot => slot.Match == index));
            var onward = Row("between", "battle-link");
            onward.Add(Text(next < 0 ? "Финал турнира" : played ? "Победитель прошёл" : "Победитель проходит",
                "gold-text", "grow", "strong"));
            if (next >= 0)
                onward.Add(Button($"Матч {next + 1} →", () => inspect(next), "small"));
            host.Add(onward);
            bool history = !embedded && bracketOrigin == Screen.History;
            host.Add(Button(history ? "Вернуться к истории" : "Вернуться к колесу", () =>
            {
                if (mobile)
                    CloseOverlay();
                if (embedded)
                    SelectWheelTab(0);
                else
                    Navigate(bracketOrigin);
            }, "primary"));
        }

        private static string RoundTitle(WheelSession session, WheelMatch match)
        {
            int roundsLeft = session.Matches[^1].Round - match.Round;
            return match.Stage == MatchStage.Qualification ? $"1/{1 << roundsLeft} финала" : RoundNames[(int)match.Stage];
        }

        private void ScrollToMatch()
        {
            VisualElement root = page;
            root.schedule.Execute(() =>
            {
                VisualElement match = root.Q($"match-{selectedMatch}");
                if (match == null)
                    return;
                var scroll = root.Q<ScrollView>(className: "bracket-scroll") ?? pageScroll;
                scroll?.ScrollTo(match);
            });
        }
    }
}
