using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

public class WfcQuadGenerator : MonoBehaviour
{
    public enum TileType
    {
        Water = 0,
        Sand = 1,
        Grass = 2,
        Mountain = 3
    }

    [Header("Grid")]
    [Min(1)] public int width = 24;
    [Min(1)] public int height = 24;
    [Min(0.1f)] public float spacing = 1f;

    [Header("Source Example (W,S,G,M)")]
    [TextArea(4, 14)]
    public string examplePattern =
        "WWSSGG\n" +
        "WSSGGG\n" +
        "SSGGMM\n" +
        "GGGMMM";

    public bool allowUnobservedAdjacency = true;

    [Header("Generation")]
    public bool useDeterministicSeed = true;
    public int seed = 12345;
    [Min(1)] public int maxAttempts = 20;

    [Header("Stats GUI")]
    public bool showStatsGUI = true;
    public Vector2 statsGuiPosition = new Vector2(10f, 10f);
    public Vector2 statsGuiSize = new Vector2(360f, 250f);

    [Header("Stepwise Debug")]
    public bool enableStepwiseDebug = true;
    [Min(0f)] public float collapseStepDelay = 0.12f;
    [Min(0f)] public float propagationStepDelay = 0.05f;
    [Min(0f)] public float collapsedLift = 0.08f;
    public Color unresolvedColor = new Color(0.15f, 0.15f, 0.15f);
    public Color focusColor = new Color(1f, 0.4f, 0.15f);
    public Color propagationColor = new Color(1f, 0.9f, 0.2f);
    public Color constrainedColor = new Color(0.95f, 0.45f, 0.95f);
    public Color contradictionColor = new Color(1f, 0.1f, 0.1f);

    [Header("Visuals")]
    public GameObject quadPrefab;
    public Vector2 quadScale = new Vector2(1f, 1f);
    public bool useMaterials = false;
    public Material waterMaterial;
    public Material sandMaterial;
    public Material grassMaterial;
    public Material mountainMaterial;
    public Color waterColor = new Color(0.15f, 0.45f, 0.9f);
    public Color sandColor = new Color(0.93f, 0.83f, 0.57f);
    public Color grassColor = new Color(0.2f, 0.7f, 0.25f);
    public Color mountainColor = new Color(0.55f, 0.55f, 0.55f);

    private const int TileCount = 4;
    private const int DirCount = 4;
    private const int AllMask = (1 << TileCount) - 1;

    private readonly Vector2Int[] directions =
    {
        new Vector2Int(0, 1),
        new Vector2Int(0, -1),
        new Vector2Int(1, 0),
        new Vector2Int(-1, 0)
    };

    private int[,] adjacencyMasks = new int[DirCount, TileCount];
    private float[] tileWeights = new float[TileCount];
    private TileType[,] lastResult;
    private GameObject[,] tileObjects;
    private Renderer[,] tileRenderers;
    private Vector3[,] tileBasePositions;
    private Coroutine stepwiseRoutine;
    private bool isGenerating;
    private string generationMode = "Idle";
    private string generationPhase = "Idle";
    private int statsCurrentAttempt;
    private int statsCollapseSteps;
    private int statsPropagationReductions;
    private int statsCollapsedCells;
    private int statsUnresolvedCells;
    private int statsContradictions;
    private bool statsLastSuccess;
    private float statsGenerationDuration;
    private float statsGenerationStartTime;

    public bool Generate()
    {
        StopStepwiseGeneration();

        if (!BuildRulesFromExample())
            return false;

        BeginStatsSession("Instant");

        int baseSeed = useDeterministicSeed ? seed : UnityEngine.Random.Range(int.MinValue, int.MaxValue);

        for (int attempt = 0; attempt < Mathf.Max(1, maxAttempts); attempt++)
        {
            statsCurrentAttempt = attempt + 1;
            generationPhase = "Collapsing";

            System.Random rng = new System.Random(baseSeed + attempt * 9973);
            if (TryCollapse(rng, out TileType[,] result))
            {
                lastResult = result;
                BuildVisualGrid(result);
                EndStatsSession(true, "Completed");
                Debug.Log("WFC generation succeeded on attempt " + (attempt + 1) + ".");
                return true;
            }

            statsContradictions++;
            generationPhase = "Retrying";
        }

        EndStatsSession(false, "Failed");
        Debug.LogWarning("WFC failed to find a valid solution. Try a richer example pattern or enable allowUnobservedAdjacency.");
        return false;
    }

