using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public enum ShopCategory
{
    Weapons = 0,
    Equipment = 1,
    Consumables = 2
}

public enum ShopMode
{
    Buy = 0,
    Sell = 1
}

/// <summary>
/// Per-category randomization rules for rolling a ShopCatalogData refresh.
/// </summary>
[Serializable]
public class ShopCategoryRollConfig
{
    public ShopCategory category = ShopCategory.Weapons;

    [Min(0)]
    public int minListings = 3;

    [Min(0)]
    public int maxListings = 4;

    [Tooltip("If false, each rolled listing in this category is chosen at most once per refresh.")]
    public bool allowDuplicates = false;
}

/// <summary>
/// Configurable pool entry in a ShopCatalogData asset.
/// </summary>
[Serializable]
public class ShopPoolEntry
{
    [Tooltip("WeaponData, ConsumableData, or Equipment ScriptableObject sold by this listing.")]
    public ScriptableObject itemAsset;

    public ShopCategory category = ShopCategory.Weapons;

    [Min(0)]
    public int basePrice = 250;

    [Tooltip("Random +/- price variance percentage applied on refresh (0 = fixed price).")]
    [Range(0f, 0.5f)]
    public float priceVariance = 0f;

    [Tooltip("Relative weight when selecting random listings for this category.")]
    [Min(0f)]
    public float spawnWeight = 1f;

    [Tooltip("If true, this item is guaranteed to appear on every refresh (while room remains in category limits).")]
    public bool alwaysIncluded = false;

    [Min(0)]
    public int minStock = 1;

    [Min(0)]
    public int maxStock = 2;

    [Tooltip("If true, this item has unlimited stock (-1) and never sells out.")]
    public bool unlimitedStock = false;

    [Header("Optional Display Overrides")]
    public string categoryTagOverride;
    public string metaOverride;
    public Sprite iconOverride;
}

/// <summary>
/// Runtime instance of a rolled shop listing owned by a ShopStation.
/// Keeps stock and rolled price decoupled from ScriptableObject assets.
/// </summary>
[Serializable]
public class ShopListingRuntime
{
    public ShopPoolEntry sourceEntry;
    public ScriptableObject itemAsset;
    public ShopCategory category;
    public bool hasRarity;
    public LootRarity rarity = LootRarity.Common;
    public int price;
    public int initialStock;
    public int remainingStock;

    public bool IsUnlimited => remainingStock < 0;
    public bool IsSoldOut => remainingStock == 0;

    public string GetDisplayName()
    {
        if (itemAsset is WeaponData weapon)
            return (string.IsNullOrWhiteSpace(weapon.weaponName) ? weapon.name : weapon.weaponName).ToUpperInvariant();

        if (itemAsset is ConsumableData consumable)
            return (string.IsNullOrWhiteSpace(consumable.consumableName) ? consumable.name : consumable.consumableName).ToUpperInvariant();

        if (itemAsset is EquipmentData equipment)
            return (string.IsNullOrWhiteSpace(equipment.equipmentName) ? equipment.name : equipment.equipmentName).ToUpperInvariant();

        return itemAsset != null ? itemAsset.name.ToUpperInvariant() : "UNKNOWN ITEM";
    }

    public string GetCategoryTag()
    {
        if (sourceEntry != null && !string.IsNullOrWhiteSpace(sourceEntry.categoryTagOverride))
            return sourceEntry.categoryTagOverride.Trim().ToUpperInvariant();

        if (itemAsset is WeaponData weapon)
        {
            string mode = weapon.isAutomatic ? "AUTO" : "SEMI";
            string cal = string.IsNullOrWhiteSpace(weapon.caliber) ? "STD" : weapon.caliber.Trim().ToUpperInvariant();
            return $"{mode} // {cal}";
        }

        if (itemAsset is ConsumableData consumable)
        {
            switch (consumable.type)
            {
                case ConsumableType.Healing:
                    return $"MEDICAL // +{consumable.healAmount.ToString("0", CultureInfo.InvariantCulture)} HP";
                case ConsumableType.Grenade:
                    return "ORDNANCE // HE";
                default:
                    return "SUPPLY // ITEM";
            }
        }

        if (itemAsset is EquipmentData equipment)
            return equipment.GetShopCategoryTag();

        return "GEAR // SPEC";
    }

