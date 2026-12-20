using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// Holds the GPU resources of the space look that WorldView creates at run time (the baked sky
    /// cubes and the star-sprite meshes) and frees them when the view goes: it sits on a child of
    /// the view's object, which the app destroys on quit and when a failed startup is retried.
    /// Its own component (rather than an OnDestroy on WorldView) so no other part of WorldView has
    /// to share a Unity message with it.
    /// </summary>
    public sealed class SpaceResources : MonoBehaviour
    {
        /// <summary>The sky cube bound as _LO_SkyCube, or null.</summary>
        public RenderTexture SkyLive;
        /// <summary>The cube being baked a face per frame, or null.</summary>
        public RenderTexture SkyPending;
        public Mesh HeroMesh, MidMesh;

        /// <summary>The bake's material, made from Hidden/LongOrbit/SkyBake.</summary>
        public Material SkyBakeMaterial;

        public static readonly int SkyCubeId = Shader.PropertyToID("_LO_SkyCube");
        public static readonly int SkyCubeReadyId = Shader.PropertyToID("_LO_SkyCubeReady");
        public static readonly int SkyTintId = Shader.PropertyToID("_LO_SkyTint");
        public static readonly int SkySeedId = Shader.PropertyToID("_LO_SkySeed");

        /// <summary>The sky tint before the first read-back (linear rgb).</summary>
        public static readonly Vector4 DefaultSkyTint = new Vector4(0.03f, 0.035f, 0.06f, 1f);

        private void OnDestroy()
        {
            // Nothing may sample a released cube: readers fall back to their own look at 0.
            Shader.SetGlobalFloat(SkyCubeReadyId, 0f);
            CubeBake.Release(SkyLive);
            CubeBake.Release(SkyPending);
            SkyLive = null;
            SkyPending = null;
            if (HeroMesh != null) Destroy(HeroMesh);
            if (MidMesh != null) Destroy(MidMesh);
            if (SkyBakeMaterial != null) Destroy(SkyBakeMaterial);
        }
    }
}
