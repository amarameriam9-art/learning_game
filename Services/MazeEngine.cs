using MazeMindKids.Models;
namespace MazeMindKids.Services;

/// <summary>
/// Couche Logique Métier – Moteur de labyrinthe
/// Génération DFS (Recursive Backtracker) + chemin solution BFS.
/// </summary>
public static class MazeEngine
{
    // ── Taille selon l'âge ─────────────────────────────────────────────────
    public static int GetSize(int age) => age switch
    {
        <= 7  => 8,
        <= 9  => 10,
        <= 11 => 12,
        _     => 15
    };

    // ── Missions par domaine selon l'âge ───────────────────────────────────
    public static int GetMissionsPerDomain(int age) => age < 10 ? 2 : 3;

    // ── Domaines min/max selon l'âge ───────────────────────────────────────
    // 2 à 3 mondes pour tous : moins de dispersion, des questions mieux ciblées.
    public static (int Min, int Max) GetDomainLimits(int age) => (2, 3);

    // ── Génération du labyrinthe (DFS avec graine) ─────────────────────────
    public static MazeInfo Generate(int size, int missionCount, int seed = 0)
    {
        var rng = seed == 0 ? Random.Shared : new Random(seed);
        int total = size * size;

        // Murs : true = mur présent
        // horizontalWalls[r,c] = mur entre (r,c) et (r+1,c)
        // verticalWalls[r,c]   = mur entre (r,c) et (r,c+1)
        var hWalls = new bool[size, size];
        var vWalls = new bool[size, size];
        // Tout fermer au départ
        for (int r = 0; r < size; r++)
            for (int c = 0; c < size; c++)
            { hWalls[r, c] = true; vWalls[r, c] = true; }

        var visited = new bool[total];
        var stack = new Stack<int>();
        int start = 0;
        visited[start] = true;
        stack.Push(start);

        while (stack.Count > 0)
        {
            int cur = stack.Peek();
            var neighbors = UnvisitedNeighbors(cur, size, visited);
            if (neighbors.Count == 0) { stack.Pop(); continue; }
            int next = neighbors[rng.Next(neighbors.Count)];
            RemoveWall(cur, next, size, hWalls, vWalls);
            visited[next] = true;
            stack.Push(next);
        }

        // BFS pour trouver le chemin solution (start → goal)
        int goal = total - 1;
        var solution = Bfs(start, goal, size, hWalls, vWalls);

        // Placer les missions sur le chemin solution (hors start/goal)
        // par difficulté croissante
        var pathInner = solution.Skip(1).SkipLast(1).ToList();
        var step = pathInner.Count > missionCount
            ? pathInner.Count / missionCount
            : 1;
        var missionCells = pathInner
            .Where((_, i) => i % Math.Max(1, step) == 0)
            .Take(missionCount)
            .ToList();

        // Compléter si pas assez de cellules
        while (missionCells.Count < missionCount && pathInner.Count > missionCells.Count)
        {
            var extra = pathInner.Except(missionCells).FirstOrDefault(-1);
            if (extra < 0) break;
            missionCells.Add(extra);
        }

        return new MazeInfo
        {
            Size = size,
            HorizontalWalls = hWalls,
            VerticalWalls = vWalls,
            MissionCells = missionCells,
            GoalCell = goal,
            StartCell = start,
            SolutionPath = solution
        };
    }

    // ── BFS ────────────────────────────────────────────────────────────────
    public static List<int> Bfs(int from, int to, int size, bool[,] hW, bool[,] vW)
    {
        var parent = new int[size * size];
        for (int i = 0; i < parent.Length; i++) parent[i] = -1;
        var queue = new Queue<int>();
        queue.Enqueue(from);
        parent[from] = from;

        while (queue.Count > 0)
        {
            int cur = queue.Dequeue();
            if (cur == to) break;
            foreach (int nb in Neighbors(cur, size, hW, vW))
            {
                if (parent[nb] < 0) { parent[nb] = cur; queue.Enqueue(nb); }
            }
        }

        // Reconstruct
        var path = new List<int>();
        int c = to;
        while (c != from) { path.Add(c); c = parent[c]; if (c < 0) return new List<int>(); }
        path.Add(from);
        path.Reverse();
        return path;
    }

    // ── Utilitaires ────────────────────────────────────────────────────────
    private static List<int> UnvisitedNeighbors(int cell, int size, bool[] visited)
    {
        var list = new List<int>();
        int r = cell / size, c = cell % size;
        if (r > 0 && !visited[cell - size]) list.Add(cell - size);
        if (r < size - 1 && !visited[cell + size]) list.Add(cell + size);
        if (c > 0 && !visited[cell - 1]) list.Add(cell - 1);
        if (c < size - 1 && !visited[cell + 1]) list.Add(cell + 1);
        return list;
    }

    private static IEnumerable<int> Neighbors(int cell, int size, bool[,] hW, bool[,] vW)
    {
        int r = cell / size, c = cell % size;
        if (r > 0 && !hW[r - 1, c]) yield return cell - size;
        if (r < size - 1 && !hW[r, c]) yield return cell + size;
        if (c > 0 && !vW[r, c - 1]) yield return cell - 1;
        if (c < size - 1 && !vW[r, c]) yield return cell + 1;
    }

    private static void RemoveWall(int a, int b, int size, bool[,] hW, bool[,] vW)
    {
        int ra = a / size, ca = a % size;
        int rb = b / size, cb = b % size;
        if (ra == rb) vW[ra, Math.Min(ca, cb)] = false;
        else hW[Math.Min(ra, rb), ca] = false;
    }

    // ── Sérialisation des murs pour le client ──────────────────────────────
    public static int[][] SerializeWalls(bool[,] walls)
    {
        int rows = walls.GetLength(0), cols = walls.GetLength(1);
        var result = new int[rows][];
        for (int r = 0; r < rows; r++)
        {
            result[r] = new int[cols];
            for (int c = 0; c < cols; c++)
                result[r][c] = walls[r, c] ? 1 : 0;
        }
        return result;
    }
}
