using System;
using System.Collections.Generic;
using System.IO;
using AnimeWheel.Application;
using AnimeWheel.Infrastructure;
using UnityEngine;
using UnityEngine.UIElements;
using Role = AnimeWheel.Presentation.AppThemes.Role;

namespace AnimeWheel.Presentation
{
    internal sealed partial class AnimeWheelUi : IDisposable
    {
        private enum Screen { Home, Session, Catalog, Wheel, History, Music, Bracket, Appearance }

        private const float CompactWidth = 870f;
        private const string SampleKey = "AnimeWheel.LayoutSamples";
        private const string CatalogNameKey = "AnimeWheel.CatalogName";
        private string catalogName = PlayerPrefs.GetString(CatalogNameKey, "Каталог");
        private readonly VisualElement app;
        private readonly VisualElement navigation;
        private readonly VisualElement mobileHeader;
        private readonly VisualElement page;
        private readonly VisualElement player;
        private readonly VisualElement overlay;
        private readonly AppThemes themes = new();

        private Screen currentScreen;
        private Screen bracketOrigin = Screen.Wheel;
        private bool compact;
        private bool showSamples = PlayerPrefs.GetInt(SampleKey, 0) != 0;
        private readonly LocalDatabase database = new(UnityEngine.Application.persistentDataPath);
        private bool streamView;
        private bool menuOpen;
        private ScrollView pageScroll;
        private VisualElement dialogTrigger;
        private float volume = 70;

        private readonly ITextFileExchange files;
        private readonly WheelSessionService sessions;

        public AnimeWheelUi(VisualElement root, ITextFileExchange files)
        {
            this.files = files;
            sessions = new WheelSessionService(database, randomOrg);
            app = root.Q("app") ?? throw new InvalidOperationException("AnimeWheel.uxml is required.");
            navigation = app.Q("navigation");
            mobileHeader = app.Q("mobile-header");
            page = app.Q("page");
            player = app.Q("player");
            overlay = app.Q("overlay");
            app.focusable = true;
            Font runtimeFont = Resources.Load<Font>("AnimeWheel/GolosText")
                ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (runtimeFont != null)
                app.style.unityFont = runtimeFont;
            app.RegisterCallback<GeometryChangedEvent>(OnResize);
            app.RegisterCallback<KeyDownEvent>(OnKey);
            overlay.RegisterCallback<PointerDownEvent>(OnOverlayPointer);
            InitializeMusic();
            Render();
        }

        public void Dispose()
        {
            disposed = true;
            if (streamView)
                SetStream(false);
            lifetime.Cancel();
            lifetime.Dispose();
            app.UnregisterCallback<GeometryChangedEvent>(OnResize);
            app.UnregisterCallback<KeyDownEvent>(OnKey);
            overlay.UnregisterCallback<PointerDownEvent>(OnOverlayPointer);
            spinning?.Pause();
            autoSpin?.Pause();
            ReleaseMusic();
            themes.Dispose();
        }

        private bool ChangeData(Action change)
        {
            if (database.LoadError != null)
            {
                Notify("Ошибка чтения базы", database.LoadError);
                return false;
            }
            change();
            try
            {
                database.Save();
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                catalogSelection = null;
                historySelection = null;
                RenderPage();
                Notify("Ошибка записи базы", exception.Message);
                return false;
            }
        }

        private void OnOverlayPointer(PointerDownEvent evt)
        {
            if (evt.target == overlay)
                CloseOverlay();
        }

        private void OnResize(GeometryChangedEvent evt)
        {
            if (evt.target != app || evt.newRect.width <= 0)
                return;
            CloseChoices();
            bool useCompact = evt.newRect.width < CompactWidth;
            app.EnableInClassList("short-window", evt.newRect.height < 630);
            if (compact != useCompact)
            {
                compact = useCompact;
                SetMenu(false);
                Render();
            }
        }

        private void OnKey(KeyDownEvent evt)
        {
            if (evt.keyCode != KeyCode.Escape)
                return;
            if (choicePopup != null)
                CloseChoices();
            else if (!overlay.ClassListContains("hidden"))
                CloseOverlay();
            else if (menuOpen)
                SetMenu(false);
            else if (streamView)
                ToggleStream();
        }

