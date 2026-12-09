using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
using Random = UnityEngine.Random;

/// <summary>
/// Placed on chests and crates in the Darkzone.
/// Requires the player to stand in range for a 3-second opening timer.
/// On opening, pops up the dropped weapon with a rarity-colored glow,
/// hovers for ~1 second, and flies smoothly into the player's inventory.
/// </summary>
[RequireComponent(typeof(BoxCollider2D))]
public class LootChest : MonoBehaviour
{
    [Header("Opening Configuration")]
    [Tooltip("Time in seconds the player must stay in range to open the chest.")]
    [SerializeField] private float openDuration = 3f;

    [Tooltip("Key pressed to initiate opening.")]
    [SerializeField] private KeyCode interactKey = KeyCode.E;

    [Tooltip("Default prompt text shown when chest is unopened.")]
    [SerializeField] private string promptText = "[E] Open Chest";

    [Tooltip("Text shown while chest is opening.")]
    [SerializeField] private string openingText = "Opening...";

    [Tooltip("Vertical offset of the opening timer ring.")]
    [SerializeField] private Vector2 timerOffset = new Vector2(0f, 1.2f);

    [Header("Rarity Settings")]
    [Tooltip("Fixed rarity tier (if randomizeRarity is false).")]
    [SerializeField] private LootRarity defaultRarity = LootRarity.Epic;

    [Tooltip("Whether to randomly select rarity from loot pool.")]
    [SerializeField] private bool randomizeRarity = true;

    [Tooltip("Optional zone override for rarity weights. Defaults to DarkzoneManager.Instance.CurrentZone.")]
    [SerializeField] private ZoneData zoneOverride;

    [Header("Loot Pool")]
    [Tooltip("Weapons that can drop from this chest. Excludes pistol by default.")]
    [SerializeField] private List<WeaponData> availableLoot = new List<WeaponData>();

    [Header("Equipment Loot Pool")]
    [Tooltip("Whether this chest also rolls for a Vest or Mask alongside the weapon.")]
    [SerializeField] private bool dropEquipment = true;

    [Tooltip("Vests and Masks that can drop from this chest.")]
    [SerializeField] private List<EquipmentData> availableEquipment = new List<EquipmentData>();

    [Range(0f, 1f)]
    [Tooltip("Chance that a Vest or Mask drops alongside the weapon when the chest opens.")]
    [SerializeField] private float equipmentDropChance = 0.45f;

    [Header("Consumables Loot Pool")]
    [Tooltip("Whether this chest also drops a consumable alongside the weapon.")]
    [SerializeField] private bool dropConsumables = true;

    [Tooltip("Consumables that can drop from this chest alongside weapons.")]
    [SerializeField] private List<ConsumableData> availableConsumables = new List<ConsumableData>();

    [Range(0f, 1f)]
    [Tooltip("Chance that a consumable drops when the chest opens (1.0 = 100%).")]
    [SerializeField] private float consumableDropChance = 1.0f;

    [Header("Popup & Fly Animation")]
    [Tooltip("Height the loot icon pops up above the chest.")]
    [SerializeField] private float popUpHeight = 0.85f;

    [Tooltip("Horizontal spacing between weapon and consumable popups when both drop together.")]
    [SerializeField] private float dualDropHorizontalSpacing = 2.0f;

    [Tooltip("Scale applied to the dropped weapon icon.")]
    [SerializeField] private float weaponIconScale = 1.15f;

    [Tooltip("Scale applied to the dropped equipment icon.")]
    [SerializeField] private float equipmentIconScale = 1.0f;

    [Tooltip("Scale applied to the dropped consumable icon.")]
    [SerializeField] private float consumableIconScale = 0.9f;

    [Tooltip("Scale multiplier applied to the silhouette rarity border around weapon/equipment drops.")]
    [SerializeField] private float rarityBorderScale = 1.02f;

    [Tooltip("Thickness in sprite pixels for the silhouette border outline.")]
    [Min(1)]
    [SerializeField] private int rarityBorderOutlinePixels = 2;

    [Tooltip("Time in seconds the icon stays hovering above the chest before flying to the player.")]
    [SerializeField] private float hoverDuration = 1.0f;

    [Tooltip("Flight travel duration from chest to player.")]
    [SerializeField] private float flyDuration = 0.45f;

    [Tooltip("Color tint applied to the chest when opened.")]
    [SerializeField] private Color openedChestColor = new Color(0.55f, 0.55f, 0.55f, 1f);

    [Header("Wave Lock")]
    [Tooltip("Minimum wave number required before this chest can be opened (1 = available from Wave 1).")]
    [Min(1)]
    [SerializeField] private int requiredWave = 1;

    [Tooltip("Color tint applied to the chest while locked by wave requirement.")]
    [SerializeField] private Color lockedChestColor = new Color(0.45f, 0.48f, 0.55f, 1f);

    private bool playerInRange;
    private bool isOpening;
    private bool isOpened;
    private Transform playerTransform;
    private PlayerHealth playerHealth;
    private InteractionPromptUI promptUI;
    private EvacTimerUI openTimer;
    private SpriteRenderer chestRenderer;
    private Color originalChestColor = Color.white;
    private GameObject activePopupObj;
    private GameObject activeEquipmentPopupObj;
    private GameObject activeConsumablePopupObj;
    private Coroutine lootDropCoroutine;
    private DarkzoneWaveManager boundWaveManager;
    private static Sprite radialGlowSprite;
    private static readonly Dictionary<Sprite, Sprite> silhouetteBorderCache = new Dictionary<Sprite, Sprite>();

