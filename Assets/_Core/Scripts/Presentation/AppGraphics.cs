using System;
using System.Collections.Generic;
using AnimeWheel.Domain;
using UnityEngine;
using UnityEngine.UIElements;
using Role = AnimeWheel.Presentation.AppThemes.Role;

namespace AnimeWheel.Presentation
{
    internal sealed class ThemeIcon : VisualElement
    {
        private readonly AppThemes theme;
        private readonly string icon;
        private readonly bool filled;

        public ThemeIcon(AppThemes theme, string icon, bool filled = false)
        {
            this.theme = theme;
            this.icon = icon;
            this.filled = filled;
            pickingMode = PickingMode.Ignore;
            AddToClassList("icon");
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext context)
        {
            Painter2D pen = context.painter2D;
            Color ink = theme[ClassListContains("gold-text") ? Role.Gold : filled ? Role.OnAccent : Role.Text];
            pen.strokeColor = ink;
            pen.fillColor = ink;
            pen.lineWidth = Mathf.Max(1f, contentRect.width / 15f);
            pen.lineCap = LineCap.Round;
            pen.lineJoin = LineJoin.Round;

            switch (icon)
            {
                case "palette":
                    Circle(12, 12, 10);
                    Circle(6, 12, 1.6f, true);
                    Circle(10, 7, 1.6f, true);
                    Circle(16, 8, 1.6f, true);
                    Circle(15, 16, 2.4f);
                    break;
                case "home":
                    Line(2, 11, 12, 3, 22, 11);
                    Line(5, 10, 5, 21, 10, 21, 10, 15, 14, 15, 14, 21, 19, 21, 19, 10);
                    break;
                case "add":
                    Line(12, 3, 12, 21);
                    Line(3, 12, 21, 12);
                    break;
                case "catalog":
                    Line(2, 8, 12, 3, 22, 8, 12, 13, 2, 8);
                    Line(2, 12, 12, 17, 22, 12);
                    Line(2, 16, 12, 21, 22, 16);
                    break;
                case "calendar":
                    Line(3, 5, 21, 5, 21, 21, 3, 21, 3, 5);
                    Line(3, 10, 21, 10);
                    Line(8, 3, 8, 7);
                    Line(16, 3, 16, 7);
                    Circle(8, 15, 1, true);
                    Circle(13, 15, 1, true);
                    break;
                case "history":
                    Circle(12, 12, 9);
                    Line(12, 6, 12, 12, 16, 15);
                    break;
                case "wheel":
                    Circle(12, 12, 9);
                    Circle(12, 12, 2, true);
                    Line(12, 3, 12, 21);
                    Line(4, 8, 20, 16);
                    Line(4, 16, 20, 8);
                    break;
                case "music":
                    Line(8, 18, 8, 6, 20, 3, 20, 15);
                    Circle(5, 18, 3, true);
                    Circle(17, 15, 3, true);
                    break;
                case "settings":
                    Circle(12, 12, 6.8f);
                    Circle(12, 12, 2.5f);
                    Line(12, 2, 12, 5);
                    Line(12, 19, 12, 22);
                    Line(2, 12, 5, 12);
                    Line(19, 12, 22, 12);
                    Line(5, 5, 7, 7);
                    Line(17, 17, 19, 19);
                    Line(5, 19, 7, 17);
                    Line(17, 7, 19, 5);
                    break;
                case "menu":
                    Line(2, 5, 22, 5);
                    Line(2, 12, 22, 12);
                    Line(2, 19, 22, 19);
                    break;
                case "more":
                    Circle(12, 5, 1.6f, true);
                    Circle(12, 12, 1.6f, true);
                    Circle(12, 19, 1.6f, true);
                    break;
                case "chevron-up":
                    Line(5, 15, 12, 8, 19, 15);
                    break;
                case "snowflake":
                    Line(12, 2, 12, 22);
                    Line(3, 7, 21, 17);
                    Line(3, 17, 21, 7);
                    Line(9, 4, 12, 7, 15, 4);
                    Line(9, 20, 12, 17, 15, 20);
                    Line(3, 10, 7, 9, 6, 5);
                    Line(18, 19, 17, 15, 21, 14);
                    Line(3, 14, 7, 15, 6, 19);
                    Line(18, 5, 17, 9, 21, 10);
                    break;
                case "play":
                    Polygon(7, 3, 21, 12, 7, 21);
                    break;
                case "pause":
                    Polygon(6, 4, 10, 4, 10, 20, 6, 20);
                    Polygon(14, 4, 18, 4, 18, 20, 14, 20);
                    break;
                case "shuffle":
                    Line(2, 6, 6, 6, 16, 18, 22, 18);
                    Line(18, 14, 22, 18, 18, 22);
                    Line(2, 18, 6, 18, 9, 14.4f);
                    Line(13, 9.6f, 16, 6, 22, 6);
                    Line(18, 2, 22, 6, 18, 10);
                    break;
                case "previous":
                    Polygon(19, 4, 8, 12, 19, 20);
                    Line(4, 4, 4, 20);
                    break;
                case "next":
                    Polygon(5, 4, 16, 12, 5, 20);
                    Line(20, 4, 20, 20);
                    break;
                case "volume":
                    Line(2, 8, 6, 8, 12, 3, 12, 21, 6, 16, 2, 16, 2, 8);
                    Line(16, 8, 18, 12, 16, 16);
                    Line(19, 5, 22, 12, 19, 19);
                    break;
                case "search":
                    Circle(10, 10, 6.5f);
                    Line(15, 15, 21, 21);
                    break;
                case "close":
                    Line(5, 5, 19, 19);
                    Line(19, 5, 5, 19);
                    break;
                case "arrow-left":
                    Line(21, 12, 3, 12, 10, 5);
                    Line(3, 12, 10, 19);
                    break;
                case "upload":
                case "download":
                    if (icon == "upload")
                    {
                        Line(12, 16, 12, 3, 7, 8);
                        Line(12, 3, 17, 8);
                    }
                    else
                    {
                        Line(12, 3, 12, 16, 7, 11);
                        Line(12, 16, 17, 11);
                    }
                    Line(3, 14, 3, 21, 21, 21, 21, 14);
                    break;
                case "grid":
                    Line(3, 3, 10, 3, 10, 10, 3, 10, 3, 3);
                    Line(14, 3, 21, 3, 21, 10, 14, 10, 14, 3);
                    Line(3, 14, 10, 14, 10, 21, 3, 21, 3, 14);
                    Line(14, 14, 21, 14, 21, 21, 14, 21, 14, 14);
                    break;
                case "people":
                    Circle(9, 7, 3.4f);
                    Circle(18, 7, 2.5f);
                    Line(2, 21, 2, 18, 5, 14, 13, 14, 16, 18, 16, 21, 2, 21);
                    Line(17, 14, 20, 14, 22, 17, 22, 21, 20, 21);
                    break;
                case "journal":
                    Line(3, 5, 21, 5, 21, 19, 3, 19, 3, 5);
                    Line(8, 10, 17, 10);
                    Line(8, 14, 17, 14);
                    break;
                case "check":
                    Line(5, 12, 10, 17, 20, 6);
                    break;
                case "trash":
                    Line(4, 6, 20, 6);
                    Line(9, 5, 9, 3, 15, 3, 15, 5);
                    Line(6, 6, 7, 21, 17, 21, 18, 6);
                    Line(10, 10, 10, 17);
                    Line(14, 10, 14, 17);
                    break;
                case "fullscreen":
                    Line(3, 8, 3, 3, 8, 3);
                    Line(16, 3, 21, 3, 21, 8);
                    Line(21, 16, 21, 21, 16, 21);
                    Line(8, 21, 3, 21, 3, 16);
                    break;
                default:
                    Circle(12, 12, 8);
                    Line(12, 11, 12, 16);
                    Line(12, 8, 12, 8.2f);
                    break;
            }

            Vector2 Point(float x, float y) => new(x * contentRect.width / 24f, y * contentRect.height / 24f);

            void Trace(float[] points)
            {
                pen.BeginPath();
                pen.MoveTo(Point(points[0], points[1]));
                for (int i = 2; i < points.Length; i += 2)
                    pen.LineTo(Point(points[i], points[i + 1]));
            }

            void Line(params float[] points)
            {
                Trace(points);
                pen.Stroke();
            }

            void Polygon(params float[] points)
            {
                Trace(points);
                pen.ClosePath();
                pen.Fill();
            }

            void Circle(float x, float y, float radius, bool fill = false)
            {
                pen.BeginPath();
                pen.Arc(Point(x, y), radius * contentRect.width / 24f, 0, 360);
                pen.ClosePath();
                if (fill)
                    pen.Fill();
                else
                    pen.Stroke();
            }
        }
    }

