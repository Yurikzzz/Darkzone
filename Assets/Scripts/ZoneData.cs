using UnityEngine;

/// <summary>
/// Data asset defining a Darkzone sector: display metadata, lock state,
/// enemy stat/reward multipliers, and chest rarity drop weights.
/// </summary>
[CreateAssetMenu(fileName = "NewZoneData", menuName = "Darkzone/Zone Data")]
public class ZoneData : ScriptableObject
{
    [Header("Identity")]
    public string zoneId = "zone_01";
    public string sectorCode = "SECTOR 01 // RESIDENTIAL";
    public string zoneName = "FOURTH STREET";
    [Min(1)] public int tier = 1;
    public string difficultyLabel = "STANDARD";
    public string metadataSubtitle = "1.2 KM²  •  REC. CLASS 1";

    [Header("Access & Lock")]
    [Tooltip("Whether this zone is currently unlocked for deployment.")]
    public bool isUnlocked = true;

    [Min(0)]
    [Tooltip("Minimum equipped Mask Protection Class required to deploy into this zone (0 = none).")]
    public int requiredProtectionClass = 1;

    [Tooltip("Fallback requirement label shown when the zone is locked.")]
    public string lockRequirementText = "REQ: CLASS 1 MASK";

    [Header("Enemy Scaling Multipliers")]
    [Min(0.1f)] public float healthMultiplier = 1.0f;
    [Min(0.1f)] public float damageMultiplier = 1.0f;
    [Min(0.1f)] public float speedMultiplier = 1.0f;
    [Min(0.1f)] public float coinValueMultiplier = 1.0f;
    [Range(0f, 1f)] public float consumableDropChanceBonus = 0.0f;

    [Header("Chest Rarity Weights")]
    [Min(0f)] public float commonWeight = 42f;
    [Min(0f)] public float uncommonWeight = 30f;
    [Min(0f)] public float epicWeight = 17f;
    [Min(0f)] public float legendaryWeight = 8f;
    [Min(0f)] public float exoticWeight = 3f;

    [Tooltip("If >= 0, overrides LootChest consumableDropChance for chests in this zone.")]
    [Range(-1f, 1f)] public float chestConsumableDropChanceOverride = -1f;

    [Tooltip("If >= 0, overrides LootChest equipmentDropChance for chests in this zone.")]
    [Range(-1f, 1f)] public float chestEquipmentDropChanceOverride = -1f;

    [Header("Wave Settings")]
    [Min(1)] public int startingWaveEnemies = 6;
    [Min(0)] public int enemiesAddedPerWave = 3;
    [Min(1)] public int maxConcurrentAliveEnemies = 18;
    [Min(0.5f)] public float waveIntermissionSeconds = 5f;
    [Min(1)] public int minEvacWave = 10;
    [Min(2)] public int waveRarityRampMaxWave = 20;

    /// <summary>
    /// Returns the Protection Class of the player's currently equipped Mask (0 if none equipped).
    /// </summary>
    public static int GetEquippedMaskProtectionClass()
    {
        EquipmentData mask = PlayerInventory.Instance != null
            ? PlayerInventory.Instance.EquippedMask as EquipmentData
            : null;
        if (mask == null || mask.slotType != EquipmentSlotType.Mask)
            return 0;
        return mask.EffectiveProtectionClass;
    }

    /// <summary>
    /// Returns whether the player is currently allowed to deploy to this zone.
    /// </summary>
    public bool IsUnlocked => isUnlocked && (requiredProtectionClass <= 0 || GetEquippedMaskProtectionClass() >= requiredProtectionClass);

    /// <summary>
    /// Returns the formatted requirement string shown when this zone is locked.
    /// </summary>
    public string GetLockRequirementText()
    {
        if (requiredProtectionClass > 0 && GetEquippedMaskProtectionClass() < requiredProtectionClass)
            return $"REQ: CLASS {requiredProtectionClass} MASK";

        return string.IsNullOrWhiteSpace(lockRequirementText)
            ? "LOCKED"
            : lockRequirementText.ToUpperInvariant();
    }

    /// <summary>
    /// Rolls a chest rarity using this zone's configured rarity weights.
    /// </summary>
    public LootRarity RollChestRarity()
    {
        return LootRarityUtility.RollChestRarity(
            commonWeight, uncommonWeight, epicWeight, legendaryWeight, exoticWeight);
    }

    /// <summary>
    /// Returns normalized 0..1 drop probabilities for [Common, Uncommon, Epic, Legendary, Exotic].
    /// </summary>
    public float[] GetNormalizedRarityChances()
    {
        return LootRarityUtility.GetNormalizedWeights(
            commonWeight, uncommonWeight, epicWeight, legendaryWeight, exoticWeight);
    }

    /// <summary>
    /// Returns the total zombie count to spawn in the given wave (difficulty ramps via zombie count).
    /// </summary>
    public int GetWaveEnemyCount(int wave)
    {
        return Mathf.Max(1, startingWaveEnemies + Mathf.Max(0, wave - 1) * enemiesAddedPerWave);
    }

    /// <summary>
    /// Rolls an enemy gear drop rarity for the given wave, locked to this zone's non-zero weights.
    /// </summary>
    public LootRarity RollWaveEnemyRarity(int wave)
    {
        return LootRarityUtility.RollWaveRarity(
            wave,
            waveRarityRampMaxWave,
            commonWeight,
            uncommonWeight,
            epicWeight,
            legendaryWeight,
            exoticWeight);
    }
}
