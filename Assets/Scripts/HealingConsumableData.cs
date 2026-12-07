using System.Globalization;
using UnityEngine;

/// <summary>
/// Consumable data asset for healing items that restore player health immediately upon use.
/// </summary>
[CreateAssetMenu(fileName = "NewHealingConsumable", menuName = "Darkzone/Consumables/Healing Consumable")]
public class HealingConsumableData : ConsumableData
{
    [Header("Healing Settings")]
    [Tooltip("Amount of health restored immediately upon use.")]
    public float healAmount = 50f;

    [Tooltip("Color of the healing visual effect.")]
    public Color healEffectColor = new Color(0.2f, 0.95f, 0.35f, 0.9f);

    public override ConsumableType Type => ConsumableType.Healing;

    public override bool Use(PlayerConsumables user)
    {
        if (user == null || user.PlayerHealth == null) return false;

        user.PlayerHealth.Heal(healAmount);

        if (Application.isPlaying)
        {
            HealVFX.SpawnOptions vfxOpts = HealVFX.SpawnOptions.Default;
            vfxOpts.kind = HealVFX.Kind.Heal;
            vfxOpts.target = user.transform;
            vfxOpts.targetRenderer = user.PlayerSpriteRenderer;
            vfxOpts.position = user.transform.position;
            vfxOpts.scale = user.HealVfxScale;
            HealVFX.Spawn(vfxOpts);
        }

        return true;
    }

    public override string GetStatsSummary()
    {
        return $"<color=#8A919A>HEAL +{healAmount:0} HP</color>";
    }

    public override string GetShopCategoryTag()
    {
        return $"MEDICAL // +{healAmount.ToString("0", CultureInfo.InvariantCulture)} HP";
    }

    public override string GetShopMetaText()
    {
        return $"CD {cooldown.ToString("0.0", CultureInfo.InvariantCulture)}S  •  MAX {maxQuickSlotStack}";
    }

    public override string GetShopInspectDetails()
    {
        return
            $"{GetNormalizedDescription()}\n\n" +
            $"HEAL AMOUNT:     +{healAmount.ToString("0", CultureInfo.InvariantCulture)} HP\n" +
            $"COOLDOWN:        {cooldown.ToString("0.##", CultureInfo.InvariantCulture)} S\n" +
            $"QUICK-SLOT CAP:  {maxQuickSlotStack}";
    }
}
