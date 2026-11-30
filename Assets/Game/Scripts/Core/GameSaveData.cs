using System;
using System.Collections.Generic;

[Serializable]
public sealed class GameSaveData
{
    public long mana;
    public bool grassHabitatRestored;
    public int grassHabitatLevel;
    public List<SlimeRarity> grassSlimes;

    public bool fireHabitatRestored;
    public int fireHabitatLevel;
    public List<SlimeRarity> fireSlimes;

    public bool waterHabitatRestored;
    public int waterHabitatLevel;
    public List<SlimeRarity> waterSlimes;

    public long lastSaveUnixTime;

    public long rouletteNextSpinUnixTime;
    public int rouletteSpinsUsedInCycle;
    public int rouletteBonusType;
    public long rouletteBonusStartUnixTime;
    public long rouletteBonusEndUnixTime;
    public int roulettePreviousBonusType;
    public long roulettePreviousBonusStartUnixTime;
    public long roulettePreviousBonusEndUnixTime;
}
