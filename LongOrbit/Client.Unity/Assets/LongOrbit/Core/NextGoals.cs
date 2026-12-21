using System;
using System.Collections.Generic;
using System.Globalization;

namespace LongOrbit.Core
{
    /// <summary>What a Next strip goal asks the player to do.</summary>
    public enum NextGoalKind
    {
        /// <summary>Nothing to suggest ("All caught up", or the open horizon).</summary>
        None = 0,
        /// <summary>The current authored contract.</summary>
        Contract,
        /// <summary>The current endless commission.</summary>
        Commission,
        /// <summary>A kind of facility no colony has yet.</summary>
        Build,
        /// <summary>The next level of a built facility.</summary>
        Upgrade,
        /// <summary>Buy another hauler.</summary>
        Hauler,
        /// <summary>Give an idle hauler a route.</summary>
        HaulerRoute,
        /// <summary>The next level of a hauler.</summary>
        HaulerUpgrade,
        /// <summary>Buy another scout.</summary>
        Scout,
        /// <summary>Send the scout to survey a world.</summary>
        Survey,
        /// <summary>Found an outpost on a surveyed world.</summary>
        Outpost,
        /// <summary>Grow a colony to the next tier.</summary>
        Tier,
        /// <summary>Start a research project.</summary>
        Research,
        /// <summary>The Jump Drive research, the first long goal of a new game.</summary>
        JumpDrive,
        /// <summary>The next command station level.</summary>
        Station,
        /// <summary>Send an expedition to a new star system.</summary>
        Jump,
        /// <summary>The next stage of a megaproject.</summary>
        Megaproject,
        /// <summary>The next Expansion, once every megaproject is complete (v0.31.0).</summary>
        Expansion,
        /// <summary>Climb all: every next tier the empire can afford, in one press (v0.31.0).</summary>
        ClimbAll,
    }

    /// <summary>
    /// One goal of the Next strip (v0.28.0): what to do, what it costs, how long until it can be
    /// done, and where in the HUD it is done. Built by <see cref="NextGoals"/>; presentation only.
    /// </summary>
    public sealed class NextGoal
    {
        public NextGoalKind Kind;
        /// <summary>One line from the string table (next.goal.*).</summary>
        public string Title;
        /// <summary>The price in display units (150 credits, 20 alloy, 145 data), 0 when free.</summary>
        public long Credits, Alloy, Data;
        /// <summary>Seconds until it can be done at the current rates: 0 now, -1 unknown (no income for what is short, or no estimate).</summary>
        public long EtaSeconds = -1;
        /// <summary>It can be done (or claimed) now.</summary>
        public bool Ready;
        /// <summary>The bottom tab it is done in ("map", "colonies", "fleet", "research", "command"), or null.</summary>
        public string Tab;
        public int BodyId = -1, Slot = -1, ShipId = -1, StarIndex = -1, MegaprojectId = -1, ResearchId = -1, ColonyId = -1;
        /// <summary>The level, tier, stage or contract index the goal reaches; -1 when none.</summary>
        public int Level = -1;
        /// <summary>A count when the goal was proposed (haulers or scouts owned), for <see cref="NextGoals.IsDone"/>; -1 when unused.</summary>
        public long Baseline = -1;
        public FacilityType Facility = FacilityType.None;
        /// <summary>Contract or commission progress in display units.</summary>
        public long Done, Goal;
        /// <summary>A contract's or commission's reward (display units), for the Claim line.</summary>
        public long RewardCredits, RewardData;
        /// <summary>The world the goal is about ("Ellun"), shown on the ETA line so the title stays short; null when none.</summary>
        public string Place;
        /// <summary>
        /// A preview: the step after the current contract (the contract's title), shown on the ETA line
        /// ("After First Light") in place of an ETA; such a goal is never Ready. Null for a goal open now.
        /// </summary>
        public string After;
        /// <summary>For a contract or commission: its bare title, for "Done: First Light". Null for the other goals (the title is used).</summary>
        public string Name;
        /// <summary>
        /// When <see cref="EtaSeconds"/> is -1 for a price or a commission: the resource that is short with
        /// nothing coming in (credits, data, alloy or ore), so the HUD can say what is missing. Null otherwise.
        /// </summary>
        public Res? Short;

        /// <summary>True when the goal has a price.</summary>
        public bool HasCost { get { return Credits > 0 || Alloy > 0 || Data > 0; } }

        private string _key;

        /// <summary>
        /// Identity: the kind, every target and the baseline count, without the title, price or ETA. Two goals with the
        /// same key are the same goal, so a changed key with <see cref="NextGoals.IsDone"/> true
        /// means the goal was reached, and a changed key without it means it was replaced.
        /// </summary>
        /// <remarks>Built on first use and kept: the fields it reads are set when the goal is made and never change after.</remarks>
        public string Key
        {
            get
            {
                if (_key != null) return _key;
                _key = string.Join(":", new[]
                {
                    Kind.ToString(), N(BodyId), N(Slot), N(ShipId), N(StarIndex), N(MegaprojectId), N(ResearchId), N(ColonyId), N(Level), Baseline.ToString(CultureInfo.InvariantCulture), Facility.ToString(),
                });
                return _key;
            }
        }

        private static string N(int v) { return v.ToString(CultureInfo.InvariantCulture); }

        public override string ToString() { return Key + " \"" + Title + "\" eta " + EtaSeconds + (Ready ? " ready" : ""); }
    }

    /// <summary>The three goals of the Next strip. None of them is ever null.</summary>
    public sealed class NextGoalSet
    {
        public NextGoal Now, Soon, Horizon;
    }

    /// <summary>
    /// Picks the Next strip's three goals (v0.28.0) from the game state and the economy plan:
    ///
    /// Now (under about two minutes): during the guided contracts (index below
    /// <see cref="GuidedContracts"/>) the current contract, which is what the first-session guide
    /// works on, so Now and the guide agree. Its title is the action that moves the contract on
    /// ("Survey Ellun", "Build a Generator"), or "Claim First Light" once it is ready, and its
    /// progress goes on the ETA line; that action is then not offered again in Soon or Horizon.
    /// After them Now is the best quick action: a hauler for an
    /// idle route first, then the best return on credits among the income upgrades that are
    /// affordable within two minutes, then a free survey, then any other action within two
    /// minutes. (The later authored contracts stay on the quest pill.)
    ///
    /// Soon (about 5 to 30 minutes): the current commission once the authored contracts are done;
    /// before that the best action that is not Now, with its ETA from <see cref="IncomeView"/>.
    ///
    /// Horizon (hours to days): the Jump Drive until it is researched, then the nearest of the next
    /// star system, the next station level, a megaproject stage and a colony tier.
    ///
    /// v0.31.0: Now offers Climb all (every next tier the empire can afford) once it buys three tiers
    /// or more and no guided contract is due, after an idle hauler's route and a hauler for a
    /// colony whose haulers are full. Horizon offers the next Expansion once they are open, and a
    /// colony whose power is short past level 10 (Game.PowerShortAfterPaid) gets its Generator's next
    /// tier as the Horizon, ahead of its producers, whose extra output would only be throttled (they
    /// count no gain while it lasts). The station's goal names its sale step where it has one
    /// ("Station Lv 10: sales x2"). A ladder breakpoint (Lv 15, 20, 25) adds half the output
    /// (GameConfig.LadderBreakpointPermille) where v0.29's doubled it; its cargo still doubles.
    ///
    /// Pure and read-only: it reads the state, the plan and the Game's queries and never calls a
    /// command. The same state gives the same goals. A goal whose HUD tab is hidden (the
    /// <c>tabShown</c> predicate says no) is passed over for the next candidate, and goals whose
    /// button is held back by the HUD (megaprojects before station level 6, colony tiers before
    /// any alloy is delivered) are not offered at all.
    /// </summary>
    public static class NextGoals
    {
        /// <summary>Contracts below this index are guided (the same number as Client's Guide.GuidedContracts; a test keeps them equal).</summary>
        public const int GuidedContracts = 10;