    public bool IsOpened => isOpened;
    public bool IsOpening => isOpening;

    public int RequiredWave
    {
        get => requiredWave;
        set
        {
            requiredWave = Mathf.Max(1, value);
            RefreshLockVisualsAndPrompt();
        }
    }

    public bool IsWaveUnlocked
    {
        get
        {
            if (requiredWave <= 1)
                return true;

            DarkzoneWaveManager wm = ResolveWaveManager();
            if (wm == null)
                return true;

            return wm.CurrentWave >= requiredWave;
        }
    }

    private void Awake()
    {
        // Guard against duplicate LootChest components on the same GameObject
        LootChest[] chests = GetComponents<LootChest>();
        if (chests.Length > 1 && chests[0] != this)
        {
            enabled = false;
            Destroy(this);
            return;
        }

        chestRenderer = GetComponent<SpriteRenderer>();
        if (chestRenderer != null)
        {
            originalChestColor = chestRenderer.color;
        }

        // Configure trigger collider
        BoxCollider2D col = GetComponent<BoxCollider2D>();
        if (col != null)
        {
            col.isTrigger = true;
            if (col.size == Vector2.one)
            {
                col.size = new Vector2(2f, 2f);
            }
        }

        // Setup interaction prompt
        promptUI = GetComponent<InteractionPromptUI>();
        if (promptUI == null)
        {
            promptUI = gameObject.AddComponent<InteractionPromptUI>();
        }
        promptUI.PromptText = promptText;
        promptUI.SetPrompt(interactKey, "OPEN // CONTAINER", "CHEST");

        // Setup 3-second opening timer
        openTimer = GetComponent<EvacTimerUI>();
        if (openTimer == null)
        {
            openTimer = gameObject.AddComponent<EvacTimerUI>();
        }
        openTimer.Duration = openDuration;
        openTimer.Offset = timerOffset;
        openTimer.ActionLabel = "OPENING // CHEST";
        openTimer.OnTimerComplete += HandleOpenTimerComplete;
        openTimer.OnTimerCancelled += HandleOpenTimerCancelled;

        // Auto-populate available loot pool if empty (excluding Pistol)
        if (availableLoot == null || availableLoot.Count == 0)
        {
            LoadDefaultLootPool();
        }

        // Auto-populate available equipment pool if empty
        if (availableEquipment == null || availableEquipment.Count == 0)
        {
            LoadDefaultEquipmentPool();
        }

        // Auto-populate available consumables pool if empty
        if (availableConsumables == null || availableConsumables.Count == 0)
        {
            LoadDefaultConsumablesPool();
        }
    }

    private void Start()
    {
        GameObject playerObj = GameObject.FindWithTag("Player");
        if (playerObj != null)
        {
            playerTransform = playerObj.transform;
        }

        if (DarkzoneManager.Instance != null)
        {
            DarkzoneManager.Instance.OnPlayerLeftZone += ResetChest;
        }

        BindWaveManager();
        RefreshLockVisualsAndPrompt();
    }

    private void OnDestroy()
    {
        if (openTimer != null)
        {
            openTimer.OnTimerComplete -= HandleOpenTimerComplete;
            openTimer.OnTimerCancelled -= HandleOpenTimerCancelled;
        }

        if (DarkzoneManager.Instance != null)
        {
            DarkzoneManager.Instance.OnPlayerLeftZone -= ResetChest;
        }

        UnbindWaveManager();

        if (activePopupObj != null)
        {
            Destroy(activePopupObj);
        }

        if (activeEquipmentPopupObj != null)
        {
            Destroy(activeEquipmentPopupObj);
        }

        if (activeConsumablePopupObj != null)
        {
            Destroy(activeConsumablePopupObj);
        }
    }

    private void LoadDefaultLootPool()
    {
        availableLoot = new List<WeaponData>();
        WeaponData[] allWeapons = Resources.FindObjectsOfTypeAll<WeaponData>();
        foreach (var w in allWeapons)
        {
            if (w != null && !w.isRuntimeInstance && !w.name.ToLower().Contains("pistol") && !availableLoot.Contains(w))
            {
                availableLoot.Add(w);
            }
        }
    }

    private void LoadDefaultConsumablesPool()
    {
        availableConsumables = new List<ConsumableData>();
        ConsumableData[] allConsumables = Resources.FindObjectsOfTypeAll<ConsumableData>();
        foreach (var c in allConsumables)
        {
            if (c != null && !c.isRuntimeInstance && !availableConsumables.Contains(c))
            {
                availableConsumables.Add(c);
            }
        }
    }

