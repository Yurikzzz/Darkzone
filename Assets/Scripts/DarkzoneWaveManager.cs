using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

/// <summary>
/// Central wave coordinator for all Darkzone sectors.
/// Runs a 5-second prep phase on zone entry and between waves, scales zombie counts per wave
/// (while preserving ZoneData base multipliers), caps concurrent alive enemies, and tracks
/// wave completion for wave-locked chests and evac points.
/// </summary>
public class DarkzoneWaveManager : MonoBehaviour
{
    public static DarkzoneWaveManager Instance { get; private set; }

    public enum WavePhase
    {
        Inactive = 0,
        Prep = 1,
        Combat = 2
    }

    private struct EnemyTracker
    {
        public GameObject gameObject;
        public Enemy enemy;
        public Vector2 lastPosition;
        public float stuckTimer;
    }

    [Header("Fallback Wave Settings (Used if ZoneData is null)")]
    [Min(1)]
    [SerializeField] private int defaultStartingEnemies = 6;

    [Min(0)]
    [SerializeField] private int defaultEnemiesPerWave = 3;

    [Min(1)]
    [SerializeField] private int defaultMaxConcurrentAlive = 18;

    [Min(0.5f)]
    [SerializeField] private float defaultPrepDuration = 5f;

    [Min(1)]
    [SerializeField] private int defaultMinEvacWave = 10;

    [Header("Spawning Cadence & Safeguards")]
    [Tooltip("Minimum delay in seconds between spawning individual zombies during a wave.")]
    [Min(0.05f)]
    [SerializeField] private float spawnCadence = 0.65f;

    [Tooltip("Preferred minimum distance from the player when selecting an active spawner.")]
    [Min(0f)]
    [SerializeField] private float minSpawnDistanceFromPlayer = 4f;

    [Tooltip("Preferred maximum distance from the player when selecting an active spawner.")]
    [Min(1f)]
    [SerializeField] private float preferredMaxSpawnDistance = 26f;

    [Tooltip("Seconds an off-screen/distant enemy must make near-zero progress before relocating closer.")]
    [Min(2f)]
    [SerializeField] private float stuckRelocateSeconds = 15f;

    [Tooltip("Only relocate stuck enemies that are at least this far from the player.")]
    [Min(2f)]
    [SerializeField] private float stuckMinDistanceFromPlayer = 14f;

    [Tooltip("Minimum movement distance over each stuck check interval to count as making progress.")]
    [Min(0.05f)]
    [SerializeField] private float stuckMinMoveDistance = 0.5f;

    private readonly List<EnemySpawner> zoneSpawners = new List<EnemySpawner>();
    private readonly List<EnemyTracker> activeWaveEnemies = new List<EnemyTracker>();
    private readonly Dictionary<Enemy, Action> deathHandlers = new Dictionary<Enemy, Action>();

    private ZoneData activeZone;
    private Transform playerTransform;
    private float spawnCooldown;
    private float stuckCheckTimer;

    public WavePhase CurrentPhase { get; private set; } = WavePhase.Inactive;
    public int CurrentWave { get; private set; }
    public int NextWave { get; private set; }
    public int CompletedWaves { get; private set; }
    public int TargetWaveEnemies { get; private set; }
    public int SpawnedInWave { get; private set; }
    public int AliveEnemyCount => activeWaveEnemies.Count;
    public int RemainingWaveEnemies => CurrentPhase == WavePhase.Combat
        ? Mathf.Max(0, (TargetWaveEnemies - SpawnedInWave) + activeWaveEnemies.Count)
        : 0;
    public float PrepTimeRemaining { get; private set; }
    public float PrepDuration { get; private set; }
    public int ActiveMinEvacWave => activeZone != null ? Mathf.Max(1, activeZone.minEvacWave) : defaultMinEvacWave;
    public bool IsEvacUnlocked => DarkzoneManager.Instance != null
        && DarkzoneManager.Instance.IsPlayerInZone
        && CompletedWaves >= ActiveMinEvacWave;

