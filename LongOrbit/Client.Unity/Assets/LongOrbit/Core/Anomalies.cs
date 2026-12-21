using System;
using System.Collections.Generic;

namespace LongOrbit.Core
{
    /// <summary>Stored in saves by value: append new kinds, never reorder.</summary>
    public enum AnomalyKind { None = 0, DerelictHulk = 1, IonStorm = 2, AncientBeacon = 3, CrystalField = 4, GravitationalLens = 5, SignalSource = 6 }

    /// <summary>Where an anomaly stands. Found anomalies have no saved entry; the others do.</summary>
    public enum AnomalyStatus { Found = 0, Analysing = 1, Ready = 2, Resolved = 3 }

    /// <summary>A result the player can pick once an analysis is done. Stored in saves by value: append only.</summary>
    public enum AnomalyOutcome
    {
        None = 0,
        /// <summary>A lump of credits.</summary>
        Credits = 1,
        /// <summary>A lump of alloy for the station; what does not fit is sold at the market price.</summary>
        Alloy = 2,
        /// <summary>Research data: AnomalyDataReturnPermille of the analysis cost.</summary>
        Data = 3,
        /// <summary>A permanent bonus to ore extraction on the anomaly's world.</summary>
        OreBonus = 4,
        /// <summary>A permanent bonus to generator output on the anomaly's world.</summary>
        PowerBonus = 5,
        /// <summary>A permanent bonus to laboratory output on the anomaly's world.</summary>
        LabBonus = 6,
        /// <summary>Saved coordinates: one jump in or out of the anomaly's sector costs less.</summary>
        Coordinates = 7,
    }

    /// <summary>A kind of anomaly and the results it offers, in the order they are shown.</summary>
    public sealed class AnomalyDef
    {
        public AnomalyKind Kind;
        /// <summary>English name (the source of the English table). Show Strings.AnomalyKindName instead.</summary>
        public string Name;
        /// <summary>English description (the source of the English table). Show Strings.AnomalyKindBlurb instead.</summary>
        public string Blurb;
        public AnomalyOutcome[] Outcomes;
        /// <summary>English name of each result, e.g. "Salvage the hull". Show Strings.AnomalyResultName instead.</summary>
        public string[] OutcomeNames;
        /// <summary>For lump results: their size in permille of the sector's base lump (1000 = as is).</summary>
        public int[] Factors;
        /// <summary>True when the anomaly sits by a world with a surface (its result works the ground there).</summary>
        public bool SurfaceOnly;
    }

    /// <summary>An anomaly as the universe seed places it. Not saved: it follows from the seed.</summary>
    public sealed class AnomalySpec
    {
        public int Id;
        public int System;
        /// <summary>The sector, counted from 0 (the home sector).</summary>
        public int Sector;
        public int BodyId;
        public AnomalyKind Kind;
        public int Roll;
        /// <summary>Where it sits round its world's orbit, 0..999 of a turn. Decorative.</summary>
        public int AngleMilli;
        public int GenVersion;
    }