    private void LoadDefaultEquipmentPool()
    {
        availableEquipment = new List<EquipmentData>();

        EquipmentData[] resourceEquipment = Resources.LoadAll<EquipmentData>("Equipment");
        foreach (var eq in resourceEquipment)
        {
            if (eq != null && !eq.isRuntimeInstance && !availableEquipment.Contains(eq))
                availableEquipment.Add(eq);
        }

        EquipmentData[] allEquipment = Resources.FindObjectsOfTypeAll<EquipmentData>();
        foreach (var eq in allEquipment)
        {
            if (eq != null && !eq.isRuntimeInstance && !availableEquipment.Contains(eq))
                availableEquipment.Add(eq);
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other.CompareTag("Player"))
        {
            playerInRange = true;
            playerTransform = other.transform;

            if (!isOpened && !isOpening)
            {
                RefreshLockVisualsAndPrompt();
            }
        }
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (other.CompareTag("Player"))
        {
            playerInRange = false;

            // Cancel opening if player walks out of range
            if (isOpening)
            {
                CancelOpening();
            }
        }
    }

    private bool IsPlayerAlive()
    {
        if (playerHealth == null && playerTransform != null)
            playerHealth = playerTransform.GetComponent<PlayerHealth>();
        if (playerHealth == null)
        {
            GameObject playerObj = GameObject.FindWithTag("Player");
            if (playerObj != null)
                playerHealth = playerObj.GetComponent<PlayerHealth>();
        }
        return playerHealth == null || playerHealth.IsAlive;
    }

    private void Update()
    {
        if (boundWaveManager == null)
            BindWaveManager();

        if (!playerInRange || isOpened) return;

        if (!IsWaveUnlocked)
        {
            if (isOpening)
                CancelOpening();
            return;
        }

        if (!IsPlayerAlive())
        {
            if (isOpening)
                CancelOpening();
            return;
        }

        if (Input.GetKeyDown(interactKey))
        {
            if (!isOpening)
            {
                StartOpening();
            }
        }
    }

    private void StartOpening()
    {
        if (isOpening || isOpened || !IsWaveUnlocked) return;
        isOpening = true;

        if (promptUI == null)
            promptUI = GetComponent<InteractionPromptUI>();

        if (promptUI != null)
        {
            promptUI.SetSuppressed(true);
        }

        if (openTimer != null)
        {
            openTimer.StartTimer();
        }
    }

    private void CancelOpening()
    {
        isOpening = false;
        if (openTimer == null)
            openTimer = GetComponent<EvacTimerUI>();

        if (openTimer != null && openTimer.IsRunning)
        {
            openTimer.CancelTimer();
        }

        if (!isOpened)
        {
            RefreshLockVisualsAndPrompt();
            if (promptUI != null)
                promptUI.SetSuppressed(false);
        }
    }

    private void HandleOpenTimerCancelled()
    {
        CancelOpening();
    }

    private void HandleOpenTimerComplete()
    {
        if (!playerInRange || isOpened || !IsWaveUnlocked || !IsPlayerAlive())
        {
            CancelOpening();
            return;
        }

        OpenChest();
    }

    /// <summary>
    /// Opens the chest, selects a random weapon, and triggers the animated loot drop sequence.
    /// Also rolls for a consumable drop alongside the weapon.
    /// </summary>
    public void OpenChest()
    {
        if (isOpened) return;
        isOpening = false;
        isOpened = true;

        if (promptUI != null)
        {
            promptUI.SetSuppressed(true);
            promptUI.PromptText = "";
        }

        if (openTimer != null && openTimer.IsRunning)
        {
            openTimer.CancelTimer();
        }

        if (chestRenderer != null)
        {
            chestRenderer.color = openedChestColor;
        }

        LootRarity rarity = DetermineRarity();
        WeaponData loot = SelectRandomLoot(rarity);
        EquipmentData equipmentLoot = SelectRandomEquipment(rarity);
        ConsumableData consumableLoot = SelectRandomConsumable();

        if (lootDropCoroutine != null)
            StopCoroutine(lootDropCoroutine);
        lootDropCoroutine = StartCoroutine(AnimateLootDrop(loot, rarity, equipmentLoot, consumableLoot));
    }

    private EquipmentData SelectRandomEquipment(LootRarity rarity)
    {
        ZoneData activeZone = ResolveZoneData();
        float effectiveDropChance = (activeZone != null && activeZone.chestEquipmentDropChanceOverride >= 0f)
            ? activeZone.chestEquipmentDropChanceOverride
            : equipmentDropChance;

        if (!dropEquipment || Random.value > effectiveDropChance)
            return null;

        if (availableEquipment == null || availableEquipment.Count == 0)
            LoadDefaultEquipmentPool();

        if (availableEquipment == null || availableEquipment.Count == 0)
            return null;

        List<EquipmentData> matchingTier = availableEquipment.FindAll(e => e != null && e.rarity == rarity);
        List<EquipmentData> pool = matchingTier.Count > 0
            ? matchingTier
            : availableEquipment.FindAll(e => e != null);

        if (pool.Count == 0)
            return null;

        EquipmentData template = pool[Random.Range(0, pool.Count)];
        return template != null ? template.CreateRuntimeInstance() : null;
    }

