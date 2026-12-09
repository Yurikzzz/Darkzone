using System.Globalization;
using UnityEngine;

/// <summary>
/// Consumable data asset for throwable explosive grenades.
/// </summary>
[CreateAssetMenu(fileName = "NewGrenadeConsumable", menuName = "Darkzone/Consumables/Grenade Consumable")]
public class GrenadeConsumableData : ConsumableData
{
    [Header("Grenade Settings")]
    [Tooltip("Explosive damage dealt to enemies caught in the blast radius.")]
    public float grenadeDamage = 80f;

    [Tooltip("Radius of the explosion in world units.")]
    public float explosionRadius = 3.5f;

    [Tooltip("Initial flight speed when thrown.")]
    public float throwSpeed = 12f;

    [Tooltip("Seconds before detonation after being thrown.")]
    public float fuseTime = 1.5f;

    [Tooltip("Knockback force applied to enemies caught in the explosion.")]
    public float explosionKnockback = 6f;

    [Tooltip("Color of the explosion blast circle.")]
    public Color explosionColor = new Color(1f, 0.55f, 0.1f, 0.9f);

    [Tooltip("Camera shake intensity at the center of the explosion.")]
    [Range(0f, 1f)]
    public float explosionShakeIntensity = 0.22f;

    [Tooltip("Duration in seconds of the explosion camera shake.")]
    [Range(0.05f, 1f)]
    public float explosionShakeDuration = 0.3f;

    [Header("Obstacle Collision")]
    [Tooltip("Radius used for swept circle collision checks against obstacles while flying.")]
    public float collisionRadius = 0.16f;

    [Tooltip("Velocity multiplier preserved after bouncing off a solid obstacle (0 = stops dead, 1 = elastic bounce).")]
    [Range(0f, 1f)]
    public float bounceRestitution = 0.55f;

    [Tooltip("Layers checked for solid obstacles when the grenade is thrown.")]
    public LayerMask obstacleLayerMask = ~0;

    [Header("Explosion VFX")]
    [Tooltip("Scale multiplier on top of automatic radius-to-shockwave matching.")]
    public float explosionVfxScale = 1f;

    [Tooltip("Fire intensity factor for the procedural explosion.")]
    public float explosionFire = 0.3f;

    [Tooltip("Earth/debris intensity factor for the procedural explosion.")]
    public float explosionEarth = 1.6f;

    [Tooltip("Number of flying stone chunks spawned by the explosion.")]
    public int explosionChunks = 26;

    [Tooltip("Surface stone tint used for debris, scorch dust, and outer shockwave ring.")]
    public Color explosionSurfaceColor = new Color(74f / 255f, 63f / 255f, 105f / 255f, 1f);

    public override ConsumableType Type => ConsumableType.Grenade;

    public override bool Use(PlayerConsumables user)
    {
        if (user == null) return false;

        Vector2 mousePos = Camera.main != null
            ? (Vector2)Camera.main.ScreenToWorldPoint(Input.mousePosition)
            : (Vector2)user.transform.position + Vector2.right;

        GameObject grenadeObj = new GameObject($"Thrown_{consumableName}");
        ThrownGrenade grenade = grenadeObj.AddComponent<ThrownGrenade>();
        grenade.Initialize(this, user.transform.position, mousePos);

        return true;
    }

    public override string GetStatsSummary()
    {
        return $"<color=#8A919A>DMG {grenadeDamage:0}</color>  <color=#4F555E>•</color>  <color=#8A919A>RAD {explosionRadius:0.1}m</color>  <color=#4F555E>•</color>  <color=#4F555E>FUSE {fuseTime:0.1}s</color>";
    }

    public override string GetShopCategoryTag()
    {
        return "ORDNANCE // HE";
    }

    public override string GetShopMetaText()
    {
        return $"DMG {grenadeDamage.ToString("0", CultureInfo.InvariantCulture)}  •  {explosionRadius.ToString("0.0", CultureInfo.InvariantCulture)}M BLAST";
    }

    public override string GetShopInspectDetails()
    {
        return
            $"{GetNormalizedDescription()}\n\n" +
            $"BLAST DAMAGE:    {grenadeDamage.ToString("0", CultureInfo.InvariantCulture)}\n" +
            $"BLAST RADIUS:    {explosionRadius.ToString("0.0", CultureInfo.InvariantCulture)} M\n" +
            $"FUSE TIME:       {fuseTime.ToString("0.0", CultureInfo.InvariantCulture)} S\n" +
            $"COOLDOWN:        {cooldown.ToString("0.##", CultureInfo.InvariantCulture)} S\n" +
            $"QUICK-SLOT CAP:  {maxQuickSlotStack}";
    }
}
