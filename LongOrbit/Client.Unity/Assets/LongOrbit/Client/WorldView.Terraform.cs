using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// The look of terraformed worlds (v0.21.0). Each world's material follows the stages done on
    /// it (PlanetLook.TerraformLook), the same in the system view and the colony close-up, which
    /// share the world's material. A stage that finishes while the player watches blends in over a
    /// few seconds; the first look, a long gap since the last frame and reduced motion show the
    /// new look at once. The material is only touched while the look changes.
    /// </summary>
    public sealed partial class WorldView
    {
        /// <summary>Seconds a finished stage takes to blend into the world's look.</summary>
        private const float TerraformBlendSeconds = 3f;

        private void UpdateTerraformLook(BodyView bv, Game game, BodyState state, bool animate)
        {
            int done = state != null && state.Surveyed ? game.TerraformStagesDone(bv.Layout.Id) : 0;
            var target = PlanetLook.TerraformLook.Of(bv.ShownType, done);
            if (bv.TerraKnown && bv.TerraShown.Same(target)) return;

            var shown = bv.TerraKnown && animate
                ? PlanetLook.TerraformLook.Towards(bv.TerraShown, target, Time.unscaledDeltaTime / TerraformBlendSeconds)
                : target;
            bv.TerraKnown = true;
            bv.TerraShown = shown;
            // Material properties and the biome LUT only (at most one LUT upload per 1/32 step of the
            // blend): the baked cube holds the shape alone, so terraforming never re-bakes it.
            PlanetLook.ApplyTerraform(bv.Mat, bv.HaloMat, bv.ShownType, bv.Layout.VisualSeed, shown);
            bv.CityShown = -1f;   // ApplyTerraform starts from Apply, which switched the city lights off
        }

        /// <summary>How far the shown look of a world is terraformed (its life channel, 0 to 1). Used by the scripted smoke run.</summary>
        public float TerraformShown(int bodyId)
        {
            var v = FindView(bodyId);
            return v != null && v.TerraKnown ? Mathf.Max(v.TerraShown.Air, v.TerraShown.Life) : 0f;
        }
    }
}
