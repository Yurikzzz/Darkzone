using System;
using UnityEngine;

[RequireComponent(typeof(Animator))]
public class EnemyAnimation : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Animator animator;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private Enemy enemy;
    [SerializeField] private EnemyMovement enemyMovement;
    [SerializeField] private EnemyAttack enemyAttack;
    [SerializeField] private Rigidbody2D rb;

    [Header("Settings")]
    [SerializeField] private float moveThreshold = 0.05f;
    [SerializeField] private float postDeathHoldTime = 0.1f;

    private static readonly int IsAttackingHash = Animator.StringToHash("IsAttacking");
    private static readonly int IsDeadHash = Animator.StringToHash("IsDead");
    private static readonly int RunSpeedHash = Animator.StringToHash("RunSpeed");
    private static readonly int AttackSpeedHash = Animator.StringToHash("AttackSpeed");

    private Transform player;
    private float attackClipLength = 0.5f;
    private float deathClipLength = 11f / 12f;
    private bool isDead;

    private void Awake()
    {
        if (animator == null)
            animator = GetComponent<Animator>();
        if (spriteRenderer == null)
            spriteRenderer = GetComponent<SpriteRenderer>();
        if (enemy == null)
            enemy = GetComponent<Enemy>();
        if (enemyMovement == null)
            enemyMovement = GetComponent<EnemyMovement>();
        if (enemyAttack == null)
            enemyAttack = GetComponent<EnemyAttack>();
        if (rb == null)
            rb = GetComponent<Rigidbody2D>();

        CacheClipLengths();
    }

    private void Start()
    {
        player = GameObject.FindGameObjectWithTag("Player")?.transform;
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

    /// <summary>
    /// Returns the total time to wait before destroying the enemy GameObject on death.
    /// </summary>
    public float GetDeathDuration(float fallback)
    {
        return deathClipLength > 0f ? deathClipLength + postDeathHoldTime : fallback;
    }

    private void CacheClipLengths()
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;

        foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips)
        {
            if (clip == null) continue;

            if (clip.name.IndexOf("attack", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                attackClipLength = clip.length;
            }
            else if (clip.name.IndexOf("death", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     clip.name.IndexOf("dead", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                deathClipLength = clip.length;
            }
        }
    }

    private void Update()
    {
        if (animator == null || isDead) return;

        if (enemy != null && !enemy.IsAlive)
        {
            HandleDeath();
            return;
        }

        bool isAttacking = enemyAttack != null && enemyAttack.IsAttacking;
        bool isKnockedBack = enemyMovement != null && enemyMovement.IsKnockedBack;
        bool isMoving = !isAttacking && !isKnockedBack && rb != null &&
                        rb.linearVelocity.sqrMagnitude > moveThreshold * moveThreshold;

        animator.SetBool(IsAttackingHash, isAttacking);
        animator.SetFloat(RunSpeedHash, isMoving ? 1f : 0f);

        float attackSpeed = 1f;
        if (isAttacking && enemyAttack != null && enemyAttack.WindUpDuration > 0.05f)
        {
            attackSpeed = Mathf.Max(0.1f, attackClipLength / enemyAttack.WindUpDuration);
        }
        animator.SetFloat(AttackSpeedHash, attackSpeed);

        UpdateFacing(isAttacking, isMoving, isKnockedBack);
    }

    private void UpdateFacing(bool isAttacking, bool isMoving, bool isKnockedBack)
    {
        if (spriteRenderer == null) return;

        if (isAttacking && enemyAttack != null && Mathf.Abs(enemyAttack.AttackDirection.x) > 0.01f)
        {
            spriteRenderer.flipX = enemyAttack.AttackDirection.x < 0f;
        }
        else if (isMoving && rb != null && Mathf.Abs(rb.linearVelocity.x) > 0.05f)
        {
            spriteRenderer.flipX = rb.linearVelocity.x < 0f;
        }
        else if (!isKnockedBack && player != null)
        {
            float dx = player.position.x - transform.position.x;
            if (Mathf.Abs(dx) > 0.05f)
                spriteRenderer.flipX = dx < 0f;
        }
    }

    private void HandleDeath()
    {
        if (isDead) return;
        isDead = true;

        if (animator != null)
        {
            animator.SetBool(IsAttackingHash, false);
            animator.SetFloat(RunSpeedHash, 0f);
            animator.SetBool(IsDeadHash, true);
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.sortingOrder = Mathf.Min(spriteRenderer.sortingOrder, 8);
        }
    }
}
