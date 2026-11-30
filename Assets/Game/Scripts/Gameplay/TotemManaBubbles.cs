using UnityEngine;

// Bonus bubbles use the existing canvas so taps work with the same EventSystem as the totem.
[DisallowMultipleComponent]
public sealed class TotemManaBubbles : MonoBehaviour
{
    [Header("Referências")]
    [SerializeField] private PrimordialTree totem;
    [SerializeField] private ManaSystem manaSystem;
    [SerializeField] private TotemManaFeedback claimFeedback;
    [SerializeField] private Transform spawnPoint;
    [SerializeField] private Camera worldCamera;
    [SerializeField] private Canvas targetCanvas;

    [Header("Bolha de bônus")]
    [SerializeField, Range(0, 100)] private int spawnChancePercent = 100;
    [SerializeField, Min(1)] private int rewardMana = 20;
    [SerializeField, Min(24f)] private float diameter = 128f;
    [SerializeField, Min(1f)] private float lifetime = 5f;
    [SerializeField, Range(1, 6)] private int maxBubbles = 4;
    [SerializeField] private Color bubbleColor = new Color(0.30f, 0.80f, 1f, 0.87f);

    private const float LaunchDuration = 0.38f;
    private const float PopDuration = 0.18f;
    private const float HudClearance = 145f;

    private sealed class Bubble
    {
        public ManaBubbleGraphic View;
        public Vector2 Origin;
        public float Age, Lane;
        public bool Popping;
    }

    private RectTransform root;
    private Bubble[] bubbles;
    private float Lifetime => Mathf.Max(1f, lifetime);
    private float Diameter => Mathf.Max(24f, diameter);
    private Camera UiCamera => targetCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : targetCanvas.worldCamera;

    private void Awake()
    {
        root = transform as RectTransform;
        if (root == null || totem == null || manaSystem == null || spawnPoint == null || worldCamera == null || targetCanvas == null)
        {
            Debug.LogWarning("Configure as referências das bolhas de mana do totem.", this);
            enabled = false;
            return;
        }

        bubbles = new Bubble[Mathf.Clamp(maxBubbles, 1, 6)];
        for (int i = 0; i < bubbles.Length; i++)
        {
            var child = new GameObject($"ManaBonusBubble_{i + 1}", typeof(RectTransform), typeof(CanvasRenderer));
            child.layer = gameObject.layer;
            child.SetActive(false);
            RectTransform rect = (RectTransform)child.transform;
            rect.SetParent(root, false);
            rect.anchorMin = rect.anchorMax = root.pivot;
            rect.pivot = new Vector2(0.5f, 0.5f);
            var view = child.AddComponent<ManaBubbleGraphic>();
            view.Clicked += Collect;
            bubbles[i] = new Bubble { View = view, Lane = i - (bubbles.Length - 1) * 0.5f };
        }
    }

    private void OnEnable()
    {
        if (bubbles != null) totem.ManaTapped += TrySpawn;
    }

    private void OnDisable()
    {
        if (totem != null) totem.ManaTapped -= TrySpawn;
        if (bubbles == null) return;
        foreach (Bubble bubble in bubbles)
            if (bubble.View != null) bubble.View.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (bubbles == null) return;
        foreach (Bubble bubble in bubbles)
            if (bubble.View != null) Destroy(bubble.View.gameObject);
    }

    private void TrySpawn(int gainedMana)
    {
        if (gainedMana <= 0 || Random.Range(0, 100) >= Mathf.Clamp(spawnChancePercent, 0, 100)) return;
        Vector3 screenPoint = worldCamera.WorldToScreenPoint(spawnPoint.position);
        if (screenPoint.z <= 0f || !RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screenPoint, UiCamera, out Vector2 origin))
            return;

