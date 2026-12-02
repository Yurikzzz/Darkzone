using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Controls the authored uGUI Black Market // Armory Shop modal window.
/// Mirrors the HUDUI.pen template: 3 scrollable category columns (Weapons, Equipment, Consumables),
/// live credits balance, restock countdown badge, quantity stepper, in-stock filter, and RMB inspect panel.
/// </summary>
public class ShopUI : MonoBehaviour
{
    public static ShopUI Instance { get; private set; }

    [Serializable]
    public class ColumnWidgets
    {
        public TextMeshProUGUI sectionCountText;
        public ScrollRect scrollRect;
        public RectTransform contentRoot;
        public GameObject emptyNoticeObj;
        public TextMeshProUGUI emptyNoticeText;
    }

    [Header("Root & Header")]
    [SerializeField] private GameObject modalRoot;
    [SerializeField] private TextMeshProUGUI stockTagText;
    [SerializeField] private TextMeshProUGUI balanceValueText;
    [SerializeField] private Button closeButton;

    [Header("Mode Switch (Buy / Sell)")]
    [SerializeField] private Button buyTabButton;
    [SerializeField] private Image buyTabBackground;
    [SerializeField] private Image buyTabIcon;
    [SerializeField] private TextMeshProUGUI buyTabLabel;
    [SerializeField] private Button sellTabButton;
    [SerializeField] private Image sellTabBackground;
    [SerializeField] private Image sellTabIcon;
    [SerializeField] private TextMeshProUGUI sellTabLabel;

    [Header("Shop Columns")]
    [SerializeField] private ColumnWidgets weaponsColumn;
    [SerializeField] private ColumnWidgets equipmentColumn;
    [SerializeField] private ColumnWidgets consumablesColumn;
    [SerializeField] private ShopItemUI shopItemPrefab;

    [Header("Fallback Category Icons")]
    [SerializeField] private Sprite weaponsFallbackIcon;
    [SerializeField] private Sprite equipmentFallbackIcon;
    [SerializeField] private Sprite consumablesFallbackIcon;

    [Header("Footer Controls")]
    [SerializeField] private TextMeshProUGUI selectedNameText;
    [SerializeField] private TextMeshProUGUI afterPurchaseText;
    [SerializeField] private Button inspectHintButton;
    [SerializeField] private Button inStockOnlyButton;
    [SerializeField] private Image inStockOnlyKeyBorder;
    [SerializeField] private TextMeshProUGUI inStockOnlyKeyText;
    [SerializeField] private TextMeshProUGUI inStockOnlyLabel;
    [SerializeField] private Button qtyDecreaseButton;
    [SerializeField] private Image qtyDecreaseBorder;
    [SerializeField] private Image qtyDecreaseIcon;
    [SerializeField] private TextMeshProUGUI qtyValueText;
    [SerializeField] private Button qtyIncreaseButton;
    [SerializeField] private Image qtyIncreaseBorder;
    [SerializeField] private Image qtyIncreaseIcon;
    [SerializeField] private Button purchaseButton;
    [SerializeField] private Image purchaseButtonImage;
    [SerializeField] private Image purchaseIcon;
    [SerializeField] private TextMeshProUGUI purchaseLabelText;
    [SerializeField] private Image purchaseDivider;
    [SerializeField] private Image purchaseCoinIcon;
    [SerializeField] private TextMeshProUGUI purchasePriceText;
    [SerializeField] private Sprite buyActionIcon;
    [SerializeField] private Sprite sellActionIcon;

    [Header("Inspect Overlay")]
    [SerializeField] private GameObject inspectOverlayRoot;
    [SerializeField] private Button inspectDismissButton;
    [SerializeField] private TextMeshProUGUI inspectTitleText;
    [SerializeField] private TextMeshProUGUI inspectCategoryText;
    [SerializeField] private RarityBarUI inspectRarityBar;
    [SerializeField] private TextMeshProUGUI inspectPriceStockText;
    [SerializeField] private TextMeshProUGUI inspectDetailsText;
    [SerializeField] private Button inspectCloseButton;

    // Exact HUDUI.pen Palette
    private static readonly Color BgCanvas = Hex("#070809");
    private static readonly Color BgSurface = Hex("#0F1114");
    private static readonly Color BorderSubtle = Hex("#23272D");
    private static readonly Color BorderDim = Hex("#191C21");
    private static readonly Color TextPrimary = Hex("#F1F3F5");
    private static readonly Color TextSecondary = Hex("#8A919A");
    private static readonly Color TextMuted = Hex("#4F555E");
    private static readonly Color AccentCoin = Hex("#C8A44D");
    private static readonly Color DangerText = Hex("#EF4444");

    private ShopStation activeStation;
    private ShopMode currentMode = ShopMode.Buy;
    private ShopListingRuntime selectedListing;
    private ShopSellEntry selectedSellEntry;
    private int selectedQuantity = 1;
    private bool inStockOnly;
    private bool hideEquipped;
    private int openedFrame = -1;
    private PlayerMovement playerMovement;
    private PlayerInventory subscribedInventory;
    private readonly List<ShopSellEntry> currentSellEntries = new List<ShopSellEntry>();
    private readonly List<GameObject> spawnedCards = new List<GameObject>();