    // The supplied 1536 × 1024 sheets contain three badges and three matching swatches.
    // Sample just those regions, leaving the example wheels out of the rendered design.
    internal readonly struct SectorArt
    {
        private static readonly string[] Sheets = { "SectorsJokerA", "SectorsJokerB", "SectorsRerollA", "SectorsRerollB" };
        private static readonly Texture2D[] Loaded = new Texture2D[4];
        private static readonly Rect[] Swatches =
        {
            Pixels(31, 208, 460, 462), Pixels(539, 209, 456, 461), Pixels(1046, 209, 459, 461),
            Pixels(30, 207, 465, 464), Pixels(537, 208, 461, 463), Pixels(1042, 209, 466, 462),
            Pixels(21, 211, 472, 455), Pixels(533, 212, 470, 454), Pixels(1044, 211, 472, 455),
            Pixels(21, 211, 470, 455), Pixels(533, 211, 470, 455), Pixels(1044, 211, 471, 455)
        };
        private static readonly Rect[] Badges =
        {
            Icon(119, 102, 86), Icon(627, 102, 86), Icon(1135, 102, 85),
            Icon(118, 101, 86), Icon(626, 101, 86), Icon(1135, 101, 86),
            Icon(108, 102, 81), Icon(620, 102, 82), Icon(1132, 102, 83),
            Icon(108, 101, 81), Icon(620, 101, 82), Icon(1132, 101, 83)
        };

        private static Rect Pixels(float x, float y, float w, float h) =>
            new(x / 1536, 1 - (y + h) / 1024, w / 1536, h / 1024);
        private static Rect Icon(float x, float y, float radius) =>
            Pixels(x - radius, y - radius, 2 * radius, 2 * radius);

        public readonly Texture2D Texture;
        public readonly Rect Pattern;
        private readonly Rect badge;

        public SectorArt(WheelCandidate candidate)
        {
            if (candidate.Special == SpecialSector.None)
            {
                Texture = candidate.Reddit ? Resources.Load<Texture2D>("RedditCircuit") : null;
                Pattern = new Rect(0, 0, 1, 1);
                badge = default;
                return;
            }
            int index = (candidate.Special == SpecialSector.Reroll ? 6 : 0) + Mathf.Clamp(candidate.Design, 0, 5);
            int sheet = index / 3;
            if (Loaded[sheet] == null) Loaded[sheet] = Resources.Load<Texture2D>(Sheets[sheet]);
            Texture = Loaded[sheet];
            Pattern = Swatches[index];
            badge = Badges[index];
        }

        public static void SetBadge(VisualElement dot, WheelCandidate candidate, Color color) =>
            new SectorArt(candidate).ShowBadge(dot, color);

        public void ShowBadge(VisualElement dot, Color color)
        {
            dot.Clear();
            dot.style.backgroundColor = color;
            if (Texture == null) return;
            if (badge.width == 0)
            {
                dot.style.backgroundColor = (Color)new Color32(255, 78, 16, 255);
                dot.Add(WheelDecorations.RedditBadge());
                return;
            }
            var image = new Image { image = Texture, uv = badge, scaleMode = ScaleMode.StretchToFill,
                pickingMode = PickingMode.Ignore };
            image.AddToClassList("absolute");
            dot.Add(image);
        }
    }