    /// <summary>The built-in kinds of anomaly.</summary>
    public static class AnomalyCatalog
    {
        public static void AddDefaults(GameConfig c)
        {
            var credits = AnomalyOutcome.Credits;
            var alloy = AnomalyOutcome.Alloy;
            var data = AnomalyOutcome.Data;
            var coords = AnomalyOutcome.Coordinates;
            Add(c, AnomalyKind.DerelictHulk, "Derelict hulk", "The drifting wreck of a ship nobody has heard of. Its hull, cargo and logs are still aboard.",
                new[] { credits, alloy, data }, new[] { "Salvage the hull", "Strip it for alloy", "Recover its logs" }, new[] { 1000, 1000, 1000 }, false);
            Add(c, AnomalyKind.IonStorm, "Ion storm", "A storm of charged gas wrapped round a world's orbit. Its energy could feed the generators there for good.",
                new[] { AnomalyOutcome.PowerBonus, data }, new[] { "Tap the storm", "Record the storm" }, new[] { 1000, 1000 }, false);
            Add(c, AnomalyKind.AncientBeacon, "Ancient beacon", "A silent marker left by an unknown civilisation, still pointing along the jump lanes.",
                new[] { data, coords }, new[] { "Decode the beacon", "Save its coordinates" }, new[] { 1000, 1000 }, false);
            Add(c, AnomalyKind.CrystalField, "Crystal field", "A field of ore-bearing crystals drifting in orbit. They could be sold, or seeded into the nearby world's crust.",
                new[] { AnomalyOutcome.OreBonus, credits }, new[] { "Seed the crystals", "Harvest the crystals" }, new[] { 1000, 1500 }, true);
            Add(c, AnomalyKind.GravitationalLens, "Gravitational lens", "Bent starlight round an unseen mass. Laboratories could study it for good, or navigators could chart the lanes through it.",
                new[] { AnomalyOutcome.LabBonus, coords }, new[] { "Calibrate the laboratories", "Chart the lanes" }, new[] { 1000, 1000 }, false);
            Add(c, AnomalyKind.SignalSource, "Signal source", "A faint, repeating signal from an old supply cache.",
                new[] { alloy, data, coords }, new[] { "Open the cache", "Record the signal", "Follow the signal" }, new[] { 1500, 1000, 1000 }, false);
        }

        private static void Add(GameConfig c, AnomalyKind kind, string name, string blurb, AnomalyOutcome[] outcomes, string[] names, int[] factors, bool surfaceOnly)
        {
            c.Anomalies.Add(new AnomalyDef { Kind = kind, Name = name, Blurb = blurb, Outcomes = outcomes, OutcomeNames = names, Factors = factors, SurfaceOnly = surfaceOnly });
        }

        public static AnomalyDef Find(GameConfig c, AnomalyKind kind)
        {
            foreach (var d in c.Anomalies) if (d.Kind == kind) return d;
            return null;
        }
    }

    /// <summary>
    /// Versioned deterministic anomaly placement. Its own hash stream, so adding anomalies changed
    /// nothing WorldGenerator or GalaxyGenerator produces. Same seed, system and version, same
    /// anomalies. The home system has none; every other system of the home sector has one or two,
    /// so the first jumps find something; further out a system has none, one or two.
    /// </summary>
    public static class AnomalyGenerator
    {
        public const int CurrentVersion = 1;
        /// <summary>Anomaly ids: system * IdStride + 1 + index, so the id tells the system.</summary>
        public const int IdStride = 4;
        public const int KindCount = 6;
        private const long StreamAnomaly = 0x414E4F4D;   // "ANOM"

        public static int SystemOf(int anomalyId) { return anomalyId < 0 ? -1 : anomalyId / IdStride; }

