using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TextCore.Text;
using UnityEngine.UI;
using UnityEngine.UIElements;

namespace HasuCampus
{
    /// <summary>
    /// What's drawn over the campus (src/campus/CampusGame.tsx and its parts), on the game's story canvas
    /// (1920 × 1080 scaled by the screen, Expand: src/characters/storyLine.ts):
    /// - Talk (TextMeshPro on a uGUI ScreenSpaceCamera Canvas, #16): near a member, "Talk to her" (E, or the button);
    ///   then the story's message window (StoryUIWindow: no box, [name] over the line, white Klee One with line spacing
    ///   −26 and an outside black SDF outline, the reader's English under it), Space, Enter or a click for her next line,
    ///   after the last "Read this scene" and "Bye"; Esc closes it (Dialogue.tsx). A minigame's host (M10e) offers it on her
    ///   last line instead: its Start pill (or Enter or E) and "Not now" (or Esc); Space only reads on, so it never starts one.
    /// - The minimap (UI Toolkit, Minimap.tsx): the campus round her from above, her arrow, the members as the story's
    ///   face icons in their colours; a click (or M) opens Places on the campus's map (CampusAtlas).
    /// - The character menu (UI Toolkit, C): who you walk as, The Buds' eight.
    /// </summary>
    public class CampusHud : MonoBehaviour
    {
        public CampusBootstrap boot;
        public PanelSettings Panel { get; private set; }
        public UIDocument Document { get; private set; }

        /// <summary>The minimap's size (reference px; the browser's 132 CSS px) and the campus it shows across (m).</summary>
        const float MapSize = 200, Span = 90;
        /// <summary>The message window's text (storyLine.ts MESSAGE and NAME): 52 pt with −26 line spacing, 40 pt name.</summary>
        const float MessageSize = 52, MessageLineSpacing = -26f, NameSize = 40, EnglishSize = 28, MaxTextWidth = 1500f;
        /// <summary>The site's colours (docs/ui.md): the game's filled-control gradient, the minimap's arrow.</summary>
        static readonly Color GradFrom = Hex("#65defc"), GradTo = Hex("#938aff"), Arrow = Hex("#ea6a9e");
        internal static readonly Color Ink = Hex("#10131b");
        /// <summary>Each member's colour (src/live/memberColors.ts MEMBER_COLORS).</summary>
        static readonly Dictionary<int, Color> MemberColors = new Dictionary<int, Color>
        {
            [1021] = Hex("#68be8d"), [1022] = Hex("#ba2636"), [1023] = Hex("#e5a1c3"),
            [1031] = Hex("#f8b500"), [1032] = Hex("#5383c3"), [1033] = Hex("#e7609e"),
            [1041] = Hex("#a2d7dd"), [1042] = Hex("#fad764"), [1043] = Hex("#9d8de2"),
            [1051] = Hex("#1ebecd"), [1052] = Hex("#f08a5d"),
        };

        /// <summary>
        /// Whether the TMP message canvas may draw: always in interactive play, and in batch mode only with
        /// CAMPUS_HUD_SHOTS=1 (matches ClipRecorder / CampusPictures so uncompiled SDF shaders don't crash Metal).
        /// </summary>
        static bool CanDrawTalkCanvas => canDrawTalkCanvas ??=
            !Application.isBatchMode || System.Environment.GetEnvironmentVariable("CAMPUS_HUD_SHOTS") == "1";
        /// <summary>(read once, at the first talk: Unity doesn't allow Application's API in a MonoBehaviour's static initializer)</summary>
        static bool? canDrawTalkCanvas;

        VisualElement root, prompt, topRight, menu, menuGrid, mapLayer, mapBox, mapImage, arrow, loading, crowdButton, clockChip, ambientLayer, ambientBox, watchRow;
        Label promptLabel, loadingLabel, crowdLabel, clockLabel, ambientJaLabel, ambientEnLabel, watchLabel;
        VisualElement who, concert, progress, concertNote, replay, nextSong, viewButton, walkButton, confirmLeave;
        Label elapsed, concertTitle, concertSubtitle, concertNoteLabel, viewLabel, walkLabel;
        int lastSecond = int.MinValue; // (none yet: the first show's bar is written)
        /// <summary>Since when the show's clock has had no length (its performers or its audio loading), or -1.</summary>
        float waitingSince = -1;
        /// <summary>The concert bar's title, subtitle and note chip as last shown (null where the song has none).</summary>
        public string ConcertTitle { get; private set; }
        public string ConcertSubtitle { get; private set; }
        public string ConcertNote { get; private set; }
        /// <summary>Where the note chip is laid out (panel units: for checks).</summary>
        public Rect ConcertNoteBounds => concertNote.worldBound;
        /// <summary>The bar's view and walk buttons' words as shown (null where the show has none).</summary>
        public string ConcertView => viewButton.style.display == DisplayStyle.Flex ? viewLabel.text : null;
        public string ConcertWalk => walkButton.style.display == DisplayStyle.Flex ? walkLabel.text : null;
        /// <summary>Whether Leave's confirmation is up (Esc or the bar's Leave during a show).</summary>
        public bool ConfirmLeaveShown => confirmLeave.style.display == DisplayStyle.Flex;
        /// <summary>Whether the bar offers Replay and Next song (a show with several songs).</summary>
        public bool ConcertOffersSongs => replay.style.display == DisplayStyle.Flex;
        /// <summary>The prompt button's words now (CampusBootstrap.Prompt), or null while it's hidden.</summary>
        public string PromptText { get; private set; }
        /// <summary>The loading chip's words while it shows (loading, a show getting ready, a failure, a show's error), else null.</summary>
        public string LoadingText => loading.style.display == DisplayStyle.Flex ? loadingLabel.text : null;
        /// <summary>The crowd toggle button's words now, or null while it's hidden.</summary>
        public string CrowdButtonText => crowdButton != null && crowdButton.style.display == DisplayStyle.Flex ? crowdLabel?.text : null;
        bool? crowdButtonOn;
        /// <summary>The clock chip's text now, or null while hidden.</summary>
        public string ClockText { get; private set; }
        /// <summary>The ambient overheard line text now, or null while hidden.</summary>
        public string AmbientText { get; private set; }
        /// <summary>What Q (or a click on the chip) does to the overheard chat now ("Watch", "Stop watching"), or null where nothing (#164).</summary>
        public string WatchText { get; private set; }
        readonly Dictionary<int, VisualElement> pins = new Dictionary<int, VisualElement>();
        readonly Label[] doorNames = new Label[2];
        readonly int[] nearestDoor = new int[2];
        readonly float[] nearestDoorDistance = new float[2];
        readonly Vector3[] nearestDoorAt = new Vector3[2];
        readonly Vector2[] doorNameAt = new Vector2[2];
        Camera walkCamera;
        readonly Dictionary<int, Texture2D> icons = new Dictionary<int, Texture2D>();
        FontDefinition? story, japaneseUi, dates, clock;
        FontDefinition ui;
        Texture2D gradient, shade;
        /// <summary>
        /// For the parts drawn on the same panel (CampusMenu's lists): its root, the buttons' gradient, the face for the
        /// Japanese under a name (Noto Sans JP Medium, else the story's) and the one for dates (Poppins Regular, else the UI's).
        /// </summary>
        internal VisualElement Root => root;
        internal Texture2D ButtonGradient => gradient;
        internal FontDefinition? JapaneseUiFontDef => japaneseUi;
        internal FontDefinition? DateFontDef => dates ??= Definition(StoryFont.LoadUiFace(StoryFont.UiRegular));
        CampusMap map;

        // the message window (uGUI + TextMeshPro on Camera.main)
        GameObject talkCanvasGo, talkWindowGo, buttonsGo;
        Canvas talkCanvas;
        RectTransform talkCanvasRect, talkWindow;
        TextMeshProUGUI nameText, jaText, enText, footText;
        TMP_FontAsset storyTmp, uiTmp;
        Sprite readPillSprite, byePillSprite, startPillSprite, notNowPillSprite;
        Texture2D readPillTex, byePillTex, startPillTex, notNowPillTex;
        /// <summary>The story talk's pills (Read this scene, Bye) and a host's (her minigame's Start, Not now).</summary>
        GameObject storyButtons, offerButtons;
        TextMeshProUGUI startLabel;