        public const long NowSeconds = 120;
        public const long SoonMaxSeconds = 1800;

        public const string TabMap = "map", TabColonies = "colonies", TabFleet = "fleet", TabResearch = "research", TabCommand = "command";

        /// <summary>The three goals. <paramref name="tabShown"/> answers for a tab id ("research"); null means every tab is shown.</summary>
        public static NextGoalSet Pick(Game g, Predicate<string> tabShown = null)
        {
            return Pick(g, IncomeView.Measure(g), tabShown);
        }

        /// <summary>As <see cref="Pick(Game,Predicate{string})"/>, with rates already measured.</summary>
        public static NextGoalSet Pick(Game g, IncomeRates rates, Predicate<string> tabShown)
        {
            var set = new NextGoalSet();
            if (g == null) { set.Now = Empty(); set.Soon = Empty(); set.Horizon = HorizonNone(); return set; }
            if (rates == null) rates = IncomeRates.Zero;
            var used = new HashSet<string>(StringComparer.Ordinal);
            var actions = Actions(g, rates, tabShown);

            // Now.
            if (!g.InCommissions && g.State.ContractIndex < GuidedContracts)
            {
                set.Now = ContractGoal(g, rates);
                if (set.Now.Kind == NextGoalKind.Contract)
                {
                    if (set.Now.Ready) set.Now.Title = Strings.F("next.goal.claim", set.Now.Name);
                    else
                    {
                        // The action that moves the contract on gives Now its words; it is not offered twice.
                        var step = GuidedStep(g, rates, tabShown, actions);
                        if (step != null)
                        {
                            set.Now.Title = step.Title;
                            set.Now.Place = step.Place;
                            used.Add(step.Key);
                            foreach (var a in actions)
                                if (a.Goal.Kind == step.Kind && a.Goal.Facility == step.Facility) used.Add(a.Goal.Key);
                        }
                    }
                }
            }
            else set.Now = PickNowOrClimb(g, rates, tabShown, actions, used) ?? Empty();
            used.Add(set.Now.Key);

            // Soon. In the guided contracts, with nothing else to do yet, a look at what comes after the
            // current contract (the outpost while the first survey flies), rather than an empty slot.
            if (g.InCommissions) set.Soon = ContractGoal(g, rates);
            else set.Soon = PickSoon(actions, used)
                            ?? (g.State.ContractIndex < GuidedContracts ? Preview(g, rates, tabShown, actions, used) : null)
                            ?? Empty();
            used.Add(set.Soon.Key);

            // Horizon.
            set.Horizon = PickHorizon(Horizons(g, rates, tabShown), used) ?? HorizonNone();
            return set;
        }

        /// <summary>Every goal on offer, actions first and then the long goals, before picking. For tools and checks.</summary>
        public static List<NextGoal> All(Game g, IncomeRates rates, Predicate<string> tabShown)
        {
            var all = new List<NextGoal>();
            if (g == null) return all;
            if (rates == null) rates = IncomeRates.Zero;
            foreach (var a in Actions(g, rates, tabShown)) all.Add(a.Goal);
            all.AddRange(Horizons(g, rates, tabShown));
            return all;
        }

        // ------------------------------------------------------------------ picking

        /// <summary>The order actions are offered in when their ETAs tie or their return is unknown.</summary>
        private static int Priority(NextGoalKind kind)
        {
            switch (kind)
            {
                case NextGoalKind.HaulerRoute: return 0;
                case NextGoalKind.Hauler: return 1;
                case NextGoalKind.Upgrade: return 2;
                case NextGoalKind.HaulerUpgrade: return 3;
                case NextGoalKind.Survey: return 4;
                case NextGoalKind.Build: return 5;
                case NextGoalKind.Outpost: return 6;
                case NextGoalKind.Research: return 7;
                case NextGoalKind.Scout: return 8;
                default: return 9;
            }
        }

        private sealed class Candidate
        {
            public NextGoal Goal;
            /// <summary>Estimated extra internal credits per second, 0 when unknown.</summary>
            public long Gain;
            public int Order;
        }

        /// <summary>Better return on credits first (gain per credit), then lower priority number, then list order.</summary>
        private static int ByReturn(Candidate a, Candidate b)
        {
            double ra = a.Goal.Credits > 0 ? (double)a.Gain / a.Goal.Credits : (a.Gain > 0 ? double.MaxValue : 0);
            double rb = b.Goal.Credits > 0 ? (double)b.Gain / b.Goal.Credits : (b.Gain > 0 ? double.MaxValue : 0);
            if (ra != rb) return rb.CompareTo(ra);
            int pa = Priority(a.Goal.Kind), pb = Priority(b.Goal.Kind);
            if (pa != pb) return pa.CompareTo(pb);
            return a.Order.CompareTo(b.Order);
        }

        private static bool Within(NextGoal goal, long seconds) { return goal.EtaSeconds >= 0 && goal.EtaSeconds <= seconds; }

        private static NextGoal PickNow(List<Candidate> actions, HashSet<string> used)
        {
            var open = Open(actions, used);
            // 1. A hauler standing idle: free, and income at once.
            foreach (var a in open) if (a.Goal.Kind == NextGoalKind.HaulerRoute) return a.Goal;
            // 2. The best income upgrade that can be paid within two minutes.
            var income = new List<Candidate>();
            foreach (var a in open) if (a.Gain > 0 && Within(a.Goal, NowSeconds)) income.Add(a);
            if (income.Count > 0) { income.Sort(ByReturn); return income[0].Goal; }
            // 3. A free survey, then anything else within two minutes, in priority order.
            foreach (var a in open) if (a.Goal.Kind == NextGoalKind.Survey) return a.Goal;
            var quick = new List<Candidate>();
            foreach (var a in open) if (Within(a.Goal, NowSeconds)) quick.Add(a);
            if (quick.Count > 0) { quick.Sort(ByPriority); return quick[0].Goal; }
            // 4. Nothing that quick: the soonest, then the first.
            return Soonest(open);
        }

        /// <summary>Climb all takes Now when it buys this many tiers or more (v0.31.0).</summary>
        public const int ClimbNowTiers = 3;

        /// <summary>
        /// Now outside the guided contracts (v0.31.0): an idle hauler's route, then a hauler for a
        /// colony whose haulers are full, then Climb all when it buys three tiers or more, then the
        /// best quick action (PickNow).
        /// </summary>
        private static NextGoal PickNowOrClimb(Game g, IncomeRates rates, Predicate<string> tabShown, List<Candidate> actions, HashSet<string> used)
        {
            var open = Open(actions, used);
            foreach (var a in open) if (a.Goal.Kind == NextGoalKind.HaulerRoute) return a.Goal;
            foreach (var a in open) if (a.Goal.Kind == NextGoalKind.Hauler && a.Gain > 0 && Within(a.Goal, NowSeconds)) return a.Goal;
            var climb = ClimbGoal(g, tabShown);
            if (climb != null && !used.Contains(climb.Key)) return climb;
            return PickNow(actions, used);
        }

        /// <summary>
        /// Climb all as a goal (v0.31.0), when it buys at least ClimbNowTiers tiers and the climb past
        /// 10 has begun (Game.ClimbAllOpen: the opening keeps its gain-ranked named goals); null otherwise.
        /// </summary>
        private static NextGoal ClimbGoal(Game g, Predicate<string> tabShown)
        {
            if (!Shown(tabShown, TabColonies) || !g.ClimbAllOpen()) return null;
            var q = g.QuoteClimbAll();
            if (q.Tiers < ClimbNowTiers) return null;
            return new NextGoal
            {
                Kind = NextGoalKind.ClimbAll, Title = Strings.F("next.goal.climb", q.Tiers), Tab = TabColonies,
                Credits = q.Credits, Alloy = q.Alloy, EtaSeconds = 0, Ready = true, Baseline = PaidLevels(g),
            };
        }

