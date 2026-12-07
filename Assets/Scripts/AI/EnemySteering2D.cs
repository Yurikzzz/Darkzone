using UnityEngine;

/// <summary>
/// Provides local whisker-based obstacle avoidance, enemy separation, and stuck detection for 2D enemies.
/// </summary>
[DisallowMultipleComponent]
public class EnemySteering2D : MonoBehaviour
{
    [Header("Obstacle Avoidance")]
    [SerializeField] [Range(3, 13)] private int whiskerCount = 7;
    [SerializeField] [Min(0.2f)] private float whiskerLength = 1.25f;
    [SerializeField] [Range(15f, 150f)] private float whiskerSpreadAngle = 80f;
    [SerializeField] [Min(0f)] private float avoidanceWeight = 1.6f;

    [Header("Enemy Separation")]
    [SerializeField] [Min(0.1f)] private float separationRadius = 0.85f;
    [SerializeField] [Min(0f)] private float separationWeight = 1.2f;

    [Header("Stuck Detection")]
    [SerializeField] [Min(0.1f)] private float stuckCheckInterval = 0.4f;
    [SerializeField] [Min(0.01f)] private float minProgressDistance = 0.15f;
    [SerializeField] [Min(0.05f)] private float stuckNudgeDuration = 0.35f;

    [Header("Smoothing")]
    [SerializeField] [Min(0f)] private float steeringSmoothSpeed = 10f;

    private readonly RaycastHit2D[] rayHits = new RaycastHit2D[8];
    private readonly Collider2D[] overlapHits = new Collider2D[16];

    private Vector2 lastSteeredDirection;
    private Vector2 lastStuckCheckPos;
    private bool stuckCheckInitialized;
    private float stuckCheckTimer;
    private float stuckNudgeTimer;
    private float stuckNudgeSign = 1f;

    /// <summary>
    /// Computes a smoothed movement direction blending desired direction, obstacle avoidance whiskers,
    /// nearby enemy separation, and stuck-recovery lateral nudging.
    /// </summary>
    public Vector2 ComputeSteeredDirection(
        Vector2 desiredDirection,
        float agentRadius,
        LayerMask obstacleMask,
        LayerMask enemyMask,
        float deltaTime)
    {
        if (desiredDirection.sqrMagnitude < 0.0001f)
        {
            lastSteeredDirection = Vector2.zero;
            return Vector2.zero;
        }

        Vector2 desired = desiredDirection.normalized;
        Vector2 origin = transform.position;

        Vector2 bestCandidate = desired;
        float bestScore = float.NegativeInfinity;
        Vector2 wallRepulsion = Vector2.zero;

        ContactFilter2D obstacleFilter = new ContactFilter2D
        {
            useTriggers = false,
            useLayerMask = true
        };
        obstacleFilter.SetLayerMask(obstacleMask);

        float castRadius = Mathf.Max(0.08f, agentRadius * 0.85f);
        int count = Mathf.Max(3, whiskerCount);

        for (int i = 0; i < count; i++)
        {
            float t = count == 1 ? 0.5f : (float)i / (count - 1);
            float angleOffset = Mathf.Lerp(-whiskerSpreadAngle, whiskerSpreadAngle, t);
            Vector2 rayDir = RotateVector(desired, angleOffset);

            int hitCount = Physics2D.CircleCast(origin, castRadius, rayDir, obstacleFilter, rayHits, whiskerLength);
            float closestDist = whiskerLength;
            Vector2 closestNormal = Vector2.zero;
            bool hasBlockingHit = false;

            for (int h = 0; h < hitCount; h++)
            {
                RaycastHit2D hit = rayHits[h];
                if (!NavGrid2D.IsSolidObstacleCollider(hit.collider, transform))
                    continue;

                if (hit.distance < closestDist)
                {
                    closestDist = hit.distance;
                    closestNormal = hit.normal;
                    hasBlockingHit = true;
                }
            }

            float clearance = Mathf.Clamp01(closestDist / whiskerLength);
            float interest = Vector2.Dot(rayDir, desired);
            float score = interest * clearance - (1f - clearance) * avoidanceWeight;

            if (score > bestScore)
            {
                bestScore = score;
                bestCandidate = rayDir;
            }

            if (hasBlockingHit && closestNormal.sqrMagnitude > 0.0001f)
            {
                wallRepulsion += closestNormal * (1f - clearance);
            }
        }

        Vector2 combined = bestCandidate;
        if (wallRepulsion.sqrMagnitude > 0.0001f)
        {
            combined += wallRepulsion.normalized * (avoidanceWeight * 0.5f);
        }

        if (stuckNudgeTimer > 0f)
        {
            stuckNudgeTimer = Mathf.Max(0f, stuckNudgeTimer - deltaTime);
            Vector2 lateral = new Vector2(-desired.y, desired.x) * stuckNudgeSign;
            combined += lateral * 0.85f;
        }

        Vector2 separation = ComputeEnemySeparation(origin, enemyMask);
        if (separation.sqrMagnitude > 0.0001f)
        {
            combined += separation * separationWeight;
        }

        Vector2 targetDir = combined.sqrMagnitude > 0.0001f ? combined.normalized : desired;

        if (steeringSmoothSpeed > 0f && lastSteeredDirection.sqrMagnitude > 0.0001f)
        {
            lastSteeredDirection = Vector2.Lerp(
                lastSteeredDirection,
                targetDir,
                Mathf.Clamp01(steeringSmoothSpeed * deltaTime)
            );

            if (lastSteeredDirection.sqrMagnitude > 0.0001f)
                lastSteeredDirection.Normalize();
            else
                lastSteeredDirection = targetDir;
        }
        else
        {
            lastSteeredDirection = targetDir;
        }

        return lastSteeredDirection;
    }