    public string GetMetaText()
    {
        if (sourceEntry != null && !string.IsNullOrWhiteSpace(sourceEntry.metaOverride))
            return sourceEntry.metaOverride.Trim().ToUpperInvariant();

        if (itemAsset is WeaponData weapon)
        {
            WeaponData.ScaledStats stats = hasRarity
                ? weapon.GetScaledStats(rarity)
                : weapon.GetScaledStats(weapon.rarity);

            string dmgPart = weapon.bulletsPerShot > 1
                ? $"DMG {stats.damage.ToString("0.#", CultureInfo.InvariantCulture)}x{weapon.bulletsPerShot}"
                : $"DMG {stats.damage.ToString("0.#", CultureInfo.InvariantCulture)}";
            return $"{dmgPart}  •  MAG {stats.magazineSize}";
        }

        if (itemAsset is ConsumableData consumable)
        {
            switch (consumable.type)
            {
                case ConsumableType.Healing:
                    return $"CD {consumable.cooldown.ToString("0.0", CultureInfo.InvariantCulture)}S  •  MAX {consumable.maxQuickSlotStack}";
                case ConsumableType.Grenade:
                    return $"DMG {consumable.grenadeDamage.ToString("0", CultureInfo.InvariantCulture)}  •  {consumable.explosionRadius.ToString("0.0", CultureInfo.InvariantCulture)}M BLAST";
                default:
                    return $"CD {consumable.cooldown.ToString("0.0", CultureInfo.InvariantCulture)}S";
            }
        }

        if (itemAsset is EquipmentData equipment)
            return equipment.GetShopMetaText();

        return "TACTICAL GEAR";
    }

    public Sprite GetIconSprite(out Color tint)
    {
        if (sourceEntry != null && sourceEntry.iconOverride != null)
        {
            tint = Color.white;
            return sourceEntry.iconOverride;
        }

        if (itemAsset is WeaponData weapon && weapon.weaponSprite != null)
        {
            tint = Color.white;
            return weapon.weaponSprite;
        }

        if (itemAsset is ConsumableData consumable && consumable.icon != null)
        {
            tint = consumable.tintColor;
            return consumable.icon;
        }

        if (itemAsset is EquipmentData equipment && equipment.icon != null)
        {
            tint = Color.white;
            return equipment.icon;
        }

        tint = new Color(138f / 255f, 145f / 255f, 154f / 255f, 1f);
        return null;
    }