        /// <summary>Every level paid for across the empire (facilities with their queued levels, and haulers): Climb all is done once it rises.</summary>
        private static long PaidLevels(Game g)
        {
            long n = 0;
            foreach (var c in g.State.Colonies)
                foreach (var f in c.Facilities) n += g.FacilityLevelPaid(c.Id, f.Slot);
            foreach (var s in g.State.Ships) if (s.Role == ShipRole.Hauler) n += s.Level;
            return n;
        }

        private static NextGoal PickSoon(List<Candidate> actions, HashSet<string> used)
        {
            var open = Open(actions, used);
            foreach (var a in open) if (a.Goal.Kind == NextGoalKind.HaulerRoute) return a.Goal;
            var income = new List<Candidate>();
            foreach (var a in open) if (a.Gain > 0 && Within(a.Goal, SoonMaxSeconds)) income.Add(a);
            if (income.Count > 0) { income.Sort(ByReturn); return income[0].Goal; }
            var reachable = new List<Candidate>();
            foreach (var a in open) if (Within(a.Goal, SoonMaxSeconds)) reachable.Add(a);
            if (reachable.Count > 0) { reachable.Sort(ByPriority); return reachable[0].Goal; }
            return Soonest(open);
        }

        private static int ByPriority(Candidate a, Candidate b)
        {
            int pa = Priority(a.Goal.Kind), pb = Priority(b.Goal.Kind);
            if (pa != pb) return pa.CompareTo(pb);
            return a.Order.CompareTo(b.Order);
        }

        private static List<Candidate> Open(List<Candidate> actions, HashSet<string> used)
        {
            var open = new List<Candidate>();
            foreach (var a in actions) if (!used.Contains(a.Goal.Key)) open.Add(a);
            return open;
        }

        private static NextGoal Soonest(List<Candidate> open)
        {
            Candidate best = null;
            foreach (var a in open)
            {
                if (a.Goal.EtaSeconds < 0) continue;
                if (best == null || a.Goal.EtaSeconds < best.Goal.EtaSeconds) best = a;
            }
            if (best != null) return best.Goal;
            if (open.Count == 0) return null;
            var sorted = new List<Candidate>(open);
            sorted.Sort(ByPriority);
            return sorted[0].Goal;
        }

        private static NextGoal PickHorizon(List<NextGoal> horizons, HashSet<string> used)
        {
            var open = new List<NextGoal>();
            foreach (var h in horizons) if (!used.Contains(h.Key)) open.Add(h);
            if (open.Count == 0) return null;
            // The Jump Drive leads until it is researched: it is what the opening builds towards.
            foreach (var h in open) if (h.Kind == NextGoalKind.JumpDrive) return h;
            // v0.31.0: a colony short of power past 10 needs its Generator's next tier before anything else there.
            foreach (var h in open) if (h.Kind == NextGoalKind.Upgrade && h.Facility == FacilityType.Generator) return h;
            NextGoal best = null;
            foreach (var h in open)
            {
                if (h.EtaSeconds < 0) continue;
                if (best == null || h.EtaSeconds < best.EtaSeconds) best = h;
            }
            return best ?? open[0];
        }

        // ------------------------------------------------------------------ candidates

        private static bool Shown(Predicate<string> tabShown, string tab) { return tab == null || tabShown == null || tabShown(tab); }

        private static void Offer(List<Candidate> list, Predicate<string> tabShown, NextGoal goal, long gain)
        {
            if (goal == null || !Shown(tabShown, goal.Tab)) return;
            list.Add(new Candidate { Goal = goal, Gain = Math.Max(0, gain), Order = list.Count });
        }

        /// <summary>Every action on offer now, in a fixed order (the order breaks ties).</summary>
        /// <summary>
        /// Every action on offer now with the gain the ranking gives it (internal credits per second),
        /// by goal key, for the tests: the gains are otherwise only seen through the order of the picks.
        /// </summary>
        internal static List<KeyValuePair<string, long>> CandidateGains(Game g, IncomeRates rates)
        {
            var gains = new List<KeyValuePair<string, long>>();
            foreach (var c in Actions(g, rates, null)) gains.Add(new KeyValuePair<string, long>(c.Goal.Key, c.Gain));
            return gains;
        }

        private static List<Candidate> Actions(Game g, IncomeRates rates, Predicate<string> tabShown)
        {
            var list = new List<Candidate>();
            var s = g.State;
            var plan = g.Plan;

            // Idle haulers, when some colony makes something to carry.
            Colony producer = null;
            foreach (var c in s.Colonies)
                foreach (var f in c.Facilities)
                    if (f.Level > 0 && (f.Type == FacilityType.Extractor || f.Type == FacilityType.Refinery)) { if (producer == null) producer = c; }
            var launchable = g.LaunchableHauler();
            if (producer != null)
                foreach (var ship in s.Ships)
                    if (ship.Role == ShipRole.Hauler && g.FindRouteByShip(ship.Id) == null)
                    {
                        // v0.29.0: the starting hauler waiting for its first launch is launched, not routed (as the guide says).
                        bool launch = launchable != null && launchable.Id == ship.Id;
                        Offer(list, tabShown, new NextGoal
                        {
                            Kind = NextGoalKind.HaulerRoute, Title = Strings.T(launch ? "next.goal.launch" : "next.goal.hauler_route"),
                            Tab = TabFleet, ShipId = ship.Id, ColonyId = producer.Id, BodyId = producer.BodyId, EtaSeconds = 0, Ready = true,
                        }, 0);
                        break;
                    }

            // Ore piling up on a colony: its haulers are the bottleneck.
            long orePrice = g.MarketPrice(Res.Ore);
            Colony capped = null;
            long cappedSurplus = 0;
            foreach (var c in s.Colonies)
            {
                long surplus = OreSurplus(g, c);
                if (surplus > cappedSurplus) { capped = c; cappedSurplus = surplus; }
            }
            int haulers = g.CountHaulers();
            if (capped != null && haulers >= 1 && haulers < g.MaxHaulers())
            {
                long credits = g.Config.HaulerBuyCredits(haulers), alloy = g.Config.HaulerBuyAlloy(haulers);
                long carry = g.RouteRate(1, Res.Ore, capped.Id, 0);
                Offer(list, tabShown, Priced(g, rates, new NextGoal
                {
                    Kind = NextGoalKind.Hauler, Title = Strings.T("next.goal.hauler"), Tab = TabFleet,
                    Credits = credits, Alloy = alloy, Baseline = haulers, ColonyId = capped.Id,
                }), PerSecond(Math.Min(cappedSurplus, carry), orePrice));
            }
            // ... or, with every hauler slot taken, a faster hauler on that colony's busiest route.
            if (capped != null && haulers >= g.MaxHaulers())
            {
                Ship best = null;
                long bestRate = 0;
                foreach (var r in s.Routes)
                {
                    if (r.FromLoc != capped.Id || r.Resource != Res.Ore) continue;
                    var ship = g.FindShip(r.ShipId);
                    if (ship == null || ship.Level >= g.Config.HaulerMaxLevel) continue;
                    var rp = plan != null ? plan.FindRouteByShip(ship.Id) : null;
                    long rate = rp != null ? rp.Rate : 0;
                    if (best == null || rate > bestRate) { best = ship; bestRate = rate; }
                }
                if (best != null)
                {
                    int target = best.Level + 1;
                    long cap0 = g.Config.HaulerCapacity(best.Level), cap1 = g.Config.HaulerCapacity(target);
                    long extra = cap0 > 0 ? bestRate * (cap1 - cap0) / cap0 : 0;
                    Offer(list, tabShown, Priced(g, rates, new NextGoal
                    {
                        Kind = NextGoalKind.HaulerUpgrade, Title = Strings.F("next.goal.hauler_upgrade", target), Tab = TabFleet,
                        Credits = g.Config.HaulerUpgradeCredits(target), Alloy = g.Config.HaulerUpgradeAlloy(target),
                        ShipId = best.Id, Level = target, ColonyId = capped.Id,
                    }), PerSecond(Math.Min(cappedSurplus, extra), orePrice));
                }
            }

            // Upgrades of the income buildings: the cheapest per colony and kind. v0.31.0: in a colony
            // short of power past 10 the producers' extra output would be throttled, so the colony's
            // Generator carries their best gain and ranks above them.
            foreach (var c in s.Colonies)
            {
                int from = list.Count;
                Upgrade(list, tabShown, g, rates, c, FacilityType.Extractor);
                Upgrade(list, tabShown, g, rates, c, FacilityType.Refinery);
                Upgrade(list, tabShown, g, rates, c, FacilityType.Harvester);
                if (!PowerShortPastLadder(g, c)) continue;
                long best = 0;
                for (int i = from; i < list.Count; i++)
                {
                    best = Math.Max(best, list[i].Gain);
                    list[i].Gain = 0;
                }
                var generator = GeneratorGoal(g, rates, c, false);
                if (generator != null) Offer(list, tabShown, generator, Math.Max(1, best));
            }

            // A free survey.
            var scout = g.IdleScout();
            int unsurveyed = UnsurveyedBody(g);
            if (scout != null && unsurveyed >= 0)
                Offer(list, tabShown, new NextGoal
                {
                    Kind = NextGoalKind.Survey, Title = Strings.F("next.goal.survey", g.BodyName(unsurveyed)), Tab = TabMap,
                    BodyId = unsurveyed, EtaSeconds = 0, Ready = true,
                }, 0);

            // A kind of building nobody has yet; a Generator where power is short.
            foreach (var kind in new[] { FacilityType.Generator, FacilityType.Extractor, FacilityType.Refinery, FacilityType.Laboratory, FacilityType.Harvester })
                Offer(list, tabShown, MakeBuild(g, rates, kind, true), 0);

            // A new outpost on a surveyed world.
            if (s.Colonies.Count < g.MaxColonies())
            {
                int open = SettleableBody(g);
                if (open >= 0)
                    Offer(list, tabShown, Priced(g, rates, new NextGoal
                    {
                        Kind = NextGoalKind.Outpost, Title = Strings.F("next.goal.outpost", g.BodyName(open)), Tab = TabMap, BodyId = open,
                        Credits = g.Config.OutpostCostCredits(s.Colonies.Count), Alloy = g.Config.OutpostCostAlloy(s.Colonies.Count),
                    }), 0);
            }

            // Research, when a laboratory is working and nothing is under way.
            if (g.ActiveResearch() == null && rates.DataPerSecond > 0)
            {
                ResearchDef cheapest = null;
                foreach (var def in g.Config.Research)
                {
                    var rs = g.FindResearch(def.Id);
                    if (rs == null || rs.Status != ResearchStatus.NotStarted || !g.ResearchAvailable(def)) continue;
                    if (cheapest == null || def.CostData < cheapest.CostData || (def.CostData == cheapest.CostData && def.CostAlloy < cheapest.CostAlloy)) cheapest = def;
                }
                if (cheapest != null) Offer(list, tabShown, ResearchGoal(g, rates, cheapest), 0);
            }

            // Another scout, when the only one is busy and worlds wait, once a colony earns: during the
            // first survey flight the credits belong to the outpost and its first buildings.
            if (scout == null && unsurveyed >= 0 && g.CountScouts() < g.MaxScouts() && s.Colonies.Count > 0 && rates.CreditsPerSecond > 0)
                Offer(list, tabShown, Priced(g, rates, new NextGoal
                {
                    Kind = NextGoalKind.Scout, Title = Strings.T("next.goal.scout"), Tab = TabFleet,
                    Credits = g.ScoutBuyCredits(), Alloy = g.ScoutBuyAlloy(), Baseline = g.CountScouts(),
                }), 0);

            return list;
        }