        public static List<AnomalySpec> Generate(long seed, int systemIndex, int version, GeneratedSystem system, int maxPerSystem)
        {
            var list = new List<AnomalySpec>();
            if (systemIndex <= 0 || maxPerSystem <= 0 || system == null) return list;
            // Only one version exists so far. A future version must keep this branch intact so
            // anomalies already shown regenerate identically.
            var rng = new Rng(Rng.Hash(seed, StreamAnomaly, systemIndex, version));
            int sector = systemIndex / GalaxyGenerator.SectorSize;
            int count;
            if (sector == 0) count = rng.Chance(350) ? 2 : 1;
            else
            {
                int roll = rng.Range(0, 100);
                count = roll < 20 ? 0 : roll < 70 ? 1 : 2;
            }
            var bodies = system.Layout.Bodies;
            count = Math.Min(Math.Min(count, maxPerSystem), Math.Min(bodies.Count, IdStride - 1));

            var usedKinds = new List<AnomalyKind>();
            var usedBodies = new List<int>();
            for (int k = 0; k < count; k++)
            {
                var kind = (AnomalyKind)(1 + rng.Range(0, KindCount));
                while (usedKinds.Contains(kind)) kind = (AnomalyKind)((int)kind % KindCount + 1);
                // A crystal field needs a world with a surface; every system has one (WorldGenerator).
                var candidates = new List<int>();
                for (int i = 0; i < bodies.Count; i++)
                {
                    if (usedBodies.Contains(i)) continue;
                    if (kind == AnomalyKind.CrystalField && system.Traits[i].Type == BodyType.GasGiant) continue;
                    candidates.Add(i);
                }
                if (candidates.Count == 0)
                {
                    kind = AnomalyKind.DerelictHulk;
                    while (usedKinds.Contains(kind)) kind = (AnomalyKind)((int)kind % KindCount + 1);
                    for (int i = 0; i < bodies.Count; i++) if (!usedBodies.Contains(i)) candidates.Add(i);
                }
                int pick = candidates[rng.Range(0, candidates.Count)];
                usedKinds.Add(kind);
                usedBodies.Add(pick);
                list.Add(new AnomalySpec
                {
                    Id = systemIndex * IdStride + 1 + k,
                    System = systemIndex,
                    Sector = sector,
                    BodyId = bodies[pick].Id,
                    Kind = kind,
                    Roll = 900 + 50 * rng.Range(0, 5),
                    AngleMilli = rng.Range(0, 1000),
                    GenVersion = version,
                });
            }
            return list;
        }
    }

    // The anomaly rules: what is found where, research vessels, analyses and their results.
    // Analyses finish through the settlement job loop (Game.cs), like surveys; a result is applied
    // by the ChooseAnomalyOutcome command, so the economy only changes through a command.
    public sealed partial class Game
    {
        private readonly Dictionary<int, List<AnomalySpec>> _anomalySpecs = new Dictionary<int, List<AnomalySpec>>();
        private static readonly List<AnomalySpec> NoAnomalies = new List<AnomalySpec>();

        // ------------------------------------------------------------------ lookups

        /// <summary>The anomalies the seed places in a star system, found or not. Empty for the home system.</summary>
        public List<AnomalySpec> AnomaliesOf(int systemIndex)
        {
            if (systemIndex <= 0) return NoAnomalies;
            List<AnomalySpec> list;
            if (!_anomalySpecs.TryGetValue(systemIndex, out list))
            {
                list = AnomalyGenerator.Generate(State.UniverseSeed, systemIndex, AnomalyGenerator.CurrentVersion, GetSystem(systemIndex), Config.AnomaliesPerSystem);
                _anomalySpecs[systemIndex] = list;
            }
            return list;
        }

        /// <summary>The saved entry of an anomaly (once its analysis started), or null.</summary>
        public AnomalyState FindAnomalyState(int id)
        {
            var list = State.Anomalies;
            if (list == null) return null;
            int lo = 0, hi = list.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                int at = list[mid].Id;
                if (at == id) return list[mid];
                if (at < id) lo = mid + 1; else hi = mid - 1;
            }
            return null;
        }

        /// <summary>
        /// An anomaly by id, as the player knows it: what the seed placed, or what was saved when its
        /// analysis started if that differs. Null for an id that is not (or no longer) generated and has no entry.
        /// </summary>
        public AnomalySpec FindAnomaly(int id)
        {
            int system = AnomalyGenerator.SystemOf(id);
            AnomalySpec spec = null;
            if (system > 0 && IsSystemUnlocked(system))
                foreach (var a in AnomaliesOf(system)) if (a.Id == id) spec = a;
            var st = FindAnomalyState(id);
            if (st == null) return spec;
            if (spec != null && spec.Kind == st.Kind && spec.BodyId == st.BodyId && spec.Roll == st.Roll) return spec;
            return new AnomalySpec
            {
                Id = st.Id, System = system, Sector = system / GalaxyGenerator.SectorSize, BodyId = st.BodyId, Kind = st.Kind, Roll = st.Roll,
                AngleMilli = spec != null ? spec.AngleMilli : (st.Id * 389) % 1000, GenVersion = st.GenVersion,
            };
        }

