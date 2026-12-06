using System.Collections.Generic;
using UnityEngine;

// Generates an endless, Minecraft-style block landscape around the player: blocky rolling
// grassland, sandy shores, swamps, and mountain ranges with stone cliffs and snowy peaks.
// Every column of ground is a stack of 1x1x1 blocks with pixel-art textures.
// The world is built from square mesh chunks that are created ahead of the player
// and recycled once they fall far behind, so the area never runs out.
//
// Other scripts call InfiniteWorld.HeightAt(x, z) to place things on the ground.
public class InfiniteWorld : MonoBehaviour
{
    public static InfiniteWorld Instance { get; private set; }

    [Header("Chunks")]
    [SerializeField] private int chunkSize = 32;           // blocks (world units) per chunk side
    [SerializeField] private int viewDistanceChunks = 5;   // radius of loaded chunks around the player
    [SerializeField] private int chunksBuiltPerFrame = 2;

    [Header("Terrain Shape")]
    [Tooltip("0 = a new random world every time you press Play.")]
    [SerializeField] private int seed = 0;
    [SerializeField] private float hillHeight = 2.6f;
    [Tooltip("Average height of ordinary land above the world origin (in blocks).")]
    [SerializeField] private float landBase = 2f;
    [SerializeField] private float hillScale = 0.035f;
    [SerializeField] private float mountainHeight = 30f;
    [SerializeField] private float mountainScale = 0.02f;
    [SerializeField] private float mountainRegionScale = 0.006f;
    [SerializeField, Range(0f, 1f)] private float mountainCoverage = 0.5f;
    [Tooltip("Area around the starting point that is kept free of mountains and swamps.")]
    [SerializeField] private float safeRadius = 25f;

    [Header("Swamps")]
    [SerializeField] private float swampRegionScale = 0.008f;
    [SerializeField, Range(0f, 1f)] private float swampCoverage = 0.4f;
    [Tooltip("Height of the swamp water surface. Normal land always sits above this.")]
    [SerializeField] private float waterLevel = -1.5f;
    [SerializeField] private Color waterColor = new Color(0.17f, 0.40f, 0.62f, 0.78f);

    [Header("Atmosphere")]
    [SerializeField] private bool useFog = true;
    [SerializeField] private Color skyColor = new Color(0.62f, 0.78f, 0.98f);

    private readonly Dictionary<Vector2Int, GameObject> loadedChunks = new Dictionary<Vector2Int, GameObject>();
    private readonly Stack<GameObject> chunkPool = new Stack<GameObject>();
    private readonly List<Vector2Int> buildQueue = new List<Vector2Int>();
    private readonly List<Vector2Int> toUnload = new List<Vector2Int>();

    private Transform player;
    private Vector2 spawnCenter;
    private Vector2 hillOffset, regionOffset, mountainOffset, detailOffset, swampOffset, hummockOffset;
    private Material waterMaterial;
    private Material groundMaterial;
    private Vector2Int lastPlayerChunk = new Vector2Int(int.MinValue, int.MinValue);

    // Height of the top of the block column at a world position. Returns 0 if no world exists.
    public static float HeightAt(float x, float z)
    {
        return Instance != null ? Instance.ColumnHeight(Mathf.FloorToInt(x), Mathf.FloorToInt(z)) : 0f;
    }

    public static float HeightAt(Vector3 position) => HeightAt(position.x, position.z);

    // 0 = normal land, 1 = deep in a swamp
    public static float SwampAt(float x, float z)
    {
        if (Instance == null) return 0f;
        Instance.SampleTerrain(x, z, out float swamp);
        return swamp;
    }

    public static float SwampAt(Vector3 position) => SwampAt(position.x, position.z);

    // Swamp water surface height (the ground below this is under water)
    public static float WaterLevel => Instance != null ? Instance.waterLevel : float.NegativeInfinity;

    // Highest walkable surface: the ground, or the water surface where the ground is flooded
    public static float SurfaceAt(Vector3 position) => Mathf.Max(HeightAt(position), WaterLevel);

