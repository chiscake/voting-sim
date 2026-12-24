using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Feeds rectangle geometry to <c>VotingSim/WorldUI URP Lit AA</c> so thin World Space UI shapes
/// (ballot rules, checkbox frames and fills) are drawn with analytic anti-aliasing instead of
/// dropping out or breaking into dashes when they are thinner than a screen pixel.
/// Writes, per vertex: uv0.xy = position relative to the rect centre and uv1.xy = rect half size
/// (both in local canvas units), uv1.z = 1 to mark the quad as expandable.
/// The canvas must enable <see cref="AdditionalCanvasShaderChannels.TexCoord1"/>.
/// </summary>
[RequireComponent(typeof(Graphic))]
[DisallowMultipleComponent]
public sealed class WorldUiShapeAA : BaseMeshEffect
{
    private const float ExpandedFlag = 1f;

    public override void ModifyMesh(VertexHelper vh)
    {
        if (!IsActive() || vh.currentVertCount == 0)
            return;

        RectTransform rt = transform as RectTransform;
        if (rt == null)
            return;

        // Rect centre in local space (the pivot is the local origin).
        Rect rect = rt.rect;
        Vector2 centre = rect.center;
        Vector2 halfSize = rect.size * 0.5f;

        // Only a plain quad has straight, axis-aligned edges matching the rect; leave other meshes untouched.
        bool isQuad = vh.currentVertCount == 4;

        UIVertex v = default;
        for (int i = 0; i < vh.currentVertCount; i++)
        {
            vh.PopulateUIVertex(ref v, i);
            Vector2 local = new Vector2(v.position.x, v.position.y) - centre;
            v.uv0 = new Vector4(local.x, local.y, 0f, 0f);
            v.uv1 = new Vector4(halfSize.x, halfSize.y, isQuad ? ExpandedFlag : 0f, 0f);
            vh.SetUIVertex(v, i);
        }
    }
}