        /// <summary>The saved state of an open star system, or null.</summary>
        private SystemState FindSystemState(int index)
        {
            foreach (var s in State.Systems) if (s.Index == index) return s;
            return null;
        }

        /// <summary>True once a scout has surveyed the anomaly's world (or its analysis has started).</summary>
        public bool IsAnomalyRevealed(AnomalySpec a)
        {
            if (a == null) return false;
            if (FindAnomalyState(a.Id) != null) return true;
            var sys = FindSystemState(a.System);
            if (sys == null) return false;
            foreach (var b in sys.Bodies) if (b.Id == a.BodyId) return b.Surveyed;
            return false;
        }

        /// <summary>The anomalies found in a star system, in id order.</summary>
        public List<AnomalySpec> RevealedAnomalies(int systemIndex)
        {
            var result = new List<AnomalySpec>();
            foreach (var a in AnomaliesOf(systemIndex))
                if (IsAnomalyRevealed(a)) result.Add(FindAnomaly(a.Id));
            return result;
        }

        /// <summary>Every anomaly found so far, by system and id.</summary>
        public List<AnomalySpec> RevealedAnomalies()
        {
            var result = new List<AnomalySpec>();
            var systems = new List<int>();
            foreach (var s in State.Systems) systems.Add(s.Index);
            systems.Sort();
            foreach (int index in systems) result.AddRange(RevealedAnomalies(index));
            return result;
        }

        public AnomalyStatus AnomalyStatusOf(int id)
        {
            var st = FindAnomalyState(id);
            return st != null ? st.Status : AnomalyStatus.Found;
        }

        public AnomalyDef AnomalyDefOf(AnomalyKind kind) { return AnomalyCatalog.Find(Config, kind); }

        // ------------------------------------------------------------------ prices and results

        /// <summary>Growth steps for an anomaly's sector: one per sector out from home, at most AnomalyMaxSteps.</summary>
        private int AnomalySteps(AnomalySpec a) { return Math.Max(0, Math.Min(a.Sector, Config.AnomalyMaxSteps)); }

        /// <summary>Research data an analysis of this anomaly costs, whole units.</summary>
        public long AnomalyDataCost(AnomalySpec a) { return GameConfig.GrowCeil(Config.AnomalyBaseData, Config.AnomalyGrowthPermille, AnomalySteps(a)); }

        /// <summary>How long an analysis of this anomaly takes, in milliseconds (hours, longer further out).</summary>
        public long AnomalyMs(AnomalySpec a)
        {
            long hours = Math.Min((long)Config.AnomalyMaxHours, Config.AnomalyBaseHours + (long)Config.AnomalyHoursPerSector * Math.Max(0, a.Sector));
            return hours * 3600_000L;
        }

        /// <summary>The results an analysed anomaly offers, in the order shown (choices are numbered from 1).</summary>
        public AnomalyOutcome[] AnomalyOutcomes(AnomalySpec a)
        {
            var def = AnomalyDefOf(a.Kind);
            return def != null ? def.Outcomes : new AnomalyOutcome[0];
        }

        /// <summary>
        /// What result <paramref name="choice"/> (from 1) gives: whole credits, alloy or data for a
        /// lump, permille for a world bonus or saved coordinates. 0 for a choice that does not exist.
        /// </summary>
        public long AnomalyOutcomeAmount(AnomalySpec a, int choice)
        {
            var def = AnomalyDefOf(a.Kind);
            if (def == null || choice < 1 || choice > def.Outcomes.Length) return 0;
            int factor = def.Factors != null && def.Factors.Length >= choice ? def.Factors[choice - 1] : 1000;
            int steps = AnomalySteps(a);
            switch (def.Outcomes[choice - 1])
            {
                case AnomalyOutcome.Credits: return checked(GameConfig.GrowCeil(Config.AnomalyBaseCredits, Config.AnomalyRewardGrowthPermille, steps) * a.Roll / 1000 * factor / 1000);
                case AnomalyOutcome.Alloy: return checked(GameConfig.GrowCeil(Config.AnomalyBaseAlloy, Config.AnomalyRewardGrowthPermille, steps) * a.Roll / 1000 * factor / 1000);
                case AnomalyOutcome.Data: return checked(AnomalyDataCost(a) * Config.AnomalyDataReturnPermille / 1000 * factor / 1000);
                case AnomalyOutcome.OreBonus: return Config.AnomalyOreBonusPermille;
                case AnomalyOutcome.PowerBonus: return Config.AnomalyPowerBonusPermille;
                case AnomalyOutcome.LabBonus: return Config.AnomalyLabBonusPermille;
                case AnomalyOutcome.Coordinates: return Config.AnomalyCoordinatesPermille;
                default: return 0;
            }
        }

