using System.Collections.Generic;
using Frontier.Core;
using UnityEngine;

namespace Frontier.Client
{
    /// <summary>
    /// Megaproject landmarks (v0.16.0): in the home system view, every megaproject with a finished
    /// stage has a landmark that grows with its stages (MeshFactory.Megaproject). The Orbital Ring
    /// and the Dyson Lattice circle the star, the Trade Concourse rings the command station, and the
    /// Deep-Space Array, Stellar Foundry and Hyperlane Beacon stand above the plane of the orbits,
    /// clear of the station's orbit (2.5) and the innermost world (4.4 and out). The landmarks have
    /// no colliders and picking goes by screen distance to worlds and the station, so they never take
    /// a tap. They are rebuilt only when the stage counts change; the cached meshes make that cheap.
    /// </summary>
    public sealed partial class WorldView
    {
        private sealed class MegaView
        {
            public int Id;
            public int Stages;
            public Transform Root;
            public MeshFilter Filter;
            public string LabelId;
            public string Label;
            public bool Complete;
        }

        // ---- placement (system units; the star is at the origin with radius 1.15)
        private static readonly Quaternion MegaRingTilt = Quaternion.Euler(9f, 0f, -5f);
        private const float MegaRingPeriod = 600f;                   // seconds per turn of the Orbital Ring
        private const float ArrayAzimuth = 160f, ArrayElevation = 22f, ArrayDistance = 3.5f, ArrayScale = 1.15f;
        private const float FoundryAzimuth = 20f, FoundryElevation = 30f, FoundryScale = 1.2f;
        private const float FoundryBeamEnd = 1.6f;                   // the draw beam stops here, at the lattice shell
        private const float BeaconBase = 1.75f, BeaconScale = 1.1f;  // above the star's north pole, clear of the lattice

        private readonly List<MegaView> _megaViews = new List<MegaView>();
        private Material _megaMat;
        private int _megaSignature = -1;

        /// <summary>
        /// Per frame in the system view: rebuilds the landmarks when the stage counts change (or the
        /// system was rebuilt, <paramref name="force"/>), turns the Orbital Ring and adds the labels.
        /// </summary>
        private void UpdateMegaLandmarks(Game game, double seconds, bool force)
        {
            if (force)
            {
                // A rebuilt system destroyed the old root (deferred to the end of the frame), and the landmarks with it.
                foreach (var mv in _megaViews) if (mv.Root != null) Destroy(mv.Root.gameObject);
                _megaViews.Clear();
                _megaSignature = -1;
            }
            if (_builtSystem != 0) return;

            int signature = MegaSignature(game);
            if (signature != _megaSignature)
            {
                _megaSignature = signature;
                SyncMegaLandmarks(game);
            }

            // The planet close-up can bring the camera near the star, so (like the star's glow) the
            // landmarks there are shown only in the system overview; the Concourse goes with the station.
            bool overview = _app.FocusedBody < 0;
            foreach (var mv in _megaViews)
            {
                bool show = overview || mv.Id == MegaprojectCatalog.TradeConcourse;
                if (mv.Root.gameObject.activeSelf != show) mv.Root.gameObject.SetActive(show);
                if (mv.Id == MegaprojectCatalog.OrbitalRing)
                    mv.Root.localRotation = MegaRingTilt * Quaternion.Euler(0f, (float)(seconds / MegaRingPeriod * 360.0 % 360.0), 0f);
                if (!overview) continue;
                float lift;
                Vector3 at = MegaLabelPoint(mv, out lift);
                Labels.Add(new WorldLabel { Id = mv.LabelId, World = at, Title = mv.Label, Tone = mv.Complete ? 2 : 3, Lift = lift });
            }
        }

        /// <summary>The stage counts of every project in one number (base 8), to spot a change without allocating.</summary>
        private static int MegaSignature(Game game)
        {
            int signature = 0;
            foreach (var def in game.Config.Megaprojects)
                signature = unchecked(signature * 8 + Mathf.Clamp(game.MegaStagesDone(def.Id), 0, 7));
            return signature;
        }

        /// <summary>Adds, grows or removes landmarks to match the finished stages.</summary>
        private void SyncMegaLandmarks(Game game)
        {
            foreach (var def in game.Config.Megaprojects)
            {
                int id = def.Id;
                int done = Mathf.Min(game.MegaStagesDone(id), def.StageCount);
                var mv = FindMegaView(id);
                if (done <= 0 || !MeshFactory.HasMegaLandmark(id))
                {
                    if (mv != null)
                    {
                        if (mv.Root != null) Destroy(mv.Root.gameObject);
                        _megaViews.Remove(mv);
                    }
                    continue;
                }
                if (mv == null)
                {
                    mv = NewMegaView(id);
                    if (mv == null) continue;
                    _megaViews.Add(mv);
                }
                if (mv.Stages == done) continue;
                mv.Stages = done;
                mv.Filter.sharedMesh = MeshFactory.Megaproject(id, done);
                mv.Label = Strings.F("world.mega.label", Strings.MegaprojectName(id), done, def.StageCount);
                mv.Complete = done >= def.StageCount;
            }
        }

