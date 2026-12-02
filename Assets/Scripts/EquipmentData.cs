using UnityEngine;

/// <summary>
/// Data asset defining a wearable equipment item (Vest or Mask).
/// Vests grant +Armor (direct percentage damage reduction up to 80% at Exotic).
/// Masks grant a Protection Class (1-4) used to unlock Darkzone sectors.
/// </summary>
[CreateAssetMenu(fileName = "NewEquipment", menuName = "Darkzone/Equipment Data")]
public class EquipmentData : ScriptableObject, IRarityItem
{
    [Header("General")]
    [Tooltip("Display name of the equipment item.")]
    public string equipmentName = "Equipment";

    [Tooltip("Slot this equipment occupies (Vest or Mask).")]
    public EquipmentSlotType slotType = EquipmentSlotType.Vest;

    [Tooltip("Fixed rarity tier of this equipment item.")]
    public LootRarity rarity = LootRarity.Common;

    [Tooltip("Brief description shown in the shop inspect panel.")]
    [TextArea(2, 4)]
    public string description = "";

    [Tooltip("Icon sprite shown in chests, inventory, loadout, and shop.")]
    public Sprite icon;

    [Header("Vest Stats")]
    [Tooltip("Armor rating and direct percentage damage reduction (80% max at Exotic).")]
    [Range(0f, 80f)]
    public float armorPercent = 15f;

    [Header("Mask Stats")]
    [Tooltip("Protection class (1-4) required to deploy into matching Darkzone sectors.")]
    [Range(0, 4)]
    public int protectionClass = 1;

    /// <summary>
    /// True when this object is an independent runtime instance cloned for an inventory item.
    /// </summary>
    [System.NonSerialized]
    public bool isRuntimeInstance;

    [System.NonSerialized]
    private EquipmentData sourceTemplate;

    public LootRarity Rarity => rarity;

    /// <summary>
    /// Damage reduction fraction in [0, 0.80] for Vests (0 for Masks).
    /// </summary>
    public float DamageReductionFraction =>
        slotType == EquipmentSlotType.Vest ? Mathf.Clamp(armorPercent / 100f, 0f, 0.80f) : 0f;

    /// <summary>
    /// Protection class in [0, 4] for Masks (0 for Vests).
    /// </summary>
    public int EffectiveProtectionClass =>
        slotType == EquipmentSlotType.Mask ? Mathf.Clamp(protectionClass, 0, 4) : 0;

    /// <summary>
    /// Returns the original template asset for this equipment item.
    /// </summary>
    public EquipmentData GetTemplate()
    {
        return sourceTemplate != null ? sourceTemplate : this;
    }

    /// <summary>
    /// Creates an independent runtime instance preserving rarity and stats.
    /// </summary>
    public EquipmentData CreateRuntimeInstance()
    {
        EquipmentData template = GetTemplate();
        EquipmentData instance = Instantiate(template);
        instance.name = template.name;
        instance.isRuntimeInstance = true;
        instance.sourceTemplate = template;
        return instance;
    }

    /// <summary>
    /// Formats a concise rich-text stats summary for Loadout & Inventory cards.
    /// </summary>
    public string GetStatsSummary()
    {
        if (slotType == EquipmentSlotType.Vest)
        {
            float clampedArmor = Mathf.Clamp(armorPercent, 0f, 80f);
            return $"<color=#8A919A>+{clampedArmor:0} ARMOR</color>  <color=#4F555E>•</color>  <color=#8A919A>{clampedArmor:0}% DMG RED.</color>";
        }

        int maskClass = EffectiveProtectionClass;
        return $"<color=#8A919A>CLASS {maskClass} PROTECTION</color>  <color=#4F555E>•</color>  <color=#4F555E>ZONE {maskClass}</color>";
    }

    public string GetShopCategoryTag()
    {
        return slotType == EquipmentSlotType.Vest ? "ARMOR // VEST" : "RESPIRATOR // MASK";
    }

    public string GetShopMetaText()
    {
        if (slotType == EquipmentSlotType.Vest)
        {
            float clampedArmor = Mathf.Clamp(armorPercent, 0f, 80f);
            return $"+{clampedArmor:0} ARMOR  •  {clampedArmor:0}% DMG RED.";
        }

        return $"PROTECTION CLASS {EffectiveProtectionClass}";
    }

    public string GetShopInspectDetails()
    {
        string rarityHex = ColorUtility.ToHtmlStringRGB(LootRarityUtility.GetColor(rarity));
        string slotLabel = slotType == EquipmentSlotType.Vest ? "TACTICAL VEST" : "PROTECTIVE MASK";
        string desc = string.IsNullOrWhiteSpace(description)
            ? (slotType == EquipmentSlotType.Vest ? "Ballistic protective vest." : "Filtered Darkzone respirator.")
            : description.Trim();

        if (slotType == EquipmentSlotType.Vest)
        {
            float clampedArmor = Mathf.Clamp(armorPercent, 0f, 80f);
            return
                $"{desc}\n\n" +
                $"SLOT:          {slotLabel}\n" +
                $"RARITY:        <color=#{rarityHex}>{LootRarityUtility.GetDisplayName(rarity)}</color>\n" +
                $"ARMOR RATING:  +{clampedArmor:0}\n" +
                $"DMG REDUCTION: {clampedArmor:0}%";
        }

        int maskClass = EffectiveProtectionClass;
        return
            $"{desc}\n\n" +
            $"SLOT:             {slotLabel}\n" +
            $"RARITY:           <color=#{rarityHex}>{LootRarityUtility.GetDisplayName(rarity)}</color>\n" +
            $"PROTECTION CLASS: CLASS {maskClass}\n" +
            $"CLEARANCE:        SECTORS 01 - {maskClass:00}";
    }
}
