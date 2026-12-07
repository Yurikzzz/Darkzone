using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(EnemyAttack))]
[RequireComponent(typeof(EnemySteering2D))]
public class EnemyMovement : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField] private float moveSpeed = 2.5f;

    [Header("Attack Range")]
    [Tooltip("Distance at which the enemy stops and begins attacking.")]
    [SerializeField] private float attackRange = 2f;

    [Header("Knockback Settings")]
    [Tooltip("Drag deceleration factor applied during knockback.")]
    [SerializeField] private float knockbackDrag = 6f;

    [Header("Navigation & Pathfinding")]
    [SerializeField] private LayerMask obstacleLayerMask = ~0;
    [SerializeField] private LayerMask enemyLayerMask = ~0;
    [SerializeField] [Min(0.05f)] private float agentRadius = 0.3f;
    [SerializeField] [Min(0.05f)] private float repathInterval = 0.35f;
    [SerializeField] [Min(0.05f)] private float targetMovedRepathThreshold = 0.5f;
    [SerializeField] [Min(0.05f)] private float waypointReachDistance = 0.35f;
    [SerializeField] private bool requireLineOfSightToAttack = true;

    private Rigidbody2D rb;
    private EnemyAttack enemyAttack;
    private Enemy enemy;
    private EnemySteering2D steering;
    private Transform player;

    private readonly Pathfinder2D pathfinder = new Pathfinder2D();
    private readonly List<Vector2> pathWaypoints = new List<Vector2>(32);
    private int currentWaypointIndex;
    private float repathTimer;
    private Vector2 lastPathTargetPosition;

    private bool isKnockedBack;
    private float knockbackTimer;

    public bool IsKnockedBack => isKnockedBack;

    /// <summary>
    /// Scales the enemy's movement speed by the given zone multiplier.
    /// </summary>
    public void ApplySpeedMultiplier(float multiplier)
    {
        moveSpeed = Mathf.Max(0.1f, moveSpeed * Mathf.Max(0.1f, multiplier));
    }

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        enemyAttack = GetComponent<EnemyAttack>();
        enemy = GetComponent<Enemy>();
        steering = GetComponent<EnemySteering2D>();
        if (steering == null)
        {
            steering = gameObject.AddComponent<EnemySteering2D>();
        }

        // Top-down 2D setup: no gravity and never allow physics rotation
        rb.gravityScale = 0f;
        rb.freezeRotation = true;
    }

    private void Reset()
    {
        Rigidbody2D body = GetComponent<Rigidbody2D>();
        if (body != null)
        {
            body.gravityScale = 0f;
            body.freezeRotation = true;
        }
    }

    private void Start()
    {
        player = GameObject.FindGameObjectWithTag("Player")?.transform;
        repathTimer = Random.Range(0f, repathInterval);
    }

    /// <summary>
    /// Applies a physics knockback impulse to the enemy, interrupting attacks and temporarily disabling movement AI.
    /// </summary>
    public void ApplyKnockback(Vector2 direction, float force, float duration = 0.25f)
    {
        if (enemy == null)
            enemy = GetComponent<Enemy>();

        if (enemy != null && !enemy.IsAlive) return;

        if (rb == null)
            rb = GetComponent<Rigidbody2D>();

        if (enemyAttack == null)
            enemyAttack = GetComponent<EnemyAttack>();

        isKnockedBack = true;
        knockbackTimer = duration;
        repathTimer = 0f;
        steering?.ResetSteering();

        if (rb != null)
        {
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;
            rb.linearVelocity = direction.normalized * force;
        }

        // Cancel any pending or winding-up attack
        if (enemyAttack != null && enemyAttack.IsAttacking)
        {
            enemyAttack.CancelAttack();
        }
    }

    private void FixedUpdate()
    {
        if (player == null || (enemy != null && !enemy.IsAlive)) return;

        // Handle active knockback state
        if (isKnockedBack)
        {
            knockbackTimer -= Time.fixedDeltaTime;
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;
            // Smoothly decelerate back to zero
            rb.linearVelocity = Vector2.Lerp(rb.linearVelocity, Vector2.zero, knockbackDrag * Time.fixedDeltaTime);

            if (knockbackTimer <= 0f)
            {
                isKnockedBack = false;
                rb.linearVelocity = Vector2.zero;
                repathTimer = 0f;
                steering?.ResetSteering();
            }
            return;
        }

        Vector2 currentPos = rb.position;
        Vector2 targetPos = player.position;
        float distance = Vector2.Distance(currentPos, targetPos);
        bool hasLineOfSight = !requireLineOfSightToAttack || enemyAttack.HasLineOfSightToPlayer(obstacleLayerMask);
        bool inAttackRangeAndSight = distance <= attackRange && hasLineOfSight;

        if (inAttackRangeAndSight || enemyAttack.IsAttacking)
        {
            // Stand completely still while in range with line of sight or mid-attack
            rb.linearVelocity = Vector2.zero;
            rb.angularVelocity = 0f;
            rb.constraints = RigidbodyConstraints2D.FreezeAll;
            steering?.ResetSteering();

            if (inAttackRangeAndSight)
                enemyAttack.TryAttack(obstacleLayerMask);
        }
        else
        {
            // Navigate along the active path with local obstacle avoidance and separation
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;

            repathTimer -= Time.fixedDeltaTime;
            bool isStuck = steering != null && steering.UpdateStuckCheck(currentPos, Time.fixedDeltaTime);

            bool shouldRepath = repathTimer <= 0f ||
                                isStuck ||
                                pathWaypoints.Count == 0 ||
                                Vector2.Distance(lastPathTargetPosition, targetPos) >= targetMovedRepathThreshold;

            if (shouldRepath)
            {
                RecalculatePath(currentPos, targetPos);
            }

            Vector2 desiredDir = GetNextMoveDirection(currentPos, targetPos);
            Vector2 steeredDir = steering != null
                ? steering.ComputeSteeredDirection(desiredDir, agentRadius, obstacleLayerMask, enemyLayerMask, Time.fixedDeltaTime)
                : desiredDir;

            rb.linearVelocity = steeredDir * moveSpeed;
        }
    }

    private void RecalculatePath(Vector2 startPos, Vector2 targetPos)
    {
        repathTimer = repathInterval;
        lastPathTargetPosition = targetPos;
        currentWaypointIndex = 0;

        NavGrid2D grid = NavGrid2D.Instance;
        if (grid != null && grid.IsBuilt)
        {
            pathfinder.FindPath(grid, startPos, targetPos, pathWaypoints, obstacleLayerMask, agentRadius, transform);
        }
        else
        {
            pathWaypoints.Clear();
        }
    }

    private Vector2 GetNextMoveDirection(Vector2 currentPos, Vector2 fallbackTarget)
    {
        while (currentWaypointIndex < pathWaypoints.Count &&
               Vector2.Distance(currentPos, pathWaypoints[currentWaypointIndex]) <= waypointReachDistance)
        {
            currentWaypointIndex++;
        }

        Vector2 destination = currentWaypointIndex < pathWaypoints.Count
            ? pathWaypoints[currentWaypointIndex]
            : fallbackTarget;

        Vector2 delta = destination - currentPos;
        return delta.sqrMagnitude > 0.0001f ? delta.normalized : Vector2.zero;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, attackRange);

        if (pathWaypoints == null || pathWaypoints.Count == 0)
            return;

        Gizmos.color = Color.cyan;
        Vector3 prev = transform.position;
        for (int i = currentWaypointIndex; i < pathWaypoints.Count; i++)
        {
            Vector3 next = new Vector3(pathWaypoints[i].x, pathWaypoints[i].y, transform.position.z);
            Gizmos.DrawLine(prev, next);
            Gizmos.color = i == currentWaypointIndex ? Color.yellow : Color.cyan;
            Gizmos.DrawSphere(next, 0.08f);
            Gizmos.color = Color.cyan;
            prev = next;
        }
    }
}