        private void Navigate(Screen screen)
        {
            SetMenu(false);
            CloseOverlay();
            bool changed = currentScreen != screen;
            currentScreen = screen;
            if (screen != Screen.Wheel && streamView)
                SetStream(false);
            Render(changed);
        }

        private void Render(bool resetScroll = false)
        {
            app.EnableInClassList("compact", compact);
            app.EnableInClassList("stream-view", streamView);
            BuildNavigation();
            RenderPage(resetScroll);
        }

        private void RenderPage() => RenderPage(false);

        private void RenderPage(bool resetScroll)
        {
            float previous = resetScroll ? 0f : pageScroll?.scrollOffset.y ?? 0f;
            bool reuse = !resetScroll && currentScreen == Screen.Music && pageScroll != null;
            if (!reuse) page.Clear();
            var content = Element("page-content");
            if (currentScreen is Screen.Wheel or Screen.Session || (currentScreen is Screen.Bracket or Screen.Catalog) && !compact)
            {
                pageScroll = null;
                page.Add(content);
            }
            else
            {
                if (reuse)
                    pageScroll.Clear();
                else
                    pageScroll = new ScrollView { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
                pageScroll.AddToClassList("scroll-page");
                if (!reuse) page.Add(pageScroll);
                pageScroll.Add(content);
            }

            switch (currentScreen)
            {
                case Screen.Home: BuildHome(content); break;
                case Screen.Session: BuildSession(content); break;
                case Screen.Catalog: BuildCatalog(content); break;
                case Screen.Wheel: BuildWheel(content); break;
                case Screen.History: BuildHistory(content); break;
                case Screen.Music: BuildMusic(content); break;
                case Screen.Bracket: BuildBracket(content); break;
                case Screen.Appearance: BuildAppearance(content); break;
            }

            BuildPlayer();
            themes.Apply(app);
            if (!reuse && previous > 0 && pageScroll != null)
            {
                ScrollView scroll = pageScroll;
                scroll.schedule.Execute(() => scroll.scrollOffset = new Vector2(0, previous));
            }
        }

        private void BuildNavigation()
        {
            navigation.Clear();
            navigation.Add(Text("The Колесо", "brand"));
            navigation.Add(Text("v" + UnityEngine.Application.version, "version", "muted"));
            AddNavigation("Главная", Screen.Home, "home");
            AddNavigation("Новая сессия", Screen.Session, "add");
            AddNavigation(catalogName, Screen.Catalog, "catalog");
            AddNavigation("История", Screen.History, "history");
            AddNavigation("Музыка", Screen.Music, "music");
            if (ActiveSession != null || database.Data.Sessions.Exists(s => s.Id == displayedSessionId))
                AddNavigation("Колесо", Screen.Wheel, "wheel");
            var settings = AddNavigation("Настройки", Screen.Appearance, "settings");
            settings.AddToClassList("nav-bottom");

            mobileHeader.Clear();
            Button menu = Button("", () => SetMenu(!menuOpen), "flat", "menu", "Меню");
            menu.AddToClassList("only-mobile");
            mobileHeader.Add(menu);
            mobileHeader.Add(Text("The Колесо", "brand", "grow", "center-text"));
            Button appearance = Button("", () => Navigate(Screen.Appearance), "flat", "settings", "Настройки приложения");
            appearance.AddToClassList("only-mobile");
            mobileHeader.Add(appearance);
        }

        private Button AddNavigation(string title, Screen screen, string icon)
        {
            bool selected = currentScreen == screen ||
                (screen == bracketOrigin && currentScreen == Screen.Bracket);
            Button button = Button(title, () =>
            {
                if (screen == Screen.Wheel)
                {
                    wheelPanelOpen = false;
                    if (ActiveSession is { } active && displayedSessionId != active.Id)
                    {
                        ResumeWheel(active);
                        return;
                    }
                }
                Navigate(screen);
                if (screen == Screen.Wheel && automatic)
                    ScheduleNextSpin();
            }, selected ? "primary" : "flat", icon);
            button.AddToClassList("nav-item");
            navigation.Add(button);
            return button;
        }

        private void SetMenu(bool open)
        {
            menuOpen = open && compact;
            navigation.EnableInClassList("open", menuOpen);
            if (menuOpen)
                navigation.BringToFront();
            else
                navigation.SendToBack();
        }

        private void OpenBracket(Screen origin)
        {
            bracketOrigin = origin;
            var session = origin == Screen.History ? historySelection?.Wheel : CurrentSession;
            bracketSessionId = session?.Id;
            if (origin != Screen.Wheel || wheelTab != 1)
                SelectCurrentMatch(session);
            Navigate(Screen.Bracket);
        }

        private void SelectCurrentMatch(AnimeWheel.Domain.WheelSession session)
        {
            selectedMatch = session == null ? 18 : Mathf.Min(session.NextMatch + 1, session.Matches.Count);
            roundIndex = selectedMatch > 0 && session != null ? session.Matches[selectedMatch - 1].Round : 0;
            bracketSearch = "";
        }

        private VisualElement Dialog(string title)
        {
            if (overlay.ClassListContains("hidden"))
                dialogTrigger = app.focusController?.focusedElement as VisualElement;
            overlay.Clear();
            overlay.RemoveFromClassList("hidden");
            var dialog = Card("dialog", "surface");
            overlay.Add(dialog);
            var close = Button("", CloseOverlay, "flat", "close", "Закрыть");
            Header(dialog, title, close);
            var scroll = new ScrollView { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            scroll.AddToClassList("scroll-page");
            dialog.Add(scroll);
            overlay.schedule.Execute(() =>
            {
                themes.Apply(overlay);
                close.Focus();
            });
            return scroll;
        }

        private void CloseOverlay()
        {
            if (overlay.ClassListContains("hidden"))
                return;
            overlay.AddToClassList("hidden");
            overlay.Clear();
            if (dialogTrigger?.panel != null)
                dialogTrigger.Focus();
            dialogTrigger = null;
        }

        private void Notify(string title, string body)
        {
            VisualElement dialog = Dialog(title);
            dialog.Add(Text(body));
            dialog.Add(Actions(Button("Закрыть", CloseOverlay, "primary")));
        }

        private static VisualElement Element(params string[] classes)
        {
            var element = new VisualElement();
            foreach (string className in classes)
                element.AddToClassList(className);
            return element;
        }

        private static Label Text(string text, params string[] classes)
        {
            var label = new Label(text);
            label.AddToClassList("text");
            foreach (string className in classes)
                label.AddToClassList(className);
            return label;
        }

        private Button Button(string text, Action clicked, string variant = "", string icon = null, string description = null)
        {
            var button = new Button(clicked);
            button.AddToClassList("button");
            switch (variant)
            {
                case "primary": button.AddToClassList("accent-fill"); break;
                case "gold": button.AddToClassList("gold-text"); button.AddToClassList("gold-edge"); break;
                case "flat": button.AddToClassList("flat"); break;
                case "small": button.AddToClassList("small-button"); button.AddToClassList("edge"); break;
                default: button.AddToClassList("edge"); break;
            }
            if (icon != null)
                button.Add(new ThemeIcon(themes, icon, variant == "primary"));
            if (text.Length != 0)
                button.Add(Text(text));
            else
                button.AddToClassList("icon-only");
            if (description != null)
                button.tooltip = description;
            return button;
        }

        private static VisualElement Header(VisualElement content, string title, params VisualElement[] actions)
        {
            var header = Element("page-header", "edge");
            header.Add(Text(title, "heading"));
            if (actions.Length > 0)
                header.Add(Actions(actions));
            content.Add(header);
            return header;
        }

        private Toggle SettingSwitch(string title, bool enabled = false)
        {
            var toggle = new Toggle { value = enabled };
            toggle.AddToClassList("setting-switch");
            var name = Text(title, "grow");
            var state = Text("", "small", "switch-state");
            var track = Element("switch-track", "edge");
            var knob = Element("switch-knob");
            track.Add(knob);
            toggle.Add(name);
            toggle.Add(state);
            toggle.Add(track);
            toggle.RegisterValueChangedCallback(evt => Update(evt.newValue));
            Update(enabled);
            return toggle;

            void Update(bool on)
            {
                state.text = on ? "Вкл." : "Выкл.";
                state.EnableInClassList("gold-text", on);
                state.EnableInClassList("muted", !on);
                track.EnableInClassList("check-fill", on);
                track.EnableInClassList("raised", !on);
                knob.EnableInClassList("on", on);
                themes.Apply(toggle);
            }
        }

        private static TextField Field(string value = "", bool multiline = false)
        {
            if (value == null)
                value = string.Empty;
            var field = new TextField { multiline = multiline, value = value };
            field.textEdition.hidePlaceholderOnFocus = true;
            if (multiline)
            {
                field.verticalScrollerVisibility = ScrollerVisibility.Auto;
                field.RegisterCallback<KeyDownEvent>(evt =>
                {
                    if (field.isReadOnly || !evt.shiftKey ||
                        evt.keyCode is not (KeyCode.Return or KeyCode.KeypadEnter))
                        return;
                    int start = Math.Min(field.cursorIndex, field.selectIndex);
                    int end = Math.Max(field.cursorIndex, field.selectIndex);
                    field.value = field.value.Remove(start, end - start).Insert(start, "\n");
                    field.SelectRange(start + 1, start + 1);
                    evt.StopImmediatePropagation();
                }, TrickleDown.TrickleDown);
            }
            field.AddToClassList("field");
            field.EnableInClassList("multiline", multiline);
            return field;
        }

        private VisualElement Search(string placeholder, string value, Action<string> change)
        {
            var row = Element("search");
            TextField field = Field(value);
            field.textEdition.placeholder = placeholder;
            field.AddToClassList("grow");
            field.RegisterValueChangedCallback(evt => change(evt.newValue));
            row.Add(field);
            row.Add(new ThemeIcon(themes, "search"));
            return row;
        }

        private VisualElement choicePopup;
        private Button choiceAnchor;

        private static ThemeIcon DropdownArrow(AppThemes theme)
        {
            var arrow = new ThemeIcon(theme, "chevron-up") { name = "dropdown-arrow" };
            arrow.style.rotate = new Rotate(new Angle(180));
            return arrow;
        }

        private sealed class ChoiceField : Button
        {
            private readonly Label caption = Text("", "grow");
            public string value { get; private set; }
            public event Action<string> Changed;

            public ChoiceField(AppThemes themes, string initial, Action<string> change)
            {
                AddToClassList("button");
                AddToClassList("dropdown");
                AddToClassList("panel");
                AddToClassList("edge");
                Add(caption);
                Add(DropdownArrow(themes));
                Changed = change;
                SetValueWithoutNotify(initial);
            }

            public void SetValueWithoutNotify(string next) => caption.text = value = next;

            public void Choose(string next)
            {
                if (next == value)
                    return;
                SetValueWithoutNotify(next);
                Changed?.Invoke(next);
            }
        }

        private ChoiceField Dropdown(string value, string[] options, Action<string> change)
        {
            var field = new ChoiceField(themes, value, change);
            field.clicked += () => OpenChoices(field, options);
            field.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                if (choiceAnchor == field)
                    CloseChoices();
            });
            return field;
        }

