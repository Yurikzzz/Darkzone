using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Modal UI for selecting a Darkzone sector when interacting with the safezone teleporter.
/// Mirrors the Level Selector Menu template in HUDUI.pen and uses the exact uGUI layout,
/// sprites, typography, palette, and modal scaling of ShopMenu.
/// </summary>
public class ZoneSelectorUI : MonoBehaviour
{
    public static ZoneSelectorUI Instance { get; private set; }

    [Header("Typography")]
    [SerializeField] private TMP_FontAsset monoRegularFont;
    [SerializeField] private TMP_FontAsset monoBoldFont;
    [SerializeField] private TMP_FontAsset sansBoldFont;

    [Header("UI Sprites (Shared with ShopMenu)")]
    [SerializeField] private Sprite rounded4Sprite;
    [SerializeField] private Sprite rounded3Sprite;
    [SerializeField] private Sprite rounded2Sprite;
    [SerializeField] private Sprite rounded1Sprite;
    [SerializeField] private Sprite circleDotSprite;
    [SerializeField] private Sprite crosshairIcon;
    [SerializeField] private Sprite shieldIcon;
    [SerializeField] private Sprite biohazardIcon;

    [Header("Modal Scale (Matches ShopMenu)")]
    [SerializeField] private float modalScale = 1.3182514f;

    // Exact HUDUI.pen Palette (matches ShopUI)
    private static readonly Color BgBackdrop        = new Color(7f / 255f, 8f / 255f, 9f / 255f, 0.85f);
    private static readonly Color BgCanvas          = Hex("#070809");
    private static readonly Color BgInset           = Hex("#090A0C");
    private static readonly Color BgSurface         = Hex("#0F1114");
    private static readonly Color BgBadgeNeutral    = Hex("#15181C");
    private static readonly Color BorderSubtle      = Hex("#23272D");
    private static readonly Color BorderDim         = Hex("#191C21");
    private static readonly Color BorderBadgeMuted  = Hex("#2B3038");
    private static readonly Color TextPrimary       = Hex("#F1F3F5");
    private static readonly Color TextSecondary     = Hex("#8A919A");
    private static readonly Color TextMuted         = Hex("#4F555E");
    private static readonly Color AccentGreen       = Hex("#22C55E");
    private static readonly Color AccentGreenBg     = Hex("#0A2214");
    private static readonly Color AccentGreenBorder = Hex("#166534");
    private static readonly Color DangerRed         = Hex("#EF4444");
    private static readonly Color DangerBg          = Hex("#240E12");
    private static readonly Color DangerBorder      = Hex("#7F1D1D");
    private static readonly Color WarningOrange     = Hex("#F97316");
    private static readonly Color WarningBg         = Hex("#2A140B");
    private static readonly Color WarningBorder     = Hex("#9A3412");

    private class RarityPillWidgets
    {
        public GameObject root;
        public Image borderImage;
        public Image fillImage;
        public Image dotImage;
        public TextMeshProUGUI labelText;
    }

    private class SectorCardWidgets
    {
        public GameObject root;
        public CanvasGroup canvasGroup;
        public Image borderImage;
        public Image fillImage;
        public Image accentBar;
        public Image iconBoxBorder;
        public Image iconImage;
        public TextMeshProUGUI sectorCodeText;
        public Image difficultyBadgeBorder;
        public Image difficultyBadgeFill;
        public TextMeshProUGUI difficultyBadgeText;
        public Image statusBadgeBorder;
        public Image statusBadgeFill;
        public TextMeshProUGUI statusBadgeText;
        public TextMeshProUGUI zoneNameText;
        public TextMeshProUGUI rightSubText;
        public TextMeshProUGUI metadataText;
        public readonly RarityPillWidgets[] rarityPills = new RarityPillWidgets[3];
        public Button button;
    }

    private class DropRowWidgets
    {
        public Image dotImage;
        public TextMeshProUGUI nameText;
        public RectTransform fillRect;
        public Image fillImage;
        public TextMeshProUGUI pctText;
    }

    private GameObject modalRoot;
    private TextMeshProUGUI unlockedTagText;
    private TextMeshProUGUI clearanceValueText;
    private TextMeshProUGUI columnCountText;
    private Transform sectorsListRoot;

    // Briefing panel widgets
    private TextMeshProUGUI briefingTitleText;
    private TextMeshProUGUI briefingStateText;
    private TextMeshProUGUI difficultyValueText;
    private TextMeshProUGUI scalingValueText;
    private TextMeshProUGUI keyNotesText;
    private readonly DropRowWidgets[] dropRows = new DropRowWidgets[LootRarityUtility.TierCount];

    // Footer widgets
    private TextMeshProUGUI selectedNameText;
    private TextMeshProUGUI selectedMetaText;
    private Button deployButton;
    private Image deployButtonImage;
    private Image deployButtonIcon;
    private TextMeshProUGUI deployButtonLabel;

    private readonly List<SectorCardWidgets> cardWidgets = new List<SectorCardWidgets>();
    private readonly List<ZoneTeleporter.ZoneDestinationEntry> currentEntries = new List<ZoneTeleporter.ZoneDestinationEntry>();
    private ZoneTeleporter activeTeleporter;
    private int selectedIndex = -1;
    private int openedFrame = -1;
    private int closedFrame = -1;
    private PlayerMovement playerMovement;

    public bool IsOpen => modalRoot != null && modalRoot.activeSelf;
    public bool WasClosedThisFrame => closedFrame == Time.frameCount;
    public ZoneTeleporter ActiveTeleporter => activeTeleporter;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        EnsureFonts();
        BuildModalHierarchy();