    public string GetInspectDetails()
    {
        if (itemAsset is WeaponData weapon)
        {
            LootRarity effectiveRarity = hasRarity ? rarity : weapon.rarity;
            WeaponData.ScaledStats stats = weapon.GetScaledStats(effectiveRarity);
            string rarityHex = ColorUtility.ToHtmlStringRGB(LootRarityUtility.GetColor(effectiveRarity));
            string mode = weapon.isAutomatic ? "AUTOMATIC" : "SEMI-AUTO";
            string cal = string.IsNullOrWhiteSpace(weapon.caliber) ? "STANDARD" : weapon.caliber.ToUpperInvariant();
            string dmg = weapon.bulletsPerShot > 1
                ? $"{stats.damage.ToString("0.#", CultureInfo.InvariantCulture)} x {weapon.bulletsPerShot} PELLETS"
                : stats.damage.ToString("0.#", CultureInfo.InvariantCulture);

            return
                $"RARITY:     <color=#{rarityHex}>{LootRarityUtility.GetDisplayName(effectiveRarity)}</color>\n" +
                $"FIRE MODE:  {mode}\n" +
                $"CALIBER:    {cal}\n" +
                $"DAMAGE:     {dmg}\n" +
                $"FIRE RATE:  {stats.fireRate.ToString("0.##", CultureInfo.InvariantCulture)} / S\n" +
                $"MAGAZINE:   {stats.magazineSize} RDS\n" +
                $"RELOAD:     {stats.reloadTime.ToString("0.##", CultureInfo.InvariantCulture)} S\n" +
                $"RANGE:      {stats.bulletRange.ToString("0.#", CultureInfo.InvariantCulture)} M\n" +
                $"SPREAD:     {stats.bulletSpread.ToString("0.##", CultureInfo.InvariantCulture)}°";
        }

        if (itemAsset is ConsumableData consumable)
        {
            string desc = string.IsNullOrWhiteSpace(consumable.description)
                ? "Tactical field consumable."
                : consumable.description.Trim();

            string stats;
            if (consumable.type == ConsumableType.Healing)
            {
                stats =
                    $"HEAL AMOUNT:     +{consumable.healAmount.ToString("0", CultureInfo.InvariantCulture)} HP\n" +
                    $"COOLDOWN:        {consumable.cooldown.ToString("0.##", CultureInfo.InvariantCulture)} S\n" +
                    $"QUICK-SLOT CAP:  {consumable.maxQuickSlotStack}";
            }
            else
            {
                stats =
                    $"BLAST DAMAGE:    {consumable.grenadeDamage.ToString("0", CultureInfo.InvariantCulture)}\n" +
                    $"BLAST RADIUS:    {consumable.explosionRadius.ToString("0.0", CultureInfo.InvariantCulture)} M\n" +
                    $"FUSE TIME:       {consumable.fuseTime.ToString("0.0", CultureInfo.InvariantCulture)} S\n" +
                    $"COOLDOWN:        {consumable.cooldown.ToString("0.##", CultureInfo.InvariantCulture)} S\n" +
                    $"QUICK-SLOT CAP:  {consumable.maxQuickSlotStack}";
            }

            return $"{desc}\n\n{stats}";
        }

        if (itemAsset is EquipmentData equipment)
            return equipment.GetShopInspectDetails();

        return itemAsset != null ? $"ASSET: {itemAsset.name}" : "No item details available.";
    }
}

/// <summary>
/// Runtime entry representing an item or stack in the player's inventory that can be sold at a ShopStation.
/// </summary>
[Serializable]
public class ShopSellEntry
{
    public ScriptableObject itemAsset;
    public ShopCategory category;
    public bool hasRarity;
    public LootRarity rarity = LootRarity.Common;
    public int quantity = 1;
    public bool isEquipped;
    public bool isQuickSlot;
    public int quickSlotIndex = -1;
    public int unitSellPrice;

    public bool IsStackableConsumable => itemAsset is ConsumableData c && c.isStackable;

    public string GetDisplayName()
    {
        if (itemAsset is WeaponData weapon)
            return (string.IsNullOrWhiteSpace(weapon.weaponName) ? weapon.name : weapon.weaponName).ToUpperInvariant();

        if (itemAsset is ConsumableData consumable)
            return (string.IsNullOrWhiteSpace(consumable.consumableName) ? consumable.name : consumable.consumableName).ToUpperInvariant();

        if (itemAsset is EquipmentData equipment)
            return (string.IsNullOrWhiteSpace(equipment.equipmentName) ? equipment.name : equipment.equipmentName).ToUpperInvariant();

        return itemAsset != null ? itemAsset.name.ToUpperInvariant() : "UNKNOWN ITEM";
    }

    public string GetCategoryTag()
    {
        if (itemAsset is WeaponData weapon)
        {
            string mode = weapon.isAutomatic ? "AUTO" : "SEMI";
            string cal = string.IsNullOrWhiteSpace(weapon.caliber) ? "STD" : weapon.caliber.Trim().ToUpperInvariant();
            return $"{mode} // {cal}";
        }

        if (itemAsset is ConsumableData consumable)
        {
            switch (consumable.type)
            {
                case ConsumableType.Healing:
                    return $"MEDICAL // +{consumable.healAmount.ToString("0", CultureInfo.InvariantCulture)} HP";
                case ConsumableType.Grenade:
                    return "ORDNANCE // HE";
                default:
                    return "SUPPLY // ITEM";
            }
        }

        if (itemAsset is EquipmentData equipment)
            return equipment.GetShopCategoryTag();

        return "GEAR // SPEC";
    }

