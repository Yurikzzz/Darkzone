using UnityEngine;

/// <summary>
/// Standardized 5-tier loot rarity progression for weapons and future equipment.
/// Common -> Uncommon -> Epic -> Legendary -> Exotic.
/// </summary>
public enum LootRarity
{
    Common = 0,     // Silver / Grey
    Uncommon = 1,   // Green
    Epic = 2,       // Purple
    Legendary = 3,  // Gold / Yellow
    Exotic = 4      // Red
}

/// <summary>
/// Implemented by ScriptableObject item types that carry a loot rarity tier
/// (currently WeaponData; ready for future EquipmentData such as Vests & Masks).
/// </summary>
public interface IRarityItem
{
    LootRarity Rarity { get; }
}

/// <summary>
/// Centralized color coding, labels, drop rolls, and stat/price scaling for LootRarity.
/// Legendary scales core weapon damage to 5x Common, with intermediate tiers stepping up smoothly
/// and Exotic sitting one tier above Legendary.
/// </summary>
public static class LootRarityUtility
{
    public const int TierCount = 5;

    public static readonly Color CommonColor    = new Color(0.620f, 0.655f, 0.706f, 1f); // #9EA7B4 Cool Silver-Grey
    public static readonly Color UncommonColor  = new Color(0.180f, 0.800f, 0.443f, 1f); // #2ECC71 Vibrant Green
    public static readonly Color EpicColor      = new Color(0.686f, 0.341f, 0.969f, 1f); // #AF57F7 Royal Purple
    public static readonly Color LegendaryColor = new Color(0.980f, 0.784f, 0.149f, 1f); // #FAC826 Radiant Gold
    public static readonly Color ExoticColor    = new Color(0.937f, 0.267f, 0.267f, 1f); // #EF4444 Crimson Red

    private static readonly Color DarkSurfaceBase = new Color(0.055f, 0.063f, 0.075f, 1f); // #0E1013

    /// <summary>
    /// Returns the primary display color for the specified rarity tier.
    /// </summary>
    public static Color GetColor(LootRarity rarity)
    {
        switch (rarity)
        {
            case LootRarity.Common:    return CommonColor;
            case LootRarity.Uncommon:  return UncommonColor;
            case LootRarity.Epic:      return EpicColor;
            case LootRarity.Legendary: return LegendaryColor;
            case LootRarity.Exotic:    return ExoticColor;
            default:                   return CommonColor;
        }
    }

    /// <summary>
    /// Returns a subtle dark-tinted surface color for rarity bars and badges.
    /// </summary>
    public static Color GetSubtleBackgroundColor(LootRarity rarity, float tintStrength = 0.16f)
    {
        Color accent = GetColor(rarity);
        Color blended = Color.Lerp(DarkSurfaceBase, accent, Mathf.Clamp01(tintStrength));
        blended.a = 1f;
        return blended;
    }

    /// <summary>
    /// Returns a muted border color harmonized with the rarity tier.
    /// </summary>
    public static Color GetSubtleBorderColor(LootRarity rarity, float tintStrength = 0.42f)
    {
        Color accent = GetColor(rarity);
        Color blended = Color.Lerp(DarkSurfaceBase, accent, Mathf.Clamp01(tintStrength));
        blended.a = 1f;
        return blended;
    }

    /// <summary>
    /// Returns the uppercase display label for UI badges and popups.
    /// </summary>
    public static string GetDisplayName(LootRarity rarity)
    {
        switch (rarity)
        {
            case LootRarity.Common:    return "COMMON";
            case LootRarity.Uncommon:  return "UNCOMMON";
            case LootRarity.Epic:      return "EPIC";
            case LootRarity.Legendary: return "LEGENDARY";
            case LootRarity.Exotic:    return "EXOTIC";
            default:                   return "COMMON";
        }
    }

    /// <summary>
    /// Rolls a weighted rarity for Darkzone chests:
    /// 42% Common, 30% Uncommon, 17% Epic, 8% Legendary, 3% Exotic.
    /// </summary>
    public static LootRarity RollChestRarity()
    {
        return RollChestRarity(42f, 30f, 17f, 8f, 3f);
    }

    /// <summary>
    /// Rolls a weighted rarity using custom per-tier weights.
    /// Falls back to default weights if total weight is non-positive.
    /// </summary>
    public static LootRarity RollChestRarity(
        float commonWeight, float uncommonWeight, float epicWeight, float legendaryWeight, float exoticWeight)
    {
        float[] probs = GetNormalizedWeights(commonWeight, uncommonWeight, epicWeight, legendaryWeight, exoticWeight);
        float roll = Random.value;
        float cumulative = 0f;

        for (int i = 0; i < TierCount; i++)
        {
            cumulative += probs[i];
            if (roll < cumulative)
                return (LootRarity)i;
        }

        return LootRarity.Exotic;
    }

