using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

public sealed class ManaDisplayUI : MonoBehaviour, IPointerClickHandler
{
    [Header("Referências")]
    [SerializeField] private ManaSystem manaSystem;
    [SerializeField] private TMP_Text manaAmountText;

    [Header("Mana por segundo ao tocar no contador")]
    [SerializeField] private CanvasGroup productionDisplayGroup;
    [SerializeField, Min(0.1f)] private float productionDisplayDuration = 3f;

    [Header("Animação de entrada")]
    [SerializeField, Min(0f)] private float productionEntranceDuration = 0.22f;
    [SerializeField, Min(0f)] private float productionEntranceOffset = 14f;

    private bool productionVisible, productionEntering;
    private double hideProductionAt, productionEntranceStartedAt;
    private float entranceDuration;
    private RectTransform productionRect;
    private Vector2 productionRestPosition;

    private void OnEnable()
    {
        HideProduction();
        if (manaSystem == null)
        {
            Debug.LogError("ManaSystem não foi configurado.", this);
            return;
        }

        manaSystem.ManaChanged += UpdateDisplay;
        UpdateDisplay(manaSystem.CurrentMana);
    }

    private void OnDisable()
    {
        HideProduction();
        if (manaSystem != null)
        {
            manaSystem.ManaChanged -= UpdateDisplay;
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (!isActiveAndEnabled || productionDisplayGroup == null ||
            eventData.button != PointerEventData.InputButton.Left) return;

        double now = Time.unscaledTimeAsDouble;
        float visibleFor = Mathf.Max(0.1f, productionDisplayDuration);
        if (productionVisible && now >= hideProductionAt) HideProduction();

        // Repeated taps extend the deadline without resetting opacity or position.
        if (!productionVisible)
        {
            productionVisible = true;
            productionRect = productionDisplayGroup.transform as RectTransform;
            if (productionRect != null) productionRestPosition = productionRect.anchoredPosition;
            entranceDuration = Mathf.Clamp(productionEntranceDuration, 0f, visibleFor * 0.5f);
            productionEntranceStartedAt = now;
            productionEntering = entranceDuration > 0f;
            ApplyProductionEntrance(productionEntering ? 0f : 1f);
        }
        hideProductionAt = now + visibleFor;
    }

    private void Update()
    {
        if (!productionVisible) return;
        double now = Time.unscaledTimeAsDouble;
        if (now >= hideProductionAt || productionDisplayGroup == null)
        {
            HideProduction();
            return;
        }
        if (!productionEntering) return;

        float progress = Mathf.Clamp01((float)((now - productionEntranceStartedAt) / entranceDuration));
        ApplyProductionEntrance(progress);
        if (progress >= 1f) productionEntering = false;
    }

    private void ApplyProductionEntrance(float progress)
    {
        float eased = Mathf.SmoothStep(0f, 1f, progress);
        productionDisplayGroup.alpha = eased;
        if (productionRect != null)
            productionRect.anchoredPosition = productionRestPosition + Vector2.right *
                (Mathf.Max(0f, productionEntranceOffset) * (1f - eased));
    }

    private void HideProduction()
    {
        productionVisible = false;
        if (productionEntering && productionRect != null) productionRect.anchoredPosition = productionRestPosition;
        productionEntering = false;
        productionRect = null;
        if (productionDisplayGroup == null) return;
        // Keep the text updating while hidden, without intercepting taps.
        productionDisplayGroup.alpha = 0f;
        productionDisplayGroup.interactable = false;
        productionDisplayGroup.blocksRaycasts = false;
    }

    private void UpdateDisplay(long amount)
    {
        if (manaAmountText == null)
        {
            return;
        }

        manaAmountText.text = $"Mana: {amount:N0}";
    }
}
