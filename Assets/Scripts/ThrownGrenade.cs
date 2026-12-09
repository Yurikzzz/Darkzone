using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Thrown projectile for the grenade consumable.
/// Flies in the throw direction, slows down with drag, and explodes after fuse duration.
/// Deals area damage, applies knockback to enemies, and displays an animated blast effect.
/// </summary>
public class ThrownGrenade : MonoBehaviour
{
    private GrenadeConsumableData data;
    private Vector2 velocity;
    private float fuseTimer;
    private bool detonated;

    private SpriteRenderer spriteRenderer;
    private SpriteRenderer fuseLight;
    private static Sprite circleSprite;

    private float spinDirection = 1f;
    private readonly RaycastHit2D[] castHits = new RaycastHit2D[16];
    private const float SkinWidth = 0.02f;
    private const int MaxBouncesPerFrame = 3;

    public void Initialize(GrenadeConsumableData grenadeData, Vector2 startPosition, Vector2 targetWorldPos)
    {
        data = grenadeData;
        transform.position = startPosition;

        Vector2 diff = targetWorldPos - startPosition;
        float dist = diff.magnitude;
        Vector2 dir = diff.normalized;

        // Flight speed scales slightly with throw distance (clamped)
        float speed = data != null ? data.throwSpeed : 12f;
        velocity = dir * Mathf.Min(dist * 2.5f + 4f, speed);
        fuseTimer = data != null ? data.fuseTime : 1.5f;

        BuildVisuals();
    }

    private void BuildVisuals()
    {
        // 1. Grenade Body
        spriteRenderer = gameObject.AddComponent<SpriteRenderer>();
        if (data != null && data.icon != null)
        {
            spriteRenderer.sprite = data.icon;
        }
        else
        {
            spriteRenderer.sprite = GetCircleSprite();
        }
        spriteRenderer.color = (data != null && data.icon != null)
            ? Color.white
            : (data != null ? data.tintColor : new Color(0.3f, 0.45f, 0.25f, 1f)); // Olive green
        spriteRenderer.sortingOrder = 25;
        transform.localScale = new Vector3(0.35f, 0.35f, 1f);

        // 2. Blinking Fuse Light
        GameObject fuseObj = new GameObject("FuseLight");
        fuseObj.transform.SetParent(transform, false);
        fuseObj.transform.localPosition = new Vector3(0f, 0.35f, 0f);
        fuseObj.transform.localScale = new Vector3(0.3f, 0.3f, 1f);

        fuseLight = fuseObj.AddComponent<SpriteRenderer>();
        fuseLight.sprite = GetCircleSprite();
        fuseLight.color = Color.red;
        fuseLight.sortingOrder = 26;
    }

    private void Update()
    {
        if (detonated) return;

        // Move with swept obstacle collisions and drag
        MoveWithObstacleCollisions(Time.deltaTime);
        velocity = Vector2.Lerp(velocity, Vector2.zero, Time.deltaTime * 3.5f);

        // Spin while flying
        transform.Rotate(0f, 0f, spinDirection * velocity.magnitude * 90f * Time.deltaTime);

        // Fuse countdown and blinking light
        fuseTimer -= Time.deltaTime;
        float totalFuse = data != null ? data.fuseTime : 1.5f;
        float progress = Mathf.Clamp01(1f - (fuseTimer / totalFuse));

        // Blink frequency accelerates as detonation approaches
        float blinkFreq = Mathf.Lerp(4f, 20f, progress);
        if (fuseLight != null)
        {
            float blink = (Mathf.Sin(Time.time * blinkFreq) + 1f) * 0.5f;
            fuseLight.color = Color.Lerp(Color.yellow, Color.red, blink);
            fuseLight.enabled = blink > 0.35f;
        }

        if (fuseTimer <= 0f)
        {
            Detonate();
        }
    }

    private void MoveWithObstacleCollisions(float deltaTime)
    {
        if (deltaTime <= 0f || velocity.sqrMagnitude <= 0.0001f)
            return;

        float radius = data != null ? Mathf.Max(0.05f, data.collisionRadius) : 0.16f;
        float restitution = data != null ? Mathf.Clamp01(data.bounceRestitution) : 0.55f;
        LayerMask obstacleMask = data != null ? data.obstacleLayerMask : (LayerMask)~0;

        ContactFilter2D filter = new ContactFilter2D
        {
            useTriggers = false,
            useLayerMask = true
        };
        filter.SetLayerMask(obstacleMask);

        Vector2 currentPos = transform.position;
        float remainingTime = deltaTime;

        for (int bounce = 0; bounce < MaxBouncesPerFrame && remainingTime > 0.0001f && velocity.sqrMagnitude > 0.0001f; bounce++)
        {
            Vector2 step = velocity * remainingTime;
            float dist = step.magnitude;
            if (dist <= 0.0001f)
                break;

            Vector2 dir = step / dist;
            int hitCount = Physics2D.CircleCast(currentPos, radius, dir, filter, castHits, dist + SkinWidth);

            bool foundHit = false;
            RaycastHit2D closestHit = default;
            float closestDist = float.MaxValue;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit2D hit = castHits[i];
                if (!NavGrid2D.IsSolidObstacleCollider(hit.collider, transform))
                    continue;

                if (hit.distance < closestDist)
                {
                    closestDist = hit.distance;
                    closestHit = hit;
                    foundHit = true;
                }
            }

            if (!foundHit)
            {
                currentPos += step;
                break;
            }

            float travel = Mathf.Max(0f, closestHit.distance - SkinWidth);
            currentPos += dir * travel;

            if (closestHit.normal.sqrMagnitude > 0.0001f)
            {
                if (closestHit.distance < SkinWidth)
                    currentPos += closestHit.normal * (SkinWidth - closestHit.distance);

                velocity = Vector2.Reflect(velocity, closestHit.normal) * restitution;
                spinDirection = -spinDirection;
            }
            else
            {
                velocity = Vector2.zero;
                break;
            }

            float fractionUsed = dist > 0.0001f ? Mathf.Clamp01(travel / dist) : 1f;
            remainingTime *= (1f - fractionUsed);

            if (velocity.sqrMagnitude < 0.04f)
            {
                velocity = Vector2.zero;
                break;
            }
        }