        private MegaView FindMegaView(int id)
        {
            foreach (var mv in _megaViews) if (mv.Id == id) return mv;
            return null;
        }

        /// <summary>Creates a landmark object in its place; its mesh is set by the caller. Null when its anchor is missing.</summary>
        private MegaView NewMegaView(int id)
        {
            Transform parent = id == MegaprojectCatalog.TradeConcourse ? _station : _root;
            if (parent == null) return null;
            if (_megaMat == null)
            {
                _megaMat = new Material(_app.ToonMaterial);
                _megaMat.SetFloat("_Ambient", 0.5f);
                _megaMat.SetFloat("_RimStrength", 0.35f);
                _megaMat.SetFloat("_Emission", 2.2f);
            }
            var go = NewObject("Megaproject " + id, parent, MeshFactory.Megaproject(id, 1), _megaMat);
            var t = go.transform;
            switch (id)
            {
                case MegaprojectCatalog.OrbitalRing:
                    t.localRotation = MegaRingTilt;
                    break;
                case MegaprojectCatalog.DysonLattice:
                case MegaprojectCatalog.TradeConcourse:   // in the station's own frame, so it turns with the station
                    break;
                case MegaprojectCatalog.DeepSpaceArray:
                {
                    Vector3 dir = MegaDir(ArrayAzimuth, ArrayElevation);
                    t.localPosition = dir * ArrayDistance;
                    // The truss runs along the orbit; the dishes lean outwards, away from the star.
                    t.localRotation = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.z).normalized, Vector3.up);
                    t.localScale = Vector3.one * ArrayScale;
                    break;
                }
                case MegaprojectCatalog.StellarFoundry:
                {
                    // The intake faces the star and its draw beam ends at the lattice shell.
                    Vector3 dir = MegaDir(FoundryAzimuth, FoundryElevation);
                    t.localPosition = dir * (FoundryBeamEnd + FoundryScale * (0.6f + MeshFactory.FoundryBeamLength));
                    t.localRotation = Quaternion.LookRotation(-dir, Vector3.up);
                    t.localScale = Vector3.one * FoundryScale;
                    break;
                }
                default:
                    t.localPosition = Vector3.up * BeaconBase;
                    t.localScale = Vector3.one * BeaconScale;
                    break;
            }
            return new MegaView
            {
                Id = id,
                Root = t,
                Filter = go.GetComponent<MeshFilter>(),
                LabelId = "mega" + id,
            };
        }

        /// <summary>A unit direction from the star at an azimuth in the orbit plane and an elevation above it, in degrees.</summary>
        private static Vector3 MegaDir(float azimuthDeg, float elevationDeg)
        {
            float az = azimuthDeg * Mathf.Deg2Rad, el = elevationDeg * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(el) * Mathf.Cos(az), Mathf.Sin(el), Mathf.Cos(el) * Mathf.Sin(az));
        }

        /// <summary>Where a landmark's label hangs, spread so that the labels round the star do not stack.</summary>
        private Vector3 MegaLabelPoint(MegaView mv, out float lift)
        {
            lift = 18f;
            Vector3 p = mv.Root.position;
            switch (mv.Id)
            {
                // The two round the star hang on opposite sides, one below its anchor and one above.
                case MegaprojectCatalog.OrbitalRing:
                    lift = -12f;
                    return p + MegaRingTilt * new Vector3(-MeshFactory.MegaRingRadius, 0f, -0.35f);
                case MegaprojectCatalog.DysonLattice:
                    lift = 40f;
                    return p + new Vector3(MeshFactory.MegaLatticeRadius + 0.1f, 0f, -0.3f);
                case MegaprojectCatalog.TradeConcourse:
                    lift = -14f;   // under the station, whose own label hangs above it
                    return p;
                case MegaprojectCatalog.DeepSpaceArray:
                    return p + Vector3.up * (0.8f * ArrayScale);
                case MegaprojectCatalog.StellarFoundry:
                    return p + Vector3.up * (0.85f * FoundryScale);
                default:
                    return p + Vector3.up * ((0.6f + mv.Stages * MeshFactory.BeaconSection) * BeaconScale + 0.2f);
            }
        }

        /// <summary>Landmarks currently built in the system view (home system only). Used by the scripted smoke run.</summary>
        public int MegaLandmarkCount() { return _builtSystem == 0 ? _megaViews.Count : 0; }

        /// <summary>Stages a project's landmark shows, or 0 when it has none. Used by the scripted smoke run.</summary>
        public int MegaLandmarkStages(int id)
        {
            if (_builtSystem != 0) return 0;
            var mv = FindMegaView(id);
            return mv != null ? mv.Stages : 0;
        }
    }
}
