using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// The planet parts of the system view: a world's surface look and atmosphere colour, and its
    /// ring. Moved here unchanged from WorldView.cs (v0.27.0 art seam) so the planet look can change
    /// in its own file.
    /// </summary>
    public sealed partial class WorldView
    {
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
        }

        /// <summary>The ring of a ringed world, under its body root (Rebuild). Does nothing for a world without one.</summary>
        private void BuildRing(BodyView bv, BodyLayout layout)
        {
            if (layout.HasRing)
            {
                var ringMat = new Material(_app.AlphaMaterial);
                ringMat.SetFloat("_Cull", 0f);
                var ring = NewObject("Ring", bv.Root, MeshFactory.Ring(1.35f, 2.1f, new Color(0.95f, 0.85f, 0.65f, 0.55f), new Color(0.8f, 0.6f, 0.5f, 0.05f)), ringMat);
                ring.transform.localScale = Vector3.one * (ViewRadius(layout));
                ring.transform.localRotation = Quaternion.Euler(18f, 0, 9f);
            }
        }
    }
}