        /// <summary>The long goals, in their order of preference.</summary>
        private static List<NextGoal> Horizons(Game g, IncomeRates rates, Predicate<string> tabShown)
        {
            var list = new List<NextGoal>();
            var s = g.State;

            // The Jump Drive: its own data price, with the ETA of the whole way there.
            if (!g.HasJumpDrive() && Shown(tabShown, TabResearch))
            {
                var def = g.Config.FindResearch(GameConfig.ResearchJumpDrive);
                var rs = g.FindResearch(GameConfig.ResearchJumpDrive);
                if (def != null && rs != null && rs.Status == ResearchStatus.NotStarted)
                {
                    long data = 0, alloy = 0;
                    PathCost(g, GameConfig.ResearchJumpDrive, new HashSet<int>(), ref data, ref alloy);
                    // The price of the whole way there (prerequisites included), so the title names a
                    // price that, once in hand, really starts the Jump Drive.
                    var goal = new NextGoal
                    {
                        Kind = NextGoalKind.JumpDrive, Title = Strings.F("next.goal.jump_drive", data), Tab = TabResearch,
                        ResearchId = def.Id, Alloy = alloy, Data = data,
                    };
                    goal.EtaSeconds = IncomeView.SecondsToAfford(g, rates, 0, alloy, data);
                    if (goal.EtaSeconds < 0) goal.Short = IncomeView.ShortWithNoIncome(g, rates, 0, alloy, data);
                    goal.Ready = g.ResearchAvailable(def) && g.ActiveResearch() == null && goal.EtaSeconds == 0;
                    list.Add(goal);
                }
            }

            // The nearest star system an expedition can reach.
            if (g.HasJumpDrive() && Shown(tabShown, TabMap))
            {
                var jump = JumpGoal(g, rates);
                if (jump != null) list.Add(jump);
            }

            // v0.31.0: a colony short of power past 10: its Generator's next tier (PickHorizon puts it first).
            if (Shown(tabShown, TabMap))
                foreach (var c in s.Colonies)
                {
                    if (!PowerShortPastLadder(g, c)) continue;
                    var generator = GeneratorGoal(g, rates, c, true);
                    if (generator != null) list.Add(generator);
                }

            // The next station level; v0.31.0: named after its sale step where it has one ("Station Lv 10: sales x2").
            int level = g.StationLevel();
            if (level < g.Config.StationMaxLevel && !g.StationUpgrading() && Shown(tabShown, TabCommand))
            {
                int saleNow = g.StationSalePermille(level), saleNext = g.StationSalePermille(level + 1);
                list.Add(Priced(g, rates, new NextGoal
                {
                    Kind = NextGoalKind.Station,
                    Title = saleNext != saleNow ? Strings.F("next.goal.station_sale", level + 1, SaleMultiple(saleNext)) : Strings.F("next.goal.station", level + 1),
                    Tab = TabCommand, Level = level + 1,
                    Credits = g.Config.StationUpgradeCredits(level + 1), Alloy = g.Config.StationUpgradeAlloy(level + 1),
                }));
            }

            // A megaproject stage, once the Command card for them is shown (station level 6).
            if (g.MegaprojectsUnlocked() && Shown(tabShown, TabCommand))
            {
                var active = g.ActiveMegaproject();
                foreach (var def in g.Config.Megaprojects)
                {
                    if (g.MegaprojectComplete(def.Id)) continue;
                    if (active != null && active.Id == def.Id) continue;
                    int stage = g.MegaNextStage(def.Id) + g.MegaStagesQueued(def.Id);
                    if (stage > def.StageCount) continue;
                    list.Add(Priced(g, rates, new NextGoal
                    {
                        Kind = NextGoalKind.Megaproject, Title = Strings.F("next.goal.megaproject", Strings.MegaprojectName(def.Id), stage),
                        Tab = TabCommand, MegaprojectId = def.Id, Level = stage,
                        Credits = g.MegaStageCredits(stage), Alloy = g.MegaStageAlloy(stage), Data = g.MegaStageData(stage),
                    }));
                    break;
                }
            }

            // v0.31.0: the next Expansion, once every megaproject is complete and none is under way.
            if (g.ExpansionsOpen() && s.ExpansionEndMs == 0 && s.ExpansionsDone < g.Config.ExpansionMax && Shown(tabShown, TabCommand))
                list.Add(Priced(g, rates, new NextGoal
                {
                    Kind = NextGoalKind.Expansion, Title = Strings.F("next.goal.expansion", s.ExpansionsDone + 1), Tab = TabCommand,
                    Level = s.ExpansionsDone + 1, Credits = g.ExpansionCredits(),
                }));

            // A colony tier, once the tier button is shown (alloy delivered, or a colony past tier 1).
            if (TierShown(g) && Shown(tabShown, TabMap))
            {
                Colony lowest = null;
                foreach (var c in s.Colonies)
                    if (c.Tier < g.Config.MaxTier && (lowest == null || c.Tier < lowest.Tier)) lowest = c;
                if (lowest != null)
                {
                    int tier = lowest.Tier + 1;
                    list.Add(Priced(g, rates, new NextGoal
                    {
                        Kind = NextGoalKind.Tier,
                        Title = Strings.F("next.goal.tier", g.BodyName(lowest.BodyId), Strings.T("tier." + tier.ToString(CultureInfo.InvariantCulture))),
                        Tab = TabMap, BodyId = lowest.BodyId, ColonyId = lowest.Id, Level = tier,
                        Credits = g.Config.TierCostCredits[tier], Alloy = g.Config.TierCostAlloy[tier],
                    }));
                }
            }
            return list;
        }

