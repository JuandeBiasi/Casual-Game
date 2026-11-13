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

    private bool productionVisible;
    private float hideProductionAt;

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

        productionVisible = true;
        productionDisplayGroup.alpha = 1f;
        // This indicator is visual only and must never block taps on the scene.
        productionDisplayGroup.interactable = false;
        productionDisplayGroup.blocksRaycasts = false;
        hideProductionAt = Time.unscaledTime + Mathf.Max(0.1f, productionDisplayDuration);
    }

    private void Update()
    {
        if (productionVisible && Time.unscaledTime >= hideProductionAt) HideProduction();
    }

    private void HideProduction()
    {
        productionVisible = false;
        hideProductionAt = 0f;
        if (productionDisplayGroup == null) return;
        // Keep the object enabled so its existing production text stays up to date while hidden.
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