    private ConsumableData SelectRandomConsumable()
    {
        ZoneData activeZone = ResolveZoneData();
        float effectiveDropChance = (activeZone != null && activeZone.chestConsumableDropChanceOverride >= 0f)
            ? activeZone.chestConsumableDropChanceOverride
            : consumableDropChance;

        if (!dropConsumables || Random.value > effectiveDropChance)
            return null;

        if (availableConsumables == null || availableConsumables.Count == 0)
        {
            LoadDefaultConsumablesPool();
        }

        if (availableConsumables != null && availableConsumables.Count > 0)
        {
            ConsumableData template = availableConsumables[Random.Range(0, availableConsumables.Count)];
            if (template == null) return null;
            return template.isStackable ? template.GetTemplate() : template.CreateRuntimeInstance();
        }

        return null;
    }

    private WeaponData SelectRandomLoot(LootRarity rarity)
    {
        // Filter out pistol just in case
        List<WeaponData> validLoot = availableLoot.FindAll(w => w != null && !w.name.ToLower().Contains("pistol"));

        if (validLoot.Count == 0)
        {
            LoadDefaultLootPool();
            validLoot = availableLoot.FindAll(w => w != null && !w.name.ToLower().Contains("pistol"));
        }

        if (validLoot.Count > 0)
        {
            int index = Random.Range(0, validLoot.Count);
            WeaponData template = validLoot[index];
            return template != null ? template.CreateRuntimeInstance(rarity) : null;
        }

        return null;
    }

    private ZoneData ResolveZoneData()
    {
        ZoneData sectorZone = ZoneSectorRoot.ResolveZoneFor(this, zoneOverride);
        if (sectorZone != null)
            return sectorZone;

        return DarkzoneManager.Instance != null ? DarkzoneManager.Instance.CurrentZone : null;
    }

    private DarkzoneWaveManager ResolveWaveManager()
    {
        if (boundWaveManager == null)
            boundWaveManager = DarkzoneWaveManager.Instance ?? FindFirstObjectByType<DarkzoneWaveManager>(FindObjectsInactive.Include);
        return boundWaveManager;
    }

    private void BindWaveManager()
    {
        DarkzoneWaveManager wm = DarkzoneWaveManager.Instance ?? FindFirstObjectByType<DarkzoneWaveManager>(FindObjectsInactive.Include);
        if (wm == null || boundWaveManager == wm)
            return;

        UnbindWaveManager();
        boundWaveManager = wm;
        boundWaveManager.OnWaveStarted += HandleWaveStarted;
        boundWaveManager.OnWavesReset += HandleWavesReset;
    }

    private void UnbindWaveManager()
    {
        if (boundWaveManager != null)
        {
            boundWaveManager.OnWaveStarted -= HandleWaveStarted;
            boundWaveManager.OnWavesReset -= HandleWavesReset;
            boundWaveManager = null;
        }
    }

    private void HandleWaveStarted(int waveNumber, int totalEnemies)
    {
        if (!isOpened)
            RefreshLockVisualsAndPrompt();
    }

    private void HandleWavesReset()
    {
        if (!isOpened)
            RefreshLockVisualsAndPrompt();
    }

    private void RefreshLockVisualsAndPrompt()
    {
        if (isOpened)
            return;

        bool unlocked = IsWaveUnlocked;

        if (chestRenderer == null)
            chestRenderer = GetComponent<SpriteRenderer>();

        if (chestRenderer != null)
            chestRenderer.color = unlocked ? originalChestColor : lockedChestColor;

        if (promptUI == null)
            promptUI = GetComponent<InteractionPromptUI>();

        if (promptUI != null)
        {
            if (unlocked)
            {
                promptUI.PromptText = promptText;
                promptUI.SetPrompt(interactKey, "OPEN // CONTAINER", "CHEST");
            }
            else
            {
                promptUI.SetPrompt("!", $"LOCKED // WAVE {requiredWave:00}", $"REACH WAVE {requiredWave:00}");
            }
        }
    }

    private LootRarity DetermineRarity()
    {
        if (!randomizeRarity)
            return defaultRarity;

        ZoneData activeZone = ResolveZoneData();
        if (activeZone != null)
            return activeZone.RollChestRarity();

        return LootRarityUtility.RollChestRarity();
    }

    /// <summary>
    /// Color associated with each rarity tier.
    /// Common -> Silver/Grey, Uncommon -> Green, Epic -> Purple, Legendary -> Gold, Exotic -> Red.
    /// </summary>
    public static Color GetRarityColor(LootRarity rarity)
    {
        return LootRarityUtility.GetColor(rarity);
    }