    /// <summary>
    /// Normalizes 5 rarity weights into 0..1 probabilities for [Common, Uncommon, Epic, Legendary, Exotic].
    /// </summary>
    public static float[] GetNormalizedWeights(
        float commonWeight, float uncommonWeight, float epicWeight, float legendaryWeight, float exoticWeight)
    {
        float c = Mathf.Max(0f, commonWeight);
        float u = Mathf.Max(0f, uncommonWeight);
        float e = Mathf.Max(0f, epicWeight);
        float l = Mathf.Max(0f, legendaryWeight);
        float x = Mathf.Max(0f, exoticWeight);
        float total = c + u + e + l + x;

        if (total <= 0.0001f)
            return new float[] { 0.42f, 0.30f, 0.17f, 0.08f, 0.03f };

        return new float[] { c / total, u / total, e / total, l / total, x / total };
    }

    /// <summary>
    /// Computes normalized rarity weights for enemy drops at a given wave, strictly locked to
    /// non-zero tiers in the active zone's drop pool. Early waves favor the lowest allowed tiers;
    /// later waves ramp upward toward higher tiers up to rampMaxWave.
    /// </summary>
    public static float[] GetWaveNormalizedWeights(
        int wave,
        int rampMaxWave,
        float commonWeight,
        float uncommonWeight,
        float epicWeight,
        float legendaryWeight,
        float exoticWeight)
    {
        float[] baseW =
        {
            Mathf.Max(0f, commonWeight),
            Mathf.Max(0f, uncommonWeight),
            Mathf.Max(0f, epicWeight),
            Mathf.Max(0f, legendaryWeight),
            Mathf.Max(0f, exoticWeight)
        };

        float t = Mathf.Clamp01((Mathf.Max(1, wave) - 1f) / Mathf.Max(1f, rampMaxWave - 1f));
        float p = Mathf.Pow(t, 1.15f);

        float[] earlyMult = { 1.0f, 0.40f, 0.0f, 0.0f, 0.0f };
        float[] lateMult  = { 0.18f, 0.35f, 1.20f, 2.00f, 3.50f };

        float[] scaled = new float[TierCount];
        float total = 0f;

        for (int i = 0; i < TierCount; i++)
        {
            if (baseW[i] <= 0.0001f)
            {
                scaled[i] = 0f;
                continue;
            }

            scaled[i] = baseW[i] * Mathf.Lerp(earlyMult[i], lateMult[i], p);
            total += scaled[i];
        }

        if (total <= 0.0001f)
        {
            for (int i = 0; i < TierCount; i++)
            {
                if (baseW[i] > 0.0001f)
                {
                    scaled[i] = 1f;
                    total = 1f;
                    break;
                }
            }

            if (total <= 0.0001f)
                return GetNormalizedWeights(commonWeight, uncommonWeight, epicWeight, legendaryWeight, exoticWeight);
        }

        for (int i = 0; i < TierCount; i++)
            scaled[i] /= total;

        return scaled;
    }

    /// <summary>
    /// Rolls a wave-scaled enemy drop rarity locked to the zone's non-zero drop weights.
    /// </summary>
    public static LootRarity RollWaveRarity(
        int wave,
        int rampMaxWave,
        float commonWeight,
        float uncommonWeight,
        float epicWeight,
        float legendaryWeight,
        float exoticWeight)
    {
        float[] probs = GetWaveNormalizedWeights(
            wave, rampMaxWave, commonWeight, uncommonWeight, epicWeight, legendaryWeight, exoticWeight);

        float roll = Random.value;
        float cumulative = 0f;
        int lastValidIndex = 0;

        for (int i = 0; i < TierCount; i++)
        {
            if (probs[i] > 0f)
                lastValidIndex = i;

            cumulative += probs[i];
            if (roll < cumulative)
                return (LootRarity)i;
        }

        return (LootRarity)lastValidIndex;
    }

    /// <summary>
    /// Rolls a uniformly random rarity across all 5 tiers (used by the Shop for now).
    /// </summary>
    public static LootRarity RollUniformRarity()
    {
        return (LootRarity)Random.Range(0, TierCount);
    }