    internal sealed class WheelGraphic : VisualElement
    {
        private readonly AppThemes theme;
        internal const float HubRatio = 0.323f * 0.8f;
        private readonly IReadOnlyList<Color> colors;
        private readonly IReadOnlyList<string> names;
        private readonly float[] boundaries;
        private readonly SectorArt[] art;
        private readonly List<Texture2D> surfaces = new();
        private readonly int highlight;
        private readonly bool space;
        private Color Neon => Color.Lerp(theme[Role.Accent], new Color32(32, 174, 255, 255), .8f);
        private readonly VisualElement rotor;
        private readonly VisualElement rim;
        private readonly Label caption;
        private readonly Label count;
        private readonly List<(VisualElement Box, Label Outline, Label Text)> labels = new();

        public WheelGraphic(AppThemes theme, IReadOnlyList<string> names, bool elimination,
            IReadOnlyList<int> weights, IReadOnlyList<Color> colors, WheelCandidate[] candidates, int highlight, bool space)
        {
            this.theme = theme;
            this.names = names;
            this.colors = colors;
            art = Array.ConvertAll(candidates, candidate => new SectorArt(candidate));
            foreach (var style in art)
                if (!surfaces.Contains(style.Texture)) surfaces.Add(style.Texture);
            this.highlight = highlight;
            this.space = space;

            boundaries = new float[names.Count + 1];
            long total = 0;
            foreach (int weight in weights)
                total += weight;
            long offset = 0;
            for (int i = 0; i < names.Count; i++)
            {
                offset += weights[i];
                boundaries[i + 1] = (float)(offset * 360.0 / total);
            }
            AddToClassList("wheel-graphic");
            pickingMode = PickingMode.Ignore;
            rotor = Absolute();
            rotor.generateVisualContent += DrawSectors;
            Add(rotor);
            if (names.Count is > 0 and <= 16)
            {
                foreach (string name in names)
                {
                    // UI Toolkit centres the outline on glyph edges. Draw the full bold face over it.
                    var box = new VisualElement { pickingMode = PickingMode.Ignore };
                    box.style.position = Position.Absolute;
                    rotor.Add(box);
                    labels.Add((box, Layer(), Layer()));

                    Label Layer()
                    {
                        var label = new Label(name.Replace('\n', ' ').Replace('\r', ' '))
                        {
                            enableRichText = false,
                            pickingMode = PickingMode.Ignore
                        };
                        label.AddToClassList("absolute");
                        label.AddToClassList("sector-label");
                        box.Add(label);
                        return label;
                    }
                }
            }

            rim = Absolute();
            rim.generateVisualContent += DrawRim;
            Add(rim);
            caption = new Label(elimination ? "Осталось" : "Участников") { pickingMode = PickingMode.Ignore };
            count = new Label(names.Count.ToString()) { pickingMode = PickingMode.Ignore };
            caption.AddToClassList("wheel-hub-caption");
            count.AddToClassList("wheel-hub-count");
            Add(caption);
            Add(count);
            RegisterCallback<GeometryChangedEvent>(evt =>
            {
                float size = evt.newRect.width;
                if (size <= 0)
                    return;
                PositionLabels(size);
            });
        }