        /// <summary>A sale in permille as the HUD writes a multiple: "2", "2.2" (one decimal at most).</summary>
        internal static string SaleMultiple(long permille)
        {
            var inv = CultureInfo.InvariantCulture;
            return permille % 1000 == 0 ? (permille / 1000).ToString(inv) : (permille / 1000.0).ToString("0.#", inv);
        }

        /// <summary>
        /// True when a colony is short of power, now or once the levels already paid for are built
        /// (Game.PowerShortAfterPaid), and one of its producers is past the old ceiling
        /// (GameConfig.LadderFromLevel): the climb past 10 is what makes Generators a real dependency
        /// (v0.31.0). Below it a short colony keeps v0.29's goal, a new Generator (MakeBuild).
        /// </summary>
        private static bool PowerShortPastLadder(Game g, Colony c)
        {
            if (!g.PowerShortAfterPaid(c.Id)) return false;
            int from = g.Config.LadderFromLevel;
            foreach (var f in c.Facilities)
                if (f.Type != FacilityType.Generator && f.Type != FacilityType.Laboratory && g.FacilityLevelPaid(c.Id, f.Slot) > from) return true;
            return false;
        }

        /// <summary>
        /// A colony's Generator goal (v0.31.0): the Generator with the fewest levels paid for, to its
        /// next breakpoint (a whole tier, priced together) when <paramref name="tier"/>, else its next
        /// level. Null when it has none below its ceiling, or the levels cannot be quoted.
        /// </summary>
        private static NextGoal GeneratorGoal(Game g, IncomeRates rates, Colony c, bool tier)
        {
            FacilityDef def;
            if (!g.Config.Facilities.TryGetValue(FacilityType.Generator, out def)) return null;
            Facility pick = null;
            int pickPaid = 0;
            foreach (var f in c.Facilities)
            {
                if (f.Type != FacilityType.Generator || f.Level <= 0) continue;
                int paid = g.FacilityLevelPaid(c.Id, f.Slot);
                if (paid >= def.MaxLevel) continue;
                if (pick == null || paid < pickPaid || (paid == pickPaid && f.Slot < pick.Slot)) { pick = f; pickPaid = paid; }
            }
            if (pick == null) return null;
            int bp = g.NextFacilityBreakpoint(FacilityType.Generator, pickPaid);
            int target = tier && bp > pickPaid ? bp : pickPaid + 1;
            var q = g.QuoteFacilityUpgrade(c.Id, pick.Slot, target - pickPaid);
            if (q.Levels != target - pickPaid) return null;
            bool atBreakpoint = g.IsFacilityBreakpoint(FacilityType.Generator, target);
            return Priced(g, rates, new NextGoal
            {
                Kind = NextGoalKind.Upgrade,
                Title = atBreakpoint ? Strings.F("next.goal.breakpoint", Strings.BreakpointName(FacilityType.Generator, target), Strings.FacilityName(FacilityType.Generator), target)
                                     : Strings.F("next.goal.upgrade", Strings.FacilityName(FacilityType.Generator), target),
                Place = g.BodyName(c.BodyId),
                Tab = TabMap, BodyId = c.BodyId, ColonyId = c.Id, Slot = pick.Slot, Level = target, Facility = FacilityType.Generator,
                Credits = q.Credits, Alloy = q.Alloy,
            });
        }

        /// <summary>
        /// The HUD's rule for the Research tab (v0.28.0), apart from the guide pointing at it: a
        /// Laboratory anywhere (any level, or being built), research done or under way, or enough
        /// data for the cheapest project that can start (data only: a tab once shown never hides
        /// again because alloy was spent). The first survey's 15 data is less than any project
        /// costs, so the tab waits until the player can act there.
        /// </summary>
        public static bool ResearchShown(Game g)
        {
            foreach (var c in g.State.Colonies)
                foreach (var f in c.Facilities)
                    if (f.Type == FacilityType.Laboratory) return true;
            if (g.CountResearchDone() > 0 || g.ActiveResearch() != null) return true;
            long cheapest = long.MaxValue;
            foreach (var def in g.Config.Research)
                if (Startable(g, def) && def.CostData < cheapest) cheapest = def.CostData;
            return cheapest != long.MaxValue && g.State.ResearchData > 0 && g.State.ResearchData >= cheapest * Units.Data;
        }

        /// <summary>The HUD's rule for the Grow button (v0.28.0): any alloy delivered, or a colony past its first tier.</summary>
        public static bool TierShown(Game g)
        {
            if (g.State.Stats.AlloyDelivered > 0) return true;
            foreach (var c in g.State.Colonies) if (c.Tier > 1) return true;
            return false;
        }

        // ------------------------------------------------------------------ contracts

        private static NextGoal ContractGoal(Game g, IncomeRates rates)
        {
            var c = g.CurrentContract();
            if (c == null) return Empty();
            var p = c.Progress(g);
            long done = Math.Max(0, Math.Min(p[0], p[1])), goal = Math.Max(0, p[1]);
            bool ready = g.ContractReady();
            string title = Strings.ContractTitle(c);
            var result = new NextGoal
            {
                Kind = c.IsCommission ? NextGoalKind.Commission : NextGoalKind.Contract,
                Title = title, Name = title,
                Level = g.State.ContractIndex, Done = done, Goal = goal, Ready = ready,
                RewardCredits = c.RewardCredits, RewardData = c.RewardData,
                EtaSeconds = ready ? 0 : -1,
            };
            if (!ready && c.IsCommission)
            {
                result.EtaSeconds = CommissionEta(c, goal - done, rates);
                if (result.EtaSeconds < 0) result.Short = CommissionResource(c);
            }
            return result;
        }

        /// <summary>What a commission's counter counts.</summary>
        private static Res? CommissionResource(ContractDef c)
        {
            switch (c.TextKey)
            {
                case "commission.credits": return Res.Credits;
                case "commission.ore": return Res.Ore;
                case "commission.alloy": return Res.Alloy;
                case "commission.data": return Res.Data;
                default: return null;
            }
        }

        // ------------------------------------------------------------------ the guided contracts

        /// <summary>
        /// The action that moves the current guided contract on, as the first-session guide
        /// (Client's Guide) works it out, from the goals on offer or made here; null when the
        /// contract is waiting on something (a scout in flight, a refinery at work) or the action
        /// is not a Next goal (a colony focus).
        /// </summary>
        private static NextGoal GuidedStep(Game g, IncomeRates rates, Predicate<string> tabShown, List<Candidate> actions)
        {
            return GuidedStepAt(g, rates, tabShown, actions, g.State.ContractIndex);
        }

