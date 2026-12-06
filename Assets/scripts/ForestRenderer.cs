using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Scatters blocky, Minecraft-style plants and rocks over the endless block terrain:
//  - Land: spruce and oak trees made of blocks, leafy bushes and boulders. Forests and meadows come from a noise map.
//  - Swamps: bare dead trees, drooping mossy swamp trees, reed beds with cattails, and lily pads on the water.
// Everything is drawn with GPU instancing, so thousands of objects cost very little.
// Tall objects between the camera and the snake are hidden so they never block your view.
public class ForestRenderer : MonoBehaviour
{
    [Header("Land")]
    [SerializeField] private int treeCandidatesPerChunk = 45;
    [SerializeField] private int detailCandidatesPerChunk = 30;
    [SerializeField] private float forestScale = 0.012f;
    [SerializeField, Range(0f, 1f)] private float forestAmount = 0.55f;
    [SerializeField] private float clearRadiusAtStart = 8f;
    [SerializeField] private float maxSlopeDegrees = 40f;

    [Header("Swamp")]
    [SerializeField] private int swampCandidatesPerChunk = 90;

    [Header("View")]
    [Tooltip("Tall objects closer than this to the camera-to-snake line are hidden so they don't block the view.")]
    [SerializeField] private float viewCutawayRadius = 3.5f;

    // Palette columns
    private const int PaletteBark = 0, PalettePine = 1, PaletteOakA = 2, PaletteOakB = 3, PaletteSwampLeaves = 4,
        PaletteDeadWood = 5, PaletteReed = 6, PaletteLily = 7, PaletteRock = 8, PaletteCattail = 9;
    private const int PaletteColumns = 10;

    // Model types
    private const int Pine1 = 0, Pine2 = 1, Oak1 = 2, Oak2 = 3, Oak3 = 4, DeadTree1 = 5, DeadTree2 = 6,
        SwampTree = 7, Reeds = 8, LilyPads = 9, Rock = 10, Bush = 11, TypeCount = 12;

    private const int BatchSize = 511;

    private Mesh[] meshes;
    private bool[] isTall;
    private Material material;
    private readonly Dictionary<Vector2Int, List<PlacedObject>> chunkObjects = new Dictionary<Vector2Int, List<PlacedObject>>();
    private List<Matrix4x4>[] drawLists;
    private readonly Matrix4x4[] batch = new Matrix4x4[BatchSize];
    private Transform player;
    private Camera cam;

    private struct PlacedObject
    {
        public int type;
        public Vector3 position;
        public Matrix4x4 matrix;
    }

    private void Awake()
    {
        material = CreateMaterial();
        meshes = new Mesh[TypeCount];
        // Blocky models to match the block world
        meshes[Pine1] = BuildBlockSpruce(new System.Random(11));
        meshes[Pine2] = BuildBlockSpruce(new System.Random(23));
        meshes[Oak1] = BuildBlockOak(new System.Random(37), PaletteOakA, false);
        meshes[Oak2] = BuildBlockOak(new System.Random(41), PaletteOakB, false);
        meshes[Oak3] = BuildBlockOak(new System.Random(53), PaletteOakA, false);
        meshes[DeadTree1] = BuildBlockDeadTree(new System.Random(61));
        meshes[DeadTree2] = BuildBlockDeadTree(new System.Random(67));
        meshes[SwampTree] = BuildBlockOak(new System.Random(71), PaletteSwampLeaves, true);
        meshes[Reeds] = BuildReeds(new System.Random(79));
        meshes[LilyPads] = BuildLilyPads(new System.Random(83));
        meshes[Rock] = BuildBlockBoulder(new System.Random(89));
        meshes[Bush] = BuildBlockBush(new System.Random(97));

        isTall = new bool[TypeCount];
        foreach (int t in new[] { Pine1, Pine2, Oak1, Oak2, Oak3, DeadTree1, DeadTree2, SwampTree }) isTall[t] = true;

        drawLists = new List<Matrix4x4>[TypeCount];
        for (int i = 0; i < TypeCount; i++) drawLists[i] = new List<Matrix4x4>(2048);
    }

    // ---------------------------------------------------------------- Chunk hooks (called by InfiniteWorld)

