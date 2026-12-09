using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

public class EnemySpawner : MonoBehaviour
{
    [Serializable]
    public class SpawnEntry
    {
        [Tooltip("The Enemy prefab (or scene Enemy) to spawn.")]
        public GameObject prefab;

        [Tooltip("Relative weight/chance for this enemy to be chosen. Higher values make it more common.")]
        [Min(0f)]
        public float weight = 1f;
    }

    [Header("Enemy Pool")]
    [Tooltip("List of enemy prefabs and their relative spawn weights.")]
    [SerializeField] private List<SpawnEntry> enemyPool = new List<SpawnEntry>();

    [Header("Spawner Settings")]
    [Tooltip("Time in seconds between each spawn while the player is in range.")]
    [SerializeField] private float spawnInterval = 5f;

    [Tooltip("Maximum number of enemies from this spawner alive at the same time (0 = unlimited).")]
    [SerializeField] private int maxActiveEnemies = 5;

    [Header("Range Settings")]
    [Tooltip("Distance from the spawner within which the player activates periodic spawning.")]
    [SerializeField] private float detectionRange = 10f;

    [Tooltip("Radius around the spawner center where enemies can be placed when spawned.")]
    [SerializeField] private float spawnRadius = 1f;

    [Header("Zone Scaling")]
    [Tooltip("Optional zone override. If unassigned, resolves from parent ZoneSectorRoot or DarkzoneManager.Instance.CurrentZone.")]
    [SerializeField] private ZoneData zoneOverride;

    [Header("Wave Integration")]
    [Tooltip("When false (default), DarkzoneWaveManager drives all spawning. Enable only for standalone continuous testing.")]
    [SerializeField] private bool legacyContinuousMode = false;

    [Tooltip("Layer mask checked when picking a clear spawn offset inside spawnRadius.")]
    [SerializeField] private LayerMask spawnObstacleMask = 0;

    private Transform player;
    private float spawnTimer;
    private readonly List<GameObject> activeEnemies = new List<GameObject>();
    private readonly Dictionary<int, GameObject> runtimeTemplates = new Dictionary<int, GameObject>();

    public ZoneData ResolvedZone => ZoneSectorRoot.ResolveZoneFor(this, zoneOverride);
    public bool HasValidEnemyPool => HasValidPoolEntries();

    public bool MatchesZone(ZoneData activeZone)
    {
        return ZoneSectorRoot.MatchesZone(ResolvedZone, activeZone);
    }

    public float DetectionRange
    {
        get => detectionRange;
        set => detectionRange = Mathf.Max(0f, value);
    }

    private void Awake()
    {
        // If the pool was left completely empty, auto-populate with an Enemy from the scene as a fallback
        if (enemyPool.Count == 0)
        {
            Enemy existingEnemy = FindFirstObjectByType<Enemy>();
            if (existingEnemy != null)
            {
                enemyPool.Add(new SpawnEntry
                {
                    prefab = existingEnemy.gameObject,
                    weight = 1f
                });
            }
        }

        // For any entry that references a live scene object instead of a project prefab asset,
        // cache an inactive template copy so killing the scene enemy doesn't break future spawns
        for (int i = 0; i < enemyPool.Count; i++)
        {
            GameObject prefab = enemyPool[i]?.prefab;
            if (prefab != null && prefab.scene.IsValid())
            {
                GameObject template = Instantiate(prefab);
                template.name = prefab.name + "_Template";
                template.SetActive(false);
                runtimeTemplates[i] = template;
            }
        }
    }

    private void Start()
    {
        player = GameObject.FindGameObjectWithTag("Player")?.transform;
        // Allow an immediate first spawn as soon as the player enters range
        spawnTimer = 0f;

        if (DarkzoneManager.Instance != null)
        {
            DarkzoneManager.Instance.OnPlayerLeftZone += ResetSpawner;
        }
    }

    private void OnDestroy()
    {
        if (DarkzoneManager.Instance != null)
        {
            DarkzoneManager.Instance.OnPlayerLeftZone -= ResetSpawner;
        }

        foreach (var kvp in runtimeTemplates)
        {
            if (kvp.Value != null)
                Destroy(kvp.Value);
        }
        runtimeTemplates.Clear();
    }

    /// <summary>
    /// Despawns all active enemies spawned by this spawner and resets the spawn timer.
    /// </summary>
    public void ResetSpawner()
    {
        for (int i = activeEnemies.Count - 1; i >= 0; i--)
        {
            if (activeEnemies[i] != null)
            {
                SafeDestroy(activeEnemies[i]);
            }
        }
        activeEnemies.Clear();
        spawnTimer = 0f;
    }

    private static void SafeDestroy(GameObject go)
    {
        if (go == null) return;
        if (Application.isPlaying)
            Destroy(go);
        else
            DestroyImmediate(go);
    }

    private void Update()
    {
        if (!legacyContinuousMode || DarkzoneWaveManager.Instance != null) return;
        if (player == null || enemyPool.Count == 0) return;

        // Only spawn enemies while the player is inside the Darkzone
        if (DarkzoneManager.Instance != null && !DarkzoneManager.Instance.IsPlayerInZone) return;

        // Tick down cooldown timer
        if (spawnTimer > 0f)
            spawnTimer -= Time.deltaTime;

        float distance = Vector2.Distance(transform.position, player.position);
        if (distance > detectionRange) return;

        // Clean up destroyed enemies from tracking list
        activeEnemies.RemoveAll(e => e == null);

        if (maxActiveEnemies > 0 && activeEnemies.Count >= maxActiveEnemies)
            return;

        if (spawnTimer <= 0f)
        {
            GameObject chosenSource = PickWeightedEnemy(out string baseName);
            if (chosenSource != null)
            {
                SpawnEnemy(chosenSource, baseName, null, 1);
                spawnTimer = spawnInterval;
            }
        }
    }