        transform.position = new Vector3(currentPos.x, currentPos.y, transform.position.z);
    }

    private void Detonate()
    {
        if (detonated) return;
        detonated = true;

        float radius = data != null ? data.explosionRadius : 3.5f;
        float maxDamage = data != null ? data.grenadeDamage : 80f;
        float knockbackForce = data != null ? data.explosionKnockback : 6f;

        // 1. Detect targets in blast radius
        Collider2D[] hits = Physics2D.OverlapCircleAll(transform.position, radius);
        HashSet<IDamageable> damagedTargets = new HashSet<IDamageable>();
        HashSet<EnemyMovement> knockedEnemies = new HashSet<EnemyMovement>();

        foreach (Collider2D hit in hits)
        {
            if (hit == null) continue;

            // Don't damage player
            if (hit.CompareTag("Player")) continue;

            IDamageable damageable = hit.GetComponent<IDamageable>() ?? hit.GetComponentInParent<IDamageable>();
            if (damageable != null)
            {
                IDamageable targetKey = (damageable is EnemyHitbox hitbox && hitbox.TargetEnemy != null)
                    ? hitbox.TargetEnemy
                    : damageable;

                if (damagedTargets.Add(targetKey))
                {
                    float dist = Vector2.Distance(transform.position, hit.transform.position);
                    // Linear falloff: 100% damage at center down to 50% damage at edge
                    float falloff = Mathf.Clamp01(1f - (dist / radius) * 0.5f);
                    damageable.TakeDamage(maxDamage * falloff);
                }
            }

            // Apply knockback to enemies
            EnemyMovement em = hit.GetComponent<EnemyMovement>() ?? hit.GetComponentInParent<EnemyMovement>();
            if (em != null)
            {
                if (knockedEnemies.Add(em))
                {
                    Vector2 knockDir = ((Vector2)em.transform.position - (Vector2)transform.position).normalized;
                    if (knockDir == Vector2.zero) knockDir = Random.insideUnitCircle.normalized;
                    em.ApplyKnockback(knockDir, knockbackForce, 0.3f);
                }
            }
            else
            {
                Rigidbody2D rb = hit.GetComponent<Rigidbody2D>() ?? hit.GetComponentInParent<Rigidbody2D>();
                if (rb != null)
                {
                    Vector2 knockDir = ((Vector2)hit.transform.position - (Vector2)transform.position).normalized;
                    rb.AddForce(knockDir * knockbackForce, ForceMode2D.Impulse);
                }
            }
        }

        // 2. Spawn explosion visual effect
        SpawnExplosionVisual(transform.position, radius);

        // 3. Trigger distance-attenuated explosion screen shake
        float baseShake = data != null ? data.explosionShakeIntensity : 0.22f;
        float shakeDuration = data != null ? data.explosionShakeDuration : 0.3f;
        if (baseShake > 0f && shakeDuration > 0f)
        {
            float falloff = 1f;
            Transform listener = CameraFollow.Instance != null && CameraFollow.Instance.target != null
                ? CameraFollow.Instance.target
                : (Camera.main != null ? Camera.main.transform : null);
            if (listener != null)
            {
                float dist = Vector2.Distance(transform.position, listener.position);
                float maxRange = Mathf.Max(radius * 4f, 10f);
                falloff = Mathf.Lerp(1f, 0.25f, Mathf.Clamp01(dist / maxRange));
            }
            CameraFollow.Shake(baseShake * falloff, shakeDuration);
        }

        Destroy(gameObject);
    }

    private void SpawnExplosionVisual(Vector2 position, float radius)
    {
        if (!Application.isPlaying) return;

        ExplosionVFX.SpawnOptions opts = ExplosionVFX.SpawnOptions.Default;
        opts.position = position;
        opts.size = 1f;

        float vfxScaleMult = (data != null && data.explosionVfxScale > 0.01f) ? data.explosionVfxScale : 1f;
        opts.worldScale = Mathf.Max(0.25f, (radius / 2.5f) * vfxScaleMult);

        if (data != null)
        {
            opts.fire = Mathf.Max(0f, data.explosionFire);
            opts.earth = Mathf.Max(0f, data.explosionEarth);
            opts.chunks = Mathf.Max(0, data.explosionChunks);
            Color32 surfCol = data.explosionSurfaceColor;
            opts.surfaceColor = surfCol.a != 0 ? surfCol : ExplosionVFX.DefaultSurfaceColor;
        }
        else
        {
            opts.surfaceColor = ExplosionVFX.DefaultSurfaceColor;
        }

        opts.backSortingOrder = -5;
        opts.frontSortingOrder = 35;

        ExplosionVFX.Spawn(opts);
    }

    private static Sprite GetCircleSprite()
    {
        if (circleSprite != null) return circleSprite;

        int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;
        Vector2 center = new Vector2(size * 0.5f, size * 0.5f);
        float r = size * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), center);
                float a = Mathf.Clamp01((r - d) / 1.5f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        circleSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 32f);
        return circleSprite;
    }
}
