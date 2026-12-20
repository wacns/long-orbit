using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// The space parts of the system view: the star field, the star with its glow and corona, and
    /// the orbit lines. Moved here unchanged from WorldView.cs (v0.27.0 art seam) so the space look
    /// can change in its own file.
    /// </summary>
    public sealed partial class WorldView
    {
        /// <summary>The background star field (Init). It follows the camera in UpdateWorld.</summary>
        private Transform BuildStarField()
        {
            var stars = NewObject("Stars", null, MeshFactory.StarField(7, _app.SkyMaterial == null), Additive(Color.white, 1.4f, 2.5f));
            return stars.transform;
        }

        /// <summary>The system's star, its glow billboard and its corona, under the system root (Rebuild).</summary>
        private void BuildStar(Color starColor)
        {
            var sunMat = new Material(_app.PlanetMaterial);
            PlanetLook.ApplyStar(sunMat, starColor);
            var sun = NewObject("Star", _root, MeshFactory.SmoothSphere(4), sunMat);
            sun.transform.localScale = Vector3.one * 1.15f;
            _sunGlow = NewObject("StarGlow", _root, MeshFactory.GlowQuad(), Additive(starColor, 0.8f, 2.4f)).transform;
            _sunGlow.localScale = Vector3.one * 7.5f;
            BuildCorona(starColor);
        }

        /// <summary>A flat circular orbit line of <paramref name="points"/> points around the star, under the system root (Rebuild).</summary>
        private LineRenderer BuildOrbitLine(string name, float width, Color color, int points, float radius)
        {
            var orbit = NewLine(name, _root, width, color, true);
            orbit.positionCount = points;
            for (int i = 0; i < points; i++)
            {
                float a = Mathf.PI * 2f * i / (float)points;
                orbit.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0, Mathf.Sin(a) * radius));
            }
            return orbit;
        }
    }
}
