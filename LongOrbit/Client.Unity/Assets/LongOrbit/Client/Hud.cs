using System;
using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// Portrait HUD built in code with UI Toolkit. Panels are rebuilt only when the structure
    /// changes (a command, a finished job, a new selection); numbers and progress bars are kept
    /// current every frame by small updater callbacks, so buttons never vanish mid-press.
    /// Every player-facing text comes from the string table (LongOrbit.Core.Strings); English is the
    /// only table in this release. Arabic text and the mirrored layout are milestone M7.
    /// </summary>
    public sealed partial class Hud : MonoBehaviour
    {
        private sealed class LabelView
        {
            public VisualElement Root;
            public Label Title, Sub;
            public bool Used;
            // What ShowLabel last drew, so an unchanged label is not rebuilt (Hud.Accessibility).
            public bool Shown, Markers;
            public string RawTitle, RawSub;
            public int Tone;
        }

        private sealed class ToastView
        {
            public VisualElement Root;
            public float Until;
        }

        private GameApp _app;
        private VisualElement _root, _worldInput, _labelLayer, _contractHost, _toastHost, _sheetHost, _tabbar, _modalHost;
        private readonly List<Action> _live = new List<Action>();
        private readonly Dictionary<string, LabelView> _labels = new Dictionary<string, LabelView>();
        private readonly List<ToastView> _toasts = new List<ToastView>();
        private readonly List<string> _pendingToasts = new List<string>();
        private readonly Dictionary<int, Vector2> _pointers = new Dictionary<int, Vector2>();
        private int _builtVersion = -1;

        // gesture state
        private Vector2 _downPos;
        private float _downTime, _travel, _pinchDistance;
        private Vector2 _pinchCenter;

        // small bits of panel state
        private int _routeShip = -1, _routeFrom, _routeTo;
        private Res _routeRes = Res.Ore;
        private bool _confirmReset;
        private int _confirmDemolishSlot = -1;

        private Game G { get { return _app.Game; } }
        private long Now { get { return _app.NowMs; } }

        public void Init(GameApp app)
        {
            _app = app;
            // The scripted checks pin their screens: no introduction, story card or note appears by itself there.
            StoryAuto = !app.SmokeMode;
            _root = app.Document.rootVisualElement;
            _root.Clear();
            if (app.Style != null) _root.styleSheets.Add(app.Style);
            _root.AddToClassList("root");
            // Unity 6.7 defaults UI text to its Advanced Text Generator. On this project it has
            // drawn HUD text scrambled or not at all in roughly one launch in ten. The standard
            // generator is the long-established path. Arabic shaping (milestone M7) needs the
            // advanced one, so revisit this choice, with this test, when Arabic is added.
            _root.style.unityTextGenerator = TextGeneratorType.Standard;
            _root.pickingMode = PickingMode.Ignore;

            _worldInput = Add(_root, "fill");
            _worldInput.pickingMode = PickingMode.Position;
            _worldInput.RegisterCallback<PointerDownEvent>(OnPointerDown);
            _worldInput.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            _worldInput.RegisterCallback<PointerUpEvent>(OnPointerUp);
            _worldInput.RegisterCallback<PointerCancelEvent>(OnPointerCancel);
            _worldInput.RegisterCallback<WheelEvent>(OnWheel);

            _labelLayer = Add(_root, "fill");
            _labelLayer.pickingMode = PickingMode.Ignore;

            var top = Add(_root, "top");
            top.pickingMode = PickingMode.Ignore;
            BuildResourceBar(top);
            _contractHost = Add(top, null);
            _guideHint = GuideHintLine(top);
            _toastHost = Add(top, "toasts");
            _toastHost.pickingMode = PickingMode.Ignore;

            var spacer = Add(_root, "spacer");
            spacer.pickingMode = PickingMode.Ignore;

            _sheetHost = Add(_root, "sheet-host");
            _sheetHost.pickingMode = PickingMode.Ignore;
            // The limit lives on the host (a child of the full-height root) so the percentage resolves.
            _sheetHost.style.maxHeight = Length.Percent(52);
            _sheetHost.style.flexShrink = 0;
            _tabbar = Add(_root, "tabbar");

            _modalHost = Add(_root, "fill");
            _modalHost.pickingMode = PickingMode.Ignore;
            InitAccessibility();
        }

        /// <summary>
        /// The band of the screen the HUD leaves free for the 3D view, in screen pixels from the top
        /// (x the top of the band, y its bottom): from the bottom of the top area (resource bar,
        /// contract card, hint and toasts) to the top of the bottom sheet, or of the tab bar when
        /// no sheet is shown. The whole screen height until the HUD has a layout. Used to frame the
        /// camera on what the HUD does not cover.
        /// </summary>
        public Vector2 FreeBandPixels()
        {
            float screenHeight = Screen.height;
            if (_root == null || _root.panel == null) return new Vector2(0f, screenHeight);
            Rect root = _root.worldBound;
            if (float.IsNaN(root.height) || root.height <= 1f) return new Vector2(0f, screenHeight);
            float topEnd = _contractHost.worldBound.yMax;
            if (_guideHint != null && _guideHint.resolvedStyle.display != DisplayStyle.None) topEnd = Mathf.Max(topEnd, _guideHint.worldBound.yMax);
            if (_toastHost.childCount > 0) topEnd = Mathf.Max(topEnd, _toastHost.worldBound.yMax);
            Rect sheet = _sheetHost.worldBound;
            bool sheetShown = _sheetHost.childCount > 0 && sheet.height > 1f;
            float bottom = sheetShown ? sheet.yMin : _tabbar.worldBound.yMin;
            if (float.IsNaN(topEnd) || float.IsNaN(bottom)) return new Vector2(0f, screenHeight);
            // Panel units to pixels: the root fills the screen.
            float toPixels = screenHeight / root.height;
            float top = Mathf.Clamp((topEnd - root.yMin) * toPixels, 0f, screenHeight);
            float end = Mathf.Clamp((bottom - root.yMin) * toPixels, top, screenHeight);
            return new Vector2(top, end);
        }

        // ------------------------------------------------------------------ element helpers

        private static VisualElement Add(VisualElement parent, string classes)
        {
            var e = new VisualElement();
            AddClasses(e, classes);
            parent.Add(e);
            return e;
        }

        private static void AddClasses(VisualElement e, string classes)
        {
            if (string.IsNullOrEmpty(classes)) return;
            foreach (string c in classes.Split(' ')) if (c.Length > 0) e.AddToClassList(c);
        }

        private static Label Text(VisualElement parent, string text, string classes)
        {
            var l = new Label(text);
            AddClasses(l, classes);
            l.pickingMode = PickingMode.Ignore;
            parent.Add(l);
            return l;
        }

        private Button Btn(VisualElement parent, string name, string text, string classes, Action onClick)
        {
            var b = new Button(() => { AudioDirector.Fx(Sfx.Tap); onClick(); }) { text = text, name = name };
            b.AddToClassList("btn");
            AddClasses(b, classes);
            parent.Add(b);
            return b;
        }

        /// <summary>A button with a title line and a smaller detail line.</summary>
        private Button Option(VisualElement parent, string name, string title, string detail, string classes, Action onClick)
        {
            var b = Btn(parent, name, "", "btn-option " + classes, onClick);
            Text(b, title, "opt-title");
            if (!string.IsNullOrEmpty(detail)) Text(b, detail, "opt-sub");
            return b;
        }

        private VisualElement Bar(VisualElement parent, string fillClass, Func<float> value)
        {
            var bar = Add(parent, "bar");
            var fill = Add(bar, "bar-fill " + fillClass);
            _live.Add(() => fill.style.width = Length.Percent(Mathf.Clamp01(value()) * 100f));
            return bar;
        }

        private void Live(Label label, Func<string> text) { _live.Add(() => { string t = text(); if (label.text != t) label.text = t; }); }

        private void EnableWhen(Button b, Func<bool> condition) { _live.Add(() => { bool on = condition(); if (b.enabledSelf != on) b.SetEnabled(on); }); }

        private static void StatRow(VisualElement parent, string name, string value, string valueClass = null)
        {
            var row = Add(parent, "stat-row");
            Text(row, name, "sub");
            Text(row, value, "body " + valueClass);
        }

        private string Cost(long credits, long alloy, long data)
        {
            var parts = new List<string>();
            if (credits > 0) parts.Add(Strings.F("hud.cost.credits", Format.Compact(credits, 1)));
            // Compact leaves amounts up to 9999 as they were and shortens the megaproject and late
            // research prices (131072 data reads 131K).
            if (alloy > 0) parts.Add(Strings.F("hud.cost.alloy", Format.Compact(alloy, 1)));
            if (data > 0) parts.Add(Strings.F("hud.cost.data", Format.Compact(data, 1)));
            return parts.Count == 0 ? Strings.T("hud.cost.free") : string.Join(Strings.T("hud.cost.join"), parts);
        }

        private bool CanPay(long credits, long alloy, long data)
        {
            return G.State.Credits >= credits * Units.Credits && G.State.Station.Alloy >= alloy * Units.Alloy && G.State.ResearchData >= data * Units.Data;
        }

        // ------------------------------------------------------------------ static parts

        private void BuildResourceBar(VisualElement top)
        {
            var bar = Add(top, "resbar");
            Resource(bar, Strings.T("res.credits"), new Color(1f, 0.84f, 0.42f), () => Format.Amount(G.State.Credits, Res.Credits));
            Resource(bar, Strings.T("res.ore"), new Color(0.96f, 0.65f, 0.14f), () => Format.Amount(G.State.Station.Ore, Res.Ore));
            Resource(bar, Strings.T("res.alloy"), new Color(0.55f, 0.75f, 1f), () => Format.Amount(G.State.Station.Alloy, Res.Alloy));
            Resource(bar, Strings.T("res.data"), new Color(0.21f, 0.82f, 0.78f), () => Format.Amount(G.State.ResearchData, Res.Data));
        }

        private readonly List<Action> _always = new List<Action>();

        private void Resource(VisualElement bar, string caption, Color color, Func<string> value)
        {
            var res = Add(bar, "res");
            var dot = Add(res, "res-dot");
            dot.style.backgroundColor = color;
            var col = Add(res, "res-col");
            var val = Text(col, "0", "res-val");
            Text(col, caption, "res-cap");
            _always.Add(() => { string t = value(); if (val.text != t) val.text = t; });
        }

        // ------------------------------------------------------------------ frame loop

        private Rect _appliedSafeArea;
        private Vector2 _appliedScreen;
        private float _appliedPanelWidth;

        /// <summary>
        /// Insets the HUD by the device safe area (notch, rounded corners, gesture bar). The
        /// full-screen layers are absolutely positioned, so the 3D view still fills the screen.
        /// </summary>
        private void ApplySafeArea()
        {
            Rect safe = Screen.safeArea;
            var screen = new Vector2(Screen.width, Screen.height);
            float panelWidth = _root.resolvedStyle.width;
            // The panel width changes with the text size setting (the panel scale), not only with the screen.
            if (safe == _appliedSafeArea && screen == _appliedScreen && panelWidth == _appliedPanelWidth) return;
            if (float.IsNaN(panelWidth) || panelWidth <= 0 || screen.x <= 0) return;
            _appliedSafeArea = safe;
            _appliedScreen = screen;
            _appliedPanelWidth = panelWidth;
            float k = panelWidth / screen.x;   // screen pixels to panel units
            _safeInsets = new Vector4(Mathf.Max(0, safe.xMin) * k, Mathf.Max(0, screen.y - safe.yMax) * k,
                                      Mathf.Max(0, screen.x - safe.xMax) * k, Mathf.Max(0, safe.yMin) * k);
            _root.style.paddingLeft = _safeInsets.x;
            _root.style.paddingRight = _safeInsets.z;
            _root.style.paddingTop = _safeInsets.y;
            _root.style.paddingBottom = _safeInsets.w;
            ApplyOverlayInsets();   // Hud.Story: the full-screen overlays are not inside the root's padding
        }

        private void Update()
        {
            if (_app == null || _root == null) return;
            ApplySafeArea();
            UpdateStory();   // Hud.Story: the introduction, its camera, story cards and briefing notes
            if (_builtVersion != _app.StructureVersion)
            {
                _builtVersion = _app.StructureVersion;
                Rebuild();
            }
            UpdateGuide();
            foreach (var a in _always) a();
            foreach (var a in _live) a();
            UpdateToasts();
        }

        private void LateUpdate()
        {
            if (_app == null || _root == null) return;
            UpdateLabels();
        }

        private void Rebuild()
        {
            _live.Clear();
            BuildContract();
            BuildTabs();
            BuildSheet();
            BuildModal();
        }

        public void Toast(string message)
        {
            _pendingToasts.Add(message);
        }

        private void UpdateToasts()
        {
            // Messages wait while an overlay covers the HUD (the introduction hides the top area),
            // so a save-recovery message or a finished job is still seen once it closes.
            if (OverlayOpen) { ExpireToasts(); return; }
            foreach (string message in _pendingToasts)
            {
                var t = new ToastView { Root = Add(_toastHost, "toast"), Until = Time.unscaledTime + 3.2f };
                t.Root.pickingMode = PickingMode.Ignore;
                Text(t.Root, message, null);
                _toasts.Add(t);
                while (_toasts.Count > _maxToasts)
                {
                    _toasts[0].Root.RemoveFromHierarchy();
                    _toasts.RemoveAt(0);
                }
            }
            _pendingToasts.Clear();
            ExpireToasts();
        }

        private void ExpireToasts()
        {
            for (int i = _toasts.Count - 1; i >= 0; i--)
            {
                if (Time.unscaledTime < _toasts[i].Until) continue;
                _toasts[i].Root.RemoveFromHierarchy();
                _toasts.RemoveAt(i);
            }
        }

        /// <summary>Layout facts for the smoke report, so an invisible or collapsed HUD is caught automatically.</summary>
        public string Diagnostics()
        {
            var doc = _app.Document;
            var sb = new System.Text.StringBuilder();
            sb.Append("docEnabled=").Append(doc.enabled && doc.gameObject.activeInHierarchy);
            sb.Append(" sameRoot=").Append(ReferenceEquals(doc.rootVisualElement, _root));
            sb.Append(" panel=").Append(_root.panel != null);
            sb.Append(" root=").Append(_root.worldBound);
            sb.Append(" rootDisplay=").Append(_root.resolvedStyle.display).Append("/").Append(_root.resolvedStyle.visibility).Append("/").Append(_root.resolvedStyle.opacity);
            sb.Append(" sheets=").Append(_root.styleSheets.count);
            sb.Append(" tabbar=").Append(_tabbar.worldBound);
            sb.Append(" sheetHost=").Append(_sheetHost.worldBound);
            sb.Append(" contract=").Append(_contractHost.worldBound);
            sb.Append(" children=").Append(_root.childCount);
            if (_root.panel != null) sb.Append(" tree=").Append(_root.panel.visualTree.worldBound);
            sb.Append(" screen=").Append(Screen.width).Append("x").Append(Screen.height);
            // Display scale readings: scrambled HUD text has only been seen around display changes.
            sb.Append(" dpi=").Append(Screen.dpi);
            sb.Append(" system=").Append(Display.main.systemWidth).Append("x").Append(Display.main.systemHeight);
            sb.Append(" rendering=").Append(Display.main.renderingWidth).Append("x").Append(Display.main.renderingHeight);
            return sb.ToString();
        }

        /// <summary>True when the main HUD regions have a sane on-screen size.</summary>
        public bool LayoutLooksValid()
        {
            Rect root = _root.worldBound, tabs = _tabbar.worldBound;
            return _root.panel != null && root.width > 100 && root.height > 100 && tabs.height > 20 && tabs.yMax <= root.yMax + 2 && !float.IsNaN(tabs.y);
        }

        /// <summary>
        /// Texts of every label and button in the HUD (world labels and toasts included) that show a
        /// missing string-table key ("[hud.something]"). Used by the scripted smoke run; empty when all is well.
        /// </summary>
        public List<string> FindMissingKeys()
        {
            var missing = new List<string>();
            _root.Query<TextElement>().ForEach(e =>
            {
                if (StringTable.IsMissing(e.text) && !missing.Contains(e.text)) missing.Add(e.text);
            });
            return missing;
        }

        /// <summary>True if an element with this name is in the HUD. Used by the scripted smoke run.</summary>
        public bool Has(string name) { return _root.Q(name) != null; }

        /// <summary>Presses a named button the same way a tap would. Used by the scripted smoke run.</summary>
        public bool Click(string name)
        {
            var b = _root.Q<Button>(name);
            if (b == null || !b.enabledInHierarchy) return false;
            using (var e = NavigationSubmitEvent.GetPooled())
            {
                e.target = b;
                b.SendEvent(e);
            }
            return true;
        }

        // ------------------------------------------------------------------ contract card

        private void BuildContract()
        {
            _contractHost.Clear();
            var contract = G.CurrentContract();
            var card = Add(_contractHost, "card card-gold");
            if (contract == null)
            {
                Text(card, Strings.T("hud.contract.all_done"), "eyebrow");
                Text(card, Strings.T("hud.contract.all_done_text"), "sub");
                return;
            }
            var head = Add(card, "row");
            Text(head, contract.IsCommission
                ? Strings.F("hud.contract.commission", contract.Index - G.Config.Contracts.Count + 1)
                : Strings.F("hud.contract.number", contract.Index + 1, G.Config.Contracts.Count), "eyebrow");
            Text(head, Strings.F("hud.contract.reward", Cost(contract.RewardCredits, 0, contract.RewardData)), "sub gold");
            Text(card, Strings.ContractTitle(contract), "h2");
            Text(card, Strings.ContractGoal(contract), "sub");

            var row = Add(card, "row");
            var barHost = Add(row, "grow");
            Bar(barHost, "bar-gold", () => { var p = contract.Progress(G); return p[1] <= 0 ? 1f : (float)Math.Min(p[0], p[1]) / p[1]; });
            var count = Text(row, "", "sub");
            count.style.marginLeft = 14;
            Live(count, () => { var p = contract.Progress(G); return Strings.F("hud.common.of_cap", Math.Min(p[0], p[1]), p[1]); });

            var claim = Btn(card, "contract-claim", Strings.T("hud.contract.claim"), "btn-gold", () => _app.Run(G.ClaimContract(Now), Sfx.Reward));
            _live.Add(() =>
            {
                var show = G.ContractReady() ? DisplayStyle.Flex : DisplayStyle.None;
                if (claim.style.display != show) claim.style.display = show;
            });
        }

        // ------------------------------------------------------------------ tabs

        private void BuildTabs()
        {
            _tabbar.Clear();
            TabButton(Tab.Map, "map");
            TabButton(Tab.Colonies, "colonies");
            TabButton(Tab.Fleet, "fleet");
            TabButton(Tab.Research, "research");
            TabButton(Tab.Command, "command");
        }

        /// <summary>A bottom tab. The element name ("tab-map") is fixed; only the caption is translated.</summary>
        private void TabButton(Tab tab, string id)
        {
            var b = new Button(() => { AudioDirector.Fx(Sfx.Tap); _app.SetTab(tab); }) { text = Strings.T("hud.tab." + id), name = "tab-" + id };
            b.AddToClassList("tab");
            if (_app.Tab == tab) b.AddToClassList("tab-on");
            _tabbar.Add(b);
        }

        // ------------------------------------------------------------------ sheets

        private void BuildSheet()
        {
            _sheetHost.Clear();
            _tipBuilt = 0;
            switch (_app.Tab)
            {
                case Tab.Colonies: BuildColonies(Sheet()); break;
                case Tab.Fleet: BuildFleet(Sheet()); break;
                case Tab.Research: BuildResearch(Sheet()); break;
                case Tab.Command: BuildCommand(Sheet()); break;
                default:
                    if (_app.GalaxyOpen)
                    {
                        if (_app.SelectedStar >= 0) BuildStar(Sheet(), _app.SelectedStar);
                        else BuildGalaxyHint();
                    }
                    else if (_app.FocusedBody >= 0) BuildColonyView(Sheet(), _app.FocusedBody);
                    else if (_app.SelectedAnomaly >= 0) BuildAnomaly(Sheet(), _app.SelectedAnomaly);   // Hud.Anomaly
                    else if (_app.SelectedBody >= 0) BuildBody(Sheet(), _app.SelectedBody);
                    else BuildMapHint();
                    break;
            }
        }

        private VisualElement Sheet()
        {
            var sheet = Add(_sheetHost, "sheet");
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            scroll.style.flexShrink = 1;
            sheet.Add(scroll);
            BuildTip(scroll.contentContainer);   // Hud.Tips: a briefing note, when one is due here
            return scroll.contentContainer;
        }

        private void BuildMapHint()
        {
            var host = Add(_sheetHost, null);
            host.pickingMode = PickingMode.Ignore;
            host.style.alignItems = Align.Center;
            var system = G.GetSystem(_app.ViewSystem);
            var hint = Text(host, Strings.F("hud.map.hint", G.SystemName(_app.ViewSystem)), "hint");
            hint.pickingMode = PickingMode.Ignore;
            var galaxy = Btn(host, "act-galaxy", Strings.T("hud.map.galaxy"), "btn-small btn-ghost", () => _app.OpenGalaxy());
            galaxy.style.marginBottom = 14;
        }

        // ---------- galaxy map

        private void BuildGalaxyHint()
        {
            var host = Add(_sheetHost, null);
            host.pickingMode = PickingMode.Ignore;
            host.style.alignItems = Align.Center;
            int open = G.State.Systems.Count, sectors = G.Galaxy.SectorCount;
            string key = (open == 1 ? "hud.galaxy.hint_one" : "hud.galaxy.hint_many") + (sectors > 1 ? "_sectors" : "");
            var hint = Text(host, Strings.F(key, open, sectors), "hint");
            hint.pickingMode = PickingMode.Ignore;
            var back = Btn(host, "act-galaxy-back", Strings.F("hud.galaxy.back", G.SystemName(_app.ViewSystem)), "btn-small btn-ghost", () => _app.CloseGalaxy());
            back.style.marginBottom = 14;
        }

        private void BuildStar(VisualElement sheet, int index)
        {
            var map = G.Galaxy;
            if (index < 0 || index >= map.Stars.Count) { _app.SelectedStar = -1; BuildGalaxyHint(); return; }
            var node = map.Stars[index];
            StarState state = WorldView.StateOf(G, index);

            var head = Add(sheet, "row");
            var title = Add(head, "row-left grow");
            Text(title, state == StarState.Uncharted ? Strings.T("hud.star.uncharted") : node.Name, "h1");
            Text(title, Strings.T(index == 0 ? "hud.star.home" : state == StarState.Open ? "hud.star.open" : state == StarState.Charted ? "hud.star.charted" : "hud.star.unknown"), "chip");
            Btn(head, "act-galaxy-close", Strings.T("hud.star.back"), "btn-ghost btn-small btn-inline", () => _app.CloseGalaxy());

            if (state == StarState.Uncharted)
            {
                Text(sheet, Strings.T("hud.star.uncharted_text"), "sub");
                return;
            }

            var system = G.GetSystem(index);
            Text(sheet, Strings.F(map.SectorCount > 1 ? "hud.star.summary_sector" : "hud.star.summary",
                WorldView.StarKindName(node.StarKind), system.Layout.Bodies.Count, map.SectorOf(index) + 1), "sub");

            if (state == StarState.Open)
            {
                int surveyed = 0, colonies = 0;
                foreach (var b in system.Layout.Bodies)
                {
                    var body = G.FindBody(b.Id);
                    if (body != null && body.Surveyed) surveyed++;
                    if (G.FindColonyOnBody(b.Id) != null) colonies++;
                }
                var stats = Add(sheet, "inner");
                StatRow(stats, Strings.T("hud.star.surveyed"), Strings.F("hud.star.surveyed_value", surveyed, system.Layout.Bodies.Count));
                StatRow(stats, Strings.T("hud.star.colonies"), colonies.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Btn(sheet, "act-open-system", Strings.F("hud.common.open_named", node.Name), "btn-primary", () => _app.OpenSystem(index));
                return;
            }

            var mission = G.FindMissionForSystem(index);
            if (mission != null && mission.State == MissionState.Traveling)
            {
                var status = Text(sheet, "", "sub");
                Live(status, () => Strings.F("hud.star.jumping", Format.Duration(mission.EndMs - Now)));
                Bar(sheet, "", () => WorldView.Progress(mission.StartMs, mission.EndMs, Now));
                return;
            }
            if (mission != null)
            {
                Text(sheet, Strings.T("hud.star.charted_ready"), "sub");
                int missionId = mission.Id;
                Btn(sheet, "act-claim-jump", Strings.F("hud.common.open_named", node.Name), "btn-gold", () => _app.Run(G.ClaimMission(missionId, Now)));
                return;
            }
            if (!G.IsResearched(GameConfig.ResearchJumpDrive))
            {
                Text(sheet, Strings.T("hud.star.needs_jump_drive"), "sub warn");
                Btn(sheet, "act-goto-research", Strings.T("hud.common.open_research"), "btn-ghost btn-small", () => _app.SetTab(Tab.Research));
                return;
            }

            bool gate = G.IsGateJump(index);
            int sectorNumber = map.SectorOf(index) + 1;
            if (gate && !G.HasSectorGates())
            {
                Text(sheet, Strings.F("hud.star.needs_gate", sectorNumber), "sub warn");
                Btn(sheet, "act-goto-research", Strings.T("hud.common.open_research"), "btn-ghost btn-small", () => _app.SetTab(Tab.Research));
                return;
            }

            long credits = G.JumpCostCredits(index), alloy = G.JumpCostAlloy(index);
            if (gate)
                Text(sheet, Strings.F("hud.star.gate_text", sectorNumber, G.Config.GateCostMultiplier, Format.Duration(G.Config.GateExtraSeconds * 1000L)), "sub");
            else
                Text(sheet, Strings.T("hud.star.jump_text"), "sub");
            var jump = Btn(sheet, "act-jump", Strings.F(gate ? "hud.star.gate_button" : "hud.star.jump_button", Cost(credits, alloy, 0), Format.Duration(G.JumpSeconds(index) * 1000L)), "btn-primary",
                () => _app.Run(G.StartJump(index, Now), Sfx.Launch));
            var reason = Text(sheet, "", "sub warn");
            _live.Add(() =>
            {
                Err why;
                bool allowed = G.CanJumpTo(index, out why);
                bool ok = allowed && CanPay(credits, alloy, 0);
                if (jump.enabledSelf != ok) jump.SetEnabled(ok);
                string text = !allowed ? (why == Err.Busy ? Strings.T("hud.common.scouts_busy") : Format.ErrorText(why))
                    : !CanPay(credits, alloy, 0) ? Strings.T("hud.star.cannot_pay") : "";
                if (reason.text != text) reason.text = text;
            });
        }

        // ---------- world drawer

        private static string TypeBlurb(BodyType t)
        {
            switch (t)
            {
                case BodyType.Rocky: return Strings.T("body.blurb.rocky");
                case BodyType.Desert: return Strings.T("body.blurb.desert");
                case BodyType.Frozen: return Strings.T("body.blurb.frozen");
                case BodyType.Ocean: return Strings.T("body.blurb.ocean");
                case BodyType.Volcanic: return Strings.T("body.blurb.volcanic");
                case BodyType.GasGiant: return Strings.T("body.blurb.gasgiant");
                default: return Strings.T("body.blurb.unknown");
            }
        }

        private void BuildBody(VisualElement sheet, int bodyId)
        {
            var layout = G.GetBodyLayout(bodyId);
            var body = G.FindBody(bodyId);
            if (layout == null || body == null) { _app.SelectedBody = -1; BuildMapHint(); return; }
            var colony = G.FindColonyOnBody(bodyId);
            var mission = G.FindMissionForBody(bodyId);

            var head = Add(sheet, "row");
            Text(head, layout.Name, "h1");
            Text(head, body.Surveyed ? WorldView.TypeName(body.Type) : Strings.T("body.unsurveyed"), "chip");

            if (!body.Surveyed)
            {
                if (mission == null)
                {
                    Text(sheet, Strings.T("hud.body.unknown_text"), "sub");
                    var send = Btn(sheet, "act-survey", Strings.F("hud.body.send_scout", G.SurveySeconds(bodyId)), "btn-primary", () => _app.Run(G.StartSurvey(bodyId, Now), Sfx.Launch));
                    EnableWhen(send, () => G.IdleScout() != null);
                    var busy = Text(sheet, "", "sub warn");
                    Live(busy, () => G.IdleScout() == null ? Strings.T("hud.common.scouts_busy") : "");
                }
                else if (mission.State == MissionState.Traveling)
                {
                    var status = Text(sheet, "", "sub");
                    Live(status, () => Strings.F("hud.body.en_route", Format.Duration(mission.EndMs - Now)));
                    Bar(sheet, "", () => WorldView.Progress(mission.StartMs, mission.EndMs, Now));
                }
                else
                {
                    Text(sheet, Strings.T("hud.body.in_orbit"), "sub");
                    Btn(sheet, "act-claim-survey", Strings.T("hud.common.collect_survey"), "btn-gold", () => _app.Run(G.ClaimMission(mission.Id, Now)));
                }
                return;
            }

            Text(sheet, TypeBlurb(body.Type), "sub");
            if (Game.IsOrbital(body)) { BuildOrbitalBody(sheet, bodyId, body, colony); return; }
            if (body.Colonizable)
            {
                var stats = Add(sheet, "inner");
                RatedRow(stats, Strings.T("hud.body.ore_richness"), body.OreRichness);
                RatedRow(stats, Strings.T("hud.body.sunlight"), body.Solar);
                // A terraformed colony world counts the site terraforming opened (v0.21.0).
                int sites = colony != null ? G.ColonySites(colony) : body.Slots;
                StatRow(stats, Strings.T("hud.body.sites"), sites.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            if (colony != null)
            {
                Btn(sheet, "act-view-colony", Strings.T("hud.body.view_tier." + WorldView.TierKey(colony.Tier)), "btn-primary", () => _app.FocusBody(bodyId));
            }
            else if (body.Colonizable)
            {
                long credits = G.Config.OutpostCostCredits(G.State.Colonies.Count), alloy = G.Config.OutpostCostAlloy(G.State.Colonies.Count);
                if (G.State.Colonies.Count >= G.MaxColonies())
                    Text(sheet, Strings.F("hud.body.max_colonies", G.MaxColonies()), "sub warn");
                else
                {
                    var b = Btn(sheet, "act-outpost", Strings.F("hud.body.establish", Cost(credits, alloy, 0)), "btn-amber", () => _app.Run(G.EstablishOutpost(bodyId, Now)));
                    EnableWhen(b, () => CanPay(credits, alloy, 0));
                    PayReason(sheet, credits, alloy, 0);
                }
            }
        }

        // ---------- colony close-up

        private string FacilityStat(FacilityType type, int level, BodyState body)
        {
            var def = G.Config.Facilities[type];
            long output = G.Config.Output(def, level);
            switch (type)
            {
                case FacilityType.Generator: return Strings.F("hud.stat.power", Format.Compact(output * G.GeneratorPermille(body) / 1000, 1000));
                case FacilityType.Harvester: return Strings.F("hud.stat.credits", Format.PerMinute(G.HarvestRate(def, level), Res.Credits));
                case FacilityType.Extractor: return Strings.F("hud.stat.ore", Format.PerMinute(output * body.OreRichness / 1000, Res.Ore));
                case FacilityType.Refinery: return Strings.F("hud.stat.alloy", Format.PerMinute(output * body.RefineBonus / 1000 * G.Config.RefineRatio, Res.Alloy));
                case FacilityType.Laboratory: return Strings.F("hud.stat.data", Format.PerMinute(output * body.LabBonus / 1000, Res.Data));
                default: return Strings.F("hud.stat.depot", G.Config.DepotOrePerLevel * level, G.Config.DepotAlloyPerLevel * level);
            }
        }

        private string PowerNeed(FacilityType type, int level, BodyState body)
        {
            long p = G.Config.Power(G.Config.Facilities[type], level) * body.PowerUpkeep / 1000;
            return p == 0 ? Strings.T("hud.stat.no_power") : Strings.F("hud.stat.uses_power", Format.Compact(p, 1000));
        }

        private void BuildColonyView(VisualElement sheet, int bodyId)
        {
            var colony = G.FindColonyOnBody(bodyId);
            var body = G.FindBody(bodyId);
            if (colony == null || body == null) { _app.BackToSystem(); return; }
            int colonyId = colony.Id;

            var head = Add(sheet, "row");
            var title = Add(head, "row-left grow");
            Text(title, G.BodyName(bodyId), "h1");
            Text(title, WorldView.TierName(colony.Tier), "chip");
            Btn(head, "act-back", Strings.T("hud.colony.system_view"), "btn-ghost btn-small btn-inline", () => _app.BackToSystem());

            if (_app.SelectedSlot >= 0) { BuildSlot(sheet, colony, body, _app.SelectedSlot); return; }

            bool orbital = Game.IsOrbital(body);
            Text(sheet, Strings.F(orbital ? "hud.colony.tap_platform" : "hud.colony.tap_site", WorldView.TypeName(body.Type)), "sub");

            // Power
            var power = Add(sheet, "inner");
            var powerRow = Add(power, "row");
            Text(powerRow, Strings.T("hud.colony.power"), "h2");
            var powerText = Text(powerRow, "", "sub");
            Live(powerText, () =>
            {
                var p = G.Plan.FindColony(colonyId);
                if (p == null) return "";
                string made = Format.Compact(p.PowerSupply, 1000), needed = Format.Compact(p.PowerDemand, 1000);
                return p.PowerPermille < 1000 ? Strings.F("hud.colony.power_short", made, needed, Format.Percent(p.PowerPermille))
                                              : Strings.F("hud.colony.power_line", made, needed);
            });
            Bar(power, "bar-gold", () => { var p = G.Plan.FindColony(colonyId); return p == null || p.PowerDemand == 0 ? 1f : Mathf.Min(1f, (float)p.PowerSupply / p.PowerDemand); });

            // Production and storage, with the current bottleneck in plain words.
            var prod = Add(sheet, "inner");
            var oreRow = Add(prod, "row");
            Text(oreRow, Strings.T("res.ore"), "h2");
            var oreText = Text(oreRow, "", "sub");
            Live(oreText, () => Strings.F("hud.common.of_cap", Format.Amount(colony.Inv.Ore, Res.Ore), Format.Amount(G.LocCap(colonyId, Res.Ore), Res.Ore)));
            Bar(prod, "bar-amber", () => Ratio(colony.Inv.Ore, G.LocCap(colonyId, Res.Ore)));
            var oreStatus = Text(prod, "", "sub");
            Live(oreStatus, () =>
            {
                var p = G.Plan.FindColony(colonyId);
                if (p == null || p.ExtractRate == 0) return Strings.T(orbital ? "hud.colony.no_ore_orbital" : "hud.colony.no_extractor");
                return Strings.F(p.ExtractLimit == LimitReason.StorageFull ? "hud.colony.mining_full" : "hud.colony.mining",
                    Format.PerMinute(p.LastExtract, Res.Ore), Format.PerMinute(p.ExtractRate, Res.Ore));
            });

            var alloyRow = Add(prod, "row");
            alloyRow.style.marginTop = 10;
            Text(alloyRow, Strings.T("res.alloy"), "h2");
            var alloyText = Text(alloyRow, "", "sub");
            Live(alloyText, () => Strings.F("hud.common.of_cap", Format.Amount(colony.Inv.Alloy, Res.Alloy), Format.Amount(G.LocCap(colonyId, Res.Alloy), Res.Alloy)));
            Bar(prod, "bar-steel", () => Ratio(colony.Inv.Alloy, G.LocCap(colonyId, Res.Alloy)));
            var alloyStatus = Text(prod, "", "sub");
            Live(alloyStatus, () =>
            {
                var p = G.Plan.FindColony(colonyId);
                if (p == null || p.RefineOutRate == 0) return Strings.T("hud.colony.no_refinery");
                string key = p.RefineLimit == LimitReason.NoInput ? "hud.colony.smelting_short"
                           : p.RefineLimit == LimitReason.OutputFull ? "hud.colony.smelting_full" : "hud.colony.smelting";
                return Strings.F(key, Format.PerMinute(p.LastRefineOut, Res.Alloy), Format.PerMinute(p.RefineOutRate, Res.Alloy));
            });
            var labStatus = Text(prod, "", "sub");
            Live(labStatus, () => { var p = G.Plan.FindColony(colonyId); return p != null && p.LabRate > 0 ? Strings.F("hud.colony.lab", Format.PerMinute(p.LabRate, Res.Data)) : ""; });
            if (orbital) HarvestLine(prod, colonyId);

            // Focus
            var focus = Add(sheet, "inner");
            Text(focus, Strings.T("hud.colony.focus"), "h2");
            string focusRule = Strings.F("hud.colony.focus_rule", G.Config.FocusBonusPermille / 10, G.Config.FocusPenaltyPermille / 10);
            Text(focus, colony.Focus == Focus.None ? Strings.F("hud.colony.focus_first", focusRule)
                                                   : Strings.F("hud.colony.focus_change", focusRule, G.Config.FocusChangeCost), "sub");
            var focusRow = Add(focus, "row");
            FocusButton(focusRow, colony, Focus.Mining);
            FocusButton(focusRow, colony, Focus.Industry);
            FocusButton(focusRow, colony, Focus.Science);

            if (colony.Tier < G.Config.MaxTier)
            {
                long credits = G.Config.TierCostCredits[colony.Tier + 1], alloy = G.Config.TierCostAlloy[colony.Tier + 1];
                int nextSlots = Math.Min(G.Config.TierSlots[colony.Tier + 1], G.SiteCount(body));
                string gain = Strings.T(nextSlots > G.UnlockedSlots(colony) ? "hud.colony.grow_site" : "hud.colony.grow_storage");
                var up = Option(sheet, "act-tier", Strings.F("hud.colony.grow", WorldView.TierName(colony.Tier + 1), Cost(credits, alloy, 0)), gain, "btn-amber", () => _app.Run(G.UpgradeTier(colonyId, Now)));
                EnableWhen(up, () => CanPay(credits, alloy, 0));
                PayReason(sheet, credits, alloy, 0);
            }

            BuildTerraformCard(sheet, colony, body);   // Hud.Terraform (v0.21.0)
        }

        /// <summary>"focus.mining", "focus.industry", "focus.science".</summary>
        private static string FocusKey(Focus focus) { return "focus." + focus.ToString().ToLowerInvariant(); }

        private static float Ratio(long value, long cap) { return cap <= 0 ? 0f : Mathf.Clamp01((float)((double)value / cap)); }

        /// <summary>A focus button. The element name ("focus-mining") comes from the enum; only the caption is translated.</summary>
        private void FocusButton(VisualElement row, Colony colony, Focus focus)
        {
            bool on = colony.Focus == focus;
            int id = colony.Id;
            var b = Btn(row, "focus-" + focus.ToString().ToLowerInvariant(), Strings.T(FocusKey(focus)), "btn-small btn-flex " + (on ? "btn-on" : "btn-ghost"), () => _app.Run(G.SetFocus(id, focus, Now)));
            b.SetEnabled(!on);
        }

        private void BuildSlot(VisualElement sheet, Colony colony, BodyState body, int slot)
        {
            int colonyId = colony.Id;
            if (_confirmDemolishSlot != slot) _confirmDemolishSlot = -1;
            var back = Btn(sheet, "act-slot-back", Strings.T("hud.slot.back"), "btn-ghost btn-small", () => _app.SelectSlot(-1));
            back.style.alignSelf = Align.FlexStart;

            bool orbital = G.IsOrbitalColony(colony);
            if (slot >= G.UnlockedSlots(colony))
            {
                Text(sheet, Strings.F(orbital ? "hud.slot.platform_locked" : "hud.slot.locked", slot + 1), "h2");
                Text(sheet, Strings.T("hud.slot.locked_text"), "sub");
                return;
            }

            var f = G.FindFacility(colony, slot);
            if (f == null)
            {
                Text(sheet, Strings.F(orbital ? "hud.slot.platform" : "hud.slot.choose", slot + 1), "h2");
                var prices = new List<long>();   // credits, alloy of each priced choice, for the reason line
                var missing = OpeningKindsMissing(colony, orbital);
                bool reserve = missing.Count > 0 && FreeSites(colony) <= missing.Count;
                FacilityType suggested = missing.Count > 0 ? missing[0] : (orbital ? FacilityType.Harvester : FacilityType.Laboratory);
                bool held = false;
                foreach (var type in BuildOptions(orbital))
                {
                    var def = G.Config.Facilities[type];
                    long credits = G.FacilityCostCredits(def, 1), alloy = G.Config.CostAlloy(def, 1);
                    string name = Strings.FacilityName(type);
                    string detail = Strings.F("hud.slot.option_detail", Strings.FacilityBlurb(type), FacilityStat(type, 1, body), PowerNeed(type, 1, body));
                    var kind = type;
                    if (G.FacilityAllowed(colony, type) != Err.Ok) { UnavailableOption(sheet, type); continue; }
                    if (!G.IsFacilityUnlocked(type))
                    {
                        // Opening guard: only the two starter facilities until the first contracts are done.
                        // The opening guard lifts when the contract before StarterOnlyUntilContract ("Power Up") is claimed.
                        string unlockedBy = Strings.ContractTitle(G.Config.Contracts[Math.Max(0, Math.Min(G.Config.StarterOnlyUntilContract, G.Config.Contracts.Count) - 1)]);
                        var locked = Option(sheet, "build-" + type, Strings.F("hud.slot.option_locked", name),
                            Strings.F("hud.slot.option_locked_detail", unlockedBy, Strings.FacilityWithArticle(FacilityType.Generator), Strings.FacilityWithArticle(FacilityType.Extractor)), "btn-ghost", () => { });
                        locked.SetEnabled(false);
                        continue;
                    }
                    if (reserve && !missing.Contains(type))
                    {
                        // The opening's contracts still need this site for a building no colony has yet.
                        var kept = Option(sheet, "build-" + type, Strings.F("hud.slot.option", name, Cost(credits, alloy, 0), Format.Duration(G.BuildMs(def, 1))), detail, "btn-ghost", () => { });
                        kept.SetEnabled(false);
                        held = true;
                        continue;
                    }
                    var b = Option(sheet, "build-" + type, Strings.F("hud.slot.option", name, Cost(credits, alloy, 0), Format.Duration(G.BuildMs(def, 1))), detail,
                        type == suggested ? "btn-primary" : "", () => _app.Run(G.Build(colonyId, slot, kind, Now)));
                    EnableWhen(b, () => CanPay(credits, alloy, 0));
                    prices.Add(credits);
                    prices.Add(alloy);
                }
                if (held)
                {
                    var why = Text(sheet, Strings.F("hud.build.reserved", Strings.FacilityWithArticle(missing[0])), "sub warn");
                    why.AddToClassList("reason");
                }
                BuildMenuReason(sheet, prices);
                return;
            }

            var fdef = G.Config.Facilities[f.Type];
            Text(sheet, f.Level > 0 ? Strings.F("hud.slot.title_level", Strings.FacilityName(f.Type), f.Level) : Strings.FacilityName(f.Type), "h2");
            Text(sheet, Strings.FacilityBlurb(f.Type), "sub");

            if (f.UpgradeEndMs > 0)
            {
                long total = G.BuildMs(fdef, f.Level + 1);
                var status = Text(sheet, "", "sub warn");
                Live(status, () => f.Level == 0 ? Strings.F("hud.slot.constructing", Format.Duration(f.UpgradeEndMs - Now))
                                                : Strings.F("hud.common.upgrading", f.Level + 1, Format.Duration(f.UpgradeEndMs - Now)));
                Bar(sheet, "bar-amber", () => 1f - Mathf.Clamp01((float)(f.UpgradeEndMs - Now) / Mathf.Max(1, total)));
            }
            if (f.Level > 0)
            {
                var stats = Add(sheet, "inner");
                StatRow(stats, Strings.T("hud.slot.now"), Strings.F("hud.stat.line", FacilityStat(f.Type, f.Level, body), PowerNeed(f.Type, f.Level, body)));
                if (f.Level < fdef.MaxLevel) StatRow(stats, Strings.F("hud.slot.level", f.Level + 1), Strings.F("hud.stat.line", FacilityStat(f.Type, f.Level + 1, body), PowerNeed(f.Type, f.Level + 1, body)), "good");
            }
            if (f.UpgradeEndMs == 0 && f.Level < fdef.MaxLevel)
            {
                int target = f.Level + 1;
                long credits = G.FacilityCostCredits(fdef, target), alloy = G.Config.CostAlloy(fdef, target);
                var up = Btn(sheet, "act-upgrade", Strings.F("hud.slot.upgrade", Cost(credits, alloy, 0), Format.Duration(G.BuildMs(fdef, target))), "btn-amber", () => _app.Run(G.Upgrade(colonyId, slot, Now)));
                EnableWhen(up, () => CanPay(credits, alloy, 0));
                PayReason(sheet, credits, alloy, 0);
            }
            else if (f.Level >= fdef.MaxLevel) Text(sheet, Strings.T("hud.slot.max_level"), "sub good");

            if (_confirmDemolishSlot == slot)
            {
                Btn(sheet, "act-demolish-confirm", Strings.T("hud.slot.demolish_confirm"), "btn-ghost warn", () =>
                {
                    _confirmDemolishSlot = -1;
                    _app.Run(G.Demolish(colonyId, slot, Now));
                });
            }
            else
            {
                Btn(sheet, "act-demolish", Strings.T("hud.slot.demolish"), "btn-ghost btn-small", () => { _confirmDemolishSlot = slot; _app.StructureVersion++; });
            }
        }

        /// <summary>
        /// The opening keeps the first colony's last sites for the buildings its contracts need:
        /// while contracts up to Heavy Industry are open, the kinds among Generator, Extractor and
        /// Refinery that no colony has yet (built or under construction), in that order. Empty
        /// otherwise, and always for any other colony.
        /// </summary>
        private List<FacilityType> OpeningKindsMissing(Colony colony, bool orbital)
        {
            var missing = new List<FacilityType>();
            if (orbital || G.State.ContractIndex > 4 || G.State.Colonies.Count == 0 || G.State.Colonies[0] != colony) return missing;
            foreach (var kind in new[] { FacilityType.Generator, FacilityType.Extractor, FacilityType.Refinery })
            {
                bool had = false;
                foreach (var c in G.State.Colonies)
                    foreach (var f in c.Facilities)
                        if (f.Type == kind) had = true;
                if (!had) missing.Add(kind);
            }
            return missing;
        }

        /// <summary>Open building sites of a colony with nothing on them.</summary>
        private int FreeSites(Colony colony)
        {
            int unlocked = G.UnlockedSlots(colony), n = 0;
            for (int s = 0; s < unlocked; s++) if (G.FindFacility(colony, s) == null) n++;
            return n;
        }

        // ---------- colonies tab

        private void BuildColonies(VisualElement sheet)
        {
            Text(sheet, Strings.T("hud.colonies.title"), "h1");
            Text(sheet, Strings.F("hud.colonies.slots", G.State.Colonies.Count, G.MaxColonies()), "sub");
            if (G.State.Colonies.Count == 0)
            {
                Text(sheet, Strings.T("hud.colonies.none"), "body");
                return;
            }
            foreach (var colony in G.State.Colonies)
            {
                int colonyId = colony.Id, bodyId = colony.BodyId;
                var body = G.FindBody(bodyId);
                var card = Add(sheet, "inner");
                var head = Add(card, "row");
                var left = Add(head, "row-left grow");
                Text(left, G.BodyName(bodyId), "h2");
                Text(left, WorldView.TierName(colony.Tier), "chip");
                if (colony.Focus != Focus.None) Text(left, Strings.T(FocusKey(colony.Focus)), "chip");
                Btn(head, "colony-open-" + colonyId, Strings.T("hud.colonies.open"), "btn-primary btn-small btn-inline", () => _app.FocusBody(bodyId));
                Text(card, Strings.F("hud.colonies.where", WorldView.TypeName(body.Type), G.SystemName(WorldGenerator.SystemOf(bodyId))), "sub");
                var stock = Text(card, "", "body");
                Live(stock, () => Strings.F("hud.colonies.stock", Format.Amount(colony.Inv.Ore, Res.Ore), Format.Amount(G.LocCap(colonyId, Res.Ore), Res.Ore),
                                            Format.Amount(colony.Inv.Alloy, Res.Alloy), Format.Amount(G.LocCap(colonyId, Res.Alloy), Res.Alloy)));
                var status = Text(card, "", "sub");
                Live(status, () => ColonyStatus(colonyId));
            }
        }

        private string ColonyStatus(int colonyId)
        {
            var p = G.Plan.FindColony(colonyId);
            if (p == null) return "";
            var parts = new List<string>();
            if (p.PowerPermille < 1000) parts.Add(Strings.F("hud.status.short_power", Format.Percent(p.PowerPermille)));
            if (p.ExtractRate > 0) parts.Add(p.ExtractLimit == LimitReason.StorageFull ? Strings.T("hud.status.ore_full") : Strings.F("hud.status.mining", Format.PerMinute(p.LastExtract, Res.Ore)));
            if (p.RefineOutRate > 0) parts.Add(p.RefineLimit == LimitReason.NoInput ? Strings.T("hud.status.refinery_short") : p.RefineLimit == LimitReason.OutputFull ? Strings.T("hud.status.alloy_full") : Strings.F("hud.status.smelting", Format.PerMinute(p.LastRefineOut, Res.Alloy)));
            if (p.LabRate > 0) parts.Add(Strings.F("hud.status.research", Format.PerMinute(p.LabRate, Res.Data)));
            if (p.HarvestRate > 0) parts.Add(Strings.F("hud.status.gas_sales", Format.PerMinute(p.HarvestRate, Res.Credits)));
            return parts.Count == 0 ? Strings.T("hud.status.nothing") : string.Join(Strings.T("hud.status.join"), parts);
        }

        // ---------- fleet tab

        private List<int> Locations()
        {
            var list = new List<int> { 0 };
            foreach (var c in G.State.Colonies) list.Add(c.Id);
            return list;
        }

        private int NextLocation(int current, int skip)
        {
            var list = Locations();
            int i = list.IndexOf(current);
            for (int step = 1; step <= list.Count; step++)
            {
                int candidate = list[(i + step + list.Count) % list.Count];
                if (candidate != skip) return candidate;
            }
            return current;
        }

        private void BuildFleet(VisualElement sheet)
        {
            Text(sheet, Strings.T("hud.fleet.title"), "h1");
            int haulerNumber = 0, scoutNumber = 0, vesselNumber = 0;
            foreach (var ship in G.State.Ships)
            {
                int shipId = ship.Id;
                var card = Add(sheet, "inner");
                if (ship.Role == ShipRole.Research)
                {
                    BuildVesselCard(card, ship, ++vesselNumber);   // Hud.Anomaly
                    continue;
                }
                if (ship.Role == ShipRole.Scout)
                {
                    scoutNumber++;
                    Text(card, Strings.F("hud.fleet.scout", scoutNumber), "h2");
                    var mission = G.FindMissionByShip(shipId);
                    bool jump = mission != null && mission.Kind == MissionKind.Jump;
                    string target = mission == null ? "" : jump ? G.SystemName(mission.TargetSystem) : G.BodyName(mission.TargetBodyId);
                    if (mission == null) Text(card, Strings.T("hud.fleet.scout_idle"), "sub");
                    else if (mission.State == MissionState.Traveling)
                    {
                        var status = Text(card, "", "sub");
                        Live(status, () => Strings.F(jump ? "hud.fleet.jumping" : "hud.fleet.surveying", target, Format.Duration(mission.EndMs - Now)));
                        Bar(card, "", () => WorldView.Progress(mission.StartMs, mission.EndMs, Now));
                    }
                    else
                    {
                        Text(card, Strings.F(jump ? "hud.fleet.arrived" : "hud.fleet.in_orbit", target), "sub");
                        int missionId = mission.Id;
                        Btn(card, "fleet-claim-" + scoutNumber, jump ? Strings.F("hud.common.open_named", target) : Strings.T("hud.common.collect_survey"), "btn-gold", () => _app.Run(G.ClaimMission(missionId, Now)));
                    }
                    continue;
                }

                haulerNumber++;
                var head = Add(card, "row");
                Text(head, Strings.F("hud.fleet.hauler", haulerNumber), "h2");
                Text(head, Strings.F("hud.fleet.hauler_level", ship.Level, G.Config.HaulerCapacity(ship.Level) * (1000 + G.Bonus(EffectKind.HaulPermille)) / 1000), "sub");
                var route = G.FindRouteByShip(shipId);
                if (route == null) Text(card, Strings.T("hud.fleet.no_route"), "sub warn");
                else
                {
                    Res res = route.Resource;
                    Text(card, Strings.F("hud.fleet.route", G.LocName(route.FromLoc), G.LocName(route.ToLoc), Strings.T(res == Res.Ore ? "cargo.ore" : "cargo.alloy"), G.TravelSeconds(route.FromLoc, route.ToLoc)), "body");
                    var status = Text(card, "", "sub");
                    Live(status, () =>
                    {
                        var rp = G.Plan.FindRouteByShip(shipId);
                        if (rp == null) return "";
                        return Strings.F("hud.fleet.moving", Format.PerMinute(rp.LastMoved, res), Format.PerMinute(rp.Rate, res), Format.LimitText(rp.Limit));
                    });
                }

                if (_routeShip == shipId) BuildRouteEditor(card, ship);
                else
                {
                    var buttons = Add(card, "row");
                    Btn(buttons, "route-edit-" + haulerNumber, Strings.T(route == null ? "hud.fleet.set_route" : "hud.fleet.change_route"), "btn-primary btn-small btn-flex", () =>
                    {
                        _routeShip = shipId;
                        var existing = G.FindRouteByShip(shipId);
                        var locations = Locations();
                        _routeFrom = existing != null ? existing.FromLoc : (locations.Count > 1 ? locations[1] : 0);
                        _routeTo = existing != null ? existing.ToLoc : 0;
                        _routeRes = existing != null ? existing.Resource : Res.Ore;
                        _app.StructureVersion++;
                    });
                    if (ship.Level < G.Config.HaulerMaxLevel)
                    {
                        long credits = G.Config.HaulerUpgradeCredits(ship.Level + 1), alloy = G.Config.HaulerUpgradeAlloy(ship.Level + 1);
                        var up = Btn(buttons, "hauler-upgrade-" + haulerNumber, Strings.F("hud.fleet.upgrade", Cost(credits, alloy, 0)), "btn-amber btn-small btn-flex", () => _app.Run(G.UpgradeHauler(shipId, Now)));
                        EnableWhen(up, () => HasColony() && CanPay(credits, alloy, 0));
                        PayReason(card, credits, alloy, 0);
                    }
                }
            }

            int scouts = G.CountScouts();
            if (scouts < G.MaxScouts())
            {
                long credits = G.ScoutBuyCredits(), alloy = G.ScoutBuyAlloy();
                var buyScout = Btn(sheet, "scout-buy", Strings.F("hud.fleet.buy_scout", Cost(credits, alloy, 0)), "btn-amber", () => _app.Run(G.BuyScout(Now)));
                EnableWhen(buyScout, () => HasColony() && CanPay(credits, alloy, 0));
                PayReason(sheet, credits, alloy, 0);
            }

            int owned = G.CountHaulers();
            if (owned < G.MaxHaulers())
            {
                long credits = G.Config.HaulerBuyCredits(owned), alloy = G.Config.HaulerBuyAlloy(owned);
                var buy = Btn(sheet, "hauler-buy", Strings.F("hud.fleet.buy_hauler", Cost(credits, alloy, 0)), "btn-amber", () => _app.Run(G.BuyHauler(Now)));
                EnableWhen(buy, () => HasColony() && CanPay(credits, alloy, 0));
                PayReason(sheet, credits, alloy, 0);
            }
            // Before the first outpost a ship has nothing to do, and the credits are needed to found it.
            ReasonLine(sheet, () => HasColony() ? "" : Strings.T("hud.fleet.too_early"));

            BuildVesselBuy(sheet);     // Hud.Anomaly
            BuildDiscoveries(sheet);
        }

        private bool HasColony() { return G.State.Colonies.Count > 0; }

        private void BuildRouteEditor(VisualElement card, Ship ship)
        {
            int shipId = ship.Id;
            var locations = Locations();
            if (locations.Count < 2)
            {
                Text(card, Strings.T("hud.route.needs_colony"), "sub warn");
                Btn(card, "route-cancel", Strings.T("hud.common.close"), "btn-ghost btn-small", () => { _routeShip = -1; _app.StructureVersion++; });
                return;
            }
            if (!G.LocExists(_routeFrom)) _routeFrom = locations[1];
            if (!G.LocExists(_routeTo) || _routeTo == _routeFrom) _routeTo = NextLocation(_routeFrom, _routeFrom);

            var editor = Add(card, "inner");
            Text(editor, Strings.T("hud.route.tap_line"), "sub");
            Btn(editor, "route-from", Strings.F("hud.route.from", G.LocName(_routeFrom)), "btn-ghost btn-small", () => { _routeFrom = NextLocation(_routeFrom, _routeTo); _app.StructureVersion++; });
            Btn(editor, "route-to", Strings.F("hud.route.to", G.LocName(_routeTo)), "btn-ghost btn-small", () => { _routeTo = NextLocation(_routeTo, _routeFrom); _app.StructureVersion++; });
            Btn(editor, "route-res", Strings.F("hud.route.cargo", Strings.T(_routeRes == Res.Ore ? "res.ore" : "res.alloy")), "btn-ghost btn-small", () => { _routeRes = _routeRes == Res.Ore ? Res.Alloy : Res.Ore; _app.StructureVersion++; });
            Text(editor, Strings.F("hud.route.carries", Format.PerMinute(G.RouteRate(ship.Level, _routeRes, _routeFrom, _routeTo), _routeRes), G.TravelSeconds(_routeFrom, _routeTo)), "sub good");

            var buttons = Add(editor, "row");
            Btn(buttons, "route-assign", Strings.T("hud.route.assign"), "btn-primary btn-small btn-flex", () =>
            {
                if (_app.Run(G.AssignRoute(shipId, _routeFrom, _routeTo, _routeRes, Now))) _routeShip = -1;
            });
            if (G.FindRouteByShip(shipId) != null)
                Btn(buttons, "route-clear", Strings.T("hud.route.stop"), "btn-ghost btn-small btn-flex", () => { if (_app.Run(G.ClearRoute(shipId, Now))) _routeShip = -1; });
            Btn(buttons, "route-cancel", Strings.T("hud.common.cancel"), "btn-ghost btn-small btn-flex", () => { _routeShip = -1; _app.StructureVersion++; });
        }

        // ---------- research tab

        private static readonly ResearchBranch[] Branches = { ResearchBranch.Propulsion, ResearchBranch.Industry, ResearchBranch.Development };

        /// <summary>"branch.propulsion", "branch.industry", "branch.development".</summary>
        private static string BranchKey(ResearchBranch branch) { return "branch." + branch.ToString().ToLowerInvariant(); }

        private void BuildResearch(VisualElement sheet)
        {
            Text(sheet, Strings.T("hud.research.title"), "h1");
            var balance = Text(sheet, "", "sub");
            Live(balance, () => Strings.F("hud.research.balance", Format.Amount(G.State.ResearchData, Res.Data)));
            ReasonLine(sheet, () => G.ActiveResearch() != null ? Strings.T("hud.reason.research_busy") : "");

            foreach (var branch in Branches)
            {
                var projects = G.Config.ResearchInBranch(branch);
                if (projects.Count == 0) continue;
                int done = 0;
                foreach (var def in projects) if (G.IsResearched(def.Id)) done++;
                Text(sheet, Strings.F("hud.research.branch", Strings.T(BranchKey(branch) + ".name").ToUpperInvariant(), done, projects.Count), "eyebrow");
                Text(sheet, Strings.T(BranchKey(branch) + ".blurb"), "sub");

                foreach (var def in projects) BuildResearchCard(sheet, def);
            }
        }

        private void BuildResearchCard(VisualElement sheet, ResearchDef def)
        {
            var state = G.FindResearch(def.Id);
            int id = def.Id;
            var card = Add(sheet, "inner");
            var head = Add(card, "row");
            Text(head, Strings.ResearchName(id), "h2");
            if (state.Status == ResearchStatus.Done) Text(head, Strings.T("hud.research.done"), "sub good");
            else Text(head, Strings.F("hud.research.cost", Cost(0, def.CostAlloy, def.CostData), Format.Duration(def.Seconds * 1000L)), "sub");
            Text(card, Strings.ResearchBlurb(id), "sub");

            if (state.Status == ResearchStatus.InProgress)
            {
                var status = Text(card, "", "sub warn");
                Live(status, () => Strings.F("hud.research.in_progress", Format.Duration(state.EndMs - Now)));
                Bar(card, "", () => 1f - Mathf.Clamp01((float)(state.EndMs - Now) / (def.Seconds * 1000f)));
            }
            else if (state.Status == ResearchStatus.NotStarted)
            {
                if (!G.ResearchAvailable(def))
                {
                    var names = new List<string>();
                    foreach (int p in def.Prereqs) if (!G.IsResearched(p)) names.Add(Strings.ResearchName(p));
                    Text(card, Strings.F("hud.research.needs", string.Join(Strings.T("hud.common.and"), names)), "sub warn");
                }
                else
                {
                    var b = Btn(card, "research-" + id, Strings.T("hud.research.start"), "btn-primary btn-small", () => _app.Run(G.StartResearch(id, Now)));
                    EnableWhen(b, () => G.ActiveResearch() == null && CanPay(0, def.CostAlloy, def.CostData));
                    // While a project runs, one line at the top of the tab says why every Start is greyed out.
                    ReasonLine(card, () => G.ActiveResearch() != null ? "" : NeedText(0, def.CostAlloy, def.CostData));
                }
            }
        }

        // ---------- command tab

        private void BuildCommand(VisualElement sheet)
        {
            Text(sheet, Strings.T("hud.command.title"), "h1");
            Text(sheet, Strings.T("hud.command.intro"), "sub");
            HandbookButton(sheet);   // Hud.Help

            BuildEventCard(sheet);   // Hud.Event: this week's event first
            BuildStationCard(sheet);
            BuildEmpireCard(sheet);
            BuildMegaCard(sheet);
            BuildQueueCard(sheet);   // Hud.Queue: the stages waiting behind those under way

            var stock = Add(sheet, "inner");
            StockLine(stock, Strings.T("res.ore"), Res.Ore, "bar-amber");
            var sellOre = Btn(stock, "sell-ore", "", "btn-small btn-amber", () => _app.Run(G.Sell(Res.Ore, -1, Now)));
            _live.Add(() => { sellOre.text = Strings.F("hud.command.sell_ore", Format.Compact(G.State.Station.Ore * G.MarketPrice(Res.Ore), Units.Credits)); sellOre.SetEnabled(G.State.Station.Ore > 0); });
            ReserveButton(stock, "auto-ore-reserve", Res.Ore);

            var alloy = Add(sheet, "inner");
            StockLine(alloy, Strings.T("res.alloy"), Res.Alloy, "bar-steel");
            var sellAlloy = Btn(alloy, "sell-alloy", "", "btn-small btn-amber", () => _app.Run(G.Sell(Res.Alloy, -1, Now)));
            _live.Add(() => { sellAlloy.text = Strings.F("hud.command.sell_alloy", Format.Compact(G.State.Station.Alloy * G.MarketPrice(Res.Alloy), Units.Credits)); sellAlloy.SetEnabled(G.State.Station.Alloy > 0); });
            ReserveButton(alloy, "auto-alloy-reserve", Res.Alloy);
            Text(alloy, Strings.T("hud.command.reserve_note"), "sub");

            var info = Add(sheet, "inner");
            Text(info, Strings.T("hud.command.away"), "h2");
            Text(info, Strings.F("hud.command.away_text", G.AccrualCapTicks() / 3600), "sub");
            Text(info, Strings.F("hud.command.relief", G.Config.ReliefFloorCredits), "sub");
            StatRow(info, Strings.T("hud.command.market"), Strings.F("hud.command.market_value", Format.Compact(G.MarketPrice(Res.Ore) * Units.Ore, Units.Credits), Format.Compact(G.MarketPrice(Res.Alloy) * Units.Alloy, Units.Credits)));

            {
                var systems = Add(sheet, "inner");
                Text(systems, Strings.T("hud.command.systems"), "h2");
                Btn(systems, "cmd-galaxy", Strings.T("hud.map.galaxy"), "btn-small btn-primary", () => _app.OpenGalaxy());
                foreach (var s in G.State.Systems)
                {
                    int index = s.Index;
                    Btn(systems, "cmd-system-" + index, Strings.F("hud.command.view_system", G.SystemName(index)), "btn-small " + (index == _app.ViewSystem ? "btn-on" : "btn-ghost"), () => { _app.SwitchSystem(index); _app.SetTab(Tab.Map); });
                }
            }

            BuildSettings(sheet);

            var about = Add(sheet, "inner");
            Text(about, Strings.T("hud.about.title"), "h2");
            Text(about, Strings.F("hud.about.text", Application.version), "sub");
            // How long this start took, step by step: the figures to tune the loading bar from a phone.
            if (_app.StartupTotalMs > 0f)
                Text(about, Strings.F("hud.about.startup", _app.StartupSummary(), (_app.StartupWallMs / 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)), "sub");
            if (_confirmReset)
            {
                Btn(about, "reset-confirm", Strings.T("hud.about.reset_confirm"), "btn-ghost warn", () => { _confirmReset = false; _app.StartNewGame(); });
                Btn(about, "reset-cancel", Strings.T("hud.about.keep"), "btn-small btn-primary", () => { _confirmReset = false; _app.StructureVersion++; });
            }
            else Btn(about, "reset", Strings.T("hud.about.reset"), "btn-ghost btn-small", () => { _confirmReset = true; _app.StructureVersion++; });

            // Developer tools, shown only in the Editor: deliberately left out of the string table.
            if (_app.DebugTools)
            {
                var debug = Add(sheet, "inner");
                Text(debug, "Editor tools", "h2");
                Btn(debug, "debug-1h", "Pretend I was away for 1 hour", "btn-ghost btn-small", () => _app.DebugSkipAway(3600_000));
                Btn(debug, "debug-8h", "Pretend I was away for 8 hours", "btn-ghost btn-small", () => _app.DebugSkipAway(8 * 3600_000L));
            }
        }

        /// <summary>
        /// Station upgrade card at the top of the Command tab: the level, what it gives now, what the
        /// next level adds (from the rules accessors), its price and time, and progress while upgrading.
        /// </summary>
        private void BuildStationCard(VisualElement sheet)
        {
            int level = G.StationLevel(), max = G.Config.StationMaxLevel;
            var card = Add(sheet, "inner");
            card.name = "station-card";
            var head = Add(card, "row");
            var title = Add(head, "row-left grow");
            Text(title, Strings.T("hud.station.title"), "h2");
            Text(title, Strings.F("hud.station.level", level, max), "chip");
            Text(card, Strings.F("hud.station.now", StationSummary(level)), "sub");

            if (level >= max)
            {
                Text(card, Strings.T("hud.station.full"), "sub good");
                return;
            }

            int target = level + 1;
            if (G.StationUpgrading())
            {
                long total = G.StationUpgradeMs(target);
                var status = Text(card, "", "sub warn");
                Live(status, () => Strings.F("hud.common.upgrading", target, Format.Duration(G.State.StationUpgradeEndMs - Now)));
                Bar(card, "bar-amber", () => 1f - Mathf.Clamp01((float)(G.State.StationUpgradeEndMs - Now) / Mathf.Max(1, total)));
            }

            Text(card, Strings.F(G.StationUpgrading() ? "hud.station.will_give" : "hud.station.gives", target), "body");
            foreach (string line in StationGains(level, target)) Text(card, line, "sub good");

            long credits = G.Config.StationUpgradeCredits(target), alloy = G.Config.StationUpgradeAlloy(target);
            string label = G.StationUpgrading() ? Strings.T("hud.station.under_way")
                : Strings.F("hud.station.upgrade", target, Cost(credits, alloy, 0), Format.Duration(G.StationUpgradeMs(target)));
            var up = Btn(card, "act-station-upgrade", label, "btn-amber", () => _app.Run(G.UpgradeStation(Now)));
            EnableWhen(up, () => !G.StationUpgrading() && CanPay(credits, alloy, 0));
            ReasonLine(card, () => G.StationUpgrading() ? "" : NeedText(credits, alloy, 0));
        }

        /// <summary>One line on what the station does at a level.</summary>
        private string StationSummary(int level)
        {
            return Strings.F(level > 1 ? "hud.station.summary_upgraded" : "hud.station.summary",
                Format.Amount(G.StationCap(Res.Ore, level), Res.Ore), Format.Amount(G.StationCap(Res.Alloy, level), Res.Alloy), G.MaxHaulers(),
                Format.Percent(G.StationRouteCutPermille(level)), Format.Percent(G.MarketBonusPermille(level)));
        }

        /// <summary>What going from one station level to the next adds, in plain words with numbers.</summary>
        private List<string> StationGains(int level, int target)
        {
            var lines = new List<string>();
            lines.Add(Strings.F("hud.station.gain_storage", Format.Amount(G.StationCap(Res.Ore, target), Res.Ore), Format.Amount(G.StationCap(Res.Ore, level), Res.Ore),
                                Format.Amount(G.StationCap(Res.Alloy, target), Res.Alloy), Format.Amount(G.StationCap(Res.Alloy, level), Res.Alloy)));
            lines.Add(Strings.F("hud.station.gain_docking", Format.Percent(G.StationRouteCutPermille(target)), Format.Percent(G.StationRouteCutPermille(level))));
            // Alloy is priced in whole internal units, so its price only moves every few levels.
            long alloyNow = G.MarketPriceAt(Res.Alloy, level) * Units.Alloy, alloyNext = G.MarketPriceAt(Res.Alloy, target) * Units.Alloy;
            lines.Add(Strings.F(alloyNext != alloyNow ? "hud.station.gain_market_alloy" : "hud.station.gain_market",
                                Format.Percent(G.MarketBonusPermille(target)), Format.Percent(G.MarketBonusPermille(level)),
                                Format.Compact(alloyNext, Units.Credits), Format.Compact(alloyNow, Units.Credits)));
            int bays = G.StationHaulerSlots(target) - G.StationHaulerSlots(level);
            if (bays > 0) lines.Add(Strings.F("hud.station.gain_bay", G.MaxHaulers() + bays, G.MaxHaulers()));
            else
            {
                int nextBay = level + 1;
                while (nextBay <= G.Config.StationMaxLevel && G.StationHaulerSlots(nextBay) == G.StationHaulerSlots(level)) nextBay++;
                if (nextBay <= G.Config.StationMaxLevel) lines.Add(Strings.F("hud.station.next_bay", nextBay));
            }
            return lines;
        }

        /// <summary>
        /// Device settings card (sound, motion, graphics, guidance, text size, contrast, markers). Pressing a setting updates the card in place
        /// instead of rebuilding the sheet, so the scroll position stays where it is.
        /// </summary>
        private void BuildSettings(VisualElement sheet)
        {
            var card = Add(sheet, "inner");
            card.name = "settings-card";
            Text(card, Strings.T("hud.settings.title"), "h2");
            Text(card, Strings.T("hud.settings.text"), "sub");

            Action refresh = null;
            // The press that turns sound on was silent (Tap plays before the handler), so tap again after it.
            var sound = Btn(card, "set-sound", "", "btn-small", () => { Settings.Sound = !Settings.Sound; AudioDirector.Fx(Sfx.Tap); refresh(); });
            Label fxText, ambText;
            Button fxDown, fxUp, ambDown, ambUp;
            VolumeRow(card, "set-fx", out fxText, out fxDown, out fxUp,
                () => { Settings.EffectsVolume -= Settings.VolumeStep; refresh(); },
                () => { Settings.EffectsVolume += Settings.VolumeStep; refresh(); });
            VolumeRow(card, "set-amb", out ambText, out ambDown, out ambUp,
                () => { Settings.AmbienceVolume -= Settings.VolumeStep; refresh(); },
                () => { Settings.AmbienceVolume += Settings.VolumeStep; refresh(); });
            var motion = Btn(card, "set-motion", "", "btn-small", () => { Settings.ReducedMotion = !Settings.ReducedMotion; refresh(); });
            var quality = Btn(card, "set-quality", "", "btn-small", () =>
            {
                Settings.Quality = Settings.Quality == GraphicsQuality.High ? GraphicsQuality.Low : GraphicsQuality.High;
                refresh();
            });
            var qualityNote = Text(card, "", "sub");
            GuidanceToggle(card);
            Btn(card, "intro-replay", Strings.T("hud.settings.replay_intro"), "btn-small btn-ghost", ReplayIntro);   // Hud.Story
            AccessibilityButtons(card);

            refresh = () =>
            {
                SetToggle(sound, Strings.F("hud.settings.sound", OnOff(Settings.Sound)), Settings.Sound);
                fxText.text = Strings.F("hud.settings.effects", Settings.EffectsVolume);
                ambText.text = Strings.F("hud.settings.ambience", Settings.AmbienceVolume);
                fxDown.SetEnabled(Settings.EffectsVolume > 0);
                fxUp.SetEnabled(Settings.EffectsVolume < 100);
                ambDown.SetEnabled(Settings.AmbienceVolume > 0);
                ambUp.SetEnabled(Settings.AmbienceVolume < 100);
                SetToggle(motion, Strings.F("hud.settings.motion", OnOff(Settings.ReducedMotion)), Settings.ReducedMotion);
                bool high = Settings.Quality == GraphicsQuality.High;
                SetToggle(quality, Strings.F("hud.settings.quality", Strings.T(high ? "hud.settings.high" : "hud.settings.low")), high);
                qualityNote.text = Strings.T(high ? "hud.settings.high_note" : "hud.settings.low_note");
            };
            refresh();
        }

        private void VolumeRow(VisualElement card, string name, out Label text, out Button down, out Button up, Action onDown, Action onUp)
        {
            var row = Add(card, "row");
            text = Text(row, "", "body grow");
            down = Btn(row, name + "-down", "-", "btn-small btn-ghost btn-inline", onDown);
            up = Btn(row, name + "-up", "+", "btn-small btn-ghost btn-inline", onUp);
            // Square-ish touch targets of at least 88 px (about 44 pt) each way.
            down.style.minWidth = 88;
            up.style.minWidth = 88;
        }

        /// <summary>"ON" or "OFF" for a toggle caption.</summary>
        private static string OnOff(bool on) { return Strings.T(on ? "hud.common.on" : "hud.common.off"); }

        private static void SetToggle(Button b, string text, bool on)
        {
            b.text = text;
            b.EnableInClassList("btn-on", on);
            b.EnableInClassList("btn-ghost", !on);
        }

        private void StockLine(VisualElement parent, string name, Res res, string barClass)
        {
            var row = Add(parent, "row");
            Text(row, name, "h2");
            var text = Text(row, "", "sub");
            Live(text, () => Strings.F("hud.common.of_cap", Format.Amount(G.State.Station.Get(res), res), Format.Amount(G.LocCap(0, res), res)));
            Bar(parent, barClass, () => Ratio(G.State.Station.Get(res), G.LocCap(0, res)));
        }

        // ------------------------------------------------------------------ overlay slot

        /// <summary>
        /// The one overlay slot. When several want it: the introduction, then the welcome-back
        /// summary, then a story card, then the Handbook, then the credits (Hud.Story, Hud.Help, Hud.Credits).
        /// </summary>
        private void BuildModal()
        {
            _modalHost.Clear();
            _modalHost.pickingMode = OverlayOpen ? PickingMode.Position : PickingMode.Ignore;
            if (_introPage >= 0) BuildIntro();
            else if (_app.OfflineReport != null) BuildAway(_app.OfflineReport);
            else if (_storyCard >= 0) BuildStoryCard(_storyCard);
            else if (_helpOpen) BuildHelp();
            else if (_creditsOpen) BuildCredits();   // Hud.Credits
        }

        private void BuildAway(SettleReport report)
        {
            var bg = Add(_modalHost, "modal-bg");
            PadSafe(bg, 0f);
            var modal = Add(bg, "modal");
            Text(modal, Strings.T("hud.away.eyebrow"), "eyebrow");
            Text(modal, Strings.F("hud.away.title", Format.Duration(report.ElapsedMs)), "h1");
            Text(modal, Strings.T("hud.away.text"), "sub");

            var stats = Add(modal, "inner");
            StatRow(stats, Strings.T("hud.away.credits"), Strings.F("hud.common.plus", Format.Amount(report.CreditsEarned, Res.Credits)), "gold");
            StatRow(stats, Strings.T("hud.away.ore"), Strings.F("hud.common.plus", Format.Amount(report.OreExtracted, Res.Ore)));
            StatRow(stats, Strings.T("hud.away.alloy"), Strings.F("hud.common.plus", Format.Amount(report.AlloyProduced, Res.Alloy)));
            StatRow(stats, Strings.T("hud.away.data"), Strings.F("hud.common.plus", Format.Amount(report.DataProduced, Res.Data)));

            if (report.Completed.Count > 0)
            {
                var done = Add(modal, "inner");
                Text(done, Strings.T("hud.away.finished"), "h2");
                int shown = 0;
                foreach (string line in report.Completed)
                {
                    if (shown++ == 5) { Text(done, Strings.F("hud.away.more", report.Completed.Count - 5), "sub"); break; }
                    Text(done, line, "sub good");
                }
            }
            if (report.CapReached)
                Text(modal, Strings.F("hud.away.cap", Format.Duration(report.ProductionTicks * Units.TickMs)), "sub warn");
            // Once, on the first return where production did not pause (story beat 10).
            bool awayLine = StoryAuto && Story.AwayLineDue(G, report);
            if (awayLine) Text(modal, Strings.T("story.away"), "sub good");

            Btn(modal, "offline-ok", Strings.T("hud.away.continue"), "btn-primary", () =>
            {
                if (awayLine) G.MarkStory(Story.Away);
                _app.OfflineReport = null;
                _overlayClosedAt = Time.unscaledTime;
                _app.StructureVersion++;
            });
        }

        // ------------------------------------------------------------------ world labels

        private void UpdateLabels()
        {
            foreach (var kv in _labels) kv.Value.Used = false;
            var cam = _app.Cam;
            if (_root.panel != null)
            {
                foreach (var wl in _app.World.Labels)
                {
                    Vector3 vp = cam.WorldToViewportPoint(wl.World);
                    if (vp.z <= 0f) continue;
                    LabelView view;
                    if (!_labels.TryGetValue(wl.Id, out view))
                    {
                        view = new LabelView { Root = Add(_labelLayer, "wl") };
                        view.Root.pickingMode = PickingMode.Ignore;
                        view.Title = Text(view.Root, "", "wl-title");
                        view.Sub = Text(view.Root, "", "wl-sub");
                        _labels[wl.Id] = view;
                    }
                    view.Used = true;
                    Vector2 p = RuntimePanelUtils.CameraTransformWorldToPanel(_root.panel, wl.World, cam);
                    view.Root.style.left = p.x;
                    view.Root.style.top = p.y - wl.Lift;
                    string sub = wl.Sub ?? "";
                    int tone = wl.Tone;
                    GuideLabel(wl.Id, ref sub, ref tone);
                    ShowLabel(view, wl.Title ?? "", sub, tone);   // texts, status mark and tone colour
                }
            }
            foreach (var kv in _labels)
            {
                var show = kv.Value.Used ? DisplayStyle.Flex : DisplayStyle.None;
                if (kv.Value.Root.style.display != show) kv.Value.Root.style.display = show;
            }
        }

        private static void SetTone(Label label, int tone)
        {
            label.EnableInClassList("wl-action", tone == 1);
            label.EnableInClassList("wl-good", tone == 2);
            label.EnableInClassList("wl-muted", tone == 3);
        }

        // ------------------------------------------------------------------ world input

        private Vector2 PanelToScreen(Vector2 panel)
        {
            float w = _root.resolvedStyle.width, h = _root.resolvedStyle.height;
            if (w <= 0 || h <= 0) return panel;
            return new Vector2(panel.x * Screen.width / w, Screen.height - panel.y * Screen.height / h);
        }

        private float PanelScale()
        {
            float w = _root.resolvedStyle.width;
            return w <= 0 ? 1f : Screen.width / w;
        }

        private void OnPointerDown(PointerDownEvent e)
        {
            _worldInput.CapturePointer(e.pointerId);
            _pointers[e.pointerId] = e.position;
            if (_pointers.Count == 1)
            {
                _downPos = e.position;
                _downTime = Time.unscaledTime;
                _travel = 0f;
            }
            else if (_pointers.Count == 2) BeginPinch();
        }

        private void BeginPinch()
        {
            Vector2 a = default(Vector2), b = default(Vector2);
            int i = 0;
            foreach (var kv in _pointers) { if (i == 0) a = kv.Value; else if (i == 1) b = kv.Value; i++; }
            _pinchDistance = Vector2.Distance(a, b);
            _pinchCenter = (a + b) * 0.5f;
            _travel = 999f;   // a two-finger gesture is never a tap
        }

        private void OnPointerMove(PointerMoveEvent e)
        {
            Vector2 previous;
            if (!_pointers.TryGetValue(e.pointerId, out previous)) return;
            Vector2 current = e.position;
            _pointers[e.pointerId] = current;
            float scale = PanelScale();

            if (_pointers.Count == 1)
            {
                Vector2 delta = (current - previous) * scale;
                _travel += delta.magnitude;
                bool panButton = (e.pressedButtons & 2) != 0 || (e.pressedButtons & 4) != 0;
                if (panButton) _app.Rig.Pan(new Vector2(delta.x, -delta.y));
                else _app.Rig.Orbit(new Vector2(delta.x, delta.y));
            }
            else if (_pointers.Count == 2)
            {
                Vector2 a = default(Vector2), b = default(Vector2);
                int i = 0;
                foreach (var kv in _pointers) { if (i == 0) a = kv.Value; else if (i == 1) b = kv.Value; i++; }
                float distance = Vector2.Distance(a, b);
                Vector2 center = (a + b) * 0.5f;
                if (_pinchDistance > 1f && distance > 1f) _app.Rig.Zoom(_pinchDistance / distance);
                Vector2 pan = (center - _pinchCenter) * scale;
                _app.Rig.Pan(new Vector2(pan.x, -pan.y));
                _pinchDistance = distance;
                _pinchCenter = center;
            }
        }

        private void OnPointerUp(PointerUpEvent e)
        {
            bool tracked = _pointers.Remove(e.pointerId);
            if (_worldInput.HasPointerCapture(e.pointerId)) _worldInput.ReleasePointer(e.pointerId);
            if (!tracked) return;
            if (_pointers.Count == 0 && _travel < 14f && Time.unscaledTime - _downTime < 0.5f)
                _app.World.HandleTap(PanelToScreen(e.position));
        }

        private void OnPointerCancel(PointerCancelEvent e)
        {
            _pointers.Remove(e.pointerId);
            if (_worldInput.HasPointerCapture(e.pointerId)) _worldInput.ReleasePointer(e.pointerId);
        }

        private void OnWheel(WheelEvent e)
        {
            _app.Rig.Zoom(e.delta.y > 0 ? 1.12f : 0.89f);
            e.StopPropagation();
        }
    }
}
