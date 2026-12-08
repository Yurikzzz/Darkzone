using UnityEngine;

public class EnemyAttack : MonoBehaviour
{
    [Header("Attack Settings")]
    [SerializeField] private float windUpDuration = 1.5f;
    [SerializeField] private float attackDamage = 20f;
    [SerializeField] private Vector2 hitboxSize = new Vector2(2f, 0.8f);
    [SerializeField] private float hitboxOffset = 1.5f;
    [SerializeField] private float cooldown = 2f;

    [Header("Line of Sight")]
    [SerializeField] private bool requireLineOfSight = true;
    [SerializeField] private LayerMask lineOfSightObstacleMask = ~0;

    // Read by EnemyMovement to freeze position during wind-up
    public bool IsAttacking => _isAttacking;
    public float WindUpDuration => windUpDuration;
    public Vector2 AttackDirection { get; private set; }

    private bool _isAttacking;
    private float windUpTimer;
    private float cooldownTimer;

    private Transform attackIndicator;
    private Transform fillTransform;
    private Transform player;
    private Enemy enemy;

    private const float BORDER_THICKNESS = 0.04f;

    private void Awake()
    {
        enemy = GetComponent<Enemy>();
        CreateVisuals();
    }

    private void OnEnable()
    {
        if (enemy != null)
            enemy.OnDeath += HandleDeath;
    }

    private void OnDisable()
    {
        if (enemy != null)
            enemy.OnDeath -= HandleDeath;
    }

    private void HandleDeath()
    {
        CancelAttack();
    }

    private void Start()
    {
        player = GameObject.FindGameObjectWithTag("Player")?.transform;
    }

    private void OnDestroy()
    {
        if (attackIndicator != null)
            Destroy(attackIndicator.gameObject);
    }

    private void CreateVisuals()
    {
        // Create a 1x1 white sprite at runtime (no asset dependency)
        Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        tex.SetPixel(0, 0, Color.white);
        tex.Apply();
        tex.filterMode = FilterMode.Point;
        Sprite whiteSprite = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);

        // Root object – not parented to enemy so it stays in place during wind-up
        attackIndicator = new GameObject("AttackIndicator").transform;
        attackIndicator.gameObject.SetActive(false);

        // Semi-transparent red area (hitbox preview)
        MakeSprite("AreaPreview", whiteSprite, new Color(1f, 0f, 0f, 0.15f),
            Vector3.zero, hitboxSize, 10);

        // Fill bar (grows left-to-right during wind-up)
        GameObject fillObj = MakeSprite("Fill", whiteSprite, new Color(1f, 0f, 0f, 0.5f),
            new Vector3(-hitboxSize.x / 2f, 0f, 0f), Vector2.zero, 11);
        fillTransform = fillObj.transform;

        // Red outline – four thin edge sprites
        float hw = hitboxSize.x / 2f;
        float hh = hitboxSize.y / 2f;
        Color borderColor = new Color(1f, 0f, 0f, 0.8f);

        MakeSprite("BorderTop", whiteSprite, borderColor,
            new Vector3(0f, hh - BORDER_THICKNESS / 2f, 0f),
            new Vector2(hitboxSize.x, BORDER_THICKNESS), 12);

        MakeSprite("BorderBottom", whiteSprite, borderColor,
            new Vector3(0f, -hh + BORDER_THICKNESS / 2f, 0f),
            new Vector2(hitboxSize.x, BORDER_THICKNESS), 12);

        MakeSprite("BorderLeft", whiteSprite, borderColor,
            new Vector3(-hw + BORDER_THICKNESS / 2f, 0f, 0f),
            new Vector2(BORDER_THICKNESS, hitboxSize.y), 12);

