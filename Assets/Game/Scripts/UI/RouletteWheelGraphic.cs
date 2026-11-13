using UnityEngine;
using UnityEngine.UI;

// Code-drawn UI wheel: no texture assets or runtime GameObject generation.
[RequireComponent(typeof(CanvasRenderer))]
public sealed class RouletteWheelGraphic : MaskableGraphic
{
    [SerializeField] private Color waterColor = new Color(0.16f, 0.57f, 0.85f, 1f);
    [SerializeField] private Color plantColor = new Color(0.2f, 0.63f, 0.4f, 1f);
    [SerializeField] private Color fireColor = new Color(0.87f, 0.37f, 0.2f, 1f);
    [SerializeField] private Color allColor = new Color(0.7f, 0.48f, 0.14f, 1f);
    private readonly float[] shares = { 0.4f, 0.3f, 0.2f, 0.1f };

    public void Configure(float water, float plant, float fire, float all)
    {
        float total = Mathf.Max(0f, water) + Mathf.Max(0f, plant) + Mathf.Max(0f, fire) + Mathf.Max(0f, all);
        float[] values = { water, plant, fire, all };
        bool changed = false;
        for (int i = 0; i < shares.Length; i++)
        {
            float value = total > 0f ? Mathf.Max(0f, values[i]) / total : 0.25f;
            if (!Mathf.Approximately(shares[i], value)) { shares[i] = value; changed = true; }
        }
        if (changed) SetVerticesDirty();
    }

    public float TargetAngle(int index)
    {
        float accumulated = 0f;
        for (int i = 0; i < index; i++) accumulated += shares[i];
        return (accumulated + shares[index] * 0.5f) * 360f;
    }

    public Vector2 LabelPosition(int index)
    {
        float angle = (90f - TargetAngle(index)) * Mathf.Deg2Rad;
        float radius = Mathf.Min(rectTransform.rect.width, rectTransform.rect.height) * 0.32f;
        return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
    }

    protected override void OnPopulateMesh(VertexHelper helper)
    {
        helper.Clear();
        Rect rect = GetPixelAdjustedRect();
        float radius = Mathf.Min(rect.width, rect.height) * 0.5f - 4f;
        if (radius <= 0f) return;
        Color[] palette = { waterColor, plantColor, fireColor, allColor };
        float angle = 90f;
        for (int i = 0; i < shares.Length; i++)
        {
            float arc = shares[i] * 360f;
            int segments = Mathf.Max(1, Mathf.CeilToInt(shares[i] * 96f));
            for (int s = 0; s < segments; s++)
            {
                float a = (angle - arc * s / segments) * Mathf.Deg2Rad;
                float b = (angle - arc * (s + 1) / segments) * Mathf.Deg2Rad;
                Triangle(helper, rect.center, rect.center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius,
                    rect.center + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * radius, palette[i] * color);
            }
            angle -= arc;
        }
        for (int s = 0; s < 96; s++)
        {
            float a = s * Mathf.PI * 2f / 96f, b = (s + 1) * Mathf.PI * 2f / 96f;
            Vector2 u = new Vector2(Mathf.Cos(a), Mathf.Sin(a)), v = new Vector2(Mathf.Cos(b), Mathf.Sin(b));
            int start = helper.currentVertCount;
            helper.AddVert(rect.center + u * radius, Color.white, Vector2.zero);
            helper.AddVert(rect.center + u * (radius + 4f), Color.white, Vector2.zero);
            helper.AddVert(rect.center + v * (radius + 4f), Color.white, Vector2.zero);
            helper.AddVert(rect.center + v * radius, Color.white, Vector2.zero);
            helper.AddTriangle(start, start + 1, start + 2); helper.AddTriangle(start, start + 2, start + 3);
        }
    }

    private static void Triangle(VertexHelper helper, Vector2 a, Vector2 b, Vector2 c, Color tint)
    {
        int start = helper.currentVertCount;
        helper.AddVert(a, tint, Vector2.zero); helper.AddVert(b, tint, Vector2.zero); helper.AddVert(c, tint, Vector2.zero);
        helper.AddTriangle(start, start + 1, start + 2);
    }
}
