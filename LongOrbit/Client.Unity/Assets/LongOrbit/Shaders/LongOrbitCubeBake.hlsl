// LongOrbitCubeBake.hlsl: the vertex half of every CubeBake pass (Client/CubeBake.cs).
// CubeBake.RenderFace draws 3 vertices with no mesh; this builds the full-screen triangle and the
// cube direction of each pixel from the face globals RenderFace sets. Plain HLSL, no URP include
// needed. Use in a pass with "Cull Off ZWrite Off ZTest Always":
//
//   #pragma target 3.5                         // SV_VertexID
//   #include "../LongOrbitCubeBake.hlsl"       // from Shaders/Resources
//   #pragma vertex LOCubeBakeVert
//   float4 frag(LOCubeBakeVaryings i) : SV_Target { float3 dir = normalize(i.dir); ... }
//
// Interpolate dir and normalise it per pixel: it is linear across the face, its length is not.
#ifndef LONGORBIT_CUBEBAKE_INCLUDED
#define LONGORBIT_CUBEBAKE_INCLUDED

// Globals (outside any per-material buffer), set by CubeBake.RenderFace for the face being drawn.
float4 _LO_FaceForward;   // xyz: the face's centre direction
float4 _LO_FaceRight;     // xyz: the direction uv.x runs along
float4 _LO_FaceUp;        // xyz: the direction uv.y runs along
float _LO_FlipY;          // 1 on OpenGL / GLES, where clip y = +1 is the face's last row

struct LOCubeBakeVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;    // 0..1 across the face, after the flip
    float3 dir : TEXCOORD1;   // cube direction, not normalised
};

LOCubeBakeVaryings LOCubeBakeVert(uint vertexID : SV_VertexID)
{
    LOCubeBakeVaryings o;
    // Vertices 0, 1, 2 -> clip (-1,-1), (3,-1), (-1,3): one triangle covering the whole face.
    float2 corner = float2((vertexID << 1) & 2, vertexID & 2);
    o.positionCS = float4(corner * 2.0 - 1.0, 0.5, 1.0);
    float2 uv = corner;
    if (_LO_FlipY > 0.5) uv.y = 1.0 - uv.y;
    o.uv = uv;
    o.dir = _LO_FaceForward.xyz + (uv.x * 2.0 - 1.0) * _LO_FaceRight.xyz + (uv.y * 2.0 - 1.0) * _LO_FaceUp.xyz;
    return o;
}

#endif // LONGORBIT_CUBEBAKE_INCLUDED
