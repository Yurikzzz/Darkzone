using UnityEngine;

/// <summary>
/// Attach to an interaction point (ZoneEnter or ZoneEvac).
/// When the player stands inside the trigger and presses the interact key,
/// they are teleported to the linked destination.
///
/// For ExitZone (evac) teleporters, a countdown timer is displayed above the
/// object that the player must wait through before being teleported out.
/// If the player leaves the trigger during the countdown, it cancels.
/// </summary>
[RequireComponent(typeof(BoxCollider2D))]
public class ZoneTeleporter : MonoBehaviour
{
    public enum TeleporterType
    {
        /// <summary>Teleports the player INTO the Darkzone.</summary>
        EnterZone,
        /// <summary>Teleports the player OUT of the Darkzone (evac).</summary>
        ExitZone
    }

    [System.Serializable]
    public class ZoneDestinationEntry
    {
        [Tooltip("ZoneData asset describing this sector's scaling, loot weights, and lock state.")]
        public ZoneData zoneData;

        [Tooltip("Spawn destination Transform inside this sector.")]
        public Transform destination;
    }

    [Header("Configuration")]
    [SerializeField] private TeleporterType type = TeleporterType.EnterZone;

    [Tooltip("The Transform the player will be moved to on interaction (used by ExitZone or single-zone fallback).")]
    [SerializeField] private Transform destination;

    [Tooltip("Configured zones shown in the Level Selector Menu when interacting with an EnterZone teleporter.")]
    [SerializeField] private System.Collections.Generic.List<ZoneDestinationEntry> zoneEntries = new System.Collections.Generic.List<ZoneDestinationEntry>();

    [Tooltip("Key the player presses to interact.")]
    [SerializeField] private KeyCode interactKey = KeyCode.E;

    [Header("Evac Timer")]
    [Tooltip("Seconds the player must wait at an ExitZone before being teleported out.")]
    [SerializeField] private float evacDuration = 15f;

    [Header("Evac Wave Lock")]
    [Tooltip("Override minimum completed waves required before evac is available (0 = use ZoneData.minEvacWave, default 10).")]
    [Min(0)]
    [SerializeField] private int requiredCompletedWavesOverride = 0;

    private bool playerInRange;
    private bool isTeleporting;
    private EvacTimerUI evacTimer;
    private InteractionPromptUI prompt;
    private ZoneData pendingTargetZone;
    private Transform pendingTargetDestination;
    private DarkzoneWaveManager boundWaveManager;

    // ────────────────────────────────────────────────────────────────────

    private int GetRequiredCompletedWaves()
    {
        if (requiredCompletedWavesOverride > 0)
            return requiredCompletedWavesOverride;

        ZoneData zone = ZoneSectorRoot.ResolveZoneFor(this)
            ?? (DarkzoneManager.Instance != null ? DarkzoneManager.Instance.CurrentZone : null);

        return zone != null ? Mathf.Max(1, zone.minEvacWave) : 10;
    }

    public bool IsEvacUnlocked()
    {
        if (type != TeleporterType.ExitZone)
            return true;

        DarkzoneWaveManager wm = boundWaveManager != null
            ? boundWaveManager
            : (DarkzoneWaveManager.Instance ?? FindFirstObjectByType<DarkzoneWaveManager>(FindObjectsInactive.Include));

        if (wm == null)
            return true;

        return wm.CompletedWaves >= GetRequiredCompletedWaves();
    }

    private void ApplyDefaultPrompt()
    {
        if (prompt == null) return;

        if (type == TeleporterType.EnterZone)
        {
            if (zoneEntries != null && zoneEntries.Count > 0)
                prompt.SetPrompt(interactKey, "SELECT // SECTOR", "DEPLOYMENT");
            else
                prompt.SetPrompt(interactKey, "ENTER // ZONE", "DARKZONE");
        }
        else if (!IsEvacUnlocked())
        {
            int req = GetRequiredCompletedWaves();
            prompt.SetPrompt("!", $"LOCKED // CLEAR WAVE {req:00}", "EVACUATION LOCKED");
        }
        else
            prompt.SetPrompt(interactKey, "EVACUATE // ZONE", "EVACUATION");
    }