        // the talk on screen
        CampusTalks.Member her;
        CampusTalks.Talk talk;
        int lineIndex;

        /// <summary>What a minigame's host offers on her last line (M10e): the Start pill's words and what it does.</summary>
        public sealed class Offer
        {
            public readonly string label;
            public readonly System.Action accept;
            public Offer(string label, System.Action accept) { this.label = label; this.accept = accept; }
        }
        Offer offer;
        /// <summary>The frame the talk opened: the E that opened a one-line invitation isn't also its Start.</summary>
        int shownFrame;
        /// <summary>The host's offer of the talk on screen (null: a story talk), and whether it's up now (her last line).</summary>
        public Offer TalkOffer => Talking ? offer : null;
        public bool Offering => Talking && offer != null && lineIndex == talk.lines.Count - 1;
        /// <summary>The keys this HUD reads (a test's instead of the keyboard, as CampusBootstrap.KeyDown).</summary>
        public System.Func<KeyCode, bool> KeyDown = Input.GetKeyDown;

        public bool Talking => talk != null;
        /// <summary>Whether you watch a chat through the story's cameras (#164).</summary>
        public bool Watching => boot.TalkCam != null && boot.TalkCam.Watching;
        /// <summary>A line of the talk on screen is shown (its index): the first as the talk opens, then each Next.</summary>
        public event System.Action<int> LineShown;
        public bool MenuOpen => menu != null && menu.style.display == DisplayStyle.Flex;
        /// <summary>Places' map is open (CampusAtlas: the minimap's click and M open it, as P does).</summary>
        public bool MapOpen => boot.Menu != null && boot.Menu.Atlas.Open;
        public bool AmbientVisible => ambientLayer != null && ambientLayer.style.display == DisplayStyle.Flex;
        /// <summary>Where the screen, the message window and the menu's grid are laid out (panel units: for checks).</summary>
        public Rect ScreenBounds => root.worldBound;
        public Rect WindowBounds
        {
            get
            {
                if (!Talking || talkWindow == null) return Rect.zero;
                var screen = ScreenBounds;
                // (the panel's y runs down, the canvas's up)
                if (talkCanvas != null && talkCanvas.enabled && CanvasViewport(talkWindow) is Rect v)
                    return Rect.MinMaxRect(screen.xMin + v.xMin * screen.width, screen.yMin + (1 - v.yMax) * screen.height,
                        screen.xMin + v.xMax * screen.width, screen.yMin + (1 - v.yMin) * screen.height);
                if (screen.width <= 0f || screen.height <= 0f) return Rect.zero;
                LayoutRebuilder.ForceRebuildLayoutImmediate(talkWindow);
                // (the canvas isn't drawn in a batch run without CAMPUS_HUD_SHOTS: its laid-out height, across the foot;
                // the canvas and the panel both scale 1920 × 1080 by Expand, so their units are the same)
                float h = Mathf.Min(LayoutUtility.GetPreferredHeight(talkWindow), screen.height);
                return new Rect(screen.xMin, screen.yMax - h, screen.width, h);
            }
        }
        /// <summary>
        /// Whether the message window's canvas (uGUI + TextMeshPro) draws now. For checks: a test turns it off for one
        /// picture without the text and back on (BindTalkCamera sets it again each talk).
        /// </summary>
        public bool MessageCanvasDrawn
        {
            get => talkCanvas != null && talkCanvas.enabled;
            set { if (talkCanvas != null) talkCanvas.enabled = value; }
        }
        /// <summary>Where the Japanese line's box is in the camera's picture, 0–1 from its bottom left (for checks), or null.</summary>
        public Rect? MessageLineViewport => Talking && jaText != null ? CanvasViewport(jaText.rectTransform) : null;
        /// <summary>The font this HUD's message line draws in (for checks), or null when its window was built without TextMeshPro.</summary>
        public string MessageFontName => jaText != null && jaText.font != null ? jaText.font.name : null;