    // Moves along the ground like a Minecraft mob: it can step up at most maxStepUp blocks.
    // If the full step is blocked by a wall, it tries sliding along the X or Z axis instead.
    public static Vector3 SlideMove(Vector3 position, Vector3 step, float maxStepUp, out bool blocked)
    {
        blocked = false;
        step.y = 0f;
        float here = SurfaceAt(position);
        Vector3 full = position + step;
        if (SurfaceAt(full) - here <= maxStepUp) return full;

        blocked = true;
        if (Mathf.Abs(step.x) > 0.00001f)
        {
            Vector3 xOnly = position + new Vector3(step.x, 0f, 0f);
            if (SurfaceAt(xOnly) - here <= maxStepUp) return xOnly;
        }
        if (Mathf.Abs(step.z) > 0.00001f)
        {
            Vector3 zOnly = position + new Vector3(0f, 0f, step.z);
            if (SurfaceAt(zOnly) - here <= maxStepUp) return zOnly;
        }
        return position;
    }

    public int Seed { get; private set; }
    public int ChunkSize => chunkSize;
    public float MountainHeight => mountainHeight;
    public Vector2 SpawnCenter => spawnCenter;

    private ForestRenderer forest;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;

        Seed = seed != 0 ? seed : System.Environment.TickCount;
        System.Random rng = new System.Random(Seed);
        hillOffset = RandomOffset(rng);
        regionOffset = RandomOffset(rng);
        mountainOffset = RandomOffset(rng);
        detailOffset = RandomOffset(rng);
        swampOffset = RandomOffset(rng);
        hummockOffset = RandomOffset(rng);

        playerscript p = FindAnyObjectByType<playerscript>();
        if (p != null)
        {
            player = p.transform;
            spawnCenter = new Vector2(player.position.x, player.position.z);
        }

        // The old fixed-size terrain is replaced by the endless one.
        foreach (Terrain terrain in FindObjectsByType<Terrain>())
        {
            terrain.gameObject.SetActive(false);
        }

        groundMaterial = CreateGroundMaterial();
        SetupAtmosphere();
        CreateWater();

        forest = GetComponent<ForestRenderer>();
        if (forest == null) forest = gameObject.AddComponent<ForestRenderer>();

        if (FindAnyObjectByType<WorldVisuals>() == null)
        {
            gameObject.AddComponent<WorldVisuals>();
        }