        MakeSprite("BorderRight", whiteSprite, borderColor,
            new Vector3(hw - BORDER_THICKNESS / 2f, 0f, 0f),
            new Vector2(BORDER_THICKNESS, hitboxSize.y), 12);
    }

    private GameObject MakeSprite(string name, Sprite sprite, Color color,
        Vector3 localPos, Vector2 size, int sortOrder)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(attackIndicator);
        obj.transform.localPosition = localPos;
        obj.transform.localRotation = Quaternion.identity;
        obj.transform.localScale = new Vector3(size.x, size.y, 1f);

        SpriteRenderer sr = obj.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.color = color;
        sr.sortingOrder = sortOrder;

        return obj;
    }

    private void Update()
    {
        if (enemy != null && !enemy.IsAlive) return;

        if (cooldownTimer > 0f)
            cooldownTimer -= Time.deltaTime;

        if (_isAttacking)
            UpdateWindUp();
    }

    /// <summary>Returns true if there are no solid obstacles between this enemy and the player.</summary>
    public bool HasLineOfSightToPlayer()
    {
        return HasLineOfSightToPlayer(lineOfSightObstacleMask);
    }

    /// <summary>Returns true if there are no solid obstacles on obstacleMask between this enemy and the player.</summary>
    public bool HasLineOfSightToPlayer(LayerMask obstacleMask)
    {
        if (player == null) return false;
        return Pathfinder2D.HasClearLineOfSight(transform.position, player.position, obstacleMask, transform);
    }

    /// <summary>Called by EnemyMovement each FixedUpdate when the player is in range.</summary>
    public void TryAttack()
    {
        TryAttack(lineOfSightObstacleMask);
    }

    /// <summary>Attempts to start an attack using the specified obstacle mask for line-of-sight checks.</summary>
    public void TryAttack(LayerMask obstacleMask)
    {
        if (enemy != null && !enemy.IsAlive)
            return;

        if (_isAttacking || cooldownTimer > 0f)
            return;

        if (requireLineOfSight && !HasLineOfSightToPlayer(obstacleMask))
            return;

        StartAttack();
    }

    /// <summary>
    /// Scales the enemy's attack damage by the given zone multiplier.
    /// </summary>
    public void ApplyDamageMultiplier(float multiplier)
    {
        attackDamage = Mathf.Max(1f, attackDamage * Mathf.Max(0.1f, multiplier));
    }

    /// <summary>
    /// Immediately interrupts and cancels an ongoing attack wind-up.
    /// </summary>
    public void CancelAttack()
    {
        if (!_isAttacking) return;

        _isAttacking = false;
        windUpTimer = 0f;
        cooldownTimer = cooldown * 0.5f; // Brief recovery period before attempting another attack
        if (attackIndicator != null)
            attackIndicator.gameObject.SetActive(false);
    }

    private void StartAttack()
    {
        if (player == null) return;

        _isAttacking = true;
        windUpTimer = 0f;

        // Aim the indicator toward the player
        Vector2 dir = ((Vector2)player.position - (Vector2)transform.position).normalized;
        AttackDirection = dir;
        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;

        attackIndicator.position = (Vector2)transform.position + dir * hitboxOffset;
        attackIndicator.rotation = Quaternion.Euler(0, 0, angle);
        attackIndicator.gameObject.SetActive(true);

        // Reset fill to zero width at the left edge
        fillTransform.localScale = new Vector3(0f, hitboxSize.y, 1f);
        fillTransform.localPosition = new Vector3(-hitboxSize.x / 2f, 0f, 0f);
    }

    private void UpdateWindUp()
    {
        windUpTimer += Time.deltaTime;
        float progress = Mathf.Clamp01(windUpTimer / windUpDuration);

        // Grow fill from left to right
        float fillWidth = hitboxSize.x * progress;
        fillTransform.localScale = new Vector3(fillWidth, hitboxSize.y, 1f);
        fillTransform.localPosition = new Vector3(
            (-hitboxSize.x + fillWidth) / 2f, 0f, 0f);

        if (progress >= 1f)
            ExecuteAttack();
    }

    private void ExecuteAttack()
    {
        Vector2 center = attackIndicator.position;
        float angle = attackIndicator.eulerAngles.z;

        Collider2D[] hits = Physics2D.OverlapBoxAll(center, hitboxSize, angle);
        foreach (var hit in hits)
        {
            if (hit.CompareTag("Player"))
            {
                IDamageable damageable = hit.GetComponent<IDamageable>();
                if (damageable != null)
                    damageable.TakeDamage(attackDamage);
            }
        }

        EndAttack();
    }

    private void EndAttack()
    {
        _isAttacking = false;
        cooldownTimer = cooldown;
        attackIndicator.gameObject.SetActive(false);
    }
}