    public void ClearGrid()
    {
        ClearGridInternal(true, true);
    }

    public void StartStepwiseGeneration()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("Stepwise generation uses coroutine timing and must run in Play Mode.");
            return;
        }

        StopStepwiseGeneration();
        BeginStatsSession("Stepwise");
        stepwiseRoutine = StartCoroutine(GenerateStepwiseRoutine());
    }

    public void StopStepwiseGeneration()
    {
        if (stepwiseRoutine != null)
        {
            StopCoroutine(stepwiseRoutine);
            stepwiseRoutine = null;
            if (isGenerating)
                EndStatsSession(false, "Stopped");
        }
    }

    public string DescribeRules()
    {
        List<string> lines = new List<string>(TileCount * DirCount);

        for (int tile = 0; tile < TileCount; tile++)
        {
            for (int dir = 0; dir < DirCount; dir++)
            {
                int mask = adjacencyMasks[dir, tile];
                lines.Add(((TileType)tile) + " " + DirectionName(dir) + " -> " + MaskToTileList(mask));
            }
        }

        return string.Join("\n", lines);
    }

    private bool BuildRulesFromExample()
    {
        if (!TryParseExample(examplePattern, out TileType[,] sample, out int sampleWidth, out int sampleHeight))
            return false;

        adjacencyMasks = new int[DirCount, TileCount];
        tileWeights = new float[TileCount];

        for (int y = 0; y < sampleHeight; y++)
        {
            for (int x = 0; x < sampleWidth; x++)
            {
                TileType center = sample[x, y];
                int centerIndex = (int)center;
                tileWeights[centerIndex] += 1f;

                for (int dir = 0; dir < DirCount; dir++)
                {
                    int nx = x + directions[dir].x;
                    int ny = y + directions[dir].y;

                    if (nx < 0 || ny < 0 || nx >= sampleWidth || ny >= sampleHeight)
                        continue;

                    TileType neighbor = sample[nx, ny];
                    adjacencyMasks[dir, centerIndex] |= 1 << (int)neighbor;
                }
            }
        }

        for (int tile = 0; tile < TileCount; tile++)
        {
            if (tileWeights[tile] <= 0f)
            {
                Debug.LogWarning(((TileType)tile) + " is not present in the example and will not appear in output.");
                continue;
            }

            for (int dir = 0; dir < DirCount; dir++)
            {
                if (adjacencyMasks[dir, tile] == 0)
                    adjacencyMasks[dir, tile] = allowUnobservedAdjacency ? AllMask : 1 << tile;
            }
        }

        return true;
    }

    private bool TryCollapse(System.Random rng, out TileType[,] result)
    {
        result = null;
        int[,] masks = new int[width, height];
        bool[,] collapsed = new bool[width, height];

        for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
                masks[x, y] = AllMask;

        int unresolved = width * height;
        statsUnresolvedCells = unresolved;
        statsCollapsedCells = 0;
        Queue<Vector2Int> queue = new Queue<Vector2Int>();

        while (unresolved > 0)
        {
            if (!SelectCellWithLowestEntropy(masks, collapsed, rng, out Vector2Int target))
                return false;

            statsCollapseSteps++;
            int chosenMask = PickWeightedTileMask(masks[target.x, target.y], rng);
            if (chosenMask == 0)
                return false;

            masks[target.x, target.y] = chosenMask;
            collapsed[target.x, target.y] = true;
            unresolved--;
            statsUnresolvedCells = unresolved;
            statsCollapsedCells = width * height - unresolved;

            queue.Enqueue(target);
            if (!Propagate(masks, queue))
                return false;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (!collapsed[x, y] && IsSingleBit(masks[x, y]))
                    {
                        collapsed[x, y] = true;
                        unresolved--;
                        statsUnresolvedCells = unresolved;
                        statsCollapsedCells = width * height - unresolved;
                    }
                }
            }
        }

        result = new TileType[width, height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
                result[x, y] = (TileType)SingleBitToIndex(masks[x, y]);
        }

        return true;
    }

    private IEnumerator GenerateStepwiseRoutine()
    {
        if (!BuildRulesFromExample())
        {
            stepwiseRoutine = null;
            yield break;
        }

        int baseSeed = useDeterministicSeed ? seed : UnityEngine.Random.Range(int.MinValue, int.MaxValue);
        bool success = false;
        TileType[,] result = null;

        for (int attempt = 0; attempt < Mathf.Max(1, maxAttempts); attempt++)
        {
            statsCurrentAttempt = attempt + 1;
            generationPhase = "Initialize Attempt";

            int[,] masks = new int[width, height];
            bool[,] collapsed = new bool[width, height];

            for (int x = 0; x < width; x++)
                for (int y = 0; y < height; y++)
                    masks[x, y] = AllMask;

            EnsureTileVisualGrid();
            RefreshAllTileVisuals(masks, collapsed);

            System.Random rng = new System.Random(baseSeed + attempt * 9973);
            Queue<Vector2Int> queue = new Queue<Vector2Int>();
            int unresolved = width * height;
            statsUnresolvedCells = unresolved;
            statsCollapsedCells = 0;
            bool contradiction = false;

            while (unresolved > 0)
            {
                generationPhase = "Selecting Cell";
                if (!SelectCellWithLowestEntropy(masks, collapsed, rng, out Vector2Int target))
                {
                    contradiction = true;
                    break;
                }

                statsCollapseSteps++;
                HighlightCell(target, focusColor, collapsed[target.x, target.y] ? collapsedLift : 0f);
                if (collapseStepDelay > 0f)
                    yield return new WaitForSeconds(collapseStepDelay);

                int chosenMask = PickWeightedTileMask(masks[target.x, target.y], rng);
                if (chosenMask == 0)
                {
                    contradiction = true;
                    break;
                }

                masks[target.x, target.y] = chosenMask;
                if (!collapsed[target.x, target.y])
                {
                    collapsed[target.x, target.y] = true;
                    unresolved--;
                    statsUnresolvedCells = unresolved;
                    statsCollapsedCells = width * height - unresolved;
                }

                RefreshCellVisual(target, masks[target.x, target.y], true, false);
                queue.Enqueue(target);
                generationPhase = "Propagating";

                while (queue.Count > 0)
                {
                    Vector2Int current = queue.Dequeue();
                    HighlightCell(current, propagationColor, collapsed[current.x, current.y] ? collapsedLift : 0f);

                    int currentMask = masks[current.x, current.y];

                    for (int dir = 0; dir < DirCount; dir++)
                    {
                        int nx = current.x + directions[dir].x;
                        int ny = current.y + directions[dir].y;

                        if (nx < 0 || ny < 0 || nx >= width || ny >= height)
                            continue;

                        int allowedNeighborMask = AllowedMaskForDirection(currentMask, dir);
                        int previousNeighborMask = masks[nx, ny];
                        int reducedNeighborMask = previousNeighborMask & allowedNeighborMask;

                        if (reducedNeighborMask == 0)
                        {
                            contradiction = true;
                            HighlightCell(new Vector2Int(nx, ny), contradictionColor, 0f);
                            break;
                        }

                        if (reducedNeighborMask != previousNeighborMask)
                        {
                            Vector2Int neighbor = new Vector2Int(nx, ny);
                            masks[nx, ny] = reducedNeighborMask;
                            queue.Enqueue(neighbor);
                            statsPropagationReductions++;

                            bool becameCollapsed = false;
                            if (!collapsed[nx, ny] && IsSingleBit(reducedNeighborMask))
                            {
                                collapsed[nx, ny] = true;
                                unresolved--;
                                statsUnresolvedCells = unresolved;
                                statsCollapsedCells = width * height - unresolved;
                                becameCollapsed = true;
                            }

                            RefreshCellVisual(neighbor, reducedNeighborMask, becameCollapsed, true);
                        }
                    }

                    if (contradiction)
                        break;

                    if (propagationStepDelay > 0f)
                        yield return new WaitForSeconds(propagationStepDelay);

                    RefreshCellVisual(current, masks[current.x, current.y], collapsed[current.x, current.y], false);
                }

                if (contradiction)
                    break;
            }

            if (!contradiction)
            {
                result = new TileType[width, height];
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                        result[x, y] = (TileType)SingleBitToIndex(masks[x, y]);
                }

                success = true;
                break;
            }

            if (attempt < maxAttempts - 1)
            {
                statsContradictions++;
                generationPhase = "Retrying";
                yield return new WaitForSeconds(Mathf.Max(collapseStepDelay, 0.05f));
            }
        }

        if (success)
        {
            lastResult = result;
            BuildVisualGrid(result);
            EndStatsSession(true, "Completed");
            Debug.Log("Stepwise WFC generation succeeded.");
        }
        else
        {
            statsContradictions++;
            EndStatsSession(false, "Failed");
            Debug.LogWarning("Stepwise WFC failed after max attempts. Try a richer example pattern or enable allowUnobservedAdjacency.");
        }

        stepwiseRoutine = null;
    }

    private bool SelectCellWithLowestEntropy(int[,] masks, bool[,] collapsed, System.Random rng, out Vector2Int selected)
    {
        selected = default;
        int bestEntropy = int.MaxValue;
        List<Vector2Int> candidates = new List<Vector2Int>();

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (collapsed[x, y])
                    continue;

                int mask = masks[x, y];
                int entropy = BitCount(mask);

                if (entropy <= 0)
                    return false;

                if (entropy == 1)
                    continue;

                if (entropy < bestEntropy)
                {
                    bestEntropy = entropy;
                    candidates.Clear();
                    candidates.Add(new Vector2Int(x, y));
                }
                else if (entropy == bestEntropy)
                {
                    candidates.Add(new Vector2Int(x, y));
                }
            }
        }

        if (candidates.Count == 0)
        {
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (!collapsed[x, y])
                    {
                        selected = new Vector2Int(x, y);
                        return true;
                    }
                }
            }

            return false;
        }

        selected = candidates[rng.Next(candidates.Count)];
        return true;
    }

    private bool Propagate(int[,] masks, Queue<Vector2Int> queue)
    {
        while (queue.Count > 0)
        {
            Vector2Int current = queue.Dequeue();
            int currentMask = masks[current.x, current.y];

            for (int dir = 0; dir < DirCount; dir++)
            {
                int nx = current.x + directions[dir].x;
                int ny = current.y + directions[dir].y;

                if (nx < 0 || ny < 0 || nx >= width || ny >= height)
                    continue;

                int allowedNeighborMask = AllowedMaskForDirection(currentMask, dir);
                int previousNeighborMask = masks[nx, ny];
                int reducedNeighborMask = previousNeighborMask & allowedNeighborMask;

                if (reducedNeighborMask == 0)
                    return false;

                if (reducedNeighborMask != previousNeighborMask)
                {
                    masks[nx, ny] = reducedNeighborMask;
                    queue.Enqueue(new Vector2Int(nx, ny));
                    statsPropagationReductions++;
                }
            }
        }

        return true;
    }

    private int AllowedMaskForDirection(int sourceMask, int dir)
    {
        int allowed = 0;

        for (int tile = 0; tile < TileCount; tile++)
        {
            int tileBit = 1 << tile;
            if ((sourceMask & tileBit) == 0)
                continue;

            allowed |= adjacencyMasks[dir, tile];
        }

        return allowed;
    }

    private int PickWeightedTileMask(int sourceMask, System.Random rng)
    {
        float totalWeight = 0f;

        for (int tile = 0; tile < TileCount; tile++)
        {
            if ((sourceMask & (1 << tile)) == 0)
                continue;

            totalWeight += Mathf.Max(0f, tileWeights[tile]);
        }

        if (totalWeight <= 0f)
            return 0;

        float pick = (float)rng.NextDouble() * totalWeight;
        float running = 0f;

        for (int tile = 0; tile < TileCount; tile++)
        {
            int tileBit = 1 << tile;
            if ((sourceMask & tileBit) == 0)
                continue;

            running += Mathf.Max(0f, tileWeights[tile]);
            if (pick <= running)
                return tileBit;
        }

        for (int tile = TileCount - 1; tile >= 0; tile--)
        {
            int tileBit = 1 << tile;
            if ((sourceMask & tileBit) != 0)
                return tileBit;
        }

        return 0;
    }

    private void BuildVisualGrid(TileType[,] result)
    {
        ClearGridInternal(false, false);

        tileObjects = new GameObject[width, height];
        tileRenderers = new Renderer[width, height];
        tileBasePositions = new Vector3[width, height];

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                TileType tile = result[x, y];
                GameObject tileObj = CreateTileObject(x, y);
                tileObj.name = "Tile " + x + "," + y + " (" + tile + ")";

                tileObjects[x, y] = tileObj;
                tileBasePositions[x, y] = tileObj.transform.localPosition;

                Renderer renderer = tileObj.GetComponent<Renderer>();
                if (renderer != null)
                {
                    tileRenderers[x, y] = renderer;
                    ApplyVisual(renderer, tile);
                }
            }
        }
    }

    private void EnsureTileVisualGrid()
    {
        if (tileObjects != null && tileObjects.GetLength(0) == width && tileObjects.GetLength(1) == height)
            return;

        ClearGridInternal(false, false);

        tileObjects = new GameObject[width, height];
        tileRenderers = new Renderer[width, height];
        tileBasePositions = new Vector3[width, height];

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                GameObject tileObj = CreateTileObject(x, y);
                tileObj.name = "Tile " + x + "," + y;
                tileObjects[x, y] = tileObj;
                tileBasePositions[x, y] = tileObj.transform.localPosition;
                tileRenderers[x, y] = tileObj.GetComponent<Renderer>();
            }
        }
    }

    private void RefreshAllTileVisuals(int[,] masks, bool[,] collapsed)
    {
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
                RefreshCellVisual(new Vector2Int(x, y), masks[x, y], collapsed[x, y], false);
        }
    }

    private void RefreshCellVisual(Vector2Int cell, int mask, bool isCollapsed, bool justConstrained)
    {
        if (tileRenderers == null)
            return;

        Renderer renderer = tileRenderers[cell.x, cell.y];
        if (renderer == null)
            return;

        if (mask == 0)
        {
            ApplyDebugColor(renderer, contradictionColor);
            SetCellYOffset(cell, 0f);
            return;
        }

        if (isCollapsed && IsSingleBit(mask))
        {
            TileType tile = (TileType)SingleBitToIndex(mask);
            if (enableStepwiseDebug)
                ApplyDebugColor(renderer, ColorForTile(tile));
            else
                ApplyVisual(renderer, tile);

            SetCellYOffset(cell, collapsedLift);
            return;
        }

        if (justConstrained && enableStepwiseDebug)
            ApplyDebugColor(renderer, constrainedColor);
        else if (enableStepwiseDebug)
            ApplyDebugColor(renderer, Color.Lerp(unresolvedColor, ColorForMask(mask), 0.7f));
        else
            ApplyDebugColor(renderer, unresolvedColor);

        SetCellYOffset(cell, 0f);
    }

    private void HighlightCell(Vector2Int cell, Color color, float yOffset)
    {
        if (!enableStepwiseDebug || tileRenderers == null)
            return;

        Renderer renderer = tileRenderers[cell.x, cell.y];
        if (renderer == null)
            return;

        ApplyDebugColor(renderer, color);
        SetCellYOffset(cell, yOffset);
    }

    private void SetCellYOffset(Vector2Int cell, float yOffset)
    {
        if (tileObjects == null || tileBasePositions == null)
            return;

        GameObject obj = tileObjects[cell.x, cell.y];
        if (obj == null)
            return;

        Vector3 basePosition = tileBasePositions[cell.x, cell.y];
        obj.transform.localPosition = new Vector3(basePosition.x, basePosition.y + yOffset, basePosition.z);
    }

    private void ApplyDebugColor(Renderer renderer, Color color)
    {
        if (renderer == null)
            return;

        renderer.material.color = color;
    }

    private Color ColorForMask(int mask)
    {
        int count = 0;
        Color blended = Color.black;

        for (int tile = 0; tile < TileCount; tile++)
        {
            int tileBit = 1 << tile;
            if ((mask & tileBit) == 0)
                continue;

            blended += ColorForTile((TileType)tile);
            count++;
        }

        return count > 0 ? blended / count : contradictionColor;
    }

    private GameObject CreateTileObject(int x, int y)
    {
        GameObject obj;

        if (quadPrefab != null)
        {
            obj = Instantiate(quadPrefab, transform);
        }
        else
        {
            obj = GameObject.CreatePrimitive(PrimitiveType.Quad);
            obj.transform.SetParent(transform, false);
            obj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        }

        obj.transform.localPosition = new Vector3(x * spacing, 0f, y * spacing);

        if (quadPrefab == null)
            obj.transform.localScale = new Vector3(quadScale.x, quadScale.y, 1f);

        return obj;
    }

    private void ApplyVisual(Renderer renderer, TileType tile)
    {
        if (useMaterials)
        {
            Material mat = MaterialForTile(tile);
            if (mat != null)
                renderer.sharedMaterial = mat;
            return;
        }

        renderer.material.color = ColorForTile(tile);
    }

    private Material MaterialForTile(TileType tile)
    {
        switch (tile)
        {
            case TileType.Water:
                return waterMaterial;
            case TileType.Sand:
                return sandMaterial;
            case TileType.Grass:
                return grassMaterial;
            case TileType.Mountain:
                return mountainMaterial;
            default:
                return null;
        }
    }

    private Color ColorForTile(TileType tile)
    {
        switch (tile)
        {
            case TileType.Water:
                return waterColor;
            case TileType.Sand:
                return sandColor;
            case TileType.Grass:
                return grassColor;
            case TileType.Mountain:
                return mountainColor;
            default:
                return Color.magenta;
        }
    }

    private bool TryParseExample(string raw, out TileType[,] sample, out int sampleWidth, out int sampleHeight)
    {
        sample = null;
        sampleWidth = 0;
        sampleHeight = 0;

        if (string.IsNullOrWhiteSpace(raw))
        {
            Debug.LogWarning("Example pattern is empty.");
            return false;
        }

        string[] split = raw.Replace("\r", string.Empty).Split('\n');
        List<string> rows = new List<string>();

        for (int i = 0; i < split.Length; i++)
        {
            string cleaned = split[i].Replace(" ", string.Empty).Trim();
            if (!string.IsNullOrEmpty(cleaned))
                rows.Add(cleaned);
        }

        if (rows.Count == 0)
        {
            Debug.LogWarning("Example pattern did not contain any valid rows.");
            return false;
        }

        sampleWidth = rows[0].Length;
        sampleHeight = rows.Count;

        for (int row = 1; row < rows.Count; row++)
        {
            if (rows[row].Length != sampleWidth)
            {
                Debug.LogWarning("All rows in example pattern must have equal length.");
                return false;
            }
        }

        sample = new TileType[sampleWidth, sampleHeight];

        for (int y = 0; y < sampleHeight; y++)
        {
            string row = rows[y];
            for (int x = 0; x < sampleWidth; x++)
            {
                if (!TryParseTile(row[x], out TileType tile))
                {
                    Debug.LogWarning("Invalid tile char '" + row[x] + "'. Use only W,S,G,M.");
                    return false;
                }

                sample[x, sampleHeight - 1 - y] = tile;
            }
        }

        return true;
    }

    private bool TryParseTile(char c, out TileType tile)
    {
        switch (char.ToUpperInvariant(c))
        {
            case 'W':
                tile = TileType.Water;
                return true;
            case 'S':
                tile = TileType.Sand;
                return true;
            case 'G':
                tile = TileType.Grass;
                return true;
            case 'M':
                tile = TileType.Mountain;
                return true;
            default:
                tile = TileType.Water;
                return false;
        }
    }

    private static bool IsSingleBit(int value)
    {
        return value != 0 && (value & (value - 1)) == 0;
    }

    private static int BitCount(int value)
    {
        int count = 0;
        while (value != 0)
        {
            value &= value - 1;
            count++;
        }

        return count;
    }

    private static int SingleBitToIndex(int value)
    {
        if (!IsSingleBit(value))
            return -1;

        int index = 0;
        while (value > 1)
        {
            value >>= 1;
            index++;
        }

        return index;
    }

    private static string DirectionName(int dir)
    {
        switch (dir)
        {
            case 0:
                return "North";
            case 1:
                return "South";
            case 2:
                return "East";
            case 3:
                return "West";
            default:
                return "?";
        }
    }

    private static string MaskToTileList(int mask)
    {
        if (mask == 0)
            return "<none>";

        List<string> names = new List<string>(TileCount);
        for (int tile = 0; tile < TileCount; tile++)
        {
            if ((mask & (1 << tile)) != 0)
                names.Add(((TileType)tile).ToString());
        }

        return string.Join(", ", names);
    }

    private void BeginStatsSession(string mode)
    {
        isGenerating = true;
        generationMode = mode;
        generationPhase = "Preparing";
        statsGenerationStartTime = Time.realtimeSinceStartup;
        statsGenerationDuration = 0f;
        statsLastSuccess = false;
        ResetStatsCounters();
    }

    private void ClearGridInternal(bool stopGeneration, bool resetStats)
    {
        if (stopGeneration)
            StopStepwiseGeneration();

        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            GameObject child = transform.GetChild(i).gameObject;
            if (Application.isPlaying)
                Destroy(child);
            else
                DestroyImmediate(child);
        }

        lastResult = null;
        tileObjects = null;
        tileRenderers = null;
        tileBasePositions = null;

        if (resetStats)
            ResetStatsCounters();
    }

    private void EndStatsSession(bool success, string phase)
    {
        statsLastSuccess = success;
        generationPhase = phase;
        isGenerating = false;
        statsGenerationDuration = Mathf.Max(0f, Time.realtimeSinceStartup - statsGenerationStartTime);
    }

    private void ResetStatsCounters()
    {
        statsCurrentAttempt = 0;
        statsCollapseSteps = 0;
        statsPropagationReductions = 0;
        statsCollapsedCells = 0;
        statsUnresolvedCells = Mathf.Max(0, width * height);
        statsContradictions = 0;
    }

    private void OnGUI()
    {
        if (!showStatsGUI)
            return;

        Rect panelRect = new Rect(statsGuiPosition.x, statsGuiPosition.y, statsGuiSize.x, statsGuiSize.y);
        GUILayout.BeginArea(panelRect, GUI.skin.box);
        GUILayout.Label("WFC Stats", GUI.skin.label);

        StringBuilder sb = new StringBuilder(256);
        int totalCells = Mathf.Max(1, width * height);
        float collapsedRatio = (float)statsCollapsedCells / totalCells;

        sb.AppendLine("Status: " + (isGenerating ? "Generating" : "Idle"));
        sb.AppendLine("Mode: " + generationMode);
        sb.AppendLine("Phase: " + generationPhase);
        sb.AppendLine("Attempt: " + statsCurrentAttempt + " / " + Mathf.Max(1, maxAttempts));
        sb.AppendLine("Collapsed: " + statsCollapsedCells + " / " + totalCells + " (" + (collapsedRatio * 100f).ToString("F1") + "%)");
        sb.AppendLine("Unresolved: " + Mathf.Max(0, statsUnresolvedCells));
        sb.AppendLine("Collapse Steps: " + statsCollapseSteps);
        sb.AppendLine("Propagation Reductions: " + statsPropagationReductions);
        sb.AppendLine("Contradictions: " + statsContradictions);
        sb.AppendLine("Last Success: " + (statsLastSuccess ? "Yes" : "No"));
        sb.AppendLine("Duration: " + statsGenerationDuration.ToString("F3") + "s");

        GUILayout.Label(sb.ToString(), GUI.skin.label);
        GUILayout.EndArea();
    }
}
