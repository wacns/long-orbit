using UnityEngine;
using UnityEngine.Rendering;

namespace LongOrbit.Client
{
    /// <summary>
    /// Bakes procedural cube maps at run time, one face per call (the planet surface cubes, the
    /// per-system sky). Shared by the art tracks; the API is frozen (v0.27.0 art seam).
    ///
    /// <code>
    /// var cube = CubeBake.NewCube(512, true);
    /// for (int face = 0; face &lt; 6; face++) CubeBake.RenderFace(cube, face, bakeMaterial, 0);   // e.g. one face per frame
    /// CubeBake.Finish(cube);   // builds the mips
    /// </code>
    ///
    /// THE SHADER CONTRACT. RenderFace draws one triangle of 3 vertices with no mesh
    /// (CommandBuffer.DrawProcedural, identity matrix): the bake pass gets only SV_VertexID and
    /// must build the full-screen triangle itself. Shaders/LongOrbitCubeBake.hlsl does exactly
    /// that; include it ("../LongOrbitCubeBake.hlsl" from Shaders/Resources) and use
    /// <c>#pragma vertex LOCubeBakeVert</c>. Its output carries the cube direction of the pixel:
    ///
    ///   clip   = (-1,-1), (3,-1), (-1,3) for vertex 0, 1, 2 (z 0.5, w 1)
    ///   uv     = clip.xy * 0.5 + 0.5, then uv.y = 1 - uv.y when _LO_FlipY > 0.5
    ///   dir    = normalize(F + (uv.x*2-1) * R + (uv.y*2-1) * U)
    ///
    /// with the globals F = _LO_FaceForward, R = _LO_FaceRight, U = _LO_FaceUp (float4, w 0) and
    /// _LO_FlipY (0 or 1) that RenderFace sets for the face. Sampling the finished cube with
    /// texCUBE/SAMPLE_TEXTURECUBE in direction d returns what the bake wrote for d. The pass must
    /// be "Cull Off ZWrite Off ZTest Always" (no depth buffer is bound), compile with
    /// "#pragma target 3.5" (SV_VertexID) and write linear values: the cube is ARGB32 with no
    /// sRGB conversion.
    ///
    /// The face table is the D3D/OpenGL cube-map layout (major axis F, s along R, t along -U).
    /// D3D, Metal and Vulkan put clip y = +1 on the first texel row (t = 0) of a face; desktop
    /// and ES OpenGL put it on the last, so _LO_FlipY is 1 exactly where
    /// SystemInfo.graphicsUVStartsAtTop is false.
    /// </summary>
    public static class CubeBake
    {
        public static readonly int FaceForwardId = Shader.PropertyToID("_LO_FaceForward");
        public static readonly int FaceRightId = Shader.PropertyToID("_LO_FaceRight");
        public static readonly int FaceUpId = Shader.PropertyToID("_LO_FaceUp");
        public static readonly int FlipYId = Shader.PropertyToID("_LO_FlipY");

        // Per CubemapFace (PositiveX, NegativeX, PositiveY, NegativeY, PositiveZ, NegativeZ).
        private static readonly Vector3[] Forward =
        {
            new Vector3(1, 0, 0), new Vector3(-1, 0, 0), new Vector3(0, 1, 0), new Vector3(0, -1, 0), new Vector3(0, 0, 1), new Vector3(0, 0, -1),
        };
        private static readonly Vector3[] Right =
        {
            new Vector3(0, 0, -1), new Vector3(0, 0, 1), new Vector3(1, 0, 0), new Vector3(1, 0, 0), new Vector3(1, 0, 0), new Vector3(-1, 0, 0),
        };
        private static readonly Vector3[] Up =
        {
            new Vector3(0, 1, 0), new Vector3(0, 1, 0), new Vector3(0, 0, -1), new Vector3(0, 0, 1), new Vector3(0, 1, 0), new Vector3(0, 1, 0),
        };

        private static CommandBuffer _buffer;

        /// <summary>The direction at the centre of a face (face 0 to 5, in CubemapFace order).</summary>
        public static Vector3 FaceForward(int face) { return Forward[face]; }

        /// <summary>The direction the face's u (x) coordinate runs along.</summary>
        public static Vector3 FaceRight(int face) { return Right[face]; }

        /// <summary>The direction the face's v (y) coordinate runs along, as the bake shader sees it.</summary>
        public static Vector3 FaceUp(int face) { return Up[face]; }

        /// <summary>The bake direction (not normalised) for a face and a uv in 0..1, the same sum the shader makes.</summary>
        public static Vector3 Direction(int face, Vector2 uv)
        {
            return Forward[face] + (uv.x * 2f - 1f) * Right[face] + (uv.y * 2f - 1f) * Up[face];
        }

        /// <summary>
        /// A new linear ARGB32 cube render texture of <paramref name="size"/> pixels a face, created
        /// and ready to bake into: trilinear, clamped, with a mip chain if <paramref name="mips"/>
        /// (built by <see cref="Finish"/>, never automatically). The caller releases it (<see cref="Release"/>).
        /// </summary>
        public static RenderTexture NewCube(int size, bool mips)
        {
            var desc = new RenderTextureDescriptor(size, size, RenderTextureFormat.ARGB32, 0)
            {
                dimension = TextureDimension.Cube,
                useMipMap = mips,
                autoGenerateMips = false,
                sRGB = false,
                msaaSamples = 1,
            };
            var cube = new RenderTexture(desc)
            {
                name = "CubeBake " + size,
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            cube.Create();
            return cube;
        }

        /// <summary>
        /// Draws one face of <paramref name="cube"/> (0 to 5, CubemapFace order) with a full-screen
        /// pass of <paramref name="mat"/>. Sets the face globals (_LO_FaceForward, _LO_FaceRight,
        /// _LO_FaceUp, _LO_FlipY) first; they keep these values until the next call. The
        /// active render target is as it was afterwards.
        /// </summary>
        public static void RenderFace(RenderTexture cube, int face, Material mat, int pass)
        {
            if (cube == null || mat == null || face < 0 || face > 5) return;
            if (!cube.IsCreated()) cube.Create();
            if (_buffer == null) _buffer = new CommandBuffer { name = "CubeBake" };
            var previous = RenderTexture.active;

            var cb = _buffer;
            cb.Clear();
            cb.SetGlobalVector(FaceForwardId, Forward[face]);
            cb.SetGlobalVector(FaceRightId, Right[face]);
            cb.SetGlobalVector(FaceUpId, Up[face]);
            cb.SetGlobalFloat(FlipYId, SystemInfo.graphicsUVStartsAtTop ? 0f : 1f);
            cb.SetRenderTarget(new RenderTargetIdentifier(cube), 0, (CubemapFace)face);
            cb.DrawProcedural(Matrix4x4.identity, mat, pass, MeshTopology.Triangles, 3);
            Graphics.ExecuteCommandBuffer(cb);
            cb.Clear();

            RenderTexture.active = previous;
        }

        /// <summary>Builds the mip chain once every face has been drawn (does nothing for a cube without mips).</summary>
        public static void Finish(RenderTexture cube)
        {
            if (cube != null && cube.useMipMap) cube.GenerateMips();
        }

        /// <summary>Releases and destroys a cube made by <see cref="NewCube"/>. Safe with null.</summary>
        public static void Release(RenderTexture cube)
        {
            if (cube == null) return;
            cube.Release();
            if (Application.isPlaying) Object.Destroy(cube);
            else Object.DestroyImmediate(cube);   // editor tools (IconRenderer) bake outside play mode
        }
    }
}
