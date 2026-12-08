using UnityEngine;

[RequireComponent(typeof(BoxCollider2D))]
public class EnemyHitbox : MonoBehaviour, IDamageable
{
    [Header("Owner")]
    [SerializeField] private Enemy targetEnemy;
    [SerializeField] private SpriteRenderer ownerSpriteRenderer;

    [Header("Hitbox Shape")]
    [SerializeField] private Vector2 hitboxSize = new Vector2(0.55f, 0.7f);
    [SerializeField] private Vector2 hitboxOffset = Vector2.zero;
    [SerializeField] private bool syncOffsetWithSpriteFlip = true;

    [Header("Damage")]
    [SerializeField] [Min(0f)] private float damageMultiplier = 1f;

    [Header("Debug Gizmo")]
    [SerializeField] private Color gizmoColor = new Color(0f, 1f, 0.4f, 0.35f);
    [SerializeField] private bool alwaysShowGizmo = false;

    private BoxCollider2D boxCollider;
    private bool lastFlipX;

    public Enemy TargetEnemy => targetEnemy;
    public BoxCollider2D Collider => boxCollider;

    public Vector2 HitboxSize
    {
        get => hitboxSize;
        set
        {
            hitboxSize = new Vector2(Mathf.Max(0.05f, value.x), Mathf.Max(0.05f, value.y));
            ApplyHitboxSettings();
        }
    }

    public Vector2 HitboxOffset
    {
        get => hitboxOffset;
        set
        {
            hitboxOffset = value;
            ApplyHitboxSettings();
        }
    }

    private void Awake()
    {
        ResolveReferences();
        ApplyHitboxSettings();
    }

    private void OnValidate()
    {
        hitboxSize.x = Mathf.Max(0.05f, hitboxSize.x);
        hitboxSize.y = Mathf.Max(0.05f, hitboxSize.y);
        ResolveReferences();
        ApplyHitboxSettings();
    }

    private void LateUpdate()
    {
        if (syncOffsetWithSpriteFlip && ownerSpriteRenderer != null && Mathf.Abs(hitboxOffset.x) > 0.0001f)
        {
            if (ownerSpriteRenderer.flipX != lastFlipX)
                ApplyHitboxSettings();
        }
    }

    public void ApplyHitboxSettings()
    {
        if (boxCollider == null)
            boxCollider = GetComponent<BoxCollider2D>();

        if (boxCollider == null) return;

        boxCollider.isTrigger = false;
        boxCollider.size = hitboxSize;

        bool flipped = Application.isPlaying && syncOffsetWithSpriteFlip &&
                       ownerSpriteRenderer != null && ownerSpriteRenderer.flipX;
        lastFlipX = flipped;

        Vector2 appliedOffset = hitboxOffset;
        if (flipped)
            appliedOffset.x = -appliedOffset.x;

        boxCollider.offset = appliedOffset;
    }

    public void TakeDamage(float damage)
    {
        if (targetEnemy == null)
            targetEnemy = GetComponentInParent<Enemy>();

        if (targetEnemy == null || !targetEnemy.IsAlive)
            return;

        targetEnemy.TakeDamage(damage * damageMultiplier);
    }

    private void ResolveReferences()
    {
        if (boxCollider == null)
            boxCollider = GetComponent<BoxCollider2D>();
        if (targetEnemy == null)
            targetEnemy = GetComponentInParent<Enemy>();
        if (ownerSpriteRenderer == null)
            ownerSpriteRenderer = GetComponentInParent<SpriteRenderer>();
    }

    private void OnDrawGizmos()
    {
        if (!alwaysShowGizmo) return;
        DrawHitboxGizmo();
    }

    private void OnDrawGizmosSelected()
    {
        DrawHitboxGizmo();
    }

    private void DrawHitboxGizmo()
    {
        Matrix4x4 prevMatrix = Gizmos.matrix;
        Gizmos.matrix = transform.localToWorldMatrix;

        Vector2 offset = boxCollider != null ? boxCollider.offset : hitboxOffset;
        Vector2 size = boxCollider != null ? boxCollider.size : hitboxSize;
        Vector3 center = new Vector3(offset.x, offset.y, 0f);
        Vector3 dimensions = new Vector3(size.x, size.y, 0.01f);

        Gizmos.color = gizmoColor;
        Gizmos.DrawCube(center, dimensions);

        Gizmos.color = new Color(gizmoColor.r, gizmoColor.g, gizmoColor.b, 1f);
        Gizmos.DrawWireCube(center, dimensions);

        Gizmos.matrix = prevMatrix;
    }
}