        /// <summary>The choice number (from 1) of the result an anomaly's analysis ended in; 0 before a choice.</summary>
        public int AnomalyChoiceOf(int id)
        {
            var st = FindAnomalyState(id);
            var a = FindAnomaly(id);
            if (st == null || a == null || st.Outcome == AnomalyOutcome.None) return 0;
            var outcomes = AnomalyOutcomes(a);
            for (int i = 0; i < outcomes.Length; i++) if (outcomes[i] == st.Outcome) return i + 1;
            return 0;
        }

        // ------------------------------------------------------------------ research vessels

        /// <summary>True once a research with the Research Vessels effect is complete.</summary>
        public bool HasResearchVessels()
        {
            foreach (var def in Config.Research)
                if (def.Effect == EffectKind.ResearchVessels && IsResearched(def.Id)) return true;
            return false;
        }

        public int CountResearchVessels()
        {
            int n = 0;
            foreach (var s in State.Ships) if (s.Role == ShipRole.Research) n++;
            return n;
        }

        public int MaxResearchVessels() { return Config.MaxResearchVessels; }

        /// <summary>Credits for the next research vessel, or 0 when none can be bought.</summary>
        public long ResearchVesselBuyCredits() { int n = CountResearchVessels(); return n < MaxResearchVessels() ? PriceAt(Config.ResearchVesselPriceCredits, n) : 0; }

        public long ResearchVesselBuyAlloy() { int n = CountResearchVessels(); return n < MaxResearchVessels() ? PriceAt(Config.ResearchVesselPriceAlloy, n) : 0; }

        private static long PriceAt(long[] table, int owned)
        {
            if (table == null || table.Length == 0) return 0;
            return table[Math.Min(Math.Max(0, owned), table.Length - 1)];
        }

        /// <summary>The analysis a research vessel is working on, or null when it is free.</summary>
        public AnomalyState VesselJob(int shipId)
        {
            if (State.Anomalies == null) return null;
            foreach (var st in State.Anomalies) if (st.Status == AnomalyStatus.Analysing && st.ShipId == shipId) return st;
            return null;
        }

        /// <summary>The first research vessel with nothing to do, or null.</summary>
        public Ship IdleResearchVessel()
        {
            foreach (var s in State.Ships)
                if (s.Role == ShipRole.Research && VesselJob(s.Id) == null) return s;
            return null;
        }

        /// <summary>Buys a research vessel at the station, once Anomaly Science is researched.</summary>
        public Err BuyResearchVessel(long nowMs)
        {
            Begin(nowMs);
            if (!HasResearchVessels()) return Err.PrerequisiteMissing;
            int owned = CountResearchVessels();
            if (owned >= MaxResearchVessels()) return Err.LimitReached;
            long credits = PriceAt(Config.ResearchVesselPriceCredits, owned), alloy = PriceAt(Config.ResearchVesselPriceAlloy, owned);
            var funds = CheckFunds(credits, alloy, 0);
            if (funds != Err.Ok) return funds;

            Spend(credits, alloy, 0);
            NoteInvested(credits);
            State.Ships.Add(new Ship { Id = State.NextId++, Role = ShipRole.Research });
            return Done();
        }