        transform.SetAsLastSibling();
        if (modalRoot != null)
            modalRoot.SetActive(false);
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void Update()
    {
        if (!IsOpen) return;

        if (Time.frameCount > openedFrame && (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.E)))
        {
            Close();
        }
    }

    public void Open(ZoneTeleporter teleporter, List<ZoneTeleporter.ZoneDestinationEntry> entries)
    {
        if (modalRoot == null)
        {
            EnsureFonts();
            BuildModalHierarchy();
        }

        if (LoadoutUI.Instance != null && LoadoutUI.Instance.IsOpen)
            LoadoutUI.Instance.Close();
        if (ShopUI.Instance != null && ShopUI.Instance.IsOpen)
            ShopUI.Instance.Close();

        activeTeleporter = teleporter;
        currentEntries.Clear();
        if (entries != null)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i] != null && entries[i].zoneData != null)
                    currentEntries.Add(entries[i]);
            }
        }

        // Default selection to first unlocked zone (or index 0)
        selectedIndex = -1;
        for (int i = 0; i < currentEntries.Count; i++)
        {
            if (currentEntries[i].zoneData.IsUnlocked)
            {
                selectedIndex = i;
                break;
            }
        }
        if (selectedIndex < 0 && currentEntries.Count > 0)
            selectedIndex = 0;

        RebuildSectorCards();
        RefreshAll();

        transform.SetAsLastSibling();
        modalRoot.SetActive(true);
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(modalRoot.GetComponent<RectTransform>());

        openedFrame = Time.frameCount;
        SetPlayerMovementEnabled(false);
    }

    public void Close()
    {
        if (modalRoot != null)
            modalRoot.SetActive(false);

        closedFrame = Time.frameCount;
        activeTeleporter = null;
        SetPlayerMovementEnabled(true);
    }

    private void SetPlayerMovementEnabled(bool enabled)
    {
        if (playerMovement == null)
        {
            GameObject player = GameObject.FindWithTag("Player");
            if (player != null)
                playerMovement = player.GetComponent<PlayerMovement>();
        }

        if (playerMovement != null)
            playerMovement.CanMove = enabled;
    }

    private void OnSelectCard(int index)
    {
        if (index < 0 || index >= currentEntries.Count)
            return;

        selectedIndex = index;
        RefreshAll();
    }

    private void OnDeployClicked()
    {
        if (selectedIndex < 0 || selectedIndex >= currentEntries.Count)
            return;

        ZoneTeleporter.ZoneDestinationEntry entry = currentEntries[selectedIndex];
        if (entry == null || entry.zoneData == null || !entry.zoneData.IsUnlocked || entry.destination == null)
            return;

        ZoneTeleporter teleporter = activeTeleporter;
        Close();

        if (teleporter != null)
            teleporter.TeleportToZone(entry.zoneData, entry.destination);
    }

    // ── Refresh UI ─────────────────────────────────────────────────────

    private void RebuildSectorCards()
    {
        for (int i = 0; i < cardWidgets.Count; i++)
        {
            if (cardWidgets[i]?.root != null)
                Destroy(cardWidgets[i].root);
        }
        cardWidgets.Clear();

        for (int i = 0; i < currentEntries.Count; i++)
        {
            int capturedIndex = i;
            cardWidgets.Add(CreateSectorCard(sectorsListRoot, capturedIndex));
        }
    }

    private void RefreshAll()
    {
        int totalCount = currentEntries.Count;
        int unlockedCount = 0;
        for (int i = 0; i < totalCount; i++)
        {
            if (currentEntries[i].zoneData != null && currentEntries[i].zoneData.IsUnlocked)
                unlockedCount++;
        }

        if (unlockedTagText != null)
            unlockedTagText.text = $"{unlockedCount} / {totalCount} SECTORS UNLOCKED";

        if (clearanceValueText != null)
        {
            int maskClass = ZoneData.GetEquippedMaskProtectionClass();
            clearanceValueText.text = maskClass > 0 ? $"CLEARANCE CLASS {maskClass}" : "NO MASK EQUIPPED";
        }

        if (columnCountText != null)
            columnCountText.text = $"{totalCount} SECTORS";

        for (int i = 0; i < cardWidgets.Count && i < currentEntries.Count; i++)
        {
            RefreshSectorCard(cardWidgets[i], currentEntries[i].zoneData, i == selectedIndex);
        }

        RefreshBriefingAndFooter();

        if (modalRoot != null && modalRoot.activeInHierarchy)
        {
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(modalRoot.GetComponent<RectTransform>());
        }
    }

    private void RefreshSectorCard(SectorCardWidgets card, ZoneData zone, bool isSelected)
    {
        if (card == null || zone == null) return;

        bool unlocked = zone.IsUnlocked;
        card.canvasGroup.alpha = unlocked ? 1f : 0.78f;

        if (!unlocked)
        {
            card.fillImage.color = BgInset;
            card.borderImage.color = isSelected ? DangerRed : BorderDim;
            card.accentBar.color = isSelected ? DangerRed : BorderSubtle;
            card.iconBoxBorder.color = BorderDim;
            card.iconImage.color = TextMuted;
        }
        else if (isSelected)
        {
            card.fillImage.color = BgSurface;
            card.borderImage.color = AccentGreen;
            card.accentBar.color = AccentGreen;
            card.iconBoxBorder.color = AccentGreenBorder;
            card.iconImage.color = AccentGreen;
        }
        else
        {
            card.fillImage.color = BgSurface;
            card.borderImage.color = BorderSubtle;
            card.accentBar.color = BorderSubtle;
            card.iconBoxBorder.color = BorderSubtle;
            card.iconImage.color = TextSecondary;
        }

        card.iconImage.sprite = GetSectorIcon(zone.tier, unlocked);

        card.sectorCodeText.text = string.IsNullOrWhiteSpace(zone.sectorCode)
            ? $"SECTOR {zone.tier:00}"
            : zone.sectorCode.ToUpperInvariant();

        GetDifficultyColors(zone.tier, unlocked, out Color diffBg, out Color diffBorder, out Color diffText);
        card.difficultyBadgeFill.color = diffBg;
        card.difficultyBadgeBorder.color = diffBorder;
        card.difficultyBadgeText.color = diffText;
        card.difficultyBadgeText.text = string.IsNullOrWhiteSpace(zone.difficultyLabel)
            ? $"TIER {zone.tier}"
            : zone.difficultyLabel.ToUpperInvariant();

        if (unlocked)
        {
            card.statusBadgeFill.color = AccentGreenBg;
            card.statusBadgeBorder.color = AccentGreenBorder;
            card.statusBadgeText.color = AccentGreen;
            card.statusBadgeText.text = "AVAILABLE";
        }
        else
        {
            card.statusBadgeFill.color = DangerBg;
            card.statusBadgeBorder.color = DangerBorder;
            card.statusBadgeText.color = DangerRed;
            card.statusBadgeText.text = "LOCKED";
        }

        card.zoneNameText.text = string.IsNullOrWhiteSpace(zone.zoneName)
            ? $"ZONE {zone.tier}"
            : zone.zoneName.ToUpperInvariant();
        card.zoneNameText.color = unlocked ? TextPrimary : TextSecondary;

        if (unlocked)
        {
            card.rightSubText.text = isSelected ? "SELECTED" : "DEPLOYABLE";
            card.rightSubText.color = isSelected ? AccentGreen : TextSecondary;
        }
        else
        {
            card.rightSubText.text = zone.GetLockRequirementText();
            card.rightSubText.color = DangerRed;
        }

        card.metadataText.text = string.IsNullOrWhiteSpace(zone.metadataSubtitle)
            ? $"TIER {zone.tier}"
            : zone.metadataSubtitle.ToUpperInvariant();
        card.metadataText.color = unlocked ? TextSecondary : TextMuted;

        // Populate top 3 non-zero rarities for this zone as compact pills
        List<LootRarity> topRarities = GetTopRarities(zone, 3);
        for (int i = 0; i < card.rarityPills.Length; i++)
        {
            RarityPillWidgets pill = card.rarityPills[i];
            if (i < topRarities.Count)
            {
                LootRarity r = topRarities[i];
                Color c = LootRarityUtility.GetColor(r);
                pill.root.SetActive(true);
                pill.fillImage.color = LootRarityUtility.GetSubtleBackgroundColor(r, 0.14f);
                pill.borderImage.color = LootRarityUtility.GetSubtleBorderColor(r, 0.45f);
                pill.dotImage.color = c;
                pill.labelText.color = c;
                pill.labelText.text = LootRarityUtility.GetDisplayName(r);
            }
            else
            {
                pill.root.SetActive(false);
            }
        }
    }

    private void RefreshBriefingAndFooter()
    {
        if (selectedIndex < 0 || selectedIndex >= currentEntries.Count)
        {
            briefingTitleText.text = "00 // SECTOR BRIEFING";
            briefingStateText.text = "NO SELECTION";
            briefingStateText.color = TextMuted;
            difficultyValueText.text = "--";
            scalingValueText.text = "--";
            keyNotesText.text = "SELECT A SECTOR TO VIEW INTEL.";
            selectedNameText.text = "NONE";
            selectedMetaText.text = "--";
            SetDeployButtonState(false, "DEPLOY TO SECTOR");
            return;
        }

        ZoneTeleporter.ZoneDestinationEntry entry = currentEntries[selectedIndex];
        ZoneData zone = entry.zoneData;
        bool unlocked = zone.IsUnlocked;
        bool canDeploy = unlocked && entry.destination != null;

        briefingTitleText.text = $"{zone.tier:00} // SECTOR BRIEFING";
        briefingStateText.text = unlocked ? "ACTIVE SELECTION" : "LOCKED SECTOR";
        briefingStateText.color = unlocked ? AccentGreen : DangerRed;

        GetDifficultyColors(zone.tier, unlocked, out _, out _, out Color diffColor);
        difficultyValueText.text = zone.difficultyLabel.ToUpperInvariant();
        difficultyValueText.color = diffColor;

        scalingValueText.text = $"HP {zone.healthMultiplier:0.##}x  •  DMG {zone.damageMultiplier:0.##}x";
        scalingValueText.color = TextPrimary;

        float[] chances = zone.GetNormalizedRarityChances();
        for (int i = 0; i < LootRarityUtility.TierCount; i++)
        {
            LootRarity rarity = (LootRarity)i;
            Color rarityColor = LootRarityUtility.GetColor(rarity);
            float pct = Mathf.Clamp01(chances[i]);

            DropRowWidgets row = dropRows[i];
            row.dotImage.color = rarityColor;
            row.nameText.text = LootRarityUtility.GetDisplayName(rarity);
            row.nameText.color = rarityColor;
            row.fillImage.color = rarityColor;
            row.fillRect.anchorMax = new Vector2(pct, 1f);
            row.pctText.text = $"{Mathf.RoundToInt(pct * 100f)}%";
        }

        if (unlocked)
        {
            keyNotesText.text = $"ENEMY COINS {zone.coinValueMultiplier:0.##}x  •  SPEED {zone.speedMultiplier:0.##}x";
            keyNotesText.color = TextSecondary;
        }
        else
        {
            keyNotesText.text = zone.GetLockRequirementText();
            keyNotesText.color = DangerRed;
        }

        selectedNameText.text = zone.zoneName.ToUpperInvariant();
        selectedMetaText.text = unlocked
            ? $"{zone.difficultyLabel.ToUpperInvariant()}  •  AVAILABLE"
            : $"{zone.difficultyLabel.ToUpperInvariant()}  •  LOCKED";

        string buttonLabel = !unlocked
            ? "SECTOR LOCKED"
            : (entry.destination == null ? "NO SPAWN POINT" : "DEPLOY TO SECTOR");
        SetDeployButtonState(canDeploy, buttonLabel);
    }

    private void SetDeployButtonState(bool interactable, string label)
    {
        if (deployButton != null)
            deployButton.interactable = interactable;

        if (deployButtonImage != null)
            deployButtonImage.color = interactable ? AccentGreen : BorderSubtle;

        if (deployButtonIcon != null)
            deployButtonIcon.color = interactable ? BgCanvas : TextMuted;

        if (deployButtonLabel != null)
        {
            deployButtonLabel.text = label;
            deployButtonLabel.color = interactable ? BgCanvas : TextMuted;
        }
    }

    private Sprite GetSectorIcon(int tier, bool unlocked)
    {
        if (!unlocked) return shieldIcon != null ? shieldIcon : crosshairIcon;
        if (tier >= 3 && biohazardIcon != null) return biohazardIcon;
        if (tier == 2 && crosshairIcon != null) return crosshairIcon;
        return shieldIcon != null ? shieldIcon : crosshairIcon;
    }

    private static List<LootRarity> GetTopRarities(ZoneData zone, int maxCount)
    {
        float[] chances = zone.GetNormalizedRarityChances();
        List<int> indices = new List<int>();
        for (int i = 0; i < chances.Length; i++)
        {
            if (chances[i] > 0.005f)
                indices.Add(i);
        }

        // Prefer the highest-tier rarities available in this zone (up to maxCount), sorted ascending
        if (indices.Count > maxCount)
            indices.RemoveRange(0, indices.Count - maxCount);

        List<LootRarity> result = new List<LootRarity>(indices.Count);
        for (int i = 0; i < indices.Count; i++)
            result.Add((LootRarity)indices[i]);
        return result;
    }

    private static void GetDifficultyColors(int tier, bool unlocked, out Color bg, out Color border, out Color text)
    {
        if (!unlocked || tier >= 4)
        {
            bg = DangerBg;
            border = DangerBorder;
            text = DangerRed;
        }
        else if (tier == 3)
        {
            bg = WarningBg;
            border = WarningBorder;
            text = WarningOrange;
        }
        else if (tier == 2)
        {
            bg = AccentGreenBg;
            border = AccentGreenBorder;
            text = AccentGreen;
        }
        else
        {
            bg = BgBadgeNeutral;
            border = BorderBadgeMuted;
            text = TextSecondary;
        }
    }

    // ── Procedural uGUI Builder (Matches ShopMenu layout architecture) ──

    private void EnsureFonts()
    {
        if (monoRegularFont == null)
            monoRegularFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/JetBrainsMono-Regular SDF");
        if (monoBoldFont == null)
            monoBoldFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/JetBrainsMono-SemiBold SDF");
        if (sansBoldFont == null)
            sansBoldFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/Inter-SemiBold SDF");

        if (monoBoldFont == null) monoBoldFont = monoRegularFont;
        if (sansBoldFont == null) sansBoldFont = monoBoldFont;
    }

    private void BuildModalHierarchy()
    {
        if (modalRoot != null)
            Destroy(modalRoot);

        // Full-screen dim backdrop (exact match to ShopMenu/ModalRoot)
        modalRoot = CreateUIObject("ModalRoot", transform);
        RectTransform rootRt = modalRoot.GetComponent<RectTransform>();
        StretchFill(rootRt);
        rootRt.localScale = Vector3.one * modalScale;

        Image backdrop = modalRoot.AddComponent<Image>();
        backdrop.color = BgBackdrop;
        backdrop.raycastTarget = true;

        // WindowBorder (1042x582) -> Window (1040x580) exact match to ShopMenu
        GameObject windowBorder = CreateUIObject("WindowBorder", modalRoot.transform);
        RectTransform wbRt = windowBorder.GetComponent<RectTransform>();
        wbRt.anchorMin = new Vector2(0.5f, 0.5f);
        wbRt.anchorMax = new Vector2(0.5f, 0.5f);
        wbRt.pivot = new Vector2(0.5f, 0.5f);
        wbRt.sizeDelta = new Vector2(1042f, 582f);
        ApplyImage(windowBorder, BorderSubtle, rounded4Sprite);

        GameObject window = CreateUIObject("Window", windowBorder.transform);
        StretchInset(window.GetComponent<RectTransform>(), 1f);
        ApplyImage(window, BgSurface, rounded4Sprite);

        VerticalLayoutGroup windowVlg = window.AddComponent<VerticalLayoutGroup>();
        windowVlg.padding = new RectOffset(0, 0, 0, 0);
        windowVlg.spacing = 0f;
        windowVlg.childAlignment = TextAnchor.UpperLeft;
        windowVlg.childControlWidth = true;
        windowVlg.childControlHeight = true;
        windowVlg.childForceExpandWidth = false;
        windowVlg.childForceExpandHeight = false;

        BuildHeader(window.transform);
        CreateDivider(window.transform);
        BuildBody(window.transform);
        CreateDivider(window.transform);
        BuildFooter(window.transform);
    }

    private void BuildHeader(Transform parent)
    {
        GameObject header = CreateUIObject("LevelHeader", parent);
        header.AddComponent<Image>().color = BgInset;
        AddLayout(header, -1f, 54f, 1f, 0f);

        HorizontalLayoutGroup hlg = header.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(20, 20, 12, 12);
        hlg.spacing = 16f;
        hlg.childAlignment = TextAnchor.MiddleLeft;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        // HeaderLeft (fills remaining width)
        GameObject left = CreateUIObject("HeaderLeft", header.transform);
        AddLayout(left, 0f, -1f, 1f, 1f);
        HorizontalLayoutGroup leftHlg = left.AddComponent<HorizontalLayoutGroup>();
        leftHlg.spacing = 10f;
        leftHlg.childAlignment = TextAnchor.MiddleLeft;
        leftHlg.childControlWidth = true;
        leftHlg.childControlHeight = true;
        leftHlg.childForceExpandWidth = false;
        leftHlg.childForceExpandHeight = false;

        GameObject dot = CreateUIObject("LiveDot", left.transform);
        ApplyImage(dot, AccentGreen, circleDotSprite, false);
        AddLayout(dot, 6f, 6f, 0f, 0f);

        TextMeshProUGUI title = CreateText("MenuTitle", left.transform, "DEPLOYMENT // SECTOR SELECT", 12, monoBoldFont, TextPrimary, 20f, -1f, 0f);
        title.characterSpacing = 1.2f;

        // Unlocked Tag Pill (auto-sized via HLG on outer + ignoreLayout Fill child)
        GameObject unlockedPill = CreateAutoPill("UnlockedTag", left.transform, AccentGreenBg, AccentGreenBorder, rounded3Sprite, 8, 3, 20f, out _, out _);
        unlockedTagText = CreateText("UnlockedLabel", unlockedPill.transform, "3 / 4 SECTORS UNLOCKED", 9, monoBoldFont, AccentGreen, 14f, -1f, 0f);
        unlockedTagText.characterSpacing = 0.8f;

        // HeaderRight
        GameObject right = CreateUIObject("HeaderRight", header.transform);
        AddLayout(right, -1f, -1f, 0f, 1f);
        HorizontalLayoutGroup rightHlg = right.AddComponent<HorizontalLayoutGroup>();
        rightHlg.spacing = 16f;
        rightHlg.childAlignment = TextAnchor.MiddleRight;
        rightHlg.childControlWidth = true;
        rightHlg.childControlHeight = true;
        rightHlg.childForceExpandWidth = false;
        rightHlg.childForceExpandHeight = false;

        // Clearance Pill
        GameObject clearancePill = CreateAutoPill("ClearancePill", right.transform, BgSurface, BorderSubtle, rounded3Sprite, 10, 4, 26f, out _, out _, 8f);
        if (shieldIcon != null)
        {
            GameObject iconObj = CreateUIObject("ClearanceIcon", clearancePill.transform);
            ApplyImage(iconObj, AccentGreen, shieldIcon, false);
            AddLayout(iconObj, 12f, 12f, 0f, 0f);
        }
        clearanceValueText = CreateText("ClearanceLevel", clearancePill.transform, "CLEARANCE CLASS 3", 10, monoBoldFont, TextPrimary, 14f, -1f, 0f);

        // Close Hint Button (exact match to ShopHeader/CloseHintButton)
        GameObject closeBtnObj = CreateUIObject("CloseHintButton", right.transform);
        Image closeHit = closeBtnObj.AddComponent<Image>();
        closeHit.color = new Color(1f, 1f, 1f, 0f);
        AddLayout(closeBtnObj, -1f, 26f, 0f, 0f);

        HorizontalLayoutGroup closeHlg = closeBtnObj.AddComponent<HorizontalLayoutGroup>();
        closeHlg.padding = new RectOffset(4, 4, 2, 2);
        closeHlg.spacing = 6f;
        closeHlg.childAlignment = TextAnchor.MiddleCenter;
        closeHlg.childControlWidth = true;
        closeHlg.childControlHeight = true;
        closeHlg.childForceExpandWidth = false;
        closeHlg.childForceExpandHeight = false;

        Button closeBtn = closeBtnObj.AddComponent<Button>();
        closeBtn.transition = Selectable.Transition.None;
        closeBtn.onClick.AddListener(Close);

        GameObject escPill = CreateAutoPill("EscKeyBox", closeBtnObj.transform, BgSurface, BorderSubtle, rounded3Sprite, 7, 3, 20f, out _, out _);
        CreateText("EscKey", escPill.transform, "ESC", 9, monoBoldFont, TextPrimary, 12f, -1f, 0f);
        CreateText("CloseLabel", closeBtnObj.transform, "CLOSE", 9, monoRegularFont, TextMuted, 14f, -1f, 0f);
    }

    private void BuildBody(Transform parent)
    {
        GameObject body = CreateUIObject("LevelBody", parent);
        AddLayout(body, 0f, 0f, 1f, 1f);

        HorizontalLayoutGroup hlg = body.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(20, 20, 18, 18);
        hlg.spacing = 16f;
        hlg.childAlignment = TextAnchor.UpperLeft;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        // Left: Sectors Column (flexible width, fills remaining ~588px)
        GameObject sectorsCol = CreateUIObject("SectorsColumn", body.transform);
        ApplyImage(sectorsCol, BorderDim, rounded4Sprite);
        AddLayout(sectorsCol, 0f, 0f, 1f, 1f);

        GameObject sectorsFill = CreateUIObject("Fill", sectorsCol.transform);
        StretchInset(sectorsFill.GetComponent<RectTransform>(), 1f);
        ApplyImage(sectorsFill, BgInset, rounded4Sprite);

        VerticalLayoutGroup leftVlg = sectorsFill.AddComponent<VerticalLayoutGroup>();
        leftVlg.padding = new RectOffset(12, 12, 12, 12);
        leftVlg.spacing = 10f;
        leftVlg.childAlignment = TextAnchor.UpperLeft;
        leftVlg.childControlWidth = true;
        leftVlg.childControlHeight = true;
        leftVlg.childForceExpandWidth = false;
        leftVlg.childForceExpandHeight = false;

        // Column Header
        GameObject colHeader = CreateUIObject("ColumnHeader", sectorsFill.transform);
        AddLayout(colHeader, 0f, 18f, 1f, 0f);
        HorizontalLayoutGroup colHlg = colHeader.AddComponent<HorizontalLayoutGroup>();
        colHlg.padding = new RectOffset(2, 2, 0, 2);
        colHlg.spacing = 8f;
        colHlg.childAlignment = TextAnchor.MiddleLeft;
        colHlg.childControlWidth = true;
        colHlg.childControlHeight = true;
        colHlg.childForceExpandWidth = false;
        colHlg.childForceExpandHeight = false;

        if (crosshairIcon != null)
        {
            GameObject colIcon = CreateUIObject("ColumnIcon", colHeader.transform);
            ApplyImage(colIcon, AccentGreen, crosshairIcon, false);
            AddLayout(colIcon, 13f, 13f, 0f, 0f);
        }
        CreateText("ColumnTitle", colHeader.transform, "01 // DEPLOYMENT SECTORS", 10, monoBoldFont, TextPrimary, 16f, 0f, 1f);
        columnCountText = CreateText("ColumnCount", colHeader.transform, "4 SECTORS", 9, monoRegularFont, TextMuted, 16f, -1f, 0f);
        columnCountText.alignment = TextAlignmentOptions.Right;

        // Stages List (4 equal-height cards)
        GameObject stagesList = CreateUIObject("StagesList", sectorsFill.transform);
        AddLayout(stagesList, 0f, 0f, 1f, 1f);
        VerticalLayoutGroup stagesVlg = stagesList.AddComponent<VerticalLayoutGroup>();
        stagesVlg.spacing = 8f;
        stagesVlg.childAlignment = TextAnchor.UpperLeft;
        stagesVlg.childControlWidth = true;
        stagesVlg.childControlHeight = true;
        stagesVlg.childForceExpandWidth = false;
        stagesVlg.childForceExpandHeight = false;
        sectorsListRoot = stagesList.transform;

        // Right: Briefing Panel (fixed 396px width per HUDUI.pen)
        GameObject briefingCol = CreateUIObject("BriefingPanel", body.transform);
        ApplyImage(briefingCol, BorderDim, rounded4Sprite);
        AddLayout(briefingCol, 396f, 0f, 0f, 1f);

        GameObject briefingFill = CreateUIObject("Fill", briefingCol.transform);
        StretchInset(briefingFill.GetComponent<RectTransform>(), 1f);
        ApplyImage(briefingFill, BgInset, rounded4Sprite);

        VerticalLayoutGroup rightVlg = briefingFill.AddComponent<VerticalLayoutGroup>();
        rightVlg.padding = new RectOffset(12, 12, 12, 12);
        rightVlg.spacing = 12f;
        rightVlg.childAlignment = TextAnchor.UpperLeft;
        rightVlg.childControlWidth = true;
        rightVlg.childControlHeight = true;
        rightVlg.childForceExpandWidth = false;
        rightVlg.childForceExpandHeight = false;

        BuildBriefingPanel(briefingFill.transform);
    }

    private void BuildBriefingPanel(Transform parent)
    {
        // Briefing Header
        GameObject header = CreateUIObject("BriefingHeader", parent);
        AddLayout(header, 0f, 18f, 1f, 0f);
        HorizontalLayoutGroup hlg = header.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(2, 2, 0, 2);
        hlg.spacing = 8f;
        hlg.childAlignment = TextAnchor.MiddleLeft;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        if (biohazardIcon != null)
        {
            GameObject icon = CreateUIObject("BriefingIcon", header.transform);
            ApplyImage(icon, AccentGreen, biohazardIcon, false);
            AddLayout(icon, 13f, 13f, 0f, 0f);
        }
        briefingTitleText = CreateText("BriefingTitle", header.transform, "01 // SECTOR BRIEFING", 10, monoBoldFont, TextPrimary, 16f, 0f, 1f);
        briefingStateText = CreateText("BriefingState", header.transform, "ACTIVE SELECTION", 9, monoBoldFont, AccentGreen, 16f, -1f, 0f);
        briefingStateText.alignment = TextAlignmentOptions.Right;

        // Mission Stats Row (2 side-by-side stat cards)
        GameObject statsRow = CreateUIObject("MissionStatsRow", parent);
        AddLayout(statsRow, 0f, 54f, 1f, 0f);
        HorizontalLayoutGroup statsHlg = statsRow.AddComponent<HorizontalLayoutGroup>();
        statsHlg.spacing = 8f;
        statsHlg.childAlignment = TextAnchor.MiddleLeft;
        statsHlg.childControlWidth = true;
        statsHlg.childControlHeight = true;
        statsHlg.childForceExpandWidth = false;
        statsHlg.childForceExpandHeight = false;

        difficultyValueText = CreateStatBox(statsRow.transform, "DIFFICULTY", "STANDARD", AccentGreen);
        scalingValueText = CreateStatBox(statsRow.transform, "THREAT SCALING", "HP 1x • DMG 1x", TextPrimary);

        // Loot Drop Table (fills remaining height)
        GameObject lootBorder = CreateUIObject("LootDropTable", parent);
        ApplyImage(lootBorder, BorderSubtle, rounded4Sprite);
        AddLayout(lootBorder, 0f, 0f, 1f, 1f);

        GameObject lootFill = CreateUIObject("Fill", lootBorder.transform);
        StretchInset(lootFill.GetComponent<RectTransform>(), 1f);
        ApplyImage(lootFill, BgSurface, rounded4Sprite);

        VerticalLayoutGroup lootVlg = lootFill.AddComponent<VerticalLayoutGroup>();
        lootVlg.padding = new RectOffset(14, 14, 14, 14);
        lootVlg.spacing = 12f;
        lootVlg.childAlignment = TextAnchor.UpperLeft;
        lootVlg.childControlWidth = true;
        lootVlg.childControlHeight = true;
        lootVlg.childForceExpandWidth = false;
        lootVlg.childForceExpandHeight = false;

        // Loot Header
        GameObject lootHeader = CreateUIObject("LootHeader", lootFill.transform);
        AddLayout(lootHeader, 0f, 16f, 1f, 0f);
        HorizontalLayoutGroup lootHeaderHlg = lootHeader.AddComponent<HorizontalLayoutGroup>();
        lootHeaderHlg.spacing = 8f;
        lootHeaderHlg.childAlignment = TextAnchor.MiddleLeft;
        lootHeaderHlg.childControlWidth = true;
        lootHeaderHlg.childControlHeight = true;
        lootHeaderHlg.childForceExpandWidth = false;
        lootHeaderHlg.childForceExpandHeight = false;

        CreateText("LootTitle", lootHeader.transform, "CHEST DROP TABLE", 9, monoBoldFont, TextMuted, 16f, 0f, 1f);
        TextMeshProUGUI note = CreateText("LootNote", lootHeader.transform, "RARITY ODDS", 8, monoBoldFont, AccentGreen, 16f, -1f, 0f);
        note.alignment = TextAlignmentOptions.Right;

        // 5 Rarity Rows
        for (int i = 0; i < LootRarityUtility.TierCount; i++)
        {
            dropRows[i] = CreateDropRow(lootFill.transform, (LootRarity)i);
        }

        // Spacer pushing KeyNotes to bottom
        GameObject spacer = CreateUIObject("Spacer", lootFill.transform);
        AddLayout(spacer, 0f, 0f, 1f, 1f);

        CreateDivider(lootFill.transform);

        keyNotesText = CreateText("KeyNotes", lootFill.transform, "ENEMY COINS 1x  •  SPEED 1x", 9, monoRegularFont, TextSecondary, 16f, 0f, 1f);
    }

    private TextMeshProUGUI CreateStatBox(Transform parent, string label, string initialValue, Color valueColor)
    {
        GameObject border = CreateUIObject("Stat_" + label, parent);
        ApplyImage(border, BorderSubtle, rounded3Sprite);
        AddLayout(border, 0f, 0f, 1f, 1f);

        GameObject fill = CreateUIObject("Fill", border.transform);
        StretchInset(fill.GetComponent<RectTransform>(), 1f);
        ApplyImage(fill, BgSurface, rounded3Sprite);

        VerticalLayoutGroup vlg = fill.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(10, 10, 8, 8);
        vlg.spacing = 4f;
        vlg.childAlignment = TextAnchor.MiddleLeft;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = false;
        vlg.childForceExpandHeight = false;

        CreateText("Label", fill.transform, label, 8, monoRegularFont, TextMuted, 12f, 0f, 1f);
        return CreateText("Value", fill.transform, initialValue, 11, monoBoldFont, valueColor, 18f, 0f, 1f);
    }

    private DropRowWidgets CreateDropRow(Transform parent, LootRarity rarity)
    {
        DropRowWidgets row = new DropRowWidgets();

        GameObject rowObj = CreateUIObject("Drop_" + rarity, parent);
        AddLayout(rowObj, 0f, 22f, 1f, 0f);
        HorizontalLayoutGroup hlg = rowObj.AddComponent<HorizontalLayoutGroup>();
        hlg.spacing = 8f;
        hlg.childAlignment = TextAnchor.MiddleLeft;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        GameObject dot = CreateUIObject("Dot", rowObj.transform);
        row.dotImage = ApplyImage(dot, LootRarityUtility.GetColor(rarity), circleDotSprite, false);
        AddLayout(dot, 6f, 6f, 0f, 0f);

        row.nameText = CreateText("Name", rowObj.transform, LootRarityUtility.GetDisplayName(rarity), 9, monoBoldFont, LootRarityUtility.GetColor(rarity), 16f, 76f, 0f);

        // Progress Track
        GameObject track = CreateUIObject("Track", rowObj.transform);
        ApplyImage(track, BgInset, rounded2Sprite);
        AddLayout(track, 0f, 5f, 1f, 0f);

        GameObject fill = CreateUIObject("Fill", track.transform);
        row.fillImage = ApplyImage(fill, LootRarityUtility.GetColor(rarity), rounded2Sprite);
        row.fillRect = fill.GetComponent<RectTransform>();
        row.fillRect.anchorMin = Vector2.zero;
        row.fillRect.anchorMax = new Vector2(0.5f, 1f);
        row.fillRect.offsetMin = Vector2.zero;
        row.fillRect.offsetMax = Vector2.zero;

        row.pctText = CreateText("Pct", rowObj.transform, "0%", 9, monoBoldFont, TextPrimary, 16f, 34f, 0f);
        row.pctText.alignment = TextAlignmentOptions.Right;

        return row;
    }

    private SectorCardWidgets CreateSectorCard(Transform parent, int index)
    {
        SectorCardWidgets card = new SectorCardWidgets();

        // Outer border (fills width & shares height equally across the 4 cards)
        GameObject borderObj = CreateUIObject($"SectorCard_{index + 1}", parent);
        card.root = borderObj;
        card.canvasGroup = borderObj.AddComponent<CanvasGroup>();
        card.borderImage = ApplyImage(borderObj, BorderSubtle, rounded4Sprite);
        AddLayout(borderObj, 0f, 0f, 1f, 1f);

        card.button = borderObj.AddComponent<Button>();
        card.button.transition = Selectable.Transition.None;
        card.button.onClick.AddListener(() => OnSelectCard(index));

        // Inner fill
        GameObject fillObj = CreateUIObject("Fill", borderObj.transform);
        StretchInset(fillObj.GetComponent<RectTransform>(), 1f);
        card.fillImage = ApplyImage(fillObj, BgSurface, rounded4Sprite);

        HorizontalLayoutGroup cardHlg = fillObj.AddComponent<HorizontalLayoutGroup>();
        cardHlg.padding = new RectOffset(12, 14, 10, 10);
        cardHlg.spacing = 12f;
        cardHlg.childAlignment = TextAnchor.MiddleLeft;
        cardHlg.childControlWidth = true;
        cardHlg.childControlHeight = true;
        cardHlg.childForceExpandWidth = false;
        cardHlg.childForceExpandHeight = false;

        // 1. Active vertical accent bar (2x64 per HUDUI.pen)
        GameObject bar = CreateUIObject("ActiveBar", fillObj.transform);
        card.accentBar = ApplyImage(bar, BorderSubtle, rounded1Sprite);
        AddLayout(bar, 2f, 64f, 0f, 0f);

        // 2. Stage Icon Box (44x44 per HUDUI.pen)
        GameObject iconBorder = CreateUIObject("StageIconBox", fillObj.transform);
        card.iconBoxBorder = ApplyImage(iconBorder, BorderSubtle, rounded3Sprite);
        AddLayout(iconBorder, 44f, 44f, 0f, 0f);

        GameObject iconFill = CreateUIObject("Fill", iconBorder.transform);
        StretchInset(iconFill.GetComponent<RectTransform>(), 1f);
        ApplyImage(iconFill, BgInset, rounded3Sprite);

        GameObject iconObj = CreateUIObject("Icon", iconFill.transform);
        RectTransform iconRt = iconObj.GetComponent<RectTransform>();
        iconRt.anchorMin = new Vector2(0.5f, 0.5f);
        iconRt.anchorMax = new Vector2(0.5f, 0.5f);
        iconRt.sizeDelta = new Vector2(18f, 18f);
        card.iconImage = ApplyImage(iconObj, TextSecondary, crosshairIcon, false);

        // 3. Stage Info Column (fills remaining width)
        GameObject info = CreateUIObject("StageInfo", fillObj.transform);
        AddLayout(info, 0f, 0f, 1f, 1f);
        VerticalLayoutGroup infoVlg = info.AddComponent<VerticalLayoutGroup>();
        infoVlg.spacing = 4f;
        infoVlg.childAlignment = TextAnchor.MiddleLeft;
        infoVlg.childControlWidth = true;
        infoVlg.childControlHeight = true;
        infoVlg.childForceExpandWidth = false;
        infoVlg.childForceExpandHeight = false;

        // Row 1: Sector code + Difficulty pill + Status pill
        GameObject row1 = CreateUIObject("TopRow", info.transform);
        AddLayout(row1, 0f, 18f, 1f, 0f);
        HorizontalLayoutGroup r1Hlg = row1.AddComponent<HorizontalLayoutGroup>();
        r1Hlg.spacing = 6f;
        r1Hlg.childAlignment = TextAnchor.MiddleLeft;
        r1Hlg.childControlWidth = true;
        r1Hlg.childControlHeight = true;
        r1Hlg.childForceExpandWidth = false;
        r1Hlg.childForceExpandHeight = false;

        card.sectorCodeText = CreateText("SectorCode", row1.transform, "SECTOR 01 // RESIDENTIAL", 9, monoRegularFont, TextMuted, 14f, 0f, 1f);

        GameObject diffPill = CreateAutoPill("DiffBadge", row1.transform, BgBadgeNeutral, BorderBadgeMuted, rounded2Sprite, 6, 2, 17f, out card.difficultyBadgeBorder, out card.difficultyBadgeFill);
        card.difficultyBadgeText = CreateText("Label", diffPill.transform, "STANDARD", 8, monoBoldFont, TextSecondary, 12f, -1f, 0f);

        GameObject statusPill = CreateAutoPill("StatusBadge", row1.transform, AccentGreenBg, AccentGreenBorder, rounded2Sprite, 6, 2, 17f, out card.statusBadgeBorder, out card.statusBadgeFill);
        card.statusBadgeText = CreateText("Label", statusPill.transform, "AVAILABLE", 8, monoBoldFont, AccentGreen, 12f, -1f, 0f);

        // Row 2: Zone Name + Sub Status
        GameObject row2 = CreateUIObject("MidRow", info.transform);
        AddLayout(row2, 0f, 22f, 1f, 0f);
        HorizontalLayoutGroup r2Hlg = row2.AddComponent<HorizontalLayoutGroup>();
        r2Hlg.spacing = 8f;
        r2Hlg.childAlignment = TextAnchor.MiddleLeft;
        r2Hlg.childControlWidth = true;
        r2Hlg.childControlHeight = true;
        r2Hlg.childForceExpandWidth = false;
        r2Hlg.childForceExpandHeight = false;

        card.zoneNameText = CreateText("ZoneName", row2.transform, "FOURTH STREET", 14, sansBoldFont, TextPrimary, 20f, 0f, 1f);
        card.rightSubText = CreateText("SubStatus", row2.transform, "DEPLOYABLE", 9, monoBoldFont, TextSecondary, 16f, -1f, 0f);
        card.rightSubText.alignment = TextAlignmentOptions.Right;

        // Row 3: Metadata + Loot Rarity Pills
        GameObject row3 = CreateUIObject("BotRow", info.transform);
        AddLayout(row3, 0f, 18f, 1f, 0f);
        HorizontalLayoutGroup r3Hlg = row3.AddComponent<HorizontalLayoutGroup>();
        r3Hlg.spacing = 6f;
        r3Hlg.childAlignment = TextAnchor.MiddleLeft;
        r3Hlg.childControlWidth = true;
        r3Hlg.childControlHeight = true;
        r3Hlg.childForceExpandWidth = false;
        r3Hlg.childForceExpandHeight = false;

        card.metadataText = CreateText("Metadata", row3.transform, "1.2 KM²  •  REC. CLASS 1", 9, monoRegularFont, TextSecondary, 14f, 0f, 1f);

        GameObject pillsGroup = CreateUIObject("LootRarities", row3.transform);
        AddLayout(pillsGroup, -1f, 17f, 0f, 0f);
        HorizontalLayoutGroup pillsHlg = pillsGroup.AddComponent<HorizontalLayoutGroup>();
        pillsHlg.spacing = 4f;
        pillsHlg.childAlignment = TextAnchor.MiddleRight;
        pillsHlg.childControlWidth = true;
        pillsHlg.childControlHeight = true;
        pillsHlg.childForceExpandWidth = false;
        pillsHlg.childForceExpandHeight = false;

        for (int i = 0; i < card.rarityPills.Length; i++)
        {
            RarityPillWidgets rp = new RarityPillWidgets();
            rp.root = CreateAutoPill($"Rarity_{i + 1}", pillsGroup.transform, BgBadgeNeutral, BorderBadgeMuted, rounded2Sprite, 5, 2, 16f, out rp.borderImage, out rp.fillImage, 4f);
            GameObject rDot = CreateUIObject("Dot", rp.root.transform);
            rp.dotImage = ApplyImage(rDot, TextSecondary, circleDotSprite, false);
            AddLayout(rDot, 4f, 4f, 0f, 0f);
            rp.labelText = CreateText("Label", rp.root.transform, "COMMON", 8, monoBoldFont, TextSecondary, 11f, -1f, 0f);
            card.rarityPills[i] = rp;
        }

        return card;
    }

    private void BuildFooter(Transform parent)
    {
        GameObject footer = CreateUIObject("LevelFooter", parent);
        footer.AddComponent<Image>().color = BgInset;
        AddLayout(footer, -1f, 56f, 1f, 0f);

        HorizontalLayoutGroup hlg = footer.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(20, 20, 12, 12);
        hlg.spacing = 12f;
        hlg.childAlignment = TextAnchor.MiddleLeft;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        // Selection Summary (fills remaining width)
        GameObject summary = CreateUIObject("SelectionSummary", footer.transform);
        AddLayout(summary, 0f, -1f, 1f, 1f);
        HorizontalLayoutGroup sumHlg = summary.AddComponent<HorizontalLayoutGroup>();
        sumHlg.spacing = 10f;
        sumHlg.childAlignment = TextAnchor.MiddleLeft;
        sumHlg.childControlWidth = true;
        sumHlg.childControlHeight = true;
        sumHlg.childForceExpandWidth = false;
        sumHlg.childForceExpandHeight = false;

        CreateText("SelectedLabel", summary.transform, "SELECTED", 9, monoRegularFont, TextMuted, 16f, -1f, 0f);
        selectedNameText = CreateText("SelectedName", summary.transform, "FOURTH STREET", 10, monoBoldFont, TextPrimary, 16f, -1f, 0f);
        CreateText("FooterDot", summary.transform, "•", 10, monoRegularFont, TextMuted, 16f, -1f, 0f);
        selectedMetaText = CreateText("SelectedMeta", summary.transform, "STANDARD  •  AVAILABLE", 9, monoRegularFont, TextSecondary, 16f, 0f, 1f);

        // Deploy Button (matches ShopFooter/PurchaseButton)
        GameObject deployObj = CreateUIObject("DeployButton", footer.transform);
        deployButtonImage = ApplyImage(deployObj, AccentGreen, rounded4Sprite);
        deployButton = deployObj.AddComponent<Button>();
        deployButton.onClick.AddListener(OnDeployClicked);
        AddLayout(deployObj, -1f, 32f, 0f, 0f);

        HorizontalLayoutGroup btnHlg = deployObj.AddComponent<HorizontalLayoutGroup>();
        btnHlg.padding = new RectOffset(16, 16, 8, 8);
        btnHlg.spacing = 8f;
        btnHlg.childAlignment = TextAnchor.MiddleCenter;
        btnHlg.childControlWidth = true;
        btnHlg.childControlHeight = true;
        btnHlg.childForceExpandWidth = false;
        btnHlg.childForceExpandHeight = false;

        if (crosshairIcon != null)
        {
            GameObject iconObj = CreateUIObject("DeployIcon", deployObj.transform);
            deployButtonIcon = ApplyImage(iconObj, BgCanvas, crosshairIcon, false);
            AddLayout(iconObj, 13f, 13f, 0f, 0f);
        }

        deployButtonLabel = CreateText("DeployLabel", deployObj.transform, "DEPLOY TO SECTOR", 10, monoBoldFont, BgCanvas, 15f, -1f, 0f);
        deployButtonLabel.characterSpacing = 1f;
    }

    // ── uGUI Helpers (ShopMenu-compatible) ─────────────────────────────

    /// <summary>
    /// Creates an auto-sizing bordered pill where the outer object holds the border image and HLG,
    /// and a child "Fill" with ignoreLayout=true provides the 1px-inset background color.
    /// </summary>
    private GameObject CreateAutoPill(
        string name, Transform parent, Color fillColor, Color borderColor, Sprite sprite,
        int padH, int padV, float preferredHeight, out Image borderImage, out Image fillImage, float spacing = 0f)
    {
        GameObject outer = CreateUIObject(name, parent);
        borderImage = ApplyImage(outer, borderColor, sprite);
        AddLayout(outer, -1f, preferredHeight, 0f, 0f);

        HorizontalLayoutGroup hlg = outer.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(padH, padH, padV, padV);
        hlg.spacing = spacing;
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        GameObject fill = CreateUIObject("Fill", outer.transform);
        StretchInset(fill.GetComponent<RectTransform>(), 1f);
        fillImage = ApplyImage(fill, fillColor, sprite);
        fillImage.raycastTarget = false;
        LayoutElement fillLe = fill.AddComponent<LayoutElement>();
        fillLe.ignoreLayout = true;

        return outer;
    }

    private GameObject CreateUIObject(string name, Transform parent)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform));
        obj.transform.SetParent(parent, false);
        return obj;
    }

    private Image ApplyImage(GameObject obj, Color color, Sprite sprite, bool sliced = true)
    {
        Image img = obj.AddComponent<Image>();
        img.color = color;
        if (sprite != null)
        {
            img.sprite = sprite;
            img.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
        }
        return img;
    }

    private void CreateDivider(Transform parent)
    {
        GameObject div = CreateUIObject("Divider", parent);
        div.AddComponent<Image>().color = BorderSubtle;
        AddLayout(div, -1f, 1f, 1f, 0f);
    }

    private TextMeshProUGUI CreateText(
        string name, Transform parent, string content, float fontSize, TMP_FontAsset font, Color color,
        float preferredHeight, float preferredWidth, float flexibleWidth)
    {
        GameObject obj = CreateUIObject(name, parent);
        TextMeshProUGUI tmp = obj.AddComponent<TextMeshProUGUI>();
        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.alignment = TextAlignmentOptions.Left;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Ellipsis;
        tmp.raycastTarget = false;

        if (font != null)
            tmp.font = font;

        AddLayout(obj, preferredWidth, preferredHeight, flexibleWidth, 0f);
        return tmp;
    }

    private static LayoutElement AddLayout(GameObject obj, float prefW, float prefH, float flexW, float flexH)
    {
        LayoutElement le = obj.AddComponent<LayoutElement>();
        le.preferredWidth = prefW;
        le.preferredHeight = prefH;
        le.flexibleWidth = flexW;
        le.flexibleHeight = flexH;
        return le;
    }

    private static void StretchFill(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private static void StretchInset(RectTransform rt, float inset)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(inset, inset);
        rt.offsetMax = new Vector2(-inset, -inset);
    }

    private static Color Hex(string hex)
    {
        return ColorUtility.TryParseHtmlString(hex, out Color color) ? color : Color.white;
    }
}
