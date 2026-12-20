using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// The planet parts of the system view: a world's surface look and atmosphere colour, and its
    /// ring. Moved here unchanged from WorldView.cs (v0.27.0 art seam) so the planet look can change
    /// in its own file. v0.27.0: every world is bound to its baked look (PlanetLook.Bind,
    /// PlanetBaker), its halo scatters light, and the warm-up puts the baked look on stage.
    /// </summary>
    public sealed partial class WorldView
    {
        private static readonly int ScatterId = Shader.PropertyToID("_Scatter");
        private static readonly int BakedId = Shader.PropertyToID("_Baked");
        private static readonly int WarmCityLightsId = Shader.PropertyToID("_CityLights");
        private static readonly int WarmCityDirId = Shader.PropertyToID("_CityDir");

        /// <summary>A seed of its own for the warm-up globes (their cubes are released after the warm-up).</summary>
        private const long WarmPlanetSeed = 731_204_557L;

        /// <summary>
        /// Shows a world as <paramref name="type"/> (UpdateWorld, whenever the shown type changes):
        /// its mesh, surface material and atmosphere halo.
        /// </summary>
        private void ApplyBodyLook(BodyView bv, BodyType type)
        {
            bv.Filter.sharedMesh = MeshFactory.Planet(type, bv.Layout.VisualSeed);
            PlanetLook.Apply(bv.Mat, type, bv.Layout.VisualSeed);
            bv.HaloMat.SetColor("_BaseColor", PlanetLook.Atmosphere(type, bv.Layout.VisualSeed));
            bv.HaloMat.SetFloat("_Intensity", PlanetLook.AtmosphereStrength(type));
            // The baked look: the frame properties, the biome LUT and the surface cube (baked over the
            // next frames, a few worlds a frame; the procedural look shows until then, or for good
            // without the bake shader).
            PlanetLook.Bind(bv.Filter.GetComponent<Renderer>(), bv.Mat, type, bv.Layout.VisualSeed);
            bv.HaloMat.SetFloat(ScatterId, 1f);   // in-game halos scatter; the app icon's stays classic
        }

        /// <summary>The ring of a ringed world, under its body root (Rebuild). Does nothing for a world without one.</summary>
        private void BuildRing(BodyView bv, BodyLayout layout)
        {
            if (layout.HasRing)
            {
                var ringMat = new Material(_app.AlphaMaterial) { renderQueue = 2995 };
                ringMat.SetFloat("_Cull", 0f);
                var ring = NewObject("Ring", bv.Root, MeshFactory.Ring(1.35f, 2.1f, new Color(0.95f, 0.85f, 0.65f, 0.55f), new Color(0.8f, 0.6f, 0.5f, 0.05f)), ringMat);
                ring.transform.localScale = Vector3.one * (ViewRadius(layout));
                ring.transform.localRotation = Quaternion.Euler(18f, 0, 9f);
            }
        }

        // ------------------------------------------------------------------ warm-up

        /// <summary>
        /// The planet look's warm-up (BeginWarmup): the current system's small cubes are baked now,
        /// which also compiles the bake shader, and five objects go on stage so every path of the
        /// planet and atmosphere shaders is drawn once under the loading screen: a baked rocky globe
        /// with detail and a hero cube (256), an ocean globe with clouds and city lights, a gas giant,
        /// an unbaked globe (_Baked 0) and a scattering halo. EndWarmup removes the objects and the
        /// materials; PlanetBaker and PlanetLook release their cubes and LUTs on the next frame.
        /// </summary>
        partial void WarmPlanets(Transform root, List<Material> mats)
        {
            // The globes share a mesh the system has already drawn, so the vertex layout is the planets'.
            Mesh mesh = null;
            foreach (var bv in _bodies)
                if (mesh == null && bv.Filter != null && bv.Filter.sharedMesh != null) mesh = bv.Filter.sharedMesh;
            if (mesh == null) mesh = MeshFactory.Planet(BodyType.Rocky, WarmPlanetSeed);
            int slot = 10;   // after BeginWarmup's own ten places

            var rocky = WarmGlobe(root, mats, mesh, slot++, BodyType.Rocky, true);

            var ocean = WarmGlobe(root, mats, mesh, slot, BodyType.Ocean, true);
            var oceanMat = ocean.sharedMaterial;
            Vector3 city = new Vector3(0f, 0.4f, -0.92f).normalized;   // towards the camera
            oceanMat.SetVector(WarmCityDirId, new Vector4(city.x, city.y, city.z, Mathf.Cos(30f * Mathf.Deg2Rad)));
            oceanMat.SetFloat(WarmCityLightsId, 1f);

            // A scattering halo round the ocean globe, as in the game.
            const float haloScale = 1.14f;
            var haloMat = new Material(_app.AtmosphereMaterial);
            mats.Add(haloMat);
            haloMat.SetFloat("_Edge", Mathf.Sqrt(1f - 1f / (haloScale * haloScale)));
            haloMat.SetColor("_BaseColor", PlanetLook.Atmosphere(BodyType.Ocean, WarmPlanetSeed));
            haloMat.SetFloat("_Intensity", PlanetLook.AtmosphereStrength(BodyType.Ocean));
            haloMat.SetFloat(ScatterId, 1f);
            var halo = NewObject("Planet halo", root, MeshFactory.SmoothSphere(3), haloMat).transform;
            Place(halo, slot++);
            halo.localScale *= haloScale;

            WarmGlobe(root, mats, mesh, slot++, BodyType.GasGiant, true);
            WarmGlobe(root, mats, mesh, slot++, BodyType.Rocky, false);   // the procedural path: no Bind, _Baked 0

            PlanetBaker.FlushSmall();               // the system's cubes and the warm-up globes'
            PlanetBaker.BakeHeroNow(rocky, 256);    // the large bake, and a hero cube on stage
        }

        /// <summary>One warm-up globe with a material of its own (added to <paramref name="mats"/>), bound to the baked look if <paramref name="baked"/>.</summary>
        private Renderer WarmGlobe(Transform root, List<Material> mats, Mesh mesh, int slot, BodyType type, bool baked)
        {
            var mat = new Material(_app.PlanetMaterial);
            mats.Add(mat);
            long seed = WarmPlanetSeed + (long)type * 7919L;
            PlanetLook.Apply(mat, type, seed);
            var go = NewObject("Planet " + type + (baked ? " baked" : " procedural"), root, mesh, mat);
            Place(go.transform, slot);
            var r = go.GetComponent<Renderer>();
            if (baked) PlanetLook.Bind(r, mat, type, seed);
            return r;
        }

        // ------------------------------------------------------------------ for the scripted run

        /// <summary>The globe renderer of a world in the shown system, or null.</summary>
        public Renderer BodyRenderer(int bodyId)
        {
            var v = FindView(bodyId);
            return v != null && v.Filter != null ? v.Filter.GetComponent<Renderer>() : null;
        }

        /// <summary>A world's surface material in the shown system, or null.</summary>
        public Material BodyMaterial(int bodyId)
        {
            var v = FindView(bodyId);
            return v != null ? v.Mat : null;
        }

        /// <summary>How many worlds of the shown system have a baked cube bound (PlanetBaker), of <paramref name="total"/>.</summary>
        public int CountBakedWorlds(out int total)
        {
            total = _bodies.Count;
            int baked = 0;
            foreach (var bv in _bodies)
                if (bv.Filter != null && PlanetBaker.IsBaked(bv.Filter.GetComponent<Renderer>())) baked++;
            return baked;
        }

        /// <summary>How many worlds of the shown system have _Baked above 0 on their material (0 when the shader has no such property).</summary>
        public int CountBakedMaterials()
        {
            int baked = 0;
            foreach (var bv in _bodies)
                if (bv.Mat != null && bv.Mat.HasProperty(BakedId) && bv.Mat.GetFloat(BakedId) > 0.5f) baked++;
            return baked;
        }
    }
}
