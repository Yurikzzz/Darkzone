using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Subtle horizontal colored rarity bar displaying a 2px accent stripe,
/// dark rarity-tinted fill, and the rarity's name in its corresponding color.
/// Reusable across Inventory cards, Loadout slots, Shop cards, and Inspect overlays.
/// </summary>
public class RarityBarUI : MonoBehaviour
{
    [SerializeField] private Image backgroundImage;
    [SerializeField] private Image accentStripeImage;
    [SerializeField] private TextMeshProUGUI labelText;
    [SerializeField] private LayoutElement layoutElement;

    /// <summary>
    /// Creates a sleek, compact RarityBarUI inside a VerticalLayoutGroup container.
    /// </summary>
    public static RarityBarUI CreateUnder(
        Transform parent,
        int siblingIndex,
        TMP_FontAsset fontAsset = null,
        float height = 16f,
        float fontSize = 9.5f)
    {
        if (parent == null)
            return null;

        GameObject barObj = new GameObject("RarityBar", typeof(RectTransform));
        barObj.transform.SetParent(parent, false);

        int clampedIndex = Mathf.Clamp(siblingIndex, 0, parent.childCount - 1);
        barObj.transform.SetSiblingIndex(clampedIndex);

        Image bgImage = barObj.AddComponent<Image>();
        bgImage.raycastTarget = false;

        LayoutElement le = barObj.AddComponent<LayoutElement>();
        le.minHeight = height;
        le.preferredHeight = height;
        le.flexibleWidth = 1f;

        HorizontalLayoutGroup hlg = barObj.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(0, 6, 0, 0);
        hlg.spacing = 6f;
        hlg.childAlignment = TextAnchor.MiddleLeft;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = true;

        // 3px left accent stripe
        GameObject stripeObj = new GameObject("AccentStripe", typeof(RectTransform));
        stripeObj.transform.SetParent(barObj.transform, false);
        Image stripeImage = stripeObj.AddComponent<Image>();
        stripeImage.raycastTarget = false;
        LayoutElement stripeLe = stripeObj.AddComponent<LayoutElement>();
        stripeLe.minWidth = 3f;
        stripeLe.preferredWidth = 3f;
        stripeLe.flexibleWidth = 0f;
        stripeLe.flexibleHeight = 1f;

        // Rarity label text
        GameObject textObj = new GameObject("RarityLabel", typeof(RectTransform));
        textObj.transform.SetParent(barObj.transform, false);
        TextMeshProUGUI tmp = textObj.AddComponent<TextMeshProUGUI>();
        tmp.raycastTarget = false;
        tmp.fontSize = fontSize;
        tmp.fontStyle = FontStyles.Bold;
        tmp.characterSpacing = 6f;
        tmp.alignment = TextAlignmentOptions.MidlineLeft;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Ellipsis;
        if (fontAsset != null)
            tmp.font = fontAsset;

        LayoutElement textLe = textObj.AddComponent<LayoutElement>();
        textLe.minHeight = height;
        textLe.preferredHeight = height;
        textLe.flexibleWidth = 1f;

        RarityBarUI bar = barObj.AddComponent<RarityBarUI>();
        bar.backgroundImage = bgImage;
        bar.accentStripeImage = stripeImage;
        bar.labelText = tmp;
        bar.layoutElement = le;

        barObj.SetActive(false);
        return bar;
    }

    public void SetRarity(LootRarity rarity, bool dimmed = false)
    {
        Color rarityColor = LootRarityUtility.GetColor(rarity);
        Color subtleBg = LootRarityUtility.GetSubtleBackgroundColor(rarity, dimmed ? 0.09f : 0.16f);

        if (dimmed)
        {
            rarityColor = new Color(rarityColor.r, rarityColor.g, rarityColor.b, 0.65f);
        }

        if (backgroundImage != null)
            backgroundImage.color = subtleBg;

        if (accentStripeImage != null)
            accentStripeImage.color = rarityColor;

        if (labelText != null)
        {
            labelText.text = LootRarityUtility.GetDisplayName(rarity);
            labelText.color = rarityColor;
        }

        if (!gameObject.activeSelf)
            gameObject.SetActive(true);
    }

    public void Hide()
    {
        if (gameObject.activeSelf)
            gameObject.SetActive(false);
    }
}
