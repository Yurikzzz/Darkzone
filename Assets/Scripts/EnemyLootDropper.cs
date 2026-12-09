using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Attached to enemies to roll for consumable drops on death.
/// Drops items like Medkits and Frag Grenades with tweakable drop rates.
/// </summary>
[RequireComponent(typeof(Enemy))]
public class EnemyLootDropper : MonoBehaviour
{
    [Header("Drop Settings")]
    [Tooltip("Probability of dropping a consumable on death (0.0 = 0%, 1.0 = 100%).")]
    [Range(0f, 1f)]
    [SerializeField] private float dropChance = 0.5f;

    [Tooltip("List of possible consumable drops.")]
    [SerializeField] private List<ConsumableData> dropPool = new List<ConsumableData>();

    [Tooltip("Physics pop force applied to the dropped item.")]
    [SerializeField] private float popForce = 2.2f;

    [Header("Coin Drop Settings")]
    [Tooltip("Probability of dropping coins on death (0.0 = 0%, 1.0 = 100%).")]
    [Range(0f, 1f)]
    [SerializeField] private float coinDropChance = 1f;

    [Tooltip("Minimum number of coins dropped when a coin drop succeeds.")]
    [Min(0)]
    [SerializeField] private int minCoins = 1;

    [Tooltip("Maximum number of coins dropped when a coin drop succeeds.")]
    [Min(0)]
    [SerializeField] private int maxCoins = 3;

    [Tooltip("Currency value granted by each dropped coin.")]
    [Min(1)]
    [SerializeField] private int coinValue = 1;

    [Header("Scatter")]
    [Tooltip("Scatter pop speed applied to dropped coins.")]
    [SerializeField] private float coinPopForce = 2.4f;

    [Header("Gear Drop Settings (Weapons & Vests)")]
    [Tooltip("Constant probability of dropping a Weapon or Vest on death across all waves.")]
    [Range(0f, 1f)]
    [SerializeField] private float gearDropChance = 0.20f;

    [Tooltip("Chance that a gear drop is a Vest instead of a Weapon (0.5 = 50% Vest / 50% Weapon). Masks are never dropped.")]
    [Range(0f, 1f)]
    [SerializeField] private float armorDropWeight = 0.50f;

    [Tooltip("Scatter pop speed applied to dropped weapons and vests.")]
    [SerializeField] private float gearPopForce = 2.6f;

    [Tooltip("Weapons eligible to drop from enemies (Pistol excluded by default).")]
    [SerializeField] private List<WeaponData> weaponDropPool = new List<WeaponData>();

    [Tooltip("Armor Vests eligible to drop from enemies (Masks are excluded).")]
    [SerializeField] private List<EquipmentData> vestDropPool = new List<EquipmentData>();

    private Enemy enemy;
    private bool hasDropped;
    private int spawnedWave = 1;
    private ZoneData spawnedZone;

    public float DropChance
    {
        get => dropChance;
        set => dropChance = Mathf.Clamp01(value);
    }

    public List<ConsumableData> DropPool => dropPool;

    /// <summary>
    /// Scales coin value and consumable drop chance for higher-tier zones.
    /// </summary>
    public void ApplyDropScaling(float coinValueMultiplier, float consumableDropChanceBonus)
    {
        coinValue = Mathf.Max(1, Mathf.RoundToInt(coinValue * Mathf.Max(0.1f, coinValueMultiplier)));
        dropChance = Mathf.Clamp01(dropChance + consumableDropChanceBonus);
    }

    /// <summary>
    /// Stores the wave number and sector ZoneData that spawned this enemy for loot rarity rolling.
    /// </summary>
    public void SetWaveContext(int wave, ZoneData zone)
    {
        spawnedWave = Mathf.Max(1, wave);
        spawnedZone = zone;
    }

    private void Awake()
    {
        enemy = GetComponent<Enemy>();
        if (enemy != null)
        {
            enemy.OnDeath += HandleDeath;
        }

        // Auto-find default consumables if pool is empty
        if (dropPool == null || dropPool.Count == 0)
        {
            LoadDefaultDropPool();
        }

        if (weaponDropPool == null || weaponDropPool.Count == 0)
        {
            LoadDefaultWeaponPool();
        }

        if (vestDropPool == null || vestDropPool.Count == 0)
        {
            LoadDefaultVestPool();
        }
    }

    private void OnDestroy()
    {
        if (enemy != null)
        {
            enemy.OnDeath -= HandleDeath;
        }
    }

    private void LoadDefaultDropPool()
    {
        dropPool = new List<ConsumableData>();
        ConsumableData[] allConsumables = Resources.FindObjectsOfTypeAll<ConsumableData>();
        foreach (var c in allConsumables)
        {
            if (c != null && !c.isRuntimeInstance && !dropPool.Contains(c))
            {
                dropPool.Add(c);
            }
        }
    }

    private void LoadDefaultWeaponPool()
    {
        weaponDropPool = new List<WeaponData>();
        WeaponData[] allWeapons = Resources.FindObjectsOfTypeAll<WeaponData>();
        foreach (var w in allWeapons)
        {
            if (w != null && !w.isRuntimeInstance && !w.name.ToLower().Contains("pistol") && !weaponDropPool.Contains(w))
            {
                weaponDropPool.Add(w);
            }
        }
    }

