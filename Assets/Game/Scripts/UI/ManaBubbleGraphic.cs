using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Untextured with a soft rim and small reflections; the hit area matches the circle.
[RequireComponent(typeof(CanvasRenderer))]
public sealed class ManaBubbleGraphic : MaskableGraphic, IPointerClickHandler, ICanvasRaycastFilter
{
    private const int Segments = 40;
    internal event Action<ManaBubbleGraphic> Clicked;

    public void OnPointerClick(PointerEventData eventData)
    {
        if (isActiveAndEnabled && raycastTarget && eventData.button == PointerEventData.InputButton.Left)
            Clicked?.Invoke(this);
    }

    public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screenPoint, eventCamera, out Vector2 point))
            return false;
        Rect rect = rectTransform.rect;
        float radius = Mathf.Min(rect.width, rect.height) * 0.5f;
        return radius > 0f && (point - rect.center).sqrMagnitude <= radius * radius;
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect rect = GetPixelAdjustedRect();
        float radius = Mathf.Min(rect.width, rect.height) * 0.5f;
        if (radius <= 0f) return;

        int center = mesh.currentVertCount;
        mesh.AddVert(rect.center, Tint(0.55f, 0.42f), Vector2.zero);
        int inner = AddRing(mesh, rect.center, Vector2.one * (radius * 0.74f), Tint(0.18f, 0.55f));
        for (int i = 0; i < Segments; i++) mesh.AddTriangle(center, inner + (i + 1) % Segments, inner + i);
        int rim = AddRing(mesh, rect.center, Vector2.one * (radius * 0.94f), Tint(0.72f, 1f));
        int edge = AddRing(mesh, rect.center, Vector2.one * radius, Tint(0.8f, 0f));
        JoinRings(mesh, inner, rim);
        JoinRings(mesh, rim, edge);

        AddReflection(mesh, rect.center + new Vector2(-0.36f, 0.43f) * radius,
            new Vector2(0.26f, 0.13f) * radius, 0.86f);
        AddReflection(mesh, rect.center + new Vector2(0.48f, -0.40f) * radius,
            new Vector2(0.12f, 0.095f) * radius, 0.46f);
    }

    private Color Tint(float white, float opacity)
    {
        Color tinted = Color.Lerp(color, Color.white, white);
        tinted.a = color.a * opacity;
        return tinted;
    }

    private void AddReflection(VertexHelper mesh, Vector2 center, Vector2 radius, float opacity)
    {
        int middle = mesh.currentVertCount;
        mesh.AddVert(center, Tint(1f, opacity), Vector2.zero);
        int outline = AddRing(mesh, center, radius, Tint(1f, 0f));
        for (int i = 0; i < Segments; i++) mesh.AddTriangle(middle, outline + (i + 1) % Segments, outline + i);
    }

    private static int AddRing(VertexHelper mesh, Vector2 center, Vector2 radius, Color tint)
    {
        int start = mesh.currentVertCount;
        for (int i = 0; i < Segments; i++)
        {
            float angle = i * (2f * Mathf.PI / Segments);
            Vector2 point = center + new Vector2(Mathf.Cos(angle) * radius.x, Mathf.Sin(angle) * radius.y);
            mesh.AddVert(point, tint, Vector2.zero);
        }
        return start;
    }

    private static void JoinRings(VertexHelper mesh, int inner, int outer)
    {
        for (int i = 0; i < Segments; i++)
        {
            int next = (i + 1) % Segments;
            mesh.AddTriangle(inner + i, outer + next, outer + i);
            mesh.AddTriangle(inner + i, inner + next, outer + next);
        }
    }
}