        /// <summary>
        /// The step after the current guided contract, as a preview: not Ready, with the current
        /// contract's title in <see cref="NextGoal.After"/>. During First Light that is the outpost on
        /// the world being surveyed (or about to be). Null when there is none, or it is already taken.
        /// </summary>
        private static NextGoal Preview(Game g, IncomeRates rates, Predicate<string> tabShown, List<Candidate> actions, HashSet<string> used)
        {
            var current = g.CurrentContract();
            if (current == null || current.IsCommission) return null;
            NextGoal next;
            if (g.State.ContractIndex == 0)
            {
                int body = -1;
                foreach (var m in g.State.Missions)
                    if (m.Kind == MissionKind.Survey && body < 0) body = m.TargetBodyId;
                if (body < 0) body = UnsurveyedBody(g);
                var b = body >= 0 ? g.FindBody(body) : null;
                next = b == null || g.FindColonyOnBody(body) != null || (b.Surveyed && !g.CanSettle(b)) || g.State.Colonies.Count >= g.MaxColonies() ? null
                     : Priced(g, rates, new NextGoal
                     {
                         Kind = NextGoalKind.Outpost, Title = Strings.F("next.goal.outpost", g.BodyName(body)), Tab = TabMap, BodyId = body,
                         Credits = g.Config.OutpostCostCredits(g.State.Colonies.Count), Alloy = g.Config.OutpostCostAlloy(g.State.Colonies.Count),
                     });
            }
            else next = GuidedStepAt(g, rates, tabShown, actions, g.State.ContractIndex + 1);
            if (next == null || used.Contains(next.Key) || !Shown(tabShown, next.Tab)) return null;
            next.After = Strings.ContractTitle(current);
            next.Ready = false;
            return next;
        }

        private static NextGoal GuidedStepAt(Game g, IncomeRates rates, Predicate<string> tabShown, List<Candidate> actions, int index)
        {
            NextGoal step;
            switch (index)
            {
                case 0: step = Find(actions, NextGoalKind.Survey); break;
                case 1: step = Find(actions, NextGoalKind.Outpost); break;
                case 2:
                    step = !HasFacility(g, FacilityType.Generator) ? MakeBuild(g, rates, FacilityType.Generator, false)
                         : !HasFacility(g, FacilityType.Extractor) ? MakeBuild(g, rates, FacilityType.Extractor, false)
                         : null;
                    break;
                case 3: step = HasRouteHome(g, Res.Ore) ? null : Find(actions, NextGoalKind.HaulerRoute); break;
                case 4: step = HasFacility(g, FacilityType.Refinery) ? null : MakeBuild(g, rates, FacilityType.Refinery, false); break;
                case 5:
                    step = HasRouteHome(g, Res.Alloy) ? null : Find(actions, NextGoalKind.HaulerRoute) ?? BuyHauler(g, rates);
                    break;
                case 6: step = g.ActiveResearch() != null ? null : ResearchGoal(g, rates, FirstResearch(g)); break;
                case 7: step = g.State.Colonies.Count < 2 ? Find(actions, NextGoalKind.Outpost) : null; break;
                case 8: step = g.ActiveResearch() != null ? null : ResearchGoal(g, rates, NextOnPath(g, GameConfig.ResearchJumpDrive, new HashSet<int>())); break;
                case 9:
                    step = g.HasJumpDrive() ? JumpGoal(g, rates)
                         : g.ActiveResearch() != null ? null
                         : ResearchGoal(g, rates, NextOnPath(g, GameConfig.ResearchJumpDrive, new HashSet<int>()));
                    break;
                default: step = null; break;
            }
            return step != null && Shown(tabShown, step.Tab) ? step : null;
        }

        private static NextGoal Find(List<Candidate> actions, NextGoalKind kind)
        {
            foreach (var a in actions) if (a.Goal.Kind == kind) return a.Goal;
            return null;
        }

        private static bool HasFacility(Game g, FacilityType kind)
        {
            foreach (var c in g.State.Colonies)
                foreach (var f in c.Facilities)
                    if (f.Type == kind) return true;
            return false;
        }

        private static bool HasRouteHome(Game g, Res cargo)
        {
            foreach (var r in g.State.Routes) if (r.Resource == cargo && r.ToLoc == 0 && r.FromLoc != 0) return true;
            return false;
        }

        private static NextGoal BuyHauler(Game g, IncomeRates rates)
        {
            int haulers = g.CountHaulers();
            if (haulers >= g.MaxHaulers()) return null;
            return Priced(g, rates, new NextGoal
            {
                Kind = NextGoalKind.Hauler, Title = Strings.T("next.goal.hauler"), Tab = TabFleet,
                Credits = g.Config.HaulerBuyCredits(haulers), Alloy = g.Config.HaulerBuyAlloy(haulers), Baseline = haulers,
            });
        }

        /// <summary>Contract 7's research, as the guide picks it: the first on the way to the Jump Drive when it is paid for now, else the cheapest.</summary>
        private static ResearchDef FirstResearch(Game g)
        {
            var onPath = NextOnPath(g, GameConfig.ResearchJumpDrive, new HashSet<int>());
            if (onPath != null && g.State.ResearchData >= onPath.CostData * Units.Data && g.State.Station.Alloy >= onPath.CostAlloy * Units.Alloy) return onPath;
            ResearchDef best = null;
            foreach (var def in g.Config.Research)
            {
                if (!Startable(g, def)) continue;
                if (best == null || def.CostData < best.CostData || (def.CostData == best.CostData && def.CostAlloy < best.CostAlloy)) best = def;
            }
            return best;
        }

        private static bool Startable(Game g, ResearchDef def)
        {
            var rs = g.FindResearch(def.Id);
            return rs != null && rs.Status == ResearchStatus.NotStarted && g.ResearchAvailable(def);
        }

        /// <summary>The first project still to start on the way to a research, prerequisites first, in list order.</summary>
        private static ResearchDef NextOnPath(Game g, int id, HashSet<int> seen)
        {
            if (!seen.Add(id) || g.IsResearched(id)) return null;
            var def = g.Config.FindResearch(id);
            if (def == null) return null;
            if (def.Prereqs != null)
                foreach (int p in def.Prereqs)
                {
                    var found = NextOnPath(g, p, seen);
                    if (found != null) return found;
                }
            return Startable(g, def) ? def : null;
        }

        private static NextGoal ResearchGoal(Game g, IncomeRates rates, ResearchDef def)
        {
            if (def == null) return null;
            bool jump = def.Id == GameConfig.ResearchJumpDrive;
            return Priced(g, rates, new NextGoal
            {
                Kind = jump ? NextGoalKind.JumpDrive : NextGoalKind.Research,
                Title = jump ? Strings.F("next.goal.jump_drive", def.CostData) : Strings.F("next.goal.research", Strings.ResearchName(def.Id)),
                Tab = TabResearch, ResearchId = def.Id, Alloy = def.CostAlloy, Data = def.CostData,
            });
        }

        /// <summary>The cheapest star system an expedition can reach now, or null.</summary>
        private static NextGoal JumpGoal(Game g, IncomeRates rates)
        {
            int best = -1;
            long bestCost = long.MaxValue;
            for (int i = 0; i < g.Galaxy.Stars.Count; i++)
            {
                Err why;
                // Busy only means the scout is out: the goal still stands.
                if (!g.CanJumpTo(i, out why) && why != Err.Busy) continue;
                if (g.IsSystemUnlocked(i) || g.FindMissionForSystem(i) != null || g.JumpSeconds(i) < 0) continue;
                long cost = g.JumpCostCredits(i);
                if (cost < bestCost) { best = i; bestCost = cost; }
            }
            if (best < 0) return null;
            return Priced(g, rates, new NextGoal
            {
                Kind = NextGoalKind.Jump, Title = Strings.F("next.goal.jump", g.SystemName(best)), Tab = TabMap, StarIndex = best,
                Credits = g.JumpCostCredits(best), Alloy = g.JumpCostAlloy(best),
            });
        }

        /// <summary>Seconds until a commission's counter covers <paramref name="left"/> display units at the current rates, or -1.</summary>
        private static long CommissionEta(ContractDef c, long left, IncomeRates rates)
        {
            long scale, rate;
            switch (c.TextKey)
            {
                case "commission.credits": scale = Units.Credits; rate = rates.CreditsPerSecond; break;
                case "commission.ore": scale = Units.Ore; rate = rates.OrePerSecond; break;
                case "commission.alloy": scale = Units.Alloy; rate = rates.AlloyDeliveredPerSecond; break;
                case "commission.data": scale = Units.Data; rate = rates.DataPerSecond; break;
                default: return -1;
            }
            if (left <= 0) return 0;
            if (rate <= 0) return -1;
            long need = left > long.MaxValue / scale ? long.MaxValue : left * scale;
            return IncomeView.SecondsToReach(0, need, rate);
        }

