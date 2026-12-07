using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 2D A* pathfinder and line-of-sight smoother operating on NavGrid2D with reusable buffers.
/// </summary>
public class Pathfinder2D
{
    private const int CardinalCost = 10;
    private const int DiagonalCost = 14;

    private static readonly int[] NeighborDx = { 1, -1, 0, 0, 1, 1, -1, -1 };
    private static readonly int[] NeighborDy = { 0, 0, 1, -1, 1, -1, 1, -1 };
    private static readonly RaycastHit2D[] StaticHitBuffer = new RaycastHit2D[16];

    private int[] gCost;
    private int[] fCost;
    private int[] parentIndex;
    private int[] openStamp;
    private int[] closedStamp;
    private int[] heap;
    private int[] heapPos;
    private int searchId;

    private readonly List<Vector2> rawPath = new List<Vector2>(64);

    /// <summary>
    /// Returns true if a straight line between two world points is free of solid obstacles.
    /// </summary>
    public static bool HasClearLineOfSight(Vector2 from, Vector2 to, LayerMask obstacleMask, Transform ignoreRoot = null)
    {
        if (Vector2.Distance(from, to) <= 0.001f)
            return true;

        ContactFilter2D filter = new ContactFilter2D
        {
            useTriggers = false,
            useLayerMask = true
        };
        filter.SetLayerMask(obstacleMask);

        int hitCount = Physics2D.Linecast(from, to, filter, StaticHitBuffer);
        for (int i = 0; i < hitCount; i++)
        {
            if (NavGrid2D.IsSolidObstacleCollider(StaticHitBuffer[i].collider, ignoreRoot))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Returns true if a circle of the given radius can travel cleanly from one point to another without hitting obstacles.
    /// </summary>
    public static bool HasClearCirclePath(Vector2 from, Vector2 to, float radius, LayerMask obstacleMask, Transform ignoreRoot = null)
    {
        Vector2 delta = to - from;
        float distance = delta.magnitude;
        if (distance <= 0.001f)
            return true;

        ContactFilter2D filter = new ContactFilter2D
        {
            useTriggers = false,
            useLayerMask = true
        };
        filter.SetLayerMask(obstacleMask);

        float safeRadius = Mathf.Max(0.05f, radius);
        Vector2 dir = delta / distance;
        int hitCount = Physics2D.CircleCast(from, safeRadius, dir, filter, StaticHitBuffer, distance);

        for (int i = 0; i < hitCount; i++)
        {
            if (NavGrid2D.IsSolidObstacleCollider(StaticHitBuffer[i].collider, ignoreRoot))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Finds a smoothed world-space path on the provided NavGrid2D from startWorld to targetWorld.
    /// </summary>
    public bool FindPath(
        NavGrid2D grid,
        Vector2 startWorld,
        Vector2 targetWorld,
        List<Vector2> outWaypoints,
        LayerMask obstacleMask,
        float agentRadius,
        Transform ignoreRoot = null,
        int maxIterations = 4096)
    {
        outWaypoints.Clear();

        if (grid == null || !grid.IsBuilt)
            return false;

        if (HasClearCirclePath(startWorld, targetWorld, agentRadius, obstacleMask, ignoreRoot))
        {
            outWaypoints.Add(targetWorld);
            return true;
        }

        Vector2Int startCell = grid.WorldToCell(startWorld);
        if (!grid.IsWalkable(startCell) && !grid.TryFindNearestWalkableCell(startCell, out startCell))
            return false;

        Vector2Int targetCell = grid.WorldToCell(targetWorld);
        bool targetCellWasWalkable = grid.IsWalkable(targetCell);
        if (!targetCellWasWalkable && !grid.TryFindNearestWalkableCell(targetCell, out targetCell))
            return false;

        if (startCell == targetCell)
        {
            outWaypoints.Add(targetCellWasWalkable ? targetWorld : grid.CellToWorld(targetCell));
            return true;
        }

        int width = grid.Width;
        int height = grid.Height;
        int totalCells = width * height;
        EnsureCapacity(totalCells);

        searchId++;
        if (searchId == int.MaxValue)
        {
            Array.Clear(openStamp, 0, totalCells);
            Array.Clear(closedStamp, 0, totalCells);
            searchId = 1;
        }

        int startIndex = startCell.y * width + startCell.x;
        int targetIndex = targetCell.y * width + targetCell.x;

        int heapCount = 0;
        gCost[startIndex] = 0;
        int startH = Heuristic(startCell.x, startCell.y, targetCell.x, targetCell.y);
        fCost[startIndex] = startH;
        parentIndex[startIndex] = -1;
        openStamp[startIndex] = searchId;
        PushHeap(startIndex, ref heapCount);

        int bestClosestIndex = startIndex;
        int bestClosestH = startH;
        bool foundTarget = false;
        int iterations = 0;

        while (heapCount > 0 && iterations < maxIterations)
        {
            iterations++;
            int currentIndex = PopHeap(ref heapCount);
            closedStamp[currentIndex] = searchId;

            if (currentIndex == targetIndex)
            {
                foundTarget = true;
                break;
            }

            int cx = currentIndex % width;
            int cy = currentIndex / width;

            for (int i = 0; i < 8; i++)
            {
                int dx = NeighborDx[i];
                int dy = NeighborDy[i];
                int nx = cx + dx;
                int ny = cy + dy;

                if (!grid.IsWalkable(nx, ny))
                    continue;

                // Prevent diagonal corner cutting through adjacent walls
                if (dx != 0 && dy != 0)
                {
                    if (!grid.IsWalkable(cx + dx, cy) || !grid.IsWalkable(cx, cy + dy))
                        continue;
                }

                int neighborIndex = ny * width + nx;
                if (closedStamp[neighborIndex] == searchId)
                    continue;

                int stepCost = (dx != 0 && dy != 0) ? DiagonalCost : CardinalCost;
                int tentativeG = gCost[currentIndex] + stepCost;

                bool inOpen = openStamp[neighborIndex] == searchId;
                if (!inOpen || tentativeG < gCost[neighborIndex])
                {
                    int h = Heuristic(nx, ny, targetCell.x, targetCell.y);
                    gCost[neighborIndex] = tentativeG;
                    fCost[neighborIndex] = tentativeG + h;
                    parentIndex[neighborIndex] = currentIndex;

                    if (h < bestClosestH)
                    {
                        bestClosestH = h;
                        bestClosestIndex = neighborIndex;
                    }

                    if (!inOpen)
                    {
                        openStamp[neighborIndex] = searchId;
                        PushHeap(neighborIndex, ref heapCount);
                    }
                    else
                    {
                        SiftUp(heapPos[neighborIndex]);
                    }
                }
            }
        }

        int endIndex = foundTarget ? targetIndex : bestClosestIndex;
        if (endIndex == startIndex)
            return false;

        rawPath.Clear();
        int trace = endIndex;
        while (trace != -1 && trace != startIndex)
        {
            int tx = trace % width;
            int ty = trace / width;
            rawPath.Add(grid.CellToWorld(tx, ty));
            trace = parentIndex[trace];
        }

        rawPath.Reverse();

        if (foundTarget && targetCellWasWalkable && rawPath.Count > 0)
        {
            if (Vector2.Distance(rawPath[rawPath.Count - 1], targetWorld) > 0.05f)
                rawPath.Add(targetWorld);
            else
                rawPath[rawPath.Count - 1] = targetWorld;
        }

        SmoothPath(startWorld, rawPath, outWaypoints, obstacleMask, agentRadius, ignoreRoot);
        return outWaypoints.Count > 0;
    }

    private void SmoothPath(
        Vector2 startWorld,
        List<Vector2> sourcePath,
        List<Vector2> outWaypoints,
        LayerMask obstacleMask,
        float agentRadius,
        Transform ignoreRoot)
    {
        Vector2 anchor = startWorld;
        int idx = 0;

        while (idx < sourcePath.Count)
        {
            int farthestVisible = idx;
            for (int candidate = sourcePath.Count - 1; candidate > idx; candidate--)
            {
                if (HasClearCirclePath(anchor, sourcePath[candidate], agentRadius, obstacleMask, ignoreRoot))
                {
                    farthestVisible = candidate;
                    break;
                }
            }

            Vector2 chosen = sourcePath[farthestVisible];
            outWaypoints.Add(chosen);
            anchor = chosen;
            idx = farthestVisible + 1;
        }
    }

    private static int Heuristic(int ax, int ay, int bx, int by)
    {
        int dx = Mathf.Abs(ax - bx);
        int dy = Mathf.Abs(ay - by);
        int min = dx < dy ? dx : dy;
        int absDiff = Mathf.Abs(dx - dy);
        return DiagonalCost * min + CardinalCost * absDiff;
    }

    private void EnsureCapacity(int totalCells)
    {
        if (gCost != null && gCost.Length >= totalCells)
            return;

        gCost = new int[totalCells];
        fCost = new int[totalCells];
        parentIndex = new int[totalCells];
        openStamp = new int[totalCells];
        closedStamp = new int[totalCells];
        heap = new int[totalCells];
        heapPos = new int[totalCells];
    }

    private void PushHeap(int cellIndex, ref int heapCount)
    {
        heap[heapCount] = cellIndex;
        heapPos[cellIndex] = heapCount;
        SiftUp(heapCount);
        heapCount++;
    }

    private int PopHeap(ref int heapCount)
    {
        int root = heap[0];
        heapCount--;

        if (heapCount > 0)
        {
            int last = heap[heapCount];
            heap[0] = last;
            heapPos[last] = 0;
            SiftDown(0, heapCount);
        }

        return root;
    }

    private void SiftUp(int index)
    {
        int item = heap[index];
        int itemF = fCost[item];

        while (index > 0)
        {
            int parent = (index - 1) >> 1;
            int parentItem = heap[parent];
            if (itemF >= fCost[parentItem])
                break;

            heap[index] = parentItem;
            heapPos[parentItem] = index;
            index = parent;
        }

        heap[index] = item;
        heapPos[item] = index;
    }

    private void SiftDown(int index, int heapCount)
    {
        int item = heap[index];
        int itemF = fCost[item];

        while (true)
        {
            int left = (index << 1) + 1;
            if (left >= heapCount)
                break;

            int smallest = left;
            int right = left + 1;
            if (right < heapCount && fCost[heap[right]] < fCost[heap[left]])
                smallest = right;

            int smallestItem = heap[smallest];
            if (itemF <= fCost[smallestItem])
                break;

            heap[index] = smallestItem;
            heapPos[smallestItem] = index;
            index = smallest;
        }

        heap[index] = item;
        heapPos[item] = index;
    }
}