        // ------------------------------------------------------------------ analyses

        /// <summary>True when an analysis of the anomaly could start now, ignoring its data cost. Changes nothing.</summary>
        public bool CanAnalyse(int id, out Err reason)
        {
            reason = CheckAnalysis(id);
            return reason == Err.Ok;
        }

        private Err CheckAnalysis(int id)
        {
            var a = FindAnomaly(id);
            if (a == null || !IsAnomalyRevealed(a)) return Err.UnknownTarget;
            var st = FindAnomalyState(id);
            if (st != null) return st.Status == AnomalyStatus.Analysing ? Err.Busy : Err.AlreadyDone;
            if (!HasResearchVessels()) return Err.PrerequisiteMissing;
            if (CountResearchVessels() == 0) return Err.NotAllowed;
            if (IdleResearchVessel() == null) return Err.Busy;
            return Err.Ok;
        }

        /// <summary>
        /// Sends an idle research vessel to analyse a found anomaly: paid in research data at once,
        /// finished after a few hours through the settlement job loop. Each anomaly is analysed once.
        /// </summary>
        public Err StartAnalysis(int id, long nowMs)
        {
            Begin(nowMs);
            var check = CheckAnalysis(id);
            if (check != Err.Ok) return check;
            var a = FindAnomaly(id);
            long data = AnomalyDataCost(a);
            var funds = CheckFunds(0, 0, data);
            if (funds != Err.Ok) return funds;

            Spend(0, 0, data);
            var st = new AnomalyState
            {
                Id = a.Id, GenVersion = a.GenVersion, Kind = a.Kind, BodyId = a.BodyId, Roll = a.Roll,
                Status = AnomalyStatus.Analysing, ShipId = IdleResearchVessel().Id, StartMs = nowMs, EndMs = nowMs + AnomalyMs(a),
            };
            // Sorted by id, so the order analyses were started in never shows in the state.
            int at = 0;
            while (at < State.Anomalies.Count && State.Anomalies[at].Id < st.Id) at++;
            State.Anomalies.Insert(at, st);
            return Done();
        }

        /// <summary>
        /// Picks one result (numbered from 1) of an analysed anomaly and applies it: a lump of
        /// credits, alloy or data, a permanent bonus to its world, or saved coordinates. Once only;
        /// the other results are gone.
        /// </summary>
        public Err ChooseAnomalyOutcome(int id, int choice, long nowMs)
        {
            Begin(nowMs);
            var st = FindAnomalyState(id);
            var a = FindAnomaly(id);
            if (a == null) return Err.UnknownTarget;
            if (st == null) return Err.PrerequisiteMissing;
            if (st.Status == AnomalyStatus.Analysing) return Err.Busy;
            if (st.Status == AnomalyStatus.Resolved) return Err.AlreadyDone;
            var outcomes = AnomalyOutcomes(a);
            if (choice < 1 || choice > outcomes.Length) return Err.InvalidArgument;

            var outcome = outcomes[choice - 1];
            long amount = AnomalyOutcomeAmount(a, choice);
            switch (outcome)
            {
                case AnomalyOutcome.Credits:
                    RewardCredits(checked(amount * Units.Credits));
                    break;
                case AnomalyOutcome.Alloy:
                    RewardAlloy(checked(amount * Units.Alloy));
                    break;
                case AnomalyOutcome.Data:
                    State.ResearchData = checked(State.ResearchData + amount * Units.Data);
                    break;
            }
            st.Outcome = outcome;
            st.Status = AnomalyStatus.Resolved;
            return Done();   // rebuilds the plan, so a world bonus applies at once
        }

        /// <summary>Credits from a reward (not a sale, so commissions measuring sales do not move).</summary>
        private void RewardCredits(long internalCredits)
        {
            State.Credits = checked(State.Credits + internalCredits);
            State.Stats.CreditsRewarded = SatAdd(State.Stats.CreditsRewarded, internalCredits);   // v0.31.0: saturates
        }