        public float Angle { get; private set; }
        public Label PointerTitle;
        public VisualElement PointerColor;
        private int pointed = -1;

        public void SetAngle(float angle)
        {
            Angle = angle;
            rotor.style.rotate = new Rotate(new Angle(angle));
            if (PointerTitle == null || names.Count == 0) return;
            float bearing = Mathf.Repeat(-angle, 360f);
            int index = Array.BinarySearch(boundaries, bearing);
            index = Math.Min(names.Count - 1, index < 0 ? ~index - 1 : index);
            PointAt(index);
        }

        public void PointAt(int index)
        {
            if (index < 0 || index == pointed || PointerTitle == null) return;
            pointed = index;
            PointerTitle.text = names[index].Replace('\r', ' ').Replace('\n', ' ');
            PointerTitle.tooltip = names[index];
            art[index].ShowBadge(PointerColor, colors[index]);
        }

        public void RefreshColors()
        {
            caption.style.color = theme[Role.Text];
            count.style.color = theme[Role.Gold];
            for (int i = 0; i < labels.Count; i++)
            {
                Color fill = colors[i].linear;
                float luminance = fill.r * 0.2126f + fill.g * 0.7152f + fill.b * 0.0722f;
                bool dark = art[i].Texture == null && luminance > 0.24f;
                labels[i].Box.style.opacity = highlight >= 0 && highlight != i ? 0.46f : 1f;
                labels[i].Text.style.color = dark ? Color.black : Color.white;
                labels[i].Outline.style.color = labels[i].Outline.style.unityTextOutlineColor = dark ? Color.white : Color.black;
            }
            rotor.MarkDirtyRepaint();
            rim.MarkDirtyRepaint();
        }

        private static VisualElement Absolute()
        {
            var element = new VisualElement { pickingMode = PickingMode.Ignore };
            element.AddToClassList("absolute");
            return element;
        }

        private void PositionLabels(float size)
        {
            Vector2 center = new(size / 2f, size / 2f);
            float diameter = Mathf.Max(0, size - 30f);
            float inset = Mathf.Clamp(diameter * 0.037f, 9f, 28f);
            float width = diameter * (1f - HubRatio) / 2f - inset - diameter * 0.015f;
            float radius = diameter / 2f - inset - width / 2f;
            float height = Mathf.Clamp(size / 8.2f, 25f, 55f);
            for (int i = 0; i < labels.Count; i++)
            {
                float span = boundaries[i + 1] - boundaries[i];
                float degrees = -90f + (boundaries[i + 1] + boundaries[i]) / 2f;
                float radians = degrees * Mathf.Deg2Rad;
                var middle = center + new Vector2(Mathf.Cos(radians), Mathf.Sin(radians)) * radius;
                var label = labels[i].Box;
                label.style.display = span < 15f || diameter < 170f ? DisplayStyle.None : DisplayStyle.Flex;
                label.style.left = middle.x - width / 2f;
                label.style.top = middle.y - height / 2f;
                label.style.width = width;
                label.style.height = height;
                float fontSize = Mathf.Clamp(diameter / 28f, 11f, 21f);
                labels[i].Text.style.fontSize = labels[i].Outline.style.fontSize = fontSize;
                labels[i].Outline.style.unityTextOutlineWidth = fontSize * 0.11f;
                label.style.rotate = new Rotate(new Angle(degrees));
            }

            bool showCaption = diameter >= 355f;
            caption.style.display = showCaption ? DisplayStyle.Flex : DisplayStyle.None;
            caption.style.top = center.y - diameter * 0.071f;
            caption.style.fontSize = Mathf.Clamp(diameter / 33f, 10f, 20f);
            float countSize = Mathf.Clamp(diameter / (names.Count >= 1000 ? 13f : 10.5f), 12f, 49f);
            count.style.top = center.y - countSize * (showCaption ? 0.25f : 0.62f);
            count.style.fontSize = countSize;
            RefreshColors();
        }

        // gradient-32.svg uses white at 44% / 22%, the original hue, then black at
        // 4% / 14% / 29%. Extend the highlight to our smaller hub.
        private static readonly float[] Stops = { HubRatio - 0.01f, 0.353f, 0.49f, 0.68f, 0.84f, 0.94f, 1f };
        private static readonly float[] Light = { 0.44f, 0.44f, 0.22f, 0, -0.04f, -0.14f, -0.29f };

        public void Collapse(int removed, IReadOnlyList<int> remaining, float progress)
        {
            long total = 0;
            foreach (int weight in remaining) total += weight;
            long sum = 0;
            var original = initialAngles ??= (float[])boundaries.Clone();
            for (int i = 0; i < names.Count; i++)
            {
                if (i != removed) sum += remaining[i < removed ? i : i - 1];
                boundaries[i + 1] = Mathf.Lerp(original[i + 1], (float)(360d * sum / total), progress);
            }
            if (layout.width > 0) PositionLabels(layout.width);
        }

