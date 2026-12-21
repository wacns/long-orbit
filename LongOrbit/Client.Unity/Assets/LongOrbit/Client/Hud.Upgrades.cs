using System;
using System.Collections.Generic;
using System.Globalization;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// v0.29.1 "Hands on": the Upgrades view on the Colonies tab and the breakpoint ladder.
    ///
    /// The Colonies tab starts with two segments, "colonies-seg-list" (the colony cards, as before)
    /// and "colonies-seg-upgrades". The choice is a HUD field, never saved. Until the player picks a
    /// segment in this session the tab opens on Upgrades whenever an upgrade can be paid at x1, and
    /// never while a guide step is up (the guide points at the colony cards); until then a guide
    /// target among the colony cards ("colony-open-N") also switches the view back to the list.
    ///
    /// The Upgrades view: the shared amount row (x1 / Next / Max, "buy-amount-*", a plain "Next"
    /// here), then one row ("upgrade-row-{i}") per finished facility in every colony (orbital
    /// platforms included) and one per hauler: an icon, "Extractor Lv 4" or "Hauler 2 Lv 3", the
    /// colony (or the hauler's pick-up, or "No route") in small type, the ladder pips and line, and
    /// one buy button ("upgrade-buy-{i}") with the price of the selected amount. The button's price,
    /// title and enabled state follow the quote every frame (Hud.cs QuoteButton), so buying never
    /// rebuilds the row under the thumb; a row at the top of its ladder has no button. Rows are
    /// sorted by return per credit at x1 (Core UpgradeValue), ties by colony order, slot and ship
    /// id; the order is worked out when the view opens and again only when the set of rows changes,
    /// so a buy never makes the rows jump. A tap on a row outside its button opens the facility's
    /// sheet, or the Fleet tab for a hauler. Rows that can be paid now are lit (.row-affordable), the
    /// rest dimmed (.row-dim) but still tappable; the padlock and red price chips say why too.
    ///
    /// The Colonies tab's badge counts the rows whose next single level can be paid now and adds
    /// credits now (UpgradeValue.EarnsCredits), with the same gates as the Fleet card: no hauler
    /// upgrade before the first colony, and none for the hauler that waits for its first launch.
    /// It is a nudge, not a to-do list: hidden at 0 and while a guide step is up, cleared when
    /// the Colonies tab is opened, and shown again only once the count rises above the last one
    /// seen there. Rows worth nothing now (a Generator in a colony with power enough) stay dimmed
    /// even when they can be paid, though their button still buys.
    ///
    /// The ladder (five pips, "2 levels to TWIN DRILLS: x2 ore, x2 ore cargo") sits at the top of
    /// the facility and hauler cards, where it also says what every level to the breakpoint costs
    /// while the selected amount does not reach it ("for 380"), and in each row. Its pips count the
    /// levels built, as the card's title does; a breakpoint paid for reads "Building TWIN DRILLS". Its pips are VisualElements (.ladder-pip, .ladder-pip-on):
    /// the HUD fonts have no filled or hollow circle glyph. With Status markers the count is also
    /// written ("3/5"), so it is never told by colour alone.
    /// </summary>
    public sealed partial class Hud
    {
        private enum ColoniesSegment { List = 0, Upgrades = 1 }

        private ColoniesSegment _coloniesSegment = ColoniesSegment.List;
        /// <summary>True once the player picked a segment in this session: no default replaces it after that.</summary>
        private bool _coloniesSegmentChosen;

        /// <summary>One row of the Upgrades view.</summary>
        private struct UpgradeRow
        {
            public bool Hauler;
            public int ColonyId, BodyId, Slot, ColonyIndex;
            public int ShipId, HaulerNumber;
            public long Value;
        }

        /// <summary>The rows in display order, and the set (signature and count) they were made from.</summary>
        private readonly List<UpgradeRow> _upgradeRows = new List<UpgradeRow>();
        private long _upgradeRowsSig;
        private int _upgradeRowsCount = -1;
        private Game _upgradeRowsGame;

        private static readonly Comparison<UpgradeRow> UpgradeOrder = CompareUpgradeRows;

        // ------------------------------------------------------------------ hooks (also read by the scripted smoke run)

        /// <summary>True while the Colonies tab is open on its Upgrades segment.</summary>
        public bool UpgradesViewShown
        {
            get
            {
                return _app != null && _app.Tab == Tab.Colonies && _coloniesSegment == ColoniesSegment.Upgrades
                       && _sheet != null && _sheet.parent == _sheetHost && _root.Q("colonies-seg-upgrades") != null;
            }
        }

        /// <summary>The number of rows in the Upgrades view (facilities first, then haulers); 0 while it is not shown.</summary>
        public int UpgradeRowCount { get { return UpgradesViewShown ? _upgradeRows.Count : 0; } }

        /// <summary>
        /// The row at <paramref name="index"/> in display order: "f:{colonyId}:{slot}" for a facility,
        /// "h:{shipId}" for a hauler (invariant digits); null when out of range or not shown.
        /// </summary>
        public string UpgradeRowKey(int index)
        {
            if (!UpgradesViewShown || index < 0 || index >= _upgradeRows.Count) return null;
            var r = _upgradeRows[index];
            var inv = CultureInfo.InvariantCulture;
            return r.Hauler ? "h:" + r.ShipId.ToString(inv) : "f:" + r.ColonyId.ToString(inv) + ":" + r.Slot.ToString(inv);
        }

        /// <summary>The number on the Colonies tab badge (affordable x1 upgrades that add credits, past the last count seen); 0 when it is hidden.</summary>
        public int UpgradeBadgeCount { get { return _app == null || G == null ? 0 : ColoniesBadgeCount(); } }

        /// <summary>The badge count the player last saw with the Colonies tab open.</summary>
        private int _upgradeBadgeSeen;

        /// <summary>
        /// The Colonies tab badge: affordable x1 upgrades that add credits now, while that count is
        /// above the one seen when the tab was last open; 0 while the tab is hidden or a guide step
        /// is up (the guide points somewhere, the badge must not compete with it).
        /// </summary>
        private int ColoniesBadgeCount()
        {
            if (ColoniesTabHidden()) return 0;
            int count = CountAffordableUpgrades(true);
            if (_app.Tab == Tab.Colonies || count < _upgradeBadgeSeen) _upgradeBadgeSeen = count;
            var guide = GuideNow;
            if (guide != null && guide.Kind != GuideKind.None) return 0;
            return count > _upgradeBadgeSeen ? count : 0;
        }

        /// <summary>The ladder line of a facility card ("2 levels to TWIN DRILLS: x2 ore, x2 ore cargo", "Building TWIN DRILLS", "Top of the ladder"); null without a ladder.</summary>
        public string FacilityLadderText(int colonyId, int slot)
        {
            Ladder l;
            return FacilityLadder(colonyId, slot, out l) ? l.Text : null;
        }

        /// <summary>The ladder line of a hauler card; null without a ladder.</summary>
        public string HaulerLadderText(int shipId)
        {
            Ladder l;
            return HaulerLadder(shipId, out l) ? l.Text : null;
        }

        /// <summary>A price as the HUD writes it ("380 credits"), for the scripted smoke run.</summary>
        public string CostText(long credits, long alloy) { return Cost(credits, alloy, 0); }

        /// <summary>The bottom sheet's scroll offset; zero before the sheet exists. Setting it scrolls the sheet.</summary>
        public Vector2 SheetScrollOffset
        {
            get { return _sheetScroll != null ? _sheetScroll.scrollOffset : Vector2.zero; }
            set { if (_sheetScroll != null) _sheetScroll.scrollOffset = value; }
        }

        /// <summary>The first HUD element with this name, or null. Used by the scripted smoke run.</summary>
        public VisualElement Element(string name) { return _root != null ? _root.Q(name) : null; }

        // ------------------------------------------------------------------ the ladder

        /// <summary>
        /// A ladder: the level built, the next breakpoint (0 at the top), the pips filled and in all
        /// (the built levels of the current stretch between breakpoints; full at the top and while
        /// a breakpoint paid for is under construction), and its line.
        /// </summary>
        private struct Ladder
        {
            public int From, Breakpoint, Filled, Total;
            public bool Building;
            public string Text;
        }

        /// <summary>
        /// The ladder of a facility. The pips count the levels built (as the card's title does); the
        /// line counts the levels still to buy to the next breakpoint, from the last level paid for.
        /// A breakpoint already paid for but still being built reads "Building TWIN DRILLS" over
        /// full pips. False when the facility is missing, nothing is paid for yet, or its kind has
        /// no breakpoints (a Depot).
        /// </summary>
        private bool FacilityLadder(int colonyId, int slot, out Ladder l)
        {
            l = default(Ladder);
            if (_app == null || G == null) return false;
            var c = G.FindColony(colonyId);
            var f = c != null ? G.FindFacility(c, slot) : null;
            if (f == null) return false;
            int paid = G.FacilityLevelPaid(colonyId, slot), built = f.Level;
            if (paid <= 0 || !GameConfig.HasBreakpoints(f.Type)) return false;
            var bps = G.Config.FacilityBreakpoints;
            // The lowest breakpoint paid for and not built yet.
            int building = 0;
            if (bps != null)
                foreach (int b in bps)
                    if (G.IsFacilityBreakpoint(f.Type, b) && b > built && b <= paid && (building == 0 || b < building)) building = b;
            int bp = building > 0 ? building : G.NextFacilityBreakpoint(f.Type, paid);
            int prev = 0, before = 0;
            if (bps != null)
            {
                foreach (int b in bps) if (G.IsFacilityBreakpoint(f.Type, b) && b <= built && b > prev) prev = b;
                foreach (int b in bps) if (G.IsFacilityBreakpoint(f.Type, b) && b < prev && b > before) before = b;
            }
            FillLadder(ref l, built, paid, bp, building > 0, prev, before,
                       bp > 0 ? Strings.BreakpointName(f.Type, bp).ToUpperInvariant() : null, Strings.BreakpointEffect(f.Type));
            return true;
        }

        /// <summary>The ladder of a hauler (its levels are bought at once, so built and paid are the same). False when the ship is missing, not a hauler or has no level.</summary>
        private bool HaulerLadder(int shipId, out Ladder l)
        {
            l = default(Ladder);
            if (_app == null || G == null) return false;
            var ship = G.FindShip(shipId);
            if (ship == null || ship.Role != ShipRole.Hauler || ship.Level <= 0) return false;
            int from = ship.Level;
            int bp = G.NextHaulerBreakpoint(from);
            int prev = 0, before = 0;
            var bps = G.Config.HaulerBreakpoints;
            if (bps != null)
            {
                foreach (int b in bps) if (G.IsHaulerBreakpoint(b) && b <= from && b > prev) prev = b;
                foreach (int b in bps) if (G.IsHaulerBreakpoint(b) && b < prev && b > before) before = b;
            }
            FillLadder(ref l, from, from, bp, false, prev, before, bp > 0 ? Strings.HaulerBreakpointName(bp).ToUpperInvariant() : null, Strings.HaulerBreakpointEffect());
            return true;
        }

        /// <summary>
        /// The pips and line: below the next breakpoint, the levels built since the last one reached
        /// (or since 0) out of the stretch to the next, and the levels still to buy with what the
        /// breakpoint does; while it is being built, the stretch full; at the top, the last stretch, full.
        /// </summary>
        private static void FillLadder(ref Ladder l, int built, int paid, int bp, bool building, int prev, int before, string name, string effect)
        {
            l.From = built;
            l.Breakpoint = bp;
            l.Building = building;
            if (building)
            {
                l.Total = Math.Max(1, bp - prev);
                l.Filled = l.Total;
                l.Text = Strings.F("hud.ladder.building", name);
            }
            else if (bp > 0)
            {
                l.Filled = Math.Max(0, built - prev);
                l.Total = bp - prev;
                int left = bp - paid;
                l.Text = left == 1 ? Strings.F("hud.ladder.to_breakpoint_one", name, effect) : Strings.F("hud.ladder.to_breakpoint", left, name, effect);
            }
            else
            {
                l.Total = Math.Max(0, prev - before);
                l.Filled = l.Total;
                l.Text = Strings.T("hud.ladder.top");
            }
        }

        /// <summary>
        /// On a facility or hauler card, after the ladder line: what every level to the next
        /// breakpoint costs ("for 380"), while the selected amount does not already reach it (with
        /// Next selected the button says it). Follows the price in place (no rebuild); hidden while
        /// the breakpoint is being built or none is left. Once shown it keeps its place when it hides
        /// (visibility), so nothing under it moves while the player reads the card.
        /// <paramref name="quote"/> gives the quote to the breakpoint, false when there is none to show.
        /// </summary>
        private void BuildLadderCost(VisualElement ladderRow, LadderCostQuote quote)
        {
            var label = Text(ladderRow, "", "ladder-text ladder-cost");
            label.name = "ladder-cost";
            label.style.display = DisplayStyle.None;
            bool shown = false, placed = false;
            long credits = -1, alloy = -1;
            Action update = () =>
            {
                Game.BuyQuote toBp;
                bool show = quote(out toBp);
                if (show == shown && (!show || (toBp.Credits == credits && toBp.Alloy == alloy))) return;
                shown = show;
                if (show)
                {
                    credits = toBp.Credits;
                    alloy = toBp.Alloy;
                    label.text = Strings.F("hud.ladder.cost", Cost(toBp.Credits, toBp.Alloy, 0));
                    if (!placed) { placed = true; label.style.display = DisplayStyle.Flex; }
                }
                label.style.visibility = show ? Visibility.Visible : Visibility.Hidden;
            };
            update();
            _live.Add(update);
        }

        private delegate bool LadderCostQuote(out Game.BuyQuote toBreakpoint);

        /// <summary>The facility card's ladder cost (BuildLadderCost): every level from the one paid for to the next breakpoint.</summary>
        private void BuildFacilityLadderCost(VisualElement ladderRow, int colonyId, int slot, BuyAmount amount)
        {
            BuildLadderCost(ladderRow, (out Game.BuyQuote toBp) =>
            {
                toBp = default(Game.BuyQuote);
                var c = G.FindColony(colonyId);
                var f = c != null ? G.FindFacility(c, slot) : null;
                if (f == null) return false;
                // The next breakpoint above the level built; one already paid for is being built (no cost then).
                int paid = G.FacilityLevelPaid(colonyId, slot);
                int bp = G.NextFacilityBreakpoint(f.Type, f.Level);
                if (bp <= 0 || bp <= paid || G.QuoteFacilityBuy(colonyId, slot, amount).TargetLevel >= bp) return false;
                int left = bp - paid;
                toBp = G.QuoteFacilityUpgrade(colonyId, slot, left);
                return left > 0 && toBp.Levels == left;
            });
        }

        /// <summary>The hauler card's ladder cost (BuildLadderCost).</summary>
        private void BuildHaulerLadderCost(VisualElement ladderRow, int shipId, BuyAmount amount)
        {
            BuildLadderCost(ladderRow, (out Game.BuyQuote toBp) =>
            {
                toBp = default(Game.BuyQuote);
                var ship = G.FindShip(shipId);
                int bp = ship != null ? G.NextHaulerBreakpoint(ship.Level) : 0;
                if (bp <= 0 || G.QuoteHaulerBuy(shipId, amount).TargetLevel >= bp) return false;
                int left = bp - ship.Level;
                toBp = G.QuoteHaulerUpgrade(shipId, left);
                return left > 0 && toBp.Levels == left;
            });
        }

        /// <summary>
        /// The ladder row, in gold: "Lv 3" (when <paramref name="withLevel"/>), the pips, the count in
        /// words with Status markers ("3/5"), then the line. It wraps at the larger text sizes.
        /// </summary>
        private VisualElement BuildLadder(VisualElement parent, Ladder l, bool withLevel)
        {
            var row = Add(parent, "ladder");
            row.pickingMode = PickingMode.Ignore;
            if (withLevel) Text(row, Strings.F("hud.ladder.level", l.From), "ladder-level");
            if (l.Total > 0)
            {
                var pips = Add(row, "ladder-pips");
                pips.pickingMode = PickingMode.Ignore;
                for (int i = 0; i < l.Total; i++)
                {
                    var pip = Add(pips, i < l.Filled ? "ladder-pip ladder-pip-on" : "ladder-pip");
                    pip.pickingMode = PickingMode.Ignore;
                }
                if (Settings.StatusMarkers) Text(row, Strings.F("hud.ladder.pips_text", l.Filled, l.Total), "ladder-count");
            }
            Text(row, l.Text, "ladder-text");
            return row;
        }

        // ------------------------------------------------------------------ the segments

        /// <summary>
        /// The segment a Colonies tab that opens anew shows, until the player picks one in this
        /// session: Upgrades when one can be paid at x1, unless a guide step is up. Called by
        /// BuildSheet before it reads the sheet key.
        /// </summary>
        private void DefaultColoniesSegment()
        {
            if (_coloniesSegmentChosen) return;
            var guide = GuideNow;
            bool guided = guide != null && guide.Kind != GuideKind.None;
            _coloniesSegment = !guided && CountAffordableUpgrades(false) > 0 ? ColoniesSegment.Upgrades : ColoniesSegment.List;
        }

        /// <summary>The two segment buttons at the top of the Colonies tab, the open one marked in words with Status markers.</summary>
        private void BuildColoniesSegments(VisualElement sheet)
        {
            var row = Add(sheet, "row seg-row");
            row.name = "colonies-seg";
            SegmentButton(row, "colonies-seg-list", Strings.T("hud.colonies.seg_list"), ColoniesSegment.List);
            SegmentButton(row, "colonies-seg-upgrades", Strings.T("hud.colonies.seg_upgrades"), ColoniesSegment.Upgrades);
        }

        private void SegmentButton(VisualElement row, string name, string text, ColoniesSegment segment)
        {
            bool selected = _coloniesSegment == segment;
            string label = selected && Settings.StatusMarkers ? Strings.F("hud.buy.selected", text) : text;
            var b = Btn(row, name, label, (selected ? "btn-primary seg-on" : "btn-ghost") + " btn-small btn-flex seg", () =>
            {
                _coloniesSegmentChosen = true;
                if (_coloniesSegment == segment) return;
                _coloniesSegment = segment;
                _app.StructureVersion++;
            });
            b.EnableInClassList("seg-last", segment == ColoniesSegment.Upgrades);
        }

        // ------------------------------------------------------------------ the view

        /// <summary>The Upgrades view under the segments: the amount row, then the rows (or one line when there are none).</summary>
        private void BuildUpgradesView(VisualElement sheet)
        {
            BuildBuyAmount(sheet);   // Hud.Buy: plain "Next" here
            Text(sheet, Strings.T("hud.upgrades.order"), "sub upgrades-order");
            RefreshUpgradeRows(!_sheetKeepScroll);
            if (_upgradeRows.Count == 0)
            {
                Text(sheet, Strings.T("hud.upgrades.none"), "sub");
                return;
            }
            var amount = _buyAmount;
            var waiting = G.LaunchableHauler();
            for (int i = 0; i < _upgradeRows.Count; i++) BuildUpgradeRow(sheet, _upgradeRows[i], i, amount, waiting);
        }

        /// <summary>
        /// Makes the rows again from the game when the set of facilities and haulers changed, the
        /// game changed, or <paramref name="resort"/> (the view opened anew), sorted by return per
        /// credit. Otherwise the last order stands, so the rows stay where they were.
        /// </summary>
        private void RefreshUpgradeRows(bool resort)
        {
            long sig;
            int count;
            UpgradeSignature(out sig, out count);
            if (!resort && sig == _upgradeRowsSig && count == _upgradeRowsCount && ReferenceEquals(_upgradeRowsGame, G)) return;
            _upgradeRowsSig = sig;
            _upgradeRowsCount = count;
            _upgradeRowsGame = G;
            _upgradeRows.Clear();
            for (int ci = 0; ci < G.State.Colonies.Count; ci++)
            {
                var c = G.State.Colonies[ci];
                foreach (var f in c.Facilities)
                {
                    if (f.Level < 1) continue;
                    _upgradeRows.Add(new UpgradeRow
                    {
                        ColonyId = c.Id, BodyId = c.BodyId, Slot = f.Slot, ColonyIndex = ci, ShipId = -1,
                        Value = UpgradeValue.PerCredit(G, c.Id, f.Slot, 1),
                    });
                }
            }
            int haulerNumber = 0;
            foreach (var s in G.State.Ships)
            {
                if (s.Role != ShipRole.Hauler) continue;
                haulerNumber++;
                _upgradeRows.Add(new UpgradeRow
                {
                    Hauler = true, ColonyId = -1, BodyId = -1, Slot = -1, ColonyIndex = int.MaxValue,
                    ShipId = s.Id, HaulerNumber = haulerNumber, Value = UpgradeValue.PerCreditHauler(G, s.Id, 1),
                });
            }
            _upgradeRows.Sort(UpgradeOrder);
        }

        /// <summary>Best return per credit first; then facilities in colony order and slot, then haulers by ship id.</summary>
        private static int CompareUpgradeRows(UpgradeRow a, UpgradeRow b)
        {
            if (a.Value != b.Value) return b.Value.CompareTo(a.Value);
            if (a.Hauler != b.Hauler) return a.Hauler ? 1 : -1;
            if (!a.Hauler)
            {
                if (a.ColonyIndex != b.ColonyIndex) return a.ColonyIndex.CompareTo(b.ColonyIndex);
                return a.Slot.CompareTo(b.Slot);
            }
            return a.ShipId.CompareTo(b.ShipId);
        }

        /// <summary>The set of rows the view would have, as a hash and a count (colony, slot of every finished facility; every hauler's id). No allocation.</summary>
        private void UpgradeSignature(out long sig, out int count)
        {
            long h = 17;
            int n = 0;
            unchecked
            {
                foreach (var c in G.State.Colonies)
                    foreach (var f in c.Facilities)
                    {
                        if (f.Level < 1) continue;
                        h = h * 31 + c.Id;
                        h = h * 31 + f.Slot;
                        n++;
                    }
                foreach (var s in G.State.Ships)
                {
                    if (s.Role != ShipRole.Hauler) continue;
                    h = h * 31 + 1_000_003 + s.Id;
                    n++;
                }
            }
            sig = h;
            count = n;
        }

        /// <summary>One row: the tappable icon and words, and the buy button beside them (siblings, so a press on the button never opens the row).</summary>
        private void BuildUpgradeRow(VisualElement sheet, UpgradeRow r, int index, BuyAmount amount, Ship waiting)
        {
            var row = Add(sheet, "upgrade-row row-dim");
            row.name = "upgrade-row-" + index;

            var open = Add(row, "upgrade-open");
            open.name = "upgrade-open-" + index;
            open.AddManipulator(new Clickable(() =>
            {
                AudioDirector.Fx(Sfx.Tap);
                if (r.Hauler) _app.SetTab(Tab.Fleet);
                else
                {
                    _app.FocusBody(r.BodyId);
                    _app.SelectSlot(r.Slot);
                }
            }));

            Facility facility = null;
            Ship ship = null;
            if (r.Hauler) ship = G.FindShip(r.ShipId);
            else
            {
                var colony = G.FindColony(r.ColonyId);
                facility = colony != null ? G.FindFacility(colony, r.Slot) : null;
            }
            if (facility == null && ship == null) return;

            var icon = HudIcons.Make(r.Hauler ? IconId.Ship : FacilityIcon(facility.Type), 48f, HudSkin.Teal, IconTealAccent);
            icon.AddToClassList("upgrade-icon");
            icon.pickingMode = PickingMode.Ignore;
            open.Add(icon);
            var words = Add(open, "upgrade-words");
            words.pickingMode = PickingMode.Ignore;

            Ladder ladder;
            bool hasLadder;
            Route route = null;
            if (r.Hauler)
            {
                Text(words, Strings.F("hud.upgrades.hauler", r.HaulerNumber, ship.Level), "h2 upgrade-title");
                route = G.FindRouteByShip(r.ShipId);
                if (route == null) Text(words, Strings.T("hud.upgrades.no_route"), "sub warn upgrade-where");
                else Text(words, G.LocName(route.FromLoc), "sub upgrade-where");
                hasLadder = HaulerLadder(r.ShipId, out ladder);
            }
            else
            {
                Text(words, Strings.F("hud.upgrades.facility", Strings.FacilityName(facility.Type), facility.Level), "h2 upgrade-title");
                Text(words, G.BodyName(r.BodyId), "sub upgrade-where");
                hasLadder = FacilityLadder(r.ColonyId, r.Slot, out ladder);
            }
            if (hasLadder) BuildLadder(words, ladder, false);

            var q = r.Hauler ? G.QuoteHaulerBuy(r.ShipId, amount) : G.QuoteFacilityBuy(r.ColonyId, r.Slot, amount);
            // The hauler waiting for its first launch is launched, not upgraded (as on its Fleet card).
            bool launchOnly = r.Hauler && waiting != null && waiting.Id == r.ShipId;
            if (q.Levels <= 0 || launchOnly)
            {
                // At the top of the ladder: no button. A kind without a ladder (a Depot) still says so.
                if (q.Levels <= 0 && !hasLadder) Text(words, Strings.T("hud.ladder.top"), "ladder-text");
                return;
            }

            var shown = q;
            QuoteView buy;
            if (r.Hauler)
            {
                int shipId = r.ShipId, number = r.HaulerNumber;
                buy = QuoteButton(row, "upgrade-buy-" + index, "btn-amber btn-small upgrade-buy", false, () => BuyHaulerLevels(shipId, shown.TargetLevel, number));
            }
            else
            {
                int colonyId = r.ColonyId, slot = r.Slot;
                buy = QuoteButton(row, "upgrade-buy-" + index, "btn-amber btn-small upgrade-buy", false,
                                  () => _app.Run(G.UpgradeFacilityTo(colonyId, slot, shown.TargetLevel, Now), Sfx.Buy));
            }
            ShowQuote(buy, UpgradeBuyTitle(r, q), q);
            bool ok = UpgradeGate(r) && q.Affordable;
            buy.Button.SetEnabled(ok);
            // Lit only when it can be paid and is worth something now; the button follows the price alone.
            bool worth = r.Value > 0;
            row.EnableInClassList("row-affordable", ok && worth);
            row.EnableInClassList("row-dim", !(ok && worth));
            bool lit = ok, kindChanged = false;
            _live.Add(() =>
            {
                var now = r.Hauler ? G.QuoteHaulerBuy(r.ShipId, amount) : G.QuoteFacilityBuy(r.ColonyId, r.Slot, amount);
                if (now.Levels <= 0)
                {
                    if (!kindChanged) { kindChanged = true; _app.StructureVersion++; }
                    return;
                }
                if (!SameQuote(now, shown))
                {
                    shown = now;
                    ShowQuote(buy, UpgradeBuyTitle(r, now), now);
                }
                bool can = UpgradeGate(r) && now.Affordable;
                SetEnabledLive(buy.Button, can);
                UpdateQuoteShort(buy);
                if (can == lit) return;
                lit = can;
                row.EnableInClassList("row-affordable", can && worth);
                row.EnableInClassList("row-dim", !(can && worth));
            });
        }

        /// <summary>
        /// A row's buy button says what a tap buys: the breakpoint it reaches ("To Twin Drills"),
        /// or the level it ends on ("To Lv 8"), so x1, Next and Max read differently on the row.
        /// </summary>
        private string UpgradeBuyTitle(UpgradeRow r, Game.BuyQuote q)
        {
            if (r.Hauler)
            {
                var ship = G.FindShip(r.ShipId);
                int hbp = ship != null ? G.NextHaulerBreakpoint(ship.Level) : 0;
                if (hbp > 0 && q.TargetLevel >= hbp) return Strings.F("hud.buy.to_breakpoint", Strings.HaulerBreakpointName(hbp));
                return Strings.F("hud.upgrades.buy_to", q.TargetLevel);
            }
            var c = G.FindColony(r.ColonyId);
            var f = c != null ? G.FindFacility(c, r.Slot) : null;
            int bp = f != null ? G.NextFacilityBreakpoint(f.Type, G.FacilityLevelPaid(r.ColonyId, r.Slot)) : 0;
            if (bp > 0 && q.TargetLevel >= bp) return Strings.F("hud.buy.to_breakpoint", Strings.BreakpointName(f.Type, bp));
            return Strings.F("hud.upgrades.buy_to", q.TargetLevel);
        }

        /// <summary>What besides the price a row's buy needs: a hauler upgrade waits for the first colony (as on the Fleet card).</summary>
        private bool UpgradeGate(UpgradeRow r) { return !r.Hauler || HasColony(); }

        // ------------------------------------------------------------------ badge and per frame

        /// <summary>
        /// Rows whose next single level can be paid now, with the Fleet card's gates for haulers;
        /// with <paramref name="earning"/> only those that add credits now. Allocates nothing.
        /// </summary>
        private int CountAffordableUpgrades(bool earning)
        {
            int n = 0;
            foreach (var c in G.State.Colonies)
                foreach (var f in c.Facilities)
                    if (f.Level >= 1 && G.QuoteFacilityUpgrade(c.Id, f.Slot, 1).Affordable
                        && (!earning || UpgradeValue.EarnsCredits(UpgradeValue.PerCredit(G, c.Id, f.Slot, 1)))) n++;
            if (!HasColony()) return n;
            var waiting = G.LaunchableHauler();
            foreach (var s in G.State.Ships)
            {
                if (s.Role != ShipRole.Hauler || (waiting != null && waiting.Id == s.Id)) continue;
                if (G.QuoteHaulerUpgrade(s.Id, 1).Affordable && (!earning || UpgradeValue.EarnsCredits(UpgradeValue.PerCreditHauler(G, s.Id, 1)))) n++;
            }
            return n;
        }

        /// <summary>True while the Colonies tab's button is hidden (a staged reveal); it never is today (Hud.Reveal).</summary>
        private bool ColoniesTabHidden()
        {
            var b = _tabButtons[(int)Tab.Colonies];
            return b != null && (b.style.display == DisplayStyle.None || b.resolvedStyle.display == DisplayStyle.None);
        }

        /// <summary>
        /// One of the _always actions, while the Upgrades view is open: a guide target among the
        /// colony cards puts the list back (so the guide finds it), and a new set of facilities or
        /// haulers (a construction finished, a hauler bought) rebuilds the view once.
        /// </summary>
        private void UpdateUpgradesView()
        {
            if (_app == null || _app.Game == null || _app.Tab != Tab.Colonies || _coloniesSegment != ColoniesSegment.Upgrades) return;
            // A rebuild is on its way anyway.
            if (_builtVersion != _app.StructureVersion) return;
            // Only when the view was not the player's own pick: a tap on Upgrades always shows it.
            string target = GuideButtonNow;
            if (!_coloniesSegmentChosen && target != null && target.StartsWith("colony-open-", StringComparison.Ordinal))
            {
                _coloniesSegment = ColoniesSegment.List;
                _app.StructureVersion++;
                return;
            }
            long sig;
            int count;
            UpgradeSignature(out sig, out count);
            if (sig != _upgradeRowsSig || count != _upgradeRowsCount || !ReferenceEquals(_upgradeRowsGame, G)) _app.StructureVersion++;
        }
    }
}
