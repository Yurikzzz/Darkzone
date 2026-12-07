using System;
using System.Globalization;
using UnityEngine;

public enum ConsumableType
{
    Healing,
    Grenade
}

/// <summary>
/// Abstract ScriptableObject base class defining shared properties and behavior for consumable items.
/// Subclass this to add new consumable types (e.g. healing items, throwable grenades).
/// </summary>
public abstract class ConsumableData : ScriptableObject
{
    [Header("General Info")]
    [Tooltip("Display name of the consumable.")]
    public string consumableName = "Consumable";

    [Tooltip("Brief description of the item's effects.")]
    [TextArea(2, 4)]
    public string description = "Consumable item description.";

    [Tooltip("Icon sprite for UI and world drops. Uses white square placeholder if not set.")]
    public Sprite icon;

    [Tooltip("Color tint applied to the placeholder sprite and UI.")]
    public Color tintColor = Color.white;

    [Tooltip("Minimum time in seconds between uses.")]
    public float cooldown = 0.5f;

    [Header("Stacking Settings")]
    [Tooltip("If true, identical consumables merge into a single stack in stash, active inventory, and HUD.")]
    public bool isStackable = true;

    [Tooltip("Maximum number of units that can be equipped into a single quick-slot from the loadout menu.")]
    [Min(1)]
    public int maxQuickSlotStack = 5;

    /// <summary>
    /// True when this object is an independent runtime instance cloned for an inventory item.
    /// </summary>
    [NonSerialized]
    public bool isRuntimeInstance;

    /// <summary>
    /// Canonical ScriptableObject template asset used for stack identity matching.
    /// </summary>
    [NonSerialized]
    public ConsumableData templateAsset;

    /// <summary>
    /// Category of consumable behavior implemented by this subclass.
    /// </summary>
    public abstract ConsumableType Type { get; }

    /// <summary>
    /// Executes this consumable's effect when used by the player.
    /// </summary>
    public abstract bool Use(PlayerConsumables user);

    /// <summary>
    /// Formats a concise stats string for UI cards.
    /// </summary>
    public abstract string GetStatsSummary();

    public virtual string GetShopCategoryTag() => "SUPPLY // ITEM";

    public virtual string GetShopMetaText() => $"CD {cooldown.ToString("0.0", CultureInfo.InvariantCulture)}S";

    public virtual string GetShopInspectDetails()
    {
        return
            $"{GetNormalizedDescription()}\n\n" +
            $"COOLDOWN:        {cooldown.ToString("0.##", CultureInfo.InvariantCulture)} S\n" +
            $"QUICK-SLOT CAP:  {maxQuickSlotStack}";
    }

    protected string GetNormalizedDescription()
    {
        return string.IsNullOrWhiteSpace(description)
            ? "Tactical field consumable."
            : description.Trim();
    }

    /// <summary>
    /// Returns the canonical template asset for this consumable (or self if already the template).
    /// </summary>
    public ConsumableData GetTemplate()
    {
        return templateAsset != null ? templateAsset : this;
    }

    /// <summary>
    /// Returns true if this consumable represents the same stackable item type as <paramref name="other"/>.
    /// Non-stackable items only match by exact object reference.
    /// </summary>
    public bool Matches(ConsumableData other)
    {
        if (other == null) return false;
        if (!isStackable || !other.isStackable) return this == other;

        ConsumableData myTemplate = GetTemplate();
        ConsumableData otherTemplate = other.GetTemplate();
        if (myTemplate == otherTemplate) return true;

        return !myTemplate.isRuntimeInstance &&
               !otherTemplate.isRuntimeInstance &&
               myTemplate.GetType() == otherTemplate.GetType() &&
               string.Equals(myTemplate.consumableName, otherTemplate.consumableName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Creates an independent runtime instance of this consumable with its own separate stats.
    /// </summary>
    public ConsumableData CreateRuntimeInstance()
    {
        ConsumableData instance = Instantiate(this);
        instance.name = name;
        instance.isRuntimeInstance = true;
        instance.templateAsset = GetTemplate();
        return instance;
    }
}