    private IEnumerator AnimateLootDrop(WeaponData weapon, LootRarity rarity, EquipmentData equipment, ConsumableData consumable)
    {
        Color rarityColor = GetRarityColor(rarity);

        if (activePopupObj != null) Destroy(activePopupObj);
        if (activeEquipmentPopupObj != null) Destroy(activeEquipmentPopupObj);
        if (activeConsumablePopupObj != null) Destroy(activeConsumablePopupObj);

        Vector3 startPos = transform.position;
        Vector3 weaponPeakPos = startPos + Vector3.up * popUpHeight;
        Vector3 equipmentPeakPos = startPos + Vector3.up * popUpHeight;
        Vector3 consumablePeakPos = startPos + Vector3.up * (popUpHeight * 0.95f);

        int dropCount = (weapon != null ? 1 : 0) + (equipment != null ? 1 : 0) + (consumable != null ? 1 : 0);
        if (dropCount == 2)
        {
            float halfSpacing = dualDropHorizontalSpacing * 0.5f;
            if (weapon != null && equipment != null)
            {
                weaponPeakPos += Vector3.left * halfSpacing;
                equipmentPeakPos += Vector3.right * halfSpacing;
            }
            else if (weapon != null && consumable != null)
            {
                weaponPeakPos += Vector3.left * halfSpacing;
                consumablePeakPos += Vector3.right * halfSpacing;
            }
            else if (equipment != null && consumable != null)
            {
                equipmentPeakPos += Vector3.left * halfSpacing;
                consumablePeakPos += Vector3.right * halfSpacing;
            }
        }
        else if (dropCount == 3)
        {
            float spread = dualDropHorizontalSpacing * 0.85f;
            weaponPeakPos += Vector3.left * spread;
            // equipment stays centered
            consumablePeakPos += Vector3.right * spread;
        }

        SpriteRenderer weaponGlowRenderer = null;

        // 1. Setup Weapon Popup (if present)
        if (weapon != null)
        {
            activePopupObj = new GameObject($"LootPopup_{weapon.weaponName}");
            activePopupObj.transform.position = startPos;

            // Simulated Glow Aura
            GameObject glowObj = new GameObject("RarityGlow");
            glowObj.transform.SetParent(activePopupObj.transform, false);
            glowObj.transform.localScale = new Vector3(1.9f, 1.9f, 1f);
            weaponGlowRenderer = glowObj.AddComponent<SpriteRenderer>();
            if (radialGlowSprite == null) radialGlowSprite = CreateRadialGlowSprite();
            weaponGlowRenderer.sprite = radialGlowSprite;
            weaponGlowRenderer.color = new Color(rarityColor.r, rarityColor.g, rarityColor.b, 0.85f);
            weaponGlowRenderer.sortingOrder = 30;

            // Rarity-Colored Silhouette Border directly behind the icon
            AttachRarityBorder(activePopupObj.transform, weapon.weaponSprite, rarityColor, weaponIconScale * rarityBorderScale, rarityBorderOutlinePixels);

            // Weapon Icon
            GameObject iconObj = new GameObject("WeaponIcon");
            iconObj.transform.SetParent(activePopupObj.transform, false);
            iconObj.transform.localScale = new Vector3(weaponIconScale, weaponIconScale, 1f);
            SpriteRenderer iconRenderer = iconObj.AddComponent<SpriteRenderer>();
            iconRenderer.sprite = weapon.weaponSprite;
            iconRenderer.sortingOrder = 32;

            // Floating World-Space Rarity Label
            GameObject labelObj = new GameObject("Label");
            labelObj.transform.SetParent(activePopupObj.transform, false);
            labelObj.transform.localPosition = new Vector3(0f, 0.52f, 0f);
            TextMeshPro labelTmp = labelObj.AddComponent<TextMeshPro>();
            labelTmp.text = $"<b>{weapon.weaponName}</b>\n<size=75%><color=#{ColorUtility.ToHtmlStringRGB(rarityColor)}>[{rarity.ToString().ToUpper()}]</color></size>";
            labelTmp.fontSize = 2.8f;
            labelTmp.alignment = TextAlignmentOptions.Center;
            labelTmp.color = Color.white;
            labelTmp.sortingOrder = 33;
        }

        // 2. Setup Equipment Popup (if present)
        SpriteRenderer equipmentGlowRenderer = null;
        Color equipmentRarityColor = Color.white;
        if (equipment != null)
        {
            equipmentRarityColor = GetRarityColor(equipment.rarity);
            activeEquipmentPopupObj = new GameObject($"LootPopup_{equipment.equipmentName}");
            activeEquipmentPopupObj.transform.position = startPos;

            GameObject eqGlowObj = new GameObject("EquipmentRarityGlow");
            eqGlowObj.transform.SetParent(activeEquipmentPopupObj.transform, false);
            eqGlowObj.transform.localScale = new Vector3(1.8f, 1.8f, 1f);
            equipmentGlowRenderer = eqGlowObj.AddComponent<SpriteRenderer>();
            if (radialGlowSprite == null) radialGlowSprite = CreateRadialGlowSprite();
            equipmentGlowRenderer.sprite = radialGlowSprite;
            equipmentGlowRenderer.color = new Color(equipmentRarityColor.r, equipmentRarityColor.g, equipmentRarityColor.b, 0.85f);
            equipmentGlowRenderer.sortingOrder = 30;

            if (equipment.icon != null)
            {
                AttachRarityBorder(activeEquipmentPopupObj.transform, equipment.icon, equipmentRarityColor, equipmentIconScale * rarityBorderScale, rarityBorderOutlinePixels);

                GameObject eqIconObj = new GameObject("EquipmentIcon");
                eqIconObj.transform.SetParent(activeEquipmentPopupObj.transform, false);
                eqIconObj.transform.localScale = new Vector3(equipmentIconScale, equipmentIconScale, 1f);
                SpriteRenderer eqIconRenderer = eqIconObj.AddComponent<SpriteRenderer>();
                eqIconRenderer.sprite = equipment.icon;
                eqIconRenderer.sortingOrder = 32;
            }

            GameObject eqLabelObj = new GameObject("Label");
            eqLabelObj.transform.SetParent(activeEquipmentPopupObj.transform, false);
            eqLabelObj.transform.localPosition = new Vector3(0f, 0.52f, 0f);
            TextMeshPro eqLabelTmp = eqLabelObj.AddComponent<TextMeshPro>();
            eqLabelTmp.text = $"<b>{equipment.equipmentName}</b>\n<size=75%><color=#{ColorUtility.ToHtmlStringRGB(equipmentRarityColor)}>[{equipment.rarity.ToString().ToUpper()}]</color></size>";
            eqLabelTmp.fontSize = 2.6f;
            eqLabelTmp.alignment = TextAlignmentOptions.Center;
            eqLabelTmp.color = Color.white;
            eqLabelTmp.sortingOrder = 33;
        }

        // 3. Setup Consumable Popup (if present)
        SpriteRenderer consumableGlowRenderer = null;
        if (consumable != null)
        {
            activeConsumablePopupObj = new GameObject($"LootPopup_{consumable.consumableName}");
            activeConsumablePopupObj.transform.position = startPos;

            // Consumable Glow Aura
            GameObject cGlowObj = new GameObject("ConsumableGlow");
            cGlowObj.transform.SetParent(activeConsumablePopupObj.transform, false);
            cGlowObj.transform.localScale = new Vector3(1.5f, 1.5f, 1f);
            consumableGlowRenderer = cGlowObj.AddComponent<SpriteRenderer>();
            if (radialGlowSprite == null) radialGlowSprite = CreateRadialGlowSprite();
            consumableGlowRenderer.sprite = radialGlowSprite;
            consumableGlowRenderer.color = new Color(consumable.tintColor.r, consumable.tintColor.g, consumable.tintColor.b, 0.75f);
            consumableGlowRenderer.sortingOrder = 30;

            // Consumable Icon (White Square placeholder or custom icon)
            GameObject cIconObj = new GameObject("ConsumableIcon");
            cIconObj.transform.SetParent(activeConsumablePopupObj.transform, false);
            cIconObj.transform.localScale = new Vector3(consumableIconScale, consumableIconScale, 1f);
            SpriteRenderer cIconRenderer = cIconObj.AddComponent<SpriteRenderer>();
            cIconRenderer.sprite = consumable.icon;
            cIconRenderer.color = consumable.icon != null ? Color.white : consumable.tintColor;
            cIconRenderer.sortingOrder = 31;

            // Floating World-Space Label
            GameObject cLabelObj = new GameObject("Label");
            cLabelObj.transform.SetParent(activeConsumablePopupObj.transform, false);
            cLabelObj.transform.localPosition = new Vector3(0f, 0.50f, 0f);
            TextMeshPro cLabelTmp = cLabelObj.AddComponent<TextMeshPro>();
            string tintHex = ColorUtility.ToHtmlStringRGB(consumable.tintColor);
            cLabelTmp.text = $"<b>{consumable.consumableName}</b>\n<size=75%><color=#{tintHex}>[CONSUMABLE]</color></size>";
            cLabelTmp.fontSize = 2.5f;
            cLabelTmp.alignment = TextAlignmentOptions.Center;
            cLabelTmp.color = Color.white;
            cLabelTmp.sortingOrder = 32;
        }

        // --- Phase 1: Pop Up (0 to 0.35s) ---
        float popDuration = 0.35f;
        float elapsed = 0f;
        while (elapsed < popDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / popDuration);
            float smoothT = Mathf.Sin(t * Mathf.PI * 0.5f);

            if (activePopupObj != null)
                activePopupObj.transform.position = Vector3.Lerp(startPos, weaponPeakPos, smoothT);
            if (activeEquipmentPopupObj != null)
                activeEquipmentPopupObj.transform.position = Vector3.Lerp(startPos, equipmentPeakPos, smoothT);
            if (activeConsumablePopupObj != null)
                activeConsumablePopupObj.transform.position = Vector3.Lerp(startPos, consumablePeakPos, smoothT);

            yield return null;
        }

