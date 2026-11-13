using System;
using UnityEngine;

public sealed class ProductionRoulette : MonoBehaviour
{
    public enum Bonus { None, Water, Plant, Fire, All }

    [Header("Referências")]
    [SerializeField] private SaveSystem saveSystem;
    [SerializeField] private SlimeManaProducer waterProducer;
    [SerializeField] private SlimeManaProducer grassProducer;
    [SerializeField] private SlimeManaProducer fireProducer;

    [Header("Tempo real, inclusive com o jogo fechado")]
    [SerializeField, Min(1)] private int cooldownHours = 3;
    [SerializeField, Min(1)] private int bonusDurationMinutes = 15;

    [Header("Pesos do sorteio — água > planta > fogo > todos")]
    [SerializeField, Min(0)] private int waterWeight = 40;
    [SerializeField, Min(0)] private int grassWeight = 30;
    [SerializeField, Min(0)] private int fireWeight = 20;
    [SerializeField, Min(0)] private int allWeight = 10;

    private long nextSpinUnixTime, bonusStartUnixTime, bonusEndUnixTime;
    private Bonus rolledBonus;
    private bool initialized, claiming, publishedReady;
    private Bonus publishedBonus;
    private float nextPoll;

    public event Action StateChanged;
    public long NextSpinUnixTime => nextSpinUnixTime;
    public long BonusStartUnixTime => bonusStartUnixTime;
    public long BonusEndUnixTime => bonusEndUnixTime;
    public Bonus RolledBonus => rolledBonus;
    public Bonus ActiveBonus => ActiveAt(Now);
    public long SpinRemainingSeconds => Math.Max(0L, nextSpinUnixTime - Now);
    public long BonusRemainingSeconds => ActiveBonus == Bonus.None ? 0L : Math.Max(0L, bonusEndUnixTime - Now);
    public int CooldownHours => Math.Max(1, cooldownHours);
    public int BonusDurationMinutes => Math.Max(1, bonusDurationMinutes);
    public bool CanSpin => initialized && isActiveAndEnabled && !claiming && TotalWeight > 0 && Now >= nextSpinUnixTime;
    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    private int TotalWeight => ValidTotal(waterWeight, grassWeight, fireWeight, allWeight);

    private void Awake()
    {
        initialized = saveSystem != null && waterProducer != null && grassProducer != null && fireProducer != null &&
            waterProducer != grassProducer && waterProducer != fireProducer && grassProducer != fireProducer;
        if (!initialized) { Debug.LogError("Configure o salvamento e os produtores da roleta.", this); enabled = false; }
    }

    private void Update()
    {
        if (Time.unscaledTime < nextPoll) return;
        nextPoll = Time.unscaledTime + 0.25f;
        RefreshAt(Now);
    }

    internal void RefreshAt(long now)
    {
        Bonus current = ActiveAt(now);
        bool ready = initialized && isActiveAndEnabled && now >= nextSpinUnixTime && TotalWeight > 0;
        if (current != publishedBonus || ready != publishedReady) Publish();
    }

    private void OnEnable() { if (initialized) Publish(); }
    private void OnDisable() => StateChanged?.Invoke();

    public float Probability(Bonus bonus)
    {
        int total = TotalWeight;
        if (total == 0) return 0f;
        int weight = bonus == Bonus.Water ? waterWeight : bonus == Bonus.Plant ? grassWeight
            : bonus == Bonus.Fire ? fireWeight : bonus == Bonus.All ? allWeight : 0;
        return Math.Max(0, weight) / (float)total;
    }

    public bool TrySpin(out Bonus result)
    {
        result = Bonus.None;
        if (!CanSpin) return false;
        return TrySpinAt(Now, UnityEngine.Random.Range(0, TotalWeight), out result);
    }

    internal bool TrySpinAt(long now, int roll, out Bonus result)
    {
        result = Bonus.None;
        if (!initialized || !isActiveAndEnabled || claiming || now < nextSpinUnixTime) return false;
        Bonus selected = SelectResult(roll, waterWeight, grassWeight, fireWeight, allWeight);
        if (selected == Bonus.None) return false;
        claiming = true;
        try
        {
            rolledBonus = selected;
            bonusStartUnixTime = Math.Max(0L, now);
            bonusEndUnixTime = AddClamped(bonusStartUnixTime, BonusDurationMinutes * 60L);
            nextSpinUnixTime = AddClamped(bonusStartUnixTime, CooldownHours * 3600L);
            saveSystem.SaveGame(); // The outcome and cooldown are committed before the visual spin.
        }
        finally { claiming = false; }
        result = selected;
        Publish();
        return true;
    }