    private bool HasValidPoolEntries()
    {
        if (enemyPool == null || enemyPool.Count == 0)
            return false;

        for (int i = 0; i < enemyPool.Count; i++)
        {
            SpawnEntry entry = enemyPool[i];
            if (entry != null && entry.weight > 0f && GetEntrySource(i) != null)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Spawns a single wave enemy for the specified active zone and wave number.
    /// </summary>
    public GameObject SpawnWaveEnemy(ZoneData activeZone, int wave)
    {
        if (enemyPool == null || enemyPool.Count == 0)
            return null;

        activeEnemies.RemoveAll(e => e == null);
        GameObject chosenSource = PickWeightedEnemy(out string baseName);
        if (chosenSource == null)
            return null;

        return SpawnEnemy(chosenSource, baseName, activeZone, Mathf.Max(1, wave));
    }

    private GameObject GetEntrySource(int index)
    {
        if (runtimeTemplates.TryGetValue(index, out GameObject template) && template != null)
            return template;

        return enemyPool[index]?.prefab;
    }

    private GameObject PickWeightedEnemy(out string baseName)
    {
        baseName = "Enemy";
        float totalWeight = 0f;

        for (int i = 0; i < enemyPool.Count; i++)
        {
            SpawnEntry entry = enemyPool[i];
            if (entry == null || entry.weight <= 0f || GetEntrySource(i) == null)
                continue;

            totalWeight += entry.weight;
        }

        if (totalWeight <= 0f)
            return null;

        float roll = Random.Range(0f, totalWeight);
        float cumulative = 0f;

        for (int i = 0; i < enemyPool.Count; i++)
        {
            SpawnEntry entry = enemyPool[i];
            GameObject source = GetEntrySource(i);
            if (entry == null || entry.weight <= 0f || source == null)
                continue;

            cumulative += entry.weight;
            if (roll <= cumulative)
            {
                baseName = entry.prefab != null ? entry.prefab.name : "Enemy";
                return source;
            }
        }

        return null;
    }

    private GameObject SpawnEnemy(GameObject source, string baseName, ZoneData activeZone, int wave)
    {
        Vector3 spawnPos = FindClearSpawnPosition();

        GameObject spawned = Instantiate(source, spawnPos, Quaternion.identity);
        spawned.name = baseName;
        spawned.SetActive(true);
        ApplyZoneScaling(spawned, activeZone, wave);
        activeEnemies.Add(spawned);
        return spawned;
    }

    private Vector3 FindClearSpawnPosition()
    {
        Vector3 center = new Vector3(transform.position.x, transform.position.y, 0f);
        if (spawnRadius <= 0.01f)
            return center;

        int attempts = 6;
        for (int i = 0; i < attempts; i++)
        {
            Vector2 offset = Random.insideUnitCircle * spawnRadius;
            Vector3 candidate = new Vector3(center.x + offset.x, center.y + offset.y, 0f);
            if (spawnObstacleMask.value == 0 || Physics2D.OverlapCircle(candidate, 0.35f, spawnObstacleMask) == null)
                return candidate;
        }

        Vector2 fallbackOffset = Random.insideUnitCircle * spawnRadius;
        return new Vector3(center.x + fallbackOffset.x, center.y + fallbackOffset.y, 0f);
    }

    private void ApplyZoneScaling(GameObject enemyObj, ZoneData activeZone, int wave)
    {
        ZoneData zone = activeZone != null
            ? activeZone
            : (ResolvedZone != null
                ? ResolvedZone
                : (DarkzoneManager.Instance != null ? DarkzoneManager.Instance.CurrentZone : null));

        if (enemyObj == null) return;

        EnemyLootDropper dropper = enemyObj.GetComponent<EnemyLootDropper>();
        if (dropper != null)
            dropper.SetWaveContext(wave, zone);

        if (zone == null) return;

        Enemy enemy = enemyObj.GetComponent<Enemy>();
        if (enemy != null)
            enemy.ApplyHealthMultiplier(zone.healthMultiplier);

        EnemyAttack attack = enemyObj.GetComponent<EnemyAttack>();
        if (attack != null)
            attack.ApplyDamageMultiplier(zone.damageMultiplier);

        EnemyMovement movement = enemyObj.GetComponent<EnemyMovement>();
        if (movement != null)
            movement.ApplySpeedMultiplier(zone.speedMultiplier);

        if (dropper != null)
            dropper.ApplyDropScaling(zone.coinValueMultiplier, zone.consumableDropChanceBonus);
    }

    private void OnDrawGizmos()
    {
        // Always show a subtle ring for the detection range so it's easy to size in the Scene view
        Gizmos.color = new Color(1f, 0.6f, 0f, 0.35f);
        Gizmos.DrawWireSphere(transform.position, detectionRange);
    }

    private void OnDrawGizmosSelected()
    {
        // Highlight detection range in bright orange and spawn radius in red when selected
        Gizmos.color = new Color(1f, 0.6f, 0f, 1f);
        Gizmos.DrawWireSphere(transform.position, detectionRange);

        Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.8f);
        Gizmos.DrawWireSphere(transform.position, spawnRadius);
    }
}