        // --- Phase 2: Hover with Pulsing Glow (~1.0s) ---
        elapsed = 0f;
        while (elapsed < hoverDuration)
        {
            elapsed += Time.deltaTime;

            // Floating bob
            float bob = Mathf.Sin(elapsed * 5f) * 0.06f;
            float eqBob = Mathf.Sin(elapsed * 5f + 0.6f) * 0.06f;
            float cBob = Mathf.Sin(elapsed * 5f + 1.2f) * 0.05f;

            if (activePopupObj != null)
            {
                activePopupObj.transform.position = weaponPeakPos + Vector3.up * bob;
                if (weaponGlowRenderer != null)
                {
                    float pulse = 0.65f + 0.35f * Mathf.Sin(elapsed * 7f);
                    weaponGlowRenderer.color = new Color(rarityColor.r, rarityColor.g, rarityColor.b, pulse);
                }
            }

            if (activeEquipmentPopupObj != null)
            {
                activeEquipmentPopupObj.transform.position = equipmentPeakPos + Vector3.up * eqBob;
                if (equipmentGlowRenderer != null)
                {
                    float pulse = 0.65f + 0.35f * Mathf.Sin(elapsed * 7f + 0.8f);
                    equipmentGlowRenderer.color = new Color(equipmentRarityColor.r, equipmentRarityColor.g, equipmentRarityColor.b, pulse);
                }
            }

            if (activeConsumablePopupObj != null)
            {
                activeConsumablePopupObj.transform.position = consumablePeakPos + Vector3.up * cBob;
                if (consumableGlowRenderer != null)
                {
                    float pulse = 0.60f + 0.30f * Mathf.Sin(elapsed * 7f + 1.5f);
                    consumableGlowRenderer.color = new Color(consumable.tintColor.r, consumable.tintColor.g, consumable.tintColor.b, pulse);
                }
            }

            yield return null;
        }

