using UnityEngine;
using System;

public class PlayerHealth : MonoBehaviour, IDamageable
{
    [Header("Stats")]
    [SerializeField] private float maxHealth = 100f;

    [Header("Hit Feedback")]
    [Tooltip("Camera shake intensity when the player takes damage.")]
    [Range(0f, 0.5f)]
    [SerializeField] private float hitShakeIntensity = 0.12f;

    [Tooltip("Duration in seconds of the hit camera shake.")]
    [Range(0.02f, 0.5f)]
    [SerializeField] private float hitShakeDuration = 0.18f;

    [Header("God Mode")]
    [Tooltip("If true, pressing the God Mode key toggles invulnerability.")]
    [SerializeField] private bool enableGodModeHotkey = true;

    [SerializeField] private KeyCode godModeKey = KeyCode.N;

    [Tooltip("When enabled, the player cannot take damage or die.")]
    [SerializeField] private bool godMode;

    [Tooltip("Restore health to maximum when enabling God Mode while alive.")]
    [SerializeField] private bool healOnGodModeEnable = true;

    private float currentHealth;

    public event Action<float, float> OnHealthChanged;
    public event Action<bool> OnGodModeChanged;
    public event Action OnDeath;

    public float CurrentHealth => currentHealth;
    public float MaxHealth => maxHealth;
    public bool IsAlive => currentHealth > 0f;
    public bool IsGodMode => godMode;

    private void Awake()
    {
        currentHealth = maxHealth;
    }

    private void Start()
    {
        OnHealthChanged?.Invoke(currentHealth, maxHealth);
        OnGodModeChanged?.Invoke(godMode);
    }

    private void Update()
    {
        if (enableGodModeHotkey && Input.GetKeyDown(godModeKey))
            ToggleGodMode();
    }

    public void ToggleGodMode() => SetGodMode(!godMode);

    /// <summary>
    /// Enables or disables God Mode (damage immunity) and notifies listeners.
    /// </summary>
    public void SetGodMode(bool enabled)
    {
        if (godMode == enabled) return;

        godMode = enabled;

        if (godMode && healOnGodModeEnable && IsAlive && currentHealth < maxHealth)
        {
            currentHealth = maxHealth;
            OnHealthChanged?.Invoke(currentHealth, maxHealth);
        }

        OnGodModeChanged?.Invoke(godMode);
        Debug.Log($"[PlayerHealth] God Mode {(godMode ? "ENABLED" : "DISABLED")}");
    }

    public void TakeDamage(float damage)
    {
        if (godMode || !IsAlive || damage <= 0f) return;

        EquipmentData equippedVest = PlayerInventory.Instance != null
            ? PlayerInventory.Instance.EquippedVest as EquipmentData
            : null;
        if (equippedVest != null && equippedVest.slotType == EquipmentSlotType.Vest)
        {
            damage *= 1f - equippedVest.DamageReductionFraction;
        }

        if (damage <= 0f) return;

        currentHealth -= damage;
        currentHealth = Mathf.Max(0f, currentHealth);
        OnHealthChanged?.Invoke(currentHealth, maxHealth);

        if (hitShakeIntensity > 0f && hitShakeDuration > 0f)
        {
            float scale = Mathf.Clamp(damage / 20f, 0.75f, 1.5f);
            CameraFollow.Shake(hitShakeIntensity * scale, hitShakeDuration);
        }

        if (currentHealth <= 0f)
            Die();
    }

    public void Heal(float amount)
    {
        if (!IsAlive) return;

        currentHealth += amount;
        currentHealth = Mathf.Min(currentHealth, maxHealth);
        OnHealthChanged?.Invoke(currentHealth, maxHealth);
    }

    /// <summary>
    /// Restores player health back to maximum and triggers the health changed event.
    /// </summary>
    public void ResetHealth()
    {
        currentHealth = maxHealth;
        OnHealthChanged?.Invoke(currentHealth, maxHealth);
    }

    private void Die()
    {
        OnDeath?.Invoke();
        // Player death can be handled here (e.g. respawn, game over screen)
        Debug.Log("Player died!");
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (Application.isPlaying)
            OnGodModeChanged?.Invoke(godMode);
    }
#endif
}