    public string GetMetaText()
    {
        if (itemAsset is WeaponData weapon)
        {
            WeaponData.ScaledStats stats = hasRarity
                ? weapon.GetScaledStats(rarity)
                : weapon.GetScaledStats(weapon.rarity);

            string dmgPart = weapon.bulletsPerShot > 1
                ? $"DMG {stats.damage.ToString("0.#", CultureInfo.InvariantCulture)}x{weapon.bulletsPerShot}"
                : $"DMG {stats.damage.ToString("0.#", CultureInfo.InvariantCulture)}";
            return $"{dmgPart}  •  MAG {stats.magazineSize}";
        }

        if (itemAsset is ConsumableData consumable)
        {
            switch (consumable.type)
            {
                case ConsumableType.Healing:
                    return $"CD {consumable.cooldown.ToString("0.0", CultureInfo.InvariantCulture)}S  •  MAX {consumable.maxQuickSlotStack}";
                case ConsumableType.Grenade:
                    return $"DMG {consumable.grenadeDamage.ToString("0", CultureInfo.InvariantCulture)}  •  {consumable.explosionRadius.ToString("0.0", CultureInfo.InvariantCulture)}M BLAST";
                default:
                    return $"CD {consumable.cooldown.ToString("0.0", CultureInfo.InvariantCulture)}S";
            }
        }

        if (itemAsset is EquipmentData equipment)
            return equipment.GetShopMetaText();

        return "TACTICAL GEAR";
    }

    public Sprite GetIconSprite(out Color tint)
    {
        if (itemAsset is WeaponData weapon && weapon.weaponSprite != null)
        {
            tint = Color.white;
            return weapon.weaponSprite;
        }

        if (itemAsset is ConsumableData consumable && consumable.icon != null)
        {
            tint = consumable.tintColor;
            return consumable.icon;
        }

        if (itemAsset is EquipmentData equipment && equipment.icon != null)
        {
            tint = Color.white;
            return equipment.icon;
        }

        tint = new Color(138f / 255f, 145f / 255f, 154f / 255f, 1f);
        return null;
    }