    /// <summary>
    /// Core damage multiplier relative to Common (1.0x).
    /// Legendary is 5.0x Common; intermediate tiers step up smoothly; Exotic is 6.5x.
    /// </summary>
    public static float GetDamageMultiplier(LootRarity rarity)
    {
        switch (rarity)
        {
            case LootRarity.Common:    return 1.00f;
            case LootRarity.Uncommon:  return 1.75f;
            case LootRarity.Epic:      return 3.00f;
            case LootRarity.Legendary: return 5.00f;
            case LootRarity.Exotic:    return 6.50f;
            default:                   return 1.00f;
        }
    }

    /// <summary>
    /// Fire rate multiplier relative to Common (1.0x). Scales moderately to keep gunfeel snappy.
    /// </summary>
    public static float GetFireRateMultiplier(LootRarity rarity)
    {
        switch (rarity)
        {
            case LootRarity.Common:    return 1.00f;
            case LootRarity.Uncommon:  return 1.12f;
            case LootRarity.Epic:      return 1.28f;
            case LootRarity.Legendary: return 1.45f;
            case LootRarity.Exotic:    return 1.60f;
            default:                   return 1.00f;
        }
    }

    /// <summary>
    /// Magazine capacity multiplier relative to Common (1.0x).
    /// </summary>
    public static float GetMagazineMultiplier(LootRarity rarity)
    {
        switch (rarity)
        {
            case LootRarity.Common:    return 1.00f;
            case LootRarity.Uncommon:  return 1.20f;
            case LootRarity.Epic:      return 1.45f;
            case LootRarity.Legendary: return 1.75f;
            case LootRarity.Exotic:    return 2.00f;
            default:                   return 1.00f;
        }
    }

    /// <summary>
    /// Range & projectile speed multiplier relative to Common (1.0x).
    /// </summary>
    public static float GetRangeMultiplier(LootRarity rarity)
    {
        switch (rarity)
        {
            case LootRarity.Common:    return 1.00f;
            case LootRarity.Uncommon:  return 1.10f;
            case LootRarity.Epic:      return 1.22f;
            case LootRarity.Legendary: return 1.35f;
            case LootRarity.Exotic:    return 1.50f;
            default:                   return 1.00f;
        }
    }

    /// <summary>
    /// Inverse stat multiplier for reload time (lower = faster reload).
    /// </summary>
    public static float GetReloadTimeMultiplier(LootRarity rarity)
    {
        switch (rarity)
        {
            case LootRarity.Common:    return 1.00f;
            case LootRarity.Uncommon:  return 0.88f;
            case LootRarity.Epic:      return 0.74f;
            case LootRarity.Legendary: return 0.60f;
            case LootRarity.Exotic:    return 0.48f;
            default:                   return 1.00f;
        }
    }

    /// <summary>
    /// Inverse stat multiplier for bullet spread (lower = tighter accuracy).
    /// </summary>
    public static float GetSpreadMultiplier(LootRarity rarity)
    {
        switch (rarity)
        {
            case LootRarity.Common:    return 1.00f;
            case LootRarity.Uncommon:  return 0.85f;
            case LootRarity.Epic:      return 0.68f;
            case LootRarity.Legendary: return 0.50f;
            case LootRarity.Exotic:    return 0.35f;
            default:                   return 1.00f;
        }
    }

    /// <summary>
    /// Shop credit price multiplier for higher-rarity listings.
    /// </summary>
    public static float GetPriceMultiplier(LootRarity rarity)
    {
        switch (rarity)
        {
            case LootRarity.Common:    return 1.00f;
            case LootRarity.Uncommon:  return 1.60f;
            case LootRarity.Epic:      return 2.80f;
            case LootRarity.Legendary: return 4.75f;
            case LootRarity.Exotic:    return 7.00f;
            default:                   return 1.00f;
        }
    }

    /// <summary>
    /// Generic stat multiplier helper ready for future equipment stats (e.g. armor, max HP, resistance).
    /// Legendary is 5.0x Common.
    /// </summary>
    public static float GetGenericStatMultiplier(LootRarity rarity)
    {
        return GetDamageMultiplier(rarity);
    }

    /// <summary>
    /// Helper to check whether any ScriptableObject carries a LootRarity.
    /// Works seamlessly for WeaponData now and any future EquipmentData implementing IRarityItem.
    /// </summary>
    public static bool TryGetRarity(Object item, out LootRarity rarity)
    {
        if (item is IRarityItem rarityItem)
        {
            rarity = rarityItem.Rarity;
            return true;
        }

        rarity = LootRarity.Common;
        return false;
    }
}