    public void OnChunkLoaded(Vector2Int coord, InfiniteWorld world)
    {
        if (chunkObjects.ContainsKey(coord)) return;

        List<PlacedObject> objects = new List<PlacedObject>();
        System.Random rng = new System.Random(unchecked(coord.x * 73856093 ^ coord.y * 19349663 ^ world.Seed));
        float size = world.ChunkSize;
        float minNormalY = Mathf.Cos(maxSlopeDegrees * Mathf.Deg2Rad);
        float snowLine = world.MountainHeight * 0.45f;
        float waterLevel = InfiniteWorld.WaterLevel;

        // ---- Land trees
        for (int i = 0; i < treeCandidatesPerChunk; i++)
        {
            Vector2 p = RandomPoint(rng, coord, size);
            float keep = (float)rng.NextDouble();
            int variant = rng.Next(1000);
            float scale = Mathf.Lerp(0.75f, 1.35f, (float)rng.NextDouble());
            float yaw = (float)rng.NextDouble() * 360f;

            if (InfiniteWorld.SwampAt(p.x, p.y) > 0.25f) continue; // swamps get their own plants
            float forest = Mathf.PerlinNoise(p.x * forestScale + 500f + world.Seed % 1000, p.y * forestScale + 900f);
            float density = Mathf.Clamp01((forest - (1f - forestAmount)) * 3f);
            if (keep > density * 0.9f + 0.03f) continue;
            if (Vector2.Distance(p, world.SpawnCenter) < clearRadiusAtStart) continue;

            float h = InfiniteWorld.HeightAt(p.x, p.y);
            if (h > snowLine || h < waterLevel + 0.2f) continue;
            if (GroundNormal(p).y < minNormalY) continue;

            bool pine = h > snowLine * 0.35f || variant % 10 < 4;
            int type = pine ? Pine1 + variant % 2 : Oak1 + variant % 3;
            AddOnBlock(objects, type, p, variant);
        }

        // ---- Land details: bushes and boulders
        for (int i = 0; i < detailCandidatesPerChunk; i++)
        {
            Vector2 p = RandomPoint(rng, coord, size);
            float roll = (float)rng.NextDouble();
            float yaw = (float)rng.NextDouble() * 360f;
            float s = Mathf.Lerp(0.6f, 1.5f, (float)rng.NextDouble());
            float squash = Mathf.Lerp(0.55f, 0.9f, (float)rng.NextDouble());

            if (InfiniteWorld.SwampAt(p.x, p.y) > 0.25f) continue;
            if (Vector2.Distance(p, world.SpawnCenter) < clearRadiusAtStart * 0.5f) continue;
            float h = InfiniteWorld.HeightAt(p.x, p.y);
            if (h < waterLevel + 0.2f) continue;
            float normalY = GroundNormal(p).y;

            if (roll < 0.35f || h > snowLine * 0.5f || normalY < minNormalY)
            {
                // Rocks everywhere, more on slopes and in the mountains
                if (roll > 0.6f && normalY > minNormalY) continue;
                AddOnBlock(objects, Rock, p, (int)yaw);
            }
            else if (roll < 0.75f && h < snowLine * 0.4f)
            {
                AddOnBlock(objects, Bush, p, (int)yaw);
            }
        }

        // ---- Swamp plants
        for (int i = 0; i < swampCandidatesPerChunk; i++)
        {
            Vector2 p = RandomPoint(rng, coord, size);
            float roll = (float)rng.NextDouble();
            float keep = (float)rng.NextDouble();
            float yaw = (float)rng.NextDouble() * 360f;
            float s = Mathf.Lerp(0.7f, 1.3f, (float)rng.NextDouble());
            int variant = rng.Next(1000);

            float swamp = InfiniteWorld.SwampAt(p.x, p.y);
            if (swamp < 0.3f || keep > swamp) continue;

            float h = InfiniteWorld.HeightAt(p.x, p.y);
            float depth = waterLevel - h;

            if (depth > 0.35f)
            {
                // Open water: lily pads floating on the surface
                if (roll < 0.45f)
                {
                    Add(objects, LilyPads, new Vector3(p.x, waterLevel + 0.02f, p.y), yaw, Vector3.one * s);
                }
                else if (roll < 0.52f)
                {
                    // Drowned dead trees standing in the water
                    AddOnBlock(objects, DeadTree1 + variant % 2, p, variant);
                }
            }
            else if (depth > -0.4f)
            {
                // Shallows and shoreline: dense reed beds
                if (roll < 0.75f)
                {
                    Add(objects, Reeds, new Vector3(p.x, h - 0.05f, p.y), yaw, new Vector3(s, s * Mathf.Lerp(0.85f, 1.25f, keep), s));
                }
            }
            else
            {
                // Islands and banks: mossy swamp trees and dead snags
                if (roll < 0.25f)
                {
                    AddOnBlock(objects, SwampTree, p, variant);
                }
                else if (roll < 0.38f)
                {
                    AddOnBlock(objects, DeadTree1 + variant % 2, p, variant);
                }
                else if (roll < 0.6f)
                {
                    Add(objects, Reeds, new Vector3(p.x, h - 0.05f, p.y), yaw, Vector3.one * s * 0.8f);
                }
            }
        }

        chunkObjects[coord] = objects;
    }

    public void OnChunkUnloaded(Vector2Int coord)
    {
        chunkObjects.Remove(coord);
    }

    private static Vector2 RandomPoint(System.Random rng, Vector2Int coord, float size)
    {
        return new Vector2((coord.x + (float)rng.NextDouble()) * size, (coord.y + (float)rng.NextDouble()) * size);
    }