    public string GetInspectDetails()
    {
        if (itemAsset is WeaponData weapon)
        {
            LootRarity effectiveRarity = hasRarity ? rarity : weapon.rarity;
            WeaponData.ScaledStats stats = weapon.GetScaledStats(effectiveRarity);
            string rarityHex = ColorUtility.ToHtmlStringRGB(LootRarityUtility.GetColor(effectiveRarity));
            string mode = weapon.isAutomatic ? "AUTOMATIC" : "SEMI-AUTO";
            string cal = string.IsNullOrWhiteSpace(weapon.caliber) ? "STANDARD" : weapon.caliber.ToUpperInvariant();
            string dmg = weapon.bulletsPerShot > 1
                ? $"{stats.damage.ToString("0.#", CultureInfo.InvariantCulture)} x {weapon.bulletsPerShot} PELLETS"
                : stats.damage.ToString("0.#", CultureInfo.InvariantCulture);

            return
                $"RARITY:     <color=#{rarityHex}>{LootRarityUtility.GetDisplayName(effectiveRarity)}</color>\n" +
                $"FIRE MODE:  {mode}\n" +
                $"CALIBER:    {cal}\n" +
                $"DAMAGE:     {dmg}\n" +
                $"FIRE RATE:  {stats.fireRate.ToString("0.##", CultureInfo.InvariantCulture)} / S\n" +
                $"MAGAZINE:   {stats.magazineSize} RDS\n" +
                $"RELOAD:     {stats.reloadTime.ToString("0.##", CultureInfo.InvariantCulture)} S\n" +
                $"RANGE:      {stats.bulletRange.ToString("0.#", CultureInfo.InvariantCulture)} M\n" +
                $"SPREAD:     {stats.bulletSpread.ToString("0.##", CultureInfo.InvariantCulture)}°";
        }

        if (itemAsset is ConsumableData consumable)
        {
            string desc = string.IsNullOrWhiteSpace(consumable.description)
                ? "Tactical field consumable."
                : consumable.description.Trim();

            string stats;
            if (consumable.type == ConsumableType.Healing)
            {
                stats =
                    $"HEAL AMOUNT:     +{consumable.healAmount.ToString("0", CultureInfo.InvariantCulture)} HP\n" +
                    $"COOLDOWN:        {consumable.cooldown.ToString("0.##", CultureInfo.InvariantCulture)} S\n" +
                    $"QUICK-SLOT CAP:  {consumable.maxQuickSlotStack}";
            }
            else
            {
                stats =
                    $"BLAST DAMAGE:    {consumable.grenadeDamage.ToString("0", CultureInfo.InvariantCulture)}\n" +
                    $"BLAST RADIUS:    {consumable.explosionRadius.ToString("0.0", CultureInfo.InvariantCulture)} M\n" +
                    $"FUSE TIME:       {consumable.fuseTime.ToString("0.0", CultureInfo.InvariantCulture)} S\n" +
                    $"COOLDOWN:        {consumable.cooldown.ToString("0.##", CultureInfo.InvariantCulture)} S\n" +
                    $"QUICK-SLOT CAP:  {consumable.maxQuickSlotStack}";
            }

            return $"{desc}\n\n{stats}";
        }

        if (itemAsset is EquipmentData equipment)
            return equipment.GetShopInspectDetails();

        return itemAsset != null ? $"ASSET: {itemAsset.name}" : "No item details available.";
    }
}

/// <summary>
/// Tweakable ScriptableObject defining a shop's restock cadence, category roll counts,
/// and weighted random item pool.
/// </summary>
[CreateAssetMenu(fileName = "DefaultShopCatalog", menuName = "Darkzone/Shop Catalog Data")]
public class ShopCatalogData : ScriptableObject
{
    [Header("Restock Cadence")]
    [Tooltip("Number of completed Darkzone runs between automatic shop stock refreshes.")]
    [Min(1)]
    public int runsPerRestock = 2;

    [Tooltip("Rolled prices are rounded to the nearest multiple of this step when priceVariance > 0.")]
    [Min(1)]
    public int priceRoundingStep = 10;

    [Header("Sellback Pricing")]
    [Tooltip("Fraction of an item's base/rarity-scaled buy price paid when selling to the shop.")]
    [Range(0.1f, 1f)]
    public float sellPriceMultiplier = 0.5f;

    [Tooltip("Fallback base price for weapons not listed in the shop item pool.")]
    [Min(1)]
    public int fallbackWeaponBasePrice = 250;

    [Tooltip("Fallback base price for equipment not listed in the shop item pool.")]
    [Min(1)]
    public int fallbackEquipmentBasePrice = 400;

    [Tooltip("Fallback base price for consumables not listed in the shop item pool.")]
    [Min(1)]
    public int fallbackConsumableBasePrice = 120;

    [Header("Category Roll Configuration")]
    public List<ShopCategoryRollConfig> categoryConfigs = new List<ShopCategoryRollConfig>
    {
        new ShopCategoryRollConfig { category = ShopCategory.Weapons, minListings = 3, maxListings = 4, allowDuplicates = false },
        new ShopCategoryRollConfig { category = ShopCategory.Equipment, minListings = 0, maxListings = 0, allowDuplicates = false },
        new ShopCategoryRollConfig { category = ShopCategory.Consumables, minListings = 2, maxListings = 2, allowDuplicates = false }
    };