        Bubble bubble = NextBubble();
        bubble.Origin = origin;
        bubble.Age = 0f;
        bubble.Popping = false;
        bubble.View.color = bubbleColor;
        bubble.View.rectTransform.sizeDelta = Vector2.one * Diameter;
        Place(bubble, PlayArea());
        bubble.View.gameObject.SetActive(true);
        bubble.View.raycastTarget = true;
        bubble.View.canvasRenderer.SetAlpha(1f);
    }

    private Bubble NextBubble()
    {
        // Every successful roll can launch a bubble, but rapid taps never create unbounded UI objects.
        Bubble popping = null;
        Bubble oldest = null;
        foreach (Bubble bubble in bubbles)
        {
            if (!bubble.View.gameObject.activeSelf) return bubble;
            if (bubble.Popping) { popping ??= bubble; continue; }
            if (oldest == null || bubble.Age > oldest.Age) oldest = bubble;
        }
        return popping ?? oldest;
    }

    private void Collect(ManaBubbleGraphic view)
    {
        if (!isActiveAndEnabled || manaSystem == null) return;
        foreach (Bubble bubble in bubbles)
        {
            if (bubble.View != view || !view.gameObject.activeInHierarchy || bubble.Popping || bubble.Age >= Lifetime) continue;
            bubble.Popping = true;
            bubble.Age = 0f;
            view.raycastTarget = false;
            int reward = Mathf.Max(1, rewardMana);
            manaSystem.AddMana(reward);
            if (claimFeedback != null)
                claimFeedback.ShowManaAtScreenPoint(reward, RectTransformUtility.WorldToScreenPoint(UiCamera, view.rectTransform.position));
            return;
        }
    }

    private void LateUpdate()
    {
        if (bubbles == null) return;
        Rect area = default;
        bool areaReady = false;
        foreach (Bubble bubble in bubbles)
        {
            if (!bubble.View.gameObject.activeSelf) continue;
            bubble.Age += Time.unscaledDeltaTime;
            if (bubble.Popping)
            {
                float pop = Mathf.Clamp01(bubble.Age / PopDuration);
                bubble.View.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 1.24f, pop);
                bubble.View.canvasRenderer.SetAlpha(1f - pop);
                if (pop >= 1f) bubble.View.gameObject.SetActive(false);
                continue;
            }
            if (bubble.Age >= Lifetime) { bubble.View.gameObject.SetActive(false); continue; }
            if (!areaReady) { area = PlayArea(); areaReady = true; }
            Place(bubble, area);
            float fade = Mathf.Clamp01((Lifetime - bubble.Age) / 0.45f);
            bubble.View.canvasRenderer.SetAlpha(fade);
        }
    }

    private void Place(Bubble bubble, Rect area)
    {
        float t = Mathf.Clamp01(bubble.Age / LaunchDuration);
        float launch = 1f - (1f - t) * (1f - t);
        float sway = Mathf.Sin(bubble.Age * 2.2f + bubble.Lane) * 14f * launch;
        float lift = (92f + 15f * Mathf.Abs(bubble.Lane)) * launch + bubble.Age * 29f;
        Vector2 position = bubble.Origin + new Vector2(bubble.Lane * Diameter * 1.04f * launch + sway, lift);
        float size = Mathf.Lerp(0.48f, 1f, launch) * Mathf.Min(1f, Mathf.Min(area.width, area.height) / Diameter);
        float radius = Diameter * size * 0.5f;
        bubble.View.rectTransform.anchoredPosition = new Vector2(
            Mathf.Clamp(position.x, area.xMin + radius, area.xMax - radius),
            Mathf.Clamp(position.y, area.yMin + radius, area.yMax - radius));
        bubble.View.rectTransform.localScale = Vector3.one * size;
    }

    private Rect PlayArea()
    {
        Rect area = root.rect;
        Rect safe = Screen.safeArea;
        if (safe.width > 0f && safe.height > 0f &&
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, safe.min, UiCamera, out Vector2 min) &&
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, safe.max, UiCamera, out Vector2 max))
        {
            min = Vector2.Max(area.min, min);
            max = Vector2.Min(area.max, max);
            if (max.x > min.x && max.y > min.y) area = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
        float edge = Mathf.Min(18f, Mathf.Min(area.width, area.height) * 0.05f);
        float top = Mathf.Min(HudClearance, area.height * 0.25f);
        return Rect.MinMaxRect(area.xMin + edge, area.yMin + edge, area.xMax - edge, area.yMax - top);
    }
}
