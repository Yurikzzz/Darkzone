using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

/// <summary>
/// Auto-collecting world-space pickup for weapons and armor dropped by defeated enemies.
/// Pops outward with rarity glow, silhouette border, and label, then magnetically collects
/// into PlayerInventory when the player walks into trigger range (no manual interact).
/// </summary>
[RequireComponent(typeof(CircleCollider2D))]
public class LootPickup : MonoBehaviour
{
    [Header("Pickup Settings")]
    [SerializeField] private float pickupRadius = 0.95f;
    [SerializeField] private float pickupEnableDelay = 0.35f;
    [SerializeField] private float bobSpeed = 3.5f;
    [SerializeField] private float bobAmplitude = 0.08f;
    [SerializeField] private float iconScale = 0.85f;
    [SerializeField] private float rarityBorderScale = 1.02f;
    [Min(1)]
    [SerializeField] private int rarityBorderOutlinePixels = 2;

    private static Sprite radialGlowSprite;
    private static readonly Dictionary<Sprite, Sprite> silhouetteBorderCache = new Dictionary<Sprite, Sprite>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        radialGlowSprite = null;
        silhouetteBorderCache.Clear();
    }

    private WeaponData weaponData;
    private EquipmentData equipmentData;
    private LootRarity itemRarity;
    private CircleCollider2D triggerCollider;
    private Transform visualsRoot;
    private SpriteRenderer glowRenderer;
    private SpriteRenderer borderRenderer;
    private SpriteRenderer iconRenderer;
    private TextMeshPro labelText;

    private Transform playerTransform;
    private PlayerHealth playerHealth;
    private Vector3 basePosition;
    private float aliveTime;
    private bool isCollected;
    private bool visualsBuilt;

    public static LootPickup SpawnWeapon(Vector3 position, WeaponData weaponInstance, Vector2 popDirection, float popForce)
    {
        if (weaponInstance == null) return null;

        GameObject go = new GameObject($"LootPickup_{weaponInstance.weaponName}");
        go.transform.position = position;

        LootPickup pickup = go.AddComponent<LootPickup>();
        pickup.InitializeWeapon(weaponInstance);
        pickup.Pop(popDirection, popForce);
        return pickup;
    }

    public static LootPickup SpawnEquipment(Vector3 position, EquipmentData equipmentInstance, Vector2 popDirection, float popForce)
    {
        if (equipmentInstance == null) return null;

        GameObject go = new GameObject($"LootPickup_{equipmentInstance.equipmentName}");
        go.transform.position = position;

        LootPickup pickup = go.AddComponent<LootPickup>();
        pickup.InitializeEquipment(equipmentInstance);
        pickup.Pop(popDirection, popForce);
        return pickup;
    }

    private void Awake()
    {
        basePosition = transform.position;

        triggerCollider = GetComponent<CircleCollider2D>();
        if (triggerCollider != null)
        {
            triggerCollider.isTrigger = true;
            triggerCollider.radius = pickupRadius;
        }

        EnsureVisuals();
        CachePlayerReference();
    }

    public void InitializeWeapon(WeaponData weapon)
    {
        weaponData = weapon;
        equipmentData = null;
        itemRarity = weapon != null ? weapon.rarity : LootRarity.Common;
        ApplyVisuals(
            weapon != null ? weapon.weaponName : "Weapon",
            weapon != null ? weapon.weaponSprite : null,
            itemRarity);
    }

    public void InitializeEquipment(EquipmentData equipment)
    {
        equipmentData = equipment;
        weaponData = null;
        itemRarity = equipment != null ? equipment.rarity : LootRarity.Common;
        ApplyVisuals(
            equipment != null ? equipment.equipmentName : "Armor",
            equipment != null ? equipment.icon : null,
            itemRarity);
    }

    public void Pop(Vector2 direction, float force)
    {
        Vector2 dir = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.up;
        StartCoroutine(PopRoutine(dir * force));
    }

    private IEnumerator PopRoutine(Vector2 velocity)
    {
        float timer = 0.35f;
        while (timer > 0f && !isCollected)
        {
            timer -= Time.deltaTime;
            basePosition += (Vector3)(velocity * Time.deltaTime);
            velocity = Vector2.Lerp(velocity, Vector2.zero, Time.deltaTime * 6f);
            yield return null;
        }
    }

    private void EnsureVisuals()
    {
        if (visualsBuilt) return;
        visualsBuilt = true;

        visualsRoot = new GameObject("Visuals").transform;
        visualsRoot.SetParent(transform, false);

        GameObject glowObj = new GameObject("RarityGlow");
        glowObj.transform.SetParent(visualsRoot, false);
        glowObj.transform.localScale = new Vector3(1.55f, 1.55f, 1f);
        glowRenderer = glowObj.AddComponent<SpriteRenderer>();
        if (radialGlowSprite == null) radialGlowSprite = CreateRadialGlowSprite();
        glowRenderer.sprite = radialGlowSprite;
        glowRenderer.sortingOrder = 14;

        GameObject borderObj = new GameObject("RarityBorder");
        borderObj.transform.SetParent(visualsRoot, false);
        borderObj.transform.localScale = new Vector3(iconScale * rarityBorderScale, iconScale * rarityBorderScale, 1f);
        borderRenderer = borderObj.AddComponent<SpriteRenderer>();
        borderRenderer.sortingOrder = 15;

        GameObject iconObj = new GameObject("ItemIcon");
        iconObj.transform.SetParent(visualsRoot, false);
        iconObj.transform.localScale = new Vector3(iconScale, iconScale, 1f);
        iconRenderer = iconObj.AddComponent<SpriteRenderer>();
        iconRenderer.sortingOrder = 16;

        GameObject labelObj = new GameObject("Label");
        labelObj.transform.SetParent(visualsRoot, false);
        labelObj.transform.localPosition = new Vector3(0f, 0.48f, 0f);
        labelText = labelObj.AddComponent<TextMeshPro>();
        labelText.fontSize = 2.3f;
        labelText.alignment = TextAlignmentOptions.Center;
        labelText.color = Color.white;
        labelText.sortingOrder = 17;
        labelText.textWrappingMode = TextWrappingModes.NoWrap;
    }

    private void ApplyVisuals(string displayName, Sprite itemSprite, LootRarity rarity)
    {
        EnsureVisuals();

        Color rarityColor = LootRarityUtility.GetColor(rarity);

        if (glowRenderer != null)
            glowRenderer.color = new Color(rarityColor.r, rarityColor.g, rarityColor.b, 0.78f);

        if (iconRenderer != null)
        {
            iconRenderer.sprite = itemSprite;
            iconRenderer.color = Color.white;
        }

        if (borderRenderer != null)
        {
            Sprite borderSprite = GetOrCreateSilhouetteSprite(itemSprite, rarityBorderOutlinePixels);
            borderRenderer.sprite = borderSprite;
            borderRenderer.color = rarityColor;
            borderRenderer.enabled = borderSprite != null;
        }

        if (labelText != null)
        {
            string rarityHex = ColorUtility.ToHtmlStringRGB(rarityColor);
            labelText.text = $"<b>{displayName}</b>\n<size=75%><color=#{rarityHex}>[{LootRarityUtility.GetDisplayName(rarity)}]</color></size>";
        }
    }

    private void Update()
    {
        if (isCollected) return;

        aliveTime += Time.deltaTime;

        float yOffset = Mathf.Sin(aliveTime * bobSpeed) * bobAmplitude;
        transform.position = basePosition + new Vector3(0f, yOffset, 0f);

        if (glowRenderer != null)
        {
            Color c = glowRenderer.color;
            c.a = 0.58f + 0.25f * Mathf.Sin(aliveTime * 6f);
            glowRenderer.color = c;
        }

        if (aliveTime >= pickupEnableDelay)
        {
            CachePlayerReference();
            if (playerTransform != null && (playerHealth == null || playerHealth.IsAlive))
            {
                if (Vector2.Distance(basePosition, playerTransform.position) <= pickupRadius)
                {
                    Collect(playerTransform.gameObject);
                }
            }
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (isCollected || aliveTime < pickupEnableDelay) return;
        if (!other.CompareTag("Player")) return;

        PlayerHealth health = other.GetComponent<PlayerHealth>();
        if (health != null && !health.IsAlive) return;

        Collect(other.gameObject);
    }

    private void Collect(GameObject player)
    {
        if (isCollected) return;
        if (weaponData == null && equipmentData == null) return;

        isCollected = true;

        if (PlayerInventory.Instance != null)
        {
            if (weaponData != null)
                PlayerInventory.Instance.AddLootedWeapon(weaponData);
            else if (equipmentData != null)
                PlayerInventory.Instance.AddLootedEquipment(equipmentData);
        }

        StartCoroutine(CollectAnimation(player != null ? player.transform : null));
    }

    private IEnumerator CollectAnimation(Transform targetPlayer)
    {
        if (triggerCollider != null)
            triggerCollider.enabled = false;

        float duration = 0.22f;
        float elapsed = 0f;
        Vector3 startPos = transform.position;
        Vector3 startScale = transform.localScale;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            Vector3 target = targetPlayer != null ? targetPlayer.position : startPos;
            transform.position = Vector3.Lerp(startPos, target, t * t);
            transform.localScale = Vector3.Lerp(startScale, Vector3.zero, t);
            yield return null;
        }

        Destroy(gameObject);
    }

    private void CachePlayerReference()
    {
        if (playerTransform != null) return;

        GameObject playerObj = GameObject.FindWithTag("Player");
        if (playerObj != null)
        {
            playerTransform = playerObj.transform;
            playerHealth = playerObj.GetComponent<PlayerHealth>();
        }
    }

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
                float alpha = Mathf.Pow(1f - norm, 2.2f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 32f);
    }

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