        private float[] initialAngles;

        private int Segments(int i) => Mathf.Max(1, Mathf.CeilToInt((boundaries[i + 1] - boundaries[i]) / 2f));

        private void DrawSectors(MeshGenerationContext context)
        {
            if (names.Count == 0 || !GetGeometry(out Vector2 center, out float radius))
                return;

            foreach (var surface in surfaces) DrawSurface(context, center, radius, surface);
            if (highlight >= 0) DrawSpotlight(context.painter2D, center, radius);
            if (space)
            {
                var rings = context.painter2D;
                rings.lineWidth = 1f;
                rings.strokeColor = new Color(1, 1, 1, .17f);
                for (int i = 0; i < 2; i++)
                {
                    rings.BeginPath();
                    rings.Arc(center, radius * (i == 0 ? .66f : .91f), 0, 360);
                    rings.Stroke();
                }
            }
            if (names.Count < 2 || names.Count > (space ? 100 : 32) || highlight >= 0)
                return;
            Painter2D pen = context.painter2D;
            pen.lineWidth = Mathf.Clamp(radius / 204f, 0.7f, 2.5f);
            pen.strokeColor = space ? new Color(.93f, .98f, 1, .8f) : theme[Role.Background];
            pen.BeginPath();
            for (int i = 0; i < names.Count; i++)
            {
                float radians = (boundaries[i] - 90f) * Mathf.Deg2Rad;
                var ray = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians)) * radius;
                pen.MoveTo(center + ray * HubRatio);
                pen.LineTo(center + ray);
            }
            pen.Stroke();
        }

        private void DrawSpotlight(Painter2D pen, Vector2 center, float radius)
        {
            float start = boundaries[highlight] - 90, end = boundaries[highlight + 1] - 90;
            Color gold = theme[Role.Gold];
            void Outline(float width, float alpha)
            {
                pen.lineWidth = width;
                pen.strokeColor = new Color(gold.r, gold.g, gold.b, alpha);
                pen.lineJoin = LineJoin.Round;
                pen.BeginPath();
                pen.Arc(center, radius, start, end);
                if (names.Count > 1)
                {
                    float angle = end * Mathf.Deg2Rad;
                    pen.LineTo(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (radius * HubRatio));
                    pen.Arc(center, radius * HubRatio, end, start, ArcDirection.CounterClockwise);
                }
                pen.ClosePath();
                pen.Stroke();
            }
            Outline(14f, .09f);
            Outline(8f, .25f);
            Outline(3f, 1f);
        }

        private void DrawSurface(MeshGenerationContext context, Vector2 center, float radius, Texture2D surface)
        {
            bool textured = surface != null;
            bool Included(int i) => art[i].Texture == surface;
            int strips = 0, count = 0;
            for (int i = 0; i < names.Count; i++)
                if (Included(i)) { strips += Segments(i); count++; }
            if (count == 0) return;
            int rings = Stops.Length;
            var mesh = context.Allocate((strips + count) * rings, strips * (rings - 1) * 6,
                surface);
            int vertex = 0;
            for (int i = 0; i < names.Count; i++)
            {
                if (!Included(i)) continue;
                int segments = Segments(i);
                bool dim = highlight >= 0 && highlight != i;
                Rect pattern = art[i].Pattern;
                bool narrow = pattern.width < 1 && boundaries[i + 1] - boundaries[i] <= 60;
                float middle = ((boundaries[i + 1] + boundaries[i]) * .5f - 90) * Mathf.Deg2Rad;
                Vector2 origin = narrow ? new Vector2(Mathf.Cos(middle), Mathf.Sin(middle)) * .55f : Vector2.zero;
                for (int step = 0; step <= segments; step++)
                {
                    float angle = Mathf.Lerp(boundaries[i], boundaries[i + 1], (float)step / segments);
                    float radians = (angle - 90f) * Mathf.Deg2Rad;
                    var direction = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
                    for (int k = 0; k < rings; k++, vertex++)
                    {
                        Vector2 offset = direction * Stops[k];
                        Color tint = textured ? Color.white :
                            Color.Lerp(colors[i], Light[k] > 0 ? Color.white : Color.black, Mathf.Abs(Light[k]));
                        if (space && !textured)
                        tint = Color.Lerp(tint, k < 3 ? Color.white : theme[Role.Background],
                            k < 3 ? .28f * (3 - k) / 3 : .28f * (k - 3) / 3);
                    if (dim) tint = Color.Lerp(tint, textured ? Color.black : theme[Role.Background], .78f);
                        mesh.SetNextVertex(new Vertex
                        {
                            position = new Vector3(center.x + offset.x * radius, center.y + offset.y * radius, Vertex.nearZ),
                            uv = pattern.center + Vector2.Scale(offset - origin,
                                new Vector2(pattern.width, -pattern.height)) * (narrow ? .94f : .5f),
                            tint = tint
                        });
                        if (step == 0 || k == 0) continue;
                        mesh.SetNextIndex((ushort)(vertex - rings - 1));
                        mesh.SetNextIndex((ushort)(vertex - rings));
                        mesh.SetNextIndex((ushort)vertex);
                        mesh.SetNextIndex((ushort)vertex);
                        mesh.SetNextIndex((ushort)(vertex - 1));
                        mesh.SetNextIndex((ushort)(vertex - rings - 1));
                    }
                }
            }
        }

        private void DrawRim(MeshGenerationContext context)
        {
            if (!GetGeometry(out Vector2 center, out float radius))
                return;
            Painter2D pen = context.painter2D;
            if (space)
            {
                Halo(radius + 9, 2, .38f);
                Halo(radius + 3, 10, .09f);
                Halo(radius + 2, 5, .25f);
                Halo(radius * HubRatio + 3, 8, .25f);
                Halo(radius * HubRatio + 2, 2, .9f);
            }
            pen.strokeColor = space ? Neon : theme[Role.Gold];
            pen.lineWidth = space ? 3f : 2.5f;
            void Halo(float r, float width, float alpha)
            {
                pen.lineWidth = width;
                pen.strokeColor = Neon * new Color(1, 1, 1, alpha);
                pen.BeginPath();
                pen.Arc(center, r, 0, 360);
                pen.Stroke();
            }
            pen.BeginPath();
            pen.Arc(center, radius, 0, 360);
            pen.ClosePath();
            if (names.Count == 0)
            {
                pen.fillColor = theme[Role.Panel];
                pen.Fill();
            }
            pen.Stroke();

            if (space) pen.strokeColor = Color.Lerp(Neon, Color.white, .75f);
            pen.fillColor = theme[Role.Background];
            pen.BeginPath();
            pen.Arc(center, radius * HubRatio, 0, 360);
            pen.ClosePath();
            pen.Fill();
            pen.Stroke();

            float top = center.y - radius - 5f;
            float arrow = Mathf.Clamp(radius * 0.076f, 8f, 18f);
            pen.fillColor = theme[Role.Gold];
            pen.strokeColor = theme[Role.Background];
            pen.lineJoin = LineJoin.Round;
            pen.lineWidth = 1.4f;
            pen.BeginPath();
            if (space)
            {
                pen.fillColor = Neon;
                pen.strokeColor = theme[Role.Gold];
                pen.MoveTo(new Vector2(center.x, 1));
                pen.LineTo(new Vector2(center.x - arrow * .72f, top + 5));
                pen.LineTo(new Vector2(center.x, top + 2 * arrow));
                pen.LineTo(new Vector2(center.x + arrow * .72f, top + 5));
                pen.ClosePath();
                pen.Fill();
                pen.Stroke();
                pen.strokeColor = Color.white;
                pen.BeginPath();
                pen.MoveTo(new Vector2(center.x, 4));
                pen.LineTo(new Vector2(center.x, top + 1.6f * arrow));
                pen.Stroke();
                return;
            }
            pen.MoveTo(new Vector2(center.x - arrow, Mathf.Max(2, top)));
            pen.LineTo(new Vector2(center.x + arrow, Mathf.Max(2, top)));
            pen.LineTo(new Vector2(center.x, top + arrow * 1.85f));
            pen.ClosePath();
            pen.Fill();
            pen.Stroke();
        }

        // The 16-step loading indicator keeps its continuous gradient.

        internal static Color SectorColor(AppThemes theme, int index, int count)
        {
            float phase = count > 50 ? index * 0.618034f : index / Mathf.Max(1f, count);
            float range = Mathf.Repeat(phase, 1f) * 6f;
            int current = Mathf.FloorToInt(range);
            return Color.Lerp(theme[Role.Wheel1 + current], theme[Role.Wheel1 + (current + 1) % 6], range - current);
        }

        private bool GetGeometry(out Vector2 center, out float radius)
        {
            center = contentRect.center;
            radius = Mathf.Min(contentRect.width, contentRect.height) / 2f - 15f;
            return radius > 0;
        }
    }

    internal static class WheelDecorations
    {
        public static VisualElement StylePreview(AppThemes theme, bool space)
        {
            var icon = new VisualElement { pickingMode = PickingMode.Ignore };
            icon.style.width = icon.style.height = 24;
            icon.style.marginRight = 9;
            icon.generateVisualContent += context =>
            {
                var pen = context.painter2D;
                var center = new Vector2(12, 12);
                for (int i = 0; i < 6; i++)
                {
                    pen.fillColor = space ? Color.Lerp(theme[Role.Background], theme[Role.Accent], i * .12f)
                        : theme[Role.Wheel1 + i * 5];
                    pen.BeginPath();
                    pen.MoveTo(center);
                    pen.Arc(center, 11, i * 60, i * 60 + 60);
                    pen.ClosePath();
                    pen.Fill();
                }
                pen.lineWidth = 1.6f;
                pen.strokeColor = space ? new Color32(80, 196, 255, 255) : theme[Role.Gold];
                pen.BeginPath();
                pen.Arc(center, 11, 0, 360);
                pen.Stroke();
                pen.fillColor = theme[Role.Text];
                pen.BeginPath();
                pen.Arc(center, 3, 0, 360);
                pen.Fill();
            };
            return icon;
        }

        public static VisualElement Starfield(AppThemes theme, WheelGraphic wheel)
        {
            var layer = new VisualElement { pickingMode = PickingMode.Ignore };
            layer.AddToClassList("absolute");
            layer.generateVisualContent += context =>
            {
                var pen = context.painter2D;
                var bounds = wheel.layout;
                float radius = bounds.width * .5f - 15f;
                if (!(radius > 0)) return;
                float time = Time.unscaledTime;
                for (int i = 0; i < 94; i++)
                {
                    float depth = Mathf.Repeat(i * .7548777f, 1f);
                    float phase = i * 2.39996f + time * (.03f + depth * .09f);
                    float pulse = .5f + .5f * Mathf.Sin(time * (1.3f + depth) + i * .93f);
                    float distance = radius + 5 + depth * radius * .4f + 4 * pulse;
                    Vector2 pos = bounds.center + new Vector2(Mathf.Cos(phase), Mathf.Sin(phase)) * distance;
                    if (!layer.contentRect.Contains(pos)) continue;
                    Color c = i % 4 == 0 ? theme[Role.Gold] :
                        Color.Lerp(new Color32(105, 189, 255, 255), theme[Role.Accent], depth);
                    float size = (1.1f + 1.5f * pulse) * (1f - .5f * depth);
                    pen.fillColor = c * new Color(1, 1, 1, .12f * pulse);
                    pen.BeginPath();
                    pen.Arc(pos, size * 2.8f, 0, 360);
                    pen.Fill();
                    pen.strokeColor = c * new Color(1, 1, 1, .28f + .72f * pulse);
                    pen.lineWidth = 1.3f;
                    pen.BeginPath();
                    pen.MoveTo(pos - Vector2.right * size);
                    pen.LineTo(pos + Vector2.right * size);
                    pen.MoveTo(pos - Vector2.up * size);
                    pen.LineTo(pos + Vector2.up * size);
                    pen.Stroke();
                }
            };
            layer.schedule.Execute(layer.MarkDirtyRepaint).Every(40);
            return layer;
        }

        public static VisualElement RedditBadge()
        {
            var badge = new VisualElement { pickingMode = PickingMode.Ignore };
            badge.AddToClassList("absolute");
            badge.generateVisualContent += context =>
            {
                var p = context.painter2D;
                float scale = badge.contentRect.width / 32;
                Color orange = new Color32(255, 78, 16, 255);
                Vector2 At(float x, float y) => new Vector2(x, y) * scale;
                void Disc(float x, float y, float radius, Color color)
                {
                    p.fillColor = color;
                    p.BeginPath();
                    p.Arc(At(x, y), radius * scale, 0, 360);
                    p.Fill();
                }
                p.lineWidth = 1.4f * scale;
                p.strokeColor = Color.white;
                p.BeginPath();
                p.MoveTo(At(16, 13));
                p.LineTo(At(18, 5));
                p.LineTo(At(24, 6));
                p.Stroke();
                Disc(24, 6, 2.2f, Color.white);
                Disc(6, 16, 3.1f, Color.white);
                Disc(26, 16, 3.1f, Color.white);
                p.BeginPath();
                p.MoveTo(At(5, 19));
                p.BezierCurveTo(At(5, 8), At(27, 8), At(27, 19));
                p.BezierCurveTo(At(27, 29), At(5, 29), At(5, 19));
                p.Fill();
                Disc(11.5f, 17.5f, 2, orange);
                Disc(20.5f, 17.5f, 2, orange);
                p.strokeColor = orange;
                p.BeginPath();
                p.MoveTo(At(12, 22));
                p.BezierCurveTo(At(14, 24), At(18, 24), At(20, 22));
                p.Stroke();
            };
            return badge;
        }

        public static VisualElement WinnerBanner(AppThemes theme)
        {
            var banner = new VisualElement { pickingMode = PickingMode.Ignore };
            banner.style.width = 196;
            banner.style.height = 43;
            var text = new Label("Победитель");
            text.AddToClassList("gold-text");
            text.AddToClassList("center-text");
            text.AddToClassList("strong");
            text.style.marginTop = 22;
            banner.Add(text);
            banner.generateVisualContent += context =>
            {
                var p = context.painter2D;
                p.strokeColor = p.fillColor = theme[Role.Gold];
                p.lineWidth = 1.5f;
                p.BeginPath();
                p.MoveTo(new Vector2(6, 33));
                p.LineTo(new Vector2(40, 33));
                p.MoveTo(new Vector2(156, 33));
                p.LineTo(new Vector2(190, 33));
                p.Stroke();
                p.BeginPath();
                p.MoveTo(new Vector2(82, 6));
                p.LineTo(new Vector2(91, 12));
                p.LineTo(new Vector2(98, 2));
                p.LineTo(new Vector2(105, 12));
                p.LineTo(new Vector2(114, 6));
                p.LineTo(new Vector2(110, 20));
                p.LineTo(new Vector2(86, 20));
                p.ClosePath();
                p.Fill();
                for (int i = -1; i <= 1; i++)
                {
                    p.BeginPath();
                    p.Arc(new Vector2(98 + i * 16, i == 0 ? 2 : 6), 2f, 0, 360);
                    p.Fill();
                }
            };
            return banner;
        }

        public static VisualElement Confetti(AppThemes theme, double started)
        {
            var layer = new VisualElement { pickingMode = PickingMode.Ignore };
            layer.AddToClassList("absolute");
            layer.style.overflow = Overflow.Hidden;
            layer.generateVisualContent += context =>
            {
                var p = context.painter2D;
                float age = (float)(Time.unscaledTimeAsDouble - started);
                var rng = new System.Random(481);
                float Sample() => (float)rng.NextDouble();
                for (int i = 0; i < 82; i++)
                {
                    float t = age - Sample() * .85f;
                    float x = Sample(), speed = Sample(), phase = Sample() * 6.28f;
                    if (t <= 0 || t >= 2.6f) continue;
                    float angle = t * (4 + speed * 7) + phase;
                    float y = -10 + (t * (.12f + speed * .22f) + .13f * t * t) * layer.contentRect.height;
                    if (y < 82 && x > .26f && x < .74f) continue;
                    Vector2 center = new(x * layer.contentRect.width + 19 * Mathf.Sin(t * 3 + phase), y);
                    var axis = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (3 + 3 * speed);
                    Color color = i % 3 == 0 ? theme[Role.Gold] : theme[Role.Wheel1 + i % 32];
                    color.a = Mathf.Clamp01((2.6f - t) * 2);
                    p.strokeColor = color;
                    p.lineWidth = 1 + 4 * Mathf.Abs(Mathf.Cos(angle * .8f));
                    p.BeginPath();
                    p.MoveTo(center - axis);
                    p.LineTo(center + axis);
                    p.Stroke();
                }
            };
            layer.schedule.Execute(layer.MarkDirtyRepaint).Every(20).Until(() => Time.unscaledTimeAsDouble - started > 3.6);
            return layer;
        }
    }

    internal sealed class MatchHighlight : VisualElement
    {
        public MatchHighlight(AppThemes theme, bool selected, bool current)
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += context =>
            {
                var pen = context.painter2D;
                float w = contentRect.width, h = contentRect.height;
                if (w < 20 || h < 20)
                    return;
                Color gold = theme[Role.Gold], accent = theme[Role.Accent];
                if (current)
                {
                    Outline(13, gold * new Color(1, 1, 1, 0.10f));
                    Outline(7, gold * new Color(1, 1, 1, 0.22f));
                    Outline(2, gold);
                }
                if (selected)
                {
                    Outline(5, accent);
                    pen.fillColor = accent;
                    pen.BeginPath();
                    pen.MoveTo(new Vector2(w, h / 2 - 10));
                    pen.LineTo(new Vector2(w + 13, h / 2));
                    pen.LineTo(new Vector2(w, h / 2 + 10));
                    pen.ClosePath();
                    pen.Fill();
                }

                void Outline(float width, Color color)
                {
                    pen.lineWidth = width;
                    pen.strokeColor = color;
                    pen.BeginPath();
                    pen.MoveTo(new Vector2(9, 0));
                    pen.ArcTo(new Vector2(w, 0), new Vector2(w, h), 9);
                    pen.ArcTo(new Vector2(w, h), new Vector2(0, h), 9);
                    pen.ArcTo(new Vector2(0, h), Vector2.zero, 9);
                    pen.ArcTo(Vector2.zero, new Vector2(w, 0), 9);
                    pen.ClosePath();
                    pen.Stroke();
                }
            };
        }
    }

    internal sealed class BracketGraphic : VisualElement
    {
        private readonly AppThemes theme;
        private readonly List<(Vector2 from, Vector2 to)> links = new();

        public BracketGraphic(AppThemes theme)
        {
            this.theme = theme;
            AddToClassList("bracket-graphic");
            generateVisualContent += DrawLinks;
        }

        public void Connect(Vector2 from, Vector2 to) => links.Add((from, to));

        private void DrawLinks(MeshGenerationContext context)
        {
            Painter2D pen = context.painter2D;
            pen.strokeColor = theme[Role.Muted];
            pen.lineWidth = 1.45f;
            pen.lineJoin = LineJoin.Round;
            foreach ((Vector2 from, Vector2 to) in links)
            {
                float elbow = (from.x + to.x) * 0.5f;
                pen.BeginPath();
                pen.MoveTo(from);
                pen.LineTo(new Vector2(elbow, from.y));
                pen.LineTo(new Vector2(elbow, to.y));
                pen.LineTo(to);
                pen.Stroke();
            }
        }
    }
}