        // ------------------------------------------------------------------ completion

        /// <summary>
        /// True once the player has done what the goal asked: the contract claimed, the building
        /// ordered, the hauler bought, the survey sent, the research started and so on. Ordering
        /// counts as done (the strip moves on while it builds). Read-only.
        /// </summary>
        public static bool IsDone(Game g, NextGoal goal)
        {
            if (g == null || goal == null) return false;
            switch (goal.Kind)
            {
                case NextGoalKind.Contract:
                case NextGoalKind.Commission:
                    return g.State.ContractIndex > goal.Level;
                case NextGoalKind.Build:
                {
                    var c = g.FindColony(goal.ColonyId);
                    if (c == null) return false;
                    foreach (var f in c.Facilities) if (f.Type == goal.Facility) return true;
                    return false;
                }
                case NextGoalKind.Upgrade:
                {
                    var c = g.FindColony(goal.ColonyId);
                    var f = c != null ? g.FindFacility(c, goal.Slot) : null;
                    if (f == null || f.Type != goal.Facility) return false;
                    // Paid for counts: the level being built and, since v0.29.0, the levels queued behind it.
                    return f.Level >= goal.Level || g.FacilityLevelPaid(goal.ColonyId, goal.Slot) >= goal.Level;
                }
                case NextGoalKind.Hauler: return goal.Baseline >= 0 && g.CountHaulers() > goal.Baseline;
                case NextGoalKind.HaulerRoute: return g.FindRouteByShip(goal.ShipId) != null;
                case NextGoalKind.HaulerUpgrade:
                {
                    var ship = g.FindShip(goal.ShipId);
                    return ship != null && ship.Level >= goal.Level;
                }
                case NextGoalKind.Scout: return goal.Baseline >= 0 && g.CountScouts() > goal.Baseline;
                case NextGoalKind.Survey:
                {
                    var b = g.FindBody(goal.BodyId);
                    return b != null && (b.Surveyed || g.FindMissionForBody(goal.BodyId) != null);
                }
                case NextGoalKind.Outpost: return g.FindColonyOnBody(goal.BodyId) != null;
                case NextGoalKind.Tier:
                {
                    var c = g.FindColony(goal.ColonyId);
                    return c != null && c.Tier >= goal.Level;
                }
                case NextGoalKind.Research:
                case NextGoalKind.JumpDrive:
                {
                    var rs = g.FindResearch(goal.ResearchId);
                    return rs != null && rs.Status != ResearchStatus.NotStarted;
                }
                case NextGoalKind.Station:
                    return g.StationLevel() >= goal.Level || (g.StationUpgrading() && g.StationLevel() + 1 >= goal.Level);
                case NextGoalKind.Jump:
                    return g.IsSystemUnlocked(goal.StarIndex) || g.FindMissionForSystem(goal.StarIndex) != null;
                case NextGoalKind.Megaproject:
                {
                    var active = g.ActiveMegaproject();
                    int reached = g.MegaStagesDone(goal.MegaprojectId) + g.MegaStagesQueued(goal.MegaprojectId)
                                  + (active != null && active.Id == goal.MegaprojectId ? 1 : 0);
                    return reached >= goal.Level;
                }
                case NextGoalKind.Expansion:
                    // Started counts, as for a megaproject stage.
                    return g.State.ExpansionsDone >= goal.Level || (g.State.ExpansionEndMs > 0 && g.State.ExpansionsDone + 1 >= goal.Level);
                case NextGoalKind.ClimbAll:
                    return goal.Baseline >= 0 && PaidLevels(g) > goal.Baseline;
                default: return false;
            }
        }

        // ------------------------------------------------------------------ helpers

        private static NextGoal Empty() { return new NextGoal { Kind = NextGoalKind.None, Title = Strings.T("next.empty") }; }

        private static NextGoal HorizonNone() { return new NextGoal { Kind = NextGoalKind.None, Title = Strings.T("next.goal.horizon_none"), Level = 1 }; }

        /// <summary>Fills in the ETA and Ready from the price.</summary>
        private static NextGoal Priced(Game g, IncomeRates rates, NextGoal goal)
        {
            goal.EtaSeconds = IncomeView.SecondsToAfford(g, rates, goal.Credits, goal.Alloy, goal.Data);
            goal.Ready = goal.EtaSeconds == 0;
            if (goal.EtaSeconds < 0) goal.Short = IncomeView.ShortWithNoIncome(g, rates, goal.Credits, goal.Alloy, goal.Data);
            return goal;
        }

        /// <summary>Internal credits per second from moving <paramref name="perTick"/> internal units at <paramref name="price"/>.</summary>
        private static long PerSecond(long perTick, long price)
        {
            if (perTick <= 0 || price <= 0) return 0;
            long ticks = Math.Max(1, 1000 / Units.TickMs);
            if (perTick > long.MaxValue / price / ticks) return long.MaxValue;
            return perTick * price * ticks;
        }

        /// <summary>
        /// Ore per tick a colony extracts beyond what its refineries use and its ore routes carry,
        /// from the plan's full-speed rates: above 0 the haulers are the bottleneck.
        /// </summary>
        private static long OreSurplus(Game g, Colony c)
        {
            var cp = g.Plan != null ? g.Plan.FindColony(c.Id) : null;
            if (cp == null || cp.ExtractRate <= 0) return 0;
            long carried = 0;
            foreach (var rp in g.Plan.Routes)
            {
                var r = FindRoute(g, rp.RouteId);
                if (r != null && r.FromLoc == c.Id && r.Resource == Res.Ore) carried += rp.Rate;
            }
            return cp.ExtractRate - cp.RefineOreRate - carried;
        }

        private static Route FindRoute(Game g, int routeId)
        {
            foreach (var r in g.State.Routes) if (r.Id == routeId) return r;
            return null;
        }

        /// <summary>Ore or alloy routes from this colony to the station, at full speed per tick.</summary>
        private static long CarriedHome(Game g, Colony c, Res res)
        {
            long carried = 0;
            if (g.Plan == null) return 0;
            foreach (var rp in g.Plan.Routes)
            {
                var r = FindRoute(g, rp.RouteId);
                if (r != null && r.FromLoc == c.Id && r.Resource == res) carried += rp.Rate;
            }
            return carried;
        }

