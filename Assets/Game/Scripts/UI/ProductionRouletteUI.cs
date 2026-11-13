using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed class ProductionRouletteUI : MonoBehaviour
{
    [SerializeField] private ProductionRoulette roulette;
    [SerializeField] private HabitatPopupUI habitatPopup;
    [SerializeField] private GameObject optionsPanelRoot;
    [SerializeField] private Canvas targetCanvas;
    [SerializeField] private GameObject panelRoot;
    [SerializeField] private RectTransform window;
    [SerializeField] private Button openButton, closeButton, spinButton;
    [SerializeField] private TMP_Text badgeText, timerText, resultText, rulesText, spinText;
    [SerializeField] private RouletteWheelGraphic wheel, icon;
    [SerializeField] private TMP_Text[] sectorLabels;
    [SerializeField, Min(0.5f)] private float spinDuration = 3f;

    private RectTransform windowParent;
    private bool initialized, subscribed, spinning;
    private float nextTextRefresh, elapsed, startAngle, finishAngle;
    public bool IsOpen => initialized && panelRoot != null && panelRoot.activeInHierarchy;
    private Camera UiCamera => targetCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : targetCanvas.worldCamera;

    private void Awake()
    {
        if (roulette == null || targetCanvas == null || panelRoot == null || window == null || openButton == null ||
            closeButton == null || spinButton == null || badgeText == null || timerText == null || resultText == null ||
            rulesText == null || spinText == null || wheel == null || icon == null || sectorLabels == null || sectorLabels.Length != 4)
        { Fail(); return; }
        foreach (TMP_Text label in sectorLabels) if (label == null) { Fail(); return; }
        windowParent = window.parent as RectTransform;
        if (windowParent == null) { Fail(); return; }
        openButton.onClick.AddListener(Open); closeButton.onClick.AddListener(Close); spinButton.onClick.AddListener(Spin);
        initialized = true;
        panelRoot.SetActive(false);
        Subscribe(); Refresh();
    }

    private void Fail()
    {
        if (panelRoot != null) panelRoot.SetActive(false);
        Debug.LogError("Configure as referências da interface da roleta.", this);
        enabled = false;
    }

    private void OnEnable() { if (initialized) { Subscribe(); Refresh(); } }
    private void Subscribe() { if (!subscribed) { roulette.StateChanged += Refresh; subscribed = true; } }
    private void Unsubscribe() { if (subscribed && roulette != null) roulette.StateChanged -= Refresh; subscribed = false; }

    public void Open()
    {
        if (!initialized || !isActiveAndEnabled || !roulette.isActiveAndEnabled) return;
        if (habitatPopup != null) habitatPopup.Close();
        if (optionsPanelRoot != null) optionsPanelRoot.SetActive(false);
        panelRoot.SetActive(true);
        ConfigureWheel();
        if (!spinning && roulette.RolledBonus != ProductionRoulette.Bonus.None)
            wheel.rectTransform.localRotation = Quaternion.Euler(0f, 0f, wheel.TargetAngle((int)roulette.RolledBonus - 1));
        Refresh(); Canvas.ForceUpdateCanvases(); PositionWindow(); KeepLabelsUpright();
    }

    public void Close()
    {
        if (spinning) FinishAnimation();
        if (panelRoot != null) panelRoot.SetActive(false);
    }

    private void Spin()
    {
        if (!IsOpen || spinning) return;
        float from = wheel.rectTransform.localEulerAngles.z;
        if (!roulette.TrySpin(out ProductionRoulette.Bonus result)) { Refresh(); return; }
        startAngle = from;
        finishAngle = from + 5f * 360f + Mathf.Repeat(wheel.TargetAngle((int)result - 1) - from, 360f);
        elapsed = 0f; spinning = true;
        Refresh();
    }

    private void Update()
    {
        if (!initialized) return;
        if (spinning)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.5f, spinDuration));
            wheel.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(startAngle, finishAngle, 1f - Mathf.Pow(1f - t, 4f)));
            if (t >= 1f) FinishAnimation();
        }
        if (Time.unscaledTime >= nextTextRefresh) { nextTextRefresh = Time.unscaledTime + 1f; Refresh(); }
        if (IsOpen && ((Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) ||
            (optionsPanelRoot != null && optionsPanelRoot.activeInHierarchy) || (habitatPopup != null && habitatPopup.IsOpen))) Close();
    }

    private void LateUpdate() { if (IsOpen) { PositionWindow(); KeepLabelsUpright(); } }

    private void FinishAnimation()
    {
        wheel.rectTransform.localRotation = Quaternion.Euler(0f, 0f, finishAngle);
        spinning = false;
        KeepLabelsUpright(); Refresh();
    }

    private void Refresh()
    {
        if (!initialized) return;
        bool ready = roulette.CanSpin;
        badgeText.text = ready ? "GRÁTIS!" : Countdown(roulette.SpinRemainingSeconds);
        if (!IsOpen) return;
        ConfigureWheel();
        timerText.text = ready ? "Seu giro está disponível!" : "NOVO GIRO EM " + Countdown(roulette.SpinRemainingSeconds);
        spinButton.interactable = ready && !spinning;
        spinText.text = spinning ? "GIRANDO..." : ready ? "GIRAR GRÁTIS" : "AGUARDE O PRÓXIMO GIRO";
        resultText.text = spinning ? "Girando a roleta..."
            : roulette.ActiveBonus != ProductionRoulette.Bonus.None
                ? BonusLabel(roulette.ActiveBonus) + "\nATIVO POR " + Countdown(roulette.BonusRemainingSeconds)
                : ready ? "Gire para ganhar um bônus de produção!" : "Seu bônus terminou. Volte para o próximo giro!";
        rulesText.text = $"Um giro a cada {roulette.CooldownHours}h • Bônus por {roulette.BonusDurationMinutes} min.\n" +
            "O bônus começa ao girar e continua offline até expirar.";
    }

    private void ConfigureWheel()
    {
        float water = roulette.Probability(ProductionRoulette.Bonus.Water), plant = roulette.Probability(ProductionRoulette.Bonus.Plant);
        float fire = roulette.Probability(ProductionRoulette.Bonus.Fire), all = roulette.Probability(ProductionRoulette.Bonus.All);
        wheel.Configure(water, plant, fire, all); icon.Configure(water, plant, fire, all);
        for (int i = 0; i < sectorLabels.Length; i++)
        {
            ProductionRoulette.Bonus bonus = (ProductionRoulette.Bonus)(i + 1);
            sectorLabels[i].text = ShortLabel(bonus) + $"\nx2 • {roulette.Probability(bonus):P0}";
            sectorLabels[i].rectTransform.anchoredPosition = wheel.LabelPosition(i);
            sectorLabels[i].gameObject.SetActive(roulette.Probability(bonus) > 0f);
        }
    }

    private void KeepLabelsUpright()
    {
        float angle = wheel.rectTransform.localEulerAngles.z;
        foreach (TMP_Text label in sectorLabels) label.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -angle);
    }

    private void PositionWindow()
    {
        Rect safe = Screen.safeArea;
        if (safe.width <= 0f || safe.height <= 0f) safe = new Rect(0f, 0f, Screen.width, Screen.height);
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(windowParent, safe.min, UiCamera, out Vector2 min) ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(windowParent, safe.max, UiCamera, out Vector2 max)) return;
        min = Vector2.Max(min, windowParent.rect.min) + Vector2.one * 24f;
        max = Vector2.Min(max, windowParent.rect.max) - Vector2.one * 24f;
        if (max.x <= min.x || max.y <= min.y) return;
        float scale = Mathf.Min(1f, Mathf.Min((max.x - min.x) / window.sizeDelta.x, (max.y - min.y) / window.sizeDelta.y));
        window.localScale = new Vector3(scale, scale, 1f); window.localPosition = (min + max) * 0.5f;
    }

    private static string ShortLabel(ProductionRoulette.Bonus bonus) => bonus == ProductionRoulette.Bonus.Water ? "ÁGUA"
        : bonus == ProductionRoulette.Bonus.Plant ? "PLANTA" : bonus == ProductionRoulette.Bonus.Fire ? "FOGO" : "TODOS";
    private static string BonusLabel(ProductionRoulette.Bonus bonus) => bonus == ProductionRoulette.Bonus.All
        ? "TODAS AS PRODUÇÕES x2!" : "PRODUÇÃO DE " + ShortLabel(bonus) + " x2!";
    private static string Countdown(long seconds)
    {
        seconds = System.Math.Max(0L, seconds);
        return $"{seconds / 3600:00}:{seconds / 60 % 60:00}:{seconds % 60:00}";
    }

    private void OnDisable() { Close(); Unsubscribe(); }
    private void OnDestroy()
    {
        Unsubscribe();
        if (openButton != null) openButton.onClick.RemoveListener(Open);
        if (closeButton != null) closeButton.onClick.RemoveListener(Close);
        if (spinButton != null) spinButton.onClick.RemoveListener(Spin);
    }
}
