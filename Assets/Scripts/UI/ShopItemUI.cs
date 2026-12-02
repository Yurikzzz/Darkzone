using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// UI card representing a single item listing inside one of the ShopMenu columns.
/// Supports left-click selection and right-click inspection.
/// </summary>
public class ShopItemUI : MonoBehaviour, IPointerClickHandler
{
    [Header("Card Chrome")]
    [SerializeField] private Image borderImage;
    [SerializeField] private Image fillImage;
    [SerializeField] private Image activeBarImage;
    [SerializeField] private Image iconBoxBorderImage;
    [SerializeField] private Image iconBoxFillImage;
    [SerializeField] private Image iconImage;
    [SerializeField] private CanvasGroup canvasGroup;

    [Header("Text Elements")]
    [SerializeField] private TextMeshProUGUI categoryText;
    [SerializeField] private TextMeshProUGUI stockText;
    [SerializeField] private TextMeshProUGUI nameText;
    [SerializeField] private RarityBarUI rarityBar;
    [SerializeField] private TextMeshProUGUI metaText;
    [SerializeField] private Image coinIconImage;
    [SerializeField] private TextMeshProUGUI priceText;

    // Exact HUDUI.pen Palette
    private static readonly Color BgSurface = Hex("#0F1114");
    private static readonly Color BgInset = Hex("#090A0C");
    private static readonly Color BgSelected = Hex("#16140F");
    private static readonly Color BorderSubtle = Hex("#23272D");
    private static readonly Color TextPrimary = Hex("#F1F3F5");
    private static readonly Color TextSecondary = Hex("#8A919A");
    private static readonly Color TextMuted = Hex("#4F555E");
    private static readonly Color AccentGreen = Hex("#22C55E");
    private static readonly Color AccentCoin = Hex("#C8A44D");

    private ShopListingRuntime boundListing;
    private Action<ShopListingRuntime> onSelectCallback;
    private Action<ShopListingRuntime> onInspectCallback;
    private ShopSellEntry boundSellEntry;
    private Action<ShopSellEntry> onSellSelectCallback;
    private Action<ShopSellEntry> onSellInspectCallback;
    private LayoutElement rootLayoutElement;
    private float baseCardHeight = -1f;

    private static Color Hex(string hex)
    {
        ColorUtility.TryParseHtmlString(hex, out Color c);
        return c;
    }

    private void Awake()
    {
        if (canvasGroup == null)
            canvasGroup = GetComponent<CanvasGroup>();

        rootLayoutElement = GetComponent<LayoutElement>();
        if (rootLayoutElement != null && baseCardHeight < 0f)
            baseCardHeight = rootLayoutElement.preferredHeight > 0f ? rootLayoutElement.preferredHeight : rootLayoutElement.minHeight;

        if (iconImage != null)
            iconImage.raycastTarget = false;
    }

    public void Bind(
        ShopListingRuntime listing,
        bool isSelected,
        Sprite fallbackIcon,
        Action<ShopListingRuntime> onSelect,
        Action<ShopListingRuntime> onInspect)
    {
        boundListing = listing;
        onSelectCallback = onSelect;
        onInspectCallback = onInspect;
        boundSellEntry = null;
        onSellSelectCallback = null;
        onSellInspectCallback = null;

        if (listing == null)
            return;

        bool soldOut = listing.IsSoldOut;

        if (canvasGroup != null)
            canvasGroup.alpha = soldOut ? 0.48f : 1f;

        if (borderImage != null)
            borderImage.color = isSelected ? AccentCoin : BorderSubtle;

        if (fillImage != null)
            fillImage.color = isSelected ? BgSelected : BgSurface;

        if (activeBarImage != null)
            activeBarImage.color = isSelected ? AccentCoin : BorderSubtle;

        if (iconBoxBorderImage != null)
            iconBoxBorderImage.color = BorderSubtle;

        if (iconBoxFillImage != null)
            iconBoxFillImage.color = BgInset;

        if (categoryText != null)
        {
            categoryText.text = listing.GetCategoryTag();
            categoryText.color = (!soldOut && isSelected) ? AccentCoin : TextMuted;
        }

        if (stockText != null)
        {
            if (soldOut)
            {
                stockText.text = "SOLD OUT";
                stockText.color = TextMuted;
            }
            else
            {
                stockText.text = listing.IsUnlimited ? "STOCK: ∞" : $"STOCK: {listing.remainingStock}";
                stockText.color = isSelected ? AccentCoin : AccentGreen;
            }
        }

        if (nameText != null)
        {
            nameText.text = listing.GetDisplayName();
            nameText.color = soldOut ? TextSecondary : TextPrimary;
        }

        if (metaText != null)
        {
            metaText.text = listing.GetMetaText();
            metaText.color = soldOut ? TextMuted : TextSecondary;
        }

        UpdateRarityBar(listing.hasRarity, listing.rarity, soldOut);

        Color priceColor = soldOut ? TextMuted : AccentCoin;
        if (coinIconImage != null)
            coinIconImage.color = priceColor;

        if (priceText != null)
        {
            priceText.text = listing.price.ToString("N0", CultureInfo.InvariantCulture);
            priceText.color = priceColor;
        }

        if (iconImage != null)
        {
            Sprite itemSprite = listing.GetIconSprite(out Color itemTint);
            if (itemSprite != null)
            {
                iconImage.sprite = itemSprite;
                iconImage.color = soldOut
                    ? new Color(itemTint.r, itemTint.g, itemTint.b, 0.7f)
                    : itemTint;
                iconImage.enabled = true;
            }
            else if (fallbackIcon != null)
            {
                iconImage.sprite = fallbackIcon;
                iconImage.color = soldOut ? TextMuted : (isSelected ? TextPrimary : TextSecondary);
                iconImage.enabled = true;
            }
            else
            {
                iconImage.enabled = false;
            }
        }
    }