    private void LoadDefaultVestPool()
    {
        vestDropPool = new List<EquipmentData>();

        EquipmentData[] resourceEquipment = Resources.LoadAll<EquipmentData>("Equipment");
        foreach (var eq in resourceEquipment)
        {
            if (eq != null && !eq.isRuntimeInstance && eq.slotType == EquipmentSlotType.Vest && !vestDropPool.Contains(eq))
                vestDropPool.Add(eq);
        }

        EquipmentData[] allEquipment = Resources.FindObjectsOfTypeAll<EquipmentData>();
        foreach (var eq in allEquipment)
        {
            if (eq != null && !eq.isRuntimeInstance && eq.slotType == EquipmentSlotType.Vest && !vestDropPool.Contains(eq))
                vestDropPool.Add(eq);
        }
    }

    private void HandleDeath()
    {
        if (hasDropped) return;
        hasDropped = true;

        DropCoins();
        TryDropGear();

        if (dropPool == null || dropPool.Count == 0)
        {
            LoadDefaultDropPool();
        }

        if (dropPool == null || dropPool.Count == 0) return;

        // Roll drop chance
        if (Random.value <= dropChance)
        {
            DropItem();
        }
    }

    private void TryDropGear()
    {
        if (gearDropChance <= 0f || Random.value > gearDropChance)
            return;

        if (weaponDropPool == null || weaponDropPool.Count == 0)
            LoadDefaultWeaponPool();

        if (vestDropPool == null || vestDropPool.Count == 0)
            LoadDefaultVestPool();

        // Filter out any accidentally assigned Masks or Pistols
        List<EquipmentData> validVests = vestDropPool.FindAll(e => e != null && e.slotType == EquipmentSlotType.Vest);
        List<WeaponData> validWeapons = weaponDropPool.FindAll(w => w != null && !w.name.ToLower().Contains("pistol"));

        if (validVests.Count == 0 && validWeapons.Count == 0)
            return;

        ZoneData activeZone = spawnedZone != null
            ? spawnedZone
            : (DarkzoneManager.Instance != null ? DarkzoneManager.Instance.CurrentZone : null);

        int wave = spawnedWave > 0
            ? spawnedWave
            : (DarkzoneWaveManager.Instance != null ? Mathf.Max(1, DarkzoneWaveManager.Instance.CurrentWave) : 1);

        LootRarity rolledRarity = activeZone != null
            ? activeZone.RollWaveEnemyRarity(wave)
            : LootRarityUtility.RollWaveRarity(wave, 20, 42f, 30f, 17f, 8f, 3f);

        Vector2 randomDir = Random.insideUnitCircle.normalized;
        if (randomDir == Vector2.zero) randomDir = Vector2.up;

        bool chooseArmor = Random.value < armorDropWeight;
        if (chooseArmor && validVests.Count > 0)
        {
            EquipmentData vestTemplate = PickVestForRarity(validVests, rolledRarity);
            if (vestTemplate != null)
            {
                LootPickup.SpawnEquipment(transform.position, vestTemplate.CreateRuntimeInstance(), randomDir, gearPopForce);
                return;
            }
        }

        if (validWeapons.Count > 0)
        {
            WeaponData weaponTemplate = validWeapons[Random.Range(0, validWeapons.Count)];
            if (weaponTemplate != null)
            {
                LootPickup.SpawnWeapon(transform.position, weaponTemplate.CreateRuntimeInstance(rolledRarity), randomDir, gearPopForce);
                return;
            }
        }

        if (validVests.Count > 0)
        {
            EquipmentData fallbackVest = PickVestForRarity(validVests, rolledRarity);
            if (fallbackVest != null)
                LootPickup.SpawnEquipment(transform.position, fallbackVest.CreateRuntimeInstance(), randomDir, gearPopForce);
        }
    }

    private static EquipmentData PickVestForRarity(List<EquipmentData> vests, LootRarity targetRarity)
    {
        List<EquipmentData> exactMatches = vests.FindAll(v => v != null && v.rarity == targetRarity);
        if (exactMatches.Count > 0)
            return exactMatches[Random.Range(0, exactMatches.Count)];

        // Fallback: pick closest rarity vest without exceeding target if possible
        EquipmentData best = null;
        int bestDiff = int.MaxValue;
        for (int i = 0; i < vests.Count; i++)
        {
            EquipmentData candidate = vests[i];
            if (candidate == null) continue;
            int diff = Mathf.Abs((int)candidate.rarity - (int)targetRarity);
            if (diff < bestDiff)
            {
                bestDiff = diff;
                best = candidate;
            }
        }
        return best;
    }

    private void DropCoins()
    {
        if (coinDropChance <= 0f || maxCoins <= 0) return;
        if (Random.value > coinDropChance) return;

        int min = Mathf.Max(0, minCoins);
        int max = Mathf.Max(min, maxCoins);
        int count = Random.Range(min, max + 1);
        if (count <= 0) return;

        float baseAngle = Random.Range(0f, Mathf.PI * 2f);
        float step = (Mathf.PI * 2f) / count;

        for (int i = 0; i < count; i++)
        {
            float angle = baseAngle + i * step + Random.Range(-0.35f, 0.35f);
            Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            float speed = coinPopForce * Random.Range(0.75f, 1.25f);
            CoinPickup.Spawn(transform.position, coinValue, dir * speed);
        }
    }

    private void DropItem()
    {
        ConsumableData chosen = dropPool[Random.Range(0, dropPool.Count)];
        if (chosen == null) return;

        ConsumableData instance = chosen.isStackable ? chosen.GetTemplate() : chosen.CreateRuntimeInstance();

        GameObject pickupObj = new GameObject($"Pickup_{instance.consumableName}");
        pickupObj.transform.position = transform.position;

        ConsumablePickup pickup = pickupObj.AddComponent<ConsumablePickup>();
        pickup.Initialize(instance, 1);

        Vector2 randomDir = Random.insideUnitCircle.normalized;
        if (randomDir == Vector2.zero) randomDir = Vector2.up;
        pickup.Pop(randomDir, popForce);
    }
}