    private static Vector3 GroundNormal(Vector2 p)
    {
        const float e = 1.5f;
        return new Vector3(
            InfiniteWorld.HeightAt(p.x - e, p.y) - InfiniteWorld.HeightAt(p.x + e, p.y), 2f * e,
            InfiniteWorld.HeightAt(p.x, p.y - e) - InfiniteWorld.HeightAt(p.x, p.y + e)).normalized;
    }

    // Block models sit exactly on top of a block, centred on it, turned in 90 degree steps
    private static void AddOnBlock(List<PlacedObject> list, int type, Vector2 p, int rotationSeed)
    {
        float bx = Mathf.Floor(p.x) + 0.5f;
        float bz = Mathf.Floor(p.y) + 0.5f;
        float h = InfiniteWorld.HeightAt(bx, bz);
        Add(list, type, new Vector3(bx, h, bz), (Mathf.Abs(rotationSeed) % 4) * 90f, Vector3.one);
    }

    private static void Add(List<PlacedObject> list, int type, Vector3 position, float yaw, Vector3 scale)
    {
        list.Add(new PlacedObject
        {
            type = type,
            position = position,
            matrix = Matrix4x4.TRS(position, Quaternion.Euler(0f, yaw, 0f), scale)
        });
    }

    // ---------------------------------------------------------------- Drawing

    private void LateUpdate()
    {
        if (player == null)
        {
            playerscript p = FindAnyObjectByType<playerscript>();
            if (p != null) player = p.transform;
        }
        if (cam == null) cam = Camera.main;

        for (int i = 0; i < drawLists.Length; i++) drawLists[i].Clear();

        bool cutaway = player != null && cam != null;
        Vector2 a = Vector2.zero, b = Vector2.zero;
        if (cutaway)
        {
            a = new Vector2(cam.transform.position.x, cam.transform.position.z);
            b = new Vector2(player.position.x, player.position.z);
        }

        foreach (List<PlacedObject> objects in chunkObjects.Values)
        {
            for (int i = 0; i < objects.Count; i++)
            {
                PlacedObject obj = objects[i];
                if (cutaway && isTall[obj.type] &&
                    DistanceToSegment(new Vector2(obj.position.x, obj.position.z), a, b) < viewCutawayRadius)
                {
                    continue;
                }
                drawLists[obj.type].Add(obj.matrix);
            }
        }

        RenderParams rp = new RenderParams(material)
        {
            shadowCastingMode = ShadowCastingMode.On,
            receiveShadows = true,
            worldBounds = new Bounds(player != null ? player.position : Vector3.zero, Vector3.one * 2000f)
        };

        for (int type = 0; type < drawLists.Length; type++)
        {
            List<Matrix4x4> list = drawLists[type];
            for (int start = 0; start < list.Count; start += BatchSize)
            {
                int count = Mathf.Min(BatchSize, list.Count - start);
                list.CopyTo(start, batch, 0, count);
                Graphics.RenderMeshInstanced(rp, meshes[type], 0, batch, count);
            }
        }
    }