    private void Awake()
    {
        // Set up the interaction prompt (auto-shows when player is in range)
        prompt = GetComponent<InteractionPromptUI>();
        if (prompt == null)
            prompt = gameObject.AddComponent<InteractionPromptUI>();

        ApplyDefaultPrompt();

        // Set up the evac timer for ExitZone teleporters
        if (type == TeleporterType.ExitZone)
        {
            evacTimer = GetComponent<EvacTimerUI>();
            if (evacTimer == null)
                evacTimer = gameObject.AddComponent<EvacTimerUI>();

            evacTimer.Duration = evacDuration;
            evacTimer.ActionLabel = "EVACUATING // ZONE";
            evacTimer.OnTimerComplete += OnEvacTimerComplete;
            evacTimer.OnTimerCancelled += OnEvacTimerCancelled;
        }
    }

    private void Start()
    {
        BindWaveManager();
        ApplyDefaultPrompt();
    }

    private void OnDestroy()
    {
        if (evacTimer != null)
        {
            evacTimer.OnTimerComplete -= OnEvacTimerComplete;
            evacTimer.OnTimerCancelled -= OnEvacTimerCancelled;
        }

        UnbindWaveManager();
    }

    private void BindWaveManager()
    {
        if (type != TeleporterType.ExitZone)
            return;

        DarkzoneWaveManager wm = DarkzoneWaveManager.Instance ?? FindFirstObjectByType<DarkzoneWaveManager>(FindObjectsInactive.Include);
        if (wm == null || boundWaveManager == wm)
            return;

        UnbindWaveManager();
        boundWaveManager = wm;
        boundWaveManager.OnWaveCompleted += HandleWaveStateChanged;
        boundWaveManager.OnEvacUnlocked += HandleEvacUnlocked;
        boundWaveManager.OnWavesReset += HandleWavesReset;
    }

    private void UnbindWaveManager()
    {
        if (boundWaveManager != null)
        {
            boundWaveManager.OnWaveCompleted -= HandleWaveStateChanged;
            boundWaveManager.OnEvacUnlocked -= HandleEvacUnlocked;
            boundWaveManager.OnWavesReset -= HandleWavesReset;
            boundWaveManager = null;
        }
    }

    private void HandleWaveStateChanged(int completedWave)
    {
        ApplyDefaultPrompt();
    }

    private void HandleEvacUnlocked()
    {
        ApplyDefaultPrompt();
    }

