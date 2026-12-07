using UnityEngine;

/// <summary>
/// Builds and caches a 2D walkability grid over the playable area using Physics2D overlap checks.
/// </summary>
public class NavGrid2D : MonoBehaviour
{
    public static NavGrid2D Instance { get; private set; }

    [Header("Grid Bounds")]
    [SerializeField] private Vector2 gridWorldSize = new Vector2(80f, 80f);
    [SerializeField] [Min(0.1f)] private float cellSize = 0.5f;

    [Header("Obstacle Detection")]
    [SerializeField] private LayerMask obstacleLayerMask = ~0;
    [SerializeField] [Min(0.05f)] private float agentRadius = 0.35f;
    [SerializeField] private bool rebuildOnZoneEnter = true;

    [Header("Debug Gizmos")]
    [SerializeField] private bool showWalkableCells = false;
    [SerializeField] private bool showBlockedCells = true;

    private bool[] walkable;
    private int width;
    private int height;
    private Vector2 origin;
    private readonly Collider2D[] overlapBuffer = new Collider2D[16];

    public int Width => width;
    public int Height => height;
    public float CellSize => cellSize;
    public LayerMask ObstacleLayerMask => obstacleLayerMask;
    public float AgentRadius => agentRadius;
    public bool IsBuilt => walkable != null && width > 0 && height > 0;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        BuildGrid();
    }

    private void Start()
    {
        if (rebuildOnZoneEnter && DarkzoneManager.Instance != null)
        {
            DarkzoneManager.Instance.OnPlayerEnteredZone += RebuildGrid;
        }
    }

    private void OnDestroy()
    {
        if (DarkzoneManager.Instance != null)
        {
            DarkzoneManager.Instance.OnPlayerEnteredZone -= RebuildGrid;
        }

        if (Instance == this)
        {
            Instance = null;
        }
    }

    /// <summary>
    /// Builds the 2D walkability grid from scratch based on current obstacle colliders.
    /// </summary>
    public void BuildGrid()
    {
        float safeCellSize = Mathf.Max(0.1f, cellSize);
        width = Mathf.Max(1, Mathf.RoundToInt(gridWorldSize.x / safeCellSize));
        height = Mathf.Max(1, Mathf.RoundToInt(gridWorldSize.y / safeCellSize));
        origin = (Vector2)transform.position - new Vector2(width * safeCellSize, height * safeCellSize) * 0.5f;

        walkable = new bool[width * height];

        ContactFilter2D filter = new ContactFilter2D
        {
            useTriggers = false,
            useLayerMask = true
        };
        filter.SetLayerMask(obstacleLayerMask);

        float checkRadius = Mathf.Max(agentRadius, safeCellSize * 0.45f);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Vector2 cellCenter = CellToWorld(x, y);
                int hitCount = Physics2D.OverlapCircle(cellCenter, checkRadius, filter, overlapBuffer);

                bool blocked = false;
                for (int i = 0; i < hitCount; i++)
                {
                    if (IsSolidObstacleCollider(overlapBuffer[i]))
                    {
                        blocked = true;
                        break;
                    }
                }

                walkable[y * width + x] = !blocked;
            }
        }
    }

    /// <summary>
    /// Rebuilds the walkability grid (e.g. when entering a zone or when obstacles change).
    /// </summary>
    public void RebuildGrid()
    {
        BuildGrid();
    }

    /// <summary>
    /// Returns true if the given grid cell coordinates lie within the grid bounds.
    /// </summary>
    public bool InBounds(Vector2Int cell)
    {
        return cell.x >= 0 && cell.x < width && cell.y >= 0 && cell.y < height;
    }

    /// <summary>
    /// Returns true if the specified cell is in bounds and walkable.
    /// </summary>
    public bool IsWalkable(Vector2Int cell)
    {
        return IsWalkable(cell.x, cell.y);
    }

    /// <summary>
    /// Returns true if the specified (x, y) cell is in bounds and walkable.
    /// </summary>
    public bool IsWalkable(int x, int y)
    {
        if (!IsBuilt || x < 0 || x >= width || y < 0 || y >= height)
            return false;

        return walkable[y * width + x];
    }

    /// <summary>
    /// Converts a world-space position to clamped grid cell coordinates.
    /// </summary>
    public Vector2Int WorldToCell(Vector2 worldPos)
    {
        if (!IsBuilt)
            return Vector2Int.zero;

        float safeCellSize = Mathf.Max(0.1f, cellSize);
        int x = Mathf.Clamp(Mathf.FloorToInt((worldPos.x - origin.x) / safeCellSize), 0, width - 1);
        int y = Mathf.Clamp(Mathf.FloorToInt((worldPos.y - origin.y) / safeCellSize), 0, height - 1);
        return new Vector2Int(x, y);
    }

    /// <summary>
    /// Converts grid cell coordinates to the world-space center of that cell.
    /// </summary>
    public Vector2 CellToWorld(Vector2Int cell)
    {
        return CellToWorld(cell.x, cell.y);
    }

    /// <summary>
    /// Converts (x, y) grid coordinates to the world-space center of that cell.
    /// </summary>
    public Vector2 CellToWorld(int x, int y)
    {
        float safeCellSize = Mathf.Max(0.1f, cellSize);
        return new Vector2(
            origin.x + (x + 0.5f) * safeCellSize,
            origin.y + (y + 0.5f) * safeCellSize
        );
    }

    /// <summary>
    /// Expands outward in concentric square rings from startCell to locate the nearest walkable cell.
    /// </summary>
    public bool TryFindNearestWalkableCell(Vector2Int startCell, out Vector2Int walkableCell, int maxSearchRadius = 8)
    {
        walkableCell = startCell;
        if (!IsBuilt)
            return false;

        startCell.x = Mathf.Clamp(startCell.x, 0, width - 1);
        startCell.y = Mathf.Clamp(startCell.y, 0, height - 1);

        if (IsWalkable(startCell))
        {
            walkableCell = startCell;
            return true;
        }

        float bestDistSq = float.MaxValue;
        bool found = false;

        for (int r = 1; r <= maxSearchRadius; r++)
        {
            int minX = Mathf.Max(0, startCell.x - r);
            int maxX = Mathf.Min(width - 1, startCell.x + r);
            int minY = Mathf.Max(0, startCell.y - r);
            int maxY = Mathf.Min(height - 1, startCell.y + r);

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    if (Mathf.Abs(x - startCell.x) != r && Mathf.Abs(y - startCell.y) != r)
                        continue;

                    if (!IsWalkable(x, y))
                        continue;

                    float dx = x - startCell.x;
                    float dy = y - startCell.y;
                    float distSq = dx * dx + dy * dy;
                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        walkableCell = new Vector2Int(x, y);
                        found = true;
                    }
                }
            }

            if (found)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Filters out triggers, ignored hierarchies, actors, projectiles, and pickups so static/prop colliders
    /// are treated as solid obstacles even when sharing the Default layer.
    /// </summary>
    public static bool IsSolidObstacleCollider(Collider2D col, Transform ignoreRoot = null)
    {
        if (col == null || !col.enabled || col.isTrigger)
            return false;

        if (ignoreRoot != null && (col.transform == ignoreRoot || col.transform.IsChildOf(ignoreRoot)))
            return false;

        if (col.CompareTag("Player"))
            return false;

        if (col.GetComponentInParent<PlayerMovement>() != null ||
            col.GetComponentInParent<Enemy>() != null ||
            col.GetComponentInParent<EnemyMovement>() != null ||
            col.GetComponentInParent<Bullet>() != null ||
            col.GetComponentInParent<ThrownGrenade>() != null ||
            col.GetComponentInParent<CoinPickup>() != null ||
            col.GetComponentInParent<ConsumablePickup>() != null)
        {
            return false;
        }

        return true;
    }

    private void OnDrawGizmosSelected()
    {
        float safeCellSize = Mathf.Max(0.1f, cellSize);
        Vector3 boundsSize = new Vector3(gridWorldSize.x, gridWorldSize.y, 0.05f);
        Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.75f);
        Gizmos.DrawWireCube(transform.position, boundsSize);

        if (walkable == null || width <= 0 || height <= 0)
            return;

        Vector3 cellDrawSize = new Vector3(safeCellSize * 0.9f, safeCellSize * 0.9f, 0.02f);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                bool isCellWalkable = walkable[y * width + x];
                if (isCellWalkable && !showWalkableCells)
                    continue;
                if (!isCellWalkable && !showBlockedCells)
                    continue;

                Gizmos.color = isCellWalkable
                    ? new Color(0f, 1f, 0.25f, 0.12f)
                    : new Color(1f, 0.15f, 0.15f, 0.35f);
                Vector2 center = CellToWorld(x, y);
                Gizmos.DrawCube(new Vector3(center.x, center.y, transform.position.z), cellDrawSize);
            }
        }
    }
}