        if (GetComponent<BlockyClouds>() == null)
        {
            gameObject.AddComponent<BlockyClouds>();
        }
    }

    private void Start()
    {
        // Build everything in view right away so the first frame isn't empty.
        UpdateChunkSets(force: true);
        while (buildQueue.Count > 0)
        {
            BuildNextChunk();
        }
    }

    private void Update()
    {
        if (player == null)
        {
            playerscript p = FindAnyObjectByType<playerscript>();
            if (p == null) return;
            player = p.transform;
        }

        UpdateChunkSets(force: false);

        for (int i = 0; i < chunksBuiltPerFrame && buildQueue.Count > 0; i++)
        {
            BuildNextChunk();
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    // ---------------------------------------------------------------- Height function

    // Height of a block column, in whole blocks
    private float ColumnHeight(int ix, int iz) => Mathf.Round(SampleTerrain(ix + 0.5f, iz + 0.5f, out _));

    private float SampleTerrain(float x, float z, out float swamp)
    {
        // Rolling grassland with small bumps on top
        float hills = (Mathf.PerlinNoise(x * hillScale + hillOffset.x, z * hillScale + hillOffset.y) - 0.5f) * 2f * hillHeight + landBase;
        hills += (Mathf.PerlinNoise(x * hillScale * 3.1f + hummockOffset.y, z * hillScale * 3.1f + hummockOffset.x) - 0.5f) * 1.2f;

        // Keep the starting area open
        float distFromSpawn = Vector2.Distance(new Vector2(x, z), spawnCenter);
        float awayFromSpawn = SmoothStep(safeRadius, safeRadius * 2f, distFromSpawn);

        // Large-scale noise decides where mountain ranges are
        float region = Mathf.PerlinNoise(x * mountainRegionScale + regionOffset.x, z * mountainRegionScale + regionOffset.y);
        float threshold = Mathf.Lerp(0.7f, 0.3f, mountainCoverage);
        float mask = SmoothStep(threshold, threshold + 0.15f, region);

        // Swamps: low flooded basins, only away from mountains
        float swampNoise = Mathf.PerlinNoise(x * swampRegionScale + swampOffset.x, z * swampRegionScale + swampOffset.y);
        float swampThreshold = Mathf.Lerp(0.72f, 0.35f, swampCoverage);
        swamp = SmoothStep(swampThreshold, swampThreshold + 0.1f, swampNoise) * (1f - mask) * awayFromSpawn;
        if (swamp > 0f)
        {
            // Muddy floor just under the water, with small hummocks and islands poking out
            float hummock = Mathf.PerlinNoise(x * 0.09f + hummockOffset.x, z * 0.09f + hummockOffset.y);
            float ripple = Mathf.PerlinNoise(x * 0.35f + hummockOffset.y, z * 0.35f + hummockOffset.x);
            float swampFloor = waterLevel - 0.7f + Mathf.Max(0f, hummock - 0.5f) * 5f + ripple * 0.35f;
            hills = Mathf.Lerp(hills, swampFloor, swamp);
        }

        if (mask <= 0f)
        {
            return hills;
        }

        // Ridged noise gives sharp crests and valleys
        float ridge = 1f - Mathf.Abs(Mathf.PerlinNoise(x * mountainScale + mountainOffset.x, z * mountainScale + mountainOffset.y) * 2f - 1f);
        ridge *= ridge;
        float detail = Mathf.PerlinNoise(x * mountainScale * 2.7f + detailOffset.x, z * mountainScale * 2.7f + detailOffset.y);
        float mountains = mask * (ridge * 0.8f + detail * 0.2f) * mountainHeight * awayFromSpawn;

        return hills + mountains;
    }

    private static float SmoothStep(float edge0, float edge1, float value)
    {
        float t = Mathf.Clamp01((value - edge0) / (edge1 - edge0));
        return t * t * (3f - 2f * t);
    }

    private static Vector2 RandomOffset(System.Random rng)
    {
        return new Vector2((float)rng.NextDouble() * 1000f, (float)rng.NextDouble() * 1000f);
    }

    // ---------------------------------------------------------------- Chunk streaming

    private Vector2Int ChunkCoordAt(Vector3 position)
    {
        return new Vector2Int(Mathf.FloorToInt(position.x / chunkSize), Mathf.FloorToInt(position.z / chunkSize));
    }

    private void UpdateChunkSets(bool force)
    {
        Vector3 center = player != null ? player.position : new Vector3(spawnCenter.x, 0f, spawnCenter.y);
        Vector2Int current = ChunkCoordAt(center);
        if (!force && current == lastPlayerChunk)
        {
            return;
        }
        lastPlayerChunk = current;

        // Unload chunks that are now too far away
        int unloadDistance = viewDistanceChunks + 1;
        toUnload.Clear();
        foreach (KeyValuePair<Vector2Int, GameObject> pair in loadedChunks)
        {
            Vector2Int d = pair.Key - current;
            if (d.x * d.x + d.y * d.y > unloadDistance * unloadDistance)
            {
                toUnload.Add(pair.Key);
            }
        }
        foreach (Vector2Int coord in toUnload)
        {
            GameObject chunk = loadedChunks[coord];
            loadedChunks.Remove(coord);
            chunk.SetActive(false);
            chunkPool.Push(chunk);
            if (forest != null) forest.OnChunkUnloaded(coord);
        }

        // Queue missing chunks, nearest first
        buildQueue.Clear();
        for (int dz = -viewDistanceChunks; dz <= viewDistanceChunks; dz++)
        {
            for (int dx = -viewDistanceChunks; dx <= viewDistanceChunks; dx++)
            {
                if (dx * dx + dz * dz > viewDistanceChunks * viewDistanceChunks) continue;
                Vector2Int coord = new Vector2Int(current.x + dx, current.y + dz);
                if (!loadedChunks.ContainsKey(coord))
                {
                    buildQueue.Add(coord);
                }
            }
        }
        buildQueue.Sort((a, b) => (a - current).sqrMagnitude.CompareTo((b - current).sqrMagnitude));
    }

    private void BuildNextChunk()
    {
        Vector2Int coord = buildQueue[0];
        buildQueue.RemoveAt(0);
        if (loadedChunks.ContainsKey(coord)) return;

        GameObject chunk = chunkPool.Count > 0 ? chunkPool.Pop() : CreateChunkObject();
        chunk.name = $"Chunk {coord.x},{coord.y}";
        chunk.transform.position = new Vector3(coord.x * chunkSize, 0f, coord.y * chunkSize);

        MeshFilter filter = chunk.GetComponent<MeshFilter>();
        MeshFilter waterFilter = chunk.transform.GetChild(0).GetComponent<MeshFilter>();
        BuildChunkMesh(filter.sharedMesh, waterFilter.sharedMesh, coord);

        MeshCollider meshCollider = chunk.GetComponent<MeshCollider>();
        meshCollider.sharedMesh = null; // force the collider to pick up the new shape
        meshCollider.sharedMesh = filter.sharedMesh;

        chunk.SetActive(true);
        loadedChunks[coord] = chunk;
        if (forest != null) forest.OnChunkLoaded(coord, this);
    }

    private GameObject CreateChunkObject()
    {
        GameObject chunk = new GameObject("Chunk");
        chunk.transform.SetParent(transform, false);
        chunk.tag = "ground"; // hazards and raindrops look for this tag

        Mesh mesh = new Mesh { name = "ChunkMesh" };
        mesh.MarkDynamic();
        chunk.AddComponent<MeshFilter>().sharedMesh = mesh;
        chunk.AddComponent<MeshRenderer>().sharedMaterial = groundMaterial;
        chunk.AddComponent<MeshCollider>();

        // Water tiles only sit over the flooded blocks of this chunk
        GameObject waterObject = new GameObject("Water");
        waterObject.transform.SetParent(chunk.transform, false);
        Mesh waterMesh = new Mesh { name = "ChunkWater" };
        waterMesh.MarkDynamic();
        waterObject.AddComponent<MeshFilter>().sharedMesh = waterMesh;
        MeshRenderer waterRenderer = waterObject.AddComponent<MeshRenderer>();
        waterRenderer.sharedMaterial = waterMaterial;
        waterRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        waterRenderer.receiveShadows = false;
        return chunk;
    }

    // ---------------------------------------------------------------- Block meshes

    // Tiles in the block texture atlas (left to right)
    private const int TileGrassTop = 0, TileGrassSide = 1, TileDirt = 2, TileStone = 3, TileSnowTop = 4,
        TileSnowSide = 5, TileSand = 6, TileMud = 7, TileMossTop = 8, TileMossSide = 9;
    private const int TileCount = 10, TilePixels = 16;

    private enum Surface { Grass, Moss, Stone, Snow, Sand, Mud }

    private int[] heightCache;
    private float[] swampCache;
    private readonly List<Vector3> meshVertices = new List<Vector3>();
    private readonly List<Vector3> meshNormals = new List<Vector3>();
    private readonly List<Vector2> meshUVs = new List<Vector2>();
    private readonly List<int> meshTriangles = new List<int>();
    private readonly List<Vector3> waterVertices = new List<Vector3>();
    private readonly List<int> waterTriangles = new List<int>();

    private void BuildChunkMesh(Mesh mesh, Mesh waterMesh, Vector2Int coord)
    {
        int n = chunkSize; // one block per world unit
        int w = n + 2;     // plus a one-block border so we know the neighbours' heights
        int originX = coord.x * chunkSize;
        int originZ = coord.y * chunkSize;

        if (heightCache == null || heightCache.Length != w * w) heightCache = new int[w * w];
        if (swampCache == null || swampCache.Length != w * w) swampCache = new float[w * w];

        for (int z = -1; z <= n; z++)
        {
            for (int x = -1; x <= n; x++)
            {
                int i = (z + 1) * w + (x + 1);
                heightCache[i] = Mathf.RoundToInt(SampleTerrain(originX + x + 0.5f, originZ + z + 0.5f, out float swamp));
                swampCache[i] = swamp;
            }
        }

        meshVertices.Clear();
        meshNormals.Clear();
        meshUVs.Clear();
        meshTriangles.Clear();
        waterVertices.Clear();
        waterTriangles.Clear();

        float snowLine = mountainHeight * 0.55f;
        float rockLine = mountainHeight * 0.3f;

        for (int z = 0; z < n; z++)
        {
            for (int x = 0; x < n; x++)
            {
                int i = (z + 1) * w + (x + 1);
                int h = heightCache[i];
                int left = heightCache[i - 1];
                int right = heightCache[i + 1];
                int back = heightCache[i - w];
                int front = heightCache[i + w];
                bool steep = h - Mathf.Min(Mathf.Min(left, right), Mathf.Min(back, front)) >= 3;

                Surface surface = PickSurface(h, swampCache[i], steep, originX + x, originZ + z, snowLine, rockLine);

                if (h < waterLevel)
                {
                    // A water tile on top of this flooded column
                    int ws = waterVertices.Count;
                    waterVertices.Add(new Vector3(x, waterLevel, z));
                    waterVertices.Add(new Vector3(x, waterLevel, z + 1));
                    waterVertices.Add(new Vector3(x + 1, waterLevel, z + 1));
                    waterVertices.Add(new Vector3(x + 1, waterLevel, z));
                    waterTriangles.Add(ws);
                    waterTriangles.Add(ws + 1);
                    waterTriangles.Add(ws + 2);
                    waterTriangles.Add(ws);
                    waterTriangles.Add(ws + 2);
                    waterTriangles.Add(ws + 3);
                }

                // Top face
                AddQuad(new Vector3(x, h, z), new Vector3(x, h, z + 1), new Vector3(x + 1, h, z + 1), new Vector3(x + 1, h, z),
                    Vector3.up, TopTile(surface));

                // Side faces down to each lower neighbour, one block at a time
                for (int y = h; y > left; y--)
                {
                    AddQuad(new Vector3(x, y - 1, z + 1), new Vector3(x, y, z + 1), new Vector3(x, y, z), new Vector3(x, y - 1, z),
                        Vector3.left, SideTile(surface, h - y));
                }
                for (int y = h; y > right; y--)
                {
                    AddQuad(new Vector3(x + 1, y - 1, z), new Vector3(x + 1, y, z), new Vector3(x + 1, y, z + 1), new Vector3(x + 1, y - 1, z + 1),
                        Vector3.right, SideTile(surface, h - y));
                }
                for (int y = h; y > back; y--)
                {
                    AddQuad(new Vector3(x, y - 1, z), new Vector3(x, y, z), new Vector3(x + 1, y, z), new Vector3(x + 1, y - 1, z),
                        Vector3.back, SideTile(surface, h - y));
                }
                for (int y = h; y > front; y--)
                {
                    AddQuad(new Vector3(x + 1, y - 1, z + 1), new Vector3(x + 1, y, z + 1), new Vector3(x, y, z + 1), new Vector3(x, y - 1, z + 1),
                        Vector3.forward, SideTile(surface, h - y));
                }
            }
        }

        mesh.Clear();
        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(meshVertices);
        mesh.SetNormals(meshNormals);
        mesh.SetUVs(0, meshUVs);
        mesh.SetTriangles(meshTriangles, 0);
        mesh.RecalculateBounds();

        waterMesh.Clear();
        waterMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        waterMesh.SetVertices(waterVertices);
        waterMesh.SetTriangles(waterTriangles, 0);
        waterMesh.RecalculateNormals();
        waterMesh.RecalculateBounds();
    }

    private Surface PickSurface(int h, float swamp, bool steep, int ix, int iz, float snowLine, float rockLine)
    {
        float jitter = Hash01(ix, iz);
        if (h < waterLevel) return swamp > 0.2f ? Surface.Mud : Surface.Sand;   // under water
        if (h >= snowLine - 1f + jitter * 3f) return Surface.Snow;
        if (steep || h >= rockLine + jitter * 3f) return Surface.Stone;
        if (h <= waterLevel + 0.6f) return swamp > 0.3f ? (jitter < 0.5f ? Surface.Mud : Surface.Moss) : Surface.Sand; // shoreline
        if (swamp > 0.3f) return Surface.Moss;
        return Surface.Grass;
    }

    private static int TopTile(Surface surface)
    {
        switch (surface)
        {
            case Surface.Moss: return TileMossTop;
            case Surface.Stone: return TileStone;
            case Surface.Snow: return TileSnowTop;
            case Surface.Sand: return TileSand;
            case Surface.Mud: return TileMud;
            default: return TileGrassTop;
        }
    }

    // depth 0 = the top block of the column, 1 = the block below it, ...
    private static int SideTile(Surface surface, int depth)
    {
        switch (surface)
        {
            case Surface.Grass: return depth == 0 ? TileGrassSide : depth <= 3 ? TileDirt : TileStone;
            case Surface.Moss: return depth == 0 ? TileMossSide : depth <= 3 ? TileDirt : TileStone;
            case Surface.Snow: return depth == 0 ? TileSnowSide : TileStone;
            case Surface.Sand: return depth <= 2 ? TileSand : TileStone;
            case Surface.Mud: return depth <= 2 ? TileMud : TileDirt;
            default: return TileStone;
        }
    }

    // a = bottom-left, b = top-left, c = top-right, d = bottom-right, as seen from outside the face
    private void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, int tile)
    {
        int start = meshVertices.Count;
        meshVertices.Add(a);
        meshVertices.Add(b);
        meshVertices.Add(c);
        meshVertices.Add(d);
        for (int k = 0; k < 4; k++) meshNormals.Add(normal);

        const float eps = 0.0005f;
        float u0 = (float)tile / TileCount + eps;
        float u1 = (float)(tile + 1) / TileCount - eps;
        meshUVs.Add(new Vector2(u0, eps));
        meshUVs.Add(new Vector2(u0, 1f - eps));
        meshUVs.Add(new Vector2(u1, 1f - eps));
        meshUVs.Add(new Vector2(u1, eps));

        meshTriangles.Add(start);
        meshTriangles.Add(start + 1);
        meshTriangles.Add(start + 2);
        meshTriangles.Add(start);
        meshTriangles.Add(start + 2);
        meshTriangles.Add(start + 3);
    }

    private static float Hash01(int x, int z)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + z * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFF) / 65535f;
        }
    }

    // ---------------------------------------------------------------- Look

    // Pixel-art block textures (16x16 each), generated at runtime and packed in one strip.
    private Material CreateGroundMaterial()
    {
        Texture2D atlas = new Texture2D(TileCount * TilePixels, TilePixels, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Point, // crisp pixels, no blur
            name = "BlockAtlas"
        };
        System.Random rng = new System.Random(4242);

        Color grass = new Color(0.40f, 0.68f, 0.25f);
        Color moss = new Color(0.32f, 0.46f, 0.20f);
        Color dirt = new Color(0.55f, 0.38f, 0.24f);
        Color stone = new Color(0.52f, 0.52f, 0.53f);
        Color snow = new Color(0.94f, 0.97f, 1.00f);
        Color sand = new Color(0.88f, 0.82f, 0.57f);
        Color mud = new Color(0.32f, 0.24f, 0.16f);

        for (int py = 0; py < TilePixels; py++)
        {
            for (int px = 0; px < TilePixels; px++)
            {
                SetTile(atlas, TileGrassTop, px, py, Speckle(rng, grass, 0.12f, 0.15f, 0.75f));
                SetTile(atlas, TileMossTop, px, py, Speckle(rng, moss, 0.12f, 0.2f, 0.7f));
                SetTile(atlas, TileDirt, px, py, Speckle(rng, dirt, 0.1f, 0.15f, 0.75f));
                SetTile(atlas, TileStone, px, py, Speckle(rng, stone, 0.08f, 0.12f, 0.7f));
                SetTile(atlas, TileSnowTop, px, py, Speckle(rng, snow, 0.03f, 0.08f, 0.93f));
                SetTile(atlas, TileSand, px, py, Speckle(rng, sand, 0.05f, 0.1f, 0.88f));
                SetTile(atlas, TileMud, px, py, Speckle(rng, mud, 0.1f, 0.15f, 0.7f));
            }
        }

        // Side tiles: a soil/stone block with a ragged strip of grass, moss or snow along the top
        for (int px = 0; px < TilePixels; px++)
        {
            int grassStrip = 3 + rng.Next(3);
            int mossStrip = 2 + rng.Next(3);
            int snowStrip = 3 + rng.Next(3);
            for (int py = 0; py < TilePixels; py++)
            {
                bool inGrass = py >= TilePixels - grassStrip;
                bool inMoss = py >= TilePixels - mossStrip;
                bool inSnow = py >= TilePixels - snowStrip;
                SetTile(atlas, TileGrassSide, px, py, inGrass ? Speckle(rng, grass, 0.1f, 0.1f, 0.8f) : Speckle(rng, dirt, 0.1f, 0.15f, 0.75f));
                SetTile(atlas, TileMossSide, px, py, inMoss ? Speckle(rng, moss, 0.1f, 0.1f, 0.8f) : Speckle(rng, dirt, 0.1f, 0.15f, 0.75f));
                SetTile(atlas, TileSnowSide, px, py, inSnow ? Speckle(rng, snow, 0.03f, 0.05f, 0.93f) : Speckle(rng, stone, 0.08f, 0.12f, 0.7f));
            }
        }
        atlas.Apply(false, false);

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");

        Material material = new Material(shader) { name = "BlockGround" };
        material.SetTexture("_BaseMap", atlas);
        material.SetTexture("_MainTex", atlas);
        material.SetColor("_BaseColor", Color.white);
        material.SetFloat("_Smoothness", 0f);
        material.SetFloat("_Glossiness", 0f);
        material.SetFloat("_SpecularHighlights", 0f);
        material.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        return material;
    }

    private static void SetTile(Texture2D atlas, int tile, int px, int py, Color color)
    {
        atlas.SetPixel(tile * TilePixels + px, py, color);
    }

    // Base colour with per-pixel brightness noise, plus occasional darker specks
    private static Color Speckle(System.Random rng, Color baseColor, float variation, float speckChance, float speckDarkness)
    {
        float v = 1f + ((float)rng.NextDouble() * 2f - 1f) * variation;
        if (rng.NextDouble() < speckChance) v *= speckDarkness;
        Color c = baseColor * v;
        c.a = 1f;
        return c;
    }

    // Glossy, see-through blue water material shared by every chunk's water tiles
    private void CreateWater()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        Material material = new Material(shader) { name = "Water" };
        material.SetColor("_BaseColor", waterColor);
        material.SetColor("_Color", waterColor);
        material.SetFloat("_Smoothness", 0.92f);
        material.SetFloat("_Glossiness", 0.92f);
        // URP transparent surface setup
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
        material.SetOverrideTag("RenderType", "Transparent");
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        waterMaterial = material;
    }

    private void SetupAtmosphere()
    {
        float viewDistance = viewDistanceChunks * chunkSize;

        if (useFog)
        {
            // Fog hides chunks popping in at the edge of the world
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = skyColor;
            RenderSettings.fogStartDistance = viewDistance * 0.45f;
            RenderSettings.fogEndDistance = viewDistance * 0.9f;
        }

        Camera cam = Camera.main;
        if (cam != null)
        {
            cam.farClipPlane = Mathf.Max(cam.farClipPlane, viewDistance + 50f);
            // Solid sky colour as a fallback; WorldVisuals swaps in a proper sky when it can
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = skyColor;
        }
    }
}