    /// <summary>
    /// Tracks displacement over stuckCheckInterval and activates a temporary lateral nudge if stuck.
    /// Returns true on the tick where a stall is detected.
    /// </summary>
    public bool UpdateStuckCheck(Vector2 currentPosition, float deltaTime)
    {
        if (!stuckCheckInitialized)
        {
            stuckCheckInitialized = true;
            lastStuckCheckPos = currentPosition;
            stuckCheckTimer = 0f;
            return false;
        }

        stuckCheckTimer += deltaTime;
        if (stuckCheckTimer < stuckCheckInterval)
            return false;

        stuckCheckTimer = 0f;
        float moved = Vector2.Distance(currentPosition, lastStuckCheckPos);
        lastStuckCheckPos = currentPosition;

        if (moved < minProgressDistance)
        {
            stuckNudgeTimer = stuckNudgeDuration;
            stuckNudgeSign = -stuckNudgeSign;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Clears cached steering direction and stuck-detection timers.
    /// </summary>
    public void ResetSteering()
    {
        lastSteeredDirection = Vector2.zero;
        stuckCheckInitialized = false;
        stuckCheckTimer = 0f;
        stuckNudgeTimer = 0f;
    }

    private Vector2 ComputeEnemySeparation(Vector2 origin, LayerMask enemyMask)
    {
        ContactFilter2D enemyFilter = new ContactFilter2D
        {
            useTriggers = false,
            useLayerMask = true
        };
        enemyFilter.SetLayerMask(enemyMask);

        int count = Physics2D.OverlapCircle(origin, separationRadius, enemyFilter, overlapHits);
        Vector2 repulsion = Vector2.zero;
        int neighborCount = 0;

        for (int i = 0; i < count; i++)
        {
            Collider2D col = overlapHits[i];
            if (col == null)
                continue;

            EnemyMovement other = col.GetComponentInParent<EnemyMovement>();
            if (other == null || other.transform == transform)
                continue;

            Vector2 away = origin - (Vector2)other.transform.position;
            float dist = away.magnitude;
            if (dist < 0.001f)
            {
                away = new Vector2(1f, 0f);
                dist = 0.001f;
            }

            float weight = Mathf.Clamp01(1f - (dist / separationRadius));
            repulsion += (away / dist) * weight;
            neighborCount++;
        }

        if (neighborCount > 0 && repulsion.sqrMagnitude > 0.0001f)
            return repulsion.normalized;

        return Vector2.zero;
    }

    private static Vector2 RotateVector(Vector2 v, float degrees)
    {
        float rad = degrees * Mathf.Deg2Rad;
        float cos = Mathf.Cos(rad);
        float sin = Mathf.Sin(rad);
        return new Vector2(v.x * cos - v.y * sin, v.x * sin + v.y * cos);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.65f, 0f, 0.5f);
        Gizmos.DrawWireSphere(transform.position, separationRadius);

        if (lastSteeredDirection.sqrMagnitude > 0.0001f)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawRay(transform.position, (Vector3)(lastSteeredDirection * whiskerLength));
        }
    }
}
