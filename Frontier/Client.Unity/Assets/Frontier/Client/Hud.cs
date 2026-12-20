using System;
using System.Collections.Generic;
using Frontier.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Frontier.Client
{
    /// <summary>
    /// Portrait HUD built in code with UI Toolkit. Panels are rebuilt only when the structure
    /// changes (a command, a finished job, a new selection); numbers and progress bars are kept
    /// current every frame by small updater callbacks, so buttons never vanish mid-press.
    /// Text is English only in this slice; Arabic and mirrored layout are milestone M7.
    /// </summary>
    public sealed partial class Hud : MonoBehaviour
    {
        private sealed class LabelView
        {
            public VisualElement Root;
            public Label Title, Sub;
            public bool Used;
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

            _sheetHost = Add(_root, null);
            _sheetHost.pickingMode = PickingMode.Ignore;
            // The limit lives on the host (a child of the full-height root) so the percentage resolves.
            _sheetHost.style.maxHeight = Length.Percent(52);
            _sheetHost.style.flexShrink = 0;
            _tabbar = Add(_root, "tabbar");

            _modalHost = Add(_root, "fill");
            _modalHost.pickingMode = PickingMode.Ignore;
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
            if (credits > 0) parts.Add(Format.Compact(credits, 1) + " cr");
            if (alloy > 0) parts.Add(alloy + " alloy");
            if (data > 0) parts.Add(data + " data");
            return parts.Count == 0 ? "free" : string.Join(" + ", parts);
        }

        private bool CanPay(long credits, long alloy, long data)
        {
            return G.State.Credits >= credits * Units.Credits && G.State.Station.Alloy >= alloy * Units.Alloy && G.State.ResearchData >= data * Units.Data;
        }

        // ------------------------------------------------------------------ static parts

        private void BuildResourceBar(VisualElement top)
        {
            var bar = Add(top, "resbar");
            Resource(bar, "Credits", new Color(1f, 0.84f, 0.42f), () => Format.Amount(G.State.Credits, Res.Credits));
            Resource(bar, "Ore", new Color(0.96f, 0.65f, 0.14f), () => Format.Amount(G.State.Station.Ore, Res.Ore));
            Resource(bar, "Alloy", new Color(0.55f, 0.75f, 1f), () => Format.Amount(G.State.Station.Alloy, Res.Alloy));
            Resource(bar, "Data", new Color(0.21f, 0.82f, 0.78f), () => Format.Amount(G.State.ResearchData, Res.Data));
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

        /// <summary>
        /// Insets the HUD by the device safe area (notch, rounded corners, gesture bar). The
        /// full-screen layers are absolutely positioned, so the 3D view still fills the screen.
        /// </summary>
        private void ApplySafeArea()
        {
            Rect safe = Screen.safeArea;
            var screen = new Vector2(Screen.width, Screen.height);
            if (safe == _appliedSafeArea && screen == _appliedScreen) return;
            float panelWidth = _root.resolvedStyle.width;
            if (float.IsNaN(panelWidth) || panelWidth <= 0 || screen.x <= 0) return;
            _appliedSafeArea = safe;
            _appliedScreen = screen;
            float k = panelWidth / screen.x;   // screen pixels to panel units
            _root.style.paddingLeft = Mathf.Max(0, safe.xMin) * k;
            _root.style.paddingRight = Mathf.Max(0, screen.x - safe.xMax) * k;
            _root.style.paddingTop = Mathf.Max(0, screen.y - safe.yMax) * k;
            _root.style.paddingBottom = Mathf.Max(0, safe.yMin) * k;
        }

        private void Update()
        {
            if (_app == null || _root == null) return;
            ApplySafeArea();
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
            foreach (string message in _pendingToasts)
            {
                var t = new ToastView { Root = Add(_toastHost, "toast"), Until = Time.unscaledTime + 3.2f };
                t.Root.pickingMode = PickingMode.Ignore;
                Text(t.Root, message, null);
                _toasts.Add(t);
                if (_toasts.Count > 3)
                {
                    _toasts[0].Root.RemoveFromHierarchy();
                    _toasts.RemoveAt(0);
                }
            }
            _pendingToasts.Clear();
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
                Text(card, "ALL CONTRACTS COMPLETE", "eyebrow");
                Text(card, "Every contract is fulfilled. Keep expanding your colonies; new contracts arrive with future updates.", "sub");
                return;
            }
            var head = Add(card, "row");
            Text(head, contract.IsCommission
                ? "COMMISSION " + (contract.Index - G.Config.Contracts.Count + 1)
                : "CONTRACT " + (contract.Index + 1) + " OF " + G.Config.Contracts.Count, "eyebrow");
            Text(head, "Reward " + Cost(contract.RewardCredits, 0, contract.RewardData), "sub gold");
            Text(card, contract.Title, "h2");
            Text(card, contract.Goal, "sub");

            var row = Add(card, "row");
            var barHost = Add(row, "grow");
            Bar(barHost, "bar-gold", () => { var p = contract.Progress(G); return p[1] <= 0 ? 1f : (float)Math.Min(p[0], p[1]) / p[1]; });
            var count = Text(row, "", "sub");
            count.style.marginLeft = 14;
            Live(count, () => { var p = contract.Progress(G); return Math.Min(p[0], p[1]) + " / " + p[1]; });

            var claim = Btn(card, "contract-claim", "Claim reward", "btn-gold", () => _app.Run(G.ClaimContract(Now), Sfx.Reward));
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
            TabButton(Tab.Map, "Map");
            TabButton(Tab.Colonies, "Colonies");
            TabButton(Tab.Fleet, "Fleet");
            TabButton(Tab.Research, "Research");
            TabButton(Tab.Command, "Command");
        }

        private void TabButton(Tab tab, string text)
        {
            var b = new Button(() => { AudioDirector.Fx(Sfx.Tap); _app.SetTab(tab); }) { text = text, name = "tab-" + text.ToLowerInvariant() };
            b.AddToClassList("tab");
            if (_app.Tab == tab) b.AddToClassList("tab-on");
            _tabbar.Add(b);
        }

        // ------------------------------------------------------------------ sheets

        private void BuildSheet()
        {
            _sheetHost.Clear();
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
            return scroll.contentContainer;
        }

        private void BuildMapHint()
        {
            var host = Add(_sheetHost, null);
            host.pickingMode = PickingMode.Ignore;
            host.style.alignItems = Align.Center;
            var system = G.GetSystem(_app.ViewSystem);
            var hint = Text(host, G.SystemName(_app.ViewSystem) + " system  -  tap a world to inspect it", "hint");
            hint.pickingMode = PickingMode.Ignore;
            var galaxy = Btn(host, "act-galaxy", "Galaxy map", "btn-small btn-ghost", () => _app.OpenGalaxy());
            galaxy.style.marginBottom = 14;
        }

        // ---------- galaxy map

        private void BuildGalaxyHint()
        {
            var host = Add(_sheetHost, null);
            host.pickingMode = PickingMode.Ignore;
            host.style.alignItems = Align.Center;
            int open = G.State.Systems.Count, sectors = G.Galaxy.SectorCount;
            string across = sectors > 1 ? " across " + sectors + " sectors" : "";
            var hint = Text(host, "Galaxy map  -  " + open + (open == 1 ? " system open" : " systems open") + across + ". Tap a star.", "hint");
            hint.pickingMode = PickingMode.Ignore;
            var back = Btn(host, "act-galaxy-back", "Back to " + G.SystemName(_app.ViewSystem), "btn-small btn-ghost", () => _app.CloseGalaxy());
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
            Text(title, state == StarState.Uncharted ? "Uncharted star" : node.Name, "h1");
            Text(title, index == 0 ? "Home" : state == StarState.Open ? "Open" : state == StarState.Charted ? "Charted" : "Unknown", "chip");
            Btn(head, "act-galaxy-close", "Back", "btn-ghost btn-small btn-inline", () => _app.CloseGalaxy());

            if (state == StarState.Uncharted)
            {
                Text(sheet, "No jump lane from an open system reaches this star yet. Open one of its neighbours first.", "sub");
                return;
            }

            var system = G.GetSystem(index);
            string where = map.SectorCount > 1 ? " in Sector " + (map.SectorOf(index) + 1) : "";
            Text(sheet, WorldView.StarKindName(node.StarKind) + " with " + system.Layout.Bodies.Count + " worlds" + where + ".", "sub");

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
                StatRow(stats, "Worlds surveyed", surveyed + " of " + system.Layout.Bodies.Count);
                StatRow(stats, "Colonies", colonies.ToString());
                Btn(sheet, "act-open-system", "Open " + node.Name, "btn-primary", () => _app.OpenSystem(index));
                return;
            }

            var mission = G.FindMissionForSystem(index);
            if (mission != null && mission.State == MissionState.Traveling)
            {
                var status = Text(sheet, "", "sub");
                Live(status, () => "Scout jumping. Arrives in " + Format.Duration(mission.EndMs - Now));
                Bar(sheet, "", () => Mathf.InverseLerp(mission.StartMs, mission.EndMs, Now));
                return;
            }
            if (mission != null)
            {
                Text(sheet, "The scout has charted a safe approach. Collect its findings to open the system.", "sub");
                int missionId = mission.Id;
                Btn(sheet, "act-claim-jump", "Open " + node.Name, "btn-gold", () => _app.Run(G.ClaimMission(missionId, Now)));
                return;
            }
            if (!G.IsResearched(GameConfig.ResearchJumpDrive))
            {
                Text(sheet, "Scouts need the Jump Drive to travel between stars.", "sub warn");
                Btn(sheet, "act-goto-research", "Open research", "btn-ghost btn-small", () => _app.SetTab(Tab.Research));
                return;
            }

            bool gate = G.IsGateJump(index);
            int sectorNumber = map.SectorOf(index) + 1;
            if (gate && !G.HasSectorGates())
            {
                Text(sheet, "This star lies across a sector gate. Scouts need the Sector Gate research to cross into Sector " + sectorNumber + ".", "sub warn");
                Btn(sheet, "act-goto-research", "Open research", "btn-ghost btn-small", () => _app.SetTab(Tab.Research));
                return;
            }

            long credits = G.JumpCostCredits(index), alloy = G.JumpCostAlloy(index);
            if (gate)
                Text(sheet, "A gate jump crosses into Sector " + sectorNumber + " and opens this system. It costs " + G.Config.GateCostMultiplier
                    + " times a normal jump and takes " + Format.Duration(G.Config.GateExtraSeconds * 1000L) + " longer.", "sub");
            else
                Text(sheet, "A jump expedition opens this system so your scouts can survey its worlds. It also brings back research data.", "sub");
            var jump = Btn(sheet, "act-jump", (gate ? "Jump through the gate  -  " : "Send jump expedition  -  ") + Cost(credits, alloy, 0) + "  -  " + Format.Duration(G.JumpSeconds(index) * 1000L), "btn-primary",
                () => _app.Run(G.StartJump(index, Now), Sfx.Launch));
            var reason = Text(sheet, "", "sub warn");
            _live.Add(() =>
            {
                Err why;
                bool allowed = G.CanJumpTo(index, out why);
                bool ok = allowed && CanPay(credits, alloy, 0);
                if (jump.enabledSelf != ok) jump.SetEnabled(ok);
                string text = !allowed ? (why == Err.Busy ? "All your scouts are busy." : Format.ErrorText(why))
                    : !CanPay(credits, alloy, 0) ? "Not enough credits or alloy yet." : "";
                if (reason.text != text) reason.text = text;
            });
        }

        // ---------- world drawer

        private static string TypeBlurb(BodyType t)
        {
            switch (t)
            {
                case BodyType.Rocky: return "Rich, easy ore. Weak sunlight means more generators.";
                case BodyType.Desert: return "Blazing sun makes power cheap. Thin ore deposits.";
                case BodyType.Frozen: return "Cold and dim, but its ice cores boost laboratories by 50%.";
                case BodyType.Ocean: return "Gentle and roomy: five building sites and a 20% lab bonus. Little ore.";
                case BodyType.Volcanic: return "The richest ore and 30% faster smelting, but everything draws 30% more power.";
                case BodyType.GasGiant: return "No surface to build on. Orbital platforms arrive in a later update.";
                default: return "Nothing is known about this world yet.";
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
            Text(head, body.Surveyed ? WorldView.TypeName(body.Type) : "Unsurveyed", "chip");

            if (!body.Surveyed)
            {
                if (mission == null)
                {
                    Text(sheet, "Nothing is known about this world yet. A scout survey reveals its deposits, sunlight and building sites, and brings back research data.", "sub");
                    var send = Btn(sheet, "act-survey", "Send scout  -  " + G.SurveySeconds(bodyId) + "s", "btn-primary", () => _app.Run(G.StartSurvey(bodyId, Now), Sfx.Launch));
                    EnableWhen(send, () => G.IdleScout() != null);
                    var busy = Text(sheet, "", "sub warn");
                    Live(busy, () => G.IdleScout() == null ? "All your scouts are busy." : "");
                }
                else if (mission.State == MissionState.Traveling)
                {
                    var status = Text(sheet, "", "sub");
                    Live(status, () => "Scout en route. Arrives in " + Format.Duration(mission.EndMs - Now));
                    Bar(sheet, "", () => Mathf.InverseLerp(mission.StartMs, mission.EndMs, Now));
                }
                else
                {
                    Text(sheet, "The scout is in orbit and has finished scanning.", "sub");
                    Btn(sheet, "act-claim-survey", "Collect survey results", "btn-gold", () => _app.Run(G.ClaimMission(mission.Id, Now)));
                }
                return;
            }

            Text(sheet, TypeBlurb(body.Type), "sub");
            if (body.Colonizable)
            {
                var stats = Add(sheet, "inner");
                StatRow(stats, "Ore richness", Format.Percent(body.OreRichness), body.OreRichness >= 1200 ? "good" : body.OreRichness < 800 ? "warn" : null);
                StatRow(stats, "Sunlight", Format.Percent(body.Solar), body.Solar >= 1200 ? "good" : body.Solar < 800 ? "warn" : null);
                StatRow(stats, "Building sites", body.Slots.ToString());
            }

            if (colony != null)
            {
                Btn(sheet, "act-view-colony", "View " + WorldView.TierName(colony.Tier).ToLowerInvariant(), "btn-primary", () => _app.FocusBody(bodyId));
            }
            else if (body.Colonizable)
            {
                long credits = G.Config.OutpostCostCredits(G.State.Colonies.Count), alloy = G.Config.OutpostCostAlloy(G.State.Colonies.Count);
                if (G.State.Colonies.Count >= G.MaxColonies())
                    Text(sheet, "You already run the maximum of " + G.MaxColonies() + " colonies.", "sub warn");
                else
                {
                    var b = Btn(sheet, "act-outpost", "Establish outpost  -  " + Cost(credits, alloy, 0), "btn-amber", () => _app.Run(G.EstablishOutpost(bodyId, Now)));
                    EnableWhen(b, () => CanPay(credits, alloy, 0));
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
                case FacilityType.Generator: return Format.Compact(output * body.Solar / 1000, 1000) + " power";
                case FacilityType.Extractor: return Format.PerMinute(output * body.OreRichness / 1000, Res.Ore) + " ore";
                case FacilityType.Refinery: return Format.PerMinute(output * body.RefineBonus / 1000 * G.Config.RefineRatio, Res.Alloy) + " alloy";
                case FacilityType.Laboratory: return Format.PerMinute(output * body.LabBonus / 1000, Res.Data) + " data";
                default: return "+" + (G.Config.DepotOrePerLevel * level) + " ore, +" + (G.Config.DepotAlloyPerLevel * level) + " alloy storage";
            }
        }

        private string PowerNeed(FacilityType type, int level, BodyState body)
        {
            long p = G.Config.Power(G.Config.Facilities[type], level) * body.PowerUpkeep / 1000;
            return p == 0 ? "no power needed" : "uses " + Format.Compact(p, 1000) + " power";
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
            Btn(head, "act-back", "System view", "btn-ghost btn-small btn-inline", () => _app.BackToSystem());

            if (_app.SelectedSlot >= 0) { BuildSlot(sheet, colony, body, _app.SelectedSlot); return; }

            Text(sheet, WorldView.TypeName(body.Type) + ". Tap a site on the planet to build or upgrade.", "sub");

            // Power
            var power = Add(sheet, "inner");
            var powerRow = Add(power, "row");
            Text(powerRow, "Power", "h2");
            var powerText = Text(powerRow, "", "sub");
            Live(powerText, () =>
            {
                var p = G.Plan.FindColony(colonyId);
                if (p == null) return "";
                string t = Format.Compact(p.PowerSupply, 1000) + " made / " + Format.Compact(p.PowerDemand, 1000) + " needed";
                return p.PowerPermille < 1000 ? t + "  -  machines at " + Format.Percent(p.PowerPermille) : t;
            });
            Bar(power, "bar-gold", () => { var p = G.Plan.FindColony(colonyId); return p == null || p.PowerDemand == 0 ? 1f : Mathf.Min(1f, (float)p.PowerSupply / p.PowerDemand); });

            // Production and storage, with the current bottleneck in plain words.
            var prod = Add(sheet, "inner");
            var oreRow = Add(prod, "row");
            Text(oreRow, "Ore", "h2");
            var oreText = Text(oreRow, "", "sub");
            Live(oreText, () => Format.Amount(colony.Inv.Ore, Res.Ore) + " / " + Format.Amount(G.LocCap(colonyId, Res.Ore), Res.Ore));
            Bar(prod, "bar-amber", () => Ratio(colony.Inv.Ore, G.LocCap(colonyId, Res.Ore)));
            var oreStatus = Text(prod, "", "sub");
            Live(oreStatus, () =>
            {
                var p = G.Plan.FindColony(colonyId);
                if (p == null || p.ExtractRate == 0) return "No extractor running yet.";
                string t = "Mining " + Format.PerMinute(p.LastExtract, Res.Ore) + " of " + Format.PerMinute(p.ExtractRate, Res.Ore);
                return p.ExtractLimit == LimitReason.StorageFull ? t + "  -  storage full, haul ore away faster" : t;
            });

            var alloyRow = Add(prod, "row");
            alloyRow.style.marginTop = 10;
            Text(alloyRow, "Alloy", "h2");
            var alloyText = Text(alloyRow, "", "sub");
            Live(alloyText, () => Format.Amount(colony.Inv.Alloy, Res.Alloy) + " / " + Format.Amount(G.LocCap(colonyId, Res.Alloy), Res.Alloy));
            Bar(prod, "bar-steel", () => Ratio(colony.Inv.Alloy, G.LocCap(colonyId, Res.Alloy)));
            var alloyStatus = Text(prod, "", "sub");
            Live(alloyStatus, () =>
            {
                var p = G.Plan.FindColony(colonyId);
                if (p == null || p.RefineOutRate == 0) return "No refinery running yet.";
                string t = "Smelting " + Format.PerMinute(p.LastRefineOut, Res.Alloy) + " of " + Format.PerMinute(p.RefineOutRate, Res.Alloy);
                if (p.RefineLimit == LimitReason.NoInput) return t + "  -  short of ore";
                if (p.RefineLimit == LimitReason.OutputFull) return t + "  -  alloy storage full";
                return t;
            });
            var labStatus = Text(prod, "", "sub");
            Live(labStatus, () => { var p = G.Plan.FindColony(colonyId); return p != null && p.LabRate > 0 ? "Research " + Format.PerMinute(p.LabRate, Res.Data) + " data" : ""; });

            // Focus
            var focus = Add(sheet, "inner");
            Text(focus, "Colony focus", "h2");
            string focusRule = "+" + G.Config.FocusBonusPermille / 10 + "% to the chosen work, -" + G.Config.FocusPenaltyPermille / 10 + "% to the other two.";
            Text(focus, colony.Focus == Focus.None ? "Pick a speciality: " + focusRule + " The first choice is free."
                                                   : focusRule + " Changing costs " + G.Config.FocusChangeCost + " cr.", "sub");
            var focusRow = Add(focus, "row");
            FocusButton(focusRow, colony, Focus.Mining, "Mining");
            FocusButton(focusRow, colony, Focus.Industry, "Industry");
            FocusButton(focusRow, colony, Focus.Science, "Science");

            if (colony.Tier < G.Config.MaxTier)
            {
                long credits = G.Config.TierCostCredits[colony.Tier + 1], alloy = G.Config.TierCostAlloy[colony.Tier + 1];
                int nextSlots = Math.Min(G.Config.TierSlots[colony.Tier + 1], body.Slots);
                string gain = nextSlots > G.UnlockedSlots(colony) ? "one more building site and more storage" : "more storage";
                var up = Option(sheet, "act-tier", "Grow to " + WorldView.TierName(colony.Tier + 1) + "  -  " + Cost(credits, alloy, 0), "Adds " + gain + ".", "btn-amber", () => _app.Run(G.UpgradeTier(colonyId, Now)));
                EnableWhen(up, () => CanPay(credits, alloy, 0));
            }
        }

        private static float Ratio(long value, long cap) { return cap <= 0 ? 0f : Mathf.Clamp01((float)((double)value / cap)); }

        private void FocusButton(VisualElement row, Colony colony, Focus focus, string text)
        {
            bool on = colony.Focus == focus;
            int id = colony.Id;
            var b = Btn(row, "focus-" + text.ToLowerInvariant(), text, "btn-small btn-flex " + (on ? "btn-on" : "btn-ghost"), () => _app.Run(G.SetFocus(id, focus, Now)));
            b.SetEnabled(!on);
        }

        private void BuildSlot(VisualElement sheet, Colony colony, BodyState body, int slot)
        {
            int colonyId = colony.Id;
            if (_confirmDemolishSlot != slot) _confirmDemolishSlot = -1;
            var back = Btn(sheet, "act-slot-back", "Back to colony overview", "btn-ghost btn-small", () => _app.SelectSlot(-1));
            back.style.alignSelf = Align.FlexStart;

            if (slot >= G.UnlockedSlots(colony))
            {
                Text(sheet, "Site " + (slot + 1) + " is locked", "h2");
                Text(sheet, "Grow the colony to its next tier to open this site.", "sub");
                return;
            }

            var f = G.FindFacility(colony, slot);
            if (f == null)
            {
                Text(sheet, "Site " + (slot + 1) + "  -  choose what to build", "h2");
                foreach (var type in new[] { FacilityType.Generator, FacilityType.Extractor, FacilityType.Refinery, FacilityType.Laboratory, FacilityType.Depot })
                {
                    var def = G.Config.Facilities[type];
                    long credits = G.FacilityCostCredits(def, 1);
                    string detail = def.Blurb + "  " + FacilityStat(type, 1, body) + ", " + PowerNeed(type, 1, body) + ".";
                    var kind = type;
                    if (!G.IsFacilityUnlocked(type))
                    {
                        // Opening guard: only the two starter facilities until the first contracts are done.
                        var locked = Option(sheet, "build-" + type, def.Name + "  -  locked", "Available once you claim the \"Power Up\" contract. Start with a Generator and an Extractor.", "btn-ghost", () => { });
                        locked.SetEnabled(false);
                        continue;
                    }
                    var b = Option(sheet, "build-" + type, def.Name + "  -  " + Cost(credits, 0, 0) + "  -  " + Format.Duration(G.BuildMs(def, 1)), detail,
                        type == FacilityType.Laboratory ? "btn-primary" : "", () => _app.Run(G.Build(colonyId, slot, kind, Now)));
                    EnableWhen(b, () => CanPay(credits, 0, 0));
                }
                return;
            }

            var fdef = G.Config.Facilities[f.Type];
            Text(sheet, fdef.Name + (f.Level > 0 ? "  -  level " + f.Level : ""), "h2");
            Text(sheet, fdef.Blurb, "sub");

            if (f.UpgradeEndMs > 0)
            {
                long total = G.BuildMs(fdef, f.Level + 1);
                var status = Text(sheet, "", "sub warn");
                Live(status, () => (f.Level == 0 ? "Under construction. Ready in " : "Upgrading to level " + (f.Level + 1) + ". Ready in ") + Format.Duration(f.UpgradeEndMs - Now));
                Bar(sheet, "bar-amber", () => 1f - Mathf.Clamp01((float)(f.UpgradeEndMs - Now) / Mathf.Max(1, total)));
            }
            if (f.Level > 0)
            {
                var stats = Add(sheet, "inner");
                StatRow(stats, "Now", FacilityStat(f.Type, f.Level, body) + ", " + PowerNeed(f.Type, f.Level, body));
                if (f.Level < fdef.MaxLevel) StatRow(stats, "Level " + (f.Level + 1), FacilityStat(f.Type, f.Level + 1, body) + ", " + PowerNeed(f.Type, f.Level + 1, body), "good");
            }
            if (f.UpgradeEndMs == 0 && f.Level < fdef.MaxLevel)
            {
                int target = f.Level + 1;
                long credits = G.FacilityCostCredits(fdef, target), alloy = G.Config.CostAlloy(fdef, target);
                var up = Btn(sheet, "act-upgrade", "Upgrade  -  " + Cost(credits, alloy, 0) + "  -  " + Format.Duration(G.BuildMs(fdef, target)), "btn-amber", () => _app.Run(G.Upgrade(colonyId, slot, Now)));
                EnableWhen(up, () => CanPay(credits, alloy, 0));
            }
            else if (f.Level >= fdef.MaxLevel) Text(sheet, "Maximum level reached.", "sub good");

            if (_confirmDemolishSlot == slot)
            {
                Btn(sheet, "act-demolish-confirm", "Confirm: demolish with no refund", "btn-ghost warn", () =>
                {
                    _confirmDemolishSlot = -1;
                    _app.Run(G.Demolish(colonyId, slot, Now));
                });
            }
            else
            {
                Btn(sheet, "act-demolish", "Demolish to free this site", "btn-ghost btn-small", () => { _confirmDemolishSlot = slot; _app.StructureVersion++; });
            }
        }

        // ---------- colonies tab

        private void BuildColonies(VisualElement sheet)
        {
            Text(sheet, "Colonies", "h1");
            Text(sheet, G.State.Colonies.Count + " of " + G.MaxColonies() + " colony slots in use", "sub");
            if (G.State.Colonies.Count == 0)
            {
                Text(sheet, "No colonies yet. Send your scout to survey a world, then establish an outpost there.", "body");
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
                if (colony.Focus != Focus.None) Text(left, colony.Focus.ToString(), "chip");
                Btn(head, "colony-open-" + colonyId, "Open", "btn-primary btn-small btn-inline", () => _app.FocusBody(bodyId));
                Text(card, WorldView.TypeName(body.Type) + " in the " + G.SystemName(WorldGenerator.SystemOf(bodyId)) + " system", "sub");
                var stock = Text(card, "", "body");
                Live(stock, () => "Ore " + Format.Amount(colony.Inv.Ore, Res.Ore) + " / " + Format.Amount(G.LocCap(colonyId, Res.Ore), Res.Ore)
                                  + "    Alloy " + Format.Amount(colony.Inv.Alloy, Res.Alloy) + " / " + Format.Amount(G.LocCap(colonyId, Res.Alloy), Res.Alloy));
                var status = Text(card, "", "sub");
                Live(status, () => ColonyStatus(colonyId));
            }
        }

        private string ColonyStatus(int colonyId)
        {
            var p = G.Plan.FindColony(colonyId);
            if (p == null) return "";
            var parts = new List<string>();
            if (p.PowerPermille < 1000) parts.Add("Short of power (" + Format.Percent(p.PowerPermille) + ")");
            if (p.ExtractRate > 0) parts.Add(p.ExtractLimit == LimitReason.StorageFull ? "Ore storage full" : "Mining " + Format.PerMinute(p.LastExtract, Res.Ore));
            if (p.RefineOutRate > 0) parts.Add(p.RefineLimit == LimitReason.NoInput ? "Refinery short of ore" : p.RefineLimit == LimitReason.OutputFull ? "Alloy storage full" : "Smelting " + Format.PerMinute(p.LastRefineOut, Res.Alloy));
            if (p.LabRate > 0) parts.Add("Research " + Format.PerMinute(p.LabRate, Res.Data));
            return parts.Count == 0 ? "Nothing built yet." : string.Join("  -  ", parts);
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
            Text(sheet, "Fleet", "h1");
            int haulerNumber = 0, scoutNumber = 0;
            foreach (var ship in G.State.Ships)
            {
                int shipId = ship.Id;
                var card = Add(sheet, "inner");
                if (ship.Role == ShipRole.Scout)
                {
                    scoutNumber++;
                    Text(card, "Scout " + scoutNumber, "h2");
                    var mission = G.FindMissionByShip(shipId);
                    bool jump = mission != null && mission.Kind == MissionKind.Jump;
                    string target = mission == null ? "" : jump ? G.SystemName(mission.TargetSystem) : G.BodyName(mission.TargetBodyId);
                    if (mission == null) Text(card, "Idle. Tap an unsurveyed world, or a star on the galaxy map, to send it out.", "sub");
                    else if (mission.State == MissionState.Traveling)
                    {
                        var status = Text(card, "", "sub");
                        Live(status, () => (jump ? "Jumping to " : "Surveying ") + target + ". Arrives in " + Format.Duration(mission.EndMs - Now));
                        Bar(card, "", () => Mathf.InverseLerp(mission.StartMs, mission.EndMs, Now));
                    }
                    else
                    {
                        Text(card, (jump ? "Arrived at " : "In orbit around ") + target + " with results ready.", "sub");
                        int missionId = mission.Id;
                        Btn(card, "fleet-claim-" + scoutNumber, jump ? "Open " + target : "Collect survey results", "btn-gold", () => _app.Run(G.ClaimMission(missionId, Now)));
                    }
                    continue;
                }

                haulerNumber++;
                var head = Add(card, "row");
                Text(head, "Hauler " + haulerNumber, "h2");
                Text(head, "Level " + ship.Level + "  -  holds " + G.Config.HaulerCapacity(ship.Level) * (1000 + G.Bonus(EffectKind.HaulPermille)) / 1000, "sub");
                var route = G.FindRouteByShip(shipId);
                if (route == null) Text(card, "No route. An idle hauler moves nothing.", "sub warn");
                else
                {
                    Res res = route.Resource;
                    Text(card, G.LocName(route.FromLoc) + " to " + G.LocName(route.ToLoc) + "  -  " + (res == Res.Ore ? "ore" : "alloy") + "  -  round trip " + G.TravelSeconds(route.FromLoc, route.ToLoc) + "s", "body");
                    var status = Text(card, "", "sub");
                    Live(status, () =>
                    {
                        var rp = G.Plan.FindRouteByShip(shipId);
                        if (rp == null) return "";
                        return "Moving " + Format.PerMinute(rp.LastMoved, res) + " of " + Format.PerMinute(rp.Rate, res) + "  -  " + Format.LimitText(rp.Limit);
                    });
                }

                if (_routeShip == shipId) BuildRouteEditor(card, ship);
                else
                {
                    var buttons = Add(card, "row");
                    Btn(buttons, "route-edit-" + haulerNumber, route == null ? "Set route" : "Change route", "btn-primary btn-small btn-flex", () =>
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
                        var up = Btn(buttons, "hauler-upgrade-" + haulerNumber, "Upgrade  -  " + Cost(credits, alloy, 0), "btn-amber btn-small btn-flex", () => _app.Run(G.UpgradeHauler(shipId, Now)));
                        EnableWhen(up, () => CanPay(credits, alloy, 0));
                    }
                }
            }

            int scouts = G.CountScouts();
            if (scouts < G.MaxScouts())
            {
                long credits = G.ScoutBuyCredits(), alloy = G.ScoutBuyAlloy();
                var buyScout = Btn(sheet, "scout-buy", "Buy another scout  -  " + Cost(credits, alloy, 0), "btn-amber", () => _app.Run(G.BuyScout(Now)));
                EnableWhen(buyScout, () => CanPay(credits, alloy, 0));
            }

            int owned = G.CountHaulers();
            if (owned < G.MaxHaulers())
            {
                long credits = G.Config.HaulerBuyCredits(owned), alloy = G.Config.HaulerBuyAlloy(owned);
                var buy = Btn(sheet, "hauler-buy", "Buy another hauler  -  " + Cost(credits, alloy, 0), "btn-amber", () => _app.Run(G.BuyHauler(Now)));
                EnableWhen(buy, () => CanPay(credits, alloy, 0));
            }
        }

        private void BuildRouteEditor(VisualElement card, Ship ship)
        {
            int shipId = ship.Id;
            var locations = Locations();
            if (locations.Count < 2)
            {
                Text(card, "Routes need a colony. Establish an outpost first.", "sub warn");
                Btn(card, "route-cancel", "Close", "btn-ghost btn-small", () => { _routeShip = -1; _app.StructureVersion++; });
                return;
            }
            if (!G.LocExists(_routeFrom)) _routeFrom = locations[1];
            if (!G.LocExists(_routeTo) || _routeTo == _routeFrom) _routeTo = NextLocation(_routeFrom, _routeFrom);

            var editor = Add(card, "inner");
            Text(editor, "Tap a line to change it", "sub");
            Btn(editor, "route-from", "Pick up at:  " + G.LocName(_routeFrom), "btn-ghost btn-small", () => { _routeFrom = NextLocation(_routeFrom, _routeTo); _app.StructureVersion++; });
            Btn(editor, "route-to", "Deliver to:  " + G.LocName(_routeTo), "btn-ghost btn-small", () => { _routeTo = NextLocation(_routeTo, _routeFrom); _app.StructureVersion++; });
            Btn(editor, "route-res", "Cargo:  " + (_routeRes == Res.Ore ? "Ore" : "Alloy"), "btn-ghost btn-small", () => { _routeRes = _routeRes == Res.Ore ? Res.Alloy : Res.Ore; _app.StructureVersion++; });
            Text(editor, "Carries up to " + Format.PerMinute(G.RouteRate(ship.Level, _routeRes, _routeFrom, _routeTo), _routeRes) + ", round trip " + G.TravelSeconds(_routeFrom, _routeTo) + "s.", "sub good");

            var buttons = Add(editor, "row");
            Btn(buttons, "route-assign", "Assign", "btn-primary btn-small btn-flex", () =>
            {
                if (_app.Run(G.AssignRoute(shipId, _routeFrom, _routeTo, _routeRes, Now))) _routeShip = -1;
            });
            if (G.FindRouteByShip(shipId) != null)
                Btn(buttons, "route-clear", "Stop route", "btn-ghost btn-small btn-flex", () => { if (_app.Run(G.ClearRoute(shipId, Now))) _routeShip = -1; });
            Btn(buttons, "route-cancel", "Cancel", "btn-ghost btn-small btn-flex", () => { _routeShip = -1; _app.StructureVersion++; });
        }

        // ---------- research tab

        private static readonly ResearchBranch[] Branches = { ResearchBranch.Propulsion, ResearchBranch.Industry, ResearchBranch.Development };

        private static string BranchBlurb(ResearchBranch branch)
        {
            switch (branch)
            {
                case ResearchBranch.Propulsion: return "Scouts, haulers and jump expeditions.";
                case ResearchBranch.Industry: return "Power, mining, refining and construction.";
                default: return "Colonies, storage, trade and time away.";
            }
        }

        private void BuildResearch(VisualElement sheet)
        {
            Text(sheet, "Research", "h1");
            var balance = Text(sheet, "", "sub");
            Live(balance, () => Format.Amount(G.State.ResearchData, Res.Data) + " data available. Surveys, contracts and laboratories produce data. One project runs at a time.");

            foreach (var branch in Branches)
            {
                var projects = G.Config.ResearchInBranch(branch);
                if (projects.Count == 0) continue;
                int done = 0;
                foreach (var def in projects) if (G.IsResearched(def.Id)) done++;
                Text(sheet, branch.ToString().ToUpperInvariant() + "  -  " + done + " OF " + projects.Count, "eyebrow");
                Text(sheet, BranchBlurb(branch), "sub");

                foreach (var def in projects) BuildResearchCard(sheet, def);
            }
        }

        private void BuildResearchCard(VisualElement sheet, ResearchDef def)
        {
            var state = G.FindResearch(def.Id);
            int id = def.Id;
            var card = Add(sheet, "inner");
            var head = Add(card, "row");
            Text(head, def.Name, "h2");
            if (state.Status == ResearchStatus.Done) Text(head, "Done", "sub good");
            else Text(head, Cost(0, def.CostAlloy, def.CostData) + "  -  " + Format.Duration(def.Seconds * 1000L), "sub");
            Text(card, def.Blurb, "sub");

            if (state.Status == ResearchStatus.InProgress)
            {
                var status = Text(card, "", "sub warn");
                Live(status, () => "In progress. Done in " + Format.Duration(state.EndMs - Now));
                Bar(card, "", () => 1f - Mathf.Clamp01((float)(state.EndMs - Now) / (def.Seconds * 1000f)));
            }
            else if (state.Status == ResearchStatus.NotStarted)
            {
                if (!G.ResearchAvailable(def))
                {
                    var names = new List<string>();
                    foreach (int p in def.Prereqs) if (!G.IsResearched(p)) names.Add(G.Config.FindResearch(p).Name);
                    Text(card, "Needs " + string.Join(" and ", names) + " first.", "sub warn");
                }
                else
                {
                    var b = Btn(card, "research-" + id, "Start research", "btn-primary btn-small", () => _app.Run(G.StartResearch(id, Now)));
                    EnableWhen(b, () => G.ActiveResearch() == null && CanPay(0, def.CostAlloy, def.CostData));
                }
            }
        }

        // ---------- command tab

        private void BuildCommand(VisualElement sheet)
        {
            Text(sheet, "Command station", "h1");
            Text(sheet, "Everything your haulers deliver arrives here. Alloy kept in stock pays for upgrades and research.", "sub");

            BuildStationCard(sheet);

            var stock = Add(sheet, "inner");
            StockLine(stock, "Ore", Res.Ore, "bar-amber");
            var sellOre = Btn(stock, "sell-ore", "", "btn-small btn-amber", () => _app.Run(G.Sell(Res.Ore, -1, Now)));
            _live.Add(() => { sellOre.text = "Sell all ore  (+" + Format.Compact(G.State.Station.Ore * G.MarketPrice(Res.Ore), Units.Credits) + " cr)"; sellOre.SetEnabled(G.State.Station.Ore > 0); });
            Btn(stock, "auto-ore", "Sell ore on arrival: " + (G.State.AutoSellOre ? "ON" : "OFF"), "btn-small " + (G.State.AutoSellOre ? "btn-on" : "btn-ghost"), () => _app.Run(G.SetAutoSell(Res.Ore, !G.State.AutoSellOre, Now)));

            var alloy = Add(sheet, "inner");
            StockLine(alloy, "Alloy", Res.Alloy, "bar-steel");
            var sellAlloy = Btn(alloy, "sell-alloy", "", "btn-small btn-amber", () => _app.Run(G.Sell(Res.Alloy, -1, Now)));
            _live.Add(() => { sellAlloy.text = "Sell all alloy  (+" + Format.Compact(G.State.Station.Alloy * G.MarketPrice(Res.Alloy), Units.Credits) + " cr)"; sellAlloy.SetEnabled(G.State.Station.Alloy > 0); });
            Btn(alloy, "auto-alloy", "Sell alloy on arrival: " + (G.State.AutoSellAlloy ? "ON" : "OFF"), "btn-small " + (G.State.AutoSellAlloy ? "btn-on" : "btn-ghost"), () => _app.Run(G.SetAutoSell(Res.Alloy, !G.State.AutoSellAlloy, Now)));

            var info = Add(sheet, "inner");
            Text(info, "While you are away", "h2");
            Text(info, "Colonies and haulers keep working for up to " + (G.AccrualCapTicks() / 3600) + " hours after you close the game. Research, construction and surveys always finish on time.", "sub");
            Text(info, "If your credits ever fall below " + G.Config.ReliefFloorCredits + ", the station tops them back up slowly, so you can never be stuck with nothing to build.", "sub");
            StatRow(info, "Market price", "ore " + Format.Compact(G.MarketPrice(Res.Ore) * Units.Ore, Units.Credits) + " cr, alloy " + Format.Compact(G.MarketPrice(Res.Alloy) * Units.Alloy, Units.Credits) + " cr");

            {
                var systems = Add(sheet, "inner");
                Text(systems, "Star systems", "h2");
                Btn(systems, "cmd-galaxy", "Galaxy map", "btn-small btn-primary", () => _app.OpenGalaxy());
                foreach (var s in G.State.Systems)
                {
                    int index = s.Index;
                    Btn(systems, "cmd-system-" + index, "View " + G.SystemName(index), "btn-small " + (index == _app.ViewSystem ? "btn-on" : "btn-ghost"), () => { _app.SwitchSystem(index); _app.SetTab(Tab.Map); });
                }
            }

            BuildSettings(sheet);

            var about = Add(sheet, "inner");
            Text(about, "About", "h2");
            Text(about, "Project Frontier " + Application.version + ". Progress is saved on this device only and is not backed up online.", "sub");
            if (_confirmReset)
            {
                Btn(about, "reset-confirm", "Confirm: erase all progress", "btn-ghost warn", () => { _confirmReset = false; _app.StartNewGame(); });
                Btn(about, "reset-cancel", "Keep my progress", "btn-small btn-primary", () => { _confirmReset = false; _app.StructureVersion++; });
            }
            else Btn(about, "reset", "Start over", "btn-ghost btn-small", () => { _confirmReset = true; _app.StructureVersion++; });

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
            Text(title, "Station", "h2");
            Text(title, "Level " + level + " of " + max, "chip");
            Text(card, "Now: " + StationSummary(level) + ".", "sub");

            if (level >= max)
            {
                Text(card, "Fully upgraded.", "sub good");
                return;
            }

            int target = level + 1;
            if (G.StationUpgrading())
            {
                long total = G.StationUpgradeMs(target);
                var status = Text(card, "", "sub warn");
                Live(status, () => "Upgrading to level " + target + ". Ready in " + Format.Duration(G.State.StationUpgradeEndMs - Now));
                Bar(card, "bar-amber", () => 1f - Mathf.Clamp01((float)(G.State.StationUpgradeEndMs - Now) / Mathf.Max(1, total)));
            }

            Text(card, (G.StationUpgrading() ? "Level " + target + " will give:" : "Level " + target + " gives:"), "body");
            foreach (string line in StationGains(level, target)) Text(card, line, "sub good");

            long credits = G.Config.StationUpgradeCredits(target), alloy = G.Config.StationUpgradeAlloy(target);
            string label = G.StationUpgrading() ? "Upgrade under way"
                : "Upgrade to level " + target + "  -  " + Cost(credits, alloy, 0) + "  -  " + Format.Duration(G.StationUpgradeMs(target));
            var up = Btn(card, "act-station-upgrade", label, "btn-amber", () => _app.Run(G.UpgradeStation(Now)));
            EnableWhen(up, () => !G.StationUpgrading() && CanPay(credits, alloy, 0));
        }

        /// <summary>One line on what the station does at a level.</summary>
        private string StationSummary(int level)
        {
            string text = "stores " + Format.Amount(G.StationCap(Res.Ore, level), Res.Ore) + " ore and " + Format.Amount(G.StationCap(Res.Alloy, level), Res.Alloy) + " alloy";
            text += ", room for " + G.MaxHaulers() + " haulers";
            if (level > 1)
                text += ", station round trips " + Format.Percent(G.StationRouteCutPermille(level)) + " shorter, ore sells for +" + Format.Percent(G.StationMarketPermille(level));
            return text;
        }

        /// <summary>What going from one station level to the next adds, in plain words with numbers.</summary>
        private List<string> StationGains(int level, int target)
        {
            var lines = new List<string>();
            lines.Add("Storage: " + Format.Amount(G.StationCap(Res.Ore, target), Res.Ore) + " ore (now " + Format.Amount(G.StationCap(Res.Ore, level), Res.Ore) + ") and "
                      + Format.Amount(G.StationCap(Res.Alloy, target), Res.Alloy) + " alloy (now " + Format.Amount(G.StationCap(Res.Alloy, level), Res.Alloy) + ").");
            lines.Add("Docking: hauler round trips to and from the station " + Format.Percent(G.StationRouteCutPermille(target)) + " shorter (now "
                      + Format.Percent(G.StationRouteCutPermille(level)) + "), so those routes carry more.");
            string market = "Market: ore sells for +" + Format.Percent(G.MarketBonusPermille(target)) + " (now +" + Format.Percent(G.MarketBonusPermille(level)) + ")";
            // Alloy is priced in whole internal units, so its price only moves every few levels.
            long alloyNow = G.MarketPriceAt(Res.Alloy, level) * Units.Alloy, alloyNext = G.MarketPriceAt(Res.Alloy, target) * Units.Alloy;
            if (alloyNext != alloyNow) market += ", alloy for " + Format.Compact(alloyNext, Units.Credits) + " cr (now " + Format.Compact(alloyNow, Units.Credits) + " cr)";
            lines.Add(market + ".");
            int bays = G.StationHaulerSlots(target) - G.StationHaulerSlots(level);
            if (bays > 0) lines.Add("Hauler bay: room for " + (G.MaxHaulers() + bays) + " haulers (now " + G.MaxHaulers() + ").");
            else
            {
                int nextBay = level + 1;
                while (nextBay <= G.Config.StationMaxLevel && G.StationHaulerSlots(nextBay) == G.StationHaulerSlots(level)) nextBay++;
                if (nextBay <= G.Config.StationMaxLevel) lines.Add("Next hauler bay at level " + nextBay + ".");
            }
            return lines;
        }

        /// <summary>
        /// Device settings card (sound, motion, graphics). Pressing a setting updates the card in place
        /// instead of rebuilding the sheet, so the scroll position stays where it is.
        /// </summary>
        private void BuildSettings(VisualElement sheet)
        {
            var card = Add(sheet, "inner");
            card.name = "settings-card";
            Text(card, "Settings", "h2");
            Text(card, "Kept on this device, separately from your progress.", "sub");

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

            refresh = () =>
            {
                SetToggle(sound, "Sound: " + (Settings.Sound ? "ON" : "OFF"), Settings.Sound);
                fxText.text = "Effects volume  " + Settings.EffectsVolume + "%";
                ambText.text = "Ambience volume  " + Settings.AmbienceVolume + "%";
                fxDown.SetEnabled(Settings.EffectsVolume > 0);
                fxUp.SetEnabled(Settings.EffectsVolume < 100);
                ambDown.SetEnabled(Settings.AmbienceVolume > 0);
                ambUp.SetEnabled(Settings.AmbienceVolume < 100);
                SetToggle(motion, "Reduced motion: " + (Settings.ReducedMotion ? "ON" : "OFF"), Settings.ReducedMotion);
                bool high = Settings.Quality == GraphicsQuality.High;
                SetToggle(quality, "Graphics quality: " + (high ? "High" : "Low"), high);
                qualityNote.text = high ? "Glow effects at full resolution." : "No glow effects, lower resolution, 30 fps. Saves battery.";
            };
            refresh();
        }

        private void VolumeRow(VisualElement card, string name, out Label text, out Button down, out Button up, Action onDown, Action onUp)
        {
            var row = Add(card, "row");
            text = Text(row, "", "body grow");
            down = Btn(row, name + "-down", "-", "btn-small btn-ghost btn-inline", onDown);
            up = Btn(row, name + "-up", "+", "btn-small btn-ghost btn-inline", onUp);
            down.style.minWidth = 84;
            up.style.minWidth = 84;
        }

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
            Live(text, () => Format.Amount(G.State.Station.Get(res), res) + " / " + Format.Amount(G.LocCap(0, res), res));
            Bar(parent, barClass, () => Ratio(G.State.Station.Get(res), G.LocCap(0, res)));
        }

        // ------------------------------------------------------------------ offline summary

        private void BuildModal()
        {
            _modalHost.Clear();
            var report = _app.OfflineReport;
            _modalHost.pickingMode = report == null ? PickingMode.Ignore : PickingMode.Position;
            if (report == null) return;

            var bg = Add(_modalHost, "modal-bg");
            var modal = Add(bg, "modal");
            Text(modal, "WELCOME BACK", "eyebrow");
            Text(modal, "Away for " + Format.Duration(report.ElapsedMs), "h1");
            Text(modal, "Here is what your colonies did while you were gone.", "sub");

            var stats = Add(modal, "inner");
            StatRow(stats, "Credits earned", "+" + Format.Amount(report.CreditsEarned, Res.Credits), "gold");
            StatRow(stats, "Ore mined", "+" + Format.Amount(report.OreExtracted, Res.Ore));
            StatRow(stats, "Alloy smelted", "+" + Format.Amount(report.AlloyProduced, Res.Alloy));
            StatRow(stats, "Research data", "+" + Format.Amount(report.DataProduced, Res.Data));

            if (report.Completed.Count > 0)
            {
                var done = Add(modal, "inner");
                Text(done, "Finished while away", "h2");
                int shown = 0;
                foreach (string line in report.Completed)
                {
                    if (shown++ == 5) { Text(done, "and " + (report.Completed.Count - 5) + " more", "sub"); break; }
                    Text(done, line, "sub good");
                }
            }
            if (report.CapReached)
                Text(modal, "Production paused after " + Format.Duration(report.ProductionTicks * Units.TickMs) + " away. That is the current away-time limit; research can extend it.", "sub warn");

            Btn(modal, "offline-ok", "Continue", "btn-primary", () => { _app.OfflineReport = null; _app.StructureVersion++; });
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
                    if (view.Title.text != wl.Title) view.Title.text = wl.Title ?? "";
                    string sub = wl.Sub ?? "";
                    int tone = wl.Tone;
                    GuideLabel(wl.Id, ref sub, ref tone);
                    if (view.Sub.text != sub) view.Sub.text = sub;
                    view.Sub.style.display = sub.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                    SetTone(view.Title, sub.Length == 0 ? tone : 0);
                    SetTone(view.Sub, tone);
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