    [Header("Item Pool")]
    public List<ShopPoolEntry> itemPool = new List<ShopPoolEntry>();

    /// <summary>
    /// Generates a randomized list of shop listings according to category configs and weights.
    /// </summary>
    public List<ShopListingRuntime> RollListings()
    {
        List<ShopListingRuntime> results = new List<ShopListingRuntime>();
        if (categoryConfigs == null || itemPool == null)
            return results;

        for (int c = 0; c < categoryConfigs.Count; c++)
        {
            ShopCategoryRollConfig cfg = categoryConfigs[c];
            if (cfg == null) continue;

            int min = Mathf.Max(0, cfg.minListings);
            int max = Mathf.Max(min, cfg.maxListings);
            if (max == 0) continue;

            List<ShopPoolEntry> candidates = new List<ShopPoolEntry>();
            for (int i = 0; i < itemPool.Count; i++)
            {
                ShopPoolEntry entry = itemPool[i];
                if (entry != null && entry.itemAsset != null && entry.category == cfg.category && entry.spawnWeight > 0f)
                    candidates.Add(entry);
            }

            if (candidates.Count == 0) continue;

            int targetCount = UnityEngine.Random.Range(min, max + 1);
            if (!cfg.allowDuplicates)
                targetCount = Mathf.Min(targetCount, candidates.Count);

            if (targetCount <= 0) continue;

            List<ShopPoolEntry> available = new List<ShopPoolEntry>(candidates);
            int picked = 0;

            // Guaranteed items first
            for (int i = available.Count - 1; i >= 0 && picked < targetCount; i--)
            {
                if (!available[i].alwaysIncluded) continue;

                results.Add(CreateRuntimeListing(available[i]));
                picked++;
                if (!cfg.allowDuplicates)
                    available.RemoveAt(i);
            }

            // Weighted random selection for remaining slots
            while (picked < targetCount && available.Count > 0)
            {
                int chosenIndex = PickWeightedIndex(available);
                if (chosenIndex < 0) break;

                results.Add(CreateRuntimeListing(available[chosenIndex]));
                picked++;

                if (!cfg.allowDuplicates)
                    available.RemoveAt(chosenIndex);
            }
        }

        return results;
    }

    private ShopListingRuntime CreateRuntimeListing(ShopPoolEntry entry)
    {
        bool isFixedRarityEquipment = entry.itemAsset is EquipmentData;
        bool supportsRarity = entry.itemAsset is IRarityItem
            || entry.category == ShopCategory.Weapons
            || entry.category == ShopCategory.Equipment;

        LootRarity rolledRarity = isFixedRarityEquipment
            ? ((EquipmentData)entry.itemAsset).rarity
            : (supportsRarity ? LootRarityUtility.RollUniformRarity() : LootRarity.Common);

        float rarityPriceFactor = (supportsRarity && !isFixedRarityEquipment)
            ? LootRarityUtility.GetPriceMultiplier(rolledRarity)
            : 1f;
        float varianceFactor = (entry.priceVariance > 0f && entry.basePrice > 0)
            ? UnityEngine.Random.Range(1f - entry.priceVariance, 1f + entry.priceVariance)
            : 1f;

        int rolledPrice = Mathf.Max(0, entry.basePrice);
        if (entry.basePrice > 0 && ((supportsRarity && !isFixedRarityEquipment) || entry.priceVariance > 0f))
        {
            int step = Mathf.Max(1, priceRoundingStep);
            rolledPrice = Mathf.Max(0, Mathf.RoundToInt((entry.basePrice * rarityPriceFactor * varianceFactor) / step) * step);
        }

        int rolledStock;
        if (entry.unlimitedStock)
        {
            rolledStock = -1;
        }
        else if (entry.maxStock <= 0)
        {
            rolledStock = 0;
        }
        else
        {
            int lo = Mathf.Max(1, Mathf.Min(entry.minStock, entry.maxStock));
            int hi = Mathf.Max(lo, entry.maxStock);
            rolledStock = UnityEngine.Random.Range(lo, hi + 1);
        }

        return new ShopListingRuntime
        {
            sourceEntry = entry,
            itemAsset = entry.itemAsset,
            category = entry.category,
            hasRarity = supportsRarity,
            rarity = rolledRarity,
            price = rolledPrice,
            initialStock = rolledStock,
            remainingStock = rolledStock
        };
    }