    public bool IsOpen => modalRoot != null && modalRoot.activeSelf;
    public ShopStation ActiveStation => activeStation;
    public ShopMode CurrentMode => currentMode;
    public ShopListingRuntime SelectedListing => selectedListing;
    public ShopSellEntry SelectedSellEntry => selectedSellEntry;
    public int SelectedQuantity => selectedQuantity;
    public bool InStockOnly => inStockOnly;
    public bool HideEquipped => hideEquipped;
    public bool IsInspectOpen => inspectOverlayRoot != null && inspectOverlayRoot.activeSelf;

    private static Color Hex(string hex)
    {
        ColorUtility.TryParseHtmlString(hex, out Color c);
        return c;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        WireButtons();

        transform.SetAsLastSibling();
        if (inspectOverlayRoot != null)
            inspectOverlayRoot.SetActive(false);
        if (modalRoot != null)
            modalRoot.SetActive(false);
    }

    private void OnDestroy()
    {
        UnsubscribeEvents();

        if (Instance == this)
            Instance = null;
    }

    private void Update()
    {
        if (!IsOpen) return;
        if (Time.frameCount == openedFrame) return;

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (IsInspectOpen)
                CloseInspect();
            else
                Close();
            return;
        }

        if (Input.GetKeyDown(KeyCode.Tab))
        {
            ToggleMode();
            return;
        }