        // --- Phase 3: Fly into Player (~0.45s) ---
        Vector3 flyStartWeapon = activePopupObj != null ? activePopupObj.transform.position : startPos;
        Vector3 flyStartEquipment = activeEquipmentPopupObj != null ? activeEquipmentPopupObj.transform.position : startPos;
        Vector3 flyStartConsumable = activeConsumablePopupObj != null ? activeConsumablePopupObj.transform.position : startPos;
        elapsed = 0f;
        while (elapsed < flyDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / flyDuration);
            float curveT = t * t;

            Vector3 targetPlayerPos = playerTransform != null ? playerTransform.position : transform.position;

            if (activePopupObj != null)
            {
                activePopupObj.transform.position = Vector3.Lerp(flyStartWeapon, targetPlayerPos, curveT);
                activePopupObj.transform.localScale = Vector3.one * Mathf.Lerp(1f, 0.4f, curveT);
            }

            if (activeEquipmentPopupObj != null)
            {
                activeEquipmentPopupObj.transform.position = Vector3.Lerp(flyStartEquipment, targetPlayerPos, curveT);
                activeEquipmentPopupObj.transform.localScale = Vector3.one * Mathf.Lerp(1f, 0.4f, curveT);
            }

            if (activeConsumablePopupObj != null)
            {
                activeConsumablePopupObj.transform.position = Vector3.Lerp(flyStartConsumable, targetPlayerPos, curveT);
                activeConsumablePopupObj.transform.localScale = Vector3.one * Mathf.Lerp(1f, 0.35f, curveT);
            }