    private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = ab.sqrMagnitude > 0.0001f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
        return Vector2.Distance(p, a + ab * t);
    }

    // ---------------------------------------------------------------- Models

    private class MeshBuilder
    {
        public readonly List<Vector3> vertices = new List<Vector3>();
        public readonly List<Vector3> normals = new List<Vector3>();
        public readonly List<Vector2> uvs = new List<Vector2>();
        public readonly List<int> triangles = new List<int>();

        public Mesh ToMesh(string name)
        {
            Mesh mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    // U picks a palette column, V darkens lower parts (fake ambient occlusion)
    private static Vector2 PaletteUV(int column, float shade)
    {
        return new Vector2((column + 0.5f) / PaletteColumns, Mathf.Lerp(0.04f, 0.96f, Mathf.Clamp01(shade)));
    }

    private static void AddTube(MeshBuilder mb, Vector3 bottom, Vector3 top, float r0, float r1, int sides, int palette,
        float shadeBottom = 0.1f, float shadeTop = 0.8f)
    {
        Vector3 axis = (top - bottom).normalized;
        Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
        Vector3 side2 = Vector3.Cross(axis, side);

        int start = mb.vertices.Count;
        for (int ring = 0; ring <= 1; ring++)
        {
            Vector3 center = ring == 0 ? bottom : top;
            float r = ring == 0 ? r0 : r1;
            for (int s = 0; s <= sides; s++)
            {
                float angle = s * Mathf.PI * 2f / sides;
                Vector3 dir = side * Mathf.Cos(angle) + side2 * Mathf.Sin(angle);
                mb.vertices.Add(center + dir * r);
                mb.normals.Add(dir);
                mb.uvs.Add(PaletteUV(palette, ring == 0 ? shadeBottom : shadeTop));
            }
        }
        for (int s = 0; s < sides; s++)
        {
            int a = start + s, b = a + sides + 1;
            mb.triangles.AddRange(new[] { a, a + 1, b, a + 1, b + 1, b });
        }
    }

    private static void AddDroopingCone(MeshBuilder mb, System.Random rng, float baseY, float height, float radius, int sides, float treeHeight)
    {
        int apex = mb.vertices.Count;
        Vector3 apexPos = new Vector3(0f, baseY + height, 0f);
        mb.vertices.Add(apexPos);
        mb.normals.Add(Vector3.up);
        mb.uvs.Add(PaletteUV(PalettePine, apexPos.y / treeHeight + 0.15f));

        int rimStart = mb.vertices.Count;
        for (int s = 0; s <= sides; s++)
        {
            int si = s % sides;
            float angle = si * Mathf.PI * 2f / sides;
            float r = radius * (si % 2 == 0 ? 1f : 0.78f) * (0.9f + (float)rng.NextDouble() * 0.2f);
            float droop = height * (si % 2 == 0 ? 0.22f : 0.08f);
            Vector3 dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            Vector3 pos = new Vector3(dir.x * r, baseY - droop, dir.z * r);
            mb.vertices.Add(pos);
            mb.normals.Add((dir * height + Vector3.up * radius * 0.8f).normalized);
            mb.uvs.Add(PaletteUV(PalettePine, pos.y / treeHeight - 0.1f));
        }
        for (int s = 0; s < sides; s++)
        {
            mb.triangles.AddRange(new[] { apex, rimStart + s + 1, rimStart + s });
        }

        int under = mb.vertices.Count;
        mb.vertices.Add(new Vector3(0f, baseY + height * 0.15f, 0f));
        mb.normals.Add(Vector3.down);
        mb.uvs.Add(PaletteUV(PalettePine, 0f));
        for (int s = 0; s < sides; s++)
        {
            mb.triangles.AddRange(new[] { under, rimStart + s, rimStart + s + 1 });
        }
    }

    private static void AddBlob(MeshBuilder mb, System.Random rng, Vector3 center, Vector3 radii, int palette,
        float shadeBottomY, float shadeTopY, float lumpiness = 0.16f, float flattenBelow = 0.65f)
    {
        const int latSteps = 8, lonSteps = 12;
        float p1 = (float)rng.NextDouble() * 10f, p2 = (float)rng.NextDouble() * 10f, p3 = (float)rng.NextDouble() * 10f;
        int start = mb.vertices.Count;

        for (int lat = 0; lat <= latSteps; lat++)
        {
            float theta = lat * Mathf.PI / latSteps;
            for (int lon = 0; lon <= lonSteps; lon++)
            {
                float phi = (lon % lonSteps) * Mathf.PI * 2f / lonSteps;
                Vector3 dir = new Vector3(Mathf.Sin(theta) * Mathf.Cos(phi), Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Sin(phi));
                float lump = 1f + lumpiness * Mathf.Sin(dir.x * 5f + p1) * Mathf.Sin(dir.y * 4f + p2) + lumpiness * 0.6f * Mathf.Sin(dir.z * 7f + p3);
                Vector3 offset = Vector3.Scale(dir, radii) * lump;
                if (offset.y < 0f) offset.y *= flattenBelow;
                Vector3 pos = center + offset;
                mb.vertices.Add(pos);
                mb.normals.Add(dir);
                float shade = Mathf.InverseLerp(shadeBottomY, shadeTopY, pos.y) * 0.85f + Mathf.Max(0f, dir.y) * 0.15f;
                mb.uvs.Add(PaletteUV(palette, shade));
            }
        }

        int row = lonSteps + 1;
        for (int lat = 0; lat < latSteps; lat++)
        {
            for (int lon = 0; lon < lonSteps; lon++)
            {
                int a = start + lat * row + lon, b = a + row;
                mb.triangles.AddRange(new[] { a, a + 1, b, a + 1, b + 1, b });
            }
        }
    }

    private static float Rand(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);

    private static Mesh BuildPine(System.Random rng)
    {
        MeshBuilder mb = new MeshBuilder();
        float treeHeight = Rand(rng, 7f, 9f);
        AddTube(mb, Vector3.zero, new Vector3(0f, treeHeight * 0.55f, 0f), 0.22f, 0.12f, 7, PaletteBark);

        const int layers = 5;
        for (int i = 0; i < layers; i++)
        {
            float t = i / (float)(layers - 1);
            AddDroopingCone(mb, rng, Mathf.Lerp(1.4f, treeHeight * 0.78f, t), Mathf.Lerp(2.6f, 1.9f, t), Mathf.Lerp(2.0f, 0.7f, t), 14, treeHeight);
        }
        return mb.ToMesh("Pine");
    }

    private static Mesh BuildBroadleaf(System.Random rng, int palette, bool swampy)
    {
        MeshBuilder mb = new MeshBuilder();
        float trunkHeight = Rand(rng, 2.6f, 3.8f);
        // Swamp trees have flared, buttressed bases
        AddTube(mb, Vector3.zero, new Vector3(0f, trunkHeight + 1f, 0f), swampy ? 0.55f : 0.3f, 0.16f, 8, PaletteBark);
        if (swampy)
        {
            for (int i = 0; i < 4; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, i * 90f + Rand(rng, -20f, 20f), 0f) * Vector3.forward;
                AddTube(mb, dir * 0.9f + Vector3.down * 0.2f, new Vector3(0f, 1.2f, 0f), 0.12f, 0.2f, 5, PaletteBark, 0.05f, 0.3f);
            }
        }

        for (int i = 0; i < 3; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, i * 120f + Rand(rng, 0f, 40f), 0f) * Vector3.forward;
            Vector3 from = new Vector3(0f, trunkHeight * 0.75f, 0f);
            AddTube(mb, from, from + dir * 1.4f + Vector3.up * 1.5f, 0.11f, 0.05f, 5, PaletteBark);
        }

        float crownCenter = trunkHeight + 1.8f;
        float crownBottom = trunkHeight - 0.2f, crownTop = crownCenter + 2.6f;
        float flatten = swampy ? 0.9f : 0.65f;
        AddBlob(mb, rng, new Vector3(0f, crownCenter, 0f), Vector3.one * 2.1f, palette, crownBottom, crownTop, 0.16f, flatten);
        int blobs = 5 + rng.Next(3);
        for (int i = 0; i < blobs; i++)
        {
            float angle = Rand(rng, 0f, Mathf.PI * 2f);
            float dist = Rand(rng, 1.2f, 2.1f);
            float y = crownCenter + Rand(rng, -0.63f, 1.17f);
            float r = Rand(rng, 1.1f, 1.7f);
            Vector3 c = new Vector3(Mathf.Cos(angle) * dist, y, Mathf.Sin(angle) * dist);
            AddBlob(mb, rng, c, Vector3.one * r, palette, crownBottom, crownTop, 0.16f, flatten);

            if (swampy)
            {
                // Hanging moss: long drooping strands under the canopy
                for (int m = 0; m < 3; m++)
                {
                    Vector3 top = c + new Vector3(Rand(rng, -0.6f, 0.6f), -r * 0.4f, Rand(rng, -0.6f, 0.6f));
                    float length = Rand(rng, 1.2f, 2.4f);
                    AddTube(mb, top + Vector3.down * length, top, 0.02f, 0.14f, 4, PaletteSwampLeaves, 0.0f, 0.35f);
                }
            }
        }
        return mb.ToMesh(swampy ? "SwampTree" : "Broadleaf");
    }

    private static void AddBranch(MeshBuilder mb, System.Random rng, Vector3 start, Vector3 direction, float length, float radius, int depth)
    {
        Vector3 end = start + direction * length;
        AddTube(mb, start, end, radius, radius * 0.55f, 5, PaletteDeadWood, 0.2f, 0.7f);
        if (depth <= 0) return;

        int children = 2;
        for (int i = 0; i < children; i++)
        {
            Vector3 childDir = Quaternion.AngleAxis(Rand(rng, 25f, 50f) * (i == 0 ? 1f : -1f), Vector3.Cross(direction, Vector3.up).normalized)
                               * Quaternion.AngleAxis(Rand(rng, 0f, 360f), direction) * direction;
            childDir = (childDir + Vector3.up * 0.25f).normalized;
            AddBranch(mb, rng, end, childDir, length * Rand(rng, 0.55f, 0.75f), radius * 0.55f, depth - 1);
        }
    }

    private static Mesh BuildDeadTree(System.Random rng)
    {
        MeshBuilder mb = new MeshBuilder();
        float height = Rand(rng, 4.5f, 6.5f);
        Vector3 lean = new Vector3(Rand(rng, -0.4f, 0.4f), 0f, Rand(rng, -0.4f, 0.4f));
        Vector3 top = Vector3.up * height + lean;
        AddTube(mb, Vector3.zero, top, 0.32f, 0.1f, 7, PaletteDeadWood, 0.1f, 0.6f);

        int branches = 3 + rng.Next(3);
        for (int i = 0; i < branches; i++)
        {
            float t = Rand(rng, 0.4f, 0.9f);
            Vector3 start = Vector3.Lerp(Vector3.zero, top, t);
            Vector3 dir = Quaternion.Euler(0f, Rand(rng, 0f, 360f), 0f) * new Vector3(1f, Rand(rng, 0.3f, 1f), 0f).normalized;
            AddBranch(mb, rng, start, dir, Rand(rng, 1.0f, 1.8f), 0.09f * (1.2f - t), 2);
        }
        return mb.ToMesh("DeadTree");
    }

    private static Mesh BuildReeds(System.Random rng)
    {
        MeshBuilder mb = new MeshBuilder();
        int blades = 22;
        for (int i = 0; i < blades; i++)
        {
            Vector2 offset = Random2(rng) * 0.7f;
            Vector3 bottom = new Vector3(offset.x, 0f, offset.y);
            float height = Rand(rng, 1.0f, 2.1f);
            Vector3 top = bottom + new Vector3(Rand(rng, -0.35f, 0.35f), height, Rand(rng, -0.35f, 0.35f));
            AddTube(mb, bottom, top, 0.035f, 0.004f, 3, PaletteReed, 0.05f, 0.95f);

            // Some stalks carry a brown cattail head
            if (i % 4 == 0)
            {
                Vector3 dir = (top - bottom).normalized;
                Vector3 headBottom = top - dir * 0.45f;
                AddTube(mb, headBottom, headBottom + dir * 0.32f, 0.06f, 0.055f, 6, PaletteCattail, 0.3f, 0.8f);
            }
        }
        return mb.ToMesh("Reeds");
    }

    private static Vector2 Random2(System.Random rng)
    {
        float angle = Rand(rng, 0f, Mathf.PI * 2f);
        float r = Mathf.Sqrt((float)rng.NextDouble());
        return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * r;
    }

    private static Mesh BuildLilyPads(System.Random rng)
    {
        MeshBuilder mb = new MeshBuilder();
        int pads = 4 + rng.Next(4);
        for (int p = 0; p < pads; p++)
        {
            Vector2 c2 = Random2(rng) * 1.3f;
            Vector3 center = new Vector3(c2.x, Rand(rng, 0f, 0.015f), c2.y);
            float radius = Rand(rng, 0.25f, 0.5f);
            float notch = Rand(rng, 0f, 360f);
            const int segments = 12;
            const float notchWidth = 40f;

            int centerIndex = mb.vertices.Count;
            mb.vertices.Add(center);
            mb.normals.Add(Vector3.up);
            mb.uvs.Add(PaletteUV(PaletteLily, 0.75f));
            for (int s = 0; s <= segments; s++)
            {
                // A pie shape missing one slice: the classic lily pad notch
                float angle = (notch + notchWidth * 0.5f + s * (360f - notchWidth) / segments) * Mathf.Deg2Rad;
                mb.vertices.Add(center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius);
                mb.normals.Add(Vector3.up);
                mb.uvs.Add(PaletteUV(PaletteLily, 0.45f));
            }
            for (int s = 0; s < segments; s++)
            {
                mb.triangles.AddRange(new[] { centerIndex, centerIndex + s + 2, centerIndex + s + 1 });
            }
        }
        return mb.ToMesh("LilyPads");
    }

    private static Mesh BuildRock(System.Random rng)
    {
        MeshBuilder mb = new MeshBuilder();
        AddBlob(mb, rng, new Vector3(0f, 0.35f, 0f), new Vector3(0.8f, 0.6f, 0.7f), PaletteRock, -0.3f, 0.9f, 0.22f, 0.8f);
        AddBlob(mb, rng, new Vector3(0.45f, 0.2f, 0.2f), new Vector3(0.45f, 0.35f, 0.4f), PaletteRock, -0.3f, 0.9f, 0.25f, 0.8f);
        return mb.ToMesh("Rock");
    }

    private static Mesh BuildBush(System.Random rng)
    {
        MeshBuilder mb = new MeshBuilder();
        int blobs = 4;
        for (int i = 0; i < blobs; i++)
        {
            Vector2 o = Random2(rng) * 0.5f;
            float r = Rand(rng, 0.45f, 0.7f);
            AddBlob(mb, rng, new Vector3(o.x, r * 0.8f, o.y), Vector3.one * r, PaletteOakA, 0f, 1.4f, 0.2f, 0.7f);
        }
        return mb.ToMesh("Bush");
    }

    // ---------------------------------------------------------------- Blocky models
    // The model origin is the centre of the top of the block the model stands on.

    private static void AddBox(MeshBuilder mb, Vector3 min, Vector3 max, int palette, float shade)
    {
        Vector2 uv = PaletteUV(palette, shade);
        Vector3[] c =
        {
            new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z),
            new Vector3(max.x, max.y, min.z), new Vector3(min.x, max.y, min.z),
            new Vector3(min.x, min.y, max.z), new Vector3(max.x, min.y, max.z),
            new Vector3(max.x, max.y, max.z), new Vector3(min.x, max.y, max.z),
        };
        // Each face: 4 corners in clockwise order seen from outside, plus its normal
        AddFace(mb, c[0], c[3], c[2], c[1], Vector3.back, uv);
        AddFace(mb, c[5], c[6], c[7], c[4], Vector3.forward, uv);
        AddFace(mb, c[4], c[7], c[3], c[0], Vector3.left, uv);
        AddFace(mb, c[1], c[2], c[6], c[5], Vector3.right, uv);
        AddFace(mb, c[3], c[7], c[6], c[2], Vector3.up, uv);
        AddFace(mb, c[4], c[0], c[1], c[5], Vector3.down, uv);
    }

    private static void AddFace(MeshBuilder mb, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Vector2 uv)
    {
        int start = mb.vertices.Count;
        mb.vertices.Add(a);
        mb.vertices.Add(b);
        mb.vertices.Add(c);
        mb.vertices.Add(d);
        for (int i = 0; i < 4; i++)
        {
            mb.normals.Add(normal);
            mb.uvs.Add(uv);
        }
        mb.triangles.Add(start);
        mb.triangles.Add(start + 1);
        mb.triangles.Add(start + 2);
        mb.triangles.Add(start);
        mb.triangles.Add(start + 2);
        mb.triangles.Add(start + 3);
    }

    // One full block whose bottom-centre sits at (x, y, z) in block units
    private static void AddBlock(MeshBuilder mb, int x, int y, int z, int palette, float shade)
    {
        AddBox(mb, new Vector3(x - 0.5f, y, z - 0.5f), new Vector3(x + 0.5f, y + 1f, z + 0.5f), palette, shade);
    }

    private static void AddTrunk(MeshBuilder mb, int height, int palette)
    {
        for (int y = 0; y < height; y++)
        {
            AddBlock(mb, 0, y, 0, palette, 0.35f + 0.08f * (y % 2));
        }
    }

    private static void AddLeafLayer(MeshBuilder mb, System.Random rng, int y, int radius, bool roundCorners, bool skipCentre,
        int palette, List<Vector3Int> edgeCells = null)
    {
        for (int z = -radius; z <= radius; z++)
        {
            for (int x = -radius; x <= radius; x++)
            {
                if (skipCentre && x == 0 && z == 0) continue;
                bool corner = Mathf.Abs(x) == radius && Mathf.Abs(z) == radius && radius > 0;
                if (corner && (roundCorners || rng.NextDouble() < 0.5)) continue;
                AddBlock(mb, x, y, z, palette, Rand(rng, 0.35f, 0.95f));
                if (edgeCells != null && (Mathf.Abs(x) == radius || Mathf.Abs(z) == radius))
                {
                    edgeCells.Add(new Vector3Int(x, y, z));
                }
            }
        }
    }

    private static Mesh BuildBlockOak(System.Random rng, int leafPalette, bool swampy)
    {
        MeshBuilder mb = new MeshBuilder();
        int trunk = rng.Next(4, 6);
        AddTrunk(mb, trunk, swampy ? PaletteDeadWood : PaletteBark);

        List<Vector3Int> edges = swampy ? new List<Vector3Int>() : null;
        AddLeafLayer(mb, rng, trunk - 2, 2, false, true, leafPalette, edges);
        AddLeafLayer(mb, rng, trunk - 1, 2, false, true, leafPalette);
        AddLeafLayer(mb, rng, trunk, 1, false, false, leafPalette);
        AddLeafLayer(mb, rng, trunk + 1, 1, true, false, leafPalette);

        if (swampy)
        {
            // Hanging vines dripping off the canopy
            foreach (Vector3Int cell in edges)
            {
                if (rng.NextDouble() > 0.35) continue;
                float length = rng.Next(1, 4);
                float vx = cell.x + Rand(rng, -0.4f, 0.4f);
                float vz = cell.z + Rand(rng, -0.4f, 0.4f);
                AddBox(mb, new Vector3(vx - 0.06f, cell.y - length, vz - 0.06f), new Vector3(vx + 0.06f, cell.y, vz + 0.06f),
                    PaletteSwampLeaves, 0.25f);
            }
        }
        return mb.ToMesh(swampy ? "BlockSwampTree" : "BlockOak");
    }

    private static Mesh BuildBlockSpruce(System.Random rng)
    {
        MeshBuilder mb = new MeshBuilder();
        int trunk = rng.Next(6, 9);
        AddTrunk(mb, trunk, PaletteBark);

        // Layers taper towards the top: 2, 1, 2, 1 ... then a tip
        int layer = 0;
        for (int y = trunk - 1; y >= 2; y--, layer++)
        {
            int radius = layer == 0 ? 0 : (layer % 2 == 1 ? 1 : 2);
            if (y > trunk - 3 && radius > 1) radius = 1;
            AddLeafLayer(mb, rng, y, radius, true, true, PalettePine);
        }
        AddBlock(mb, 0, trunk, 0, PalettePine, 0.8f);
        AddLeafLayer(mb, rng, trunk - 1, 1, true, true, PalettePine);
        return mb.ToMesh("BlockSpruce");
    }

    private static Mesh BuildBlockDeadTree(System.Random rng)
    {
        MeshBuilder mb = new MeshBuilder();
        int trunk = rng.Next(3, 6);
        for (int y = 0; y < trunk; y++)
        {
            AddBox(mb, new Vector3(-0.35f, y, -0.35f), new Vector3(0.35f, y + 1f, 0.35f), PaletteDeadWood, 0.4f + 0.1f * (y % 2));
        }

        // One or two crooked branches that stick out and turn upwards
        int branches = rng.Next(1, 3);
        Vector3Int[] directions = { new Vector3Int(1, 0, 0), new Vector3Int(-1, 0, 0), new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1) };
        int first = rng.Next(4);
        for (int b = 0; b < branches; b++)
        {
            Vector3Int d = directions[(first + b * 2) % 4];
            float y = rng.Next(1, trunk);
            for (int step = 1; step <= 2; step++)
            {
                Vector3 c = new Vector3(d.x * step * 0.6f, y, d.z * step * 0.6f);
                AddBox(mb, c - new Vector3(0.22f, 0f, 0.22f), c + new Vector3(0.22f, 0.45f, 0.22f), PaletteDeadWood, 0.55f);
            }
            Vector3 tip = new Vector3(d.x * 1.2f, y + 0.45f, d.z * 1.2f);
            AddBox(mb, tip - new Vector3(0.18f, 0f, 0.18f), tip + new Vector3(0.18f, 0.9f, 0.18f), PaletteDeadWood, 0.65f);
        }
        return mb.ToMesh("BlockDeadTree");
    }

    private static Mesh BuildBlockBoulder(System.Random rng)
    {
        MeshBuilder mb = new MeshBuilder();
        // Sunk slightly into the ground so it looks heavy
        AddBox(mb, new Vector3(-0.5f, -0.1f, -0.5f), new Vector3(0.5f, 0.85f, 0.5f), PaletteRock, Rand(rng, 0.5f, 0.8f));
        int extras = rng.Next(1, 3);
        for (int i = 0; i < extras; i++)
        {
            float size = Rand(rng, 0.45f, 0.7f);
            Vector2 o = Random2(rng).normalized * 0.55f;
            Vector3 c = new Vector3(o.x, -0.05f, o.y);
            AddBox(mb, c - new Vector3(size * 0.5f, 0f, size * 0.5f), c + new Vector3(size * 0.5f, size, size * 0.5f),
                PaletteRock, Rand(rng, 0.4f, 0.75f));
        }
        return mb.ToMesh("BlockBoulder");
    }

    private static Mesh BuildBlockBush(System.Random rng)
    {
        MeshBuilder mb = new MeshBuilder();
        AddBox(mb, new Vector3(-0.45f, 0f, -0.45f), new Vector3(0.45f, 0.9f, 0.45f), PaletteOakA, Rand(rng, 0.5f, 0.9f));
        Vector2 o = Random2(rng).normalized * 0.5f;
        AddBox(mb, new Vector3(o.x - 0.3f, 0f, o.y - 0.3f), new Vector3(o.x + 0.3f, 0.6f, o.y + 0.3f), PaletteOakA, Rand(rng, 0.4f, 0.8f));
        return mb.ToMesh("BlockBush");
    }

    private static Material CreateMaterial()
    {
        // Each column is a dark-to-light vertical gradient
        Color[,] palette =
        {
            { new Color(0.17f, 0.12f, 0.09f), new Color(0.36f, 0.27f, 0.19f) }, // bark
            { new Color(0.04f, 0.12f, 0.06f), new Color(0.16f, 0.34f, 0.16f) }, // pine needles
            { new Color(0.09f, 0.20f, 0.05f), new Color(0.40f, 0.56f, 0.18f) }, // leaves A
            { new Color(0.15f, 0.22f, 0.05f), new Color(0.56f, 0.62f, 0.22f) }, // leaves B
            { new Color(0.10f, 0.13f, 0.06f), new Color(0.36f, 0.42f, 0.20f) }, // swamp leaves / moss
            { new Color(0.20f, 0.18f, 0.16f), new Color(0.48f, 0.45f, 0.40f) }, // dead weathered wood
            { new Color(0.16f, 0.26f, 0.08f), new Color(0.66f, 0.62f, 0.36f) }, // reeds: green base, tan tips
            { new Color(0.10f, 0.26f, 0.08f), new Color(0.26f, 0.48f, 0.16f) }, // lily pads
            { new Color(0.24f, 0.23f, 0.21f), new Color(0.56f, 0.55f, 0.51f) }, // rock
            { new Color(0.22f, 0.12f, 0.06f), new Color(0.38f, 0.22f, 0.11f) }, // cattail heads
        };
        const int height = 64;
        Texture2D tex = new Texture2D(PaletteColumns, height, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            name = "NaturePalette"
        };
        for (int x = 0; x < PaletteColumns; x++)
        {
            for (int y = 0; y < height; y++)
            {
                float t = y / (height - 1f);
                tex.SetPixel(x, y, Color.Lerp(palette[x, 0], palette[x, 1], Mathf.SmoothStep(0f, 1f, t)));
            }
        }
        tex.Apply();

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        Material mat = new Material(shader) { name = "Nature", enableInstancing = true };
        mat.SetTexture("_BaseMap", tex);
        mat.SetTexture("_MainTex", tex);
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Smoothness", 0f);
        mat.SetFloat("_Glossiness", 0f);
        // Thin reeds, lily pads and moss strands should be visible from both sides
        mat.SetFloat("_Cull", (float)CullMode.Off);
        return mat;
    }
}