        /// <summary>A part of the message window in the talk canvas, 0–1 from its bottom left (laid out first), or null.</summary>
        Rect? CanvasViewport(RectTransform part)
        {
            if (talkCanvasRect == null || talkWindow == null) return null;
            var cr = talkCanvasRect.rect;
            if (cr.width <= 1f || cr.height <= 1f) return null;
            LayoutRebuilder.ForceRebuildLayoutImmediate(talkWindow);
            var b = RectTransformUtility.CalculateRelativeRectTransformBounds(talkCanvasRect, part);
            return Rect.MinMaxRect((b.min.x - cr.xMin) / cr.width, (b.min.y - cr.yMin) / cr.height,
                (b.max.x - cr.xMin) / cr.width, (b.max.y - cr.yMin) / cr.height);
        }
        public Rect MenuBounds => menuGrid.worldBound;
        public Rect ClockBounds => clockChip.worldBound;
        public int LineIndex => lineIndex;
        /// <summary>Whether the pointer is over something of ours (the camera's drag leaves it alone).</summary>
        public bool PointerOnUi()
        {
            if (Talking && talkCanvas != null && talkCanvas.enabled && talkWindow != null
                && RectTransformUtility.RectangleContainsScreenPoint(talkWindow, Input.mousePosition, talkCanvas.worldCamera))
                return true;
            var panel = root?.panel;
            if (panel == null) return false;
            var p = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y));
            return panel.Pick(p) != null;
        }

        void Awake()
        {
            // (no theme: every element here is styled in code, so Unity's "No Theme Style Sheet" warning doesn't matter; an
            // empty ThemeStyleSheet made in code breaks its style matching)
            Panel = ScriptableObject.CreateInstance<PanelSettings>();
            Panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            Panel.referenceResolution = new Vector2Int(1920, 1080);
            Panel.screenMatchMode = PanelScreenMatchMode.Expand;
            Panel.clearColor = false; // (LateUpdate: true while it draws into a texture)
            Panel.colorClearValue = Color.clear;
            var go = new GameObject("HUD");
            go.transform.SetParent(transform, false);
            go.SetActive(false);
            Document = go.AddComponent<UIDocument>();
            Document.panelSettings = Panel;
            go.SetActive(true);
            Build();
        }

        void Build()
        {
            // (without the story's font its texts take the UI font from the root)
            var storyFont = StoryFont.Load();
            story = Definition(storyFont);
            var uiFont = StoryFont.LoadUi();
            if (uiFont != null) ui = FontDefinition.FromSDFFont(uiFont);
            // the faces the game sets the nearest parts in (README, "The fonts"): Noto Sans JP Medium for the Japanese
            // under a name (Member's CharaNameText), Poppins Regular for dates (the activity record's YearText and Month),
            // Poppins Light for the clock (the home header's HeaderClock)
            // (the dates' face is made when the picker first opens: DateFontDef)
            japaneseUi = Definition(StoryFont.LoadJapaneseUi()) ?? story;
            clock = Definition(StoryFont.LoadUiFace(StoryFont.UiLight));
            gradient = Gradient(GradFrom, GradTo, horizontal: true);
            shade = Gradient(new Color(0, 0, 0, 0.55f), new Color(0, 0, 0, 0), horizontal: false);
            // (all eleven: The Buds' eight walk and talk, and Places' dorm map shows every member's room by her face)
            foreach (var m in MemberColors.Keys) icons[m] = Icon(m);

            root = Document.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            // over the whole screen (Unity's theme would say so; without one the root is as tall as its content, 0 here,
            // and what's anchored to the foot or stretched top to bottom lands above the screen)
            root.style.position = Position.Absolute;
            root.style.left = root.style.top = root.style.right = root.style.bottom = 0;
            if (ui.fontAsset != null) root.style.unityFontDefinition = ui;
            root.style.color = Color.white;
            for (int i = 0; i < doorNames.Length; i++) doorNames[i] = DoorName(root);

            // the prompt, bottom right (CampusGame.tsx's talk button): what E does here, as CampusBootstrap.Here decides it
            // (talking to her near you, the stage's curtain, into her room, back to the campus, the wardrobe)
            prompt = Pill(gradient, Color.white);
            prompt.style.position = Position.Absolute;
            prompt.style.right = 48;
            prompt.style.bottom = 56;
            KeyFirst(prompt, "E", 44);
            promptLabel = Text("", 30, prompt);
            prompt.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); boot.Interact(); });
            prompt.style.display = DisplayStyle.None;
            root.Add(prompt);

            BuildTalkWindow();

            // the minimap, top left (Minimap.tsx)
            mapLayer = new VisualElement();
            mapLayer.style.position = Position.Absolute;
            mapLayer.style.left = mapLayer.style.top = 24;
            mapLayer.pickingMode = PickingMode.Ignore;
            mapBox = new VisualElement();
            mapBox.style.flexShrink = 0;
            mapBox.style.width = mapBox.style.height = MapSize;
            mapBox.style.overflow = Overflow.Hidden;
            mapBox.style.backgroundColor = Hex("#0d1424");
            Radius(mapBox, 30);
            Border(mapBox, 3, new Color(1, 1, 1, 0.8f));
            mapImage = new VisualElement { pickingMode = PickingMode.Ignore };
            mapImage.style.position = Position.Absolute;
            mapBox.Add(mapImage);
            arrow = new VisualElement { pickingMode = PickingMode.Ignore };
            arrow.style.position = Position.Absolute;
            arrow.style.width = arrow.style.height = 34;
            arrow.generateVisualContent += DrawArrow;
            mapBox.Add(arrow);
            mapBox.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); ToggleMap(); });
            mapLayer.Add(mapBox);
            mapLayer.style.display = DisplayStyle.None;
            root.Add(mapLayer);

            // the school-day clock chip, top left below the minimap (M6): click or K opens Time of day
            clockChip = new VisualElement();
            clockChip.style.position = Position.Absolute;
            clockChip.style.left = 24;
            clockChip.style.top = 236;
            clockChip.style.flexDirection = FlexDirection.Row;
            clockChip.style.alignItems = Align.Center;
            clockChip.style.justifyContent = Justify.Center;
            clockChip.style.minHeight = 46;
            clockChip.style.paddingLeft = clockChip.style.paddingRight = 22;
            clockChip.style.backgroundColor = new Color(0.05f, 0.08f, 0.14f, 0.78f);
            Radius(clockChip, 23);
            Border(clockChip, 2, new Color(1, 1, 1, 0.55f));
            KeyFirst(clockChip, "K", 32);
            clockLabel = Text("", 22, clockChip, clock);
            clockChip.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); boot.ShowClock(); });
            clockChip.style.display = DisplayStyle.None;
            root.Add(clockChip);

            // subtle overheard subtitle chip for nearby NPC-to-NPC exchanges (bottom center, non-blocking)
            ambientLayer = new VisualElement { pickingMode = PickingMode.Ignore };
            ambientLayer.style.position = Position.Absolute;
            ambientLayer.style.left = ambientLayer.style.right = 0;
            ambientLayer.style.bottom = 40;
            ambientLayer.style.alignItems = Align.Center;
            ambientBox = new VisualElement { pickingMode = PickingMode.Ignore };
            ambientBox.style.backgroundColor = new Color(0.05f, 0.08f, 0.14f, 0.72f);
            ambientBox.style.paddingLeft = ambientBox.style.paddingRight = 28;
            ambientBox.style.paddingTop = ambientBox.style.paddingBottom = 12;
            ambientBox.style.maxWidth = 1100;
            ambientBox.style.alignItems = Align.Center;
            Radius(ambientBox, 20);
            Border(ambientBox, 1.5f, new Color(1, 1, 1, 0.25f));
            ambientJaLabel = Text("", 26, ambientBox, story);
            ambientEnLabel = Text("", 20, ambientBox);
            ambientEnLabel.style.marginTop = 4;
            ambientEnLabel.style.color = new Color(1, 1, 1, 0.8f);
            // (where the chat can be watched through the story's cameras: Q, or a click on the chip, #164)
            watchRow = new VisualElement { pickingMode = PickingMode.Ignore };
            watchRow.style.flexDirection = FlexDirection.Row;
            watchRow.style.alignItems = Align.Center;
            watchRow.style.marginTop = 8;
            KeyFirst(watchRow, "Q", 30);
            watchLabel = Text("", 20, watchRow);
            watchRow.style.display = DisplayStyle.None;
            ambientBox.Add(watchRow);
            ambientBox.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); boot.ToggleWatch(); });
            ambientLayer.Add(ambientBox);
            ambientLayer.style.display = DisplayStyle.None;
            root.Add(ambientLayer);

            // who you walk as: the button top right (where the browser has Home) and the menu; beside it the opt-in
            // crowd toggle (campus only, when the crowd's data is there)
            topRight = new VisualElement { pickingMode = PickingMode.Ignore };
            topRight.style.position = Position.Absolute;
            topRight.style.right = 24;
            topRight.style.top = 24;
            topRight.style.flexDirection = FlexDirection.Row;
            topRight.style.alignItems = Align.Center;
            crowdButton = Pill(null, Ink);
            crowdButton.style.backgroundColor = Color.white;
            crowdButton.style.marginRight = 14;
            KeyFirst(crowdButton, "B", 44);
            crowdLabel = Text("Crowd: Off", 26, crowdButton);
            crowdButton.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); boot.Crowd?.ToggleUserEnabled(); });
            crowdButton.style.display = DisplayStyle.None;
            topRight.Add(crowdButton);
            who = Pill(null, Ink);
            who.style.backgroundColor = Color.white;
            Text("Characters", 26, who);
            who.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); ToggleMenu(); });
            topRight.Add(who);
            root.Add(topRight);
            menu = new VisualElement();
            menu.style.position = Position.Absolute;
            menu.style.left = menu.style.right = menu.style.top = menu.style.bottom = 0;
            menu.style.backgroundColor = new Color(0, 0, 0, 0.6f);
            menu.style.alignItems = Align.Center;
            menu.style.justifyContent = Justify.Center;
            menu.RegisterCallback<ClickEvent>(e => ToggleMenu());
            var title = Text("Walk as", 40, menu);
            title.style.marginBottom = 24;
            menuGrid = new VisualElement();
            menuGrid.style.flexDirection = FlexDirection.Row;
            menuGrid.style.flexWrap = Wrap.Wrap;
            menuGrid.style.justifyContent = Justify.Center;
            menuGrid.style.width = 4 * 236;
            menu.Add(menuGrid);
            menu.style.display = DisplayStyle.None;
            root.Add(menu);

            concert = new VisualElement { pickingMode = PickingMode.Ignore };
            concert.style.position = Position.Absolute;
            concert.style.left = concert.style.right = concert.style.top = 24;
            concert.style.flexDirection = FlexDirection.Row;
            concert.style.justifyContent = Justify.SpaceBetween;
            concert.style.alignItems = Align.FlexStart;
            var song = new VisualElement();
            song.style.backgroundColor = new Color(0.025f, 0.035f, 0.09f, 0.74f);
            song.style.paddingLeft = song.style.paddingRight = 24;
            song.style.paddingTop = song.style.paddingBottom = 14;
            song.style.alignItems = Align.FlexStart;
            Radius(song, 22);
            // (the show's words: PerformanceSession.Title, Subtitle and Note)
            concertTitle = Text("", 28, song);
            concertSubtitle = Text("", 22, song);
            concertSubtitle.style.color = new Color(1, 1, 1, 0.75f);
            concertSubtitle.style.display = DisplayStyle.None;
            elapsed = Text("", 22, song);
            elapsed.style.color = new Color(0.85f, 0.9f, 1);
            progress = new VisualElement();
            progress.style.backgroundImage = new StyleBackground(gradient);
            progress.style.height = 4;
            progress.style.marginTop = 8;
            song.Add(progress);
            // a note on what the data doesn't have (PerformanceSong.NoSongLighting), under the bar
            concertNote = new VisualElement { pickingMode = PickingMode.Ignore };
            concertNote.style.marginTop = 12;
            concertNote.style.paddingLeft = concertNote.style.paddingRight = 14;
            concertNote.style.paddingTop = concertNote.style.paddingBottom = 5;
            concertNote.style.backgroundColor = new Color(1, 1, 1, 0.16f);
            Radius(concertNote, 14);
            Border(concertNote, 1.5f, new Color(1, 1, 1, 0.4f));
            concertNoteLabel = Text("", 19, concertNote);
            concertNote.style.display = DisplayStyle.None;
            song.Add(concertNote);
            concert.Add(song);
            // Replay and Next song where the show has several songs, then Leave
            var actions = new VisualElement { pickingMode = PickingMode.Ignore };
            actions.style.flexDirection = FlexDirection.Row;
            actions.style.alignItems = Align.FlexStart;
            // (up to five pills: they wrap under each other on the right rather than run over the song's box)
            actions.style.flexWrap = Wrap.Wrap;
            actions.style.justifyContent = Justify.FlexEnd;
            actions.style.maxWidth = Length.Percent(58);
            actions.style.marginLeft = 16;
            VisualElement AddAction(string key, string words, System.Action click) => AddLabelled(key, words, click, out _);
            VisualElement AddLabelled(string key, string words, System.Action click, out Label label)
            {
                var pill = Pill(null, Color.white);
                pill.style.backgroundColor = song.style.backgroundColor;
                KeyFirst(pill, key, 44);
                label = Text(words, 26, pill);
                pill.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); click(); });
                actions.Add(pill);
                return pill;
            }
            // (the show's views and walking in its crowd, where it has them: M17a's Arena / Stand and G)
            viewButton = AddLabelled("V", "", () => boot.Performances?.NextView(), out viewLabel);
            walkButton = AddLabelled("G", "", () => { var p = boot.Performances; p?.SetWalking(!p.Walking); }, out walkLabel);
            replay = AddAction("R", "Replay", () => boot.Performances?.Replay());
            nextSong = AddAction("N", "Next song", () => boot.Performances?.NextSong());
            replay.style.marginRight = nextSong.style.marginRight = viewButton.style.marginRight = walkButton.style.marginRight = 14;
            replay.style.display = nextSong.style.display = viewButton.style.display = walkButton.style.display = DisplayStyle.None;
            foreach (var pill in actions.Children()) pill.style.marginBottom = 12;
            AddAction("Esc", "Leave", () => boot.Performances?.AskLeave()).style.marginBottom = 12;
            concert.Add(actions);
            concert.style.display = DisplayStyle.None;
            root.Add(concert);

            // Leave asks first (PerformanceSession.AskLeave): Enter or Leave goes, Esc, Stay or a click round it plays on
            confirmLeave = new VisualElement();
            confirmLeave.style.position = Position.Absolute;
            confirmLeave.style.left = confirmLeave.style.right = confirmLeave.style.top = confirmLeave.style.bottom = 0;
            confirmLeave.style.backgroundColor = new Color(0, 0, 0, 0.5f);
            confirmLeave.style.alignItems = Align.Center;
            confirmLeave.style.justifyContent = Justify.Center;
            confirmLeave.RegisterCallback<ClickEvent>(e => boot.Performances?.StayOn());
            var box = new VisualElement();
            box.style.backgroundColor = song.style.backgroundColor;
            box.style.paddingLeft = box.style.paddingRight = 48;
            box.style.paddingTop = 36;
            box.style.paddingBottom = 40;
            box.style.alignItems = Align.Center;
            Radius(box, 28);
            box.RegisterCallback<ClickEvent>(e => e.StopPropagation());
            Text("Leave the performance?", 36, box).style.marginBottom = 28;
            var choices = new VisualElement { pickingMode = PickingMode.Ignore };
            choices.style.flexDirection = FlexDirection.Row;
            var stay = Pill(null, Ink);
            stay.style.backgroundColor = Color.white;
            stay.style.marginRight = 20;
            KeyFirst(stay, "Esc", 44);
            Text("Stay", 28, stay);
            stay.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); boot.Performances?.StayOn(); });
            choices.Add(stay);
            var leave = Pill(gradient, Color.white);
            KeyFirst(leave, "Enter", 44);
            Text("Leave", 28, leave);
            leave.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); boot.Performances?.Leave(); });
            choices.Add(leave);
            box.Add(choices);
            confirmLeave.Add(box);
            confirmLeave.style.display = DisplayStyle.None;
            root.Add(confirmLeave);

            loading = new VisualElement { pickingMode = PickingMode.Ignore };
            loading.style.position = Position.Absolute;
            loading.style.left = loading.style.right = loading.style.top = loading.style.bottom = 0;
            loading.style.alignItems = Align.Center;
            loading.style.justifyContent = Justify.Center;
            var chip = new VisualElement { pickingMode = PickingMode.Ignore };
            chip.style.backgroundColor = new Color(0, 0, 0, 0.5f);
            Radius(chip, 40);
            chip.style.paddingLeft = chip.style.paddingRight = 36;
            chip.style.paddingTop = chip.style.paddingBottom = 16;
            loadingLabel = Text("Loading…", 28, chip);
            loading.Add(chip);
            root.Add(loading);
        }

        void Update()
        {
            if (boot == null) return;
            bool playing = boot.Performing;
            concert.style.display = playing ? DisplayStyle.Flex : DisplayStyle.None;
            who.style.display = playing ? DisplayStyle.None : DisplayStyle.Flex;
            var asking = playing && boot.Performances.ConfirmingLeave ? DisplayStyle.Flex : DisplayStyle.None;
            if (confirmLeave.style.display != asking) confirmLeave.style.display = asking;
            if (playing)
            {
                UpdateCrowdButton(false);
                mapLayer.style.display = DisplayStyle.None;
                ShowPrompt(null);
                ShowClockChip(null);
                ShowAmbient(null);
                var session = boot.Performances;
                ShowConcert(session);
                int second = session.Duration > 0 ? (int)session.Seconds : -1;
                // getting ready, in the middle of the screen as the campus's own loading is, not in the bar's corner: while
                // the show prepares, or its audio has kept it waiting half a second (not the moment a Replay or Next song's
                // track takes to start); under Leave's question, not over it
                if (second >= 0) waitingSince = -1;
                else if (waitingSince < 0) waitingSince = Time.unscaledTime;
                bool slow = second < 0 && (session.Show.Preparing || Time.unscaledTime - waitingSince > 0.5f);
                string waiting = slow && !session.ConfirmingLeave ? session.PrepareStatus ?? "Getting ready…" : null;
                var shown = waiting != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (loading.style.display != shown) loading.style.display = shown;
                if (waiting != null && loadingLabel.text != waiting) loadingLabel.text = waiting;
                if (second != lastSecond)
                {
                    lastSecond = second;
                    elapsed.style.display = second < 0 ? DisplayStyle.None : DisplayStyle.Flex;
                    if (second >= 0) elapsed.text = $"{second / 60}:{second % 60:00}  /  {(int)session.Duration / 60}:{(int)session.Duration % 60:00}";
                    progress.style.width = Length.Percent(second < 0 ? 0 : 100f * second / session.Duration);
                }
                return;
            }
            bool failed = boot.state == CampusBootstrap.State.Failed;
            var error = boot.Performances != null ? boot.Performances.Error : null;
            loading.style.display = boot.Busy || failed || error != null ? DisplayStyle.Flex : DisplayStyle.None;
            // (in the web player a download that failed for good is the usual cause, and a reload tries it again)
            loadingLabel.text = failed ? (HasuPaths.Web ? "Couldn't load the campus. Reload the page to try again." : "Couldn't load the campus.") : error ?? "Loading…";
            if (boot.state != CampusBootstrap.State.Ready)
            {
                // (Characters too: before the walk is up, or after it failed, there's no one to list)
                topRight.style.display = DisplayStyle.None;
                ShowPrompt(null); UpdateCrowdButton(false); ShowClockChip(null); ShowAmbient(null); return;
            }
            if (boot.Map != null && map != boot.Map) SetMap(boot.Map); // (drawn again for another season's story ground)
            if (Talking) BindTalkCamera();
            // (the places and the wardrobe, CampusMenu, take the keys while open)
            if (boot.Menu != null && boot.Menu.Open)
            {
                ShowPrompt(null); UpdateCrowdButton(false); ShowClockChip(null); ShowAmbient(null); UpdateMap();
                return;
            }
            if (KeyDown(KeyCode.C)) ToggleMenu();
            else if (KeyDown(KeyCode.Escape))
            {
                if (MenuOpen) ToggleMenu();
                else if (Talking) boot.EndTalk();
                else if (Watching) boot.ToggleWatch();
            }
            else if (Offering && Time.frameCount > shownFrame && (KeyDown(KeyCode.Return) || KeyDown(KeyCode.KeypadEnter) || KeyDown(KeyCode.E))) Accept();
            else if (Talking && (KeyDown(KeyCode.Space) || KeyDown(KeyCode.Return) || KeyDown(KeyCode.KeypadEnter))) Next();

            // (a minigame has its clock and its way out in that corner: MinigameHud)
            var corner = boot.Game != null ? DisplayStyle.None : DisplayStyle.Flex;
            if (topRight.style.display != corner) topRight.style.display = corner;
            // (watching a chat through the story's cameras, only its chip: #164)
            bool watching = Watching;
            bool overlay = Talking || MenuOpen || watching;
            ShowPrompt(overlay ? null : boot.Prompt);
            // (hidden while talking or with a menu open, when B doesn't toggle it either)
            UpdateCrowdButton(!overlay && OnCampus && boot.Crowd != null && boot.Crowd.Available);
            ShowClockChip(!overlay && OnCampus && boot.enableLivingCampus && boot.Schedule != null ? boot.Schedule.ChipText : null);
            var ambient = (!overlay || watching) && OnCampus && boot.enableLivingCampus ? boot.Living?.ActiveAmbient : null;
            ShowAmbient(ambient, watching ? "Stop watching" : ambient != null && boot.WatchableChat != null ? "Watch" : null);
            UpdateMap();
        }

        /// <summary>The concert bar's words from the show playing, each written only when it changes.</summary>
        void ShowConcert(PerformanceSession show)
        {
            if (show.Title != ConcertTitle) concertTitle.text = ConcertTitle = show.Title;
            if (show.Subtitle != ConcertSubtitle)
            {
                ConcertSubtitle = show.Subtitle;
                concertSubtitle.text = ConcertSubtitle ?? "";
                concertSubtitle.style.display = ConcertSubtitle != null ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (show.Note != ConcertNote)
            {
                ConcertNote = show.Note;
                concertNoteLabel.text = ConcertNote ?? "";
                concertNote.style.display = ConcertNote != null ? DisplayStyle.Flex : DisplayStyle.None;
            }
            var songs = show.OffersSongs ? DisplayStyle.Flex : DisplayStyle.None;
            if (replay.style.display != songs) replay.style.display = songs;
            var next = show.HasNextSong ? DisplayStyle.Flex : DisplayStyle.None;
            if (nextSong.style.display != next) nextSong.style.display = next;
            // the view's button names the one shown (hidden while she walks in the crowd: G or the walk button come back)
            string viewWords = show.OffersViews && !show.Walking ? show.ViewName : null;
            var views = viewWords != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (viewButton.style.display != views) viewButton.style.display = views;
            if (viewWords != null && viewLabel.text != viewWords) viewLabel.text = viewWords;
            // (among the campus's crowd where the show has it, else among the hall's own seats and figures)
            string walkWords = show.CanWalk ? (show.Walking ? "Back to the view" : show.Show.Crowd ? "Walk in the crowd" : "Walk in the audience") : null;
            var walk = walkWords != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (walkButton.style.display != walk) walkButton.style.display = walk;
            if (walkWords != null && walkLabel.text != walkWords) walkLabel.text = walkWords;
        }

        /// <summary>The top-right crowd toggle pill: shown on the campus when crowd data is available, accented when on.</summary>
        void UpdateCrowdButton(bool show)
        {
            if (crowdButton == null) return;
            crowdButton.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show) return;
            bool on = boot.Crowd.UserEnabled;
            if (crowdButtonOn == on) return;
            crowdButtonOn = on;
            crowdLabel.text = on ? "Crowd: On" : "Crowd: Off";
            crowdButton.style.backgroundImage = on ? new StyleBackground(gradient) : new StyleBackground(StyleKeyword.None);
            crowdButton.style.backgroundColor = on ? Color.clear : Color.white;
            crowdButton.style.color = on ? Color.white : Ink;
        }

        Label DoorName(VisualElement parent)
        {
            var label = Text("", 23, parent);
            label.style.position = Position.Absolute;
            label.style.backgroundColor = new Color(0.06f, 0.06f, 0.1f, 0.80f);
            label.style.whiteSpace = WhiteSpace.NoWrap;
            label.style.paddingLeft = label.style.paddingRight = 16;
            label.style.paddingTop = label.style.paddingBottom = 7;
            label.style.translate = new Translate(Length.Percent(-50), Length.Percent(-100));
            Radius(label, 18);
            label.style.display = DisplayStyle.None;
            return label;
        }

        // Project at most one name per side, so looking down a corridor doesn't stack
        // eleven labels on top of one another. These are hints. E and the button use Here.
        void LateUpdate()
        {
            // (cleared only when drawn into a texture, the tests' HUD pictures: on the screen the clear wiped the camera's
            // view, so a player showed the HUD on black, 2026-12-26)
            if (Panel) Panel.clearColor = Panel.targetTexture != null;
            if (!boot) return;
            var doors =!boot.Busy && boot.Player != null && !Talking && !MenuOpen &&
                boot.Menu != null && !boot.Menu.Open ? boot.Doors : null;
            if (!walkCamera && doors != null) walkCamera = Camera.main;
            var exits = boot.StairSigns;
            int signs = exits?.Count ?? 0, hosts = boot.Hosts.Count;
            int count = doors == null || !walkCamera ? 0 : doors.Count + signs + hosts;
            // One pass over the doors, stair signs and minigames' hosts (M10e, her minigame's name over her once she's
            // there): the nearest in view on each half of the screen.
            float range = OnCampus ? 100 : 64;
            for (int side = 0; side < 2; side++) { nearestDoor[side] = -1; nearestDoorDistance[side] = range; }
            for (int i = 0; i < count; i++)
            {
                Vector3 at;
                if (i < doors.Count) at = doors[i].at;
                else if (i < doors.Count + signs) at = exits[i - doors.Count];
                else if (boot.Hosts[i - doors.Count - signs].slot.member is CampusMember host) at = host.transform.position;
                else continue;
                float distance = (at - boot.Player.transform.position).sqrMagnitude;
                if (distance >= Mathf.Max(nearestDoorDistance[0], nearestDoorDistance[1])) continue;
                var p = walkCamera.WorldToViewportPoint(at + Vector3.up * 2.03f);
                if (p.z <= 0 || p.y < 0.16f || p.y > 0.91f || p.x < 0.08f || p.x > 0.92f) continue;
                int side = p.x < 0.5f ? 0 : 1;
                if (distance >= nearestDoorDistance[side]) continue;
                nearestDoor[side] = i;
                nearestDoorDistance[side] = distance;
                nearestDoorAt[side] = p;
            }
            // Each label's style is written only when it changes, so a still view doesn't lay the HUD out again.
            for (int side = 0; side < 2; side++)
            {
                var label = doorNames[side];
                int nearest = nearestDoor[side];
                var display = nearest >= 0 ? DisplayStyle.Flex : DisplayStyle.None;
                if (label.style.display != display) label.style.display = display;
                if (nearest < 0) continue;
                var text = nearest < doors.Count ? boot.DoorName(doors[nearest].destination)
                    : nearest < doors.Count + signs ? "Exit to campus" : CampusPlaces.NameOf(boot.Hosts[nearest - doors.Count - signs].host.place);
                if (label.text != text) label.text = text;
                var at = new Vector2(nearestDoorAt[side].x, 1 - nearestDoorAt[side].y) * 100;
                if ((at - doorNameAt[side]).sqrMagnitude < 0.0025f) continue; // (under 0.05% of the screen)
                doorNameAt[side] = at;
                label.style.left = Length.Percent(at.x);
                label.style.top = Length.Percent(at.y);
            }
        }

        /// <summary>The prompt button with these words (E's), or hidden for null; its text set only when they change.</summary>
        void ShowPrompt(string label)
        {
            if (label == PromptText) return;
            PromptText = label;
            prompt.style.display = label != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (label != null) promptLabel.text = label;
        }

        void ShowClockChip(string label)
        {
            if (label == ClockText) return;
            ClockText = label;
            clockChip.style.display = label != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (label != null) clockLabel.text = label;
        }

        void ShowAmbient(CampusLiving.AmbientBubble? bubble, string watch = null)
        {
            if (bubble == null) watch = null;
            if (watch != WatchText)
            {
                WatchText = watch;
                // (a click on the chip does what Q does)
                ambientBox.pickingMode = watch != null ? PickingMode.Position : PickingMode.Ignore;
                watchRow.style.display = watch != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (watch != null) watchLabel.text = watch;
            }
            string next = bubble is CampusLiving.AmbientBubble b ? $"[{b.speakerJa}] {b.lineJa}" : null;
            if (next == AmbientText) return;
            AmbientText = next;
            if (bubble is CampusLiving.AmbientBubble active)
            {
                ambientJaLabel.text = next;
                ambientEnLabel.text = active.lineEn ?? "";
                ambientEnLabel.style.display = string.IsNullOrEmpty(active.lineEn) ? DisplayStyle.None : DisplayStyle.Flex;
                ambientLayer.style.display = DisplayStyle.Flex;
            }
            else
            {
                ambientLayer.style.display = DisplayStyle.None;
            }
        }

        // ------------------------------------------------------------------ talk (uGUI + TextMeshPro)

        /// <summary>
        /// The message window, across the foot (Dialogue.tsx, StoryUIWindow): built on a 1920 × 1080 Expand uGUI
        /// ScreenSpaceCamera Canvas so TextMeshPro applies the game's line spacing (−26) and outside SDF outline (#16).
        /// </summary>
        void BuildTalkWindow()
        {
            talkCanvasGo = new GameObject("TalkCanvas");
            talkCanvasGo.transform.SetParent(transform, false);
            talkCanvas = talkCanvasGo.AddComponent<Canvas>();
            talkCanvas.renderMode = RenderMode.ScreenSpaceCamera;
            // (drawn in the camera's own pass, so the UI Toolkit panel, composited after the camera, stays on top of it:
            // the map and the menus)
            talkCanvas.enabled = false;
            talkCanvasRect = (RectTransform)talkCanvasGo.transform;
            var scaler = talkCanvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            talkCanvasGo.AddComponent<GraphicRaycaster>();
            if (FindObjectOfType<EventSystem>() == null)
            {
                var events = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
                events.transform.SetParent(transform, false);
                // (clicks only: Space and Enter are Update's, so no Submit to a button a click left selected, and no
                // arrow-key navigation into the UI Toolkit panel, which routes through an EventSystem once there is one)
                events.GetComponent<EventSystem>().sendNavigationEvents = false;
            }

            storyTmp = StoryFont.Tmp();
            uiTmp = StoryFont.UiTmp();
            bool tmpReady = storyTmp != null;
            if (!tmpReady)
                Debug.LogWarning("[campus] no TextMeshPro story font: TMP Essential Resources missing (Assets/TextMesh Pro/)? The message window has no text.");

            talkWindowGo = new GameObject("TalkWindow", typeof(RectTransform), typeof(RawImage), typeof(UnityEngine.UI.Button));
            talkWindow = (RectTransform)talkWindowGo.transform;
            talkWindow.SetParent(talkCanvasRect, false);
            talkWindow.anchorMin = new Vector2(0, 0);
            talkWindow.anchorMax = new Vector2(1, 0);
            talkWindow.pivot = new Vector2(0.5f, 0);
            talkWindow.anchoredPosition = Vector2.zero;
            talkWindow.sizeDelta = Vector2.zero;

            var bg = talkWindowGo.GetComponent<RawImage>();
            bg.texture = shade;
            bg.color = Color.white;
            bg.raycastTarget = true;

            var advance = talkWindowGo.GetComponent<UnityEngine.UI.Button>();
            advance.targetGraphic = bg;
            advance.transition = Selectable.Transition.None;
            advance.navigation = new Navigation { mode = Navigation.Mode.None };
            advance.onClick.AddListener(Next);

            var layout = talkWindowGo.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(48, 48, 80, 34);
            layout.spacing = 6;
            layout.childAlignment = TextAnchor.LowerCenter;
            layout.childControlWidth = false;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            var fitter = talkWindowGo.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            if (tmpReady)
            {
                nameText = TmpLabel("Name", talkWindow, NameSize, storyTmp, null, Color.white, TextAlignmentOptions.Center, wordWrap: true);
                jaText = TmpLabel("Message", talkWindow, MessageSize, storyTmp, null, Color.white, TextAlignmentOptions.Bottom, wordWrap: true);
                jaText.lineSpacing = MessageLineSpacing;
                enText = TmpLabel("English", talkWindow, EnglishSize, uiTmp, StoryFont.UiOutline(), new Color(1, 1, 1, 0.85f), TextAlignmentOptions.Center, wordWrap: true);
            }

            var foot = new GameObject("Foot", typeof(RectTransform));
            var footRect = (RectTransform)foot.transform;
            footRect.SetParent(talkWindow, false);
            footRect.sizeDelta = new Vector2(MaxTextWidth, 78);
            var footLe = foot.AddComponent<LayoutElement>();
            footLe.minHeight = 78;
            footLe.preferredHeight = 78;
            var footLayout = foot.AddComponent<HorizontalLayoutGroup>();
            footLayout.padding = new RectOffset(0, 0, 12, 0);
            footLayout.childAlignment = TextAnchor.MiddleCenter;
            footLayout.childControlWidth = false;
            footLayout.childControlHeight = false;
            footLayout.childForceExpandWidth = false;
            footLayout.childForceExpandHeight = false;

            if (tmpReady)
            {
                footText = TmpLabel("Hint", footRect, 24, uiTmp, null, new Color(1, 1, 1, 0.6f), TextAlignmentOptions.Center, wordWrap: false);
                footText.rectTransform.sizeDelta = new Vector2(MaxTextWidth, 66);
            }

            buttonsGo = new GameObject("Buttons", typeof(RectTransform));
            var buttonsRect = (RectTransform)buttonsGo.transform;
            buttonsRect.SetParent(footRect, false);
            var buttonsLayout = buttonsGo.AddComponent<HorizontalLayoutGroup>();
            buttonsLayout.spacing = 18;
            buttonsLayout.childAlignment = TextAnchor.MiddleCenter;
            buttonsLayout.childControlWidth = false;
            buttonsLayout.childControlHeight = false;
            buttonsLayout.childForceExpandWidth = false;
            buttonsLayout.childForceExpandHeight = false;
            var buttonsFitter = buttonsGo.AddComponent<ContentSizeFitter>();
            buttonsFitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            buttonsFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            readPillSprite = PillSprite(300, 66, GradFrom, GradTo, out readPillTex);
            byePillSprite = PillSprite(126, 66, Color.white, Color.white, out byePillTex);
            storyButtons = Row("Story", buttonsRect);
            TmpPill("Read", (RectTransform)storyButtons.transform, 300, 66, readPillSprite, tmpReady ? "Read this scene" : null, Color.white, ReadScene);
            TmpPill("Bye", (RectTransform)storyButtons.transform, 126, 66, byePillSprite, tmpReady ? "Bye" : null, Ink, () => boot.EndTalk());
            // (a host's: as wide as "Raft across the lake" needs)
            startPillSprite = PillSprite(340, 66, GradFrom, GradTo, out startPillTex);
            notNowPillSprite = PillSprite(160, 66, Color.white, Color.white, out notNowPillTex);
            offerButtons = Row("Offer", buttonsRect);
            var start = TmpPill("Start", (RectTransform)offerButtons.transform, 340, 66, startPillSprite, tmpReady ? "" : null, Color.white, Accept);
            startLabel = start.GetComponentInChildren<TextMeshProUGUI>();
            TmpPill("NotNow", (RectTransform)offerButtons.transform, 160, 66, notNowPillSprite, tmpReady ? "Not now" : null, Ink, () => boot.EndTalk());

            talkWindowGo.SetActive(false);
        }

        /// <summary>A row of pills under the last line.</summary>
        static GameObject Row(string objName, RectTransform parent)
        {
            var row = new GameObject(objName, typeof(RectTransform));
            ((RectTransform)row.transform).SetParent(parent, false);
            var layout = row.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 18;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = layout.childControlHeight = false;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            var fit = row.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return row;
        }

        /// <summary>
        /// A camera of its own for the message window (TalkCamera's, while the story's depth of field is up: drawn after
        /// the main camera's post-processing, so the window isn't blurred with the scene behind it); null: the main camera.
        /// </summary>
        public Camera TalkWindowCamera
        {
            get => talkWindowCamera;
            set
            {
                talkWindowCamera = value;
                if (Talking) BindTalkCamera();
            }
        }
        Camera talkWindowCamera;
        /// <summary>How many objects the message window had when it was last put on its camera's layer.</summary>
        int layeredCount;
        /// <summary>The layer the message window is on while it has a camera of its own (Unity's built-in UI layer).</summary>
        public const int WindowLayer = 5;

        void BindTalkCamera()
        {
            if (talkCanvas == null) return;
            if (!CanDrawTalkCanvas)
            {
                talkCanvas.worldCamera = null;
                talkCanvas.enabled = false;
                return;
            }
            var cam = TalkWindowCamera != null ? TalkWindowCamera : Camera.main;
            if (cam == null) return;
            if (talkCanvas.worldCamera != cam) talkCanvas.worldCamera = cam;
            // (on its own camera, the window's layer is the one that camera draws and the main camera leaves out: again
            // when the camera changes or TextMeshPro adds a sub-mesh for a line)
            int layer = cam == TalkWindowCamera ? WindowLayer : 0;
            int count = talkCanvasGo.transform.hierarchyCount;
            if (layer != talkCanvasGo.layer || (layer != 0 && count != layeredCount))
            {
                foreach (var t in talkCanvasGo.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
                layeredCount = count;
            }
            float plane = cam.nearClipPlane + 0.05f;
            if (!Mathf.Approximately(talkCanvas.planeDistance, plane)) talkCanvas.planeDistance = plane;
            talkCanvas.enabled = Talking;
        }

        /// <summary>Show a talk from its first line; a minigame's host's with what she offers on her last.</summary>
        public void ShowTalk(CampusTalks.Member member, CampusTalks.Talk t, Offer offered = null)
        {
            her = member;
            talk = t;
            offer = offered;
            shownFrame = Time.frameCount;
            lineIndex = 0;
            if (storyButtons != null) storyButtons.SetActive(offer == null);
            if (offerButtons != null) offerButtons.SetActive(offer != null);
            if (startLabel != null && offer != null) startLabel.text = offer.label;
            if (talkWindowGo != null) talkWindowGo.SetActive(true);
            BindTalkCamera();
            ShowLine();
        }

        public void HideTalk()
        {
            talk = null;
            her = null;
            offer = null;
            if (talkWindowGo != null) talkWindowGo.SetActive(false);
            if (talkCanvas != null) talkCanvas.enabled = false;
        }

        /// <summary>Her next line (nothing after the last: that's for Read this scene or Bye).</summary>
        public void Next()
        {
            if (talk == null || lineIndex >= talk.lines.Count - 1) return;
            lineIndex++;
            ShowLine();
        }

        void ShowLine()
        {
            var line = talk.lines[lineIndex];
            if (nameText != null) StoryFont.NoteFallback(storyTmp, nameText.text = $"[{boot.Talks.NameOn(her, line)}]");
            if (jaText != null) StoryFont.NoteFallback(storyTmp, jaText.text = line.ja);
            if (enText != null)
            {
                StoryFont.NoteFallback(uiTmp, enText.text = line.en ?? "");
                enText.gameObject.SetActive(!string.IsNullOrEmpty(line.en));
            }
            bool last = lineIndex == talk.lines.Count - 1;
            if (buttonsGo != null) buttonsGo.SetActive(last);
            if (footText != null)
            {
                footText.gameObject.SetActive(!last);
                footText.text = $"{lineIndex + 1} / {talk.lines.Count} · click";
            }
            LineShown?.Invoke(lineIndex);
        }

        /// <summary>Take the host's offer (her Start pill, Enter or E on her last line): into her minigame.</summary>
        public void Accept()
        {
            if (Offering) offer.accept();
        }

        /// <summary>The reader at the talk's first line, in the browser.</summary>
        public string ReaderLink => talk == null ? null : CampusTalks.ReaderLink(her, talk);

        void ReadScene()
        {
            if (talk != null) Application.OpenURL(ReaderLink);
        }

        void OnDestroy()
        {
            // (the canvas and the EventSystem are the HUD's children; the TMP fonts are StoryFont's, kept like Load's)
            if (readPillSprite != null) Destroy(readPillSprite);
            if (readPillTex != null) Destroy(readPillTex);
            if (byePillSprite != null) Destroy(byePillSprite);
            if (byePillTex != null) Destroy(byePillTex);
            foreach (var o in new Object[] { startPillSprite, startPillTex, notNowPillSprite, notNowPillTex }) if (o != null) Destroy(o);
            if (gradient != null) Destroy(gradient);
            if (shade != null) Destroy(shade);
            foreach (var tex in icons.Values) if (tex != null) Destroy(tex);
            icons.Clear();
            if (Panel != null) Destroy(Panel);
        }

        // ------------------------------------------------------------------ minimap

        void SetMap(CampusMap m)
        {
            map = m;
            mapImage.style.backgroundImage = new StyleBackground(m.texture);
            mapLayer.style.display = DisplayStyle.Flex;
        }

        /// <summary>Open Places on the campus's map (the minimap's click, as P), or close it.</summary>
        public void ToggleMap()
        {
            if (boot.Menu == null) return;
            if (MapOpen) boot.Menu.Atlas.Hide();
            else boot.TryShowPlaces();
        }

        readonly HashSet<int> seenPins = new HashSet<int>();

        /// <summary>
        /// The members' faces (the story's icons, 36 px) on a map, the minimap's or Places': each at its spot (px in a box
        /// of `size`), hidden off it or when it isn't listed; a new one goes in with `add`.
        /// </summary>
        internal void PlacePins(Dictionary<int, VisualElement> pins, IEnumerable<(int cid, Vector2 px)> spots, Vector2 size, System.Action<VisualElement> add)
        {
            seenPins.Clear();
            foreach (var (cid, p) in spots)
            {
                seenPins.Add(cid);
                if (!pins.TryGetValue(cid, out var pin))
                {
                    pin = Face(cid, 36, 3);
                    pin.pickingMode = PickingMode.Ignore;
                    pin.style.position = Position.Absolute;
                    pins[cid] = pin;
                    add(pin);
                }
                bool shown = p.x > -18 && p.y > -18 && p.x < size.x + 18 && p.y < size.y + 18;
                pin.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                pin.style.left = p.x - 18;
                pin.style.top = p.y - 18;
            }
            foreach (var kv in pins) if (!seenPins.Contains(kv.Key)) kv.Value.style.display = DisplayStyle.None;
        }

        /// <summary>Whether she's on the campus (the map is the campus's: in a room there's none).</summary>
        bool OnCampus => boot.Place == CampusBootstrap.Campus;

        void UpdateMap()
        {
            var me = boot.Player;
            if (map == null || me == null) return;
            // (not under Places' map, which covers the screen: it would show through)
            bool visible = OnCampus && !(boot.Menu != null && boot.Menu.Atlas.Open);
            mapLayer.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible) return;
            const float size = MapSize;
            // px per map unit; the map's (0-1 across, 0-1 down) top left in the box
            var m = map.ToMap(me.transform.position);
            float mx = m.x, my = 1 - m.y;
            float scale = size / (Span / CampusMap.Square.size);
            float ox = size / 2 - mx * scale, oy = size / 2 - my * scale;
            mapImage.style.left = ox;
            mapImage.style.top = oy;
            mapImage.style.width = mapImage.style.height = scale;
            // (not one whose model didn't load: the pin would mark someone who isn't there)
            PlacePins(pins, boot.Slots.Where(s => !s.Unbuildable).Select(s =>
            {
                var u = map.ToMap(s.spot);
                return (s.data.cid, new Vector2(ox + u.x * scale, oy + (1 - u.y) * scale));
            }), new Vector2(size, size), mapBox.Add);
            // her arrow over the pins: drawn pointing down (the gate, +z), turned by her facing (+x is to the map's left)
            arrow.BringToFront();
            arrow.style.left = ox + mx * scale - 17;
            arrow.style.top = oy + my * scale - 17;
            arrow.style.rotate = new Rotate(new Angle(me.transform.eulerAngles.y, AngleUnit.Degree));
        }

        // ------------------------------------------------------------------ the character menu

        public void ToggleMenu()
        {
            bool open = !MenuOpen;
            if (open && (Talking || boot.Busy || (boot.Menu != null && boot.Menu.Open))) return;
            menu.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            if (!open) return;
            menuGrid.Clear();
            foreach (var m in boot.Talks.members)
            {
                bool me = m.cid == boot.PlayerCid;
                var tile = new VisualElement();
                tile.style.width = 212;
                tile.style.marginLeft = tile.style.marginRight = 12;
                tile.style.marginBottom = 24;
                tile.style.paddingTop = tile.style.paddingBottom = 16;
                tile.style.alignItems = Align.Center;
                Radius(tile, 24);
                tile.style.backgroundColor = me ? new Color(1, 1, 1, 0.22f) : new Color(1, 1, 1, 0.08f);
                if (me) Border(tile, 3, MemberColors.TryGetValue(m.cid, out var c) ? c : Color.white);
                tile.Add(Face(m.cid, 128, 5));
                var en = Text(m.name, 28, tile);
                en.style.marginTop = 10;
                var ja = Text(m.ja, 26, tile, japaneseUi);
                ja.style.color = new Color(1, 1, 1, 0.75f);
                int cid = m.cid;
                tile.RegisterCallback<ClickEvent>(e =>
                {
                    e.StopPropagation();
                    ToggleMenu();
                    if (cid != boot.PlayerCid) boot.WalkAs(cid);
                });
                menuGrid.Add(tile);
            }
        }

        // ------------------------------------------------------------------ parts

        static FontDefinition? Definition(FontAsset f) => f != null ? FontDefinition.FromSDFFont(f) : (FontDefinition?)null;

        internal Label Text(string s, float size, VisualElement parent, FontDefinition? font = null)
        {
            var l = new Label(s) { pickingMode = PickingMode.Ignore };
            l.style.fontSize = size;
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            l.style.whiteSpace = WhiteSpace.Normal;
            l.style.marginLeft = l.style.marginRight = l.style.marginTop = l.style.marginBottom = 0;
            l.style.paddingLeft = l.style.paddingRight = l.style.paddingTop = l.style.paddingBottom = 0;
            if (font is FontDefinition f) l.style.unityFontDefinition = f;
            parent.Add(l);
            return l;
        }

        static TextMeshProUGUI TmpLabel(string objName, RectTransform parent, float size, TMP_FontAsset font, Material material, Color color, TextAlignmentOptions alignment, bool wordWrap)
        {
            var go = new GameObject(objName, typeof(RectTransform), typeof(TextMeshProUGUI));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.sizeDelta = new Vector2(MaxTextWidth, 0);
            var t = go.GetComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            if (material != null) t.fontSharedMaterial = material;
            t.fontSize = size;
            t.color = color;
            t.alignment = alignment;
            t.enableWordWrapping = wordWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            t.richText = false;
            t.raycastTarget = false;
            t.text = "";
            return t;
        }

        UnityEngine.UI.Button TmpPill(string objName, RectTransform parent, float w, float h, Sprite sprite, string label, Color ink, System.Action onClick)
        {
            var go = new GameObject(objName, typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.sizeDelta = new Vector2(w, h);
            var img = go.GetComponent<UnityEngine.UI.Image>();
            img.sprite = sprite;
            img.color = Color.white;
            img.raycastTarget = true;
            var btn = go.GetComponent<UnityEngine.UI.Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.None;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(() => onClick?.Invoke());
            if (label != null)
            {
                var t = TmpLabel("Label", rt, 26, uiTmp, null, ink, TextAlignmentOptions.Center, wordWrap: false);
                var tr = t.rectTransform;
                tr.anchorMin = Vector2.zero;
                tr.anchorMax = Vector2.one;
                tr.offsetMin = Vector2.zero;
                tr.offsetMax = Vector2.zero;
                t.text = label;
            }
            return btn;
        }

        /// <summary>A horizontal-gradient capsule Sprite for uGUI pill buttons, with a 1 px anti-aliased SDF edge.</summary>
        static Sprite PillSprite(int w, int h, Color left, Color right, out Texture2D tex)
        {
            tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float r = h * 0.5f;
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float dy = y + 0.5f - r;
                for (int x = 0; x < w; x++)
                {
                    float px = x + 0.5f;
                    float dx = px - Mathf.Clamp(px, r, w - r);
                    float alpha = Mathf.Clamp01(0.5f - (Mathf.Sqrt(dx * dx + dy * dy) - (r - 0.5f)));
                    var c = Color.Lerp(left, right, x / (w - 1f));
                    c.a *= alpha;
                    pixels[y * w + x] = c;
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>
        /// A button's key first: the minigames' key cap (HudKit.KeyCap, the game's glossy button with the key on it) before
        /// its words, as their prompts have it (the text guide's glyph first, across the campus: the user, 2026-12-25).
        /// </summary>
        internal static void KeyFirst(VisualElement button, string key, float height)
        {
            var cap = HudKit.KeyCap(key, height);
            cap.style.marginRight = height * 0.3f;
            cap.style.marginLeft = -height * 0.2f;
            button.Add(cap);
        }

        /// <summary>A rounded button: the site's gradient (or a plain colour set after), text in `ink`.</summary>
        internal static VisualElement Pill(Texture2D bg, Color ink)
        {
            var p = new VisualElement();
            p.style.flexDirection = FlexDirection.Row;
            p.style.alignItems = Align.Center;
            p.style.justifyContent = Justify.Center;
            p.style.minHeight = 66;
            p.style.paddingLeft = p.style.paddingRight = 36;
            p.style.color = ink;
            Radius(p, 33);
            if (bg != null) p.style.backgroundImage = new StyleBackground(bg);
            return p;
        }

        /// <summary>Her face icon in a circle with a ring of her colour on white.</summary>
        internal VisualElement Face(int cid, float size, float ring)
        {
            var f = new VisualElement { pickingMode = PickingMode.Ignore };
            f.style.width = f.style.height = size;
            f.style.flexShrink = 0; // (a circle, never squeezed into a ring)
            f.style.backgroundColor = Color.white;
            if (icons.TryGetValue(cid, out var tex) && tex != null) f.style.backgroundImage = new StyleBackground(tex);
            Radius(f, size / 2);
            Border(f, ring, MemberColors.TryGetValue(cid, out var c) ? c : Color.white);
            return f;
        }

        internal static void Radius(VisualElement e, float r) =>
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius = e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = r;

        internal static void Border(VisualElement e, float w, Color c)
        {
            e.style.borderLeftWidth = e.style.borderRightWidth = e.style.borderTopWidth = e.style.borderBottomWidth = w;
            e.style.borderLeftColor = e.style.borderRightColor = e.style.borderTopColor = e.style.borderBottomColor = c;
        }

        /// <summary>The story's little face icon (charamini_icon_face_sd), from tools/make_ui_assets.py's PNG (the store's is WebP).</summary>
        internal static Texture2D Icon(int cid)
        {
            return CampusMenu.Pictures.Local(Path.Combine("charaicon", $"charamini_icon_face_sd_{cid}_01.png"), TextureFormat.RGBA32);
        }

        static Texture2D Gradient(Color a, Color b, bool horizontal)
        {
            const int n = 64;
            var t = new Texture2D(horizontal ? n : 1, horizontal ? 1 : n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            // (a vertical one goes from a at the bottom: a texture's rows are bottom-up)
            for (int i = 0; i < n; i++) t.SetPixel(horizontal ? i : 0, horizontal ? 0 : i, Color.Lerp(a, b, i / (n - 1f)));
            t.Apply();
            return t;
        }

        /// <summary>
        /// Her arrow, Minimap.tsx's path (M0 8 L6 -6 L0 -3 L-6 -6 Z in a 20-unit box, pointing down): the arrow's pink with a
        /// white edge 1.6 wide, drawn into the element's box.
        /// </summary>
        internal static void DrawArrow(MeshGenerationContext ctx)
        {
            var r = ctx.visualElement.contentRect;
            Vector2 At(float x, float y) => new Vector2((x + 10) / 20 * r.width, (y + 10) / 20 * r.height);
            var p = ctx.painter2D;
            p.BeginPath();
            p.MoveTo(At(0, 8));
            p.LineTo(At(6, -6));
            p.LineTo(At(0, -3));
            p.LineTo(At(-6, -6));
            p.ClosePath();
            p.fillColor = Arrow;
            p.Fill();
            p.strokeColor = Color.white;
            p.lineWidth = 1.6f / 20 * r.width;
            p.lineJoin = LineJoin.Round;
            p.Stroke();
        }

        static Color Hex(string s) => ColorUtility.TryParseHtmlString(s, out var c) ? c : Color.magenta;
    }
}
