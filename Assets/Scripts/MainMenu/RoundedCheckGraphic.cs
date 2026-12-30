using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Pen checkmark (two strokes) drawn as one filled outline: round caps at both ends, a round join on the
/// outer side of the corner and a mitred inner corner. <see cref="Progress"/> reveals it along the pen path,
/// so the draw-on animation keeps a rounded tip.
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public class RoundedCheckGraphic : MaskableGraphic
{
    private const int ArcSteps = 10;

    [SerializeField] private Vector2 start = new Vector2(-9f, 2f);
    [SerializeField] private Vector2 corner = new Vector2(-2f, -8f);
    [SerializeField] private Vector2 end = new Vector2(12f, 12f);
    [SerializeField] private float thickness = 3.5f;
    [SerializeField, Range(0f, 1f)] private float progress = 1f;

    private readonly List<Vector2> _outline = new List<Vector2>(64);
    private readonly List<int> _indices = new List<int>(64);
    private readonly List<int> _remaining = new List<int>(64);

    public float Progress
    {
        get => progress;
        set
        {
            float clamped = Mathf.Clamp01(value);
            if (Mathf.Approximately(clamped, progress))
                return;
            progress = clamped;
            SetVerticesDirty();
        }
    }

    public void Configure(Vector2 startPoint, Vector2 cornerPoint, Vector2 endPoint, float strokeThickness, bool lit)
    {
        start = startPoint;
        corner = cornerPoint;
        end = endPoint;
        thickness = strokeThickness;
        progress = 1f;
        if (lit)
            WorldUiMaterials.ApplyLit(this);
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (!BuildOutline())
            return;

        Color32 tint = color;
        for (int i = 0; i < _outline.Count; i++)
            vh.AddVert(_outline[i], tint, Vector2.zero);

        Triangulate();
        for (int i = 0; i + 2 < _indices.Count; i += 3)
            vh.AddTriangle(_indices[i], _indices[i + 1], _indices[i + 2]);
    }

    // Outline of the part of the check covered by <progress>, walked clockwise.
    private bool BuildOutline()
    {
        _outline.Clear();
        float radius = thickness * 0.5f;
        float firstLength = Vector2.Distance(start, corner);
        float secondLength = Vector2.Distance(corner, end);
        float drawn = progress * (firstLength + secondLength);
        if (radius <= 0f || drawn <= 0.01f || firstLength < 0.001f || secondLength < 0.001f)
            return false;

        Vector2 a = start;
        Vector2 b;
        Vector2 c;
        Vector2 d1 = (corner - start) / firstLength;
        Vector2 d2;
        bool hasCorner;
        if (drawn < firstLength - 0.001f)
        {
            // Still on the first stroke: a straight continuation keeps the tip cap round.
            b = start + d1 * drawn;
            d2 = d1;
            c = b + d1 * 0.001f;
            hasCorner = false;
        }
        else
        {
            b = corner;
            d2 = (end - corner) / secondLength;
            float t = Mathf.Clamp01((drawn - firstLength) / secondLength);
            c = corner + d2 * (t * secondLength);
            hasCorner = t * secondLength > 0.001f && Mathf.Abs(Cross(d1, d2)) > 0.001f;
            if (!hasCorner)
            {
                d2 = d1;
                c = b + d1 * Mathf.Max(t * secondLength, 0.001f);
            }
        }

        Vector2 n1 = Left(d1);
        Vector2 n2 = Left(d2);
        bool leftTurn = hasCorner && Cross(d1, d2) > 0f;
        bool rightTurn = hasCorner && Cross(d1, d2) < 0f;

        Vector2 startRight = a - n1 * radius;
        Vector2 startLeft = a + n1 * radius;
        _outline.Add(startRight);
        AddArc(a, startRight, startLeft, false);
        _outline.Add(startLeft);

        if (rightTurn)
        {
            Vector2 from = b + n1 * radius;
            Vector2 to = b + n2 * radius;
            _outline.Add(from);
            AddArc(b, from, to, true);
            _outline.Add(to);
        }
        else
        {
            _outline.Add(hasCorner
                ? Intersect(a + n1 * radius, d1, b + n2 * radius, d2, b + n1 * radius)
                : b + n1 * radius);
        }

        Vector2 endLeft = c + n2 * radius;
        Vector2 endRight = c - n2 * radius;
        _outline.Add(endLeft);
        AddArc(c, endLeft, endRight, false);
        _outline.Add(endRight);

        if (leftTurn)
        {
            Vector2 from = b - n2 * radius;
            Vector2 to = b - n1 * radius;
            _outline.Add(from);
            AddArc(b, from, to, false);
            _outline.Add(to);
        }
        else
        {
            _outline.Add(hasCorner
                ? Intersect(b - n2 * radius, d2, a - n1 * radius, d1, b - n1 * radius)
                : b - n1 * radius);
        }

        return _outline.Count >= 3;
    }

    // Interior arc points from -> to around center (endpoints themselves are added by the caller).
    private void AddArc(Vector2 center, Vector2 from, Vector2 to, bool counterClockwise)
    {
        float a0 = Mathf.Atan2(from.y - center.y, from.x - center.x);
        float a1 = Mathf.Atan2(to.y - center.y, to.x - center.x);
        if (counterClockwise)
        {
            while (a1 <= a0 + 1e-4f)
                a1 += Mathf.PI * 2f;
        }
        else
        {
            while (a1 >= a0 - 1e-4f)
                a1 -= Mathf.PI * 2f;
        }

        float radius = Vector2.Distance(center, from);
        for (int i = 1; i < ArcSteps; i++)
        {
            float angle = Mathf.Lerp(a0, a1, i / (float)ArcSteps);
            _outline.Add(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
        }
    }

    private static Vector2 Intersect(Vector2 p, Vector2 d, Vector2 q, Vector2 e, Vector2 fallback)
    {
        float denominator = Cross(d, e);
        if (Mathf.Abs(denominator) < 1e-5f)
            return fallback;
        float t = Cross(q - p, e) / denominator;
        return p + d * t;
    }

    private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    private static Vector2 Left(Vector2 d) => new Vector2(-d.y, d.x);

    // Ear clipping of the simple outline polygon.
    private void Triangulate()
    {
        _indices.Clear();
        _remaining.Clear();
        int count = _outline.Count;
        float area = 0f;
        for (int i = 0; i < count; i++)
            area += Cross(_outline[i], _outline[(i + 1) % count]);

        if (area > 0f)
        {
            for (int i = 0; i < count; i++)
                _remaining.Add(i);
        }
        else
        {
            for (int i = count - 1; i >= 0; i--)
                _remaining.Add(i);
        }

        int guard = count * count;
        while (_remaining.Count > 3 && guard-- > 0)
        {
            bool clipped = false;
            int n = _remaining.Count;
            for (int i = 0; i < n; i++)
            {
                int prev = _remaining[(i + n - 1) % n];
                int cur = _remaining[i];
                int next = _remaining[(i + 1) % n];
                Vector2 pa = _outline[prev];
                Vector2 pb = _outline[cur];
                Vector2 pc = _outline[next];
                if (Cross(pb - pa, pc - pb) <= 1e-6f)
                    continue;

                bool contains = false;
                for (int k = 0; k < n && !contains; k++)
                {
                    int idx = _remaining[k];
                    if (idx == prev || idx == cur || idx == next)
                        continue;
                    contains = Inside(pa, pb, pc, _outline[idx]);
                }

                if (contains)
                    continue;

                _indices.Add(prev);
                _indices.Add(cur);
                _indices.Add(next);
                _remaining.RemoveAt(i);
                clipped = true;
                break;
            }

            if (!clipped)
                break;
        }

        if (_remaining.Count == 3)
        {
            _indices.Add(_remaining[0]);
            _indices.Add(_remaining[1]);
            _indices.Add(_remaining[2]);
        }
    }

    private static bool Inside(Vector2 a, Vector2 b, Vector2 c, Vector2 p)
    {
        const float eps = 1e-5f;
        float d1 = Cross(b - a, p - a);
        float d2 = Cross(c - b, p - b);
        float d3 = Cross(a - c, p - c);
        return d1 >= -eps && d2 >= -eps && d3 >= -eps;
    }
}
