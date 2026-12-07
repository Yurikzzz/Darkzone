using UnityEngine;

/// <summary>
/// Handles player input for using equipped quick-slot consumables (Keys 3, 4, 5, 6, G, H).
/// Triggers healing on the player or spawns throwable grenades towards the mouse cursor.
/// </summary>
public class PlayerConsumables : MonoBehaviour
{
    [Header("Input Keys")]
    [SerializeField] private KeyCode slot1Key = KeyCode.Alpha3;
    [SerializeField] private KeyCode slot2Key = KeyCode.Alpha4;
    [SerializeField] private KeyCode slot3Key = KeyCode.Alpha5;
    [SerializeField] private KeyCode slot4Key = KeyCode.Alpha6;
    [SerializeField] private KeyCode quickGrenadeKey = KeyCode.G;
    [SerializeField] private KeyCode quickHealKey = KeyCode.H;

    [Header("Cooldown")]
    [Tooltip("Global cooldown between using consumables in seconds.")]
    [SerializeField] private float globalCooldown = 0.5f;

    [Header("VFX")]
    [Tooltip("World-space scale multiplier for the procedural healing VFX.")]
    [SerializeField] private float healVfxScale = 0.7f;

    private PlayerHealth playerHealth;
    private PlayerInventory inventory;
    private SpriteRenderer playerSpriteRenderer;
    private float lastUseTime = -10f;

    public PlayerHealth PlayerHealth => playerHealth != null ? playerHealth : (playerHealth = GetComponent<PlayerHealth>());
    public SpriteRenderer PlayerSpriteRenderer => playerSpriteRenderer != null ? playerSpriteRenderer : (playerSpriteRenderer = GetComponent<SpriteRenderer>());
    public float HealVfxScale => healVfxScale;

    private void Awake()
    {
        playerHealth = GetComponent<PlayerHealth>();
        inventory = GetComponent<PlayerInventory>();
        playerSpriteRenderer = GetComponent<SpriteRenderer>();
    }

    private void Start()
    {
        if (inventory == null)
            inventory = PlayerInventory.Instance;
    }

    private void Update()
    {
        // Don't allow using consumables if inventory is null, a menu is open, or player is dead
        if (playerHealth != null && !playerHealth.IsAlive) return;
        if ((LoadoutUI.Instance != null && LoadoutUI.Instance.IsOpen) ||
            (ShopUI.Instance != null && ShopUI.Instance.IsOpen) ||
            (ZoneSelectorUI.Instance != null && ZoneSelectorUI.Instance.IsOpen))
            return;

        // Check slots 1-4 (indices 0-3)
        if (Input.GetKeyDown(slot1Key) || Input.GetKeyDown(KeyCode.Keypad3))
        {
            UseSlot(0);
        }
        else if (Input.GetKeyDown(slot2Key) || Input.GetKeyDown(KeyCode.Keypad4))
        {
            UseSlot(1);
        }
        else if (Input.GetKeyDown(slot3Key) || Input.GetKeyDown(KeyCode.Keypad5))
        {
            UseSlot(2);
        }
        else if (Input.GetKeyDown(slot4Key) || Input.GetKeyDown(KeyCode.Keypad6))
        {
            UseSlot(3);
        }
        // Quick grenade hotkey (G)
        else if (Input.GetKeyDown(quickGrenadeKey))
        {
            UseFirstOfType(ConsumableType.Grenade);
        }
        // Quick heal hotkey (H)
        else if (Input.GetKeyDown(quickHealKey))
        {
            UseFirstOfType(ConsumableType.Healing);
        }
    }

    /// <summary>
    /// Uses the consumable in the given quick-slot (0-3).
    /// </summary>
    public bool UseSlot(int slotIndex)
    {
        if (inventory == null)
            inventory = GetComponent<PlayerInventory>() ?? PlayerInventory.Instance;

        PlayerActiveInventory activeInv = inventory != null ? inventory.ActiveInventory : PlayerActiveInventory.Instance;
        if (activeInv == null) return false;

        ConsumableStack slot = activeInv.GetQuickSlot(slotIndex);
        if (slot == null || slot.IsEmpty) return false;

        ConsumableData item = slot.item;
        float cd = Mathf.Max(globalCooldown, item.cooldown);
        if (Time.time < lastUseTime + cd) return false;

        // Execute behavior
        bool success = ExecuteConsumableEffect(item);
        if (success)
        {
            lastUseTime = Time.time;
            activeInv.ConsumeQuickSlot(slotIndex, out _);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Finds and uses the first equipped consumable matching the requested type.
    /// </summary>
    public bool UseFirstOfType(ConsumableType type)
    {
        if (inventory == null)
            inventory = GetComponent<PlayerInventory>() ?? PlayerInventory.Instance;

        PlayerActiveInventory activeInv = inventory != null ? inventory.ActiveInventory : PlayerActiveInventory.Instance;
        if (activeInv == null) return false;

        var quickSlots = activeInv.QuickSlots;
        for (int i = 0; i < quickSlots.Count; i++)
        {
            ConsumableStack slot = quickSlots[i];
            if (slot != null && !slot.IsEmpty && slot.item.Type == type)
            {
                return UseSlot(i);
            }
        }

        return false;
    }

    private bool ExecuteConsumableEffect(ConsumableData item)
    {
        return item != null && item.Use(this);
    }
}