        /// <summary>
        /// Alloy from a reward, to the station. What the station cannot hold is sold at the market
        /// price, as auto-sell would, and counts as a reward (not a delivery or a sale).
        /// </summary>
        private void RewardAlloy(long internalAlloy)
        {
            long room = Math.Max(0, StationCap(Res.Alloy, StationLevel()) - State.Station.Alloy);
            long kept = Math.Min(internalAlloy, room);
            State.Station.Alloy = checked(State.Station.Alloy + kept);
            if (internalAlloy > kept) RewardCredits(checked((internalAlloy - kept) * MarketPrice(Res.Alloy)));
        }

        /// <summary>Analyses with results waiting for the player's choice.</summary>
        public int CountAnomaliesReady()
        {
            int n = 0;
            if (State.Anomalies != null) foreach (var st in State.Anomalies) if (st.Status == AnomalyStatus.Ready) n++;
            return n;
        }

        // ------------------------------------------------------------------ lasting results

        /// <summary>
        /// The permanent bonus a world has from anomaly results of one kind (OreBonus, PowerBonus or
        /// LabBonus), in permille. A world has at most one anomaly, so this is one result at most.
        /// </summary>
        public int WorldBonusPermille(int bodyId, AnomalyOutcome kind)
        {
            if (State.Anomalies == null) return 0;
            int sum = 0;
            foreach (var st in State.Anomalies)
                if (st.Status == AnomalyStatus.Resolved && st.Outcome == kind && st.BodyId == bodyId) sum += BonusValue(kind);
            return Math.Min(sum, BonusValue(kind));
        }

        private int BonusValue(AnomalyOutcome kind)
        {
            switch (kind)
            {
                case AnomalyOutcome.OreBonus: return Config.AnomalyOreBonusPermille;
                case AnomalyOutcome.PowerBonus: return Config.AnomalyPowerBonusPermille;
                case AnomalyOutcome.LabBonus: return Config.AnomalyLabBonusPermille;
                default: return 0;
            }
        }

        /// <summary>
        /// Saved coordinates a jump to <paramref name="targetSystem"/> would use: the first unused
        /// ones (by anomaly id) from the target's sector, or from the sector before when the jump
        /// crosses the gate out of it. Null when there are none.
        /// </summary>
        public AnomalyState CoordinatesFor(int targetSystem)
        {
            if (State.Anomalies == null || targetSystem < 0) return null;
            int sector = targetSystem / GalaxyGenerator.SectorSize;
            foreach (var st in State.Anomalies)
            {
                if (st.Status != AnomalyStatus.Resolved || st.Outcome != AnomalyOutcome.Coordinates || st.CoordinatesUsed) continue;
                int own = AnomalyGenerator.SystemOf(st.Id) / GalaxyGenerator.SectorSize;
                if (own == sector || targetSystem == GalaxyGenerator.EntryStarOf(own + 1)) return st;
            }
            return null;
        }

        /// <summary>
        /// Whether saved coordinates from <paramref name="sector"/> could still be used: some star of
        /// that sector, or the entry star of the next one, is neither open nor being jumped to.
        /// </summary>
        public bool CoordinatesUsable(int sector)
        {
            if (sector < 0) return false;
            int first = sector * GalaxyGenerator.SectorSize;
            for (int system = first; system < first + GalaxyGenerator.SectorSize; system++)
                if (!IsSystemOpenOrOpening(system)) return true;
            return !IsSystemOpenOrOpening(GalaxyGenerator.EntryStarOf(sector + 1));
        }

        private bool IsSystemOpenOrOpening(int system)
        {
            if (IsSystemUnlocked(system)) return true;
            foreach (var m in State.Missions) if (m.Kind == MissionKind.Jump && m.TargetSystem == system) return true;
            return false;
        }