            yield return null;
        }

        // --- Phase 4: Delivery into Player Active Inventory (On-Person / Backpack) ---
        if (IsPlayerAlive() && PlayerInventory.Instance != null)
        {
            if (weapon != null)
            {
                PlayerInventory.Instance.AddLootedWeapon(weapon);
                Debug.Log($"[LootChest] Looted {weapon.weaponName} ({rarity}) onto player/backpack!");
            }

            if (equipment != null)
            {
                PlayerInventory.Instance.AddLootedEquipment(equipment);
                Debug.Log($"[LootChest] Looted {equipment.equipmentName} ({equipment.rarity}) onto player/backpack!");
            }

            if (consumable != null)
            {
                PlayerInventory.Instance.AddConsumable(consumable);
                Debug.Log($"[LootChest] Looted {consumable.consumableName} onto player/backpack!");
            }
        }

        if (activePopupObj != null)
        {
            Destroy(activePopupObj);
            activePopupObj = null;
        }

        if (activeEquipmentPopupObj != null)
        {
            Destroy(activeEquipmentPopupObj);
            activeEquipmentPopupObj = null;
        }

        if (activeConsumablePopupObj != null)
        {
            Destroy(activeConsumablePopupObj);
            activeConsumablePopupObj = null;
        }

        lootDropCoroutine = null;
    }

    /// <summary>
    /// Immediately cancels any active chest opening timer or in-flight loot drop animation (e.g. on player death).
    /// </summary>
    public void AbortActiveSequence()
    {
        if (lootDropCoroutine != null)
        {
            StopCoroutine(lootDropCoroutine);
            lootDropCoroutine = null;
        }

        if (activePopupObj != null)
        {
            if (Application.isPlaying) Destroy(activePopupObj);
            else DestroyImmediate(activePopupObj);
            activePopupObj = null;
        }

        if (activeEquipmentPopupObj != null)
        {
            if (Application.isPlaying) Destroy(activeEquipmentPopupObj);
            else DestroyImmediate(activeEquipmentPopupObj);
            activeEquipmentPopupObj = null;
        }

        if (activeConsumablePopupObj != null)
        {
            if (Application.isPlaying) Destroy(activeConsumablePopupObj);
            else DestroyImmediate(activeConsumablePopupObj);
            activeConsumablePopupObj = null;
        }

        CancelOpening();
    }

    /// <summary>
    /// Resets the chest to its unopened state (called when player leaves or resets the zone).
    /// </summary>
    public void ResetChest()
    {
        AbortActiveSequence();

        if (activePopupObj != null)
        {
            if (Application.isPlaying)
                Destroy(activePopupObj);
            else
                DestroyImmediate(activePopupObj);
            activePopupObj = null;
        }

        if (activeEquipmentPopupObj != null)
        {
            if (Application.isPlaying)
                Destroy(activeEquipmentPopupObj);
            else
                DestroyImmediate(activeEquipmentPopupObj);
            activeEquipmentPopupObj = null;
        }

        if (activeConsumablePopupObj != null)
        {
            if (Application.isPlaying)
                Destroy(activeConsumablePopupObj);
            else
                DestroyImmediate(activeConsumablePopupObj);
            activeConsumablePopupObj = null;
        }

        isOpened = false;
        isOpening = false;

        if (promptUI != null)
            promptUI.SetSuppressed(false);

        RefreshLockVisualsAndPrompt();
    }

    /// <summary>
    /// Creates a 64x64 soft circular radial gradient texture for simulated rarity glow.
    /// </summary>
    private static Sprite CreateRadialGlowSprite()
    {
        int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;

        Vector2 center = new Vector2(size * 0.5f, size * 0.5f);
        float radius = size * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dist = Vector2.Distance(new Vector2(x, y), center);
                float norm = Mathf.Clamp01(dist / radius);
                // Quadratic falloff for smooth luminous gradient
                float alpha = Mathf.Pow(1f - norm, 2.2f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 32f);
    }

    /// <summary>
    /// Attaches a solid rarity-colored silhouette border directly behind a weapon or equipment icon.
    /// </summary>
    private static SpriteRenderer AttachRarityBorder(Transform parent, Sprite itemSprite, Color rarityColor, float borderScale, int outlinePixels)
    {
        if (itemSprite == null) return null;

        Sprite borderSprite = GetOrCreateSilhouetteSprite(itemSprite, outlinePixels);
        if (borderSprite == null) return null;

        GameObject borderObj = new GameObject("RarityBorder");
        borderObj.transform.SetParent(parent, false);
        borderObj.transform.localScale = new Vector3(borderScale, borderScale, 1f);

        SpriteRenderer borderRenderer = borderObj.AddComponent<SpriteRenderer>();
        borderRenderer.sprite = borderSprite;
        borderRenderer.color = rarityColor;
        borderRenderer.sortingOrder = 31;
        return borderRenderer;
    }

    /// <summary>
    /// Generates and caches a solid-white dilated silhouette sprite matching the item's exact shape.
    /// </summary>
    private static Sprite GetOrCreateSilhouetteSprite(Sprite sourceSprite, int outlinePixels)
    {
        if (sourceSprite == null) return null;
        if (silhouetteBorderCache.TryGetValue(sourceSprite, out Sprite cached) && cached != null)
            return cached;

        Texture2D sourceTex = sourceSprite.texture;
        if (sourceTex == null) return null;

        Rect rect = sourceSprite.textureRect;
        int srcX = Mathf.RoundToInt(rect.x);
        int srcY = Mathf.RoundToInt(rect.y);
        int w = Mathf.Max(1, Mathf.RoundToInt(rect.width));
        int h = Mathf.Max(1, Mathf.RoundToInt(rect.height));

        Color[] srcPixels;
        if (sourceTex.isReadable)
        {
            srcPixels = sourceTex.GetPixels(srcX, srcY, w, h);
        }
        else
        {
            RenderTexture prevActive = RenderTexture.active;
            RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            Vector2 uvScale = new Vector2(rect.width / sourceTex.width, rect.height / sourceTex.height);
            Vector2 uvOffset = new Vector2(rect.x / sourceTex.width, rect.y / sourceTex.height);
            Graphics.Blit(sourceTex, rt, uvScale, uvOffset);
            RenderTexture.active = rt;

            Texture2D readable = new Texture2D(w, h, TextureFormat.RGBA32, false);
            readable.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            readable.Apply();
            srcPixels = readable.GetPixels();

            RenderTexture.active = prevActive;
            RenderTexture.ReleaseTemporary(rt);
            if (Application.isPlaying)
                Destroy(readable);
            else
                DestroyImmediate(readable);
        }

        int pad = Mathf.Max(1, outlinePixels);
        int outW = w + pad * 2;
        int outH = h + pad * 2;
        int padSq = pad * pad;

        Color[] outPixels = new Color[outW * outH];
        for (int y = 0; y < h; y++)
        {
            int rowOffset = y * w;
            for (int x = 0; x < w; x++)
            {
                if (srcPixels[rowOffset + x].a <= 0.1f)
                    continue;

                int cx = x + pad;
                int cy = y + pad;
                for (int dy = -pad; dy <= pad; dy++)
                {
                    int py = cy + dy;
                    int outRow = py * outW;
                    int dySq = dy * dy;
                    for (int dx = -pad; dx <= pad; dx++)
                    {
                        if (dx * dx + dySq <= padSq)
                            outPixels[outRow + (cx + dx)] = Color.white;
                    }
                }
            }
        }

        Texture2D borderTex = new Texture2D(outW, outH, TextureFormat.RGBA32, false);
        borderTex.filterMode = sourceTex.filterMode;
        borderTex.wrapMode = TextureWrapMode.Clamp;
        borderTex.SetPixels(outPixels);
        borderTex.Apply();

        Vector2 pivotInTrimmedRect = sourceSprite.pivot - sourceSprite.textureRectOffset;
        Vector2 normalizedPivot = new Vector2(
            (pivotInTrimmedRect.x + pad) / outW,
            (pivotInTrimmedRect.y + pad) / outH);

        Sprite result = Sprite.Create(
            borderTex,
            new Rect(0f, 0f, outW, outH),
            normalizedPivot,
            sourceSprite.pixelsPerUnit);

        silhouetteBorderCache[sourceSprite] = result;
        return result;
    }
}