        if (Input.GetKeyDown(KeyCode.R))
        {
            if (currentMode == ShopMode.Buy)
                ToggleInStockOnly();
            else
                ToggleHideEquipped();
        }
    }

    private void WireButtons()
    {
        if (closeButton != null)
        {
            closeButton.onClick.RemoveAllListeners();
            closeButton.onClick.AddListener(Close);
        }

        if (buyTabButton != null)
        {
            buyTabButton.onClick.RemoveAllListeners();
            buyTabButton.onClick.AddListener(() => SetMode(ShopMode.Buy));
        }

        if (sellTabButton != null)
        {
            sellTabButton.onClick.RemoveAllListeners();
            sellTabButton.onClick.AddListener(() => SetMode(ShopMode.Sell));
        }

        if (inspectHintButton != null)
        {
            inspectHintButton.onClick.RemoveAllListeners();
            inspectHintButton.onClick.AddListener(() =>
            {
                if (currentMode == ShopMode.Buy && selectedListing != null)
                    OpenInspect(selectedListing);
                else if (currentMode == ShopMode.Sell && selectedSellEntry != null)
                    OpenSellInspect(selectedSellEntry);
            });
        }

        if (inStockOnlyButton != null)
        {
            inStockOnlyButton.onClick.RemoveAllListeners();
            inStockOnlyButton.onClick.AddListener(() =>
            {
                if (currentMode == ShopMode.Buy)
                    ToggleInStockOnly();
                else
                    ToggleHideEquipped();
            });
        }

        if (qtyDecreaseButton != null)
        {
            qtyDecreaseButton.onClick.RemoveAllListeners();
            qtyDecreaseButton.onClick.AddListener(() => AdjustQuantity(-1));
        }

        if (qtyIncreaseButton != null)
        {
            qtyIncreaseButton.onClick.RemoveAllListeners();
            qtyIncreaseButton.onClick.AddListener(() => AdjustQuantity(1));
        }

        if (purchaseButton != null)
        {
            purchaseButton.onClick.RemoveAllListeners();
            purchaseButton.onClick.AddListener(HandlePurchaseClicked);
        }

        if (inspectDismissButton != null)
        {
            inspectDismissButton.onClick.RemoveAllListeners();
            inspectDismissButton.onClick.AddListener(CloseInspect);
        }

        if (inspectCloseButton != null)
        {
            inspectCloseButton.onClick.RemoveAllListeners();
            inspectCloseButton.onClick.AddListener(CloseInspect);
        }
    }

    public void Open(ShopStation station)
    {
        if (station == null) return;

        if (LoadoutUI.Instance != null && LoadoutUI.Instance.IsOpen)
            LoadoutUI.Instance.Close();

        UnsubscribeEvents();

        activeStation = station;
        currentMode = ShopMode.Buy;
        openedFrame = Time.frameCount;
        selectedListing = null;
        selectedSellEntry = null;
        selectedQuantity = 1;

        transform.SetAsLastSibling();

        if (inspectOverlayRoot != null)
            inspectOverlayRoot.SetActive(false);

        if (modalRoot != null)
            modalRoot.SetActive(true);

        if (playerMovement == null)
        {
            GameObject player = GameObject.FindWithTag("Player");
            if (player != null)
                playerMovement = player.GetComponent<PlayerMovement>();
        }

        if (playerMovement != null)
            playerMovement.CanMove = false;

        SubscribeEvents();
        ResetScrollPositions();
        RefreshUI();
    }

    public void Close()
    {
        CloseInspect();
        UnsubscribeEvents();
        activeStation = null;
        selectedListing = null;
        selectedSellEntry = null;
        selectedQuantity = 1;
        currentSellEntries.Clear();

        if (modalRoot != null)
            modalRoot.SetActive(false);

        if (playerMovement != null)
            playerMovement.CanMove = true;
    }

    public void Toggle(ShopStation station)
    {
        if (IsOpen)
        {
            if (Time.frameCount != openedFrame)
                Close();
        }
        else
        {
            Open(station);
        }
    }

    public void ToggleMode()
    {
        SetMode(currentMode == ShopMode.Buy ? ShopMode.Sell : ShopMode.Buy);
    }

    public void SetMode(ShopMode mode)
    {
        if (currentMode == mode)
            return;

        CloseInspect();
        currentMode = mode;
        selectedQuantity = 1;
        ResetScrollPositions();
        RefreshUI();
    }

    public void ToggleInStockOnly()
    {
        inStockOnly = !inStockOnly;
        RefreshUI();
    }

    public void SetInStockOnly(bool value)
    {
        if (inStockOnly == value) return;
        inStockOnly = value;
        RefreshUI();
    }

    public void ToggleHideEquipped()
    {
        hideEquipped = !hideEquipped;
        RefreshUI();
    }

    public void SetHideEquipped(bool value)
    {
        if (hideEquipped == value) return;
        hideEquipped = value;
        RefreshUI();
    }

    public void SelectListing(ShopListingRuntime listing)
    {
        if (listing == null) return;
        selectedListing = listing;
        selectedQuantity = 1;
        RefreshUI();
    }

    public void SelectSellEntry(ShopSellEntry entry)
    {
        if (entry == null) return;
        selectedSellEntry = entry;
        selectedQuantity = 1;
        RefreshUI();
    }

    public void AdjustQuantity(int delta)
    {
        if (delta == 0) return;

        if (currentMode == ShopMode.Buy)
        {
            if (selectedListing == null) return;
            int maxQty = GetMaxSelectableQuantity(selectedListing);
            int next = Mathf.Clamp(selectedQuantity + delta, 1, maxQty);
            if (next == selectedQuantity) return;

            selectedQuantity = next;
            RefreshFooter();
        }
        else
        {
            if (selectedSellEntry == null) return;
            int maxQty = GetMaxSelectableSellQuantity(selectedSellEntry);
            int next = Mathf.Clamp(selectedQuantity + delta, 1, maxQty);
            if (next == selectedQuantity) return;

            selectedQuantity = next;
            RefreshSellFooter();
        }
    }

    public void OpenInspect(ShopListingRuntime listing)
    {
        if (listing == null || inspectOverlayRoot == null) return;

        if (inspectTitleText != null)
            inspectTitleText.text = listing.GetDisplayName();

        if (inspectCategoryText != null)
            inspectCategoryText.text = listing.GetCategoryTag();

        if (listing.hasRarity)
        {
            if (inspectRarityBar == null && inspectCategoryText != null && inspectCategoryText.transform.parent != null)
            {
                inspectRarityBar = RarityBarUI.CreateUnder(
                    inspectCategoryText.transform.parent,
                    inspectCategoryText.transform.GetSiblingIndex() + 1,
                    inspectCategoryText.font,
                    height: 18f,
                    fontSize: 10f);
            }

            if (inspectRarityBar != null)
                inspectRarityBar.SetRarity(listing.rarity, dimmed: listing.IsSoldOut);
        }
        else if (inspectRarityBar != null)
        {
            inspectRarityBar.Hide();
        }

        if (inspectPriceStockText != null)
        {
            string stockPart = listing.IsSoldOut
                ? "SOLD OUT"
                : (listing.IsUnlimited ? "STOCK: UNLIMITED" : $"STOCK: {listing.remainingStock}");
            inspectPriceStockText.text = $"{listing.price.ToString("N0", CultureInfo.InvariantCulture)} CREDITS  •  {stockPart}";
        }

        if (inspectDetailsText != null)
            inspectDetailsText.text = listing.GetInspectDetails();

        inspectOverlayRoot.SetActive(true);
        inspectOverlayRoot.transform.SetAsLastSibling();
    }

    public void OpenSellInspect(ShopSellEntry entry)
    {
        if (entry == null || inspectOverlayRoot == null) return;

        if (inspectTitleText != null)
            inspectTitleText.text = entry.GetDisplayName();

        if (inspectCategoryText != null)
            inspectCategoryText.text = entry.GetCategoryTag();

        if (entry.hasRarity)
        {
            if (inspectRarityBar == null && inspectCategoryText != null && inspectCategoryText.transform.parent != null)
            {
                inspectRarityBar = RarityBarUI.CreateUnder(
                    inspectCategoryText.transform.parent,
                    inspectCategoryText.transform.GetSiblingIndex() + 1,
                    inspectCategoryText.font,
                    height: 18f,
                    fontSize: 10f);
            }

            if (inspectRarityBar != null)
                inspectRarityBar.SetRarity(entry.rarity, dimmed: false);
        }
        else if (inspectRarityBar != null)
        {
            inspectRarityBar.Hide();
        }

        if (inspectPriceStockText != null)
        {
            string statusPart = entry.isEquipped
                ? (entry.quantity > 1 ? $"EQUIPPED • x{entry.quantity}" : "EQUIPPED")
                : $"OWNED: {entry.quantity}";
            inspectPriceStockText.text = $"SELL VALUE: +{entry.unitSellPrice.ToString("N0", CultureInfo.InvariantCulture)} CREDITS  •  {statusPart}";
        }

        if (inspectDetailsText != null)
            inspectDetailsText.text = entry.GetInspectDetails();

        inspectOverlayRoot.SetActive(true);
        inspectOverlayRoot.transform.SetAsLastSibling();
    }

    public void CloseInspect()
    {
        if (inspectOverlayRoot != null)
            inspectOverlayRoot.SetActive(false);
    }

    public bool PurchaseSelected()
    {
        if (activeStation == null || selectedListing == null)
            return false;

        int qty = Mathf.Clamp(selectedQuantity, 1, GetMaxSelectableQuantity(selectedListing));
        bool success = activeStation.TryPurchase(selectedListing, qty);
        if (success)
        {
            selectedQuantity = 1;
            if (IsInspectOpen)
                OpenInspect(selectedListing);
            RefreshUI();
        }
        return success;
    }

    public bool SellSelected()
    {
        if (activeStation == null || selectedSellEntry == null)
            return false;

        int qty = Mathf.Clamp(selectedQuantity, 1, GetMaxSelectableSellQuantity(selectedSellEntry));
        bool success = activeStation.TrySell(selectedSellEntry, qty);
        if (success)
        {
            selectedQuantity = 1;
            CloseInspect();
            RefreshUI();
        }
        return success;
    }

    private void HandlePurchaseClicked()
    {
        if (currentMode == ShopMode.Buy)
            PurchaseSelected();
        else
            SellSelected();
    }

    private void SubscribeEvents()
    {
        if (activeStation != null)
            activeStation.OnStockChanged += HandleStockChanged;

        if (PlayerInventory.Instance != null)
        {
            subscribedInventory = PlayerInventory.Instance;
            subscribedInventory.OnCoinsChanged += HandleCoinsChanged;
            subscribedInventory.OnInventoryChanged += HandleInventoryChanged;
        }
    }

    private void UnsubscribeEvents()
    {
        if (activeStation != null)
            activeStation.OnStockChanged -= HandleStockChanged;

        if (subscribedInventory != null)
        {
            subscribedInventory.OnCoinsChanged -= HandleCoinsChanged;
            subscribedInventory.OnInventoryChanged -= HandleInventoryChanged;
            subscribedInventory = null;
        }
    }

    private void HandleStockChanged()
    {
        if (IsOpen && currentMode == ShopMode.Buy)
            RefreshUI();
    }

    private void HandleCoinsChanged(int _)
    {
        if (IsOpen)
            RefreshUI();
    }

    private void HandleInventoryChanged()
    {
        if (IsOpen && currentMode == ShopMode.Sell)
            RefreshUI();
    }

    private void ResetScrollPositions()
    {
        if (weaponsColumn != null && weaponsColumn.scrollRect != null)
            weaponsColumn.scrollRect.verticalNormalizedPosition = 1f;
        if (equipmentColumn != null && equipmentColumn.scrollRect != null)
            equipmentColumn.scrollRect.verticalNormalizedPosition = 1f;
        if (consumablesColumn != null && consumablesColumn.scrollRect != null)
            consumablesColumn.scrollRect.verticalNormalizedPosition = 1f;
    }

    public void RefreshUI()
    {
        ClearSpawnedCards();

        if (currentMode == ShopMode.Sell)
        {
            RefreshSellUI();
            return;
        }

        IReadOnlyList<ShopListingRuntime> listings = activeStation != null
            ? activeStation.CurrentListings
            : Array.Empty<ShopListingRuntime>();

        EnsureValidSelection(listings);

        RefreshHeader();
        PopulateColumn(ShopCategory.Weapons, weaponsColumn, listings, weaponsFallbackIcon, "NO WEAPONS IN STOCK");
        PopulateColumn(ShopCategory.Equipment, equipmentColumn, listings, equipmentFallbackIcon, "NO EQUIPMENT IN STOCK");
        PopulateColumn(ShopCategory.Consumables, consumablesColumn, listings, consumablesFallbackIcon, "NO CONSUMABLES IN STOCK");
        RefreshFooter();
    }

    private void RefreshSellUI()
    {
        RebuildSellEntries();
        EnsureValidSellSelection();

        RefreshHeader();
        PopulateSellColumn(ShopCategory.Weapons, weaponsColumn, weaponsFallbackIcon, "NO WEAPONS OWNED");
        PopulateSellColumn(ShopCategory.Equipment, equipmentColumn, equipmentFallbackIcon, "NO EQUIPMENT OWNED");
        PopulateSellColumn(ShopCategory.Consumables, consumablesColumn, consumablesFallbackIcon, "NO CONSUMABLES OWNED");
        RefreshSellFooter();
    }

    private void RebuildSellEntries()
    {
        currentSellEntries.Clear();

        PlayerInventory inv = PlayerInventory.Instance;
        if (inv == null || activeStation == null)
            return;

        // 1. Weapons
        IReadOnlyList<WeaponData> weapons = inv.OwnedWeapons;
        if (weapons != null)
        {
            for (int i = 0; i < weapons.Count; i++)
            {
                WeaponData weapon = weapons[i];
                if (weapon == null) continue;

                bool equipped = weapon == inv.PrimaryWeapon || weapon == inv.SecondaryWeapon;
                currentSellEntries.Add(new ShopSellEntry
                {
                    itemAsset = weapon,
                    category = ShopCategory.Weapons,
                    hasRarity = true,
                    rarity = weapon.rarity,
                    quantity = 1,
                    isEquipped = equipped,
                    isQuickSlot = false,
                    quickSlotIndex = -1,
                    unitSellPrice = activeStation.GetSellPrice(weapon, weapon.rarity, true)
                });
            }
        }

        // 2. Equipment
        IReadOnlyList<ScriptableObject> equipmentList = inv.OwnedEquipment;
        if (equipmentList != null)
        {
            for (int i = 0; i < equipmentList.Count; i++)
            {
                ScriptableObject equipObj = equipmentList[i];
                if (equipObj == null) continue;

                bool equipped = equipObj == inv.EquippedVest || equipObj == inv.EquippedMask;
                bool hasRarity = equipObj is IRarityItem;
                LootRarity rarity = equipObj is IRarityItem rarityItem ? rarityItem.Rarity : LootRarity.Common;

                currentSellEntries.Add(new ShopSellEntry
                {
                    itemAsset = equipObj,
                    category = ShopCategory.Equipment,
                    hasRarity = hasRarity,
                    rarity = rarity,
                    quantity = 1,
                    isEquipped = equipped,
                    isQuickSlot = false,
                    quickSlotIndex = -1,
                    unitSellPrice = activeStation.GetSellPrice(equipObj, rarity, hasRarity)
                });
            }
        }

        // 3. Stashed Consumables (unequipped)
        IReadOnlyList<ConsumableStack> stashed = inv.StashedConsumables;
        if (stashed != null)
        {
            for (int i = 0; i < stashed.Count; i++)
            {
                ConsumableStack stack = stashed[i];
                if (stack == null || stack.IsEmpty) continue;

                currentSellEntries.Add(new ShopSellEntry
                {
                    itemAsset = stack.item,
                    category = ShopCategory.Consumables,
                    hasRarity = false,
                    rarity = LootRarity.Common,
                    quantity = stack.quantity,
                    isEquipped = false,
                    isQuickSlot = false,
                    quickSlotIndex = -1,
                    unitSellPrice = activeStation.GetSellPrice(stack.item, LootRarity.Common, false)
                });
            }
        }

        // 4. Equipped Quick-Slot Consumables
        IReadOnlyList<ConsumableStack> quickSlots = inv.EquippedConsumableStacks;
        if (quickSlots != null)
        {
            for (int i = 0; i < quickSlots.Count; i++)
            {
                ConsumableStack stack = quickSlots[i];
                if (stack == null || stack.IsEmpty) continue;

                currentSellEntries.Add(new ShopSellEntry
                {
                    itemAsset = stack.item,
                    category = ShopCategory.Consumables,
                    hasRarity = false,
                    rarity = LootRarity.Common,
                    quantity = stack.quantity,
                    isEquipped = true,
                    isQuickSlot = true,
                    quickSlotIndex = i,
                    unitSellPrice = activeStation.GetSellPrice(stack.item, LootRarity.Common, false)
                });
            }
        }
    }

    private void EnsureValidSellSelection()
    {
        ShopSellEntry matched = null;
        if (selectedSellEntry != null)
        {
            for (int i = 0; i < currentSellEntries.Count; i++)
            {
                ShopSellEntry candidate = currentSellEntries[i];
                if (hideEquipped && candidate.isEquipped) continue;

                if (candidate.itemAsset == selectedSellEntry.itemAsset
                    && candidate.isQuickSlot == selectedSellEntry.isQuickSlot
                    && candidate.quickSlotIndex == selectedSellEntry.quickSlotIndex)
                {
                    matched = candidate;
                    break;
                }
            }
        }

        if (matched != null)
        {
            selectedSellEntry = matched;
            selectedQuantity = Mathf.Clamp(selectedQuantity, 1, GetMaxSelectableSellQuantity(selectedSellEntry));
            return;
        }

        selectedSellEntry = null;
        for (int i = 0; i < currentSellEntries.Count; i++)
        {
            ShopSellEntry candidate = currentSellEntries[i];
            if (hideEquipped && candidate.isEquipped) continue;

            selectedSellEntry = candidate;
            break;
        }

        selectedQuantity = 1;
    }

    private void EnsureValidSelection(IReadOnlyList<ShopListingRuntime> listings)
    {
        bool selectionValid = false;
        if (selectedListing != null)
        {
            for (int i = 0; i < listings.Count; i++)
            {
                if (listings[i] == selectedListing && (!inStockOnly || !listings[i].IsSoldOut))
                {
                    selectionValid = true;
                    break;
                }
            }
        }

        if (!selectionValid)
        {
            selectedListing = null;
            ShopListingRuntime firstVisible = null;
            for (int i = 0; i < listings.Count; i++)
            {
                ShopListingRuntime item = listings[i];
                if (item == null) continue;
                if (inStockOnly && item.IsSoldOut) continue;

                if (firstVisible == null)
                    firstVisible = item;

                if (!item.IsSoldOut)
                {
                    selectedListing = item;
                    break;
                }
            }

            if (selectedListing == null)
                selectedListing = firstVisible;

            selectedQuantity = 1;
        }
        else
        {
            selectedQuantity = Mathf.Clamp(selectedQuantity, 1, GetMaxSelectableQuantity(selectedListing));
        }
    }

    private void RefreshHeader()
    {
        if (stockTagText != null)
        {
            if (currentMode == ShopMode.Sell)
            {
                stockTagText.text = "OWNED ITEMS";
            }
            else if (activeStation != null)
            {
                int runsLeft = activeStation.RunsUntilRestock;
                stockTagText.text = $"LIMITED STOCK  •  RESTOCK IN {runsLeft} RUN{(runsLeft == 1 ? "" : "S")}";
            }
        }

        RefreshModeToggleVisuals();

        int coins = PlayerInventory.Instance != null ? PlayerInventory.Instance.Coins : 0;
        if (balanceValueText != null)
            balanceValueText.text = Mathf.Max(0, coins).ToString("00,000", CultureInfo.InvariantCulture);
    }

    private void RefreshModeToggleVisuals()
    {
        bool isBuy = currentMode == ShopMode.Buy;
        Color transparent = new Color(0f, 0f, 0f, 0f);

        if (buyTabBackground != null)
            buyTabBackground.color = isBuy ? AccentCoin : transparent;
        if (buyTabIcon != null)
            buyTabIcon.color = isBuy ? BgCanvas : TextSecondary;
        if (buyTabLabel != null)
            buyTabLabel.color = isBuy ? BgCanvas : TextSecondary;

        if (sellTabBackground != null)
            sellTabBackground.color = !isBuy ? AccentCoin : transparent;
        if (sellTabIcon != null)
            sellTabIcon.color = !isBuy ? BgCanvas : TextSecondary;
        if (sellTabLabel != null)
            sellTabLabel.color = !isBuy ? BgCanvas : TextSecondary;
    }

    private void PopulateSellColumn(
        ShopCategory category,
        ColumnWidgets col,
        Sprite fallbackIcon,
        string emptyMessage)
    {
        if (col == null) return;

        int totalInCat = 0;
        int spawnedCount = 0;

        for (int i = 0; i < currentSellEntries.Count; i++)
        {
            ShopSellEntry entry = currentSellEntries[i];
            if (entry == null || entry.category != category) continue;

            totalInCat++;

            if (hideEquipped && entry.isEquipped)
                continue;

            if (shopItemPrefab != null && col.contentRoot != null)
            {
                ShopItemUI card = Instantiate(shopItemPrefab, col.contentRoot);
                card.BindSell(entry, entry == selectedSellEntry, fallbackIcon, SelectSellEntry, OpenSellInspect);
                spawnedCards.Add(card.gameObject);
                spawnedCount++;
            }
        }

        if (col.sectionCountText != null)
            col.sectionCountText.text = $"{spawnedCount} OWNED";

        if (col.emptyNoticeObj != null)
        {
            bool showEmpty = spawnedCount == 0;
            col.emptyNoticeObj.SetActive(showEmpty);
            if (showEmpty && col.emptyNoticeText != null)
            {
                col.emptyNoticeText.text = (totalInCat > 0 && hideEquipped)
                    ? "NO UNEQUIPPED ITEMS"
                    : emptyMessage;
            }
        }
    }

    private void PopulateColumn(
        ShopCategory category,
        ColumnWidgets col,
        IReadOnlyList<ShopListingRuntime> listings,
        Sprite fallbackIcon,
        string emptyMessage)
    {
        if (col == null) return;

        int totalInCat = 0;
        int inStockInCat = 0;
        int spawnedCount = 0;

        for (int i = 0; i < listings.Count; i++)
        {
            ShopListingRuntime listing = listings[i];
            if (listing == null || listing.category != category) continue;

            totalInCat++;
            if (!listing.IsSoldOut)
                inStockInCat++;

            if (inStockOnly && listing.IsSoldOut)
                continue;

            if (shopItemPrefab != null && col.contentRoot != null)
            {
                ShopItemUI card = Instantiate(shopItemPrefab, col.contentRoot);
                card.Bind(listing, listing == selectedListing, fallbackIcon, SelectListing, OpenInspect);
                spawnedCards.Add(card.gameObject);
                spawnedCount++;
            }
        }

        if (col.sectionCountText != null)
            col.sectionCountText.text = $"{inStockInCat} / {totalInCat} IN STOCK";

        if (col.emptyNoticeObj != null)
        {
            bool showEmpty = spawnedCount == 0;
            col.emptyNoticeObj.SetActive(showEmpty);
            if (showEmpty && col.emptyNoticeText != null)
            {
                col.emptyNoticeText.text = (totalInCat > 0 && inStockOnly)
                    ? "NO IN-STOCK ITEMS"
                    : emptyMessage;
            }
        }
    }

    private void RefreshFooter()
    {
        int coins = PlayerInventory.Instance != null ? PlayerInventory.Instance.Coins : 0;

        if (inStockOnlyKeyBorder != null)
            inStockOnlyKeyBorder.color = inStockOnly ? AccentCoin : BorderSubtle;
        if (inStockOnlyKeyText != null)
            inStockOnlyKeyText.color = inStockOnly ? AccentCoin : TextPrimary;
        if (inStockOnlyLabel != null)
        {
            inStockOnlyLabel.text = "IN-STOCK ONLY";
            inStockOnlyLabel.color = inStockOnly ? AccentCoin : TextMuted;
        }

        if (selectedListing == null)
        {
            if (selectedNameText != null) selectedNameText.text = "NONE";
            if (afterPurchaseText != null)
            {
                afterPurchaseText.text = "SELECT AN ITEM TO PURCHASE";
                afterPurchaseText.color = TextMuted;
            }
            if (qtyValueText != null) qtyValueText.text = "0";
            SetStepperButtonVisuals(qtyDecreaseButton, qtyDecreaseBorder, qtyDecreaseIcon, false);
            SetStepperButtonVisuals(qtyIncreaseButton, qtyIncreaseBorder, qtyIncreaseIcon, false);
            SetPurchaseButtonState(false, 0);
            if (inspectHintButton != null) inspectHintButton.interactable = false;
            return;
        }

        if (inspectHintButton != null)
            inspectHintButton.interactable = true;

        int maxQty = GetMaxSelectableQuantity(selectedListing);
        selectedQuantity = Mathf.Clamp(selectedQuantity, 1, maxQty);
        int totalCost = selectedListing.price * selectedQuantity;
        bool soldOut = selectedListing.IsSoldOut;
        bool enoughStock = selectedListing.IsUnlimited || selectedListing.remainingStock >= selectedQuantity;
        bool enoughCoins = coins >= totalCost;
        bool canBuy = !soldOut && enoughStock && enoughCoins;

        if (selectedNameText != null)
            selectedNameText.text = selectedListing.GetDisplayName();

        if (afterPurchaseText != null)
        {
            if (soldOut)
            {
                afterPurchaseText.text = "OUT OF STOCK";
                afterPurchaseText.color = TextMuted;
            }
            else if (!enoughCoins)
            {
                afterPurchaseText.text = $"INSUFFICIENT CREDITS (NEED {(totalCost - coins).ToString("N0", CultureInfo.InvariantCulture)})";
                afterPurchaseText.color = DangerText;
            }
            else
            {
                int remainingCoins = coins - totalCost;
                afterPurchaseText.text = $"AFTER PURCHASE: {remainingCoins.ToString("N0", CultureInfo.InvariantCulture)} CREDITS";
                afterPurchaseText.color = TextSecondary;
            }
        }

        if (qtyValueText != null)
            qtyValueText.text = soldOut ? "0" : selectedQuantity.ToString(CultureInfo.InvariantCulture);

        bool canDec = !soldOut && selectedQuantity > 1;
        bool canInc = !soldOut && selectedQuantity < maxQty;
        SetStepperButtonVisuals(qtyDecreaseButton, qtyDecreaseBorder, qtyDecreaseIcon, canDec);
        SetStepperButtonVisuals(qtyIncreaseButton, qtyIncreaseBorder, qtyIncreaseIcon, canInc);
        SetPurchaseButtonState(canBuy, totalCost);
    }

    private void RefreshSellFooter()
    {
        int coins = PlayerInventory.Instance != null ? PlayerInventory.Instance.Coins : 0;

        if (inStockOnlyKeyBorder != null)
            inStockOnlyKeyBorder.color = hideEquipped ? AccentCoin : BorderSubtle;
        if (inStockOnlyKeyText != null)
            inStockOnlyKeyText.color = hideEquipped ? AccentCoin : TextPrimary;
        if (inStockOnlyLabel != null)
        {
            inStockOnlyLabel.text = "HIDE EQUIPPED";
            inStockOnlyLabel.color = hideEquipped ? AccentCoin : TextMuted;
        }

        if (selectedSellEntry == null)
        {
            if (selectedNameText != null) selectedNameText.text = "NONE";
            if (afterPurchaseText != null)
            {
                afterPurchaseText.text = "SELECT AN ITEM TO SELL";
                afterPurchaseText.color = TextMuted;
            }
            if (qtyValueText != null) qtyValueText.text = "0";
            SetStepperButtonVisuals(qtyDecreaseButton, qtyDecreaseBorder, qtyDecreaseIcon, false);
            SetStepperButtonVisuals(qtyIncreaseButton, qtyIncreaseBorder, qtyIncreaseIcon, false);
            SetSellButtonState(false, 0);
            if (inspectHintButton != null) inspectHintButton.interactable = false;
            return;
        }

        if (inspectHintButton != null)
            inspectHintButton.interactable = true;

        int maxQty = GetMaxSelectableSellQuantity(selectedSellEntry);
        selectedQuantity = Mathf.Clamp(selectedQuantity, 1, maxQty);
        int totalPayout = selectedSellEntry.unitSellPrice * selectedQuantity;

        string blockReason = null;
        bool canSell = activeStation != null && activeStation.CanSell(selectedSellEntry, out blockReason);

        if (selectedNameText != null)
            selectedNameText.text = selectedSellEntry.GetDisplayName();

        if (afterPurchaseText != null)
        {
            if (!canSell)
            {
                afterPurchaseText.text = string.IsNullOrEmpty(blockReason) ? "CANNOT SELL ITEM" : blockReason;
                afterPurchaseText.color = DangerText;
            }
            else
            {
                int afterCoins = coins + totalPayout;
                afterPurchaseText.text = $"AFTER SALE: {afterCoins.ToString("N0", CultureInfo.InvariantCulture)} CREDITS";
                afterPurchaseText.color = TextSecondary;
            }
        }

        if (qtyValueText != null)
            qtyValueText.text = selectedQuantity.ToString(CultureInfo.InvariantCulture);

        bool canDec = canSell && selectedQuantity > 1;
        bool canInc = canSell && selectedQuantity < maxQty;
        SetStepperButtonVisuals(qtyDecreaseButton, qtyDecreaseBorder, qtyDecreaseIcon, canDec);
        SetStepperButtonVisuals(qtyIncreaseButton, qtyIncreaseBorder, qtyIncreaseIcon, canInc);
        SetSellButtonState(canSell, totalPayout);
    }

    private static int GetMaxSelectableSellQuantity(ShopSellEntry entry)
    {
        if (entry == null || entry.quantity <= 0)
            return 1;

        if (!entry.IsStackableConsumable)
            return 1;

        return Mathf.Max(1, entry.quantity);
    }

    private static int GetMaxSelectableQuantity(ShopListingRuntime listing)
    {
        if (listing == null || listing.IsSoldOut)
            return 1;

        return listing.IsUnlimited ? 99 : Mathf.Max(1, listing.remainingStock);
    }

    private static void SetStepperButtonVisuals(Button btn, Image border, Image icon, bool enabled)
    {
        if (btn != null) btn.interactable = enabled;
        if (border != null) border.color = enabled ? BorderSubtle : BorderDim;
        if (icon != null) icon.color = enabled ? TextPrimary : TextMuted;
    }

    private void SetPurchaseButtonState(bool canBuy, int totalCost)
    {
        if (purchaseButton != null)
            purchaseButton.interactable = canBuy;

        if (purchaseButtonImage != null)
            purchaseButtonImage.color = canBuy ? AccentCoin : BorderSubtle;

        Color contentColor = canBuy ? BgCanvas : TextMuted;
        if (purchaseIcon != null)
        {
            if (buyActionIcon != null)
                purchaseIcon.sprite = buyActionIcon;
            purchaseIcon.color = contentColor;
        }
        if (purchaseLabelText != null)
        {
            purchaseLabelText.text = "BUY";
            purchaseLabelText.color = contentColor;
        }
        if (purchaseCoinIcon != null) purchaseCoinIcon.color = contentColor;
        if (purchaseDivider != null)
            purchaseDivider.color = canBuy ? new Color(BgCanvas.r, BgCanvas.g, BgCanvas.b, 0.302f) : TextMuted;
        if (purchasePriceText != null)
        {
            purchasePriceText.color = contentColor;
            purchasePriceText.text = totalCost.ToString("N0", CultureInfo.InvariantCulture);
        }
    }

    private void SetSellButtonState(bool canSell, int totalPayout)
    {
        if (purchaseButton != null)
            purchaseButton.interactable = canSell;

        if (purchaseButtonImage != null)
            purchaseButtonImage.color = canSell ? AccentCoin : BorderSubtle;

        Color contentColor = canSell ? BgCanvas : TextMuted;
        if (purchaseIcon != null)
        {
            if (sellActionIcon != null)
                purchaseIcon.sprite = sellActionIcon;
            purchaseIcon.color = contentColor;
        }
        if (purchaseLabelText != null)
        {
            purchaseLabelText.text = "SELL";
            purchaseLabelText.color = contentColor;
        }
        if (purchaseCoinIcon != null) purchaseCoinIcon.color = contentColor;
        if (purchaseDivider != null)
            purchaseDivider.color = canSell ? new Color(BgCanvas.r, BgCanvas.g, BgCanvas.b, 0.302f) : TextMuted;
        if (purchasePriceText != null)
        {
            purchasePriceText.color = contentColor;
            purchasePriceText.text = $"+{totalPayout.ToString("N0", CultureInfo.InvariantCulture)}";
        }
    }

    private void ClearSpawnedCards()
    {
        for (int i = 0; i < spawnedCards.Count; i++)
        {
            if (spawnedCards[i] != null)
            {
                spawnedCards[i].SetActive(false);
                Destroy(spawnedCards[i]);
            }
        }
        spawnedCards.Clear();
    }
}