    internal void LoadState(long nextSpin, int bonus, long start, long end)
    {
        nextSpinUnixTime = Math.Max(0L, nextSpin);
        rolledBonus = bonus >= (int)Bonus.Water && bonus <= (int)Bonus.All ? (Bonus)bonus : Bonus.None;
        bonusStartUnixTime = Math.Max(0L, start);
        bonusEndUnixTime = Math.Max(0L, end);
        if (rolledBonus == Bonus.None || bonusStartUnixTime == 0 || bonusEndUnixTime <= bonusStartUnixTime)
        { rolledBonus = Bonus.None; bonusStartUnixTime = bonusEndUnixTime = 0; }
        Publish();
    }

    private Bonus ActiveAt(long now) => isActiveAndEnabled && now >= bonusStartUnixTime &&
        now < bonusEndUnixTime ? rolledBonus : Bonus.None;

    public int MultiplierFor(SlimeManaProducer producer) => Affects(ActiveBonus, producer) ? 2 : 1;

    private bool Affects(Bonus bonus, SlimeManaProducer producer)
    {
        if (producer == null) return false;
        bool known = producer == waterProducer || producer == grassProducer || producer == fireProducer;
        return known && (bonus == Bonus.All || bonus == Bonus.Water && producer == waterProducer ||
            bonus == Bonus.Plant && producer == grassProducer || bonus == Bonus.Fire && producer == fireProducer);
    }

    public long OfflineBonusMana(long fromUnixTime, long toUnixTime)
    {
        // Keep the last bonus record even after expiry, so offline overlap is not lost.
        long seconds = OverlapSeconds(fromUnixTime, toUnixTime, bonusStartUnixTime, bonusEndUnixTime);
        if (seconds == 0) return 0;
        long rate = (Affects(rolledBonus, waterProducer) ? waterProducer.BaseManaPerSecond : 0) +
            (Affects(rolledBonus, grassProducer) ? grassProducer.BaseManaPerSecond : 0) +
            (Affects(rolledBonus, fireProducer) ? fireProducer.BaseManaPerSecond : 0);
        return seconds * rate;
    }

    internal static long OverlapSeconds(long from, long to, long start, long end) =>
        Math.Max(0L, Math.Min(to, end) - Math.Max(from, start));

    internal static Bonus SelectResult(int roll, int water, int grass, int fire, int all)
    {
        int total = ValidTotal(water, grass, fire, all);
        if (roll < 0 || roll >= total) return Bonus.None;
        if (roll < Math.Max(0, water)) return Bonus.Water;
        roll -= Math.Max(0, water);
        if (roll < Math.Max(0, grass)) return Bonus.Plant;
        roll -= Math.Max(0, grass);
        return roll < Math.Max(0, fire) ? Bonus.Fire : Bonus.All;
    }

    private static int ValidTotal(int water, int grass, int fire, int all)
    {
        long total = (long)Math.Max(0, water) + Math.Max(0, grass) + Math.Max(0, fire) + Math.Max(0, all);
        return total > 0 && total <= int.MaxValue ? (int)total : 0;
    }

    private static long AddClamped(long time, long duration) => time > long.MaxValue - duration ? long.MaxValue : time + duration;
    private void Publish()
    {
        publishedBonus = ActiveBonus;
        publishedReady = initialized && isActiveAndEnabled && Now >= nextSpinUnixTime && TotalWeight > 0;
        StateChanged?.Invoke();
    }

    private void OnValidate()
    {
        cooldownHours = Math.Max(1, cooldownHours); bonusDurationMinutes = Math.Max(1, bonusDurationMinutes);
        waterWeight = Math.Max(0, waterWeight); grassWeight = Math.Max(0, grassWeight);
        fireWeight = Math.Max(0, fireWeight); allWeight = Math.Max(0, allWeight);
        if (Application.isPlaying && initialized) Publish();
    }

    [ContextMenu("Roleta/Liberar giro para teste")]
    private void UnlockForTesting()
    {
        if (!Application.isPlaying || !initialized) { Debug.LogWarning("Entre no Play Mode para testar a roleta.", this); return; }
        nextSpinUnixTime = 0;
        saveSystem.SaveGame();
        Publish();
    }
}