        private Button ActionsMenu(string tooltip, string[] options, Action<string> select)
        {
            var menu = Button("", null, "flat", "more", tooltip);
            menu.clicked += () => OpenChoices(menu, options, null, select);
            menu.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                if (menu == choiceAnchor)
                    CloseChoices();
            });
            return menu;
        }

        private void CloseChoices()
        {
            choicePopup?.RemoveFromHierarchy();
            choicePopup = null;
            var arrow = choiceAnchor?.Q<ThemeIcon>("dropdown-arrow");
            if (arrow != null) arrow.style.rotate = new Rotate(new Angle(180));
            choiceAnchor?.Focus();
            choiceAnchor = null;
        }

        private void OpenChoices(ChoiceField field, string[] options) =>
            OpenChoices(field, options, field.value, field.Choose);

        private void OpenChoices(Button field, string[] options, string current, Action<string> select, bool wheelStyles = false, Func<string, bool> selected = null)
        {
            CloseChoices();
            choiceAnchor = field;
            var arrow = field.Q<ThemeIcon>("dropdown-arrow");
            if (arrow != null) arrow.style.rotate = new Rotate(new Angle(0));
            var shade = choicePopup = Element("choice-layer");
            app.Add(shade);
            shade.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.target == shade)
                    CloseChoices();
            });
            var menu = new ScrollView { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            menu.AddToClassList("choice-menu");
            menu.AddToClassList("panel");
            menu.AddToClassList("edge");
            shade.Add(menu);
            Rect rect = app.WorldToLocal(field.worldBound);
            float width = Mathf.Min(Mathf.Max(rect.width, wheelStyles ? 222 : current == null ? 211 : 175), app.layout.width - 16);
            float below = app.layout.height - rect.yMax - 12;
            float height = Mathf.Min(options.Length * 40 + 10, 290);
            bool above = below < height && rect.yMin > below;
            menu.style.width = width;
            menu.style.height = Mathf.Min(height, above ? rect.yMin - 12 : below);
            menu.style.left = Mathf.Clamp(rect.x, 8, app.layout.width - width - 8);
            if (above)
                menu.style.bottom = app.layout.height - rect.yMin + 4;
            else
                menu.style.top = rect.yMax + 4;

            var items = new List<Button>();
            foreach (string option in options)
            {
                bool active = selected?.Invoke(option) ?? option == current;
                var item = Button(option, () =>
                {
                    CloseChoices();
                    select(option);
                }, active ? "primary" : "flat", active ? "check" : null);
                if (wheelStyles)
                    item.Insert(0, WheelDecorations.StylePreview(themes, option == options[1]));
                item.AddToClassList("choice-item");
                item.AddToClassList("edge");
                menu.Add(item);
                items.Add(item);
            }
            themes.Apply(shade);
            int index = Math.Max(0, Array.IndexOf(options, current));
            void FocusChoice()
            {
                items[index].Focus();
                menu.ScrollTo(items[index]);
            }
            menu.RegisterCallback<NavigationMoveEvent>(evt =>
            {
                index = (items.IndexOf(evt.target as Button) +
                    (evt.direction == NavigationMoveEvent.Direction.Up ? -1 : 1) + items.Count) % items.Count;
                FocusChoice();
                evt.StopPropagation();
            });
            menu.schedule.Execute(FocusChoice);
        }

        private static VisualElement Card(params string[] classes)
        {
            var card = Element("card", "panel", "edge");
            foreach (string className in classes)
                card.AddToClassList(className);
            return card;
        }

        private static VisualElement Row(params string[] classes)
        {
            var row = Element("row");
            foreach (string className in classes)
                row.AddToClassList(className);
            return row;
        }

        private static VisualElement Rule() => Element("rule", "edge");

        private static VisualElement Actions(params VisualElement[] controls)
        {
            var container = Element("actions");
            for (int i = 0; i < controls.Length; i++)
            {
                if (i < controls.Length - 1)
                    controls[i].AddToClassList("space-after");
                container.Add(controls[i]);
            }
            return container;
        }

        private static VisualElement FieldLine(string name, VisualElement control)
        {
            var line = Element("field-line");
            line.Add(Text(name));
            line.Add(control);
            return line;
        }

        private static VisualElement TableRow(params string[] columns)
        {
            var row = Element("table-row", "edge");
            for (int i = 0; i < columns.Length; i++)
                row.Add(Text(columns[i], i == 0 ? "strong" : "plain"));
            return row;
        }

        private VisualElement Tabs(string[] labels, int active, Action<int> select)
        {
            var tabs = Element("tabs", "edge");
            for (int i = 0; i < labels.Length; i++)
            {
                int index = i;
                Button tab = Button(labels[i], () => select(index), "flat");
                tab.AddToClassList("tab");
                tab.EnableInClassList("active", i == active);
                tab.EnableInClassList("gold-text", i == active);
                tabs.Add(tab);
            }
            return tabs;
        }

        private void BuildAppearance(VisualElement content)
        {
            content.AddToClassList("theme-settings");
            Header(content, "Настройки приложения");
            var catalogCard = Card();
            catalogCard.Add(Text("Название каталога", "section-title"));
            TextField caption = Field(catalogName);
            caption.maxLength = 24;
            caption.textEdition.placeholder = "Например, Фильмы";
            catalogCard.Add(caption);
            catalogCard.Add(Actions(Button("Сохранить название", () =>
            {
                catalogName = string.IsNullOrWhiteSpace(caption.value) ? "Каталог" : caption.value.Trim();
                PlayerPrefs.SetString(CatalogNameKey, catalogName);
                PlayerPrefs.Save();
                Render();
            }, "primary")));
            content.Add(catalogCard);
            VisualElement themeCard = Card();
            content.Add(themeCard);
            themeCard.Add(Text("Оформление", "section-title"));
            var names = new List<string>();
            var ids = new List<string>();
            foreach (AppTheme theme in themes.All)
            {
                names.Add(theme.title);
                ids.Add(theme.id);
            }
            ChoiceField selector = Dropdown(themes.Current.title, names.ToArray(), selected =>
            {
                themes.Select(ids[names.IndexOf(selected)]);
                RenderPage();
            });

            var tools = Actions(selector, Button("Создать копию", () =>
            {
                themes.CreateCopy();
                RenderPage();
            }, "primary", "add"));
            tools.AddToClassList("theme-toolbar");
            if (!themes.IsBuiltIn)
            {
                tools.Add(Button("Удалить", () =>
                {
                    VisualElement dialog = Dialog("Удалить тему?");
                    dialog.Add(Text(themes.Current.title));
                    dialog.Add(Actions(Button("Отмена", CloseOverlay), Button("Удалить", () =>
                    {
                        themes.DeleteCurrent();
                        CloseOverlay();
                        RenderPage();
                    }, "primary")));
                }, "", "trash"));
            }
            themeCard.Add(tools);
            if (themes.IsBuiltIn)
                themeCard.Add(Text("Встроенная тема по референсам. Создайте копию, чтобы изменить палитру.", "muted", "small"));
            else
            {
                TextField name = Field(themes.Current.title);
                name.isDelayed = true;
                name.maxLength = 42;
                name.RegisterValueChangedCallback(evt =>
                {
                    if (themes.Rename(evt.newValue))
                        RenderPage();
                    else
                        name.SetValueWithoutNotify(themes.Current.title);
                });
                themeCard.Add(FieldLine("Название темы", name));
            }

            themeCard.Add(Rule());
            themeCard.Add(Text("Цвета темы", "section-title"));
            var grid = Element("theme-grid");
            themeCard.Add(grid);
            var error = Text("Введите HEX-цвет, например #C485F5.", "notice", "error-text", "error-edge", "hidden");
            for (int i = 0; i < AppThemes.Labels.Length; i++)
            {
                int index = i;
                var role = Row("theme-role");
                var sample = Element("swatch", "edge");
                sample.style.backgroundColor = themes[(Role)i];
                role.Add(sample);
                role.Add(Text(AppThemes.Labels[i], "small"));
                TextField hex = Field(themes.ColorHex(i));
                hex.tooltip = AppThemes.Labels[i];
                hex.isReadOnly = themes.IsBuiltIn;
                hex.isDelayed = true;
                hex.maxLength = 8;
                hex.RegisterValueChangedCallback(evt =>
                {
                    bool valid = themes.SetColor(index, evt.newValue);
                    error.EnableInClassList("hidden", valid);
                    if (valid)
                    {
                        hex.SetValueWithoutNotify(themes.ColorHex(index));
                        sample.style.backgroundColor = themes[(Role)index];
                        themes.Apply(app);
                    }
                    else
                    {
                        hex.SetValueWithoutNotify(themes.ColorHex(index));
                    }
                });
                role.Add(hex);
                grid.Add(role);
            }
            themeCard.Add(error);

            VisualElement preview = Card();
            content.Add(preview);
            preview.Add(Text("Предпросмотр", "section-title"));
            preview.Add(Text("Выбранный вариант", "gold-text", "strong"));
            preview.Add(Text("Вторичный текст", "muted"));
            Button active = Button("Основное действие", null, "primary");
            active.focusable = false;
            preview.Add(Actions(active));

            var examples = SettingSwitch("Демонстрационные данные", showSamples);
            examples.RegisterValueChangedCallback(evt =>
            {
                showSamples = evt.newValue;
                PlayerPrefs.SetInt(SampleKey, showSamples ? 1 : 0);
                PlayerPrefs.Save();
                RenderPage();
            });
            preview.Add(examples);
            preview.Add(Actions(Button("Резервная копия", OpenBackup, "gold", "download")));
        }
    }
}
