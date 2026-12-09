using UnityEngine;

/// <summary>
/// Marks a Darkzone sector hierarchy root (e.g. DARKZONE, Zone_02, Zone_03, Zone_04)
/// and binds its child spawners, chests, and evac teleporters to a ZoneData asset.
/// </summary>
public class ZoneSectorRoot : MonoBehaviour
{
    [Tooltip("ZoneData asset that owns all spawners, chests, and evac points under this root.")]
    [SerializeField] private ZoneData zoneData;

    public ZoneData ZoneData
    {
        get => zoneData;
        set => zoneData = value;
    }

    /// <summary>
    /// Resolves the owning ZoneData for a component from an explicit override or an ancestor ZoneSectorRoot.
    /// </summary>
    public static ZoneData ResolveZoneFor(Component comp, ZoneData explicitOverride = null)
    {
        if (explicitOverride != null)
            return explicitOverride;

        if (comp == null)
            return null;

        ZoneSectorRoot root = comp.GetComponentInParent<ZoneSectorRoot>(true);
        return root != null ? root.ZoneData : null;
    }

    /// <summary>
    /// Returns true if an object's resolved ZoneData belongs to the currently active zone.
    /// Falls back to true for unbound objects only if no ZoneSectorRoot exists in the scene.
    /// </summary>
    public static bool MatchesZone(ZoneData ownerZone, ZoneData activeZone)
    {
        if (activeZone == null)
            return false;

        if (ownerZone == null)
            return FindFirstObjectByType<ZoneSectorRoot>(FindObjectsInactive.Include) == null;

        if (ownerZone == activeZone)
            return true;

        if (!string.IsNullOrWhiteSpace(ownerZone.zoneId) && !string.IsNullOrWhiteSpace(activeZone.zoneId))
            return string.Equals(ownerZone.zoneId, activeZone.zoneId, System.StringComparison.OrdinalIgnoreCase);

        return false;
    }
}