        /// <summary>The cheapest next level of one kind of income building on a colony, with its estimated gain.</summary>
        private static void Upgrade(List<Candidate> list, Predicate<string> tabShown, Game g, IncomeRates rates, Colony c, FacilityType kind)
        {
            var def = g.Config.Facilities.ContainsKey(kind) ? g.Config.Facilities[kind] : null;
            if (def == null) return;
            Facility pick = null;
            long total = 0;
            foreach (var f in c.Facilities)
            {
                if (f.Type != kind || f.Level <= 0) continue;
                total += g.Config.Output(def, f.Level);
                if (f.UpgradeEndMs > 0 || f.Level >= def.MaxLevel) continue;
                if (pick == null || f.Level < pick.Level || (f.Level == pick.Level && f.Slot < pick.Slot)) pick = f;
            }
            if (pick == null || total <= 0) return;
            int target = pick.Level + 1;
            long delta = g.Config.Output(def, target) - g.Config.Output(def, pick.Level);
            var cp = g.Plan != null ? g.Plan.FindColony(c.Id) : null;
            long gain = 0;
            if (cp != null && delta > 0)
            {
                switch (kind)
                {
                    case FacilityType.Extractor:
                    {
                        // More ore only pays when the haulers have room for it.
                        long more = cp.ExtractRate * delta / total;
                        long room = CarriedHome(g, c, Res.Ore) - (cp.ExtractRate - cp.RefineOreRate);
                        gain = PerSecond(Math.Min(more, Math.Max(0, room)), g.MarketPrice(Res.Ore));
                        break;
                    }
                    case FacilityType.Refinery:
                    {
                        // More alloy only when there is ore for it and it reaches the station.
                        if (cp.RefineLimit == LimitReason.NoInput || CarriedHome(g, c, Res.Alloy) <= 0) break;
                        long more = cp.RefineOutRate * delta / total;
                        gain = PerSecond(more, g.MarketPrice(Res.Alloy));
                        break;
                    }
                    case FacilityType.Harvester:
                        // The base harvest (v0.30.0): a gain is never inflated by a running Overdrive.
                        gain = Math.Max(0, cp.HarvestBase * delta / total) * Math.Max(1, 1000 / Units.TickMs);
                        break;
                }
            }
            // v0.29.0: a breakpoint doubles the output and, for an Extractor or Refinery, the cargo of
            // its routes home, so it is worth what those already bring in, even where the haulers are full.
            bool atBreakpoint = g.IsFacilityBreakpoint(kind, target);
            int bp = g.NextFacilityBreakpoint(kind, pick.Level);
            long doubled = cp != null ? BreakpointGain(g, c, cp, kind, atBreakpoint ? target : bp) : 0;
            Offer(list, tabShown, Priced(g, rates, new NextGoal
            {
                Kind = NextGoalKind.Upgrade,
                Title = atBreakpoint ? Strings.F("next.goal.breakpoint", Strings.BreakpointName(kind, target), Strings.FacilityName(kind), target)
                                     : Strings.F("next.goal.upgrade", Strings.FacilityName(kind), target),
                Place = g.BodyName(c.BodyId),
                Tab = TabMap, BodyId = c.BodyId, ColonyId = c.Id, Slot = pick.Slot, Level = target, Facility = kind,
                Credits = g.FacilityCostCredits(def, target), Alloy = g.Config.CostAlloy(def, target),
            }), atBreakpoint ? Math.Max(gain, doubled) : gain);

            // ... and the next breakpoint itself, when it is more than one level away: every level to it, priced together.
            if (bp > target && doubled > 0)
            {
                var q = g.QuoteFacilityUpgrade(c.Id, pick.Slot, bp - pick.Level);
                if (q.Levels == bp - pick.Level)
                    Offer(list, tabShown, Priced(g, rates, new NextGoal
                    {
                        Kind = NextGoalKind.Upgrade,
                        Title = Strings.F("next.goal.breakpoint", Strings.BreakpointName(kind, bp), Strings.FacilityName(kind), bp), Place = g.BodyName(c.BodyId),
                        Tab = TabMap, BodyId = c.BodyId, ColonyId = c.Id, Slot = pick.Slot, Level = bp, Facility = kind,
                        Credits = q.Credits, Alloy = q.Alloy,
                    }), doubled);
            }
        }

        /// <summary>
        /// What a breakpoint of this kind at <paramref name="level"/> adds on a colony, in internal
        /// credits per second: what its routes home already bring in (Extractor: ore, Refinery:
        /// alloy), or its gas sales (Harvester). At v0.29's breakpoints (5 and 10) output and cargo
        /// double, so all of it again; at a ladder breakpoint (v0.31.0: past LadderFromLevel, 15, 20
        /// and 25) the cargo still doubles but the output grows by LadderBreakpointPermille (x1.5), so
        /// the output's share: half of it. 0 for other kinds or with nothing arriving yet.
        /// </summary>
        internal static long BreakpointGain(Game g, Colony c, ColonyPlan cp, FacilityType kind, int level)
        {
            long whole;
            switch (kind)
            {
                case FacilityType.Extractor:
                    whole = PerSecond(Math.Min(CarriedHome(g, c, Res.Ore), Math.Max(0, cp.ExtractRate - cp.RefineOreRate)), g.MarketPrice(Res.Ore));
                    break;
                case FacilityType.Refinery:
                    whole = PerSecond(Math.Min(CarriedHome(g, c, Res.Alloy), cp.RefineOutRate), g.MarketPrice(Res.Alloy));
                    break;
                case FacilityType.Harvester:
                    whole = Math.Max(0, cp.HarvestBase) * Math.Max(1, 1000 / Units.TickMs);
                    break;
                default:
                    return 0;
            }
            if (!g.Config.IsLadderBreakpoint(level)) return whole;
            long share = Math.Max(0, g.Config.LadderBreakpointPermille - 1000);
            return whole > long.MaxValue / Math.Max(1, share) ? whole / 1000 * share : whole * share / 1000;
        }

        /// <summary>
        /// A kind of building no colony has yet, on the first colony with a free site that takes it,
        /// or null. A Generator, which a colony may have several of, only where power is short when
        /// <paramref name="generatorOnlyWhereShort"/> (the guided Power Up asks for the first one anyway).
        /// </summary>
        private static NextGoal MakeBuild(Game g, IncomeRates rates, FacilityType kind, bool generatorOnlyWhereShort)
        {
            if (!g.IsFacilityUnlocked(kind) || !g.Config.Facilities.ContainsKey(kind)) return null;
            Colony where = null;
            int slot = -1;
            foreach (var c in g.State.Colonies)
            {
                if (kind != FacilityType.Generator)
                    foreach (var f in c.Facilities) if (f.Type == kind) return null;   // someone has one
                if (where != null) continue;
                if (kind == FacilityType.Generator && generatorOnlyWhereShort)
                {
                    var cp = g.Plan != null ? g.Plan.FindColony(c.Id) : null;
                    if (cp == null || cp.PowerPermille >= 1000) continue;
                    bool building = false;
                    foreach (var f in c.Facilities) if (f.Type == FacilityType.Generator && f.Level == 0) building = true;
                    if (building) continue;
                }
                if (g.FacilityAllowed(c, kind) != Err.Ok) continue;
                int free = FreeSlot(g, c);
                if (free < 0) continue;
                where = c;
                slot = free;
            }
            if (where == null) return null;
            var def = g.Config.Facilities[kind];
            return Priced(g, rates, new NextGoal
            {
                Kind = NextGoalKind.Build,
                Title = Strings.F("next.goal.build", Strings.FacilityWithArticle(kind)), Place = g.BodyName(where.BodyId),
                Tab = TabMap, BodyId = where.BodyId, ColonyId = where.Id, Slot = slot, Facility = kind,
                Credits = g.FacilityCostCredits(def, 1), Alloy = g.Config.CostAlloy(def, 1),
            });
        }

        private static int FreeSlot(Game g, Colony c)
        {
            int unlocked = g.UnlockedSlots(c);
            for (int s = 0; s < unlocked; s++) if (g.FindFacility(c, s) == null) return s;
            return -1;
        }

        /// <summary>The first world in an open system, in system and orbit order, that is not surveyed and has no scout on its way.</summary>
        private static int UnsurveyedBody(Game g)
        {
            foreach (var sys in g.State.Systems)
                foreach (var b in sys.Bodies)
                    if (!b.Surveyed && g.FindMissionForBody(b.Id) == null) return b.Id;
            return -1;
        }

        /// <summary>The first surveyed world, in system and orbit order, that can take an outpost and has none.</summary>
        private static int SettleableBody(Game g)
        {
            foreach (var sys in g.State.Systems)
                foreach (var b in sys.Bodies)
                    if (g.CanSettle(b) && g.FindColonyOnBody(b.Id) == null) return b.Id;
            return -1;
        }

        /// <summary>Data and alloy still to pay on the way to a research, prerequisites included.</summary>
        private static void PathCost(Game g, int id, HashSet<int> seen, ref long data, ref long alloy)
        {
            if (!seen.Add(id) || g.IsResearched(id)) return;
            var def = g.Config.FindResearch(id);
            var rs = g.FindResearch(id);
            if (def == null) return;
            if (def.Prereqs != null) foreach (int p in def.Prereqs) PathCost(g, p, seen, ref data, ref alloy);
            if (rs != null && rs.Status == ResearchStatus.NotStarted)
            {
                data += def.CostData;
                alloy += def.CostAlloy;
            }
        }
    }
}
