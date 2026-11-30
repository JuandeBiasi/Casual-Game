using System;
using UnityEngine;

public sealed class ProductionRoulette : MonoBehaviour
{
    public enum Bonus { None, Water, Plant, Fire, All }
    public const int SpinsPerCycle = 2;
    public const int AdDurationSeconds = 30;

    internal readonly struct TimedBonus
    {
        public readonly Bonus Kind;
        public readonly long Start, End;

        public TimedBonus(int kind, long start, long end)
        {
            bool valid = kind >= (int)Bonus.Water && kind <= (int)Bonus.All && start > 0L && end > start;
            Kind = valid ? (Bonus)kind : Bonus.None;
            Start = valid ? start : 0L;
            End = valid ? end : 0L;
        }

        public long RemainingAt(long now) => now >= Start && now < End ? End - now : 0L;
    }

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

    private long nextSpinUnixTime;
    private int spinsUsedInCycle;
    private double adEndsAt = -1d;
    private TimedBonus latestBonus, previousBonus;
    private bool initialized, claiming, publishedReady;
    private int publishedActiveSlots;
    private float nextPoll;

    public event Action StateChanged;
    public long NextSpinUnixTime => nextSpinUnixTime;
    public int SpinsUsedInCycle => spinsUsedInCycle;
    public int SpinsRemaining => SpinsRemainingAt(Now);
    public bool IsWatchingAd => adEndsAt >= 0d;
    public int AdSecondsRemaining => IsWatchingAd ? (int)Math.Ceiling(Math.Max(0d, adEndsAt - Time.unscaledTimeAsDouble)) : 0;
    internal TimedBonus LatestBonus => latestBonus;
    internal TimedBonus PreviousBonus => previousBonus;
    public Bonus RolledBonus => latestBonus.Kind;
    public long SpinRemainingSeconds => Math.Max(0L, nextSpinUnixTime - Now);
    public int CooldownHours => Math.Max(1, cooldownHours);
    public int BonusDurationMinutes => Math.Max(1, bonusDurationMinutes);
    public bool CanStartAd => !IsWatchingAd && CanRollAt(Now);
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
        if (ActiveSlotsAt(now) != publishedActiveSlots || CanRollAt(now) != publishedReady) Publish(now);
    }

    private void OnEnable() { if (initialized) Publish(Now); }
    private void OnDisable() { CancelAd(); StateChanged?.Invoke(); }

    // Time spent outside the game must never count as watching the simulation.
    private void OnApplicationPause(bool paused) { if (paused) CancelAd(); }
    private void OnApplicationFocus(bool focused) { if (!focused) CancelAd(); }

    public float Probability(Bonus bonus)
    {
        int total = TotalWeight;
        if (total == 0) return 0f;
        int weight = bonus == Bonus.Water ? waterWeight : bonus == Bonus.Plant ? grassWeight
            : bonus == Bonus.Fire ? fireWeight : bonus == Bonus.All ? allWeight : 0;
        return Math.Max(0, weight) / (float)total;
    }

    private int SpinsRemainingAt(long now)
    {
        if (nextSpinUnixTime > 0) return now < nextSpinUnixTime ? 0 : SpinsPerCycle;
        return SpinsPerCycle - spinsUsedInCycle;
    }

    private bool CanRollAt(long now) => initialized && isActiveAndEnabled && !claiming &&
        TotalWeight > 0 && SpinsRemainingAt(now) > 0;

    public bool TryStartAd()
    {
        if (!CanStartAd) return false;
        adEndsAt = Time.unscaledTimeAsDouble + AdDurationSeconds;
        return true;
    }

    public void CancelAd() => adEndsAt = -1d;

    public bool TryCompleteAd(out Bonus result)
    {
        result = Bonus.None;
        if (!IsWatchingAd || Time.unscaledTimeAsDouble < adEndsAt) return false;
        CancelAd();
        long now = Now;
        if (!CanRollAt(now)) return false;
        return TrySpinAt(now, UnityEngine.Random.Range(0, TotalWeight), out result);
    }

    private bool TrySpinAt(long now, int roll, out Bonus result)
    {
        result = Bonus.None;
        if (!CanRollAt(now)) return false;
        Bonus selected = SelectResult(roll, waterWeight, grassWeight, fireWeight, allWeight);
        if (selected == Bonus.None) return false;
        claiming = true;
        try
        {
            previousBonus = latestBonus;
            latestBonus = new TimedBonus((int)selected, now, AddClamped(now, BonusDurationMinutes * 60L));
            spinsUsedInCycle = SpinsPerCycle - SpinsRemainingAt(now) + 1;
            nextSpinUnixTime = spinsUsedInCycle == SpinsPerCycle
                ? AddClamped(now, CooldownHours * 3600L) : 0L;
            saveSystem.SaveGame(); // Persist the use and result before the visual spin.
        }
        finally { claiming = false; }
        result = selected;
        Publish(now);
        return true;
    }

    internal void LoadState(GameSaveData data)
    {
        nextSpinUnixTime = Math.Max(0L, data.rouletteNextSpinUnixTime);
        // Old saves omit usedSpins; an existing cooldown still takes precedence.
        spinsUsedInCycle = nextSpinUnixTime > 0 ? SpinsPerCycle : Math.Min(SpinsPerCycle - 1, Math.Max(0, data.rouletteSpinsUsedInCycle));
        latestBonus = new TimedBonus(data.rouletteBonusType, data.rouletteBonusStartUnixTime, data.rouletteBonusEndUnixTime);
        previousBonus = new TimedBonus(data.roulettePreviousBonusType, data.roulettePreviousBonusStartUnixTime, data.roulettePreviousBonusEndUnixTime);
        Publish(Now);
    }

    internal (long Latest, long Previous) ActiveBonusSeconds()
    {
        long now = Now;
        return isActiveAndEnabled ? (latestBonus.RemainingAt(now), previousBonus.RemainingAt(now)) : (0L, 0L);
    }

    private int ActiveSlotsAt(long now) => !isActiveAndEnabled ? 0 :
        (latestBonus.RemainingAt(now) > 0L ? 1 : 0) | (previousBonus.RemainingAt(now) > 0L ? 2 : 0);

    public int MultiplierFor(SlimeManaProducer producer) => MultiplierAt(producer, Now);

    internal int MultiplierAt(SlimeManaProducer producer, long now)
    {
        int active = ActiveSlotsAt(now);
        return ((active & 1) != 0 && Affects(latestBonus.Kind, producer) ? 2 : 1) *
            ((active & 2) != 0 && Affects(previousBonus.Kind, producer) ? 2 : 1);
    }

    private bool Affects(Bonus bonus, SlimeManaProducer producer)
    {
        if (producer == null) return false;
        bool known = producer == waterProducer || producer == grassProducer || producer == fireProducer;
        return known && (bonus == Bonus.All || bonus == Bonus.Water && producer == waterProducer ||
            bonus == Bonus.Plant && producer == grassProducer || bonus == Bonus.Fire && producer == fireProducer);
    }

    public long OfflineBonusMana(long fromUnixTime, long toUnixTime)
    {
        // Expired bonuses are retained: part of the offline interval may still overlap them.
        long latestSeconds = OverlapSeconds(fromUnixTime, toUnixTime, latestBonus.Start, latestBonus.End);
        long previousSeconds = OverlapSeconds(fromUnixTime, toUnixTime, previousBonus.Start, previousBonus.End);
        if (latestSeconds == 0L && previousSeconds == 0L) return 0L;
        long sharedSeconds = OverlapSeconds(fromUnixTime, toUnixTime,
            Math.Max(latestBonus.Start, previousBonus.Start), Math.Min(latestBonus.End, previousBonus.End));
        return ExtraManaFor(waterProducer, latestSeconds, previousSeconds, sharedSeconds) +
            ExtraManaFor(grassProducer, latestSeconds, previousSeconds, sharedSeconds) +
            ExtraManaFor(fireProducer, latestSeconds, previousSeconds, sharedSeconds);
    }

    private long ExtraManaFor(SlimeManaProducer producer, long latestSeconds, long previousSeconds, long sharedSeconds)
    {
        bool latestApplies = Affects(latestBonus.Kind, producer);
        bool previousApplies = Affects(previousBonus.Kind, producer);
        // Base mana is already counted by SaveSystem. Overlap adds one more copy to make x4, not x3.
        long extraSeconds = (latestApplies ? latestSeconds : 0L) + (previousApplies ? previousSeconds : 0L) +
            (latestApplies && previousApplies ? sharedSeconds : 0L);
        return extraSeconds > 0L ? extraSeconds * producer.BaseManaPerSecond : 0L;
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
    private void Publish(long now)
    {
        publishedActiveSlots = ActiveSlotsAt(now);
        publishedReady = CanRollAt(now);
        StateChanged?.Invoke();
    }

    private void OnValidate()
    {
        cooldownHours = Math.Max(1, cooldownHours); bonusDurationMinutes = Math.Max(1, bonusDurationMinutes);
        waterWeight = Math.Max(0, waterWeight); grassWeight = Math.Max(0, grassWeight);
        fireWeight = Math.Max(0, fireWeight); allWeight = Math.Max(0, allWeight);
        if (Application.isPlaying && initialized) Publish(Now);
    }

    [ContextMenu("Roleta/Liberar giro para teste")]
    private void UnlockForTesting()
    {
        if (!Application.isPlaying || !initialized) { Debug.LogWarning("Entre no Play Mode para testar a roleta.", this); return; }
        nextSpinUnixTime = 0;
        spinsUsedInCycle = 0;
        saveSystem.SaveGame();
        Publish(Now);
    }
}
