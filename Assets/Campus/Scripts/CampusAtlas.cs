using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace HasuCampus
{
    /// <summary>
    /// Places (P) as a map, the way an MMO's world map works: the campus from above (CampusMap.RenderArea, the minimap's
    /// view in more detail) with a node where each door stands (CampusDoors, the school steps' two entrances), coloured
    /// as its disc is; a click on one goes there. The school's 2F hallway, the dorm corridor and the club room open a map
    /// of their own: the hall's floor plan (CampusFloorPlan, from its collision mesh) with a node at each of its doors,
    /// the members' rooms by their faces. Beside the map, the place under the pointer (its card's picture, its names)
    /// and every place on the map in a list, with the off-campus Fes×LIVE venues, which no door on the campus leads to,
    /// under it. Her arrow where she is; the place she's in, or the building she's in, ringed. On the campus's map the
    /// members' faces where they walk (the minimap's pins); a click on the minimap opens it too.
    ///
    /// Keys: W/S or the arrows up and down move through the list, A/D or left and right to the next node that way on the
    /// map, Enter goes (or opens a building), Esc backs out to the campus, then closes; T the season / date, P or M closes.
    /// Drawn on the HUD's panel; CampusMenu owns it (its Open, Keys and Hide cover this too).
    /// </summary>
    public class CampusAtlas
    {
        /// <summary>A place on a map, or in its list only (no `at`).</summary>
        public sealed class Node
        {
            /// <summary>The place it goes to (a logical place, GoTo's), or for a building the map it opens.</summary>
            public string id;
            public string label, sub;
            /// <summary>Its name on the map where it's shorter than the list's ("Kaho" for Kaho's room), else null.</summary>
            public string mapLabel;
            public CampusDoors.DoorKind kind;
            /// <summary>Where it stands, in its map's space, or null for the list only.</summary>
            public Vector3? at;
            /// <summary>A building: it opens the map `id` instead of going there.</summary>
            public bool area;
            /// <summary>Whose room it is (her face on the map), or 0.</summary>
            public int cid;
            /// <summary>She's here (in it, or for a building, somewhere in it).</summary>
            public bool here;
            public Texture2D picture;
            /// <summary>A heading in the list before it, or null.</summary>
            public string section;

            internal VisualElement dot, row;
            internal Label name;
            internal Vector2 spot, px;
            internal float radius;
        }

        /// <summary>One map: the campus, or a hall's floor plan.</summary>
        public sealed class Sheet
        {
            public string id, title, ja;
            public Texture2D picture;
            /// <summary>A point in its space on the picture (0-1 across from the left, 0-1 down from the top).</summary>
            public Func<Vector3, Vector2> toUv;
            /// <summary>The direction on the floor that's the picture's top (for her arrow).</summary>
            public Vector2 up;
            public readonly List<Node> nodes = new List<Node>();
            /// <summary>Where she is in its space when she's in its place, and her facing (degrees), for her arrow.</summary>
            public Vector3? me;
            public float meYaw;
            /// <summary>The members on it now (their cid, where they are in its space), or null.</summary>
            public Func<IEnumerable<(int cid, Vector3 at)>> members;
            public float Aspect => picture != null ? picture.width / (float)picture.height : 16f / 9;
        }

        /// <summary>The panel's parts (reference px): the margins, the map's top, the side panel's width, its card, the map's edge.</summary>
        const float Margin = 40, Top = 124, SideW = 460, CardW = SideW - 40, CardH = CardW * 9 / 16, Edge = 3;
        static readonly Color Accent = new Color32(0x9d, 0xb8, 0xff, 0xff), Grey = new Color32(0x8a, 0x90, 0x9c, 0xff),
            LabelBack = new Color(0.06f, 0.06f, 0.1f, 0.82f), Soft = new Color(1, 1, 1, 0.75f);

        readonly CampusHud hud;
        readonly VisualElement layer, back, frame, canvas, picture, lines, arrow, listViewport, listContent, cardPicture;
        readonly Label title, titleJa, note, cardTitle, cardSub, cardHint, listTitle, seasonLabel;
        readonly List<Sheet> sheets = new List<Sheet>();
        /// <summary>The members' faces on the map shown, by cid.</summary>
        readonly Dictionary<int, VisualElement> pins = new Dictionary<int, VisualElement>();
        Sheet sheet;
        int selected;
        float offset;
        /// <summary>The map's picture as laid out (px, inside its edge).</summary>
        Vector2 size;
        bool reveal;
        Action season, close;

        public bool Open => layer.style.display == DisplayStyle.Flex;
        public IReadOnlyList<Sheet> Sheets => sheets;
        /// <summary>The map shown ("campus", "school", "dorm", "03"), its title, and its places' names (for checks).</summary>
        public string SheetId => sheet?.id;
        public string Title => title.text;
        public IEnumerable<string> Labels => sheet?.nodes.Select(n => n.label) ?? Enumerable.Empty<string>();
        public string Selected => sheet != null && selected < sheet.nodes.Count ? sheet.nodes[selected].label : null;
        /// <summary>How many members' faces are on the map shown (for checks).</summary>
        public int MembersShown => pins.Values.Count(p => p.style.display == DisplayStyle.Flex);

        public CampusAtlas(CampusHud hud)
        {
            this.hud = hud;
            layer = new VisualElement();
            layer.style.position = Position.Absolute;
            layer.style.left = layer.style.right = layer.style.top = layer.style.bottom = 0;
            layer.style.backgroundColor = new Color(0.02f, 0.03f, 0.07f, 0.9f);
            layer.RegisterCallback<ClickEvent>(e => e.StopPropagation()); // (a click on it is the map's, not the walk's)
            layer.RegisterCallback<WheelEvent>(e => e.StopPropagation());

            // the header: back to the campus (on a building's map), the map's names, the season / date and Close
            var head = new VisualElement();
            head.style.position = Position.Absolute;
            head.style.left = head.style.right = Margin;
            head.style.top = 28;
            head.style.height = 72;
            head.style.flexDirection = FlexDirection.Row;
            head.style.alignItems = Align.Center;
            back = Button("‹  Campus", "Esc", () => ShowSheet(CampusBootstrap.Campus), head, out _);
            back.style.marginRight = 28;
            title = hud.Text("", 40, head);
            titleJa = hud.Text("", 24, head, hud.JapaneseUiFontDef);
            titleJa.style.color = Soft;
            titleJa.style.marginLeft = 18;
            titleJa.style.flexGrow = 1;
            titleJa.style.unityTextAlign = TextAnchor.MiddleLeft;
            Button("", "T", () => season?.Invoke(), head, out seasonLabel).style.marginRight = 16;
            Button("Close", "P", Hide, head, out _);
            layer.Add(head);

            // the map, in what's left of the screen beside the side panel, fitted to it (Arrange)
            frame = new VisualElement { pickingMode = PickingMode.Ignore };
            frame.style.position = Position.Absolute;
            frame.style.left = Margin;
            frame.style.top = Top;
            frame.style.bottom = Margin;
            frame.style.right = Margin * 2 + SideW;
            frame.RegisterCallback<GeometryChangedEvent>(_ => Arrange());
            canvas = new VisualElement();
            canvas.style.position = Position.Absolute;
            canvas.style.overflow = Overflow.Hidden;
            canvas.style.backgroundColor = (Color)new Color32(0x0d, 0x14, 0x24, 0xff); // (the minimap's)
            CampusHud.Radius(canvas, 24);
            CampusHud.Border(canvas, Edge, new Color(1, 1, 1, 0.8f));
            picture = new VisualElement { pickingMode = PickingMode.Ignore };
            picture.style.position = Position.Absolute;
            picture.style.left = picture.style.top = picture.style.right = picture.style.bottom = 0;
            canvas.Add(picture);
            lines = new VisualElement { pickingMode = PickingMode.Ignore };
            lines.style.position = Position.Absolute;
            lines.style.left = lines.style.top = lines.style.right = lines.style.bottom = 0;
            lines.generateVisualContent += DrawLeaders;
            canvas.Add(lines);
            arrow = new VisualElement { pickingMode = PickingMode.Ignore };
            arrow.style.position = Position.Absolute;
            arrow.style.width = arrow.style.height = 40;
            arrow.generateVisualContent += CampusHud.DrawArrow;
            canvas.Add(arrow);
            frame.Add(canvas);
            note = hud.Text("", 26, frame);
            note.style.position = Position.Absolute;
            note.style.left = note.style.right = 0;
            note.style.top = Length.Percent(45);
            note.style.color = Soft;
            layer.Add(frame);

            // the side panel: the place under the pointer, then the list
            var side = new VisualElement();
            side.style.position = Position.Absolute;
            side.style.right = Margin;
            side.style.top = Top;
            side.style.bottom = Margin;
            side.style.width = SideW;
            side.style.paddingLeft = side.style.paddingRight = side.style.paddingTop = side.style.paddingBottom = 20;
            side.style.backgroundColor = new Color(0, 0, 0, 0.45f);
            CampusHud.Radius(side, 28);
            cardPicture = new VisualElement { pickingMode = PickingMode.Ignore };
            cardPicture.style.width = CardW;
            cardPicture.style.height = CardH;
            cardPicture.style.flexShrink = 0;
            cardPicture.style.backgroundColor = (Color)new Color32(0x1c, 0x22, 0x30, 0xff);
            cardPicture.style.unityBackgroundScaleMode = ScaleMode.ScaleAndCrop;
            CampusHud.Radius(cardPicture, 14);
            side.Add(cardPicture);
            cardTitle = OneLine(hud.Text("", 30, side));
            cardTitle.style.marginTop = 14;
            cardSub = OneLine(hud.Text("", 20, side, hud.JapaneseUiFontDef));
            cardSub.style.color = Soft;
            cardSub.style.marginTop = 2;
            cardHint = OneLine(hud.Text("", 20, side));
            cardHint.style.color = Accent;
            cardHint.style.marginTop = 6;
            listTitle = OneLine(hud.Text("", 20, side));
            listTitle.style.color = Grey;
            listTitle.style.marginTop = 22;
            listTitle.style.marginBottom = 8;
            // (scrolled by moving it up, as CampusMenu's: no theme for a ScrollView)
            listViewport = new VisualElement();
            listViewport.style.flexGrow = 1;
            listViewport.style.overflow = Overflow.Hidden;
            listContent = new VisualElement();
            listContent.style.position = Position.Absolute;
            listContent.style.left = listContent.style.right = listContent.style.top = 0;
            listViewport.Add(listContent);
            listViewport.RegisterCallback<WheelEvent>(e => { e.StopPropagation(); ScrollTo(offset + e.delta.y * 40); });
            side.Add(listViewport);
            layer.Add(side);

            layer.style.display = DisplayStyle.None;
            hud.Root.Add(layer);
        }

        /// <summary>A white pill with its key first and its words, clicked to `click`.</summary>
        VisualElement Button(string words, string key, Action click, VisualElement parent, out Label label)
        {
            var b = CampusHud.Pill(null, CampusHud.Ink);
            b.style.backgroundColor = Color.white;
            b.style.minHeight = 56;
            b.style.paddingLeft = b.style.paddingRight = 26;
            CampusHud.Radius(b, 28);
            CampusHud.KeyFirst(b, key, 38);
            label = hud.Text(words, 24, b);
            b.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); click(); });
            parent.Add(b);
            return b;
        }

        static Label OneLine(Label l)
        {
            l.style.unityTextAlign = TextAnchor.MiddleLeft;
            l.style.whiteSpace = WhiteSpace.NoWrap;
            l.style.overflow = Overflow.Hidden;
            l.style.textOverflow = TextOverflow.Ellipsis;
            return l;
        }

        /// <summary>
        /// Show the maps: the one with the place she's in (the campus, else the building she's in), the season / date's
        /// words on its button, and what the button and the close do.
        /// </summary>
        public void Show(IEnumerable<Sheet> maps, string seasonWords, Action pickSeason, Action closed = null)
        {
            sheets.Clear();
            sheets.AddRange(maps);
            seasonLabel.text = seasonWords;
            season = pickSeason;
            close = closed;
            var start = sheets.FirstOrDefault(s => s.id != CampusBootstrap.Campus && s.nodes.Any(n => n.here)) ?? sheets.FirstOrDefault();
            layer.style.display = DisplayStyle.Flex;
            ShowSheet(start?.id);
        }

        public void Hide()
        {
            if (!Open) return;
            layer.style.display = DisplayStyle.None;
            close?.Invoke();
        }

        public void Destroy() => layer.RemoveFromHierarchy();

        /// <summary>Show one of the maps (a building's, or the campus), the place she's in highlighted, else its first.</summary>
        public void ShowSheet(string id)
        {
            var s = sheets.FirstOrDefault(m => m.id == id);
            if (s == null) return;
            sheet = s;
            title.text = s.title;
            titleJa.text = s.ja ?? "";
            back.style.display = s.id != CampusBootstrap.Campus ? DisplayStyle.Flex : DisplayStyle.None;
            listTitle.text = s.id == CampusBootstrap.Campus ? "Places on the campus" : $"Places in the {char.ToLowerInvariant(s.title[0])}{s.title.Substring(1)}";
            picture.style.backgroundImage = s.picture != null ? new StyleBackground(s.picture) : new StyleBackground(StyleKeyword.None);
            canvas.style.display = s.picture != null ? DisplayStyle.Flex : DisplayStyle.None;
            note.text = s.picture != null ? "" : "Its floor plan isn't here (Local/collision_*.bin, tools/make_collision.py): the list has its places.";

            // the nodes and their names on the map, the rows in the list
            foreach (var child in canvas.Children().Where(c => c != picture && c != lines && c != arrow).ToList()) child.RemoveFromHierarchy();
            pins.Clear();
            listContent.Clear();
            ScrollTo(0);
            for (int i = 0; i < s.nodes.Count; i++)
            {
                var n = s.nodes[i];
                int at = i;
                n.dot = null;
                n.name = null;
                if (n.at.HasValue && s.picture != null)
                {
                    n.spot = s.toUv(n.at.Value);
                    n.dot = Dot(n);
                    n.dot.RegisterCallback<PointerEnterEvent>(_ => Select(at));
                    n.dot.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); Activate(at); });
                    canvas.Add(n.dot);
                    n.name = hud.Text(NameOnMap(n), n.cid > 0 ? 17 : 19, canvas);
                    n.name.style.position = Position.Absolute;
                    n.name.style.whiteSpace = WhiteSpace.NoWrap;
                    n.name.style.paddingLeft = n.name.style.paddingRight = 10;
                    n.name.style.paddingTop = n.name.style.paddingBottom = 3;
                    CampusHud.Radius(n.name, 12);
                    CampusHud.Border(n.name, 1, new Color(1, 1, 1, 0.35f)); // (its edge seen on the map's dark ground too)
                    // (its size known only once it's laid out: then the names are placed again)
                    n.name.RegisterCallback<GeometryChangedEvent>(e => { if (e.oldRect.size != e.newRect.size) Arrange(); });
                }
                if (n.section != null)
                {
                    var head = OneLine(hud.Text(n.section, 18, listContent));
                    head.style.color = Grey;
                    head.style.marginTop = 14;
                    head.style.marginBottom = 6;
                }
                n.row = Row(n);
                // (not scrolled to: the rows would move under a still pointer, and the next one under it be picked)
                n.row.RegisterCallback<PointerEnterEvent>(_ => Select(at, scroll: false));
                n.row.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); Activate(at); });
                listContent.Add(n.row);
            }
            arrow.BringToFront();
            arrow.style.display = s.me.HasValue && s.picture != null ? DisplayStyle.Flex : DisplayStyle.None;
            int here = s.nodes.FindIndex(n => n.here);
            Select(here >= 0 ? here : 0);
            Arrange();
        }

        /// <summary>
        /// The members' faces where they are now (the minimap's pins, 36 px), under the nodes so those stay clickable;
        /// moved each frame it's open.
        /// </summary>
        void Follow()
        {
            if (sheet?.members == null || sheet.picture == null || !(size.x > 0)) return;
            var seen = new HashSet<int>();
            foreach (var (cid, at) in sheet.members())
            {
                seen.Add(cid);
                if (!pins.TryGetValue(cid, out var pin))
                {
                    pin = hud.Face(cid, 36, 3);
                    pin.pickingMode = PickingMode.Ignore;
                    pin.style.position = Position.Absolute;
                    pins[cid] = pin;
                    canvas.Insert(canvas.IndexOf(lines) + 1, pin);
                }
                var p = Vector2.Scale(sheet.toUv(at), size);
                bool shown = p.x > -18 && p.y > -18 && p.x < size.x + 18 && p.y < size.y + 18;
                pin.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                pin.style.left = p.x - 18;
                pin.style.top = p.y - 18;
            }
            foreach (var kv in pins) if (!seen.Contains(kv.Key)) kv.Value.style.display = DisplayStyle.None;
        }

        static string NameOnMap(Node n) => n.mapLabel ?? n.label + (n.area ? "  ›" : "");

        /// <summary>
        /// A node: a member's room her face in her colour's ring, a building a rounded square, a place a dot, each in its
        /// disc's colour with a white edge; the place she's in edged in the accent.
        /// </summary>
        VisualElement Dot(Node n)
        {
            VisualElement d;
            if (n.cid > 0) { d = hud.Face(n.cid, 46, 3); d.pickingMode = PickingMode.Position; n.radius = 23; }
            else
            {
                d = new VisualElement();
                float size = n.area ? 44 : 32;
                n.radius = size / 2;
                d.style.width = d.style.height = size;
                d.style.backgroundColor = CampusDoors.ColorFor(n.kind);
                CampusHud.Radius(d, n.area ? 12 : size / 2);
                CampusHud.Border(d, n.area ? 4 : 3, Color.white);
            }
            d.style.position = Position.Absolute;
            if (n.here) CampusHud.Border(d, 5, Accent);
            return d;
        }

        /// <summary>A row in the list: a dot in its colour (her face for a member's room), its name, and under it the Japanese.</summary>
        VisualElement Row(Node n)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.flexShrink = 0;
            row.style.marginBottom = 6;
            row.style.paddingLeft = row.style.paddingRight = 14;
            row.style.paddingTop = row.style.paddingBottom = 7;
            CampusHud.Radius(row, 18);
            VisualElement dot;
            if (n.cid > 0) dot = hud.Face(n.cid, 30, 2);
            else
            {
                dot = new VisualElement { pickingMode = PickingMode.Ignore };
                dot.style.width = dot.style.height = 18;
                dot.style.marginLeft = dot.style.marginRight = 6;
                dot.style.backgroundColor = CampusDoors.ColorFor(n.kind);
                CampusHud.Radius(dot, n.area ? 5 : 9);
                CampusHud.Border(dot, 2, Color.white);
            }
            dot.style.marginRight = 14;
            row.Add(dot);
            var words = new VisualElement { pickingMode = PickingMode.Ignore };
            words.style.flexShrink = 1;
            words.style.flexGrow = 1;
            words.style.overflow = Overflow.Hidden;
            OneLine(hud.Text((n.here ? "✓  " : "") + n.label + (n.area ? "  ›" : ""), 22, words));
            if (n.sub != null)
            {
                var sub = OneLine(hud.Text(n.sub, 16, words, hud.JapaneseUiFontDef));
                sub.style.color = Soft;
            }
            row.Add(words);
            return row;
        }

        /// <summary>
        /// Fit the map to its frame and put the nodes on it: where they stand, pushed apart where they'd cover each other
        /// (a line back to the spot), each name beside its node where it covers no other (away from the map's middle
        /// first); her arrow where she is.
        /// </summary>
        void Arrange()
        {
            if (sheet == null || sheet.picture == null) return;
            float fw = frame.layout.width, fh = frame.layout.height;
            if (!(fw > 0) || !(fh > 0)) return;
            float cw = Mathf.Min(fw, fh * sheet.Aspect), ch = cw / sheet.Aspect;
            canvas.style.left = (fw - cw) / 2;
            canvas.style.top = (fh - ch) / 2;
            canvas.style.width = cw;
            canvas.style.height = ch;
            // (inside its edge, where the picture and the nodes are)
            size = new Vector2(cw - 2 * Edge, ch - 2 * Edge);

            var shown = sheet.nodes.Where(n => n.dot != null).ToList();
            foreach (var n in shown) n.px = Vector2.Scale(n.spot, size);
            for (int pass = 0; pass < 40; pass++)
            {
                bool moved = false;
                for (int i = 0; i < shown.Count; i++)
                    for (int j = i + 1; j < shown.Count; j++)
                    {
                        Node a = shown[i], b = shown[j];
                        var d = b.px - a.px;
                        float want = a.radius + b.radius + 8, have = d.magnitude;
                        if (have >= want) continue;
                        var dir = have > 0.01f ? d / have : new Vector2(Mathf.Cos(i + j), Mathf.Sin(i + j));
                        a.px -= dir * (want - have) / 2;
                        b.px += dir * (want - have) / 2;
                        moved = true;
                    }
                if (!moved) break;
            }
            foreach (var n in shown)
            {
                n.dot.style.left = n.px.x - n.radius;
                n.dot.style.top = n.px.y - n.radius;
            }

            // each name where it covers the least of the nodes and the names placed before it, inside the map: beside its
            // node, away from the map's middle first
            var taken = shown.Select(n => new Rect(n.px - Vector2.one * n.radius, Vector2.one * n.radius * 2)).ToList();
            // (and clear of the other nodes, so it reads as its own node's, not a neighbour's)
            Rect Near(Node n) => new Rect(n.px - Vector2.one * (n.radius + 14), Vector2.one * (n.radius + 14) * 2);
            foreach (var n in shown)
            {
                float lw = n.name.layout.width, lh = n.name.layout.height;
                if (!(lw > 0) || !(lh > 0)) { lw = NameOnMap(n).Length * 10 + 20; lh = 28; }
                float r = n.radius, gap = 4;
                var below = new Rect(n.px.x - lw / 2, n.px.y + r + gap, lw, lh);
                var above = new Rect(n.px.x - lw / 2, n.px.y - r - gap - lh, lw, lh);
                var right = new Rect(n.px.x + r + gap + 2, n.px.y - lh / 2, lw, lh);
                var left = new Rect(n.px.x - r - gap - 2 - lw, n.px.y - lh / 2, lw, lh);
                var tries = n.px.y < size.y / 2
                    ? new[] { above, below, right, left, Shift(above, lw / 2), Shift(above, -lw / 2), Shift(below, lw / 2), Shift(below, -lw / 2) }
                    : new[] { below, above, right, left, Shift(below, lw / 2), Shift(below, -lw / 2), Shift(above, lw / 2), Shift(above, -lw / 2) };
                Rect place = tries[0];
                float best = float.MaxValue;
                foreach (var t in tries)
                {
                    float cost = (Inside(t, size) ? 0 : 1e7f) + taken.Sum(o => Overlap(o, t))
                        + shown.Where(o => o != n).Sum(o => Overlap(Near(o), t)) / 2;
                    if (cost < best) { best = cost; place = t; }
                }
                taken.Add(place);
                n.name.style.left = place.x;
                n.name.style.top = place.y;
            }
            if (sheet.me is Vector3 me)
            {
                var p = Vector2.Scale(sheet.toUv(me), size);
                arrow.style.left = p.x - 20;
                arrow.style.top = p.y - 20;
                // (drawn pointing down: turned to her facing as it lands on this map)
                var f = new Vector2(Mathf.Sin(sheet.meYaw * Mathf.Deg2Rad), Mathf.Cos(sheet.meYaw * Mathf.Deg2Rad));
                var r = new Vector2(sheet.up.y, -sheet.up.x);
                var s = new Vector2(Vector2.Dot(f, r), -Vector2.Dot(f, sheet.up));
                arrow.style.rotate = new Rotate(new Angle(Mathf.Atan2(-s.x, s.y) * Mathf.Rad2Deg, AngleUnit.Degree));
            }
            lines.MarkDirtyRepaint();
            Paint();
            Follow();
        }

        static bool Inside(Rect r, Vector2 size) => r.xMin >= 6 && r.yMin >= 6 && r.xMax <= size.x - 6 && r.yMax <= size.y - 6;

        static Rect Shift(Rect r, float x) => new Rect(r.x + x, r.y, r.width, r.height);

        /// <summary>How much of two boxes overlaps (px²).</summary>
        static float Overlap(Rect a, Rect b) =>
            Mathf.Max(0, Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin)) * Mathf.Max(0, Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin));

        /// <summary>A thin line from each node pushed aside back to where its door is, and a dot there.</summary>
        void DrawLeaders(MeshGenerationContext ctx)
        {
            if (sheet == null) return;
            var size = new Vector2(ctx.visualElement.contentRect.width, ctx.visualElement.contentRect.height);
            var p = ctx.painter2D;
            p.strokeColor = new Color(1, 1, 1, 0.85f);
            p.fillColor = Color.white;
            p.lineWidth = 2;
            foreach (var n in sheet.nodes)
            {
                if (n.dot == null) continue;
                var spot = Vector2.Scale(n.spot, size);
                if ((spot - n.px).sqrMagnitude < 16) continue;
                p.BeginPath();
                p.MoveTo(spot);
                p.LineTo(n.px);
                p.Stroke();
                p.BeginPath();
                p.Arc(spot, 4, 0, 360);
                p.Fill();
            }
        }

        /// <summary>The place under the pointer or picked with the keys: its card beside the map, its node and row lit.</summary>
        public void Select(int i) => Select(i, true);

        void Select(int i, bool scroll)
        {
            if (sheet == null || sheet.nodes.Count == 0) return;
            selected = Mathf.Clamp(i, 0, sheet.nodes.Count - 1);
            var n = sheet.nodes[selected];
            cardPicture.style.backgroundImage = n.picture != null ? new StyleBackground(n.picture) : new StyleBackground(StyleKeyword.None);
            cardTitle.text = n.label;
            cardSub.text = n.sub ?? "";
            cardHint.text = n.area ? (n.here ? "You're in here · open its map" : "Open its map") : n.here ? "You are here" : "Go here";
            Paint();
            if (!scroll) return;
            reveal = true;
            Reveal();
        }

        public void Select(string label) => Select(sheet?.nodes.FindIndex(n => n.label == label) ?? -1);

        void Paint()
        {
            if (sheet == null) return;
            for (int i = 0; i < sheet.nodes.Count; i++)
            {
                var n = sheet.nodes[i];
                bool hi = i == selected;
                n.row.style.backgroundImage = hi ? new StyleBackground(hud.ButtonGradient) : new StyleBackground(StyleKeyword.None);
                n.row.style.backgroundColor = hi ? Color.clear : n.here ? new Color(1, 1, 1, 0.16f) : Color.clear;
                if (n.dot != null)
                {
                    n.dot.style.scale = new Scale(Vector2.one * (hi ? 1.3f : 1f));
                    if (hi) n.dot.BringToFront();
                }
                if (n.name != null)
                {
                    n.name.style.backgroundColor = hi ? Color.white : LabelBack;
                    n.name.style.color = hi ? CampusHud.Ink : Color.white;
                    if (hi) n.name.BringToFront();
                }
            }
            arrow.BringToFront();
        }

        /// <summary>Go to a node's place, or open a building's map; the place she's in just closes the map.</summary>
        public void Activate(int i)
        {
            if (sheet == null || i < 0 || i >= sheet.nodes.Count) return;
            Select(i);
            var n = sheet.nodes[i];
            if (n.area) ShowSheet(n.id);
            else if (n.here) Hide();
            else Travel?.Invoke(n.id);
        }

        /// <summary>Go to a place (CampusBootstrap.GoTo), set by its owner.</summary>
        public Action<string> Travel;

        /// <summary>Pick a node by its name on the current map (for checks); false if there's none.</summary>
        public bool Pick(string label)
        {
            int i = sheet?.nodes.FindIndex(n => n.label == label) ?? -1;
            if (i < 0) return false;
            Activate(i);
            return true;
        }

        /// <summary>The keys while it's open (above), and the members' faces moved.</summary>
        public void Keys()
        {
            if (!Open || sheet == null) return;
            if (reveal) Reveal();
            Follow();
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Backspace))
            {
                if (sheet.id != CampusBootstrap.Campus) ShowSheet(CampusBootstrap.Campus);
                else Hide();
                return;
            }
            if (Input.GetKeyDown(KeyCode.P) || Input.GetKeyDown(KeyCode.M)) { Hide(); return; }
            if (Input.GetKeyDown(KeyCode.T)) { season?.Invoke(); return; }
            if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) Select(selected + 1);
            if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)) Select(selected - 1);
            if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) Toward(1);
            if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) Toward(-1);
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Activate(selected);
        }

        /// <summary>To the nearest node on the map to the right (+1) or left (−1) of the one picked (from the list, the first).</summary>
        void Toward(int side)
        {
            var from = sheet.nodes[selected];
            if (from.dot == null)
            {
                int first = sheet.nodes.FindIndex(n => n.dot != null);
                if (first >= 0) Select(first);
                return;
            }
            int best = -1;
            float bestCost = float.MaxValue;
            for (int i = 0; i < sheet.nodes.Count; i++)
            {
                var n = sheet.nodes[i];
                if (n.dot == null || n == from) continue;
                var d = n.px - from.px;
                if (d.x * side <= 0.5f) continue;
                float cost = Mathf.Abs(d.x) + 2 * Mathf.Abs(d.y);
                if (cost < bestCost) { bestCost = cost; best = i; }
            }
            if (best >= 0) Select(best);
        }

        /// <summary>Scroll the list so the picked row is wholly in view, once it's laid out.</summary>
        void Reveal()
        {
            if (sheet == null || sheet.nodes.Count == 0) { reveal = false; return; }
            var box = sheet.nodes[selected].row;
            float view = listViewport.layout.height, top = box.layout.y, h = box.layout.height;
            if (!(view > 0) || !(h > 0) || float.IsNaN(top)) return;
            reveal = false;
            if (top < offset) ScrollTo(top);
            else if (top + h > offset + view) ScrollTo(top + h - view);
        }

        void ScrollTo(float y)
        {
            float extra = listContent.layout.height - listViewport.layout.height;
            offset = Mathf.Clamp(y, 0, float.IsNaN(extra) ? 0 : Mathf.Max(0, extra));
            listContent.style.top = -offset;
        }

        // ------------------------------------------------------------------ the maps

        /// <summary>
        /// The dorm corridor's door leaves (ppadv190_corridor_dorm), the centres of their meshes in the set's own space
        /// (before CampusHallway.DormScale), from our export of it (public/assets/3d/ppadv, 2026-12-28): where the members'
        /// rooms' doors (CampusHallway.DormDoors) and the bath's and the boxes' (CampusDoors) are, before the set is loaded.
        /// </summary>
        static readonly Dictionary<string, Vector3> DormLeaves = new Dictionary<string, Vector3>
        {
            ["door09"] = new Vector3(-1.31f, 0, -2.65f), ["door10"] = new Vector3(-1.31f, 0, 3.18f),
            ["door11"] = new Vector3(-1.31f, 0, 6.49f), ["door12"] = new Vector3(-1.31f, 0, 9.80f),
            ["door13"] = new Vector3(-1.31f, 0, 13.11f), ["door14"] = new Vector3(-1.31f, 0, 16.42f),
            ["door15"] = new Vector3(-1.31f, 0, 19.73f), ["door16"] = new Vector3(-1.31f, 0, 23.04f),
            ["door18"] = new Vector3(1.31f, 0, 22.51f), ["door19"] = new Vector3(1.31f, 0, 19.20f),
            ["door20"] = new Vector3(1.31f, 0, 15.89f), ["door21"] = new Vector3(1.31f, 0, 12.58f),
            ["door22"] = new Vector3(1.31f, 0, 9.27f),
        };

        /// <summary>What each map shows (m, in its place's space), and its top: the campus as the minimap has it (the gate at
        /// the bottom); the school's hallway along its length, the stairs she comes up on the left; the dorm corridor along
        /// its length, from the bath to the stairs she comes in by on the right; the club room from its open side.</summary>
        public static readonly Rect CampusArea = Rect.MinMaxRect(-75, -55, 185, 110);
        static readonly Rect SchoolArea = Rect.MinMaxRect(-6, -3.6f, 28, 2.3f), DormArea = Rect.MinMaxRect(-8, -5, 4, 29),
            ClubArea = Rect.MinMaxRect(-3.3f, -1.6f, 3.4f, 6.6f);

        /// <summary>
        /// Every map, its places as the walk has them now: those whose data is here (CampusPlaces.CanVisit, the halls
        /// StoryRooms has), the halls' versions by the season, the one she's in marked.
        /// </summary>
        public static List<Sheet> Build(CampusBootstrap boot)
        {
            const string Campus = CampusBootstrap.Campus;
            var maps = new List<Sheet>();
            var player = boot.Player != null ? boot.Player.transform : null;

            string Ja(string logical)
            {
                var entry = CampusPlaces.Menu.FirstOrDefault(e => e.logicalId == logical);
                var def = CampusPlaces.Of(CampusSeason.Resolve(logical, boot.Season, boot.BloomGardenParty));
                return entry == null ? CampusRooms.Of(logical)?.ja ?? def?.ja : entry.isSeasonal && def != null ? def.ja : entry.ja;
            }
            Node Place(string id, string label, CampusDoors.DoorKind kind, Vector3? at, string sub = null) => new Node
            {
                id = id, label = label, sub = sub ?? Ja(id), kind = kind, at = at,
                here = id == boot.Place || id == boot.LogicalPlace,
                picture = CampusMenu.Pictures.Place(CampusSeason.Resolve(id, boot.Season, boot.BloomGardenParty)),
            };
            void Me(Sheet s, string place, float scale = 1)
            {
                if (boot.Place != place || player == null) return;
                s.me = player.position / scale;
                s.meYaw = player.eulerAngles.y;
            }

            // the campus: the school steps' two entrances, the doors' discs; the 2nd hall's With×MEETS version, the way
            // back where she left it and the venues in the list only
            var campus = new Sheet { id = Campus, title = "Campus", ja = CampusPlaces.Of(Campus)?.ja, up = new Vector2(0, -1) };
            if (boot.AtlasMap is CampusMap map)
            {
                campus.picture = map.texture;
                campus.toUv = p => { var m = map.ToMap(p); return new Vector2(m.x, 1 - m.y); };
            }
            if (boot.Place != Campus) campus.nodes.Add(Place(Campus, "Campus", CampusDoors.DoorKind.Exit, null, "Back to where you left it"));
            foreach (var door in boot.Entrances)
                if (CampusRooms.Of(door.destination) is CampusRooms.StoryRoom hall)
                    campus.nodes.Add(Place(door.destination, hall.card, door.destination == CampusHallway.School ? CampusDoors.DoorKind.School : CampusDoors.DoorKind.Dorm, door.at, hall.ja));
            foreach (var (to, kind, at, _) in CampusDoors.In(Campus))
            {
                if (!CampusPlaces.CanVisit(to)) continue;
                campus.nodes.Add(Place(to, CampusPlaces.NameOf(to), kind, at));
                // (the 2nd hall's With×MEETS version has no door of its own: in the list, after the 2nd hall)
                if (to == CampusDoors.DainiDoor && CampusPlaces.CanVisit("31")) campus.nodes.Add(Place("31", CampusPlaces.NameOf("31"), kind, null));
            }
            Me(campus, Campus);
            // (the members where they walk, as the minimap has them: while she's on the campus)
            if (boot.Place == Campus) campus.members = () => boot.Slots.Select(s => (s.data.cid, s.spot));
            string section = "Off campus · Fes×LIVE venues";
            foreach (var v in CampusPlaces.Venues.Where(v => CampusPlaces.CanVisit(v.id)))
            {
                var dates = HallConcerts.Of(v.id)?.Lives.Where(LiveRecording.InStore).Select(LiveShow.DateOf).Distinct() ?? Enumerable.Empty<string>();
                var n = Place(v.id, v.en, CampusDoors.DoorKind.MusicHall, null, string.Join("  ·  ", new[] { v.ja }.Concat(dates)));
                n.section = section;
                section = null;
                campus.nodes.Add(n);
            }
            maps.Add(campus);

            // the school's 2F hallway: where she comes up, its doors, the council room's
            if (boot.StoryRooms.Contains(CampusRooms.School))
            {
                var plan = CampusFloorPlan.Of(CampusHallway.School, SchoolArea, new Vector2(0, 1));
                var s = Hall(CampusRooms.School, plan, new Vector2(0, 1));
                s.nodes.Add(Place(CampusHallway.School, CampusRooms.School.card, CampusDoors.DoorKind.School, CampusRooms.School.entry, CampusRooms.School.ja));
                foreach (var (to, kind, at, _) in CampusDoors.In(CampusHallway.School))
                    if (CampusPlaces.CanVisit(to)) s.nodes.Add(Place(to, CampusPlaces.NameOf(to), kind, at));
                if (boot.StoryRooms.Contains(CampusRooms.Council))
                    s.nodes.Add(Place(CampusRooms.Council.id, CampusRooms.Council.card, CampusDoors.DoorKind.School, CampusHallway.CouncilDoor, CampusRooms.Council.ja));
                Me(s, CampusHallway.School);
                maps.Add(s);
            }

            // the dorm corridor (in the set's own space: the walk scales it by DormScale): where she comes in, the
            // members' rooms by their faces, the lounge, the bath, the boxes
            if (boot.StoryRooms.Contains(CampusRooms.Dorm))
            {
                const float k = CampusHallway.DormScale;
                var plan = CampusFloorPlan.Of(CampusHallway.Dorm, DormArea, new Vector2(-1, 0));
                var s = Hall(CampusRooms.Dorm, plan, new Vector2(-1, 0));
                s.nodes.Add(Place(CampusHallway.Dorm, CampusRooms.Dorm.card, CampusDoors.DoorKind.Dorm, CampusRooms.Dorm.entry / k, CampusRooms.Dorm.ja));
                foreach (var (id, leaf) in CampusHallway.DormDoors)
                {
                    var room = CampusRooms.Of(id);
                    var n = Place(id, room.en, CampusDoors.DoorKind.Dorm, DormLeaves.TryGetValue(leaf, out var p) ? p : (Vector3?)null, room.ja);
                    n.cid = room.cid;
                    n.mapLabel = room.en.Replace("'s room", "");
                    s.nodes.Add(n);
                }
                foreach (var (to, kind, at, leaf) in CampusDoors.In(CampusHallway.Dorm))
                    if (CampusPlaces.CanVisit(to))
                        s.nodes.Add(Place(to, CampusPlaces.NameOf(to), kind, leaf != null && DormLeaves.TryGetValue(leaf, out var p) ? p : at / k));
                Me(s, CampusHallway.Dorm, k);
                maps.Add(s);
            }

            // the club room (With×MEETS 03): where she comes in (its middle), its discs
            if (CampusPlaces.CanVisit(CampusDoors.ClubDoor) && BundleStore.Has("3d_stage_03") && File.Exists(CampusColliders.FilePath(CampusDoors.ClubDoor)))
            {
                var plan = CampusFloorPlan.Of(CampusDoors.ClubDoor, ClubArea, new Vector2(0, -1));
                var s = new Sheet { id = CampusDoors.ClubDoor, title = CampusPlaces.NameOf(CampusDoors.ClubDoor), ja = Ja(CampusDoors.ClubDoor), up = new Vector2(0, -1) };
                if (plan != null) { s.picture = plan.texture; s.toUv = plan.ToUv; }
                s.nodes.Add(Place(CampusDoors.ClubDoor, CampusPlaces.NameOf(CampusDoors.ClubDoor), CampusDoors.DoorKind.Club, Vector3.zero));
                foreach (var (to, kind, at, _) in CampusDoors.In(CampusDoors.ClubDoor))
                    if (CampusPlaces.CanVisit(to)) s.nodes.Add(Place(to, CampusPlaces.NameOf(to), kind, at));
                Me(s, CampusDoors.ClubDoor);
                maps.Add(s);
            }

            // a building without its map (its data isn't here): its places in the campus's list
            section = "Elsewhere";
            void Unmapped(string hall, IEnumerable<Node> places)
            {
                if (maps.Any(m => m.id == hall)) return;
                foreach (var n in places)
                {
                    n.at = null;
                    n.section = section;
                    section = null;
                    campus.nodes.Add(n);
                }
            }
            Unmapped(CampusHallway.School, CampusDoors.In(CampusHallway.School).Where(d => CampusPlaces.CanVisit(d.to))
                .Select(d => Place(d.to, CampusPlaces.NameOf(d.to), d.kind, null))
                .Concat(boot.StoryRooms.Contains(CampusRooms.Council)
                    ? new[] { Place(CampusRooms.Council.id, CampusRooms.Council.card, CampusDoors.DoorKind.School, null, CampusRooms.Council.ja) }
                    : new Node[0]));
            Unmapped(CampusHallway.Dorm, CampusRooms.All.Select(r => Place(r.id, r.en, CampusDoors.DoorKind.Dorm, null, r.ja))
                .Concat(CampusDoors.In(CampusHallway.Dorm).Where(d => CampusPlaces.CanVisit(d.to)).Select(d => Place(d.to, CampusPlaces.NameOf(d.to), d.kind, null))));
            Unmapped(CampusDoors.ClubDoor, CampusDoors.In(CampusDoors.ClubDoor).Where(d => CampusPlaces.CanVisit(d.to))
                .Select(d => Place(d.to, CampusPlaces.NameOf(d.to), d.kind, null)));

            // the buildings with a map of their own open it from the campus, ringed where she's somewhere in them
            foreach (var n in campus.nodes)
                if (maps.FirstOrDefault(m => m != campus && m.id == n.id) is Sheet inside)
                {
                    n.area = true;
                    n.here = inside.nodes.Any(x => x.here);
                }
            return maps;
        }

        /// <summary>A hall's map: its names and its floor plan.</summary>
        static Sheet Hall(CampusRooms.StoryRoom room, CampusFloorPlan plan, Vector2 up)
        {
            var s = new Sheet { id = room.id, title = room.card, ja = room.ja, up = up };
            if (plan != null) { s.picture = plan.texture; s.toUv = plan.ToUv; }
            return s;
        }
    }
}