    private static int PickWeightedIndex(List<ShopPoolEntry> entries)
    {
        float totalWeight = 0f;
        for (int i = 0; i < entries.Count; i++)
            totalWeight += Mathf.Max(0f, entries[i].spawnWeight);

        if (totalWeight <= 0f)
            return entries.Count > 0 ? 0 : -1;

        float roll = UnityEngine.Random.Range(0f, totalWeight);
        float cumulative = 0f;
        for (int i = 0; i < entries.Count; i++)
        {
            cumulative += Mathf.Max(0f, entries[i].spawnWeight);
            if (roll <= cumulative)
                return i;
        }

        return entries.Count - 1;
    }

    /// <summary>
    /// Computes the unit sellback price for a player-owned item based on the catalog's itemPool,
    /// rarity price multiplier, and sellPriceMultiplier.
    /// </summary>
    public int GetSellPrice(ScriptableObject itemAsset, LootRarity rarity, bool hasRarity)
    {
        if (itemAsset == null)
            return 0;

        ScriptableObject template = ResolveItemTemplate(itemAsset);
        ShopPoolEntry matchedEntry = FindPoolEntry(template);

        bool isFixedRarityEquipment = itemAsset is EquipmentData;
        int basePrice;
        bool applyRarityFactor;

        if (matchedEntry != null)
        {
            if (matchedEntry.basePrice <= 0)
                return 0;

            basePrice = matchedEntry.basePrice;
            applyRarityFactor = hasRarity && !isFixedRarityEquipment;
        }
        else if (itemAsset is WeaponData)
        {
            basePrice = Mathf.Max(1, fallbackWeaponBasePrice);
            applyRarityFactor = hasRarity;
        }
        else if (itemAsset is EquipmentData)
        {
            basePrice = Mathf.Max(1, fallbackEquipmentBasePrice);
            applyRarityFactor = hasRarity;
        }
        else
        {
            basePrice = Mathf.Max(1, fallbackConsumableBasePrice);
            applyRarityFactor = false;
        }

        float rarityFactor = applyRarityFactor ? LootRarityUtility.GetPriceMultiplier(rarity) : 1f;
        float rawSell = basePrice * rarityFactor * Mathf.Clamp(sellPriceMultiplier, 0.1f, 1f);
        int step = Mathf.Max(1, priceRoundingStep);
        int rounded = Mathf.RoundToInt(rawSell / step) * step;
        return Mathf.Max(1, rounded);
    }

    private ShopPoolEntry FindPoolEntry(ScriptableObject template)
    {
        if (template == null || itemPool == null)
            return null;

        for (int i = 0; i < itemPool.Count; i++)
        {
            ShopPoolEntry entry = itemPool[i];
            if (entry == null || entry.itemAsset == null) continue;

            if (entry.itemAsset == template)
                return entry;

            if (entry.itemAsset is WeaponData ew && template is WeaponData tw && ew.GetTemplate() == tw)
                return entry;

            if (entry.itemAsset is EquipmentData ee && template is EquipmentData te && ee.GetTemplate() == te)
                return entry;

            if (entry.itemAsset is ConsumableData ec && template is ConsumableData tc && ec.Matches(tc))
                return entry;
        }

        return null;
    }

    private static ScriptableObject ResolveItemTemplate(ScriptableObject itemAsset)
    {
        if (itemAsset is WeaponData weapon)
            return weapon.GetTemplate();
        if (itemAsset is EquipmentData equipment)
            return equipment.GetTemplate();
        if (itemAsset is ConsumableData consumable)
            return consumable.GetTemplate();
        return itemAsset;
    }
}
