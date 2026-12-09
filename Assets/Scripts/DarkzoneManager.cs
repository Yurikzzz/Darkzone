using System;
using UnityEngine;

/// <summary>
/// Central manager for Darkzone state. Tracks whether the player is currently
/// inside the zone and raises events that other systems can subscribe to
/// (e.g. enemy spawners, loot generation, ambient changes).
/// </summary>
public class DarkzoneManager : MonoBehaviour
{
    public static DarkzoneManager Instance { get; private set; }

    [Header("References")]
    [Tooltip("The root DARKZONE GameObject that contains all zone content.")]
    [SerializeField] private GameObject darkzoneRoot;

    [Tooltip("Fallback ZoneData used if EnterZone is called without an explicit zone.")]
    [SerializeField] private ZoneData defaultZone;

    /// <summary>True while the player is inside the Darkzone.</summary>
    public bool IsPlayerInZone { get; private set; }

    /// <summary>The currently active ZoneData while inside a Darkzone, or null in the safezone.</summary>
    public ZoneData CurrentZone { get; private set; }

    /// <summary>Number of completed Darkzone runs (evacuations or deaths) in this session.</summary>
    public int CompletedRuns => completedRuns;

    /// <summary>Wave manager coordinating active Darkzone waves.</summary>
    public DarkzoneWaveManager WaveManager => waveManager != null
        ? waveManager
        : (DarkzoneWaveManager.Instance ?? GetComponent<DarkzoneWaveManager>() ?? FindFirstObjectByType<DarkzoneWaveManager>(FindObjectsInactive.Include));

    private DarkzoneWaveManager waveManager;
    private int completedRuns;

    // ── Events ──────────────────────────────────────────────────────────
    // Subscribe to these from spawners, loot managers, UI, audio, etc.

    /// <summary>Fired when the player enters the Darkzone.</summary>
    public event Action OnPlayerEnteredZone;

    /// <summary>Fired when the player leaves the Darkzone (evac or death).</summary>
    public event Action OnPlayerLeftZone;

    /// <summary>Fired when the active zone changes (passes the active ZoneData, or null on leave).</summary>
    public event Action<ZoneData> OnZoneChanged;

    /// <summary>Fired when a Darkzone run ends (passes total completed runs).</summary>
    public event Action<int> OnRunCompleted;

    // ────────────────────────────────────────────────────────────────────

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        ResolveWaveManager();
    }

    private DarkzoneWaveManager ResolveWaveManager()
    {
        if (waveManager == null)
            waveManager = DarkzoneWaveManager.Instance ?? GetComponent<DarkzoneWaveManager>() ?? FindFirstObjectByType<DarkzoneWaveManager>(FindObjectsInactive.Include);

        if (waveManager == null && Application.isPlaying)
            waveManager = gameObject.AddComponent<DarkzoneWaveManager>();

        return waveManager;
    }

    /// <summary>
    /// Called by ZoneTeleporter when the player uses the zone entrance.
    /// </summary>
    public void EnterZone(ZoneData zone = null)
    {
        if (IsPlayerInZone) return;

        CurrentZone = zone != null ? zone : defaultZone;
        IsPlayerInZone = true;
        OnZoneChanged?.Invoke(CurrentZone);
        OnPlayerEnteredZone?.Invoke();
        ResolveWaveManager().StartRun(CurrentZone);
    }

    /// <summary>
    /// Called when the player leaves the Darkzone (evacuation, death respawn, or teleporter).
    /// Resets the zone back to its initial state.
    /// </summary>
    public void LeaveZone()
    {
        ResetZone();
    }

    /// <summary>
    /// Cancels all in-progress timed actions, chest openings, and loot drop sequences in the zone (e.g. on player death).
    /// </summary>
    public void CancelAllZoneActions()
    {
        EvacTimerUI[] timers = FindObjectsByType<EvacTimerUI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var timer in timers)
        {
            if (timer != null && timer.IsRunning)
                timer.CancelTimer();
        }

        LootChest[] chests = FindObjectsByType<LootChest>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var chest in chests)
        {
            if (chest != null)
                chest.AbortActiveSequence();
        }
    }

    /// <summary>
    /// Resets the entire Darkzone back to its pristine state:
    /// despawns all active enemies, resets all enemy spawners, and clears leftover projectiles.
    /// </summary>
    public void ResetZone()
    {
        bool wasInZone = IsPlayerInZone;
        IsPlayerInZone = false;
        CurrentZone = null;

        // 0. Reset active wave state before despawning spawners/enemies
        ResolveWaveManager().ResetWaves();

        // 1. Reset all EnemySpawners in the scene
        EnemySpawner[] spawners = FindObjectsByType<EnemySpawner>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var spawner in spawners)
        {
            if (spawner != null)
                spawner.ResetSpawner();
        }

        // 2. Destroy any remaining Enemy objects in the scene
        Enemy[] remainingEnemies = FindObjectsByType<Enemy>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var enemy in remainingEnemies)
        {
            if (enemy != null && enemy.gameObject.scene.IsValid())
            {
                SafeDestroy(enemy.gameObject);
            }
        }

        // 3. Clean up any active bullets/trails in the zone
        Bullet[] bullets = FindObjectsByType<Bullet>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var bullet in bullets)
        {
            if (bullet != null)
                SafeDestroy(bullet.gameObject);
        }

        // 4. Clean up any leftover attack indicator objects
        GameObject[] allObjects = FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var go in allObjects)
        {
            if (go != null && go.name.StartsWith("AttackIndicator"))
            {
                SafeDestroy(go);
            }
        }

        // 5. Clean up any dropped consumable and coin pickups on the ground
        ConsumablePickup[] pickups = FindObjectsByType<ConsumablePickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var pickup in pickups)
        {
            if (pickup != null && pickup.gameObject.scene.IsValid())
            {
                SafeDestroy(pickup.gameObject);
            }
        }

        CoinPickup[] coins = FindObjectsByType<CoinPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var coin in coins)
        {
            if (coin != null && coin.gameObject.scene.IsValid())
            {
                SafeDestroy(coin.gameObject);
            }
        }

        LootPickup[] gearPickups = FindObjectsByType<LootPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var gear in gearPickups)
        {
            if (gear != null && gear.gameObject.scene.IsValid())
            {
                SafeDestroy(gear.gameObject);
            }
        }

        // 6. Reset all LootChests in the zone
        LootChest[] chests = FindObjectsByType<LootChest>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var chest in chests)
        {
            if (chest != null)
                chest.ResetChest();
        }

        OnZoneChanged?.Invoke(null);
        OnPlayerLeftZone?.Invoke();
        if (wasInZone)
        {
            completedRuns++;
            OnRunCompleted?.Invoke(completedRuns);
        }
        Debug.Log("[DarkzoneManager] Zone reset complete! All enemies despawned, spawners reset, and chests closed.");
    }

    private static void SafeDestroy(GameObject go)
    {
        if (go == null) return;
        if (Application.isPlaying)
            Destroy(go);
        else
            DestroyImmediate(go);
    }
}