    private void HandleWavesReset()
    {
        ApplyDefaultPrompt();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other.CompareTag("Player"))
        {
            playerInRange = true;
            BindWaveManager();
            ApplyDefaultPrompt();
        }
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (other.CompareTag("Player"))
        {
            playerInRange = false;

            // Cancel evac if the player walks away
            if (evacTimer != null && evacTimer.IsRunning)
                evacTimer.CancelTimer();

            // Close sector selector if player walks away
            if (ZoneSelectorUI.Instance != null && ZoneSelectorUI.Instance.IsOpen && ZoneSelectorUI.Instance.ActiveTeleporter == this)
                ZoneSelectorUI.Instance.Close();

            if (prompt != null)
            {
                prompt.SetSuppressed(false);
                ApplyDefaultPrompt();
            }
        }
    }

    private void Update()
    {
        if (type == TeleporterType.ExitZone && boundWaveManager == null)
            BindWaveManager();

        bool anyMenuOpen = (LoadoutUI.Instance != null && LoadoutUI.Instance.IsOpen) ||
                           (ShopUI.Instance != null && ShopUI.Instance.IsOpen) ||
                           (ZoneSelectorUI.Instance != null && (ZoneSelectorUI.Instance.IsOpen || ZoneSelectorUI.Instance.WasClosedThisFrame));

        if (prompt != null && (evacTimer == null || !evacTimer.IsRunning))
            prompt.SetSuppressed(anyMenuOpen);

        if (!playerInRange || anyMenuOpen) return;
        if (!Input.GetKeyDown(interactKey)) return;

        // If an evac timer is already counting down, ignore additional presses
        if (evacTimer != null && evacTimer.IsRunning) return;

        if (type == TeleporterType.ExitZone && evacTimer != null)
        {
            if (!IsEvacUnlocked())
            {
                ApplyDefaultPrompt();
                return;
            }

            // Start the countdown and suppress the interaction prompt
            prompt.SetSuppressed(true);
            evacTimer.StartTimer();
        }
        else if (type == TeleporterType.EnterZone && zoneEntries != null && zoneEntries.Count > 0 && ZoneSelectorUI.Instance != null)
        {
            ZoneSelectorUI.Instance.Open(this, zoneEntries);
        }
        else
        {
            pendingTargetZone = null;
            pendingTargetDestination = destination;
            Teleport();
        }
    }

    /// <summary>
    /// Called by ZoneSelectorUI when the player confirms deployment to a selected sector.
    /// </summary>
    public void TeleportToZone(ZoneData zone, Transform targetDestination)
    {
        if (zone != null && !zone.IsUnlocked) return;
        if (targetDestination == null) return;

        pendingTargetZone = zone;
        pendingTargetDestination = targetDestination;
        Teleport();
    }

    // ── Timer callback ─────────────────────────────────────────────────

    private void OnEvacTimerCancelled()
    {
        if (prompt != null)
        {
            prompt.SetSuppressed(false);
            ApplyDefaultPrompt();
        }
    }

    private void OnEvacTimerComplete()
    {
        if (prompt != null)
        {
            prompt.SetSuppressed(false);
            ApplyDefaultPrompt();
        }

        GameObject player = GameObject.FindWithTag("Player");
        PlayerHealth health = player != null ? player.GetComponent<PlayerHealth>() : null;
        if (health != null && !health.IsAlive)
            return;

        // Only teleport if the player is still in range and alive
        if (playerInRange)
        {
            pendingTargetZone = null;
            pendingTargetDestination = destination;
            StartCoroutine(TeleportSequence());
        }
    }

    // ── Teleportation ──────────────────────────────────────────────────

    private void Teleport()
    {
        StartCoroutine(TeleportSequence());
    }

    private System.Collections.IEnumerator TeleportSequence()
    {
        if (isTeleporting) yield break;

        GameObject player = GameObject.FindWithTag("Player");
        Transform targetDest = pendingTargetDestination != null ? pendingTargetDestination : destination;
        if (player == null || targetDest == null) yield break;

        ZoneData targetZone = pendingTargetZone;
        isTeleporting = true;

        // Ensure ScreenFader exists
        if (ScreenFader.Instance == null)
        {
            new GameObject("ScreenFader").AddComponent<ScreenFader>();
        }

        PlayerMovement movement = player.GetComponent<PlayerMovement>();
        if (movement != null)
            movement.CanMove = false; // Block movement

        // Fade in (0.25s), wait (1s) and perform teleport, then fade out (0.25s)
        yield return ScreenFader.Instance.StartCoroutine(
            ScreenFader.Instance.DoFadeSequence(0.25f, 1f, () =>
            {
                if (this == null || player == null || targetDest == null)
                    return;

                // Execute the actual teleport while the screen is black
                player.transform.position = targetDest.position;

                Rigidbody2D rb = player.GetComponent<Rigidbody2D>();
                if (rb != null)
                    rb.linearVelocity = Vector2.zero;

                if (DarkzoneManager.Instance != null)
                {
                    if (type == TeleporterType.EnterZone)
                        DarkzoneManager.Instance.EnterZone(targetZone);
                    else
                        DarkzoneManager.Instance.LeaveZone();
                }

                if (type == TeleporterType.ExitZone)
                {
                    ResetPlayer(player);
                }

                playerInRange = false;
            })
        );

        if (movement != null)
            movement.CanMove = true; // Restore movement

        isTeleporting = false;
    }

    /// <summary>
    /// Resets the player's health, ammunition, and other states back to 100% full upon evacuating.
    /// </summary>
    private void ResetPlayer(GameObject player)
    {
        if (player == null) return;

        // Reset Health back to full
        PlayerHealth health = player.GetComponent<PlayerHealth>();
        if (health != null)
        {
            health.ResetHealth();
        }

        // Refill Ammo back to full magazine and cancel reload
        WeaponController weapon = player.GetComponentInChildren<WeaponController>();
        if (weapon != null)
        {
            weapon.RefillAmmo();
        }

        // Reset movement, dash, and timers
        PlayerMovement movement = player.GetComponent<PlayerMovement>();
        if (movement != null)
        {
            movement.ResetState();
        }

        // Reset hands aiming & visibility
        HandsAiming hands = player.GetComponent<HandsAiming>();
        if (hands != null)
        {
            hands.ResetHands();
        }

        // Reset animation state back to Idle
        PlayerAnimation anim = player.GetComponent<PlayerAnimation>();
        if (anim != null)
        {
            anim.ResetAnimationState();
        }

        // Extract backpack loot & send excess consumables (>5) to Stash
        if (PlayerInventory.Instance != null)
        {
            PlayerInventory.Instance.EvacuateFromZone();
        }

        Debug.Log("[Darkzone] Player evacuated! Health, ammo, and extracted loot updated.");
    }
}