        /// <summary>Unused saved coordinates of a sector (from 0), for the HUD.</summary>
        public int CountCoordinates(int sector)
        {
            int n = 0;
            if (State.Anomalies == null) return 0;
            foreach (var st in State.Anomalies)
                if (st.Status == AnomalyStatus.Resolved && st.Outcome == AnomalyOutcome.Coordinates && !st.CoordinatesUsed
                    && AnomalyGenerator.SystemOf(st.Id) / GalaxyGenerator.SectorSize == sector) n++;
            return n;
        }

        /// <summary>Credits after saved coordinates, if a jump to the target would use some.</summary>
        private long ApplyCoordinates(long credits, int targetSystem)
        {
            if (credits <= 0 || CoordinatesFor(targetSystem) == null) return credits;
            return Math.Max(1, checked(credits * (1000 - Math.Min(1000, Config.AnomalyCoordinatesPermille))) / 1000);
        }

        // ------------------------------------------------------------------ hooks (called from Game.cs)

        /// <summary>A survey just revealed a world: counts the anomalies near it.</summary>
        private void NoteSurveyedForAnomalies(int bodyId)
        {
            foreach (var a in AnomaliesOf(WorldGenerator.SystemOf(bodyId)))
                if (a.BodyId == bodyId) State.Stats.AnomaliesFound++;
        }

        /// <summary>Anomalies found in every open system, counted from the seed and the surveys.</summary>
        public long CountAnomaliesFound()
        {
            long n = 0;
            foreach (var sys in State.Systems)
                foreach (var a in AnomaliesOf(sys.Index))
                    if (IsAnomalyRevealed(a)) n++;
            return n;
        }

        /// <summary>
        /// On load: an older save has no anomaly list, and its surveys found anomalies it never
        /// counted. Nothing generated before changes: anomalies follow from the seed.
        /// </summary>
        private void LoadAnomalies()
        {
            if (State.Anomalies == null) State.Anomalies = new List<AnomalyState>();
            bool sorted = true;
            for (int i = 1; i < State.Anomalies.Count; i++) if (State.Anomalies[i].Id <= State.Anomalies[i - 1].Id) sorted = false;
            if (!sorted) State.Anomalies.Sort((x, y) => x.Id.CompareTo(y.Id));
            long found = CountAnomaliesFound();
            if (found > State.Stats.AnomaliesFound) State.Stats.AnomaliesFound = found;
        }

        /// <summary>The earliest analysis end, or long.MaxValue (for Game.NextJobEndMs).</summary>
        private long NextAnomalyEndMs()
        {
            long next = long.MaxValue;
            if (State.Anomalies == null) return next;
            foreach (var st in State.Anomalies) if (st.Status == AnomalyStatus.Analysing && st.EndMs < next) next = st.EndMs;
            return next;
        }

        /// <summary>Finishes every analysis due by <paramref name="timeMs"/>. Rates never change here; the result is chosen later.</summary>
        private void ApplyDueAnomalies(long timeMs, SettleReport report)
        {
            if (State.Anomalies == null) return;
            foreach (var st in State.Anomalies)
            {
                if (st.Status != AnomalyStatus.Analysing || st.EndMs > timeMs) continue;
                st.Status = AnomalyStatus.Ready;
                State.Stats.AnomaliesAnalysed++;
                // What the analysis cost counts towards Scientific Breakthrough weeks (v0.20.0).
                var a = FindAnomaly(st.Id);
                if (a != null) State.Stats.BreakthroughData = checked(State.Stats.BreakthroughData + AnomalyDataCost(a) * Units.Data);
                report.Add(Strings.F("job.anomaly_ready", AnomalyTitle(st.Kind, st.BodyId)), CompletionKind.Other);
            }
        }

        /// <summary>"Derelict hulk near Kepra".</summary>
        public string AnomalyTitle(AnomalyKind kind, int bodyId) { return Strings.F("anomaly.title", Strings.AnomalyKindName(kind), BodyName(bodyId)); }

        public string AnomalyTitle(AnomalySpec a) { return AnomalyTitle(a.Kind, a.BodyId); }
    }
}