    public void BindSell(
        ShopSellEntry entry,
        bool isSelected,
        Sprite fallbackIcon,
        Action<ShopSellEntry> onSelect,
        Action<ShopSellEntry> onInspect)
    {
        boundListing = null;
        onSelectCallback = null;
        onInspectCallback = null;
        boundSellEntry = entry;
        onSellSelectCallback = onSelect;
        onSellInspectCallback = onInspect;

        if (entry == null)
            return;

        if (canvasGroup != null)
            canvasGroup.alpha = 1f;

        if (borderImage != null)
            borderImage.color = isSelected ? AccentCoin : BorderSubtle;

        if (fillImage != null)
            fillImage.color = isSelected ? BgSelected : BgSurface;

        if (activeBarImage != null)
            activeBarImage.color = isSelected ? AccentCoin : BorderSubtle;

        if (iconBoxBorderImage != null)
            iconBoxBorderImage.color = BorderSubtle;

        if (iconBoxFillImage != null)
            iconBoxFillImage.color = BgInset;

        if (categoryText != null)
        {
            categoryText.text = entry.GetCategoryTag();
            categoryText.color = isSelected ? AccentCoin : TextMuted;
        }

        if (stockText != null)
        {
            if (entry.isEquipped)
            {
                stockText.text = entry.quantity > 1
                    ? $"EQUIPPED • x{entry.quantity}"
                    : "EQUIPPED";
                stockText.color = AccentCoin;
            }
            else
            {
                stockText.text = $"OWNED: {entry.quantity}";
                stockText.color = isSelected ? AccentCoin : AccentGreen;
            }
        }

        if (nameText != null)
        {
            nameText.text = entry.GetDisplayName();
            nameText.color = TextPrimary;
        }

        if (metaText != null)
        {
            metaText.text = entry.GetMetaText();
            metaText.color = TextSecondary;
        }

        UpdateRarityBar(entry.hasRarity, entry.rarity, false);

        if (coinIconImage != null)
            coinIconImage.color = AccentCoin;

        if (priceText != null)
        {
            priceText.text = entry.unitSellPrice.ToString("N0", CultureInfo.InvariantCulture);
            priceText.color = AccentCoin;
        }

        if (iconImage != null)
        {
            Sprite itemSprite = entry.GetIconSprite(out Color itemTint);
            if (itemSprite != null)
            {
                iconImage.sprite = itemSprite;
                iconImage.color = itemTint;
                iconImage.enabled = true;
            }
            else if (fallbackIcon != null)
            {
                iconImage.sprite = fallbackIcon;
                iconImage.color = isSelected ? TextPrimary : TextSecondary;
                iconImage.enabled = true;
            }
            else
            {
                iconImage.enabled = false;
            }
        }
    }

    private void UpdateRarityBar(bool hasRarity, LootRarity rarity, bool dimmed)
    {
        if (hasRarity)
        {
            if (rarityBar == null && nameText != null && nameText.transform.parent != null)
            {
                TMP_FontAsset font = metaText != null && metaText.font != null ? metaText.font : nameText.font;
                rarityBar = RarityBarUI.CreateUnder(
                    nameText.transform.parent,
                    nameText.transform.GetSiblingIndex() + 1,
                    font,
                    height: 15f,
                    fontSize: 9f);
            }

            if (rarityBar != null)
                rarityBar.SetRarity(rarity, dimmed: dimmed);

            if (rootLayoutElement != null && baseCardHeight > 0f)
            {
                float expanded = Mathf.Max(baseCardHeight, 92f);
                rootLayoutElement.minHeight = expanded;
                rootLayoutElement.preferredHeight = expanded;
            }
        }
        else
        {
            if (rarityBar != null)
                rarityBar.Hide();

            if (rootLayoutElement != null && baseCardHeight > 0f)
            {
                rootLayoutElement.minHeight = baseCardHeight;
                rootLayoutElement.preferredHeight = baseCardHeight;
            }
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (boundListing != null)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
            {
                onSelectCallback?.Invoke(boundListing);
            }
            else if (eventData.button == PointerEventData.InputButton.Right)
            {
                onSelectCallback?.Invoke(boundListing);
                onInspectCallback?.Invoke(boundListing);
            }
            return;
        }

        if (boundSellEntry != null)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
            {
                onSellSelectCallback?.Invoke(boundSellEntry);
            }
            else if (eventData.button == PointerEventData.InputButton.Right)
            {
                onSellSelectCallback?.Invoke(boundSellEntry);
                onSellInspectCallback?.Invoke(boundSellEntry);
            }
        }
    }
}