    // ── Events ──────────────────────────────────────────────────────────
    public event Action<int, float> OnPrepPhaseStarted;
    public event Action<int, float, float> OnPrepPhaseTick;
    public event Action<int, int> OnWaveStarted;
    public event Action<int> OnWaveCompleted;
    public event Action<int, int> OnWaveProgressChanged;
    public event Action OnEvacUnlocked;
    public event Action OnWavesReset;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
    }

    private void OnDestroy()
    {
        ClearEnemySubscriptions();
        if (Instance == this)
            Instance = null;
    }

    /// <summary>
    /// Starts a fresh wave run for the given Darkzone sector, beginning with the initial prep phase.
    /// </summary>
    public void StartRun(ZoneData zone)
    {
        ResetWavesInternal(notify: false);

        activeZone = zone;
        CachePlayer();
        RefreshZoneSpawners();

        CurrentWave = 0;
        CompletedWaves = 0;
        BeginPrepPhase(1);
    }

    /// <summary>
    /// Stops wave progression and clears all tracked wave state (called on evac or death).
    /// </summary>
    public void ResetWaves()
    {
        ResetWavesInternal(notify: true);
    }

    private void ResetWavesInternal(bool notify)
    {
        ClearEnemySubscriptions();
        activeWaveEnemies.Clear();
        zoneSpawners.Clear();

        activeZone = null;
        CurrentPhase = WavePhase.Inactive;
        CurrentWave = 0;
        NextWave = 0;
        CompletedWaves = 0;
        TargetWaveEnemies = 0;
        SpawnedInWave = 0;
        PrepTimeRemaining = 0f;
        PrepDuration = 0f;
        spawnCooldown = 0f;
        stuckCheckTimer = 0f;

        if (notify)
            OnWavesReset?.Invoke();
    }

    private void Update()
    {
        if (CurrentPhase == WavePhase.Inactive)
            return;

        if (DarkzoneManager.Instance != null && !DarkzoneManager.Instance.IsPlayerInZone)
        {
            ResetWaves();
            return;
        }

        if (CurrentPhase == WavePhase.Prep)
        {
            UpdatePrepPhase();
        }
        else if (CurrentPhase == WavePhase.Combat)
        {
            UpdateCombatPhase();
        }
    }

    private void BeginPrepPhase(int upcomingWave)
    {
        CurrentPhase = WavePhase.Prep;
        NextWave = Mathf.Max(1, upcomingWave);
        PrepDuration = activeZone != null
            ? Mathf.Max(0.5f, activeZone.waveIntermissionSeconds)
            : defaultPrepDuration;
        PrepTimeRemaining = PrepDuration;

        OnPrepPhaseStarted?.Invoke(NextWave, PrepDuration);
        OnPrepPhaseTick?.Invoke(NextWave, PrepTimeRemaining, PrepDuration);
    }

    private void UpdatePrepPhase()
    {
        PrepTimeRemaining = Mathf.Max(0f, PrepTimeRemaining - Time.deltaTime);
        OnPrepPhaseTick?.Invoke(NextWave, PrepTimeRemaining, PrepDuration);

        if (PrepTimeRemaining <= 0f)
        {
            BeginWave(NextWave);
        }
    }

    private void BeginWave(int waveNumber)
    {
        CurrentPhase = WavePhase.Combat;
        CurrentWave = Mathf.Max(1, waveNumber);
        NextWave = CurrentWave + 1;
        SpawnedInWave = 0;
        TargetWaveEnemies = activeZone != null
            ? activeZone.GetWaveEnemyCount(CurrentWave)
            : Mathf.Max(1, defaultStartingEnemies + (CurrentWave - 1) * defaultEnemiesPerWave);
        spawnCooldown = 0f;
        stuckCheckTimer = 0f;

        if (zoneSpawners.Count == 0)
            RefreshZoneSpawners();

        OnWaveStarted?.Invoke(CurrentWave, TargetWaveEnemies);
        OnWaveProgressChanged?.Invoke(RemainingWaveEnemies, TargetWaveEnemies);
    }

    private void UpdateCombatPhase()
    {
        PruneDeadOrMissingEnemies();

        int maxConcurrent = activeZone != null
            ? Mathf.Max(1, activeZone.maxConcurrentAliveEnemies)
            : defaultMaxConcurrentAlive;

        if (SpawnedInWave < TargetWaveEnemies && activeWaveEnemies.Count < maxConcurrent)
        {
            spawnCooldown -= Time.deltaTime;
            if (spawnCooldown <= 0f)
            {
                if (TrySpawnNextEnemy())
                {
                    spawnCooldown = spawnCadence;
                }
                else
                {
                    // Retry briefly if no spawner could produce an enemy
                    spawnCooldown = 0.25f;
                }
            }
        }

        UpdateStuckRelocation();

        if (SpawnedInWave >= TargetWaveEnemies && activeWaveEnemies.Count == 0)
        {
            CompleteCurrentWave();
        }
    }

    private void CompleteCurrentWave()
    {
        CompletedWaves = CurrentWave;
        bool evacJustUnlocked = CompletedWaves == ActiveMinEvacWave;

        OnWaveCompleted?.Invoke(CompletedWaves);
        if (evacJustUnlocked)
            OnEvacUnlocked?.Invoke();

        BeginPrepPhase(CurrentWave + 1);
    }

    private bool TrySpawnNextEnemy()
    {
        EnemySpawner spawner = PickSpawnerNearPlayer();
        if (spawner == null)
            return false;

        GameObject spawned = spawner.SpawnWaveEnemy(activeZone, CurrentWave);
        if (spawned == null)
            return false;

        SpawnedInWave++;
        TrackEnemy(spawned);
        OnWaveProgressChanged?.Invoke(RemainingWaveEnemies, TargetWaveEnemies);
        return true;
    }

    private void TrackEnemy(GameObject enemyObj)
    {
        if (enemyObj == null) return;

        Enemy enemy = enemyObj.GetComponent<Enemy>();
        EnemyTracker tracker = new EnemyTracker
        {
            gameObject = enemyObj,
            enemy = enemy,
            lastPosition = enemyObj.transform.position,
            stuckTimer = 0f
        };
        activeWaveEnemies.Add(tracker);

        if (enemy != null && !deathHandlers.ContainsKey(enemy))
        {
            Action handler = () => HandleTrackedEnemyDeath(enemy);
            deathHandlers[enemy] = handler;
            enemy.OnDeath += handler;
        }
    }

    private void HandleTrackedEnemyDeath(Enemy deadEnemy)
    {
        if (deadEnemy != null && deathHandlers.TryGetValue(deadEnemy, out Action handler))
        {
            deadEnemy.OnDeath -= handler;
            deathHandlers.Remove(deadEnemy);
        }

        bool removed = false;
        for (int i = activeWaveEnemies.Count - 1; i >= 0; i--)
        {
            if (activeWaveEnemies[i].enemy == deadEnemy || activeWaveEnemies[i].gameObject == null)
            {
                activeWaveEnemies.RemoveAt(i);
                removed = true;
            }
        }

        if (removed && CurrentPhase == WavePhase.Combat)
            OnWaveProgressChanged?.Invoke(RemainingWaveEnemies, TargetWaveEnemies);
    }

    private void PruneDeadOrMissingEnemies()
    {
        bool changed = false;
        for (int i = activeWaveEnemies.Count - 1; i >= 0; i--)
        {
            EnemyTracker tracker = activeWaveEnemies[i];
            if (tracker.gameObject == null || (tracker.enemy != null && !tracker.enemy.IsAlive))
            {
                if (tracker.enemy != null && deathHandlers.TryGetValue(tracker.enemy, out Action handler))
                {
                    tracker.enemy.OnDeath -= handler;
                    deathHandlers.Remove(tracker.enemy);
                }
                activeWaveEnemies.RemoveAt(i);
                changed = true;
            }
        }

        if (changed && CurrentPhase == WavePhase.Combat)
            OnWaveProgressChanged?.Invoke(RemainingWaveEnemies, TargetWaveEnemies);
    }

    private void UpdateStuckRelocation()
    {
        stuckCheckTimer += Time.deltaTime;
        if (stuckCheckTimer < 1f)
            return;

        float dt = stuckCheckTimer;
        stuckCheckTimer = 0f;

        CachePlayer();
        if (playerTransform == null)
            return;

        Vector2 playerPos = playerTransform.position;

        for (int i = 0; i < activeWaveEnemies.Count; i++)
        {
            EnemyTracker tracker = activeWaveEnemies[i];
            if (tracker.gameObject == null) continue;
            if (tracker.enemy != null && !tracker.enemy.IsAlive) continue;

            Vector2 pos = tracker.gameObject.transform.position;
            float distToPlayer = Vector2.Distance(pos, playerPos);

            if (distToPlayer < stuckMinDistanceFromPlayer)
            {
                tracker.lastPosition = pos;
                tracker.stuckTimer = 0f;
                activeWaveEnemies[i] = tracker;
                continue;
            }

            float moved = Vector2.Distance(pos, tracker.lastPosition);
            if (moved < stuckMinMoveDistance)
            {
                tracker.stuckTimer += dt;
                if (tracker.stuckTimer >= stuckRelocateSeconds)
                {
                    EnemySpawner relocateSpawner = PickSpawnerNearPlayer();
                    if (relocateSpawner != null)
                    {
                        Vector3 newPos = relocateSpawner.transform.position;
                        tracker.gameObject.transform.position = newPos;
                        Rigidbody2D rb = tracker.gameObject.GetComponent<Rigidbody2D>();
                        if (rb != null)
                        {
                            rb.position = newPos;
                            rb.linearVelocity = Vector2.zero;
                        }
                        tracker.lastPosition = newPos;
                        tracker.stuckTimer = 0f;
                    }
                }
            }
            else
            {
                tracker.lastPosition = pos;
                tracker.stuckTimer = 0f;
            }

            activeWaveEnemies[i] = tracker;
        }
    }

    private void RefreshZoneSpawners()
    {
        zoneSpawners.Clear();
        EnemySpawner[] allSpawners = FindObjectsByType<EnemySpawner>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

        for (int i = 0; i < allSpawners.Length; i++)
        {
            EnemySpawner spawner = allSpawners[i];
            if (spawner == null || !spawner.isActiveAndEnabled || !spawner.HasValidEnemyPool)
                continue;

            if (activeZone == null || spawner.MatchesZone(activeZone))
                zoneSpawners.Add(spawner);
        }

        // Graceful fallback if no spawners matched (e.g. testing an unconfigured sector)
        if (zoneSpawners.Count == 0)
        {
            for (int i = 0; i < allSpawners.Length; i++)
            {
                EnemySpawner spawner = allSpawners[i];
                if (spawner != null && spawner.isActiveAndEnabled && spawner.HasValidEnemyPool)
                    zoneSpawners.Add(spawner);
            }
        }
    }

    private EnemySpawner PickSpawnerNearPlayer()
    {
        if (zoneSpawners.Count == 0)
            RefreshZoneSpawners();

        if (zoneSpawners.Count == 0)
            return null;

        CachePlayer();
        if (playerTransform == null)
            return zoneSpawners[Random.Range(0, zoneSpawners.Count)];

        Vector2 playerPos = playerTransform.position;
        List<EnemySpawner> ideal = new List<EnemySpawner>();
        List<EnemySpawner> safeDistance = new List<EnemySpawner>();

        for (int i = 0; i < zoneSpawners.Count; i++)
        {
            EnemySpawner s = zoneSpawners[i];
            if (s == null || !s.isActiveAndEnabled || !s.HasValidEnemyPool)
                continue;

            float dist = Vector2.Distance(s.transform.position, playerPos);
            if (dist >= minSpawnDistanceFromPlayer)
            {
                safeDistance.Add(s);
                if (dist <= preferredMaxSpawnDistance)
                    ideal.Add(s);
            }
        }

        if (ideal.Count > 0)
            return ideal[Random.Range(0, ideal.Count)];

        if (safeDistance.Count > 0)
        {
            // Pick among the closest safe spawners so enemies arrive promptly
            safeDistance.Sort((a, b) =>
                Vector2.Distance(a.transform.position, playerPos)
                    .CompareTo(Vector2.Distance(b.transform.position, playerPos)));
            int poolCount = Mathf.Min(3, safeDistance.Count);
            return safeDistance[Random.Range(0, poolCount)];
        }

        return zoneSpawners[Random.Range(0, zoneSpawners.Count)];
    }

    private void CachePlayer()
    {
        if (playerTransform == null)
        {
            GameObject playerObj = GameObject.FindWithTag("Player");
            if (playerObj != null)
                playerTransform = playerObj.transform;
        }
    }

    private void ClearEnemySubscriptions()
    {
        foreach (var kvp in deathHandlers)
        {
            if (kvp.Key != null)
                kvp.Key.OnDeath -= kvp.Value;
        }
        deathHandlers.Clear();
    }
}
